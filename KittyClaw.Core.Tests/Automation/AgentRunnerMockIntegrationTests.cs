using KittyClaw.Core.Services;
using KittyClaw.Core.Models;
using KittyClaw.Core.Tests.Helpers;
using KittyClaw.Core.Tests.Services;
using System.Security.Cryptography;
using Microsoft.Extensions.Logging.Abstractions;

namespace KittyClaw.Core.Tests.Automation;

// Finds KittyClaw.ClaudeMock/bin/**/claude(.exe) by walking up from the test assembly and sets
// KITTYCLAW_CLAUDE_BIN for the hermetic AgentRunner tests in this non-parallel collection.
[CollectionDefinition("MockClaude", DisableParallelization = true)]
public sealed class MockClaudeCollection : ICollectionFixture<MockClaudeBinFixture> { }

public sealed class MockClaudeBinFixture : IDisposable
{
    public MockClaudeBinFixture()
    {
        var exe = OperatingSystem.IsWindows() ? "claude.exe" : "claude";
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        for (int i = 0; i < 8 && dir is not null; i++, dir = dir.Parent)
        {
            var mockBin = Path.Combine(dir.FullName, "KittyClaw.ClaudeMock", "bin");
            if (!Directory.Exists(mockBin)) continue;
            var found = Directory.EnumerateFiles(mockBin, exe, SearchOption.AllDirectories).FirstOrDefault();
            if (found is not null)
            {
                Environment.SetEnvironmentVariable("KITTYCLAW_CLAUDE_BIN", found);
                return;
            }
        }
    }

    public void Dispose() => Environment.SetEnvironmentVariable("KITTYCLAW_CLAUDE_BIN", null);
}

[Collection("MockClaude")]
public class AgentRunnerMockIntegrationTests
{
    [Fact]
    public async Task Unreadable_project_vault_blocks_launch_with_specific_error()
    {
        using var tmp = new TempDir();
        var projects = new ProjectService(tmp.Path);
        var project = await projects.CreateProjectAsync("unreadable-vault");
        var workspace = projects.ResolveWorkspacePath(project);
        Directory.CreateDirectory(workspace);
        var vault = new ProjectSecretVault(tmp.Path, new RejectingSecretProtector());
        Directory.CreateDirectory(vault.VaultDirectory);
        var vaultPath = Path.Combine(vault.VaultDirectory, project.Slug + ".vault");
        await File.WriteAllBytesAsync(vaultPath, [1, 2, 3, 4]);

        var runner = new AgentRunner(new SessionRegistry(), new AgentRunRegistry(), new RunConcurrencyGate(1),
            NullLogger<AgentRunner>.Instance, projectSecrets: vault);
        var run = await runner.RunAsync(new AgentRunContext
        {
            ProjectSlug = project.Slug,
            WorkspacePath = workspace,
            AgentName = "test-agent",
            SkillFile = "(inline)",
            InlineSkillContent = "You are a test agent.",
            SessionScope = "chat",
            ConcurrencyGroup = $"chat:{project.Slug}:test-agent",
        }, CancellationToken.None);

        Assert.Equal(AgentRunStatus.Failed, run.Status);
        var events = run.SnapshotBuffer();
        Assert.Contains(events, e => e.Kind == "error" && e.Text.Contains("secret vault cannot be opened"));
        Assert.DoesNotContain(events, e => e.Text.Contains("Internal runner error"));
        Assert.DoesNotContain(events, e => e.Kind == "launch");
        Assert.Equal(new byte[] { 1, 2, 3, 4 }, await File.ReadAllBytesAsync(vaultPath));
    }

