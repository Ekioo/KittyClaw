using System.Collections.Concurrent;
using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace KittyClaw.Core.Services;

public sealed record ProjectSecretMetadata(string Name, DateTime UpdatedAt);

/// <summary>
/// Write-only project secret storage. The encrypted vault lives under KittyClaw's data directory,
/// never in the project workspace, and can only be decrypted through the platform-native protection
/// (Windows DPAPI, macOS Keychain, Linux Secret Service) of the account that wrote it.
/// </summary>
public sealed partial class ProjectSecretVault
{
    private const int CurrentVersion = 1;
    // On-disk envelope: magic (4) | format version (1) | protector id (1) |
    // metadata length (4) | visible names/timestamps | protector payload.
    // Earlier envelopes encrypted the whole document, including the names.
    private static ReadOnlySpan<byte> EnvelopeMagic => "KCSV"u8;
    private const byte EnvelopeFormatVersion = 3;
    private const byte PreviousEnvelopeFormatVersion = 2;
    private const int PreviousEnvelopeHeaderLength = 6;
    private const int EnvelopeHeaderLength = 10;
    private const int MaxMetadataBytes = 1024 * 1024;
    private readonly string _vaultDirectory;
    private readonly IProjectSecretProtector _protector;
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _locks = new(StringComparer.OrdinalIgnoreCase);

    public ProjectSecretVault(string dataDirectory, IProjectSecretProtector? protector = null)
    {
        _vaultDirectory = Path.Combine(dataDirectory, "secrets");
        _protector = protector ?? ProjectSecretProtectors.CreateForCurrentPlatform();
    }

    public string VaultDirectory => _vaultDirectory;

