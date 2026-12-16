using Microsoft.Win32;
using KittyClaw.Core.Services;

namespace KittyClaw.Core.Automation;

/// <summary>Detection and model catalog for OpenAI's Codex CLI.</summary>
public static class CodexCli
{
    public const string ModelPrefix = "codex:";
    private static BinaryCache _binary = new(ResolveBinary);

    public static string? Binary => _binary.Value;
    public static bool IsInstalled => _binary.Value is not null;

    internal sealed class BinaryCache(Func<string?> resolve)
    {
        private readonly object _lock = new();
        private Lazy<string?> _cached = new(resolve);

        public string? Value
        {
            get
            {
                lock (_lock)
                {
                    // Desktop updates remove versioned executables while KittyClaw stays open.
                    if (_cached.Value is { } path && !File.Exists(path))
                        _cached = new(resolve);
                    return _cached.Value;
                }
            }
        }

        public void Refresh()
        {
            lock (_lock) _cached = new(resolve);
        }
    }

    public static bool IsCodexModel(string? model) =>
        model?.StartsWith(ModelPrefix, StringComparison.OrdinalIgnoreCase) == true;

    public static string ToCliModel(string model) =>
        IsCodexModel(model) ? model[ModelPrefix.Length..] : model;

    /// <summary>
    /// Models offered in selectors when Codex is installed. Codex has no stable model-list
    /// command; keep this small and current. Users may still persist a custom model id.
    /// </summary>
    public static readonly IReadOnlyList<string> Models =
    [
        "codex:gpt-6.3-astra",
        "codex:gpt-6.2-astra",
        "codex:gpt-6.2-sol",
        "codex:gpt-6-astra",
        "codex:gpt-6.1-sol",
        "codex:gpt-6.1-terra",
        "codex:gpt-6-sol",
        "codex:gpt-6-luna",
        "codex:gpt-5.6-luna",
    ];

    public static Task<IReadOnlyList<string>> ListModelsAsync() =>
        Task.FromResult(IsInstalled ? Models : (IReadOnlyList<string>)Array.Empty<string>());

    private static string? ResolveBinary()
    {
        var fromEnv = Environment.GetEnvironmentVariable("KITTYCLAW_CODEX_BIN");
        if (!string.IsNullOrWhiteSpace(fromEnv) && IsUsableBinary(fromEnv))
            return fromEnv;

        var names = OperatingSystem.IsWindows()
            ? new[] { "codex.exe", "codex.cmd", "codex.bat", "codex" }
            : new[] { "codex" };
        var baseDir = AppContext.BaseDirectory;

        foreach (var name in names)
        {
            var sibling = Path.Combine(baseDir, name);
            if (IsUsableBinary(sibling)) return sibling;
            var tools = Path.Combine(baseDir, "tools", name);
            if (IsUsableBinary(tools)) return tools;
        }

        var pathVar = Environment.GetEnvironmentVariable("PATH") ?? "";
        foreach (var dir in pathVar.Split(Path.PathSeparator,
                     StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (OperatingSystem.IsWindows())
            {
                var npmNative = Path.Combine(dir, "node_modules", "@openai", "codex",
                    "node_modules", "@openai", "codex-win32-x64", "vendor",
                    "x86_64-pc-windows-msvc", "bin", "codex.exe");
                if (IsUsableBinary(npmNative)) return npmNative;
            }

            foreach (var name in names)
            {
                try
                {
                    var candidate = Path.Combine(dir, name);
                    if (IsUsableBinary(candidate)) return candidate;
                }
                catch { /* malformed PATH entry */ }
            }
        }

        if (!OperatingSystem.IsWindows()) return null;

        return ResolveDesktopBinary(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                   "OpenAI", "Codex", "bin"), IsUsableBinary)
               ?? ResolvePackagedDesktopBinary(GetPackagedDesktopRoots(), IsUsableBinary);
    }

    private static IEnumerable<string> GetPackagedDesktopRoots()
    {
        const string packagesKey = @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages";
        var roots = new List<string>();
        try
        {
            using var packages = Registry.CurrentUser.OpenSubKey(packagesKey);
            if (packages is null) return roots;
            foreach (var name in packages.GetSubKeyNames().Where(name =>
                         name.StartsWith("OpenAI.Codex_", StringComparison.OrdinalIgnoreCase)))
            {
                try
                {
                    using var package = packages.OpenSubKey(name);
                    if (package?.GetValue("PackageRootFolder") is string root && !string.IsNullOrWhiteSpace(root))
                        roots.Add(root);
                }
                catch (System.Security.SecurityException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
        catch (System.Security.SecurityException) { }
        catch (UnauthorizedAccessException) { }
        catch (IOException) { }
        return roots;
    }

    /// <summary>Store packages expose their install path in the current user's package registry.</summary>
    internal static string? ResolvePackagedDesktopBinary(IEnumerable<string> roots, Func<string, bool> probe)
    {
        foreach (var candidate in roots.Select(root => new FileInfo(Path.Combine(root, "app", "resources", "codex.exe")))
                     .Where(file => file.Exists)
                     .OrderByDescending(file => file.LastWriteTimeUtc))
            if (probe(candidate.FullName)) return candidate.FullName;
        return null;
    }

    /// <summary>The desktop app's CLI may not be in Explorer's inherited PATH.</summary>
    internal static string? ResolveDesktopBinary(string root, Func<string, bool> probe)
    {
        if (!Directory.Exists(root)) return null;
        try
        {
            var direct = Path.Combine(root, "codex.exe");
            if (File.Exists(direct) && probe(direct)) return direct;
            // Version directories have opaque names. Prefer the newest usable executable,
            // and ignore incomplete update directories instead of reporting a false install.
            foreach (var candidate in Directory.EnumerateDirectories(root)
                         .Select(directory => new FileInfo(Path.Combine(directory, "codex.exe")))
                         .Where(file => file.Exists)
                         .OrderByDescending(file => file.LastWriteTimeUtc))
                if (probe(candidate.FullName)) return candidate.FullName;
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        return null;
    }

    private static bool IsUsableBinary(string path) =>
        File.Exists(path) && ProcessRunner.ProbeSync(path, "--version", TimeSpan.FromSeconds(5));

    internal static void RefreshDetection() => _binary.Refresh();

    internal static void ResetForTests() =>
        _binary = new BinaryCache(ResolveBinary);
}