    private sealed class RejectingSecretProtector : IProjectSecretProtector
    {
        public byte ProtectorId => ProjectSecretProtectorIds.WindowsDpapi;
        public string DisplayName => "rejecting test protector";
        public byte[] Protect(byte[] plaintext) => throw new CryptographicException("sensitive failure");
        public byte[] Unprotect(byte[] ciphertext) => throw new CryptographicException("sensitive failure");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(7)]
    public async Task CodexMock_ReplaysExplicitPlanningFixtureAndPreservesExitCode(int exitCode)
    {
        using var tmp = new TempDir();
        var scenario = new[]
        {
            """{"type":"thread.started","thread_id":"mock-plan"}""",
            """{"_meta":{"write_file":{"path":"applied.txt","content":"targeted change"}}}""",
            """{"type":"item.completed","item":{"type":"agent_message","text":"custom workflow plan"}}""",
            System.Text.Json.JsonSerializer.Serialize(new { _meta = new { exit = exitCode } }),
        };
        await File.WriteAllLinesAsync(Path.Combine(tmp.Path, "workflow-plan.ndjson"), scenario);
        var start = new System.Diagnostics.ProcessStartInfo(ProcessLifecycleManager.ClaudeBinary)
        {
            WorkingDirectory = tmp.Path,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        start.ArgumentList.Add("exec");
        start.Environment["KITTYCLAW_MOCK_SCENARIOS_DIR"] = tmp.Path;
        start.Environment["KITTYCLAW_MOCK_SCENARIO"] = "workflow-plan";
        using var process = System.Diagnostics.Process.Start(start)!;
        process.StandardInput.Close();
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(15));
        Assert.Equal(exitCode, process.ExitCode);
        Assert.Contains("custom workflow plan", await output);
        Assert.Equal("", await error);
        Assert.Equal("targeted change", await File.ReadAllTextAsync(Path.Combine(tmp.Path, "applied.txt")));
    }

    [Fact]
    public void ExplicitClaudeBinaryOverride_IsObservedAfterAnEarlierResolution()
    {
        var original = Environment.GetEnvironmentVariable("KITTYCLAW_CLAUDE_BIN");
        Assert.False(string.IsNullOrWhiteSpace(original));

        _ = ProcessLifecycleManager.ClaudeBinary;

        var replacement = Path.GetTempFileName();
        try
        {
            Environment.SetEnvironmentVariable("KITTYCLAW_CLAUDE_BIN", replacement);

            Assert.Equal(replacement, ProcessLifecycleManager.ClaudeBinary);
        }
        finally
        {
            Environment.SetEnvironmentVariable("KITTYCLAW_CLAUDE_BIN", original);
            File.Delete(replacement);
        }
    }

    [Fact]
    public async Task PendingApproval_SuspendsProviderProcessUntilMatchingDecision()
    {
        Assert.True(OperatingSystem.IsWindows() || OperatingSystem.IsLinux() || OperatingSystem.IsMacOS());

        using var tmp = new TempDir();
        var projects = new ProjectService(tmp.Path);
        var project = await projects.CreateProjectAsync("approval-process-gate");
        var workspace = projects.ResolveWorkspacePath(project);
        Directory.CreateDirectory(workspace);

        var scenarioDir = Path.Combine(tmp.Path, "mock-scenarios");
        Directory.CreateDirectory(scenarioDir);
        await File.WriteAllTextAsync(Path.Combine(scenarioDir, "approval-effect.ndjson"), string.Join('\n', new[]
        {
            "{\"type\":\"system\",\"subtype\":\"init\",\"session_id\":\"{{session_id}}\",\"model\":\"mock\"}",
            "{\"_meta\":{\"delay_ms\":750}}",
            "{\"_meta\":{\"write_file\":{\"path\":\"protected-effect.txt\",\"content\":\"executed\"}}}",
            "{\"type\":\"result\",\"subtype\":\"success\",\"is_error\":false,\"duration_ms\":42,\"num_turns\":1}",
        }));
        TestSkillBuilder.Create(workspace, "test-agent", scenario: "approval-effect");

        var runs = new AgentRunRegistry();
        var runner = new AgentRunner(new SessionRegistry(), runs, new RunConcurrencyGate(1),
            NullLogger<AgentRunner>.Instance);
        var workflow = new ApprovalWorkflowService(new ApprovalRegistryService(projects), runs);
        var ctx = new AgentRunContext
        {
            ProjectSlug = project.Slug,
            WorkspacePath = workspace,
            AgentName = "test-agent",
            SkillFile = "test-agent/SKILL.md",
            MaxTurns = 1,
            TicketId = 169,
            Env = new Dictionary<string, string> { ["KITTYCLAW_MOCK_SCENARIOS_DIR"] = scenarioDir },
        };

        var runTask = runner.RunAsync(ctx, CancellationToken.None);
        AgentRun? active = null;
        for (var i = 0; i < 100 && active is null; i++)
        {
            active = runs.ActiveForProject(project.Slug).SingleOrDefault();
            if (active is null) await Task.Delay(20);
        }
        Assert.NotNull(active);

        var now = DateTime.UtcNow;
        await workflow.RegisterRequestAsync(project.Slug, new(
            "request-process-gate", "dedupe-process-gate", 1, "external_data_transfer", "publish",
            "network_destination", "https://example.test", "example.test", "Publish release artifact",
            "External transfer", "once", 300, "claude", "mock", "adapter-1", "enforce",
            active.RunId, 169, "test-agent", now, now.AddMinutes(5), "shell", "SHA256", "tool-call"));

        var effectPath = Path.Combine(workspace, "protected-effect.txt");
        await Task.Delay(1200);
        Assert.False(File.Exists(effectPath));
        Assert.False(runTask.IsCompleted);

        await workflow.DecideAsync(project.Slug, new(
            "decision-process-gate", "request-process-gate", ApprovalDecisionKind.AllowOnce,
            "owner", DateTime.UtcNow, DateTime.UtcNow.AddMinutes(5), "once", "approved", null));

        var run = await runTask.WaitAsync(TimeSpan.FromSeconds(15));
        Assert.Equal(AgentRunStatus.Completed, run.Status);
        Assert.Equal("executed", await File.ReadAllTextAsync(effectPath));
    }

