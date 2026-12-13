using KittyClaw.Core.Services;
using System.Security.Cryptography;
using System.Text.Json;

namespace KittyClaw.Web.Api;

public static partial class Endpoints
{
    private static void MapProjectSecrets(RouteGroupBuilder api)
    {
        api.MapGet("/projects/{slug}/secrets", async (
            string slug, ProjectService projects, ProjectSecretVault vault, CancellationToken ct) =>
        {
            if (await projects.GetProjectAsync(slug) is null) return Results.NotFound();
            try
            {
                return Results.Ok(await vault.ListAsync(slug, ct));
            }
            catch (PlatformNotSupportedException ex) { return await VaultUnavailableAsync(slug, vault, ct, ex.Message); }
            catch (ProjectSecretProtectionUnavailableException ex) { return await VaultUnavailableAsync(slug, vault, ct, ex.Message); }
            catch (CryptographicException) { return await VaultUnavailableAsync(slug, vault, ct); }
            catch (InvalidDataException) { return await VaultUnavailableAsync(slug, vault, ct); }
            catch (JsonException) { return await VaultUnavailableAsync(slug, vault, ct); }
        }).WithTags("Project secrets");

        api.MapPut("/projects/{slug}/secrets/{name}", async (
            string slug, string name, SaveProjectSecretRequest request,
            ProjectService projects, ProjectSecretVault vault, CancellationToken ct) =>
        {
            if (await projects.GetProjectAsync(slug) is null) return Results.NotFound();
            try
            {
                await vault.SetAsync(slug, name, request.Value, ct);
                var metadata = (await vault.ListAsync(slug, ct))
                    .Single(item => string.Equals(item.Name, name, StringComparison.OrdinalIgnoreCase));
                return Results.Ok(metadata);
            }
            catch (ArgumentException ex) { return Results.BadRequest(new { error = ex.Message }); }
            catch (PlatformNotSupportedException ex) { return await VaultUnavailableAsync(slug, vault, ct, ex.Message); }
            catch (ProjectSecretProtectionUnavailableException ex) { return await VaultUnavailableAsync(slug, vault, ct, ex.Message); }
            catch (CryptographicException) { return await VaultUnavailableAsync(slug, vault, ct); }
            catch (InvalidDataException) { return await VaultUnavailableAsync(slug, vault, ct); }
            catch (JsonException) { return await VaultUnavailableAsync(slug, vault, ct); }
        }).WithTags("Project secrets");

        api.MapDelete("/projects/{slug}/secrets/{name}", async (
            string slug, string name, ProjectService projects, ProjectSecretVault vault, CancellationToken ct) =>
        {
            if (await projects.GetProjectAsync(slug) is null) return Results.NotFound();
            try
            {
                return await vault.DeleteAsync(slug, name, ct) ? Results.NoContent() : Results.NotFound();
            }
            catch (ArgumentException ex) { return Results.BadRequest(new { error = ex.Message }); }
            catch (PlatformNotSupportedException ex) { return await VaultUnavailableAsync(slug, vault, ct, ex.Message); }
            catch (ProjectSecretProtectionUnavailableException ex) { return await VaultUnavailableAsync(slug, vault, ct, ex.Message); }
            catch (CryptographicException) { return await VaultUnavailableAsync(slug, vault, ct); }
            catch (InvalidDataException) { return await VaultUnavailableAsync(slug, vault, ct); }
            catch (JsonException) { return await VaultUnavailableAsync(slug, vault, ct); }
        }).WithTags("Project secrets");
    }

    private static async Task<IResult> VaultUnavailableAsync(
        string slug, ProjectSecretVault vault, CancellationToken ct, string? detail = null)
    {
        IReadOnlyList<ProjectSecretMetadata> knownSecrets;
        try { knownSecrets = await vault.ListVisibleMetadataAsync(slug, ct); }
        catch (Exception ex) when (ex is not OperationCanceledException) { knownSecrets = []; }
        return Results.Problem(detail ?? "The project secret vault could not be opened. Its file was left unchanged.",
            statusCode: 503, extensions: new Dictionary<string, object?>
            {
                ["code"] = "project_secret_vault_unavailable",
                ["knownSecrets"] = knownSecrets,
            });
    }

    private sealed record SaveProjectSecretRequest(string Value);
}
