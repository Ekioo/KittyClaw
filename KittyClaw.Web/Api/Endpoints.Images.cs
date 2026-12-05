using KittyClaw.Core.Services;

namespace KittyClaw.Web.Api;

public static partial class Endpoints
{
    private static void MapImages(RouteGroupBuilder api)
    {
        api.MapPost("/images", async (HttpRequest req, ProjectService ps) =>
        {
            if (!req.HasFormContentType || req.Form.Files.Count == 0)
                return Results.BadRequest(new { error = "No file provided" });
            var file = req.Form.Files[0];
            if (file.Length is 0 or > TicketImageFormat.MaximumBytes)
                return Results.BadRequest(new { error = $"File must be between 1 byte and {TicketImageFormat.MaximumBytes / (1024 * 1024)} MB" });

            // Sniff the real format instead of trusting client ContentType. SVG is deliberately
            // rejected: it is active content (scripts run when navigated to under /uploads/).
            await using var stream = file.OpenReadStream();
            var header = new byte[TicketImageFormat.HeaderLength];
            var read = await stream.ReadAtLeastAsync(header, header.Length, throwOnEndOfStream: false);
            var ext = TicketImageFormat.SniffExtension(header.AsSpan(0, read));
            if (ext is null)
                return Results.BadRequest(new { error = "File must be a PNG, JPEG, GIF or WebP image" });

            var filename = $"{Guid.NewGuid():N}.{ext}";
            var uploadsDir = Path.Combine(ps.DataDir, "uploads");
            Directory.CreateDirectory(uploadsDir);
            await using var fs = File.Create(Path.Combine(uploadsDir, filename));
            fs.Write(header, 0, read);
            await stream.CopyToAsync(fs);
            return Results.Ok(new { url = $"/uploads/{filename}" });
        }).WithTags("Images").DisableAntiforgery()
            .WithSummary("Upload an editor image to shared /uploads storage and return its URL for Markdown ![](url). For project-scoped ticket attachments, use the ticket attachment upload with inline=true.");
    }
}