    [Fact]
    public async Task DispatchedAgent_ReceivesStreamEventsFromMock()
    {
        using var tmp = new TempDir();
        var projects = new ProjectService(tmp.Path);
        var project = await projects.CreateProjectAsync("integration-test");
        var workspace = projects.ResolveWorkspacePath(project);
        Directory.CreateDirectory(workspace);

        TestSkillBuilder.Create(workspace, "test-agent", scenario: "default");

        var sessions = new SessionRegistry();
        var runs = new AgentRunRegistry();
        var gate = new RunConcurrencyGate(maxConcurrent: 1);
        var runner = new AgentRunner(sessions, runs, gate, NullLogger<AgentRunner>.Instance);

        var ctx = new AgentRunContext
        {
            ProjectSlug = project.Slug,
            WorkspacePath = workspace,
            AgentName = "test-agent",
            SkillFile = "test-agent/SKILL.md",
            MaxTurns = 1,
        };

        var run = await runner.RunAsync(ctx, CancellationToken.None);

        Assert.Equal(AgentRunStatus.Completed, run.Status);
        Assert.Equal(0, run.ExitCode);
        Assert.Contains(run.SnapshotBuffer(), e => e.Kind == "assistant");
    }

    [Fact]
    public async Task ChatSession_CompletesSuccessfully_WithInlineSkill()
    {
        // Regression: chat sessions must NOT pass --remote-control to the claude CLI.
        // When an automation and a chat session share the same workspace, --remote-control
        // creates IPC files (payload.json) in the CWD that the chat process would pick up
        // instead of reading its own prompt from stdin.
        using var tmp = new TempDir();
        var projects = new ProjectService(tmp.Path);
        var project = await projects.CreateProjectAsync("chat-test");
        var workspace = projects.ResolveWorkspacePath(project);
        Directory.CreateDirectory(workspace);

        var runner = new AgentRunner(new SessionRegistry(), new AgentRunRegistry(), new RunConcurrencyGate(1),
            NullLogger<AgentRunner>.Instance);

        var ctx = new AgentRunContext
        {
            ProjectSlug = project.Slug,
            WorkspacePath = workspace,
            AgentName = "test-agent",
            SkillFile = "(inline)",
            InlineSkillContent = "You are a test agent. <!--scenario:default-->",
            ExtraContext = "Hello",
            MaxTurns = 1,
            SessionScope = "chat",
            ConcurrencyGroup = $"chat:{project.Slug}:test-agent",
            RetryOnResumeFailure = true,
        };

        var run = await runner.RunAsync(ctx, CancellationToken.None);

        Assert.Equal(AgentRunStatus.Completed, run.Status);
        Assert.Equal(0, run.ExitCode);
    }

