using System.Text;
using System.Text.Json;
using KittyClaw.Core.Automation;
using KittyClaw.Core.Evidence;
using KittyClaw.Core.Models;
using KittyClaw.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace KittyClaw.Web.Api;

public static partial class Endpoints
{
    private static readonly JsonSerializerOptions SseJson = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    private static void MapRuns(RouteGroupBuilder api)
    {
        if (string.Equals(Environment.GetEnvironmentVariable("KITTYCLAW_ENABLE_QA_ENDPOINTS"), "1", StringComparison.Ordinal))
        {
            api.MapPost("/projects/{slug}/qa/chat/fail-next-start", (string slug) =>
            {
                QaFailNextChatStarts[slug] = 0;
                return Results.Ok(new { armed = true });
            }).ExcludeFromDescription();

            api.MapPost("/projects/{slug}/qa/runs", (string slug, QaSeedRunsRequest req, AgentRunRegistry reg) =>
            {
                var ticketIds = req.TicketIds.Select(int.Parse).ToArray();
                if (ticketIds.Length == 0 || req.Count is < 1 or > 500)
                    return Results.BadRequest(new { error = "ticketIds and count (1..500) are required" });

                for (var i = 0; i < req.Count; i++)
                {
                    reg.Register(new AgentRun
                    {
                        RunId = $"qa-{Guid.NewGuid():N}",
                        ProjectSlug = slug,
                        TicketId = ticketIds[i % ticketIds.Length],
                        AgentName = $"qa-agent-{i + 1}",
                        SkillFile = "qa",
                        ConcurrencyGroup = $"qa-load-{i + 1}",
                        StartedAt = DateTime.UtcNow,
                    });
                }

                return Results.Ok(new { count = req.Count });
            }).ExcludeFromDescription();

            api.MapPost("/projects/{slug}/qa/chat/active", (string slug, AgentRunRegistry reg) =>
            {
                var run = reg.Register(new AgentRun
                {
                    RunId = $"qa-chat-{Guid.NewGuid():N}",
                    ProjectSlug = slug,
                    TicketId = null,
                    AgentName = "owner-chat",
                    SkillFile = "qa",
                    ConcurrencyGroup = $"chat:{slug}:owner-chat",
                    StartedAt = DateTime.UtcNow,
                    ChatTarget = "owner-chat",
                });

                return Results.Ok(new { runId = run.RunId });
            }).ExcludeFromDescription();

            api.MapPost("/projects/{slug}/qa/language", (QaSetLanguageRequest req, AppSettingsService settings) =>
            {
                settings.Language = req.Language;
                return Results.Ok(new { language = settings.Language });
            }).ExcludeFromDescription();

            api.MapPost("/projects/{slug}/qa/worktree-merges/{requestId:long}/synchronization",
                async (string slug, long requestId, QaSetSynchronizationRequest req,
                    ProjectService projects, WorktreeMergeQueueService queue) =>
                {
                    if (!Enum.TryParse<LocalCheckoutSyncStatus>(req.Status, true, out var status))
                        return Results.BadRequest(new { error = "A valid synchronization status is required" });
                    await using var db = projects.GetProjectDb(slug);
                    var changed = await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE WorktreeMergeQueue SET SyncStatus = {(int)status}, SyncError = {req.Error}, SyncConflictFiles = {req.ConflictFiles}, SyncUpdatedAt = {DateTime.UtcNow}, UpdatedAt = {DateTime.UtcNow} WHERE Id = {requestId}");
                    return changed == 0 ? Results.NotFound() : Results.Ok(await queue.GetAsync(slug, requestId));
                }).ExcludeFromDescription();

            api.MapPost("/projects/{slug}/qa/tickets/{ticketId:int}/evidence",
                (string slug, int ticketId, QaSeedEvidenceRequest req, EvidenceStore store) =>
                {
                    if (!Enum.TryParse<EvidenceStatus>(req.Status, ignoreCase: true, out var status))
                        return Results.BadRequest(new { error = "A valid evidence status is required" });

                    store.SaveTicket(new TicketEvidence
                    {
                        TicketId = ticketId.ToString(),
                        ProjectSlug = slug,
                        CapturedAt = req.CapturedAt ?? DateTime.UtcNow,
                        Status = status,
                        RunIds = ["qa-evidence"],
                    });
                    return Results.Ok(new { status = status.ToString() });
                }).ExcludeFromDescription();

            api.MapGet("/projects/{slug}/qa/tickets/{ticketId:int}/evidence/branch-diff",
                (string slug, int ticketId, string branch, string commitSha, string baseCommitSha,
                    string files, EvidenceStore store) =>
                {
                    var provenance = new EvidenceProvenance(
                        "git-branch-diff", "qa", "qa-evidence", DateTime.UtcNow, EvidenceTrust.Verified);
                    var evidence = new TicketEvidence
                    {
                        TicketId = ticketId.ToString(),
                        ProjectSlug = slug,
                        CapturedAt = DateTime.UtcNow,
                        Status = EvidenceStatus.Complete,
                        RunIds = ["qa-evidence"],
                        RepositoryState = new RepositoryState(branch, commitSha, true, [], provenance)
                        {
                            BaseCommitSha = baseCommitSha,
                        },
                    };
                    foreach (var path in files.Split('|', StringSplitOptions.RemoveEmptyEntries))
                        evidence.ChangedFiles.Add(new ChangedFile(path, FileChangeKind.Added, null, provenance));
                    store.SaveTicket(evidence);
                    return Results.Ok(new { fileCount = evidence.ChangedFiles.Count });
                }).ExcludeFromDescription();

            api.MapGet("/projects/{slug}/qa/runs/latest-input-images", (string slug, AgentRunRegistry reg) =>
            {
                var run = reg.AllForProject(slug)
                    .OrderByDescending(r => r.StartedAt)
                    .FirstOrDefault(r => r.ChatTarget is not null);
                return run is null
                    ? Results.NotFound()
                    : Results.Ok(new
                    {
                        count = run.InputImagePaths.Count,
                        extensions = run.InputImagePaths.Select(Path.GetExtension).ToArray(),
                        hashes = run.InputImageHashes,
                    });
            }).ExcludeFromDescription();
        }

        api.MapGet("/projects/{slug}/runs", HandleListRuns)
            .WithTags("Runs").WithSummary("List runs with items and pagination, 20 per page by default (pageSize 1-100). Filter by ticketId and includeCompleted. limit remains a legacy pageSize alias.")
            .AddEndpointFilter<PaginationValidationFilter>().Produces(StatusCodes.Status400BadRequest);

        // Observability (feature #2, ticket #98): list the concurrency groups currently locked for a
        // project — i.e. groups that have at least one Running run. Without this a zombie lock (a hung
        // run that never completes) is invisible until KittyClaw restarts. The lock holder is the
        // earliest-started active run in the group (that is the one HasActiveInGroup keys on).
        api.MapGet("/projects/{slug}/concurrency-groups", HandleListConcurrencyGroups)
            .WithTags("Runs");

        api.MapGet("/projects/{slug}/runs/{runId}", HandleGetRun).WithTags("Runs")
            .WithSummary("Read run details with 5 buffered events by default (pageSize 1-100). eventsPage starts at 1 (newest), with chronological entries and eventsPagination metadata. Only retained buffered events are available.")
            .AddEndpointFilter<PaginationValidationFilter>().Produces(StatusCodes.Status400BadRequest);

        api.MapGet("/projects/{slug}/runs/{runId}/stream", async (string slug, string runId, string? since, HttpContext http, AgentRunRegistry reg, CancellationToken ct) =>
        {
            var run = reg.Get(runId);
            if (run is null || run.ProjectSlug != slug) { http.Response.StatusCode = 404; return; }
            http.Response.Headers.ContentType = "text/event-stream";
            http.Response.Headers.CacheControl = "no-cache";
            http.Response.Headers["X-Accel-Buffering"] = "no";

            // Optional ?since=<ISO timestamp> filter: replay only buffer events strictly after that
            // instant. Used when a chat drawer reattaches mid-run and already has all events up to
            // its latest persisted message — without this, the buffered events would re-render as
            // duplicates.
            DateTime? sinceUtc = null;
            if (!string.IsNullOrWhiteSpace(since)
                && DateTime.TryParse(since, null, System.Globalization.DateTimeStyles.RoundtripKind, out var parsed))
            {
                sinceUtc = parsed.ToUniversalTime();
            }

            var queue = new KittyClaw.Web.Services.RunEventStreamBuffer(http.Abort);
            void handler(StreamEvent ev) => queue.Add(ev);
            run.OnEvent += handler;

            try
            {
                foreach (var ev in run.SnapshotBuffer())
                {
                    if (sinceUtc is not null && ev.At <= sinceUtc.Value) continue;
                    await WriteSseAsync(http.Response, ev, ct);
                }

                while (!ct.IsCancellationRequested && run.Status == AgentRunStatus.Running)
                {
                    while (queue.Reader.TryRead(out var ev))
                        await WriteSseAsync(http.Response, ev, ct);
                    try { await Task.Delay(200, ct); } catch { break; }
                }
                while (queue.Reader.TryRead(out var ev))
                    await WriteSseAsync(http.Response, ev, ct);
                await WriteSseRawAsync(http.Response, "event: end\ndata: {}\n\n", ct);
            }
            finally { run.OnEvent -= handler; }
        }).WithTags("Runs");

        api.MapPost("/projects/{slug}/runs/{runId}/steer", HandleSteerRun).WithTags("Runs");

        api.MapPost("/projects/{slug}/runs/{runId}/stop", HandleStopRun).WithTags("Runs");

        api.MapGet("/projects/{slug}/runs/{runId}/evidence", HandleGetRunEvidence).WithTags("Runs");

        api.MapPost("/projects/{slug}/runs/{runId}/retry", HandleRetryRun).WithTags("Runs");
    }

