using System.Text;
using System.Buffers.Binary;
using System.Security.Cryptography;
using KittyClaw.Core.Services;
using KittyClaw.Core.Tests.Helpers;

namespace KittyClaw.Core.Tests.Services;

public sealed class ProjectSecretVaultTests
{
    [Fact]
    public async Task Default_protector_is_native_per_platform_and_DPAPI_round_trips_on_Windows()
    {
        using var temp = new TempDir();
        var vault = new ProjectSecretVault(temp.Path);
        if (!OperatingSystem.IsWindows())
        {
            // On macOS/Linux the default protector goes through the native key store
            // (Keychain / Secret Service); selection and fail-closed behavior are
            // covered by ProjectSecretProtectionTests with fake key stores.
            Assert.IsNotType<WindowsProjectSecretProtector>(ProjectSecretProtectors.CreateForCurrentPlatform());
            return;
        }

        await vault.SetAsync("alpha", "TOKEN", "dpapi-roundtrip");
        Assert.Equal("dpapi-roundtrip", (await vault.ReadForInjectionAsync("alpha"))["TOKEN"]);
        Assert.DoesNotContain("dpapi-roundtrip",
            Encoding.UTF8.GetString(await File.ReadAllBytesAsync(Assert.Single(Directory.GetFiles(vault.VaultDirectory)))));
    }

    [Fact]
    public async Task Vault_encrypts_at_rest_and_only_lists_metadata()
    {
        using var temp = new TempDir();
        var vault = new ProjectSecretVault(temp.Path, new TestSecretProtector());
        const string value = "super-sensitive-value-278";

        await vault.SetAsync("alpha-project", "API_TOKEN", value);

        var metadata = Assert.Single(await vault.ListAsync("alpha-project"));
        Assert.Equal("API_TOKEN", metadata.Name);
        var vaultPath = Assert.Single(Directory.GetFiles(vault.VaultDirectory, "*.vault"));
        Assert.DoesNotContain(value, Encoding.UTF8.GetString(await File.ReadAllBytesAsync(vaultPath)));
        Assert.Equal(value, (await vault.ReadForInjectionAsync("alpha-project"))["API_TOKEN"]);
        Assert.Contains("API_TOKEN", Encoding.UTF8.GetString(await File.ReadAllBytesAsync(vaultPath)));
        Assert.Equal("API_TOKEN", Assert.Single(await vault.ListVisibleMetadataAsync("alpha-project")).Name);
    }

    [Fact]
    public async Task Lost_key_keeps_names_visible_and_does_not_change_vault()
    {
        using var temp = new TempDir();
        var writer = new ProjectSecretVault(temp.Path, new TestSecretProtector());
        await writer.SetAsync("alpha", "API_TOKEN", "original-secret-value");
        var path = Assert.Single(Directory.GetFiles(writer.VaultDirectory, "*.vault"));
        var original = await File.ReadAllBytesAsync(path);
        var reader = new ProjectSecretVault(temp.Path, new UnreadableTestSecretProtector());

        var error = await Assert.ThrowsAsync<ProjectSecretProtectionUnavailableException>(
            () => reader.ListAsync("alpha"));
        Assert.Contains("cannot be decrypted", error.Message);
        Assert.DoesNotContain("sensitive native failure", error.Message);
        Assert.Equal("API_TOKEN", Assert.Single(await reader.ListVisibleMetadataAsync("alpha")).Name);
        await Assert.ThrowsAsync<ProjectSecretProtectionUnavailableException>(
            () => reader.SetAsync("alpha", "NEW_TOKEN", "replacement"));
        Assert.Equal(original, await File.ReadAllBytesAsync(path));
    }

    [Fact]
    public async Task Read_upgrades_older_envelope_so_names_survive_a_future_key_loss()
    {
        using var temp = new TempDir();
        var vault = new ProjectSecretVault(temp.Path, new TestSecretProtector());
        await vault.SetAsync("alpha", "API_TOKEN", "value");
        var path = Assert.Single(Directory.GetFiles(vault.VaultDirectory, "*.vault"));
        var current = await File.ReadAllBytesAsync(path);
        var metadataLength = BinaryPrimitives.ReadInt32LittleEndian(current.AsSpan(6, 4));
        var previous = new byte[6 + current.Length - 10 - metadataLength];
        current.AsSpan(0, 6).CopyTo(previous);
        previous[4] = 2;
        current.AsSpan(10 + metadataLength).CopyTo(previous.AsSpan(6));
        await File.WriteAllBytesAsync(path, previous);

        Assert.Empty(await vault.ListVisibleMetadataAsync("alpha"));
        Assert.Equal("API_TOKEN", Assert.Single(await vault.ListAsync("alpha")).Name);
        Assert.Equal(3, (await File.ReadAllBytesAsync(path))[4]);
        Assert.Equal("API_TOKEN", Assert.Single(await vault.ListVisibleMetadataAsync("alpha")).Name);
    }

    [Fact]
    public async Task Modified_visible_name_is_rejected_after_decryption()
    {
        using var temp = new TempDir();
        var vault = new ProjectSecretVault(temp.Path, new TestSecretProtector());
        await vault.SetAsync("alpha", "API_TOKEN", "value");
        var path = Assert.Single(Directory.GetFiles(vault.VaultDirectory, "*.vault"));
        var bytes = await File.ReadAllBytesAsync(path);
        var metadataLength = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(6, 4));
        var metadata = Encoding.UTF8.GetString(bytes, 10, metadataLength);
        Assert.Contains("API_TOKEN", metadata);
        Encoding.UTF8.GetBytes(metadata.Replace("API_TOKEN", "BAD_TOKEN", StringComparison.Ordinal))
            .CopyTo(bytes, 10);
        await File.WriteAllBytesAsync(path, bytes);

