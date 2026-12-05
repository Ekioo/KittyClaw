using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Serialization;
using KittyClaw.Core.Automation;
using KittyClaw.Core.Services;

namespace KittyClaw.Web.Services;

public sealed class ConversationModelCatalog(
    ProjectService projects,
    IHttpClientFactory clients,
    StartupWorkGate startup,
    IHostApplicationLifetime lifetime,
    ILogger<ConversationModelCatalog> logger) : BackgroundService
{
    private readonly TaskCompletionSource<IReadOnlyList<ModelGroup>> _providers =
        new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly ConcurrentDictionary<string, Lazy<Task<IReadOnlyList<string>>>> _ollama = new();

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await startup.WaitAsync(stoppingToken);
            stoppingToken.ThrowIfCancellationRequested();
            var ollama = (await ReadConfiguredOllamaUrlsAsync()).Select(GetOllamaModelsAsync).ToArray();
            _providers.TrySetResult(await DiscoverProvidersAsync());
            await Task.WhenAll(ollama);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Could not initialize the conversation model catalog");
        }
        finally
        {
            _providers.TrySetResult([]);
        }
    }

    public async Task<IReadOnlyList<ModelGroup>> LoadAsync(string slug)
    {
        var groups = await _providers.Task;
        if (groups.Count == 0 || _ollama.IsEmpty) return groups;

        var baseUrl = Normalize(await projects.GetLocalModelBaseUrlAsync(slug));
        if (baseUrl is null || !_ollama.TryGetValue(baseUrl, out var discovery)) return groups;

        var models = await discovery.Value;
        return models.Count == 0 ? groups : groups.Select(group =>
            group.Label == ModelGroups.OllamaLabel ? group with { Models = models } : group).ToArray();
    }

    public Task<IReadOnlyList<string>> GetOllamaModelsAsync(string? baseUrl)
    {
        var url = Normalize(baseUrl);
        if (url is null) return Task.FromResult<IReadOnlyList<string>>([]);
        return _ollama.GetOrAdd(url, key => new(() => DiscoverOllamaModelsAsync(key))).Value;
    }

    public Task<IReadOnlyList<string>> RefreshOllamaModelsAsync(string? baseUrl)
    {
        var url = Normalize(baseUrl);
        if (url is null) return Task.FromResult<IReadOnlyList<string>>([]);
        var refresh = new Lazy<Task<IReadOnlyList<string>>>(() => DiscoverOllamaModelsAsync(url));
        _ollama[url] = refresh;
        return refresh.Value;
    }

    private async Task<IReadOnlyList<string>> ReadConfiguredOllamaUrlsAsync()
    {
        try
        {
            return await projects.ListLocalModelBaseUrlsAsync();
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Could not read the configured Ollama endpoints during startup");
            return [];
        }
    }

    private static async Task<IReadOnlyList<ModelGroup>> DiscoverProvidersAsync()
    {
        var grok = GrokCli.ListModelsAsync();
        var codex = CodexCli.ListModelsAsync();
        var mistral = MistralCli.ListModelsAsync();
        var deepSeek = DeepSeekModelCatalog.ListModelsAsync();
        var copilot = CopilotCli.ListModelsAsync();
        await Task.WhenAll(grok, codex, mistral, deepSeek, copilot);
        return ModelGroups.Build(await grok, await codex, await mistral, await deepSeek, await copilot, []);
    }

    private static string? Normalize(string? baseUrl) =>
        string.IsNullOrWhiteSpace(baseUrl) ? null : baseUrl.Trim().TrimEnd('/');

    private async Task<IReadOnlyList<string>> DiscoverOllamaModelsAsync(string baseUrl)
    {
        try
        {
            using var http = clients.CreateClient(nameof(ConversationModelCatalog));
            var body = await http.GetFromJsonAsync<OllamaTagsResponse>($"{baseUrl}/api/tags", lifetime.ApplicationStopping);
            return body?.Models?.OfType<OllamaModel>().Select(m => m.Name)
                .Where(n => !string.IsNullOrWhiteSpace(n)).ToArray() ?? [];
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException
            or NotSupportedException or InvalidOperationException or UriFormatException)
        {
            return [];
        }
    }

    private sealed record OllamaTagsResponse([property: JsonPropertyName("models")] List<OllamaModel>? Models);
    private sealed record OllamaModel([property: JsonPropertyName("name")] string Name);
}
