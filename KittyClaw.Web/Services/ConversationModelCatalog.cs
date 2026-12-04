using System.Text.Json;
using System.Text.Json.Serialization;
using KittyClaw.Core.Automation;
using KittyClaw.Core.Services;

namespace KittyClaw.Web.Services;

public sealed class ConversationModelCatalog(ProjectService projects, HttpClient http)
{
    public async Task<IReadOnlyList<ModelGroup>> LoadAsync(string slug)
    {
        var project = await projects.GetProjectAsync(slug);
        var ollama = LoadOllamaModelsAsync(project?.LocalModelBaseUrl);
        var grok = GrokCli.ListModelsAsync();
        var codex = CodexCli.ListModelsAsync();
        var mistral = MistralCli.ListModelsAsync();
        var deepSeek = DeepSeekModelCatalog.ListModelsAsync();
        var copilot = CopilotCli.ListModelsAsync();
        await Task.WhenAll(ollama, grok, codex, mistral, deepSeek, copilot);
        return ModelGroups.Build(await grok, await codex, await mistral, await deepSeek, await copilot, await ollama);
    }

    public async Task<IReadOnlyList<string>> LoadOllamaModelsAsync(string? baseUrl)
    {
        if (string.IsNullOrWhiteSpace(baseUrl)) return [];

        try
        {
            var body = await http.GetFromJsonAsync<OllamaTagsResponse>($"{baseUrl.TrimEnd('/')}/api/tags");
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
