using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using KittyClaw.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Client;

namespace KittyClaw.Core.Tests.Api;

public sealed partial class McpEndpointTests
{
    [Fact]
    public async Task TicketHistory_DefaultsToFive_AndRestMatchesMcp()
    {
        var (slug, id, comments, activities) = await SeedHistoryAsync();
        var rest = await _http.GetFromJsonAsync<JsonElement>($"/api/projects/{slug}/tickets/{id}");
        var mcp = await CallAsync("get_ticket", new() { ["project"] = slug, ["id"] = id });

        foreach (var ticket in new[] { rest, mcp })
        {
            Assert.Equal("History target", ticket.GetProperty("title").GetString());
            Assert.Equal(comments.TakeLast(5), HistoryIds(ticket, "comments"));
            Assert.Equal(activities.TakeLast(5), HistoryIds(ticket, "activities"));
            foreach (var name in new[] { "commentsPagination", "activitiesPagination" })
            {
                var page = ticket.GetProperty(name);
                Assert.Equal(1, page.GetProperty("page").GetInt32());
                Assert.Equal(5, page.GetProperty("pageSize").GetInt32());
                Assert.Equal(13, page.GetProperty("totalCount").GetInt32());
                Assert.Equal(3, page.GetProperty("totalPages").GetInt32());
                Assert.True(page.GetProperty("hasMore").GetBoolean());
                Assert.Equal(2, page.GetProperty("nextPage").GetInt32());
            }
        }
    }

    [Fact]
    public async Task TicketHistory_PagesIndependently_AndTraversesAllHistoryIncludingJev()
    {
        var (slug, id, comments, activities) = await SeedHistoryAsync();
        var path = $"/api/projects/{slug}/tickets/{id}";
        var mixed = await _http.GetFromJsonAsync<JsonElement>($"{path}?commentsPage=2&activitiesPage=3");
        Assert.Equal(comments.Skip(3).Take(5), HistoryIds(mixed, "comments"));
        Assert.Equal(activities.Take(3), HistoryIds(mixed, "activities"));
        Assert.False(mixed.GetProperty("activitiesPagination").GetProperty("hasMore").GetBoolean());
        Assert.Equal(JsonValueKind.Null, mixed.GetProperty("activitiesPagination").GetProperty("nextPage").ValueKind);

        var seenComments = new List<int>();
        var seenActivities = new List<int>();
        for (var page = 1; page <= 3; page++)
        {
            var rest = await _http.GetFromJsonAsync<JsonElement>($"{path}?commentsPage={page}&activitiesPage={page}");
            var mcp = await CallAsync("get_ticket", new()
            {
                ["project"] = slug, ["id"] = id, ["commentsPage"] = page, ["activitiesPage"] = page,
            });
            Assert.Equal(HistoryIds(rest, "comments"), HistoryIds(mcp, "comments"));
            Assert.Equal(HistoryIds(rest, "activities"), HistoryIds(mcp, "activities"));
            seenComments.AddRange(HistoryIds(rest, "comments"));
            seenActivities.AddRange(HistoryIds(rest, "activities"));
        }
        Assert.Equal(comments, seenComments.Order());
        Assert.Equal(activities, seenActivities.Order());

        var beyond = await _http.GetFromJsonAsync<JsonElement>($"{path}?commentsPage=4&activitiesPage=4");
        Assert.Empty(HistoryIds(beyond, "comments"));
        Assert.Empty(HistoryIds(beyond, "activities"));
        Assert.False(beyond.GetProperty("hasMoreComments").GetBoolean());
    }

    [Theory]
    [InlineData("pageSize", 0)]
    [InlineData("pageSize", -1)]
    [InlineData("pageSize", 51)]
    [InlineData("commentsPage", 0)]
    [InlineData("activitiesPage", -1)]
    [InlineData("commentsPage", int.MaxValue)]
    [InlineData("activitiesPage", int.MaxValue)]
    public async Task TicketHistory_InvalidPagination_IsRejectedByBothProtocols(string parameter, int value)
    {
        var slug = await NewProjectAsync();
        var tickets = _factory.Services.GetRequiredService<TicketService>();
        var ticket = await tickets.CreateTicketAsync(slug, "Validation target");
        using var rest = await _http.GetAsync($"/api/projects/{slug}/tickets/{ticket.Id}?{parameter}={value}");
        Assert.Equal(HttpStatusCode.BadRequest, rest.StatusCode);
        var mcp = await _mcp!.CallToolAsync("get_ticket", new Dictionary<string, object?>
        {
            ["project"] = slug, ["id"] = ticket.Id, [parameter] = value,
        });
        Assert.True(mcp.IsError);
    }

