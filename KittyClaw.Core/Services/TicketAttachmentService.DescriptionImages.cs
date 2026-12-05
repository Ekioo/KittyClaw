using System.Text.RegularExpressions;
using KittyClaw.Core.Data;

namespace KittyClaw.Core.Services;

public sealed record TicketDescriptionImage(string Placeholder, Func<CancellationToken, Task<Stream>> OpenReadAsync)
{
    private static readonly Regex PlaceholderPattern = new(@"!\[\]\(kittyclaw-paste:([a-f0-9]{32})\)");

    public static IEnumerable<(string Placeholder, string Id)> Find(string description) =>
        PlaceholderPattern.Matches(description).Select(match => (match.Value, match.Groups[1].Value)).Distinct();
}

public sealed partial class TicketAttachmentService
{
    internal async Task<PreparedDescriptionImages?> PrepareDescriptionAsync(string description,
        IReadOnlyList<TicketDescriptionImage>? images, string author)
    {
        if (images is not { Count: > 0 }) return null;
        var (_, normalizedAuthor) = NormalizeUpload("pasted-image", author);
        var lease = await AcquireLifecycleAsync(default);
        var prepared = new PreparedDescriptionImages(lease);
        try
        {
            foreach (var image in images)
            {
                if (!description.Contains(image.Placeholder, StringComparison.Ordinal))
                    throw new ArgumentException("The pasted image has no placeholder in the description.");
                await using var stream = await image.OpenReadAsync(default);
                var file = await PrepareAsync("pasted-image", normalizedAuthor, stream, image: true, default);
                file.Attachment.FileName += "." + file.Extension;
                prepared.Add(image.Placeholder, file);
            }
            return prepared;
        }
        catch { await prepared.DisposeAsync(); throw; }
    }

    internal sealed class PreparedDescriptionImages(IAsyncDisposable lease) : IAsyncDisposable
    {
        private readonly List<(string Placeholder, PreparedAttachment File)> _files = [];

        public void Add(string placeholder, PreparedAttachment file) => _files.Add((placeholder, file));

        public string Apply(TodoDbContext db, string slug, int ticketId, string description)
        {
            foreach (var (placeholder, file) in _files)
            {
                var attachment = file.Attachment;
                attachment.TicketId = ticketId;
                db.TicketAttachments.Add(attachment);
                description = description.Replace(placeholder, ImageMarkdown(slug, attachment), StringComparison.Ordinal);
            }
            return description;
        }

        public string[] AttachmentIds => _files.Select(item => item.File.Attachment.Id).ToArray();

        public void Publish()
        {
            foreach (var (_, file) in _files) file.Publish();
            foreach (var (_, file) in _files) file.PreserveOnDispose();
        }

        public async ValueTask DisposeAsync()
        {
            foreach (var (_, file) in _files) file.Dispose();
            await lease.DisposeAsync();
        }
    }
}
