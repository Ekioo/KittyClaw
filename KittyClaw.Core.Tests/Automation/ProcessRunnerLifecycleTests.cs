using KittyClaw.Core.Services;
using KittyClaw.Core.Tests.Helpers;
using System.Diagnostics;
using System.Security;

namespace KittyClaw.Core.Tests.Automation;

public sealed class ProcessRunnerLifecycleTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "kittyclaw-process-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task Cancellation_KillsDetachedWindowsDescendantBeforeReturning()
    {
        if (!OperatingSystem.IsWindows()) return;
        Directory.CreateDirectory(_root);
        var marker = Path.Combine(_root, "late-write.txt");
        var child = Path.Combine(_root, "child.ps1");
        await File.WriteAllTextAsync(child,
            $"Start-Sleep -Seconds 3; Set-Content -LiteralPath '{Escape(marker)}' -Value leaked");

        using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(750));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => ProcessRunner.RunAsync(
            "powershell.exe",
            $"-NoProfile -NonInteractive -Command \"Start-Process powershell.exe -ArgumentList '-NoProfile -NonInteractive -File \\\"{Escape(child)}\\\"'; Start-Sleep -Seconds 30\"",
            _root,
            TimeSpan.FromMinutes(1),
            ct: cancellation.Token));

        await Task.Delay(TimeSpan.FromSeconds(4));
        Assert.False(File.Exists(marker), "A detached descendant wrote after cancellation returned.");
    }

    [Fact]
    public async Task Abrupt_host_exit_kills_its_supervised_Windows_child()
    {
        if (!OperatingSystem.IsWindows()) return;
        Directory.CreateDirectory(_root);
        var project = Path.Combine(_root, "SyntheticHost.csproj");
        await File.WriteAllTextAsync(project, $$"""
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <OutputType>Exe</OutputType>
                <TargetFramework>net10.0</TargetFramework>
                <ImplicitUsings>enable</ImplicitUsings>
                <NuGetAudit>false</NuGetAudit>
              </PropertyGroup>
              <ItemGroup>
                <Reference Include="KittyClaw.Core">
                  <HintPath>{{SecurityElement.Escape(typeof(ProcessRunner).Assembly.Location)}}</HintPath>
                </Reference>
              </ItemGroup>
            </Project>
            """);
        await File.WriteAllTextAsync(Path.Combine(_root, "NuGet.Config"),
            "<configuration><packageSources><clear /></packageSources></configuration>");
        await File.WriteAllTextAsync(Path.Combine(_root, "Program.cs"), """
            using System.Diagnostics;
            using KittyClaw.Core.Services;
            var start = new ProcessStartInfo(args[0]);
            foreach (var argument in args.Skip(1)) start.ArgumentList.Add(argument);
            await ProcessRunner.RunAsync(start, Timeout.InfiniteTimeSpan,
                standardOutput: Stream.Null, standardError: Stream.Null);
            """);
        var output = Path.Combine(_root, "bin");
        var build = new ProcessStartInfo("dotnet");
        foreach (var argument in new[] { "build", project, "--nologo", "--verbosity", "quiet", "--output", output,
                     "-p:UseSharedCompilation=false", "-nodeReuse:false",
                     "-p:RestoreConfigFile=" + Path.Combine(_root, "NuGet.Config") })
            build.ArgumentList.Add(argument);
        var built = await ProcessRunner.RunAsync(build, TimeSpan.FromSeconds(60));
        Assert.True(built.Success, built.Stdout + built.Stderr);

        using var fixture = new SyntheticProcessFixture();
        var childInfo = SyntheticProcessFixture.Command(fixture.RecordSelf + "Start-Sleep -Seconds 30", "sleep 30");
        var hostInfo = new ProcessStartInfo("dotnet")
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true
        };
        hostInfo.ArgumentList.Add(Path.Combine(output, "SyntheticHost.dll"));
        hostInfo.ArgumentList.Add(childInfo.FileName);
        foreach (var argument in childInfo.ArgumentList) hostInfo.ArgumentList.Add(argument);
        using var host = Process.Start(hostInfo)!;
        var stdout = host.StandardOutput.BaseStream.CopyToAsync(Stream.Null);
        var stderr = host.StandardError.BaseStream.CopyToAsync(Stream.Null);
        try
        {
            using var child = await fixture.WaitForProcessAsync();
            host.Kill(); // Deliberately kill only the synthetic host, bypassing managed cleanup.
            await host.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5));
            await child.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5));
            Assert.True(child.HasExited);
        }
        finally
        {
            if (!host.HasExited) host.Kill(entireProcessTree: true);
            await host.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5));
            await Task.WhenAll(stdout, stderr).WaitAsync(TimeSpan.FromSeconds(5));
        }
    }

    [Fact]
    public async Task RepeatedCancellation_IsIdempotent()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => ProcessRunner.RunAsync(
            "kittyclaw-cancelled-process-must-not-start",
            string.Empty,
            ct: cancellation.Token));
    }

    private static string Escape(string path) => path.Replace("'", "''");

    public void Dispose()
    {
        try { if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true); }
        catch { }
    }
}