        Assert.Equal("BAD_TOKEN", Assert.Single(await vault.ListVisibleMetadataAsync("alpha")).Name);
        await Assert.ThrowsAsync<InvalidDataException>(() => vault.ReadForInjectionAsync("alpha"));
    }

    private sealed class UnreadableTestSecretProtector : IProjectSecretProtector
    {
        public byte ProtectorId => TestSecretProtector.Id;
        public string DisplayName => "unreadable test protector";
        public byte[] Protect(byte[] plaintext) => throw new CryptographicException("sensitive native failure");
        public byte[] Unprotect(byte[] ciphertext) => throw new CryptographicException("sensitive native failure");
    }

    [Fact]
    public async Task Projects_are_isolated_and_replacing_preserves_only_latest_value()
    {
        using var temp = new TempDir();
        var vault = new ProjectSecretVault(temp.Path, new TestSecretProtector());
        await vault.SetAsync("alpha", "TOKEN", "first");
        await vault.SetAsync("alpha", "TOKEN", "second");
        await vault.SetAsync("beta", "TOKEN", "other-project");

        Assert.Equal("second", (await vault.ReadForInjectionAsync("alpha"))["TOKEN"]);
        Assert.Equal("other-project", (await vault.ReadForInjectionAsync("beta"))["TOKEN"]);
        Assert.True(await vault.DeleteAsync("alpha", "TOKEN"));
        Assert.Empty(await vault.ReadForInjectionAsync("alpha"));
        Assert.Equal("other-project", (await vault.ReadForInjectionAsync("beta"))["TOKEN"]);
    }

    [Fact]
    public async Task Deleting_project_removes_its_vault_before_slug_can_be_reused()
    {
        using var temp = new TempDir();
        var vault = new ProjectSecretVault(temp.Path, new TestSecretProtector());
        var projects = new ProjectService(temp.Path, vault);
        var project = await projects.CreateProjectAsync("Reusable secret project");
        await vault.SetAsync(project.Slug, "TOKEN", "old-value");

        Assert.True(await projects.DeleteProjectAsync(project.Slug));

        Assert.Empty(await vault.ListAsync(project.Slug));
    }

    [Fact]
    public async Task Protection_failure_never_writes_plaintext_fallback()
    {
        using var temp = new TempDir();
        var vault = new ProjectSecretVault(temp.Path, new FailingSecretProtector());

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            vault.SetAsync("alpha", "TOKEN", "must-not-touch-disk"));

        Assert.Empty(Directory.Exists(vault.VaultDirectory)
            ? Directory.GetFiles(vault.VaultDirectory)
            : []);
    }

    [Theory]
    [InlineData("BAD-NAME")]
    [InlineData("9STARTS_WITH_NUMBER")]
    [InlineData("")]
    [InlineData("TOKEN\n")]
    [InlineData("TOKEN\r\n")]
    public async Task Invalid_environment_variable_names_are_rejected(string name)
    {
        using var temp = new TempDir();
        var vault = new ProjectSecretVault(temp.Path, new TestSecretProtector());
        await Assert.ThrowsAsync<ArgumentException>(() => vault.SetAsync("alpha", name, "value"));
    }

    [Theory]
    [InlineData("alpha\n")]
    [InlineData("../alpha")]
    public async Task Invalid_project_slugs_do_not_create_vaults(string slug)
    {
        using var temp = new TempDir();
        var vault = new ProjectSecretVault(temp.Path, new TestSecretProtector());
        await Assert.ThrowsAsync<ArgumentException>(() => vault.SetAsync(slug, "TOKEN", "value"));
        Assert.False(Directory.Exists(vault.VaultDirectory));
    }

    [Fact]
    public async Task Null_bytes_cannot_silently_truncate_an_injected_secret()
    {
        using var temp = new TempDir();
        var vault = new ProjectSecretVault(temp.Path, new TestSecretProtector());
        await Assert.ThrowsAsync<ArgumentException>(() => vault.SetAsync("alpha", "TOKEN", "prefix\0suffix"));
        Assert.Empty(await vault.ListAsync("alpha"));
    }

    [Fact]
    public void Provider_redaction_preserves_unrelated_JSON_tokens_and_formatting()
    {
        const string line = """{ "fixture-\u00e9" : ["unchanged\\path", "fixture-\u00e9"], "finished":true }""";
        const string expected = """{ "[REDACTED]" : ["unchanged\\path", "[REDACTED]"], "finished":true }""";

        Assert.Equal(expected, SecretRedactor.RedactProviderLine(line, ["fixture-\u00e9"]));
    }

    [Theory]
    [InlineData("a\"b", "a\\\"b")]
    [InlineData("a/b", "a\\/b")]
    [InlineData("a\"b", "a\\u0022b")]
    [InlineData("a\\b", "a\\\\b")]
    public void Redaction_covers_JSON_encodings_used_by_provider_logs(string secret, string encoded)
    {
        Assert.Equal("value=" + SecretRedactor.Replacement,
            SecretRedactor.Redact("value=" + encoded, [secret]));
    }
}
