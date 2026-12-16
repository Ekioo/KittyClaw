using System.Net;
using System.Net.Sockets;
using KittyClaw.Core.Tests.Helpers;
using KittyClaw.Web.Services;

namespace KittyClaw.Core.Tests.Web;

public sealed class CloudflaredRuntimeTests
{
    [Fact]
    public async Task Reconnect_reuses_verified_executable_even_while_an_old_process_locks_it()
    {
        using var temp = new TempDir();
        var executable = Path.Combine(temp.Path, "connector");
        var staged = executable + ".new";
        await File.WriteAllTextAsync(executable, "synthetic verified connector");
        await File.WriteAllTextAsync(staged, "synthetic verified connector");
        File.SetLastWriteTimeUtc(executable, DateTime.UtcNow.AddDays(-1));
        var modifiedAt = File.GetLastWriteTimeUtc(executable);

        using var runningExecutable = new FileStream(executable, FileMode.Open, FileAccess.Read, FileShare.Read);
        await CloudflaredRuntime.PromoteExecutableAsync(staged, executable, default);

        Assert.Equal(modifiedAt, File.GetLastWriteTimeUtc(executable));
        Assert.True(File.Exists(staged));
        if (!OperatingSystem.IsWindows())
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserExecute, File.GetUnixFileMode(executable));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Verified_bytes_replace_missing_or_modified_executable(bool existing)
    {
        using var temp = new TempDir();
        var executable = Path.Combine(temp.Path, "connector");
        var staged = executable + ".new";
        if (existing) await File.WriteAllTextAsync(executable, "modified bytes");
        await File.WriteAllTextAsync(staged, "synthetic verified connector");

        await CloudflaredRuntime.PromoteExecutableAsync(staged, executable, default);

        Assert.Equal("synthetic verified connector", await File.ReadAllTextAsync(executable));
        Assert.False(File.Exists(staged));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Supervision_cleans_up_process_on_cancellation_or_readiness_failure(bool failReadiness)
    {
        if (!OperatingSystem.IsWindows()) return;
        using var fixture = new SyntheticProcessFixture();
        using var reservation = new TcpListener(IPAddress.Loopback, 0);
        reservation.Start();
        var port = ((IPEndPoint)reservation.LocalEndpoint).Port;
        reservation.Stop();
        var startInfo = SyntheticProcessFixture.Command(fixture.RecordSelf + "Start-Sleep -Seconds 30", "sleep 30");
        startInfo.Environment["TUNNEL_TOKEN"] = "synthetic-token";
        using var cancellation = new CancellationTokenSource();
        var throwFromReadiness = false;
        bool? lastReadiness = null;
        var run = CloudflaredRuntime.SuperviseAsync(startInfo, port, ready =>
        {
            lastReadiness = ready;
            if (Volatile.Read(ref throwFromReadiness)) throw new InvalidOperationException("synthetic readiness failure");
        }, cancellation.Token);
        try
        {
            using var child = await fixture.WaitForProcessAsync();
            Assert.False(startInfo.Environment.ContainsKey("TUNNEL_TOKEN"));
            if (failReadiness)
            {
                Volatile.Write(ref throwFromReadiness, true);
                await Assert.ThrowsAsync<InvalidOperationException>(() => run.WaitAsync(TimeSpan.FromSeconds(10)));
            }
            else
            {
                cancellation.Cancel();
                await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run.WaitAsync(TimeSpan.FromSeconds(10)));
            }
            await child.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5));
            Assert.True(child.HasExited);
            Assert.False(lastReadiness);
        }
        finally
        {
            cancellation.Cancel();
            try { await run.WaitAsync(TimeSpan.FromSeconds(10)); }
            catch (Exception ex) when (ex is OperationCanceledException or InvalidOperationException) { }
        }
    }
}