    [Fact]
    public async Task TicketHistory_CustomSizes_EmptyHistory_AndMissingTickets()
    {
        var (slug, id, comments, _) = await SeedHistoryAsync();
        var path = $"/api/projects/{slug}/tickets";
        foreach (var size in new[] { 1, 50 })
        {
            var rest = await _http.GetFromJsonAsync<JsonElement>($"{path}/{id}?pageSize={size}");
            var mcp = await CallAsync("get_ticket", new() { ["project"] = slug, ["id"] = id, ["pageSize"] = size });
            Assert.Equal(comments.TakeLast(size), HistoryIds(rest, "comments"));
            Assert.Equal(HistoryIds(rest, "comments"), HistoryIds(mcp, "comments"));
            Assert.Equal(size, rest.GetProperty("commentsPagination").GetProperty("pageSize").GetInt32());
        }

        var tickets = _factory.Services.GetRequiredService<TicketService>();
        var empty = await tickets.CreateTicketAsync(slug, "No comments");
        var fetched = await _http.GetFromJsonAsync<JsonElement>($"{path}/{empty.Id}");
        Assert.Empty(HistoryIds(fetched, "comments"));
        Assert.Equal(0, fetched.GetProperty("commentsPagination").GetProperty("totalPages").GetInt32());
        Assert.False(fetched.GetProperty("hasMoreComments").GetBoolean());
        using var missing = await _http.GetAsync($"{path}/{int.MaxValue}");
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        var missingMcp = await _mcp!.CallToolAsync("get_ticket", new Dictionary<string, object?>
        {
            ["project"] = slug, ["id"] = int.MaxValue,
        });
        Assert.True(missingMcp.IsError);
    }

    [Fact]
    public async Task TicketHistory_LiveSchemasDescribePagination()
    {
        using var spec = JsonDocument.Parse(await _http.GetStringAsync("/openapi/v1.json"));
        var operation = spec.RootElement.GetProperty("paths").EnumerateObject()
            .Single(p => p.Name.EndsWith("/tickets/{id}")).Value.GetProperty("get");
        var parameters = operation.GetProperty("parameters").EnumerateArray().ToArray();
        foreach (var name in new[] { "commentsPage", "activitiesPage", "pageSize" })
            Assert.Contains(parameters, p => p.GetProperty("name").GetString() == name);
        Assert.Equal(5, parameters.Single(p => p.GetProperty("name").GetString() == "pageSize")
            .GetProperty("schema").GetProperty("default").GetInt32());
        Assert.True(operation.GetProperty("responses").TryGetProperty("400", out _));

        var client = await ConnectAsync();
        var tool = (await client.ListToolsAsync()).Single(t => t.Name == "get_ticket");
        var properties = tool.JsonSchema.GetProperty("properties");
        foreach (var name in new[] { "commentsPage", "activitiesPage", "pageSize" })
            Assert.True(properties.TryGetProperty(name, out _));
        Assert.Contains("5 entries", tool.Description);
    }

    private static int[] HistoryIds(JsonElement ticket, string collection) => ticket.GetProperty(collection)
        .EnumerateArray().Select(e => e.GetProperty("id").GetInt32()).ToArray();

    private async Task<(string Slug, int Id, int[] Comments, int[] Activities)> SeedHistoryAsync()
    {
        var slug = await NewProjectAsync();
        var projects = _factory.Services.GetRequiredService<ProjectService>();
        var tickets = _factory.Services.GetRequiredService<TicketService>();
        var ticket = await tickets.CreateTicketAsync(slug, "History target");
        var timestamp = DateTime.UtcNow.AddDays(-1);
        await using (var db = projects.GetProjectDb(slug))
        {
            // Equal timestamps exercise the ID tie-breaker across page boundaries.
            db.Set<ActivityEntry>().RemoveRange(db.Set<ActivityEntry>().Where(a => a.TicketId == ticket.Id));
            for (var i = 0; i < 13; i++)
            {
                db.Comments.Add(new Comment { TicketId = ticket.Id, Content = $"Comment {i}", CreatedAt = timestamp });
                db.Set<ActivityEntry>().Add(new ActivityEntry
                {
                    TicketId = ticket.Id, Text = $"JEV proposal {i}", CreatedAt = timestamp,
                });
            }
            await db.SaveChangesAsync();
        }
        var full = (await tickets.GetTicketAsync(slug, ticket.Id))!;
        return (slug, ticket.Id, full.Comments.Select(c => c.Id).ToArray(), full.Activities.Select(a => a.Id).ToArray());
    }
}