    private sealed record QaSeedEvidenceRequest(string Status, DateTime? CapturedAt = null);

    private sealed record QaSetLanguageRequest(string Language);
    private sealed record QaSetSynchronizationRequest(string Status, string? Error, string? ConflictFiles);

    private sealed record QaSeedRunsRequest(IReadOnlyList<string> TicketIds, int Count);

    private static async Task WriteSseAsync(HttpResponse res, StreamEvent ev, CancellationToken ct)
    {
        var payload = JsonSerializer.Serialize(ev, SseJson);
        await WriteSseRawAsync(res, $"data: {payload}\n\n", ct);
    }

    private static async Task WriteSseRawAsync(HttpResponse res, string frame, CancellationToken ct)
    {
        var bytes = Encoding.UTF8.GetBytes(frame);
        await res.Body.WriteAsync(bytes, ct);
        await res.Body.FlushAsync(ct);
    }

    // Shared application handlers used by REST endpoints and MCP tools.
    internal static IResult HandleListRuns(string slug, AgentRunRegistry reg,
        bool? includeCompleted, int? ticketId, int? limit = null, int page = 1, int pageSize = 20)
    {
        if (limit.HasValue && pageSize != 20)
            return Results.BadRequest(new { error = "Use pageSize or its legacy limit alias, not both." });
        var pagination = new PageRequest(page, limit ?? pageSize);
        pagination.Validate();
        var runs = includeCompleted == true ? reg.AllForProject(slug) : reg.ActiveForProject(slug);
        var selected = pagination.Slice(runs.Where(r => ticketId is null || r.TicketId == ticketId)
            .OrderByDescending(r => r.StartedAt).ThenByDescending(r => r.RunId, StringComparer.Ordinal));
        var items = selected.Items.Select(r => new
        {
            r.RunId, r.AgentName, r.SkillFile, r.TicketId, r.ConcurrencyGroup,
            r.StartedAt, r.SessionId, r.WorkingDirectory, r.WorkingFilesPath, status = r.Status.ToString(),
            r.CliVersion,
            r.TotalTokens, r.TotalCostUsd, r.CostIsEstimated,
        }).ToArray();
        return Results.Ok(new { items, selected.Pagination });
    }

