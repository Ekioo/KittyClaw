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
    public async Task TicketList_PagesFilteredResults_AndMcpMatchesRest()
    {
        var slug = await NewProjectAsync();
        var tickets = _factory.Services.GetRequiredService<TicketService>();
        for (var i = 0; i < 23; i++)
            await tickets.CreateTicketAsync(slug, $"Match {i}", status: "Todo");
        await tickets.CreateTicketAsync(slug, "Excluded", status: "Backlog");
        var path = $"/api/projects/{slug}/tickets?search=Match&status=Todo";
        var first = await _http.GetFromJsonAsync<JsonElement>(path);
        AssertPage(first, 20, 23, 1, 20);
        var second = await _http.GetFromJsonAsync<JsonElement>($"{path}&page=2");
        AssertPage(second, 3, 23, 2, 20);
        var mcp = await CallAsync("list_tickets", new()
        {
            ["project"] = slug, ["search"] = "Match", ["status"] = "Todo", ["page"] = 2,
        });
        Assert.Equal(second.GetRawText(), mcp.GetRawText());
        var all = Items(first).Concat(Items(second)).Select(e => e.GetProperty("id").GetInt32()).ToArray();
        Assert.Equal(23, all.Distinct().Count());
        var expected = await tickets.ListTicketsAsync(slug, "Todo", search: "Match");
        Assert.Equal(expected.Select(t => t.Id), all);
        AssertPage(await _http.GetFromJsonAsync<JsonElement>($"{path}&pageSize=100"), 23, 23, 1, 100);
        AssertPage(await _http.GetFromJsonAsync<JsonElement>($"{path}&page=3"), 0, 23, 3, 20);
        AssertPage(await _http.GetFromJsonAsync<JsonElement>($"/api/projects/{slug}/tickets?search=absent"), 0, 0, 1, 20);
    }

    [Fact]
    public async Task CombinedActivity_PagesCommentsAndEventsTogether_WithStableTimestampTies()
    {
        var (slug, id, _, _) = await SeedHistoryAsync();
        var seen = new List<string>();
        for (var page = 1; page <= 6; page++)
        {
            var result = await _http.GetFromJsonAsync<JsonElement>($"/api/projects/{slug}/tickets/{id}/activity?page={page}");
            AssertPage(result, page == 6 ? 1 : 5, 26, page, 5);
            seen.AddRange(Items(result).Select(e => e.GetProperty("text").GetString()!));
        }
        Assert.Equal(26, seen.Distinct().Count());
        Assert.Equal(13, seen.Count(t => t.StartsWith("JEV proposal ")));
        Assert.Equal(13, seen.Count(t => t.StartsWith("Comment ")));
        using var missing = await _http.GetAsync($"/api/projects/{slug}/tickets/{int.MaxValue}/activity");
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    [Fact]
    public async Task ChatMessages_CursorReadsOlderMessages_WhileNewMessagesArrive()
    {
        var slug = await NewProjectAsync();
        var chats = _factory.Services.GetRequiredService<ChatService>();
        for (var i = 0; i < 7; i++) await chats.AppendAsync(slug, "owner-chat", "user", $"Message {i}");
        await chats.AppendAsync(slug, "other", "user", "Excluded");
        var path = $"/api/projects/{slug}/chat/messages?target=owner-chat";
        var first = await _http.GetFromJsonAsync<JsonElement>(path);
        Assert.Equal(5, first.GetProperty("pageSize").GetInt32());
        Assert.Equal(Enumerable.Range(2, 5).Select(i => $"Message {i}"), Items(first).Select(e => e.GetProperty("text").GetString()));
        Assert.True(first.GetProperty("hasMore").GetBoolean());
        var cursor = first.GetProperty("nextBeforeId").GetInt32();
        await chats.AppendAsync(slug, "owner-chat", "user", "Arrived later");
        var second = await _http.GetFromJsonAsync<JsonElement>($"{path}&beforeId={cursor}");
        Assert.Equal(new[] { "Message 0", "Message 1" }, Items(second).Select(e => e.GetProperty("text").GetString()));
        Assert.False(second.GetProperty("hasMore").GetBoolean());
        Assert.Equal(JsonValueKind.Null, second.GetProperty("nextBeforeId").ValueKind);
        var empty = await _http.GetFromJsonAsync<JsonElement>($"/api/projects/{slug}/chat/messages?target=empty");
        Assert.Empty(Items(empty));
        using var invalid = await _http.GetAsync($"{path}&beforeId=0");
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
    }

    [Fact]
    public async Task RunsAndEvents_HaveSmallDefaults_AndNavigableRetainedHistory()
    {
        var slug = await NewProjectAsync();
        var registry = _factory.Services.GetRequiredService<AgentRunRegistry>();
        var runs = Enumerable.Range(0, 25).Select(i => registry.Register(new AgentRun
        {
            RunId = $"pagination-{Guid.NewGuid():N}", ProjectSlug = slug, TicketId = 42,
            AgentName = "pagination-test", SkillFile = "test", ConcurrencyGroup = $"test-{i}",
            StartedAt = DateTime.UtcNow.AddSeconds(-i),
        })).ToArray();
        try
        {
            var path = $"/api/projects/{slug}/runs";
            AssertPage(await _http.GetFromJsonAsync<JsonElement>(path), 20, 25, 1, 20);
            var second = await _http.GetFromJsonAsync<JsonElement>($"{path}?page=2");
            AssertPage(second, 5, 25, 2, 20);
            var mcp = await CallAsync("list_runs", new() { ["project"] = slug, ["page"] = 2 });
            Assert.Equal(second.GetRawText(), mcp.GetRawText());
            AssertPage(await _http.GetFromJsonAsync<JsonElement>($"{path}?ticketId=99"), 0, 0, 1, 20);
            AssertPage(await _http.GetFromJsonAsync<JsonElement>($"{path}?limit=2&page=2"), 2, 25, 2, 2);

            var run = runs[0];
            for (var i = 0; i < 12; i++) run.Push(new StreamEvent(DateTime.UtcNow, "text", $"Event {i}"));
            var detailsPath = $"{path}/{run.RunId}";
            var details = await _http.GetFromJsonAsync<JsonElement>(detailsPath);
            Assert.Equal(Enumerable.Range(7, 5).Select(i => $"Event {i}"), details.GetProperty("events").EnumerateArray().Select(e => e.GetProperty("text").GetString()));
            Assert.Equal(12, details.GetProperty("eventsPagination").GetProperty("totalCount").GetInt32());
            var older = await _http.GetFromJsonAsync<JsonElement>($"{detailsPath}?eventsPage=3");
            Assert.Equal(2, older.GetProperty("events").GetArrayLength());
            var olderMcp = await CallAsync("get_run", new() { ["project"] = slug, ["runId"] = run.RunId, ["eventsPage"] = 3 });
            Assert.Equal(older.GetRawText(), olderMcp.GetRawText());
            registry.Complete(run.RunId, AgentRunStatus.Completed, 0);
            AssertPage(await _http.GetFromJsonAsync<JsonElement>(path), 20, 24, 1, 20);
            AssertPage(await _http.GetFromJsonAsync<JsonElement>($"{path}?includeCompleted=true"), 20, 25, 1, 20);
        }
        finally { foreach (var run in runs) registry.Complete(run.RunId, AgentRunStatus.Stopped, null); }
    }

    [Fact]
    public async Task ColumnExecutions_CanReadBeyondThePreviousTwoHundredEntryCutoff()
    {
        var slug = await NewProjectAsync();
        var service = _factory.Services.GetRequiredService<ColumnExecutionService>();
        await service.ListAsync(slug);
        await using (var db = _factory.Services.GetRequiredService<ProjectService>().GetProjectDb(slug))
        {
            for (var i = 0; i < 225; i++) db.ColumnExecutions.Add(new ColumnExecution
            {
                Id = $"execution-{i:D4}", ProcessorId = 0, TicketId = 42,
                Status = ColumnExecutionStatus.Completed, ClaimedAt = DateTime.UtcNow.AddDays(-1).Date,
            });
            await db.SaveChangesAsync();
        }
        var path = $"/api/projects/{slug}/column-executions";
        AssertPage(await _http.GetFromJsonAsync<JsonElement>(path), 20, 225, 1, 20);
        var last = await _http.GetFromJsonAsync<JsonElement>($"{path}?page=12&ticketId=42");
        AssertPage(last, 5, 225, 12, 20);
        Assert.Contains(Items(last), e => e.GetProperty("id").GetString() == "execution-0000");
        var mcp = await CallAsync("list_column_executions", new() { ["project"] = slug, ["ticketId"] = 42, ["page"] = 12 });
        Assert.Equal(last.GetRawText(), mcp.GetRawText());
        AssertPage(await _http.GetFromJsonAsync<JsonElement>($"{path}?ticketId=99"), 0, 0, 1, 20);
    }

    [Fact]
    public async Task ApprovalHistories_PageRequestsDecisionsAndReceipts_WithFilters()
    {
        var slug = await NewProjectAsync();
        var registry = _factory.Services.GetRequiredService<ApprovalRegistryService>();
        var now = DateTime.UtcNow.AddMinutes(-1);
        for (var i = 0; i < 13; i++)
        {
            var id = $"request-{i:D2}";
            var at = now.AddSeconds(i);
            await registry.RegisterRequestAsync(slug, new(id, id, 1, "source_publication", "git_push", "repository", "example/repo", "example/repo",
                "Synthetic pagination test", null, "repository", 600, "claude", "1.0", "1.0", "observation", "run", 42,
                "test", at, at.AddMinutes(10), "shell", "SHA256:redacted", "provider_event"));
            await registry.DecideAsync(slug, new($"decision-{i:D2}", id, ApprovalDecisionKind.AllowOnce, "owner", at, at.AddMinutes(5), "repository", "Synthetic test", null));
            await registry.AddReceiptAsync(slug, new($"receipt-{i:D2}", $"decision-{i:D2}", id, "test-gate", "1.0", "observation", at, at.AddSeconds(1), ApprovalReceiptOutcome.Allowed, "repository:example/repo"));
        }
        foreach (var (suffix, tool) in new[] { ("requests", "list_approval_requests"), ("decisions", "list_approval_decisions"), ("receipts", "list_approval_receipts") })
        {
            var path = $"/api/projects/{slug}/approvals/{suffix}";
            var first = await _http.GetFromJsonAsync<JsonElement>(path);
            AssertPage(first, 10, 13, 1, 10);
            var last = await _http.GetFromJsonAsync<JsonElement>($"{path}?page=2");
            AssertPage(last, 3, 13, 2, 10);
            var mcp = await CallAsync(tool, new() { ["project"] = slug, ["page"] = 2 });
            Assert.Equal(last.GetRawText(), mcp.GetRawText());
            var filter = suffix == "requests" ? "ticketId=99" : "requestId=absent";
            AssertPage(await _http.GetFromJsonAsync<JsonElement>($"{path}?{filter}"), 0, 0, 1, 10);
        }
    }

    [Fact]
    public async Task Pagination_AllAffectedRoutesAndToolsRejectInvalidParameters()
    {
        var slug = await NewProjectAsync();
        foreach (var suffix in new[] { "tickets", "tickets/1/activity", "chat/messages?target=owner-chat", "runs", "runs/missing", "column-executions", "approvals/requests", "approvals/decisions", "approvals/receipts" })
        {
            foreach (var query in new[] { "pageSize=0", "pageSize=101", suffix == "runs/missing" ? "eventsPage=0" : suffix.StartsWith("chat/") ? "beforeId=0" : "page=0" })
            {
                using var response = await _http.GetAsync($"/api/projects/{slug}/{suffix}{(suffix.Contains('?') ? '&' : '?')}{query}");
                Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            }
        }
        foreach (var tool in new[] { "list_tickets", "list_runs", "get_run", "list_column_executions", "list_approval_requests", "list_approval_decisions", "list_approval_receipts" })
        {
            var arguments = new Dictionary<string, object?> { ["project"] = slug, ["pageSize"] = 0 };
            if (tool == "get_run") arguments["runId"] = "missing";
            var result = await _mcp!.CallToolAsync(tool, arguments);
            Assert.True(result.IsError);
        }
    }

    [Fact]
    public async Task Pagination_LiveRestAndMcpSchemasExposeDefaultsAndNavigation()
    {
        var spec = await _http.GetFromJsonAsync<JsonElement>("/openapi/v1.json");
        var paths = spec.GetProperty("paths");
        foreach (var (suffix, defaultSize) in new[]
        {
            ("tickets", 20), ("tickets/{id}/activity", 5), ("chat/messages", 5), ("runs", 20),
            ("runs/{runId}", 5), ("column-executions", 20), ("approvals/requests", 10),
            ("approvals/decisions", 10), ("approvals/receipts", 10),
        })
        {
            var operation = paths.GetProperty($"/api/projects/{{slug}}/{suffix}").GetProperty("get");
            var parameters = operation.GetProperty("parameters").EnumerateArray().ToArray();
            var size = parameters.Single(p => p.GetProperty("name").GetString() == "pageSize");
            Assert.Equal(defaultSize, size.GetProperty("schema").GetProperty("default").GetInt32());
            var navigation = suffix == "chat/messages" ? "beforeId" : suffix == "runs/{runId}" ? "eventsPage" : "page";
            Assert.Contains(parameters, p => p.GetProperty("name").GetString() == navigation);
            Assert.True(operation.GetProperty("responses").TryGetProperty("400", out _));
        }
        var client = await ConnectAsync();
        var tools = await client.ListToolsAsync();
        foreach (var name in new[] { "list_tickets", "list_runs", "list_column_executions", "list_approval_requests", "list_approval_decisions", "list_approval_receipts", "get_run" })
        {
            var properties = tools.Single(t => t.Name == name).JsonSchema.GetProperty("properties");
            Assert.True(properties.TryGetProperty("pageSize", out _));
            Assert.True(properties.TryGetProperty(name == "get_run" ? "eventsPage" : "page", out _));
        }
    }

    private static JsonElement[] Items(JsonElement result) => result.GetProperty("items").EnumerateArray().ToArray();

    private static void AssertPage(JsonElement result, int count, int total, int page, int pageSize)
    {
        Assert.Equal(count, Items(result).Length);
        var metadata = result.GetProperty("pagination");
        Assert.Equal(page, metadata.GetProperty("page").GetInt32());
        Assert.Equal(pageSize, metadata.GetProperty("pageSize").GetInt32());
        Assert.Equal(total, metadata.GetProperty("totalCount").GetInt32());
        Assert.Equal((total + pageSize - 1) / pageSize, metadata.GetProperty("totalPages").GetInt32());
        var hasMore = page * pageSize < total;
        Assert.Equal(hasMore, metadata.GetProperty("hasMore").GetBoolean());
        if (hasMore) Assert.Equal(page + 1, metadata.GetProperty("nextPage").GetInt32());
        else Assert.Equal(JsonValueKind.Null, metadata.GetProperty("nextPage").ValueKind);
    }
}