    [Fact]
    public async Task NoTicketChat_UsesMaintenanceWorktree_AndQueuesEverySafeProjectChange()
    {
        using var tmp = new TempDir();
        var repository = ProjectWorktreeSettingsTests.CreateRepository(tmp.Path, "integration");
        var projects = new ProjectService(Path.Combine(tmp.Path, "data"));
        var project = await projects.CreateProjectAsync("isolated-chat");
        await projects.UpdateProjectAsync(project.Slug, repository);
        await projects.UpdateProjectAsync(project.Slug, null,
            worktreesEnabled: true, integrationBranch: "integration");
        var tickets = new TicketService(projects);
        var worktrees = new TicketWorktreeService(projects, tickets);
        var queue = new WorktreeMergeQueueService(projects, worktrees);
        var router = new DurableWriteRouter(projects, worktrees, queue);

        var scenarioDir = Path.Combine(tmp.Path, "mock-scenarios");
        Directory.CreateDirectory(scenarioDir);
        await File.WriteAllTextAsync(Path.Combine(scenarioDir, "chat-write.ndjson"), string.Join('\n', new[]
        {
            "{\"type\":\"system\",\"subtype\":\"init\",\"session_id\":\"{{session_id}}\",\"model\":\"mock\"}",
            "{\"_meta\":{\"write_file\":{\"path\":\"chat-output.txt\",\"content\":\"preserved\"}}}",
            "{\"type\":\"result\",\"subtype\":\"success\",\"is_error\":false,\"duration_ms\":42,\"num_turns\":1}",
        }));
        var runs = new AgentRunRegistry();
        var runner = new AgentRunner(new SessionRegistry(Path.Combine(tmp.Path, "session-data")), runs, new RunConcurrencyGate(1),
            NullLogger<AgentRunner>.Instance, worktrees: worktrees, durableWrites: router);
        var ctx = new AgentRunContext
        {
            ProjectSlug = project.Slug,
            WorkspacePath = repository,
            AgentName = "test-agent",
            SkillFile = "(inline)",
            InlineSkillContent = "You are a test agent. <!--scenario:chat-write-->",
            ExtraContext = "Create the file",
            MaxTurns = 1,
            SessionScope = "chat",
            ConcurrencyGroup = $"chat:{project.Slug}:test-agent",
            Env = new Dictionary<string, string> { ["KITTYCLAW_MOCK_SCENARIOS_DIR"] = scenarioDir },
        };

        var run = await runner.RunAsync(ctx, CancellationToken.None);

        Assert.Equal(AgentRunStatus.Completed, run.Status);
        Assert.NotEqual(repository, run.WorkingDirectory);
        Assert.False(File.Exists(Path.Combine(repository, "chat-output.txt")));
        Assert.Empty(Git(repository, "status", "--porcelain"));
        var request = Assert.Single(await queue.ListAsync(project.Slug));
        Assert.Equal(WorktreeMergeStatus.Pending, request.Status);
        Assert.Empty(Git(request.WorktreePath, "status", "--porcelain"));

        var integrated = await queue.ProcessNextAsync(project.Slug, CancellationToken.None);

        Assert.Equal(WorktreeMergeStatus.Completed, integrated!.Status);
        // Since the integration/synchronization split, integration only advances the durable tip;
        // the local checkout catches up during the dedicated synchronization step.
        Assert.False(File.Exists(Path.Combine(repository, "chat-output.txt")));
        var synchronized = await queue.SynchronizeNextAsync(project.Slug, CancellationToken.None);
        Assert.Equal(LocalCheckoutSyncStatus.Completed, synchronized!.SyncStatus);
        Assert.Equal("preserved", await File.ReadAllTextAsync(Path.Combine(repository, "chat-output.txt")));
        Assert.Empty(Git(repository, "status", "--porcelain"));
    }