    internal static IResult HandleGetRun(string slug, string runId, AgentRunRegistry reg, int eventsPage = 1, int pageSize = 5)
    {
        var pagination = new PageRequest(eventsPage, pageSize);
        pagination.Validate();
        var run = reg.Get(runId);
        if (run is null || run.ProjectSlug != slug) return Results.NotFound();
        var events = pagination.Slice(run.SnapshotBuffer().Reverse());
        return Results.Ok(new
        {
            run.RunId, run.AgentName, run.SkillFile, run.TicketId, run.ConcurrencyGroup,
            run.StartedAt, run.EndedAt, run.SessionId, run.ExitCode,
            run.WorkingDirectory,
            run.WorkingFilesPath,
            run.CliVersion,
            status = run.Status.ToString(),
            run.InputTokens, run.OutputTokens, run.CacheReadTokens, run.CacheWriteTokens,
            run.TotalTokens, run.TotalCostUsd, run.CostIsEstimated,
            events = events.Items.Reverse().ToArray(),
            eventsPagination = events.Pagination,
        });
    }

    internal static async Task<IResult> HandleSteerRun(string slug, string runId, SteerRunRequest req, AgentRunRegistry reg, ChatService cs, string? model)
    {
        var run = reg.Get(runId);
        if (run is null || run.ProjectSlug != slug) return Results.NotFound();
        if (run.Status != AgentRunStatus.Running) return Results.BadRequest(new { error = "Run is not active." });
        var (imagePaths, imageError) = await PersistChatImagesAsync(req.Images, "", $"{runId}-steer-{Guid.NewGuid():N}");
        if (imageError is not null)
            return Results.BadRequest(new { error = "image_rejected", reason = imageError });

        var steerText = req.Text;
        if (string.IsNullOrWhiteSpace(req.Text) && imagePaths is not { Count: > 0 })
            return Results.BadRequest(new { error = "empty_steer" });
        if (imagePaths is { Count: > 0 })
        {
            if (!run.TryAddTemporarySteerImagePaths(imagePaths))
            {
                CleanupChatImageFiles(imagePaths);
                return Results.BadRequest(new { error = "Run is not active." });
            }
            steerText += "\n\n[Attached images]\n" + string.Join("\n", imagePaths.Select(path => $"- {path}"));
        }
        await run.SteeringQueue.Writer.WriteAsync(steerText);
        var targetModel = model ?? run.Model; // Use provided model or the run's current model
        if (!string.IsNullOrEmpty(run.ChatTarget))
            await cs.AppendAsync(slug, run.ChatTarget, "inject", req.Text, targetModel, images: req.Images?
                .Select(i => new ChatMessageImage(i.DataUrl, i.Mime, i.Name, i.SizeBytes))
                .ToList());
        return Results.NoContent();
    }

