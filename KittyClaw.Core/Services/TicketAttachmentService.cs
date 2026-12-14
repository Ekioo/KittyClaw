using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using KittyClaw.Core.Data;
using KittyClaw.Core.Models;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace KittyClaw.Core.Services;

public sealed partial class TicketAttachmentService(ProjectService projects)
{
    public const long MaximumBytes = 100 * 1024 * 1024;
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> Gates = new(StringComparer.OrdinalIgnoreCase);
    public static string DownloadUrl(string slug, int ticketId, string id)
        => $"/api/projects/{slug}/tickets/{ticketId}/attachments/{id}";
    public static string PreviewUrl(string slug, int ticketId, string id)
        => DownloadUrl(slug, ticketId, id) + "/preview";
    public static string ImageMarkdown(string slug, TicketAttachment attachment)
        => $"![{MarkdownLabel(attachment.FileName)}]({PreviewUrl(slug, attachment.TicketId, attachment.Id)})";

    internal static Task EnsureSchemaAsync(TodoDbContext db, CancellationToken ct = default)
        => MigrationGate.RunOnceAsync(db, "TicketAttachments-v3", async context =>
        {
            await context.Database.ExecuteSqlRawAsync("""
                CREATE TABLE IF NOT EXISTS TicketAttachments (
                    Id TEXT NOT NULL PRIMARY KEY, TicketId INTEGER NOT NULL,
                    FileName TEXT NOT NULL, Size INTEGER NOT NULL, Author TEXT NOT NULL, CreatedAt TEXT NOT NULL,
                    FOREIGN KEY (TicketId) REFERENCES Tickets(Id) ON DELETE CASCADE);
                CREATE INDEX IF NOT EXISTS IX_TicketAttachments_TicketId ON TicketAttachments(TicketId);
                """);
            foreach (var column in new[] { "Sha256 TEXT NOT NULL DEFAULT ''", "IdempotencyKeyHash TEXT NULL", "CommentId INTEGER NULL", "DeletedAt TEXT NULL", "ImageContentType TEXT NULL" })
                await MigrationGate.AddColumnIfMissingAsync(context, "ALTER TABLE TicketAttachments ADD COLUMN " + column);
            await context.Database.ExecuteSqlRawAsync("CREATE UNIQUE INDEX IF NOT EXISTS IX_TicketAttachments_TicketId_IdempotencyKeyHash ON TicketAttachments(TicketId, IdempotencyKeyHash)");
        });

