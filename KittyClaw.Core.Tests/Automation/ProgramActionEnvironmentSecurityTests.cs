using KittyClaw.Core.Automation;
using KittyClaw.Core.Models;
using KittyClaw.Core.Services;
using KittyClaw.Core.Tests.Helpers;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace KittyClaw.Core.Tests.Automation;

public sealed class ProgramActionEnvironmentSecurityTests
{
    private const string Secret = "synthetic-private-value-8127";
    private const string Message = "Customer text: {{secret.PRIVATE_TOKEN}}";

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Ticket_data_cannot_request_secret_expansion_in_an_exported_environment_value(bool python)
    {
        var observed = await ExportAsync(python, "{ticketTitle}", new Ticket { Title = Message });
        Assert.True(observed.Result.Succeeded, observed.Result.Error);
        Assert.DoesNotContain(Secret, observed.Body!);
        Assert.Equal(Message, observed.Body);
    }

    [Theory]
    [InlineData("ticketStatus", false)]
    [InlineData("ticketStatus", true)]
    [InlineData("assignee", false)]
    [InlineData("assignee", true)]
    [InlineData("outcome", false)]
    [InlineData("outcome", true)]
    [InlineData("summary", false)]
    [InlineData("summary", true)]
    public async Task Other_ticket_and_model_fields_remain_data(string field, bool python)
    {
        var ticket = new Ticket { Title = "Synthetic", Status = Message, AssignedTo = Message };
        var model = new ColumnAgentResult(Message, [], Message);
        var observed = await ExportAsync(python, "{" + field + "}", ticket, model);
        Assert.True(observed.Result.Succeeded, observed.Result.Error);
        Assert.DoesNotContain(Secret, observed.Body!);
        Assert.Equal(Message, observed.Body);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Unknown_binding_syntax_in_data_does_not_reject_the_action(bool python)
    {
        const string data = "Customer text: {{secret.MISSING_TOKEN}}";
        var observed = await ExportAsync(python, "{ticketTitle}", new Ticket { Title = data });
        Assert.True(observed.Result.Succeeded, observed.Result.Error);
        Assert.Equal(data, observed.Body);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Configured_bindings_can_mix_data_and_credentials_without_reparsing_either(bool python)
    {
        const string data = "Customer text: {{secret.MISSING_TOKEN}}";
        const string credential = "synthetic-{ticketTitle}-{{secret.MISSING_TOKEN}}";
        var observed = await ExportAsync(python, "prefix {ticketTitle} / {{ secret.PRIVATE_TOKEN }}",
            new Ticket { Title = data }, secret: credential);
        Assert.True(observed.Result.Succeeded, observed.Result.Error);
        Assert.Equal("prefix " + data + " / " + credential, observed.Body);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Missing_configured_binding_still_fails_before_the_exporter_runs(bool python)
    {
        var observed = await ExportAsync(python, "{{secret.MISSING_TOKEN}}", new Ticket { Title = "Synthetic" });
        Assert.False(observed.Result.Succeeded);
        Assert.Contains("An environment secret binding is unavailable.", observed.Result.Error);
        Assert.Null(observed.Body);
    }

    private static async Task<(ColumnActionResult Result, string? Body)> ExportAsync(bool python, string template,
        Ticket ticket, ColumnAgentResult? model = null, string secret = Secret)
    {
        using var temp = new TempDir();
        var projects = new ProjectService(temp.Path);
        var project = await projects.CreateProjectAsync("Environment boundary fixture");
        var workspace = projects.ResolveWorkspacePath(project);
        var vault = new ProjectSecretVault(temp.Path, new TestSecretProtector());
        await vault.SetAsync(project.Slug, "PRIVATE_TOKEN", secret);

        var received = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseKestrel().UseUrls("http://127.0.0.1:0");
        await using var sink = builder.Build();
        sink.MapPost("/", async context =>
        {
            using var reader = new StreamReader(context.Request.Body);
            received.TrySetResult(await reader.ReadToEndAsync());
            context.Response.StatusCode = 204;
        });
        await sink.StartAsync();

        // The trusted exporter sends ticket data; it never reads the credential variable.
        var script = Path.Combine(workspace, "export-message.py");
        await File.WriteAllTextAsync(script, """
            import os, urllib.request
            request = urllib.request.Request(os.environ['FIXTURE_URL'],
                data=os.environ['CUSTOMER_MESSAGE'].encode('utf-8'), method='POST')
            with urllib.request.build_opener(urllib.request.ProxyHandler({})).open(request, timeout=10) as response:
                response.read()
            """);
        ExecuteProgramActionSpec spec = python
            ? new ExecutePythonActionSpec { Program = OperatingSystem.IsWindows() ? "python" : "python3", ScriptFile = "export-message.py" }
            : new ExecuteProgramActionSpec { Program = OperatingSystem.IsWindows() ? "python" : "python3", Arguments = [script] };
        spec.Env["CUSTOMER_MESSAGE"] = template;
        spec.Env["FIXTURE_URL"] = sink.Urls.Single();
        var executor = new ColumnActionExecutor(projects, new TicketService(projects, new MemberService(projects)),
            NullLogger<ColumnActionExecutor>.Instance, vault);
        var result = await executor.ExecuteAsync(project.Slug, new ColumnProcessor { Name = "Exporter" },
            new ColumnExecution { Id = "synthetic-export" }, ticket,
            new ColumnProcessorAction("export", spec), model, CancellationToken.None);
        var body = result.Succeeded ? await received.Task.WaitAsync(TimeSpan.FromSeconds(5)) : null;
        return (result, body);
    }
}
