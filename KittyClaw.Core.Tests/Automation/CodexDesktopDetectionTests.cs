namespace KittyClaw.Core.Tests.Automation;

public sealed class CodexDesktopDetectionTests
{
    [Fact]
    public void DesktopInstallation_IsFoundOutsidePath_AndIncompleteUpdatesAreSkipped()
    {
        var root = Path.Combine(Path.GetTempPath(), "kittyclaw-codex-discovery-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "incomplete"));
        try
        {
            var older = Path.Combine(root, "older", "codex.exe");
            var newer = Path.Combine(root, "newer", "codex.exe");
            foreach (var path in new[] { older, newer })
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path, "synthetic executable fixture");
            }
            File.SetLastWriteTimeUtc(older, DateTime.UtcNow.AddDays(-2));
            File.SetLastWriteTimeUtc(newer, DateTime.UtcNow.AddDays(-1));
            Assert.Equal(newer, CodexCli.ResolveDesktopBinary(root, _ => true));
            Assert.Equal(older, CodexCli.ResolveDesktopBinary(root, path => path != newer));
            Assert.Null(CodexCli.ResolveDesktopBinary(root, _ => false));
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    [Fact]
    public async Task CachedDesktopInstallation_IsRediscoveredAfterUpdateRemovesBinary()
    {
        using var temp = new Helpers.TempDir();
        var oldBinary = Path.Combine(temp.Path, "old-version", "codex.exe");
        Directory.CreateDirectory(Path.GetDirectoryName(oldBinary)!);
        File.WriteAllText(oldBinary, "synthetic executable fixture");
        var probes = 0;
        var cache = new CodexCli.BinaryCache(() => CodexCli.ResolveDesktopBinary(temp.Path, _ =>
        {
            Interlocked.Increment(ref probes);
            return true;
        }));
        Assert.Equal(oldBinary, cache.Value);
        Assert.Equal(oldBinary, cache.Value);
        Assert.Equal(1, probes);

        var newBinary = Path.Combine(temp.Path, "new-version", "codex.exe");
        Directory.CreateDirectory(Path.GetDirectoryName(newBinary)!);
        File.WriteAllText(newBinary, "synthetic updated executable fixture");
        File.Delete(oldBinary);

        var results = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(() => cache.Value)));
        Assert.All(results, binary => Assert.Equal(newBinary, binary));
        Assert.Equal(2, probes);

        File.Delete(newBinary);
        Assert.Null(cache.Value);
    }

    [Fact]
    public void MissingDesktopInstallation_DoesNotRunProbe()
    {
        var missing = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Assert.Null(CodexCli.ResolveDesktopBinary(missing, _ => throw new InvalidOperationException()));
    }

    [Fact]
    public void PackagedDesktopInstallation_UsesNewestUsableExecutable()
    {
        using var temp = new Helpers.TempDir();
        var oldRoot = Path.Combine(temp.Path, "old-package");
        var newRoot = Path.Combine(temp.Path, "new-package");
        var oldBinary = Path.Combine(oldRoot, "app", "resources", "codex.exe");
        var newBinary = Path.Combine(newRoot, "app", "resources", "codex.exe");
        foreach (var binary in new[] { oldBinary, newBinary })
        {
            Directory.CreateDirectory(Path.GetDirectoryName(binary)!);
            File.WriteAllText(binary, "synthetic executable fixture");
        }
        File.SetLastWriteTimeUtc(oldBinary, DateTime.UtcNow.AddDays(-2));
        File.SetLastWriteTimeUtc(newBinary, DateTime.UtcNow.AddDays(-1));

        var roots = new[] { oldRoot, Path.Combine(temp.Path, "incomplete"), newRoot };
        Assert.Equal(newBinary, CodexCli.ResolvePackagedDesktopBinary(roots, _ => true));
        Assert.Equal(oldBinary, CodexCli.ResolvePackagedDesktopBinary(roots, path => path != newBinary));
        Assert.Null(CodexCli.ResolvePackagedDesktopBinary(roots, _ => false));
    }

    [Fact]
    public void RefreshDetection_RetriesAfterAnEarlierMiss()
    {
        using var temp = new Helpers.TempDir();
        var binary = Path.Combine(temp.Path, "codex.exe");
        string? installed = null;
        var cache = new CodexCli.BinaryCache(() => installed);
        Assert.Null(cache.Value);

        File.WriteAllText(binary, "synthetic executable fixture");
        installed = binary;
        cache.Refresh();
        Assert.Equal(binary, cache.Value);
    }
}
