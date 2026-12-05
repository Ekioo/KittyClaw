using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using KittyClaw.Core.Services;
using KittyClaw.Web.Api;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace KittyClaw.Core.Tests.Api;

/// <summary>
/// End-to-end coverage of the embedded MCP endpoint (ticket #217): a real MCP client
/// speaking Streamable HTTP against the full app pipeline, exactly like
/// `claude mcp add --transport http kittyclaw http://localhost:5230/mcp` would.
/// Also covers the persisted global opt-in setting.
/// </summary>
[Collection("MCP endpoint environment")]
public sealed partial class McpEndpointTests : IClassFixture<McpEndpointTests.ApiFactory>, IAsyncLifetime
{
    private static readonly string[] CoreTools =
    [
        "board_overview", "comment_ticket", "create_ticket", "delete_acceptance_criterion",
        "get_ticket", "list_projects", "list_tickets", "move_ticket",
        "save_acceptance_criterion",
    ];

    private readonly ApiFactory _factory;
    private readonly HttpClient _http;
    private McpClient? _mcp;

    public McpEndpointTests(ApiFactory factory)
    {
        _factory = factory;
        _http = factory.CreateClient();
    }

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        if (_mcp is not null) await _mcp.DisposeAsync();
        _http.Dispose();
    }

    private async Task<McpClient> ConnectAsync()
    {
        var transport = new HttpClientTransport(new HttpClientTransportOptions
        {
            Endpoint = new Uri(_http.BaseAddress!, "/mcp"),
            TransportMode = HttpTransportMode.StreamableHttp,
        }, _http, loggerFactory: null, ownsHttpClient: false);
        return _mcp = await McpClient.CreateAsync(transport);
    }

    [Fact]
    public async Task ToolsList_ExposesCoreAndManagementTools()
    {
        var client = await ConnectAsync();

        var tools = await client.ListToolsAsync();

        Assert.Equal(CoreTools.Concat(ManagementTools).Order(), tools.Select(t => t.Name).Order());
    }

    [Fact]
    public async Task InitializeProbe_Succeeds()
    {
        // Same raw probe the disabled-setting test uses — proving here that it
        // returns 200 when the endpoint is up makes its failure there meaningful.
        using var response = await McpInitializeProbe.SendAsync(_http);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task CallTool_ListProjects_SeesProjectsCreatedViaRest()
    {
        var name = "mcp-e2e-" + Guid.NewGuid().ToString("N")[..8];
        var create = await _http.PostAsJsonAsync("/api/projects", new CreateProjectRequest(name));
        create.EnsureSuccessStatusCode();
        var slug = (await create.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("slug").GetString()!;
        var client = await ConnectAsync();

        var result = await client.CallToolAsync("list_projects");

        Assert.NotEqual(true, result.IsError);
        var text = Assert.IsType<TextContentBlock>(Assert.Single(result.Content)).Text;
        Assert.Contains(slug, text);
    }

    [Fact]
    public async Task InsertTicketImage_writes_a_ticket_attachment_and_a_markdown_image()
    {
        using var project = await _http.PostAsJsonAsync("/api/projects",
            new CreateProjectRequest("mcp-image-" + Guid.NewGuid().ToString("N")));
        project.EnsureSuccessStatusCode();
        var slug = (await project.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("slug").GetString()!;
        var path = $"/api/projects/{slug}/tickets";
        using var created = await _http.PostAsJsonAsync(path, new CreateTicketRequest("Image over MCP", "owner", "Todo"));
        created.EnsureSuccessStatusCode();
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();
        var client = await ConnectAsync();
        var arguments = new Dictionary<string, object?>
        {
            ["project"] = slug, ["id"] = id, ["fileName"] = "screenshot.png",
            ["idempotencyKey"] = "paste-1", ["contentBase64"] = "invalid!"
        };
        Assert.True((await client.CallToolAsync("insert_ticket_image", arguments)).IsError);
        arguments["contentBase64"] = TicketAttachmentHttpTests.SamplePng;
        var result = await client.CallToolAsync("insert_ticket_image", arguments);
        Assert.NotEqual(true, result.IsError);
        var attachment = JsonSerializer.Deserialize<TicketAttachmentResponse>(
            Assert.IsType<TextContentBlock>(Assert.Single(result.Content)).Text, McpTools.SerializerOptions)!;
        var replay = await client.CallToolAsync("insert_ticket_image", arguments);
        Assert.NotEqual(true, replay.IsError);
        var replayedAttachment = JsonSerializer.Deserialize<TicketAttachmentResponse>(
            Assert.IsType<TextContentBlock>(Assert.Single(replay.Content)).Text, McpTools.SerializerOptions);
        Assert.Equal(attachment, replayedAttachment);
        var ticket = await _http.GetFromJsonAsync<JsonElement>($"{path}/{id}");
        Assert.Equal(attachment.Markdown, ticket.GetProperty("description").GetString());
        Assert.Empty(ticket.GetProperty("comments").EnumerateArray());
        Assert.Equal(Convert.FromBase64String(TicketAttachmentHttpTests.SamplePng),
            await _http.GetByteArrayAsync(attachment.PreviewUrl));
    }

    [Fact]
    public async Task CallTool_CreateThenMove_RoundTripsThroughTheBoard()
    {
        var create = await _http.PostAsJsonAsync("/api/projects",
            new CreateProjectRequest("mcp-e2e-" + Guid.NewGuid().ToString("N")[..8]));
        create.EnsureSuccessStatusCode();
        var slug = (await create.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("slug").GetString()!;
        var client = await ConnectAsync();

        var created = await client.CallToolAsync("create_ticket", new Dictionary<string, object?>
        {
            ["project"] = slug,
            ["title"] = "Born over MCP",
            ["status"] = "Todo",
            ["priority"] = "Required",
            ["author"] = "lain",
        });
        Assert.NotEqual(true, created.IsError);
        var ticket = JsonDocument.Parse(((TextContentBlock)created.Content[0]).Text).RootElement;
        var id = ticket.GetProperty("id").GetInt32();
        Assert.Equal("Required", ticket.GetProperty("priority").GetString());

        var moved = await client.CallToolAsync("move_ticket", new Dictionary<string, object?>
        {
            ["project"] = slug,
            ["id"] = id,
            ["status"] = "InProgress",
        });
        Assert.NotEqual(true, moved.IsError);

        // The move is observable through the REST API — one board, two protocols.
        var viaRest = await _http.GetFromJsonAsync<JsonElement>($"/api/projects/{slug}/tickets/{id}");
        Assert.Equal("InProgress", viaRest.GetProperty("status").GetString());
    }

    [Fact]
    public async Task CallTool_Comment_RoundTripsThroughTheBoard()
    {
        var create = await _http.PostAsJsonAsync("/api/projects",
            new CreateProjectRequest("mcp-e2e-" + Guid.NewGuid().ToString("N")[..8]));
        create.EnsureSuccessStatusCode();
        var slug = (await create.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("slug").GetString()!;
        var ticketResponse = await _http.PostAsJsonAsync($"/api/projects/{slug}/tickets", new
        {
            title = "Comment target", createdBy = "owner", status = "Todo",
        });
        ticketResponse.EnsureSuccessStatusCode();
        var id = (await ticketResponse.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();
        var client = await ConnectAsync();

        var commented = await client.CallToolAsync("comment_ticket", new Dictionary<string, object?>
        {
            ["project"] = slug,
            ["id"] = id,
            ["content"] = "Added over MCP",
            ["author"] = "mcp-test",
        });

        Assert.NotEqual(true, commented.IsError);
        var viaRest = await _http.GetFromJsonAsync<JsonElement>($"/api/projects/{slug}/tickets/{id}");
        Assert.Contains(viaRest.GetProperty("comments").EnumerateArray(), comment =>
            comment.GetProperty("content").GetString() == "Added over MCP"
            && comment.GetProperty("author").GetString() == "mcp-test");
    }

    [Fact]
    public async Task CallTool_UnknownProject_ReturnsToolErrorWithGuidance()
    {
        var client = await ConnectAsync();

        var result = await client.CallToolAsync("get_ticket", new Dictionary<string, object?>
        {
            ["project"] = "no-such-project",
            ["id"] = 1,
        });

        Assert.Equal(true, result.IsError);
        var text = Assert.IsType<TextContentBlock>(Assert.Single(result.Content)).Text;
        Assert.Contains("list_projects", text);

        // A business error is scoped to one tools/call request; the MCP session remains usable.
        var recovery = await client.CallToolAsync("list_projects");
        Assert.NotEqual(true, recovery.IsError);
    }

    [Fact]
    public async Task InvalidStatus_IsRejectedByBothRestAndMcp()
    {
        var create = await _http.PostAsJsonAsync("/api/projects",
            new CreateProjectRequest("mcp-e2e-" + Guid.NewGuid().ToString("N")[..8]));
        create.EnsureSuccessStatusCode();
        var slug = (await create.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("slug").GetString()!;
        var client = await ConnectAsync();

        var rest = await _http.PostAsJsonAsync($"/api/projects/{slug}/tickets", new
        {
            title = "Invalid REST", createdBy = "owner", status = "NoSuchColumn",
        });
        var mcp = await client.CallToolAsync("create_ticket", new Dictionary<string, object?>
        {
            ["project"] = slug,
            ["title"] = "Invalid MCP",
            ["status"] = "NoSuchColumn",
        });

        Assert.Equal(HttpStatusCode.BadRequest, rest.StatusCode);
        Assert.Equal(true, mcp.IsError);
    }

    public sealed class ApiFactory : WebApplicationFactory<CreateProjectRequest>
    {
        private readonly string _dataDir;

        public ApiFactory()
        {
            _dataDir = Path.Combine(Path.GetTempPath(), "kittyclaw-mcp-endpoint-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dataDir);
            File.WriteAllText(Path.Combine(_dataDir, "settings.json"),
                """{"OnboardingSeen":true,"Language":"en","McpEnabled":true}""");
        }

        protected override void ConfigureWebHost(IWebHostBuilder builder) => builder
            .UseSetting("KITTYCLAW_DATA_DIR", _dataDir)
            .ConfigureLogging(logging => logging.ClearProviders())
            // Transport tests use disposable keys and must not depend on the owner's
            // Windows DPAPI profile or permission to write to the Windows Event Log.
            .ConfigureServices(services => services.AddSingleton<IDataProtectionProvider>(new EphemeralDataProtectionProvider()));

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            try { Directory.Delete(_dataDir, recursive: true); } catch { }
        }
    }
}

/// <summary>
/// A raw MCP `initialize` request against /mcp. 200 when the endpoint is live; anything
/// else (Blazor fallback: 400 antiforgery / 404) when the feature flag removed the route.
/// </summary>
internal static class McpInitializeProbe
{
    public static Task<HttpResponseMessage> SendAsync(HttpClient client)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/mcp")
        {
            Content = new StringContent(
                """{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18","capabilities":{},"clientInfo":{"name":"probe","version":"1.0"}}}""",
                System.Text.Encoding.UTF8, "application/json"),
        };
        request.Headers.Accept.ParseAdd("application/json");
        request.Headers.Accept.ParseAdd("text/event-stream");
        return client.SendAsync(request);
    }
}

/// <summary>
/// The default global setting keeps the endpoint unavailable while leaving REST untouched.
/// </summary>
[Collection("MCP endpoint environment")]
public sealed class McpDisabledByDefaultTests : IDisposable
{
    private sealed class DisabledFactory : WebApplicationFactory<CreateProjectRequest>
    {
        private readonly string _dataDir;

        public DisabledFactory()
        {
            _dataDir = Path.Combine(Path.GetTempPath(), "kittyclaw-mcp-disabled-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dataDir);
            File.WriteAllText(Path.Combine(_dataDir, "settings.json"),
                """{"OnboardingSeen":true,"Language":"en"}""");
        }

        protected override void ConfigureWebHost(IWebHostBuilder builder) => builder
            .UseSetting("KITTYCLAW_DATA_DIR", _dataDir);

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            try { Directory.Delete(_dataDir, recursive: true); } catch { }
        }
    }

    private readonly DisabledFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    [Fact]
    public async Task DisabledSetting_HidesTheMcpEndpoint_ButKeepsTheRestApi()
    {
        using var client = _factory.CreateClient();

        using var mcpResponse = await McpInitializeProbe.SendAsync(client);
        Assert.False(mcpResponse.IsSuccessStatusCode,
            $"MCP initialize succeeded ({(int)mcpResponse.StatusCode}) while the global setting was disabled");

        var rest = await client.GetAsync("/api/projects");
        Assert.Equal(HttpStatusCode.OK, rest.StatusCode);
    }

    [Fact]
    public async Task GlobalSetting_TogglesTheEndpointWithoutRestarting()
    {
        using var client = _factory.CreateClient();
        var settings = _factory.Services.GetRequiredService<AppSettingsService>();

        using (var disabled = await McpInitializeProbe.SendAsync(client))
            Assert.False(disabled.IsSuccessStatusCode);

        settings.McpEnabled = true;
        using (var enabled = await McpInitializeProbe.SendAsync(client))
            Assert.Equal(HttpStatusCode.OK, enabled.StatusCode);

        settings.McpEnabled = false;
        using var disabledAgain = await McpInitializeProbe.SendAsync(client);
        Assert.False(disabledAgain.IsSuccessStatusCode);
    }
}

[CollectionDefinition("MCP endpoint environment", DisableParallelization = true)]
public sealed class McpEndpointEnvironmentCollection;