    [Fact]
    public async Task ScenarioWithErrorExit_MarksRunAsFailed()
    {
        using var tmp = new TempDir();
        var projects = new ProjectService(tmp.Path);
        var project = await projects.CreateProjectAsync("error-test");
        var workspace = projects.ResolveWorkspacePath(project);
        Directory.CreateDirectory(workspace);

        TestSkillBuilder.Create(workspace, "test-agent", scenario: "error-exit");

        var runner = new AgentRunner(new SessionRegistry(), new AgentRunRegistry(), new RunConcurrencyGate(1),
            NullLogger<AgentRunner>.Instance);

        var ctx = new AgentRunContext
        {
            ProjectSlug = project.Slug,
            WorkspacePath = workspace,
            AgentName = "test-agent",
            SkillFile = "test-agent/SKILL.md",
            MaxTurns = 1,
        };

        var run = await runner.RunAsync(ctx, CancellationToken.None);

        Assert.Equal(AgentRunStatus.Failed, run.Status);
        Assert.Equal(1, run.ExitCode);
    }

    private static string Git(string cwd, params string[] args)
    {
        var info = new System.Diagnostics.ProcessStartInfo("git")
        {
            WorkingDirectory = cwd,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        foreach (var arg in args) info.ArgumentList.Add(arg);
        using var process = System.Diagnostics.Process.Start(info)!;
        var output = process.StandardOutput.ReadToEnd();
        var error = process.StandardError.ReadToEnd();
        process.WaitForExit();
        Assert.Equal(0, process.ExitCode);
        Assert.True(string.IsNullOrWhiteSpace(error), error);
        return output;
    }

    // Regression for ticket #221: claude (Node) can emit its terminal `result` event yet never
    // exit, because the agent left a child process alive (e.g. qa-tester backgrounding an isolated
    // test server) that keeps the runtime from terminating. WaitForExitAsync would then block
    // forever and the run would stay Running indefinitely (the spinner that never stops). The
    // ResultExitGrace watchdog must force-kill the tree shortly after the result and complete the
    // run instead of hanging.
    [Fact]
    public async Task ResultEmittedButProcessNeverExits_CompletesViaWatchdog()
    {
        using var tmp = new TempDir();
        var projects = new ProjectService(tmp.Path);
        var project = await projects.CreateProjectAsync("hang-test");
        var workspace = projects.ResolveWorkspacePath(project);
        Directory.CreateDirectory(workspace);

        // Scenario: emit a success result, then "hang" via a 10-minute delay so the mock process
        // stays alive long past its result (standing in for a backgrounded child keeping it alive).
        var scenarioDir = Path.Combine(tmp.Path, "mock-scenarios");
        Directory.CreateDirectory(scenarioDir);
        await File.WriteAllTextAsync(Path.Combine(scenarioDir, "result-then-hang.ndjson"), string.Join('\n', new[]
        {
            "{\"type\":\"system\",\"subtype\":\"init\",\"session_id\":\"{{session_id}}\",\"model\":\"mock\"}",
            "{\"type\":\"assistant\",\"message\":{\"role\":\"assistant\",\"content\":[{\"type\":\"text\",\"text\":\"Work done. Posting verdict.\"}]}}",
            "{\"type\":\"result\",\"subtype\":\"success\",\"is_error\":false,\"duration_ms\":42,\"num_turns\":1}",
            "{\"_meta\":{\"delay_ms\":600000}}",
        }));

        TestSkillBuilder.Create(workspace, "test-agent", scenario: "result-then-hang");

        var runner = new AgentRunner(new SessionRegistry(), new AgentRunRegistry(), new RunConcurrencyGate(1),
            NullLogger<AgentRunner>.Instance)
        {
            ResultExitGrace = TimeSpan.FromSeconds(1), // don't wait the full 15s in the test
        };

        var ctx = new AgentRunContext
        {
            ProjectSlug = project.Slug,
            WorkspacePath = workspace,
            AgentName = "test-agent",
            SkillFile = "test-agent/SKILL.md",
            MaxTurns = 1,
            Env = new Dictionary<string, string> { ["KITTYCLAW_MOCK_SCENARIOS_DIR"] = scenarioDir },
        };

        // The run must finish well within the mock's 10-minute hang; a 30s budget proves the
        // watchdog fired rather than the test merely waiting out the mock.
        var run = await runner.RunAsync(ctx, CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(30));

        Assert.Equal(AgentRunStatus.Completed, run.Status);
        Assert.Equal(0, run.ExitCode);
        Assert.Contains(run.SnapshotBuffer(), e => e.Kind == "result");
    }
}