    internal static async Task<IResult> HandleStopRun(string slug, string runId, AgentRunRegistry reg, CancellationToken ct)
    {
        var run = reg.Get(runId);
        if (run is null || run.ProjectSlug != slug) return Results.NotFound();
        await AgentRunLifecycle.CancelAndWaitForRunsAsync([run], ct);
        return Results.NoContent();
    }

    internal static async Task<IResult> HandleRetryRun(string slug, string runId,
        AgentRunRegistry reg, ProjectService ps, TicketService ts, AgentRunner runner)
    {
        var run = reg.Get(runId);
        if (run is null || run.ProjectSlug != slug) return Results.NotFound();
        if (run.Status == AgentRunStatus.Running)
            return Results.BadRequest(new { error = "Run is still active." });
        if (reg.HasActiveInGroup(slug, run.ConcurrencyGroup))
            return Results.BadRequest(new { error = "An agent is already running in this group." });

        var project = await ps.GetProjectAsync(slug);
        if (project is null) return Results.NotFound();

        string? ticketTitle = null, ticketStatus = null;
        if (run.TicketId is int tid)
        {
            var ticket = await ts.GetTicketAsync(slug, tid);
            ticketTitle = ticket?.Title;
            ticketStatus = ticket?.Status;
        }

        var newRunId = Guid.NewGuid().ToString("N");
        var routing = ModelRouting.Resolve(run.Model, project.LocalModelBaseUrl);
        // Same cross-provider fallback resolution as column dispatch: an unusable fallback
        // is dropped rather than failing the retry.
        var fallbackModel = project.FallbackModel;
        var fallbackRouting = fallbackModel is null ? null : ModelRouting.Resolve(fallbackModel, project.LocalModelBaseUrl);
        if (fallbackRouting?.Error is not null) { fallbackModel = null; fallbackRouting = null; }
        var target = routing.ToTarget(run.Model);
        var fallbackTarget = fallbackModel is null || fallbackRouting is null
            ? null
            : fallbackRouting.ToTarget(fallbackModel);
        var ctx = new AgentRunContext
        {
            ProjectSlug = slug,
            WorkspacePath = ps.ResolveWorkspacePath(project),
            AgentName = run.AgentName,
            SkillFile = run.SkillFile,
            TicketId = run.TicketId,
            TicketTitle = ticketTitle,
            TicketStatus = ticketStatus,
            ConcurrencyGroup = run.ConcurrencyGroup,
            Target = target,
            FallbackTarget = fallbackTarget,
            RetryOnResumeFailure = true,
            PresetRunId = newRunId,
            MaxRunDuration = TimeSpan.FromMinutes(30),
        };
        _ = runner.RunAsync(ctx, CancellationToken.None);
        return Results.Ok(new { runId = newRunId });
    }

    internal static IResult HandleGetRunEvidence(string slug, string runId, EvidenceStore store, AgentRunRegistry reg)
    {
        var run = reg.Get(runId);
        if (run is not null && run.ProjectSlug != slug) return Results.NotFound();
        var evidence = store.LoadRun(slug, runId);
        if (evidence is not null && !string.Equals(evidence.ProjectSlug, slug, StringComparison.Ordinal))
            return Results.NotFound();
        if (evidence is null) return Results.NotFound();
        EvidenceStore.ApplyStaleness(evidence, EvidenceStore.DefaultStalenessThreshold);
        return Results.Ok(evidence);
    }

    internal static IResult HandleListConcurrencyGroups(string slug, AgentRunRegistry reg)
    {
        return Results.Ok(reg.ActiveForProject(slug)
            .GroupBy(r => r.ConcurrencyGroup)
            .Select(g =>
            {
                var holder = g.OrderBy(r => r.StartedAt).First();
                return new
                {
                    group = g.Key,
                    runId = holder.RunId,
                    agentName = holder.AgentName,
                    ticketId = holder.TicketId,
                    lockedAt = holder.StartedAt,
                    lastActivityAt = holder.LastActivityAt,
                    lockTimeoutMinutes = holder.LockTimeoutMinutes,
                    activeRuns = g.Count(),
                };
            })
            .OrderBy(x => x.group));
    }
}