    public async Task<IReadOnlyList<ProjectSecretMetadata>> ListAsync(string projectSlug, CancellationToken ct = default)
    {
        var document = await ReadDocumentAsync(projectSlug, ct);
        return document.Secrets
            .Select(pair => new ProjectSecretMetadata(pair.Key, pair.Value.UpdatedAt))
            .OrderBy(item => item.Name, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    /// <summary>Returns only the names and timestamps from a current-format vault, without decrypting values.
    /// This metadata is unverified until the encrypted payload can be opened.</summary>
    public async Task<IReadOnlyList<ProjectSecretMetadata>> ListVisibleMetadataAsync(
        string projectSlug, CancellationToken ct = default)
    {
        ProjectSecretMetadata[] metadata = [];
        await WithLockAsync(projectSlug, async () =>
        {
            var path = GetVaultPath(projectSlug);
            if (!File.Exists(path)) return;
            var fileBytes = await File.ReadAllBytesAsync(path, ct);
            if (fileBytes.Length >= PreviousEnvelopeHeaderLength
                && fileBytes.AsSpan(0, EnvelopeMagic.Length).SequenceEqual(EnvelopeMagic)
                && fileBytes[4] == EnvelopeFormatVersion)
                metadata = ParseVisibleMetadata(fileBytes).Metadata;
        }, ct);
        return metadata;
    }

    public async Task SetAsync(string projectSlug, string name, string value, CancellationToken ct = default)
    {
        ValidateSecretName(name);
        if (string.IsNullOrEmpty(value)) throw new ArgumentException("Secret value cannot be empty.", nameof(value));
        if (value.Length > 64 * 1024) throw new ArgumentException("Secret value is too large.", nameof(value));
        if (value.Contains('\0')) throw new ArgumentException("Secret values cannot contain null characters.", nameof(value));

        await WithLockAsync(projectSlug, async () =>
        {
            var document = await ReadDocumentUnlockedAsync(projectSlug, ct);
            document.Secrets[name] = new SecretEntry(value, DateTime.UtcNow);
            await WriteDocumentUnlockedAsync(projectSlug, document, ct);
        }, ct);
    }

    public async Task<bool> DeleteAsync(string projectSlug, string name, CancellationToken ct = default)
    {
        ValidateSecretName(name);
        var deleted = false;
        await WithLockAsync(projectSlug, async () =>
        {
            var document = await ReadDocumentUnlockedAsync(projectSlug, ct);
            deleted = document.Secrets.Remove(name);
            if (deleted) await WriteDocumentUnlockedAsync(projectSlug, document, ct);
        }, ct);
        return deleted;
    }

    public async Task<IReadOnlyDictionary<string, string>> ReadForInjectionAsync(
        string projectSlug, CancellationToken ct = default)
    {
        var document = await ReadDocumentAsync(projectSlug, ct);
        return document.Secrets.ToDictionary(
            pair => pair.Key, pair => pair.Value.Value, StringComparer.OrdinalIgnoreCase);
    }

    public async Task DeleteVaultAsync(string projectSlug, CancellationToken ct = default)
    {
        await WithLockAsync(projectSlug, () =>
        {
            var path = GetVaultPath(projectSlug);
            if (File.Exists(path)) File.Delete(path);
            return Task.CompletedTask;
        }, ct);
    }

    private async Task<VaultDocument> ReadDocumentAsync(string projectSlug, CancellationToken ct)
    {
        VaultDocument? result = null;
        await WithLockAsync(projectSlug, async () => result = await ReadDocumentUnlockedAsync(projectSlug, ct), ct);
        return result!;
    }

    private async Task<VaultDocument> ReadDocumentUnlockedAsync(string projectSlug, CancellationToken ct)
    {
        var path = GetVaultPath(projectSlug);
        if (!File.Exists(path)) return new VaultDocument();
        var fileBytes = await File.ReadAllBytesAsync(path, ct);
        var plaintext = UnprotectFile(fileBytes, out var visibleMetadata, out var needsUpgrade);
        try
        {
            var document = JsonSerializer.Deserialize<VaultDocument>(plaintext)
                ?? throw new InvalidDataException("The project secret vault is empty or invalid.");
            if (document.Version != CurrentVersion)
                throw new InvalidDataException($"Unsupported project secret vault version {document.Version}.");
            if (document.Secrets is null)
                throw new InvalidDataException("The project secret vault has no secret document.");
            if (document.Secrets.Any(pair => !SecretNameRegex().IsMatch(pair.Key)
                    || pair.Value is null || string.IsNullOrEmpty(pair.Value.Value)))
                throw new InvalidDataException("The project secret vault contains invalid entries.");
            document.Secrets = new Dictionary<string, SecretEntry>(document.Secrets, StringComparer.OrdinalIgnoreCase);
            if (visibleMetadata is not null)
            {
                var actualMetadata = GetMetadata(document);
                if (!visibleMetadata.SequenceEqual(actualMetadata))
                    throw new InvalidDataException("Project secret vault metadata does not match its encrypted contents.");
            }
            if (needsUpgrade) await WriteDocumentUnlockedAsync(projectSlug, document, ct);
            return document;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
        }
    }

    private async Task WriteDocumentUnlockedAsync(string projectSlug, VaultDocument document, CancellationToken ct)
    {
        Directory.CreateDirectory(_vaultDirectory);
        var plaintext = JsonSerializer.SerializeToUtf8Bytes(document);
        try
        {
            var payload = _protector.Protect(plaintext);
            var metadata = JsonSerializer.SerializeToUtf8Bytes(GetMetadata(document));
            if (metadata.Length > MaxMetadataBytes)
                throw new InvalidDataException("Project secret vault metadata is too large.");
            var ciphertext = new byte[EnvelopeHeaderLength + metadata.Length + payload.Length];
            EnvelopeMagic.CopyTo(ciphertext);
            ciphertext[4] = EnvelopeFormatVersion;
            ciphertext[5] = _protector.ProtectorId;
            BinaryPrimitives.WriteInt32LittleEndian(ciphertext.AsSpan(PreviousEnvelopeHeaderLength, 4), metadata.Length);
            metadata.CopyTo(ciphertext, EnvelopeHeaderLength);
            payload.CopyTo(ciphertext, EnvelopeHeaderLength + metadata.Length);
            var path = GetVaultPath(projectSlug);
            var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                await File.WriteAllBytesAsync(temporary, ciphertext, ct);
                File.Move(temporary, path, overwrite: true);
            }
            finally
            {
                if (File.Exists(temporary)) File.Delete(temporary);
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
        }
    }

    private byte[] UnprotectFile(byte[] fileBytes, out ProjectSecretMetadata[]? metadata, out bool needsUpgrade)
    {
        metadata = null;
        needsUpgrade = false;
        if (fileBytes.Length >= PreviousEnvelopeHeaderLength
            && fileBytes.AsSpan(0, EnvelopeMagic.Length).SequenceEqual(EnvelopeMagic))
        {
            var formatVersion = fileBytes[4];
            if (formatVersion is not (EnvelopeFormatVersion or PreviousEnvelopeFormatVersion))
                throw new InvalidDataException(
                    $"Unsupported project secret vault format version {formatVersion}; " +
                    "this vault was written by a newer KittyClaw release.");
            var protectorId = fileBytes[5];
            if (protectorId != _protector.ProtectorId)
                throw new ProjectSecretProtectionUnavailableException(
                    $"This vault is protected with {DescribeProtector(protectorId)}, but this platform uses " +
                    $"{_protector.DisplayName}. Vault files are bound to the machine and account that wrote " +
                    "them. Restore the original key, or back up and move the vault file aside before re-entering secrets.");
            var payloadOffset = PreviousEnvelopeHeaderLength;
            if (formatVersion == EnvelopeFormatVersion)
            {
                (metadata, payloadOffset) = ParseVisibleMetadata(fileBytes);
            }
            else needsUpgrade = true;
            return UnprotectPayload(fileBytes[payloadOffset..]);
        }

        // Headerless file: legacy #278 vault, always a raw Windows DPAPI blob.
        if (_protector.ProtectorId != ProjectSecretProtectorIds.WindowsDpapi)
            throw new ProjectSecretProtectionUnavailableException(
                "This vault was created by an earlier KittyClaw release on Windows (DPAPI) and cannot be " +
                $"opened with {_protector.DisplayName}. Restore the original Windows account, or back up " +
                "and move the vault file aside before re-entering secrets.");
        needsUpgrade = true;
        return UnprotectPayload(fileBytes);
    }

    private byte[] UnprotectPayload(byte[] payload)
    {
        try { return _protector.Unprotect(payload); }
        catch (CryptographicException ex)
        {
            throw new ProjectSecretProtectionUnavailableException(
                "The project secret vault cannot be decrypted with the current account or key. " +
                "Its file was left unchanged. Restore the original key, or back up and move the vault file " +
                "aside before re-entering project secrets.", ex);
        }
    }

    private static ProjectSecretMetadata[] GetMetadata(VaultDocument document) =>
        document.Secrets.Select(pair => new ProjectSecretMetadata(pair.Key, pair.Value.UpdatedAt))
            .OrderBy(item => item.Name, StringComparer.OrdinalIgnoreCase).ToArray();

    private static (ProjectSecretMetadata[] Metadata, int PayloadOffset) ParseVisibleMetadata(byte[] fileBytes)
    {
        if (fileBytes.Length < EnvelopeHeaderLength)
            throw new InvalidDataException("Project secret vault metadata is truncated.");
        var length = BinaryPrimitives.ReadInt32LittleEndian(fileBytes.AsSpan(PreviousEnvelopeHeaderLength, 4));
        if (length < 2 || length > MaxMetadataBytes || length >= fileBytes.Length - EnvelopeHeaderLength)
            throw new InvalidDataException("Project secret vault metadata has an invalid length.");
        ProjectSecretMetadata[] metadata;
        try
        {
            metadata = JsonSerializer.Deserialize<ProjectSecretMetadata[]>(
                fileBytes.AsSpan(EnvelopeHeaderLength, length))
                ?? throw new InvalidDataException("Project secret vault metadata is missing.");
        }
        catch (JsonException ex) { throw new InvalidDataException("Project secret vault metadata is invalid.", ex); }
        if (metadata.Any(item => item is null || string.IsNullOrEmpty(item.Name)
                || !SecretNameRegex().IsMatch(item.Name))
            || metadata.Select(item => item.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != metadata.Length)
            throw new InvalidDataException("Project secret vault metadata contains invalid names.");
        return (metadata, EnvelopeHeaderLength + length);
    }

    private static string DescribeProtector(byte protectorId) => protectorId switch
    {
        ProjectSecretProtectorIds.WindowsDpapi => "Windows DPAPI (current user)",
        ProjectSecretProtectorIds.MacOsKeychain => "the macOS Keychain",
        ProjectSecretProtectorIds.LinuxSecretService => "the Linux Secret Service",
        _ => $"an unknown protection mechanism (id {protectorId})",
    };

    private string GetVaultPath(string projectSlug)
    {
        if (string.IsNullOrWhiteSpace(projectSlug) || !ProjectSlugRegex().IsMatch(projectSlug))
            throw new ArgumentException("Invalid project slug.", nameof(projectSlug));
        return Path.Combine(_vaultDirectory, projectSlug.ToLowerInvariant() + ".vault");
    }

    private static void ValidateSecretName(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || !SecretNameRegex().IsMatch(name))
            throw new ArgumentException(
                "Secret names must be valid environment variable names (letters, digits and underscores).",
                nameof(name));
    }

    private async Task WithLockAsync(string projectSlug, Func<Task> action, CancellationToken ct)
    {
        var gate = _locks.GetOrAdd(projectSlug, static _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(ct);
        try { await action(); }
        finally { gate.Release(); }
    }

    private sealed class VaultDocument
    {
        public int Version { get; set; } = CurrentVersion;
        public Dictionary<string, SecretEntry> Secrets { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    }

    private sealed record SecretEntry(string Value, DateTime UpdatedAt);

    [GeneratedRegex(@"\A[a-z0-9][a-z0-9-]{0,62}\z", RegexOptions.IgnoreCase)]
    private static partial Regex ProjectSlugRegex();

    [GeneratedRegex(@"\A[A-Za-z_][A-Za-z0-9_]{0,127}\z")]
    private static partial Regex SecretNameRegex();
}

public static class SecretRedactor
{
    public const string Replacement = "[REDACTED]";
    private static readonly JsonSerializerOptions RelaxedJson = new()
    {
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public static string Redact(string? text, IEnumerable<string> values)
    {
        if (string.IsNullOrEmpty(text)) return text ?? string.Empty;
        return ReplaceVariants(text, GetVariants(values));
    }

    internal static string RedactProviderLine(string line, IEnumerable<string> values)
    {
        var variants = GetVariants(values);
        if (variants.Length != 0 && line.Contains('\\') && line.AsSpan().TrimStart() is ['{' or '[', ..])
            line = RedactEscapedJsonStrings(line, variants);
        return ReplaceVariants(line, variants);
    }

    private static string RedactEscapedJsonStrings(string line, string[] variants)
    {
        var bytes = Encoding.UTF8.GetBytes(line);
        var reader = new Utf8JsonReader(bytes);
        using var rewritten = new MemoryStream();
        var copied = 0;
        try
        {
            while (reader.Read())
            {
                if (reader.TokenType is not (JsonTokenType.String or JsonTokenType.PropertyName) || !reader.ValueIsEscaped)
                    continue;

                var decoded = reader.GetString()!;
                var redacted = ReplaceVariants(decoded, variants);
                if (redacted == decoded) continue;

                // Replace just the quoted token. Keep punctuation and whitespace as emitted by the provider.
                var start = (int)reader.TokenStartIndex;
                rewritten.Write(bytes.AsSpan(copied, start - copied));
                rewritten.Write(JsonSerializer.SerializeToUtf8Bytes(redacted));
                copied = start + reader.ValueSpan.Length + 2;
            }
        }
        catch (JsonException) { return line; }
        catch (InvalidOperationException) { return line; } // An invalid Unicode sequence can fail during decoding.

        if (copied == 0) return line;
        rewritten.Write(bytes.AsSpan(copied));
        return Encoding.UTF8.GetString(rewritten.GetBuffer(), 0, (int)rewritten.Length);
    }

    private static string[] GetVariants(IEnumerable<string> values) =>
        values.Where(value => !string.IsNullOrEmpty(value))
            .SelectMany(value => new[]
            {
                value,
                JsonSerializer.Serialize(value)[1..^1],
                JsonSerializer.Serialize(value, RelaxedJson)[1..^1],
                JsonSerializer.Serialize(value, RelaxedJson)[1..^1].Replace("/", "\\/", StringComparison.Ordinal)
            })
            .Distinct(StringComparer.Ordinal).OrderByDescending(value => value.Length).ToArray();

    private static string ReplaceVariants(string text, string[] variants)
    {
        // Replace escaped representations before shorter raw substrings can split them.
        foreach (var value in variants)
            text = text.Replace(value, Replacement, StringComparison.Ordinal);
        return text;
    }
}
