using KittyClaw.Core.Services;

namespace KittyClaw.Core.Automation;

/// <summary>Best-effort onboarding probes for Git and every external agent provider.</summary>
public sealed class AgentCliReadinessService
{
    private static readonly TimeSpan ProbeTimeout = TimeSpan.FromSeconds(5);
    private readonly Func<string> _resolveClaude;
    private readonly Func<string?> _resolveCodex;
    private readonly Func<string?> _resolveGrok;
    private readonly Func<string?> _resolveMistral;
    private readonly Func<string?> _resolveCopilot;
    private readonly Func<string, string, TimeSpan, Task<bool>> _probe;
    private readonly TimeSpan _probeTimeout;
    private readonly bool _refreshCodexDetection;

    public AgentCliReadinessService()
        : this(
            () => ProcessLifecycleManager.ClaudeBinary,
            () => CodexCli.Binary,
            () => GrokCli.Binary,
            () => MistralCli.Binary,
            () => CopilotCli.Binary,
            ProbeProcessAsync,
            ProbeTimeout,
            refreshCodexDetection: true)
    {
    }

    internal AgentCliReadinessService(
        Func<string> resolveClaude,
        Func<string?> resolveCodex,
        Func<string?> resolveGrok,
        Func<string?> resolveMistral,
        Func<string?> resolveCopilot,
        Func<string, string, TimeSpan, Task<bool>> probe,
        TimeSpan? probeTimeout = null,
        bool refreshCodexDetection = false)
    {
        _resolveClaude = resolveClaude;
        _resolveCodex = resolveCodex;
        _resolveGrok = resolveGrok;
        _resolveMistral = resolveMistral;
        _resolveCopilot = resolveCopilot;
        _probe = probe;
        _probeTimeout = probeTimeout ?? ProbeTimeout;
        _refreshCodexDetection = refreshCodexDetection;
    }

    public async Task<CliReadiness> ProbeAsync()
    {
        // A provider installed after startup must be discoverable by Check again.
        if (_refreshCodexDetection) CodexCli.RefreshDetection();
        var git = ProbeSafelyAsync(() => "git", "--version");
        var claude = ProbeSafelyAsync(_resolveClaude, "--version");
        var codex = ProbeSafelyAsync(_resolveCodex, "--version");
        var grok = ProbeSafelyAsync(_resolveGrok, "--version");
        var mistral = ProbeSafelyAsync(_resolveMistral, "--version");
        var copilot = ProbeSafelyAsync(_resolveCopilot, "--version");
        var ollama = ProbeSafelyAsync(() => "ollama", "--version");
        await Task.WhenAll(git, claude, codex, grok, mistral, copilot, ollama);
        // Isolated QA instances restrict provider readiness to the mock-backed ones so
        // first-run provider selection stays deterministic on developer machines.
        var allowList = Environment.GetEnvironmentVariable("KITTYCLAW_PROVIDER_ALLOWLIST")?
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        bool Allowed(string provider, bool probed) => probed && (allowList is null || allowList.Contains(provider));
        return new CliReadiness(git.Result,
            Allowed("claude", claude.Result),
            Allowed("codex", codex.Result),
            Allowed("grok", grok.Result),
            Allowed("mistral", mistral.Result),
            Allowed("ollama", ollama.Result),
            Allowed("copilot", copilot.Result));
    }

    private async Task<bool> ProbeSafelyAsync(Func<string?> resolve, string arguments)
    {
        try
        {
            var binary = await Task.Run(resolve).WaitAsync(_probeTimeout);
            return !string.IsNullOrWhiteSpace(binary)
                && await _probe(binary, arguments, _probeTimeout).WaitAsync(_probeTimeout);
        }
        catch
        {
            return false;
        }
    }

    private static async Task<bool> ProbeProcessAsync(string binary, string arguments, TimeSpan timeout)
    {
        try
        {
            var result = await ProcessRunner.RunAsync(binary, arguments, null, timeout);
            return result.Success;
        }
        catch
        {
            return false;
        }
    }
}

public sealed record CliReadiness(bool Git, bool Claude, bool Codex, bool Grok, bool Mistral, bool Ollama, bool Copilot)
{
    public bool HasAgentProvider => Claude || Codex || Grok || Mistral || Copilot;
    public bool Ready => Git && HasAgentProvider;
}
