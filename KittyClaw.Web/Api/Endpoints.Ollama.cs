using KittyClaw.Core.Services;
using KittyClaw.Web.Services;

namespace KittyClaw.Web.Api;

public static partial class Endpoints
{
    private static void MapOllama(RouteGroupBuilder api)
    {
        api.MapGet("/projects/{slug}/ollama-models", async (
            string slug, ProjectService ps, ConversationModelCatalog catalog, bool refresh = false) =>
        {
            var project = await ps.GetProjectAsync(slug);
            if (project is null) return Results.NotFound();
            var models = refresh
                ? await catalog.RefreshOllamaModelsAsync(project.LocalModelBaseUrl)
                : await catalog.GetOllamaModelsAsync(project.LocalModelBaseUrl);
            return Results.Ok(models);
        }).WithTags("Ollama");
    }
}
