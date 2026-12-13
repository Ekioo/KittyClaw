using KittyClaw.Core.Data;
using KittyClaw.Core.Models;
using KittyClaw.Core.Services;
using KittyClaw.Core.Tests.Helpers;
using Microsoft.EntityFrameworkCore;

namespace KittyClaw.Core.Tests.Services;

public sealed class RetiredMemberDataTests
{
    [Fact]
    public async Task LegacySchema_DropsMembersAndAssignment_PreservesTicketAuthor()
    {
        using var temp = new TempDir();
        var dbPath = Path.Combine(temp.Path, "projects", "legacy.db");
        Directory.CreateDirectory(Path.GetDirectoryName(dbPath)!);
        await using (var legacy = new TodoDbContext(dbPath))
        {
            await legacy.Database.EnsureCreatedAsync();
            legacy.Tickets.Add(new Ticket { Title = "Existing work", CreatedBy = "programmer" });
            await legacy.SaveChangesAsync();
            await legacy.Database.ExecuteSqlRawAsync("ALTER TABLE Tickets ADD COLUMN AssignedTo TEXT NULL");
            await legacy.Database.ExecuteSqlRawAsync("CREATE TABLE Members (Id INTEGER PRIMARY KEY, Name TEXT, Slug TEXT)");
        }

        var projects = new ProjectService(temp.Path);
        await using var migrated = projects.GetProjectDb("legacy");
        var ticket = await migrated.Tickets.SingleAsync();
        Assert.Equal("programmer", ticket.CreatedBy);
        var connection = migrated.Database.GetDbConnection();
        await migrated.Database.OpenConnectionAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM pragma_table_info('Tickets') WHERE name = 'AssignedTo'";
        Assert.Equal(0L, Convert.ToInt64(await command.ExecuteScalarAsync()));
        command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'Members'";
        Assert.Equal(0L, Convert.ToInt64(await command.ExecuteScalarAsync()));
    }

    [Fact]
    public async Task LegacyChatTargets_AreListedAsReadOnlyArchives()
    {
        using var temp = new TempDir();
        var projects = new ProjectService(temp.Path);
        var project = await projects.CreateProjectAsync("Archive project");
        var chats = new ChatService(projects);
        await chats.AppendAsync(project.Slug, "programmer", "user", "Old question");
        await chats.AppendAsync(project.Slug, "owner-chat", "user", "Current question");

        var archive = Assert.Single(await chats.ListArchivesAsync(project.Slug));
        Assert.Equal("programmer", archive.Target);
        Assert.Equal(1, archive.MessageCount);
        Assert.Equal("Old question", Assert.Single(await chats.ListAsync(project.Slug, archive.Target)).Text);
    }
}