    // Serializes upload finalization, deletion, transfer and GC across processes sharing this data directory.
    internal async Task<IAsyncDisposable> AcquireLifecycleAsync(CancellationToken ct)
    {
        var directory = Path.GetFullPath(Path.Combine(projects.DataDir, "attachments"));
        var gate = Gates.GetOrAdd(directory, _ => new(1, 1));
        await gate.WaitAsync(ct);
        try
        {
            Directory.CreateDirectory(directory);
            while (true)
            {
                ct.ThrowIfCancellationRequested();
                try { return new LifecycleLease(gate, new FileStream(Path.Combine(directory, ".maintenance.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None)); }
                catch (IOException ex) when ((ex.HResult & 0xffff) is 32 or 33 or 11)
                { await Task.Delay(100, ct); }
            }
        }
        catch { gate.Release(); throw; }
    }

    private sealed class LifecycleLease(SemaphoreSlim gate, FileStream file) : IAsyncDisposable
    {
        public ValueTask DisposeAsync() { file.Dispose(); gate.Release(); return ValueTask.CompletedTask; }
    }

    public async Task<TicketAttachment?> AddAsync(string slug, int ticketId, string fileName,
        string author, Stream input, CancellationToken ct, string? idempotencyKey = null, bool inlineImage = false)
    {
        (fileName, author) = NormalizeUpload(fileName, author);
        if (idempotencyKey is not null && !Regex.IsMatch(idempotencyKey, "^[A-Za-z0-9._:-]{1,128}$"))
            throw new ArgumentException("Idempotency-Key must contain 1-128 ASCII letters, digits, dots, underscores, colons or hyphens.");
        await using var lease = await AcquireLifecycleAsync(ct);
        if (await projects.GetProjectAsync(slug) is null) return null;
        await using var db = projects.GetProjectDb(slug);
        await EnsureSchemaAsync(db, ct);
        var ticket = await db.Tickets.FindAsync([ticketId], ct);
        if (ticket is null) return null;
        using var prepared = await PrepareAsync(fileName, author, input, inlineImage, ct);
        var attachment = prepared.Attachment;
        attachment.TicketId = ticketId;
        attachment.IdempotencyKeyHash = idempotencyKey is null ? null : Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(idempotencyKey)));
        if (attachment.IdempotencyKeyHash is not null)
        {
            var existing = await db.TicketAttachments.FirstOrDefaultAsync(a => a.TicketId == ticketId && a.IdempotencyKeyHash == attachment.IdempotencyKeyHash, ct);
            if (existing is not null)
            {
                if (existing.FileName != attachment.FileName || existing.Author != attachment.Author || existing.Size != attachment.Size ||
                    existing.Sha256 != attachment.Sha256 || existing.ImageContentType != attachment.ImageContentType)
                    throw new AttachmentIdempotencyConflictException();
                if (existing.DeletedAt is not null) throw new AttachmentGoneException();
                if (!File.Exists(BlobPath(existing.Id))) throw new IOException("The recorded attachment file is unavailable.");
                existing.Replayed = true;
                return existing;
            }
        }
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.Entry(ticket).ReloadAsync(ct);
        if (db.Entry(ticket).State == EntityState.Detached) return null;
        if (inlineImage)
        {
            var image = ImageMarkdown(slug, attachment);
            ticket.Description = string.IsNullOrEmpty(ticket.Description) ? image : ticket.Description + "\n\n" + image;
        }
        else
        {
            var comment = new Comment { TicketId = ticketId, Author = attachment.Author,
                Content = AttachmentComment(slug, attachment) };
            db.Comments.Add(comment);
            await db.SaveChangesAsync(ct);
            attachment.CommentId = comment.Id;
        }
        ticket.UpdatedAt = DateTime.UtcNow;
        db.TicketAttachments.Add(attachment);
        await db.SaveChangesAsync(ct);
        prepared.Publish();
        prepared.PreserveOnDispose();
        await transaction.CommitAsync(CancellationToken.None);
        return attachment;
    }

    private static (string FileName, string Author) NormalizeUpload(string fileName, string author)
    {
        if (string.IsNullOrWhiteSpace(author) || author.Length > 120 || author.Any(char.IsControl))
            throw new ArgumentException("A valid author is required.");
        fileName = fileName.Replace('\\', '/').Split('/').Last().Trim();
        if (string.IsNullOrWhiteSpace(fileName) || fileName is "." or ".." || fileName.Length > 240 || fileName.Any(char.IsControl))
            throw new ArgumentException("A valid file name is required.");
        return (fileName, author.Trim());
    }

    private async Task<PreparedAttachment> PrepareAsync(string fileName, string author, Stream input, bool image, CancellationToken ct)
    {
        var attachment = new TicketAttachment { Id = Guid.NewGuid().ToString("N"), FileName = fileName, Author = author };
        var prepared = new PreparedAttachment(attachment, BlobPath(attachment.Id));
        try
        {
            var maximumBytes = image ? TicketImageFormat.MaximumBytes : MaximumBytes;
            var header = image ? new byte[TicketImageFormat.HeaderLength] : [];
            var headerLength = 0;
            using var digest = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            await using (var output = new FileStream(prepared.Staging, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, true))
            {
                var buffer = new byte[81920];
                int length;
                while ((length = await input.ReadAsync(buffer, ct)) > 0)
                {
                    attachment.Size += length;
                    if (attachment.Size > maximumBytes) throw new AttachmentTooLargeException();
                    var headerBytes = Math.Min(length, header.Length - headerLength);
                    buffer.AsSpan(0, headerBytes).CopyTo(header.AsSpan(headerLength));
                    headerLength += headerBytes;
                    digest.AppendData(buffer, 0, length);
                    await output.WriteAsync(buffer.AsMemory(0, length), ct);
                }
                await output.FlushAsync(ct);
                output.Flush(flushToDisk: true);
            }
            if (attachment.Size == 0) throw new ArgumentException("The file is empty.");
            if (image)
            {
                prepared.Extension = TicketImageFormat.SniffExtension(header.AsSpan(0, headerLength))
                    ?? throw new ArgumentException("The attachment must be a PNG, JPEG, GIF or WebP image.");
                attachment.ImageContentType = prepared.Extension == "jpg" ? "image/jpeg" : "image/" + prepared.Extension;
            }
            attachment.Sha256 = Convert.ToHexStringLower(digest.GetHashAndReset());
            return prepared;
        }
        catch { prepared.Dispose(); throw; }
    }

    internal sealed class PreparedAttachment(TicketAttachment attachment, string path) : IDisposable
    {
        public TicketAttachment Attachment { get; } = attachment;
        public string Staging { get; } = path + ".part";
        public string? Extension { get; set; }
        private bool _published, _preserve;

        public void Publish()
        {
            File.Move(Staging, path);
            _published = true;
        }

        // After attempting a database commit, cleanup can reconcile an uncertain outcome.
        public void PreserveOnDispose() => _preserve = true;

        public void Dispose()
        {
            TryDeleteBlob(Staging);
            if (_published && !_preserve) TryDeleteBlob(path);
        }
    }

    public async Task<Dictionary<int, string[]>> ListBoardImageUrlsAsync(string slug, CancellationToken ct = default)
    {
        await using var db = projects.GetProjectDb(slug);
        await EnsureSchemaAsync(db, ct);
        // Ordinary uploads (including older ones) have no stored image type. The preview
        // route verifies the bytes before serving any of these candidates as images.
        var files = await db.TicketAttachments
            .Where(a => a.DeletedAt == null)
            .OrderBy(a => a.CreatedAt).ThenBy(a => a.Id)
            .Select(a => new { a.TicketId, a.Id, a.FileName, a.ImageContentType })
            .ToListAsync(ct);
        return files.Where(a => a.ImageContentType != null ||
                Path.GetExtension(a.FileName).ToLowerInvariant() is ".png" or ".jpg" or ".jpeg" or ".gif" or ".webp")
            .GroupBy(a => a.TicketId)
            .ToDictionary(g => g.Key, g => g.Select(a => PreviewUrl(slug, a.TicketId, a.Id)).ToArray());
    }

    public async Task<List<TicketAttachment>?> ListAsync(string slug, int ticketId, CancellationToken ct)
    {
        if (await projects.GetProjectAsync(slug) is null) return null;
        await using var db = projects.GetProjectDb(slug);
        await EnsureSchemaAsync(db, ct);
        if (!await db.Tickets.AnyAsync(t => t.Id == ticketId, ct)) return null;
        return await db.TicketAttachments.Where(a => a.TicketId == ticketId && a.DeletedAt == null).OrderBy(a => a.CreatedAt).ToListAsync(ct);
    }

    public async Task<TicketAttachment?> FindAsync(string slug, int ticketId, string id, CancellationToken ct)
    {
        if (!Regex.IsMatch(id, "^[a-f0-9]{32}$") || await projects.GetProjectAsync(slug) is null) return null;
        await using var db = projects.GetProjectDb(slug);
        await EnsureSchemaAsync(db, ct);
        return await db.TicketAttachments.FirstOrDefaultAsync(a => a.Id == id && a.TicketId == ticketId && a.DeletedAt == null && db.Tickets.Any(t => t.Id == ticketId), ct);
    }

    public async Task<bool> DeleteAsync(string slug, int ticketId, string id, string author, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(author) || author.Length > 120 || author.Any(char.IsControl)) throw new ArgumentException("A valid author is required.");
        if (!Regex.IsMatch(id, "^[a-f0-9]{32}$") || await projects.GetProjectAsync(slug) is null) return false;
        await using var lease = await AcquireLifecycleAsync(ct);
        await using var db = projects.GetProjectDb(slug);
        await EnsureSchemaAsync(db, ct);
        await TicketService.EnsureActivityTableAsync(db);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var attachment = await db.TicketAttachments.FirstOrDefaultAsync(a => a.Id == id && a.TicketId == ticketId && db.Tickets.Any(t => t.Id == ticketId), ct);
        if (attachment is null) return false;
        if (attachment.DeletedAt is null)
        {
            attachment.DeletedAt = DateTime.UtcNow;
            var comment = attachment.CommentId is int commentId ? await db.Comments.FirstOrDefaultAsync(c => c.Id == commentId && c.TicketId == ticketId, ct) : null;
            if (comment is null && attachment.CommentId is null && attachment.ImageContentType is null)
            {
                var url = DownloadUrl(slug, ticketId, id);
                comment = await db.Comments.FirstOrDefaultAsync(c => c.TicketId == ticketId && c.Author == attachment.Author
                    && c.Content.StartsWith("Attachment: [") && c.Content.EndsWith("](" + url + ")"), ct);
            }
            if (comment is not null && comment.Content == AttachmentComment(slug, attachment)) comment.Content = "Attachment removed.";
            var ticket = await db.Tickets.FindAsync([ticketId], ct);
            if (ticket is null) return false;
            if (attachment.ImageContentType is not null && ticket.Description is { } description)
            {
                var image = ImageMarkdown(slug, attachment);
                ticket.Description = description.Replace("\n\n" + image, "", StringComparison.Ordinal)
                    .Replace(image, "", StringComparison.Ordinal);
            }
            ticket.UpdatedAt = DateTime.UtcNow;
            db.ActivityEntries.Add(new ActivityEntry { TicketId = ticketId, Author = author.Trim(), Text = "Removed attachment " + attachment.FileName });
            await db.SaveChangesAsync(ct);
        }
        await transaction.CommitAsync(CancellationToken.None);
        TryDeleteBlob(BlobPath(id));
        return true;
    }

    private static bool TryDeleteBlob(string path)
    {
        try { File.Delete(path); return true; }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    }

    private static string AttachmentComment(string slug, TicketAttachment attachment)
        => $"Attachment: [{MarkdownLabel(attachment.FileName)}]({DownloadUrl(slug, attachment.TicketId, attachment.Id)})";

    private static string MarkdownLabel(string fileName)
    {
        var label = new StringBuilder();
        foreach (var rune in fileName.EnumerateRunes()) label.Append($"&#{rune.Value};");
        return label.ToString();
    }

    public string BlobPath(string id)
    {
        if (!Regex.IsMatch(id, "^[a-f0-9]{32}$")) throw new ArgumentException("Invalid attachment ID.");
        return Path.Combine(projects.DataDir, "attachments", id);
    }
}

public sealed class AttachmentTooLargeException : Exception;
public sealed class AttachmentIdempotencyConflictException : Exception;
public sealed class AttachmentGoneException : Exception;
