namespace KittyClaw.Core.Automation;

/// <summary>
/// Estimates provider cost when a CLI reports token usage but no monetary total.
/// Rates are deliberately explicit and versioned: unknown models remain unpriced rather
/// than silently inheriting a possibly incorrect family rate. Provider-reported costs
/// always take precedence in the stream adapters.
/// </summary>
public static class ModelCostEstimator
{
    public const string RateCardVersion = "2026-12-17";

    public static bool TryEstimate(
        string? model,
        int inputTokens,
        int outputTokens,
        int cacheReadTokens,
        int cacheWriteTokens,
        out decimal costUsd,
        bool requestContext = false)
    {
        costUsd = 0m;
        if (string.IsNullOrWhiteSpace(model)) return false;

        var normalized = model.Trim();
        if (normalized.StartsWith("codex:", StringComparison.OrdinalIgnoreCase))
            normalized = normalized["codex:".Length..];
        if (normalized.StartsWith("mistral:", StringComparison.OrdinalIgnoreCase))
            normalized = normalized["mistral:".Length..];
        if (normalized.StartsWith("deepseek:", StringComparison.OrdinalIgnoreCase))
            normalized = normalized["deepseek:".Length..];
        if (normalized.StartsWith("claude:", StringComparison.OrdinalIgnoreCase))
            normalized = normalized["claude:".Length..];

        Rates? rates = normalized.ToLowerInvariant() switch
        {
            // https://docs.typesafe.ai/models, verified 2026-10-22: input only, output is free.
            "jev-1.13.0" or "jev-1.14.0" => new(0.042m, 0m, 0m, 0m),
            // https://developers.openai.com/api/docs/pricing (standard, 30-minute writes).
            "gpt-6.3-astra" => new(8m, 40m, 0.4m, 10m),
            "gpt-6.2-astra" => new(8m, 40m, 0.4m, 10m),
            "gpt-6.2-sol" => new(2m, 10m, 0.1m, 2.5m),
            "gpt-6-astra" => new(10m, 50m, 1m, 12.5m),
            "gpt-6.1-sol" => new(2m, 10m, 0.1m, 2.5m),
            "gpt-6.1-terra" => new(1m, 5m, 0.05m, 1.25m),
            "gpt-6-sol" => new(2m, 10m, 0.2m, 2.5m),
            "gpt-6-luna" => new(0.1m, 0.5m, 0.01m, 0.125m),
            "gpt-5.6-sol" => new(5m, 30m, 0.5m, 6.25m),
            "gpt-5.6-terra" => new(2m, 12m, 0.2m, 2.5m),
            "gpt-5.6-luna" => new(0.2m, 1.2m, 0.02m, 0.25m),
            "gpt-5.5" => new(5m, 30m, 0.5m, 6.25m),
            "gpt-5.4" => new(2.5m, 15m, 0.25m, 3.125m),
            // https://docs.x.ai/developers/pricing
            "grok-4.7" or "grok-4.6" => new(2m, 6m, 0.5m, 2m),
            "grok-4.5" or "grok-4.5-latest" => new(2m, 6m, 0.3m, 2m),
            "grok-4.3" => new(1.25m, 2.5m, 0.2m, 1.25m),
            "grok-build-0.1" => new(1m, 2m, 0.2m, 1m),
            // Current standard Mistral rates: https://docs.mistral.ai/inference/pricing
            "zai-glm-5-4" or "zai-glm-5-3" => new(1.4m, 4.4m, 0.14m, 1.4m),
            "zai-glm-5-3-flash" => new(0.15m, 0.5m, 0.03m, 0.15m),
            "mistral-large-4" or "mistral-large-4-0" => new(0.7m, 2.1m, 0.07m, 0.7m),
            // Legacy Vibe selections. Large 3 uses historical prices (see docs/cost-reporting.md).
            "mistral-large-3" or "mistral-large-2512" => new(0.5m, 1.5m, 0.05m, 0.5m),
            "mistral-medium-latest" => new(1.5m, 7.5m, 0.15m, 1.5m),
            "mistral-medium-3.5" or "mistral-medium-3-5" => new(1.5m, 7.5m, 0.15m, 1.5m),
            "devstral-small" or "devstral-small-latest" => new(0.1m, 0.3m, 0.01m, 0.1m),
            // https://api-docs.deepseek.com/quick_start/pricing/ (peak ceiling;
            // usage summaries do not identify the time of each request).
            "deepseek-v4-pro" or "deepseek-v4-pro[1m]" => new(1.32m, 3.96m, 0.044m, 1.32m),
            "deepseek-flash" or "deepseek-v4-flash" => new(0.3m, 1.2m, 0.006m, 0.3m),
            // https://platform.claude.com/docs/en/about-claude/pricing (5-minute writes).
            "claude-fable-5-2" => new(8m, 40m, 0.2m, 10m),
            "claude-fable-5-1" => new(10m, 50m, 0.25m, 12.5m),
            "claude-opus-5-5" => new(4m, 20m, 0.2m, 5m),
            "claude-opus-4-8" => new(5m, 25m, 0.5m, 6.25m),
            "claude-sonnet-5-5" => new(2m, 10m, 0.1m, 2.5m),
            "claude-sonnet-4-6" => new(3m, 15m, 0.3m, 3.75m),
            "claude-haiku-5-5" => new(0.1m, 0.5m, 0.01m, 0.125m),
            "claude-haiku-4-5" => new(1m, 5m, 0.1m, 1.25m),
            _ => null,
        };
        if (rates is null) return false;

        var inputContext = (long)inputTokens + cacheReadTokens + cacheWriteTokens;
        // Only individual requests establish a long-context tier; never infer it from run totals.
        if (requestContext && (normalized.StartsWith("gpt-6", StringComparison.OrdinalIgnoreCase)
                               || normalized.StartsWith("gpt-5.6", StringComparison.OrdinalIgnoreCase))
            && inputContext > 272_000)
            rates = new(rates.Value.Input * 2m, rates.Value.Output * 1.5m,
                rates.Value.CacheRead * 2m, rates.Value.CacheWrite * 2m);
        if (normalized.Equals("claude-haiku-5-5", StringComparison.OrdinalIgnoreCase) && inputContext > 100_000)
            rates = rates.Value.Scale(5m);
        if (normalized.StartsWith("grok-", StringComparison.OrdinalIgnoreCase) && inputContext >= 200_000)
            rates = rates.Value.Scale(2m);

        costUsd = (
            inputTokens * rates.Value.Input
            + outputTokens * rates.Value.Output
            + cacheReadTokens * rates.Value.CacheRead
            + cacheWriteTokens * rates.Value.CacheWrite) / 1_000_000m;
        return true;
    }

    private readonly record struct Rates(decimal Input, decimal Output, decimal CacheRead, decimal CacheWrite)
    {
        public Rates Scale(decimal factor) =>
            new(Input * factor, Output * factor, CacheRead * factor, CacheWrite * factor);
    }
}
