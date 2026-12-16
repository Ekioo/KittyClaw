using KittyClaw.Core.Automation;

namespace KittyClaw.Core.Tests.Automation;

public sealed class ModelCostEstimatorTests
{
    [Theory]
    [InlineData("codex:gpt-6.1-terra", 1, 5, 0.05, 1.25)]
    [InlineData("codex:gpt-6.3-astra", 8, 40, 0.4, 10)]
    [InlineData("codex:gpt-6.2-astra", 8, 40, 0.4, 10)]
    [InlineData("codex:gpt-6.2-sol", 2, 10, 0.1, 2.5)]
    [InlineData("gpt-5.6-sol", 5, 30, 0.5, 6.25)]
    [InlineData("codex:gpt-5.6-terra", 2, 12, 0.2, 2.5)]
    [InlineData("gpt-5.6-luna", 0.2, 1.2, 0.02, 0.25)]
    [InlineData("codex:gpt-5.5", 5, 30, 0.5, 6.25)]
    [InlineData("gpt-5.4", 2.5, 15, 0.25, 3.125)]
    public void OpenAiRates_AreAppliedPerTokenClass(
        string model, double input, double output, double cacheRead, double cacheWrite)
    {
        Assert.True(ModelCostEstimator.TryEstimate(
            model, 1_000_000, 1_000_000, 1_000_000, 1_000_000, out var cost));

        Assert.Equal((decimal)(input + output + cacheRead + cacheWrite), cost);
    }

    [Theory]
    [InlineData("codex:gpt-6.3-astra", 4.952016)]
    [InlineData("codex:gpt-5.6-sol", 3.45)]
    public void OpenAiLongContext_UsesRequestTier(string model, double expected)
    {
        var input = model.Contains("6.3") ? 272_001 : 300_000;
        Assert.True(ModelCostEstimator.TryEstimate(model,
            input, 10_000, 0, 0, out var cost, requestContext: true));
        Assert.Equal((decimal)expected, cost);
    }

    [Fact]
    public void Grok45_LongContext_DoublesRates()
    {
        Assert.True(ModelCostEstimator.TryEstimate(
            "grok-4.5", 200_000, 10_000, 0, 0, out var cost));

        Assert.Equal(0.92m, cost);
    }

    [Fact]
    public void GrokBuild01_UsesItsOwnRateCard()
    {
        Assert.True(ModelCostEstimator.TryEstimate(
            "grok-build-0.1", 100_000, 10_000, 50_000, 0, out var cost));

        Assert.Equal(0.13m, cost);
    }

    [Theory]
    [InlineData("grok-4.7")]
    [InlineData("grok-4.6")]
    public void CurrentGrokModels_PriceCachedInputAndLongContext(string model)
    {
        Assert.True(ModelCostEstimator.TryEstimate(
            model, 100_000, 10_000, 50_000, 0, out var shortCost));
        Assert.Equal(0.285m, shortCost);
        Assert.True(ModelCostEstimator.TryEstimate(
            model, 150_000, 10_000, 50_000, 0, out var longCost));
        Assert.Equal(0.77m, longCost);
    }

    [Fact]
    public void Grok43_UsesItsPublishedRates()
    {
        Assert.True(ModelCostEstimator.TryEstimate(
            "grok-4.3", 100_000, 10_000, 50_000, 0, out var shortCost));
        Assert.Equal(0.16m, shortCost);
        Assert.True(ModelCostEstimator.TryEstimate(
            "grok-4.3", 150_000, 10_000, 50_000, 0, out var longCost));
        Assert.Equal(0.445m, longCost);
    }

    [Theory]
    [InlineData("mistral:mistral-large-3")]
    [InlineData("mistral-large-2512")]
    public void LegacyLarge3_UsesHistoricalRates(string model)
    {
        Assert.True(ModelCostEstimator.TryEstimate(model, 100_000, 10_000, 50_000, 1_000, out var cost));
        Assert.Equal(0.068m, cost);
    }

    [Theory]
    [InlineData("mistral:mistral-large-4-0", 3.57)]
    [InlineData("mistral:mistral-large-4", 3.57)]
    [InlineData("mistral:mistral-medium-3.5", 10.65)]
    [InlineData("mistral:devstral-small", 0.51)]
    [InlineData("mistral:zai-glm-5-3", 7.34)]
    [InlineData("mistral:zai-glm-5-4", 7.34)]
    [InlineData("mistral:zai-glm-5-3-flash", 0.83)]
    [InlineData("mistral:mistral-medium-latest", 10.65)]
    public void MistralVibeAliases_UseOfficialRateCard(string model, double expected)
    {
        Assert.True(ModelCostEstimator.TryEstimate(
            model, 1_000_000, 1_000_000, 1_000_000, 1_000_000, out var cost));
        Assert.Equal((decimal)expected, cost);
    }

    [Theory]
    [InlineData("deepseek:deepseek-v4-pro[1m]", 6.644)]
    [InlineData("deepseek:deepseek-v4-flash", 1.806)]
    [InlineData("deepseek:deepseek-flash", 1.806)]
    public void DeepSeekV4Models_UseOfficialRateCard(string model, double expected)
    {
        Assert.True(ModelCostEstimator.TryEstimate(
            model, 1_000_000, 1_000_000, 1_000_000, 1_000_000, out var cost));
        Assert.Equal((decimal)expected, cost);
    }

    [Fact]
    public void ClaudeHaiku_ContextThresholdIncludesCachedInput()
    {
        Assert.True(ModelCostEstimator.TryEstimate("claude:claude-haiku-5-5",
            50_000, 10_000, 50_000, 0, out var shortCost));
        Assert.Equal(0.0105m, shortCost);
        Assert.True(ModelCostEstimator.TryEstimate("claude:claude-haiku-5-5",
            50_001, 10_000, 50_000, 0, out var longCost));
        Assert.Equal(0.0525005m, longCost);
    }

    [Theory]
    [InlineData("claude-fable-5-2", 58.2)]
    [InlineData("claude-fable-5-1", 72.75)]
    [InlineData("claude:claude-opus-5-5", 29.2)]
    [InlineData("claude-opus-4-8", 36.75)]
    [InlineData("claude-sonnet-5-5", 14.6)]
    [InlineData("claude-sonnet-4-6", 22.05)]
    [InlineData("claude-haiku-4-5", 7.35)]
    public void ClaudeRates_PriceAllTokenClasses(string model, double expected)
    {
        Assert.True(ModelCostEstimator.TryEstimate(model,
            1_000_000, 1_000_000, 1_000_000, 1_000_000, out var cost));
        Assert.Equal((decimal)expected, cost);
    }

    [Fact]
    public void UnknownModel_IsNotGuessed()
    {
        Assert.False(ModelCostEstimator.TryEstimate(
            "future-model", 1_000, 1_000, 0, 0, out var cost));
        Assert.Equal(0m, cost);
    }
}
