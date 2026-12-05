using System.ComponentModel;
using System.Text.Json;
using KittyClaw.Core.Automation;
using KittyClaw.Core.Evidence;
using KittyClaw.Core.Models;
using KittyClaw.Core.Services;
using KittyClaw.Web.Services;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace KittyClaw.Web.Api;

/// <summary>Management and observability tools sharing the REST application handlers.</summary>
[McpServerToolType]
public sealed class McpManagementTools(IServiceProvider services, ProjectService projects)
{
    [McpServerTool(Name = "insert_ticket_image", ReadOnly = false, Destructive = false, Idempotent = false)]
    [Description("Attach a PNG, JPEG, GIF or WebP up to 10 MiB and append it as a Markdown image in the existing ticket description. Returns the attachment id, download URL, preview URL and Markdown. Reuse an idempotency key to retry without appending the image twice.")]
    public Task<JsonElement> InsertTicketImage(
        [Description("Project slug from list_projects.")] string project,
        [Description("Ticket id.")] int id,
        [Description("Image filename, used as the alternate text.")] string fileName,
        [Description("Standard base64 of the image bytes, without a data URL prefix.")] string contentBase64,
        [Description("Name of the person or agent adding the image.")] string author = "owner",
        [Description("Stable key for retries of the same upload.")] string? idempotencyKey = null,
        CancellationToken cancellationToken = default) =>
        ExecuteAsync(project, () => Endpoints.HandleInsertTicketImage(project, id, fileName, author, contentBase64, idempotencyKey,
            services.GetRequiredService<TicketAttachmentService>(), services.GetRequiredService<BoardUpdateNotifier>(), cancellationToken));

    [McpServerTool(Name = "apply_ticket_improvement", ReadOnly = false, Destructive = true, Idempotent = false)]
    [Description("Atomically apply a reviewed ticket description and acceptance criteria. Supply author and expectedUpdatedAt equal to ticketUpdatedAt returned by analyze_ticket_improvement. A changed ticket is rejected (409) with no partial writes. Preserves unchanged criteria and their evidence. Does not run a model or create subtickets.")]
    public Task<JsonElement> ApplyTicketImprovement(string project, int id, ApplyTicketImprovementRequest request) =>
        ExecuteAsync(project, () => Endpoints.HandleApplyTicketImprovement(project, id, request, projects,
            services.GetRequiredService<TicketService>(), services.GetRequiredService<BoardUpdateNotifier>()));

    [McpServerTool(Name = "analyze_ticket_improvement", ReadOnly = false, Destructive = false, Idempotent = false)]
    [Description("Launch AI analysis to propose a deeper version of an existing ticket, preserving its scope. Returns four-point analysis, description, acceptance criteria and the analyzed ticket revision. Does not modify tickets. Consumes model usage. Set request.split=true to propose a breakdown instead.")]
    public Task<JsonElement> AnalyzeTicketImprovement(string project, int id,
        AnalyzeTicketImprovementRequest request, CancellationToken cancellationToken) =>
        ExecuteAsync(project, () => Endpoints.HandleAnalyzeTicketImprovement(project, id, request, projects,
            services.GetRequiredService<TicketService>(), services.GetRequiredService<ITicketImprovementAnalyzer>(),
            cancellationToken));

    [McpServerTool(Name = "focus_ticket", ReadOnly = false, Destructive = false, Idempotent = false)]
    [Description("Bring a ticket card into view and highlight it in connected kanban views of the same project, selecting its pipeline and parent board. Does not open the detail panel or change the ticket. Returns a URL usable when no project view is connected.")]
    public Task<JsonElement> FocusTicket(string project, int id) =>
        ExecuteAsync(project, () => Endpoints.HandleFocusTicket(project, id,
            services.GetRequiredService<TicketService>(), services.GetRequiredService<BoardFocusService>(), projects));

    [McpServerTool(Name = "ask_ticket_question", ReadOnly = false, Destructive = false, Idempotent = false)]
    [Description("Ask the owner a persistent multiple-choice question in the ticket automation queue. Pauses the current column execution. Supply its executionId when available. After this tool succeeds, stop work and finish the run; KittyClaw resumes the processor after the owner's answer. Requires an enabled processor in the ticket's current column. Never bury confirmation requests in comments.")]
    public Task<JsonElement> AskTicketQuestion(string project, int id, AskTicketQuestionRequest request) =>
        ExecuteAsync(project, () => Endpoints.HandleAskTicketQuestion(project, id, request,
            services.GetRequiredService<ColumnExecutionService>(), services.GetRequiredService<BoardUpdateNotifier>()));

    [McpServerTool(Name = "list_ticket_questions", ReadOnly = true, Destructive = false, Idempotent = true)]
    [Description("Read pending and answered ticket questions, including owner answers, in creation order.")]
    public Task<JsonElement> ListTicketQuestions(string project, int id) =>
        ExecuteAsync(project, () => Endpoints.HandleListTicketQuestions(project, id,
            services.GetRequiredService<ColumnExecutionService>(), services.GetRequiredService<TicketService>()));

    [McpServerTool(Name = "answer_ticket_question", ReadOnly = false, Destructive = false, Idempotent = false)]
    [Description("Record the owner's explicit answer to a ticket question and queue the processor to resume (may launch an agent). Requires an actual human answer; never choose or invent an answer on the owner's behalf.")]
    public Task<JsonElement> AnswerTicketQuestion(string project, int id, string questionId, AnswerTicketQuestionRequest request) =>
        ExecuteAsync(project, () => Endpoints.HandleAnswerTicketQuestion(project, id, questionId, request,
            services.GetRequiredService<ColumnExecutionService>(), services.GetRequiredService<ColumnProcessingEngine>(),
            services.GetRequiredService<BoardUpdateNotifier>()));

    [McpServerTool(Name = "update_ticket", ReadOnly = false, Destructive = true, Idempotent = false)]
    [Description("Update ticket fields together, including status and assignee. Use expectedStatus to detect concurrent transitions. Set request.focus=true to reveal the card in its resulting kanban column without opening the detail panel.")]
    public Task<JsonElement> UpdateTicket(
        [Description("Project slug from list_projects.")] string project,
        [Description("Ticket id.")] int id,
        [Description("Fields for this operation.")] UpdateTicketRequest request) =>
        ExecuteAsync(project, () => Endpoints.HandleUpdateTicket(project, id, request, services.GetRequiredService<TicketService>(), services.GetRequiredService<BoardUpdateNotifier>(), services.GetRequiredService<BoardFocusService>()));

    [McpServerTool(Name = "schedule_ticket", ReadOnly = false, Destructive = true, Idempotent = false)]
    [Description("Schedule a ticket for a future time and target status. Set request.focus=true to highlight its card in Scheduled after success without opening the detail panel. Defaults to false.")]
    public Task<JsonElement> ScheduleTicket(
        [Description("Project slug from list_projects.")] string project,
        [Description("Ticket id.")] int id,
        [Description("Fields for this operation.")] ScheduleTicketRequest request) =>
        ExecuteAsync(project, () => Endpoints.HandleScheduleTicket(project, id, request, services.GetRequiredService<TicketService>(), services.GetRequiredService<BoardUpdateNotifier>(), services.GetRequiredService<BoardFocusService>()));

    [McpServerTool(Name = "delete_ticket", ReadOnly = false, Destructive = true, Idempotent = true)]
    [Description("Permanently delete a ticket.")]
    public Task<JsonElement> DeleteTicket(
        [Description("Project slug from list_projects.")] string project,
        [Description("Ticket id.")] int id) =>
        ExecuteAsync(project, () => Endpoints.HandleDeleteTicket(project, id, services.GetRequiredService<TicketService>(), services.GetRequiredService<BoardUpdateNotifier>()));

    [McpServerTool(Name = "set_ticket_parent", ReadOnly = false, Destructive = false, Idempotent = true)]
    [Description("Attach a ticket to a parent ticket, validating the hierarchy. Set request.focus=true to highlight its card in the parent's kanban without opening the detail panel. Defaults to false.")]
    public Task<JsonElement> SetTicketParent(
        [Description("Project slug from list_projects.")] string project,
        [Description("Ticket id.")] int id,
        [Description("Fields for this operation.")] SetParentRequest request) =>
        ExecuteAsync(project, () => Endpoints.HandleSetTicketParent(project, id, request, services.GetRequiredService<TicketService>(), services.GetRequiredService<BoardUpdateNotifier>(), services.GetRequiredService<BoardFocusService>()));

    [McpServerTool(Name = "remove_ticket_parent", ReadOnly = false, Destructive = true, Idempotent = true)]
    [Description("Detach a ticket from its parent. Set focus=true to highlight its card in the main kanban without opening the detail panel. Defaults to false.")]
    public Task<JsonElement> RemoveTicketParent(
        [Description("Project slug from list_projects.")] string project,
        [Description("Ticket id.")] int id,
        [Description("Focus the detached card in the main kanban. Defaults to false.")] bool focus = false) =>
        ExecuteAsync(project, () => Endpoints.HandleRemoveTicketParent(project, id, services.GetRequiredService<TicketService>(), services.GetRequiredService<BoardUpdateNotifier>(), services.GetRequiredService<BoardFocusService>(), focus));

    [McpServerTool(Name = "add_ticket_dependency", ReadOnly = false, Destructive = false, Idempotent = false)]
    [Description("Add a blocking dependency, validating cycles and ticket ownership.")]
    public Task<JsonElement> AddTicketDependency(
        [Description("Project slug from list_projects.")] string project,
        [Description("Ticket id.")] int id,
        [Description("Fields for this operation.")] AddDependencyRequest request) =>
        ExecuteAsync(project, () => Endpoints.HandleAddTicketDependency(project, id, request, services.GetRequiredService<TicketService>()));

    [McpServerTool(Name = "remove_ticket_dependency", ReadOnly = false, Destructive = true, Idempotent = true)]
    [Description("Remove a dependency edge by its dependency id.")]
    public Task<JsonElement> RemoveTicketDependency(
        [Description("Project slug from list_projects.")] string project,
        [Description("Ticket id.")] int id,
        [Description("Dependency edge id, not the blocking ticket id.")] int depId) =>
        ExecuteAsync(project, () => Endpoints.HandleRemoveTicketDependency(project, id, depId, services.GetRequiredService<TicketService>()));

    [McpServerTool(Name = "update_ticket_comment", ReadOnly = false, Destructive = true, Idempotent = false)]
    [Description("Edit an existing ticket comment.")]
    public Task<JsonElement> UpdateTicketComment(
        [Description("Project slug from list_projects.")] string project,
        [Description("Ticket id.")] int id,
        [Description("Comment id from get_ticket.")] int commentId,
        [Description("Fields for this operation.")] UpdateCommentRequest request) =>
        ExecuteAsync(project, () => Endpoints.HandleUpdateTicketComment(project, id, commentId, request, services.GetRequiredService<TicketService>(), services.GetRequiredService<BoardUpdateNotifier>()));

    [McpServerTool(Name = "delete_ticket_comment", ReadOnly = false, Destructive = true, Idempotent = true)]
    [Description("Permanently delete a ticket comment.")]
    public Task<JsonElement> DeleteTicketComment(
        [Description("Project slug from list_projects.")] string project,
        [Description("Ticket id.")] int id,
        [Description("Comment id from get_ticket.")] int commentId) =>
        ExecuteAsync(project, () => Endpoints.HandleDeleteTicketComment(project, id, commentId, services.GetRequiredService<TicketService>(), services.GetRequiredService<BoardUpdateNotifier>()));

    [McpServerTool(Name = "reorder_ticket", ReadOnly = false, Destructive = true, Idempotent = false)]
    [Description("Change ticket position and status using workflow routing validation. Set request.focus=true to highlight the card in its destination kanban column without opening the detail panel.")]
    public Task<JsonElement> ReorderTicket(
        [Description("Project slug from list_projects.")] string project,
        [Description("Ticket id.")] int id,
        [Description("Fields for this operation.")] ReorderTicketRequest request) =>
        ExecuteAsync(project, () => Endpoints.HandleReorderTicket(project, id, request, services.GetRequiredService<TicketService>(), services.GetRequiredService<BoardUpdateNotifier>(), services.GetRequiredService<BoardFocusService>()));

    [McpServerTool(Name = "transfer_ticket", ReadOnly = false, Destructive = true, Idempotent = false)]
    [Description("Transfer a complete ticket tree and history to another project. Set request.focus=true to highlight the transferred card in the target project's kanban without opening the detail panel. Connected source and target project views navigate to the destination card.")]
    public Task<JsonElement> TransferTicket(
        [Description("Project slug from list_projects.")] string project,
        [Description("Ticket id.")] int id,
        [Description("Fields for this operation.")] TransferTicketRequest request) =>
        ExecuteAsync(project, () => Endpoints.HandleTransferTicket(project, id, request, services.GetRequiredService<TicketTransferService>(), services.GetRequiredService<BoardUpdateNotifier>(),
            services.GetRequiredService<TicketService>(), services.GetRequiredService<BoardFocusService>()));

    [McpServerTool(Name = "get_ticket_evidence", ReadOnly = true, Destructive = false, Idempotent = true)]
    [Description("Read ticket evidence with current staleness indicators.")]
    public Task<JsonElement> GetTicketEvidence(
        [Description("Project slug from list_projects.")] string project,
        [Description("Ticket id.")] int id) =>
        ExecuteAsync(project, () => Endpoints.HandleGetTicketEvidence(project, id, services.GetRequiredService<EvidenceStore>(), services.GetRequiredService<TicketService>()));

    [McpServerTool(Name = "get_ticket_brief", ReadOnly = true, Destructive = false, Idempotent = true)]
    [Description("Read the decision brief composed from ticket evidence.")]
    public Task<JsonElement> GetTicketBrief(
        [Description("Project slug from list_projects.")] string project,
        [Description("Ticket id.")] int id) =>
        ExecuteAsync(project, () => Endpoints.HandleGetTicketBrief(project, id, services.GetRequiredService<EvidenceStore>(), services.GetRequiredService<TicketService>()));

    [McpServerTool(Name = "create_project", ReadOnly = false, Destructive = false, Idempotent = false)]
    [Description("Create a KittyClaw project.")]
    public Task<JsonElement> CreateProject(
        [Description("Fields for this operation.")] CreateProjectRequest request) =>
        ExecuteAsync(null, () => Endpoints.HandleCreateProject(request, services.GetRequiredService<ProjectService>()));

    [McpServerTool(Name = "get_project", ReadOnly = true, Destructive = false, Idempotent = true)]
    [Description("Read project configuration.")]
    public Task<JsonElement> GetProject(
        [Description("Project slug from list_projects.")] string project) =>
        ExecuteAsync(project, () => Endpoints.HandleGetProject(project, services.GetRequiredService<ProjectService>()));

    [McpServerTool(Name = "update_project", ReadOnly = false, Destructive = true, Idempotent = false)]
    [Description("Configure workspace, fallback model, worktrees and runtime boundary enforcement.")]
    public Task<JsonElement> UpdateProject(
        [Description("Project slug from list_projects.")] string project,
        [Description("Fields for this operation.")] UpdateProjectRequest request) =>
        ExecuteAsync(project, () => Endpoints.HandleUpdateProject(project, request, services.GetRequiredService<ProjectService>()));

    [McpServerTool(Name = "toggle_project_pause", ReadOnly = false, Destructive = true, Idempotent = false)]
    [Description("Toggle project pause. Pausing cancels and waits for active runs; resuming permits dispatch.")]
    public Task<JsonElement> ToggleProjectPause(
        [Description("Project slug from list_projects.")] string project,
        CancellationToken cancellationToken = default) =>
        ExecuteAsync(project, () => Endpoints.HandleToggleProjectPause(project, services.GetRequiredService<ProjectService>(), services.GetRequiredService<AgentRunRegistry>(), cancellationToken));

    [McpServerTool(Name = "configure_local_model", ReadOnly = false, Destructive = true, Idempotent = false)]
    [Description("Configure the project local model endpoint and name.")]
    public Task<JsonElement> ConfigureLocalModel(
        [Description("Project slug from list_projects.")] string project,
        [Description("Fields for this operation.")] SaveLocalModelConfigRequest request) =>
        ExecuteAsync(project, () => Endpoints.HandleConfigureLocalModel(project, request,
            services.GetRequiredService<ProjectService>(), services.GetRequiredService<ConversationModelCatalog>()));

    [McpServerTool(Name = "create_member", ReadOnly = false, Destructive = false, Idempotent = false)]
    [Description("Create a project member.")]
    public Task<JsonElement> CreateMember(
        [Description("Project slug from list_projects.")] string project,
        [Description("Fields for this operation.")] CreateMemberRequest request) =>
        ExecuteAsync(project, () => Endpoints.HandleCreateMember(project, request, services.GetRequiredService<MemberService>(), services.GetRequiredService<BoardUpdateNotifier>()));

    [McpServerTool(Name = "update_member", ReadOnly = false, Destructive = true, Idempotent = false)]
    [Description("Update member name and default model.")]
    public Task<JsonElement> UpdateMember(
        [Description("Project slug from list_projects.")] string project,
        [Description("Member id from board_overview.")] int memberId,
        [Description("Fields for this operation.")] UpdateMemberRequest request) =>
        ExecuteAsync(project, () => Endpoints.HandleUpdateMember(project, memberId, request, services.GetRequiredService<MemberService>(), services.GetRequiredService<BoardUpdateNotifier>()));

    [McpServerTool(Name = "delete_member", ReadOnly = false, Destructive = true, Idempotent = true)]
    [Description("Delete a project member. The owner is protected.")]
    public Task<JsonElement> DeleteMember(
        [Description("Project slug from list_projects.")] string project,
        [Description("Member id from board_overview.")] int memberId) =>
        ExecuteAsync(project, () => Endpoints.HandleDeleteMember(project, memberId, services.GetRequiredService<MemberService>(), services.GetRequiredService<BoardUpdateNotifier>()));

    [McpServerTool(Name = "list_columns", ReadOnly = true, Destructive = false, Idempotent = true)]
    [Description("List columns, optionally within a pipeline.")]
    public Task<JsonElement> ListColumns(
        [Description("Project slug from list_projects.")] string project,
        [Description("Pipeline id from list_pipelines.")] int? pipelineId = null) =>
        ExecuteAsync(project, () => Endpoints.HandleListColumns(project, pipelineId, services.GetRequiredService<ColumnService>()));

    [McpServerTool(Name = "create_column", ReadOnly = false, Destructive = false, Idempotent = false)]
    [Description("Create a workflow column with role and user guidance.")]
    public Task<JsonElement> CreateColumn(
        [Description("Project slug from list_projects.")] string project,
        [Description("Fields for this operation.")] CreateColumnRequest request) =>
        ExecuteAsync(project, () => Endpoints.HandleCreateColumn(project, request, services.GetRequiredService<ColumnService>(), services.GetRequiredService<BoardUpdateNotifier>()));

    [McpServerTool(Name = "update_column", ReadOnly = false, Destructive = true, Idempotent = false)]
    [Description("Update column name, color, role or guidance.")]
    public Task<JsonElement> UpdateColumn(
        [Description("Project slug from list_projects.")] string project,
        [Description("Column id from list_columns.")] int columnId,
        [Description("Fields for this operation.")] UpdateColumnRequest request) =>
        ExecuteAsync(project, () => Endpoints.HandleUpdateColumn(project, columnId, request, services.GetRequiredService<ColumnService>(), services.GetRequiredService<BoardUpdateNotifier>()));

    [McpServerTool(Name = "delete_column", ReadOnly = false, Destructive = true, Idempotent = true)]
    [Description("Delete a column and move its tickets to the specified status.")]
    public Task<JsonElement> DeleteColumn(
        [Description("Project slug from list_projects.")] string project,
        [Description("Column id from list_columns.")] int columnId,
        [Description("Target status for tickets from the deleted column.")] string moveTicketsTo) =>
        ExecuteAsync(project, () => Endpoints.HandleDeleteColumn(project, columnId, moveTicketsTo, services.GetRequiredService<ColumnService>(), services.GetRequiredService<BoardUpdateNotifier>()));

    [McpServerTool(Name = "reorder_column", ReadOnly = false, Destructive = true, Idempotent = false)]
    [Description("Reorder a workflow column.")]
    public Task<JsonElement> ReorderColumn(
        [Description("Project slug from list_projects.")] string project,
        [Description("Fields for this operation.")] ReorderColumnRequest request) =>
        ExecuteAsync(project, () => Endpoints.HandleReorderColumn(project, request, services.GetRequiredService<ColumnService>(), services.GetRequiredService<BoardUpdateNotifier>()));

    [McpServerTool(Name = "list_pipelines", ReadOnly = true, Destructive = false, Idempotent = true)]
    [Description("List project pipelines.")]
    public Task<JsonElement> ListPipelines(
        [Description("Project slug from list_projects.")] string project) =>
        ExecuteAsync(project, () => Endpoints.HandleListPipelines(project, services.GetRequiredService<PipelineService>()));

    [McpServerTool(Name = "create_pipeline", ReadOnly = false, Destructive = false, Idempotent = false)]
    [Description("Create a project pipeline.")]
    public Task<JsonElement> CreatePipeline(
        [Description("Project slug from list_projects.")] string project,
        [Description("Fields for this operation.")] CreatePipelineRequest request) =>
        ExecuteAsync(project, () => Endpoints.HandleCreatePipeline(project, request, services.GetRequiredService<PipelineService>(), services.GetRequiredService<BoardUpdateNotifier>()));

    [McpServerTool(Name = "update_pipeline", ReadOnly = false, Destructive = true, Idempotent = false)]
    [Description("Rename a project pipeline.")]
    public Task<JsonElement> UpdatePipeline(
        [Description("Project slug from list_projects.")] string project,
        [Description("Pipeline id from list_pipelines.")] int pipelineId,
        [Description("Fields for this operation.")] UpdatePipelineRequest request) =>
        ExecuteAsync(project, () => Endpoints.HandleUpdatePipeline(project, pipelineId, request, services.GetRequiredService<PipelineService>(), services.GetRequiredService<BoardUpdateNotifier>()));

    [McpServerTool(Name = "list_column_scheduled_tasks", ReadOnly = true, Destructive = false, Idempotent = true)]
    [Description("List independent scheduled tasks and their next/last execution state. Optionally filter by column. Actions include executePython, executeProgram, executePowerShell, HTTP and ticket actions.")]
    public Task<JsonElement> ListColumnScheduledTasks(string project, int? columnId = null) =>
        ExecuteAsync(project, () => Endpoints.HandleListColumnScheduledTasks(project, columnId, projects,
            services.GetRequiredService<ColumnService>(), services.GetRequiredService<ColumnScheduledTaskService>()));

    [McpServerTool(Name = "save_column_scheduled_tasks", ReadOnly = false, Destructive = true, Idempotent = false)]
    [Description("Replace ALL independent scheduled tasks of a column. Read first and preserve existing task IDs and every task you want to keep; omitted tasks are deleted. Omit an ID only for a new task. Empty tasks removes all. Configure name, five-field cron, timeZoneId, enabled, ticketScope and ordered actions. FirstTicket scope is required for comments/labels. Enabled tasks can execute programs or HTTP requests when due, without an agent.")]
    public Task<JsonElement> SaveColumnScheduledTasks(string project, int columnId, SaveColumnScheduledTasksRequest request) =>
        ExecuteAsync(project, () => Endpoints.HandleSaveColumnScheduledTasks(project, columnId, request, projects,
            services.GetRequiredService<ColumnService>(), services.GetRequiredService<ColumnScheduledTaskService>(),
            services.GetRequiredService<BoardUpdateNotifier>()));

    [McpServerTool(Name = "delete_column_scheduled_tasks", ReadOnly = false, Destructive = true, Idempotent = true)]
    [Description("Delete ALL scheduled task definitions of a column. Does not delete its processor or tickets.")]
    public Task<JsonElement> DeleteColumnScheduledTasks(string project, int columnId) =>
        ExecuteAsync(project, () => Endpoints.HandleDeleteColumnScheduledTasks(project, columnId, projects,
            services.GetRequiredService<ColumnService>(), services.GetRequiredService<ColumnScheduledTaskService>(),
            services.GetRequiredService<BoardUpdateNotifier>()));

    [McpServerTool(Name = "get_column_processor", ReadOnly = true, Destructive = false, Idempotent = true)]
    [Description("Read a column agent processor configuration.")]
    public Task<JsonElement> GetColumnProcessor(
        [Description("Project slug from list_projects.")] string project,
        [Description("Column id from list_columns.")] int columnId) =>
        ExecuteAsync(project, () => Endpoints.HandleGetColumnProcessor(project, columnId, services.GetRequiredService<ColumnProcessorService>()));

    [McpServerTool(Name = "save_column_processor", ReadOnly = false, Destructive = true, Idempotent = true)]
    [Description("Configure a column in temporal order: entry gates are separate column settings; choose disabled, agent, JEV triage or JEV evidence review, then configure its applicable preparation, execution, final assessments/evidence, routing and actions. JEV profile selection precedes dispatch; JEV post-agent routing follows the saved result. In both JEV-only modes explicitly choose jevFallbackToAgent for uncertainty or unavailability; new definitions should send false unless an agent fallback is intended. Read existing values and preserve unspecified settings on updates. Scheduled tasks remain independent. Enabled processors can dispatch agents.")]
    public Task<JsonElement> SaveColumnProcessor(
        [Description("Project slug from list_projects.")] string project,
        [Description("Column id from list_columns.")] int columnId,
        [Description("Processor fields, including the exclusive mode flags and explicit JEV-only fallback policy. Preserve saved values when updating because omitted fields may have defaults.")] SaveColumnProcessorRequest request) =>
        ExecuteAsync(project, () => Endpoints.HandleSaveColumnProcessor(project, columnId, request, services.GetRequiredService<ColumnProcessorService>(), services.GetRequiredService<BoardUpdateNotifier>()));

    [McpServerTool(Name = "delete_column_processor", ReadOnly = false, Destructive = true, Idempotent = true)]
    [Description("Delete a column processor.")]
    public Task<JsonElement> DeleteColumnProcessor(
        [Description("Project slug from list_projects.")] string project,
        [Description("Column id from list_columns.")] int columnId) =>
        ExecuteAsync(project, () => Endpoints.HandleDeleteColumnProcessor(project, columnId, services.GetRequiredService<ColumnProcessorService>(), services.GetRequiredService<BoardUpdateNotifier>()));

    [McpServerTool(Name = "list_column_executions", ReadOnly = true, Destructive = false, Idempotent = true)]
    [Description("List newest column executions with items and pagination. Defaults to 20 per page, pageSize 1-100. Optionally filter by ticket; older history remains accessible.")]
    public Task<JsonElement> ListColumnExecutions(
        [Description("Project slug from list_projects.")] string project,
        [Description("Optional ticket id filter.")] int? ticketId = null,
        [Description("Page starting at 1.")] int page = 1,
        [Description("Entries per page, 1-100. Defaults to 20.")] int pageSize = 20) =>
        ExecuteAsync(project, () => Endpoints.HandleListColumnExecutions(project, ticketId, services.GetRequiredService<ColumnExecutionService>(), page, pageSize));

    [McpServerTool(Name = "retry_column_execution", ReadOnly = false, Destructive = false, Idempotent = false)]
    [Description("Retry a column execution and signal the processing engine. May launch an agent.")]
    public Task<JsonElement> RetryColumnExecution(
        [Description("Project slug from list_projects.")] string project,
        [Description("Column execution id from list_column_executions.")] string executionId) =>
        ExecuteAsync(project, () => Endpoints.HandleRetryColumnExecution(project, executionId, services.GetRequiredService<ColumnExecutionService>(), services.GetRequiredService<ColumnProcessingEngine>(), services.GetRequiredService<BoardUpdateNotifier>()));

    [McpServerTool(Name = "cancel_column_execution", ReadOnly = false, Destructive = true, Idempotent = false)]
    [Description("Cancel a column execution.")]
    public Task<JsonElement> CancelColumnExecution(
        [Description("Project slug from list_projects.")] string project,
        [Description("Column execution id from list_column_executions.")] string executionId) =>
        ExecuteAsync(project, () => Endpoints.HandleCancelColumnExecution(project, executionId, services.GetRequiredService<ColumnExecutionService>(), services.GetRequiredService<BoardUpdateNotifier>()));

    [McpServerTool(Name = "list_runs", ReadOnly = true, Destructive = false, Idempotent = true)]
    [Description("List project agent runs with status and cost, with items and pagination. Defaults to active runs and 20 per page, pageSize 1-100; includeCompleted includes retained history. Filter by ticketId. limit is a legacy pageSize alias.")]
    public Task<JsonElement> ListRuns(
        [Description("Project slug from list_projects.")] string project,
        [Description("Include retained completed, stopped and failed runs.")] bool? includeCompleted = null,
        [Description("Optional ticket filter.")] int? ticketId = null,
        [Description("Legacy alias for pageSize, 1-100. Prefer pageSize.")] int? limit = null,
        [Description("Page starting at 1.")] int page = 1,
        [Description("Entries per page, 1-100. Defaults to 20.")] int pageSize = 20) =>
        ExecuteAsync(project, () => Task.FromResult(Endpoints.HandleListRuns(project,
            services.GetRequiredService<AgentRunRegistry>(), includeCompleted, ticketId, limit, page, pageSize)));

    [McpServerTool(Name = "get_run", ReadOnly = true, Destructive = false, Idempotent = true)]
    [Description("Read run details, token usage and cost with 5 buffered log events by default (pageSize 1-100). eventsPage starts at 1 (newest), entries are chronological. eventsPagination gives totals/nextPage for retained buffered events only.")]
    public Task<JsonElement> GetRun(
        [Description("Project slug from list_projects.")] string project,
        [Description("Agent run id from list_runs.")] string runId,
        [Description("Events page starting at 1 (newest).")] int eventsPage = 1,
        [Description("Events per page, 1-100. Defaults to 5.")] int pageSize = 5) =>
        ExecuteAsync(project, () => Task.FromResult(Endpoints.HandleGetRun(project, runId, services.GetRequiredService<AgentRunRegistry>(), eventsPage, pageSize)));

    [McpServerTool(Name = "steer_run", ReadOnly = false, Destructive = true, Idempotent = false)]
    [Description("Send instructions and optional images to an active agent run.")]
    public Task<JsonElement> SteerRun(
        [Description("Project slug from list_projects.")] string project,
        [Description("Agent run id from list_runs.")] string runId,
        [Description("Fields for this operation.")] SteerRunRequest request,
        [Description("Optional model for the steering message.")] string? model = null) =>
        ExecuteAsync(project, () => Endpoints.HandleSteerRun(project, runId, request, services.GetRequiredService<AgentRunRegistry>(), services.GetRequiredService<ChatService>(), model));

    [McpServerTool(Name = "stop_run", ReadOnly = false, Destructive = true, Idempotent = false)]
    [Description("Cancel an agent run and wait for it to stop.")]
    public Task<JsonElement> StopRun(
        [Description("Project slug from list_projects.")] string project,
        [Description("Agent run id from list_runs.")] string runId,
        CancellationToken cancellationToken = default) =>
        ExecuteAsync(project, () => Endpoints.HandleStopRun(project, runId, services.GetRequiredService<AgentRunRegistry>(), cancellationToken));

    [McpServerTool(Name = "retry_run", ReadOnly = false, Destructive = false, Idempotent = false)]
    [Description("Launch a new agent run from a finished run, respecting concurrency groups. Consumes provider resources.")]
    public Task<JsonElement> RetryRun(
        [Description("Project slug from list_projects.")] string project,
        [Description("Agent run id from list_runs.")] string runId) =>
        ExecuteAsync(project, () => Endpoints.HandleRetryRun(project, runId, services.GetRequiredService<AgentRunRegistry>(), services.GetRequiredService<ProjectService>(), services.GetRequiredService<TicketService>(), services.GetRequiredService<AgentRunner>()));

    [McpServerTool(Name = "get_run_evidence", ReadOnly = true, Destructive = false, Idempotent = true)]
    [Description("Read run evidence with current staleness indicators.")]
    public Task<JsonElement> GetRunEvidence(
        [Description("Project slug from list_projects.")] string project,
        [Description("Agent run id from list_runs.")] string runId) =>
        ExecuteAsync(project, () => Task.FromResult(Endpoints.HandleGetRunEvidence(project, runId, services.GetRequiredService<EvidenceStore>(), services.GetRequiredService<AgentRunRegistry>())));

    [McpServerTool(Name = "list_concurrency_groups", ReadOnly = true, Destructive = false, Idempotent = true)]
    [Description("Read active concurrency locks and their holders.")]
    public Task<JsonElement> ListConcurrencyGroups(
        [Description("Project slug from list_projects.")] string project) =>
        ExecuteAsync(project, () => Task.FromResult(Endpoints.HandleListConcurrencyGroups(project, services.GetRequiredService<AgentRunRegistry>())));

    [McpServerTool(Name = "list_approval_requests", ReadOnly = true, Destructive = false, Idempotent = true)]
    [Description("List newest project approval requests, optionally filtered by run, ticket or provider. Returns items and pagination, 10 per page by default (pageSize 1-100).")]
    public Task<JsonElement> ListApprovalRequests(
        [Description("Project slug from list_projects.")] string project,
        [Description("Agent run id from list_runs.")] string? runId = null,
        [Description("Optional ticket id filter.")] int? ticketId = null,
        [Description("provider")] string? provider = null,
        [Description("Page starting at 1.")] int page = 1,
        [Description("Entries per page, 1-100. Defaults to 10.")] int pageSize = 10) =>
        ExecuteAsync(project, () => Endpoints.HandleListApprovalRequests(project, runId, ticketId, provider, services.GetRequiredService<ApprovalRegistryService>(), page, pageSize));

    [McpServerTool(Name = "list_approval_decisions", ReadOnly = true, Destructive = false, Idempotent = true)]
    [Description("List newest immutable approval decisions, optionally for one request. Returns items and pagination, 10 per page by default (pageSize 1-100).")]
    public Task<JsonElement> ListApprovalDecisions(
        [Description("Project slug from list_projects.")] string project,
        [Description("Request id.")] string? requestId = null,
        [Description("Page starting at 1.")] int page = 1,
        [Description("Entries per page, 1-100. Defaults to 10.")] int pageSize = 10) =>
        ExecuteAsync(project, () => Endpoints.HandleListApprovalDecisions(project, requestId, services.GetRequiredService<ApprovalRegistryService>(), page, pageSize));

    [McpServerTool(Name = "list_approval_receipts", ReadOnly = true, Destructive = false, Idempotent = true)]
    [Description("List newest approval enforcement receipts with items and pagination, 10 per page by default (pageSize 1-100).")]
    public Task<JsonElement> ListApprovalReceipts(
        [Description("Project slug from list_projects.")] string project,
        [Description("Request id.")] string? requestId = null,
        [Description("Page starting at 1.")] int page = 1,
        [Description("Entries per page, 1-100. Defaults to 10.")] int pageSize = 10) =>
        ExecuteAsync(project, () => Endpoints.HandleListApprovalReceipts(project, requestId, services.GetRequiredService<ApprovalRegistryService>(), page, pageSize));

    [McpServerTool(Name = "decide_approval", ReadOnly = false, Destructive = true, Idempotent = false)]
    [Description("Record an allow or deny decision using the approval workflow. Requires explicit human authorization for the decision.")]
    public Task<JsonElement> DecideApproval(
        [Description("Project slug from list_projects.")] string project,
        [Description("Fields for this operation.")] ApprovalDecisionInput request) =>
        ExecuteAsync(project, () => Endpoints.HandleDecideApproval(project, request, services.GetRequiredService<ApprovalWorkflowService>()));

    [McpServerTool(Name = "get_runtime_capabilities", ReadOnly = true, Destructive = false, Idempotent = true)]
    [Description("Read supported provider and runtime boundary enforcement capabilities.")]
    public Task<JsonElement> GetRuntimeCapabilities() =>
        ExecuteAsync(null, () => Task.FromResult(Endpoints.HandleGetRuntimeCapabilities()));

    [McpServerTool(Name = "list_worktree_merges", ReadOnly = true, Destructive = false, Idempotent = true)]
    [Description("List worktree integration requests and synchronization state.")]
    public Task<JsonElement> ListWorktreeMerges(
        [Description("Project slug from list_projects.")] string project) =>
        ExecuteAsync(project, () => Endpoints.HandleListWorktreeMerges(project, services.GetRequiredService<WorktreeMergeQueueService>()));

    [McpServerTool(Name = "get_worktree_merge", ReadOnly = true, Destructive = false, Idempotent = true)]
    [Description("Read a worktree integration request.")]
    public Task<JsonElement> GetWorktreeMerge(
        [Description("Project slug from list_projects.")] string project,
        [Description("Request id.")] long requestId) =>
        ExecuteAsync(project, () => Endpoints.HandleGetWorktreeMerge(project, requestId, services.GetRequiredService<WorktreeMergeQueueService>()));

    [McpServerTool(Name = "enqueue_worktree_merge", ReadOnly = false, Destructive = false, Idempotent = false)]
    [Description("Queue integration of a ticket worktree.")]
    public Task<JsonElement> EnqueueWorktreeMerge(
        [Description("Project slug from list_projects.")] string project,
        [Description("Fields for this operation.")] EnqueueWorktreeMergeRequest request,
        CancellationToken cancellationToken = default) =>
        ExecuteAsync(project, () => Endpoints.HandleEnqueueWorktreeMerge(project, request, services.GetRequiredService<WorktreeMergeQueueService>(), cancellationToken));

    [McpServerTool(Name = "process_next_worktree_merge", ReadOnly = false, Destructive = true, Idempotent = false)]
    [Description("Process the next queued worktree integration, including recovery. Modifies repository state.")]
    public Task<JsonElement> ProcessNextWorktreeMerge(
        [Description("Project slug from list_projects.")] string project,
        CancellationToken cancellationToken = default) =>
        ExecuteAsync(project, () => Endpoints.HandleProcessNextWorktreeMerge(project, services.GetRequiredService<WorktreeMergeQueueService>(), cancellationToken));

    [McpServerTool(Name = "resume_worktree_merge", ReadOnly = false, Destructive = true, Idempotent = false)]
    [Description("Resume a worktree integration after resolution. Modifies repository state.")]
    public Task<JsonElement> ResumeWorktreeMerge(
        [Description("Project slug from list_projects.")] string project,
        [Description("Request id.")] long requestId,
        CancellationToken cancellationToken = default) =>
        ExecuteAsync(project, () => Endpoints.HandleResumeWorktreeMerge(project, requestId, services.GetRequiredService<WorktreeMergeQueueService>(), cancellationToken));

    [McpServerTool(Name = "retry_worktree_synchronization", ReadOnly = false, Destructive = true, Idempotent = false)]
    [Description("Retry synchronization of an eligible worktree integration.")]
    public Task<JsonElement> RetryWorktreeSynchronization(
        [Description("Project slug from list_projects.")] string project,
        [Description("Request id.")] long requestId,
        CancellationToken cancellationToken = default) =>
        ExecuteAsync(project, () => Endpoints.HandleRetryWorktreeSynchronization(project, requestId, services.GetRequiredService<WorktreeMergeQueueService>(), cancellationToken));

    [McpServerTool(Name = "list_labels", ReadOnly = true, Destructive = false, Idempotent = true)]
    [Description("List project labels.")]
    public Task<JsonElement> ListLabels(
        [Description("Project slug from list_projects.")] string project) =>
        ExecuteAsync(project, () => Endpoints.HandleListLabels(project, services.GetRequiredService<LabelService>()));

    [McpServerTool(Name = "create_label", ReadOnly = false, Destructive = false, Idempotent = false)]
    [Description("Create a project label.")]
    public Task<JsonElement> CreateLabel(
        [Description("Project slug from list_projects.")] string project,
        [Description("Fields for this operation.")] CreateLabelRequest request) =>
        ExecuteAsync(project, () => Endpoints.HandleCreateLabel(project, request, services.GetRequiredService<LabelService>()));

    [McpServerTool(Name = "update_label", ReadOnly = false, Destructive = true, Idempotent = false)]
    [Description("Update a project label.")]
    public Task<JsonElement> UpdateLabel(
        [Description("Project slug from list_projects.")] string project,
        [Description("labelId")] int labelId,
        [Description("Fields for this operation.")] UpdateLabelRequest request) =>
        ExecuteAsync(project, () => Endpoints.HandleUpdateLabel(project, labelId, request, services.GetRequiredService<LabelService>(), services.GetRequiredService<BoardUpdateNotifier>()));

    [McpServerTool(Name = "delete_label", ReadOnly = false, Destructive = true, Idempotent = true)]
    [Description("Delete a project label.")]
    public Task<JsonElement> DeleteLabel(
        [Description("Project slug from list_projects.")] string project,
        [Description("labelId")] int labelId) =>
        ExecuteAsync(project, () => Endpoints.HandleDeleteLabel(project, labelId, services.GetRequiredService<LabelService>(), services.GetRequiredService<BoardUpdateNotifier>()));

    [McpServerTool(Name = "patch_ticket_labels", ReadOnly = false, Destructive = true, Idempotent = false)]
    [Description("Add or remove ticket labels by name without replacing concurrent changes.")]
    public Task<JsonElement> PatchTicketLabels(
        [Description("Project slug from list_projects.")] string project,
        [Description("Ticket id.")] int id,
        [Description("Fields for this operation.")] PatchTicketLabelsRequest request) =>
        ExecuteAsync(project, () => Endpoints.HandlePatchTicketLabels(project, id, request, services.GetRequiredService<TicketService>(), services.GetRequiredService<BoardUpdateNotifier>()));

    [McpServerTool(Name = "list_project_skills", ReadOnly = true, Destructive = false, Idempotent = true)]
    [Description("List project skills available to processors.")]
    public Task<JsonElement> ListProjectSkills(
        [Description("Project slug from list_projects.")] string project) =>
        ExecuteAsync(project, () => Endpoints.HandleListProjectSkills(project, services.GetRequiredService<ProjectSkillService>()));

    [McpServerTool(Name = "get_project_skill", ReadOnly = true, Destructive = false, Idempotent = true)]
    [Description("Read a project skill instructions.")]
    public Task<JsonElement> GetProjectSkill(
        [Description("Project slug from list_projects.")] string project,
        [Description("Project skill slug from list_project_skills.")] string skillSlug) =>
        ExecuteAsync(project, () => Endpoints.HandleGetProjectSkill(project, skillSlug, services.GetRequiredService<ProjectSkillService>()));

    [McpServerTool(Name = "create_project_skill", ReadOnly = false, Destructive = false, Idempotent = false)]
    [Description("Create reusable project skill instructions.")]
    public Task<JsonElement> CreateProjectSkill(
        [Description("Project slug from list_projects.")] string project,
        [Description("Fields for this operation.")] CreateProjectSkillRequest request) =>
        ExecuteAsync(project, () => Endpoints.HandleCreateProjectSkill(project, request, services.GetRequiredService<ProjectSkillService>()));

    [McpServerTool(Name = "update_project_skill", ReadOnly = false, Destructive = true, Idempotent = false)]
    [Description("Update reusable project skill instructions.")]
    public Task<JsonElement> UpdateProjectSkill(
        [Description("Project slug from list_projects.")] string project,
        [Description("Project skill slug from list_project_skills.")] string skillSlug,
        [Description("Fields for this operation.")] UpdateProjectSkillRequest request) =>
        ExecuteAsync(project, () => Endpoints.HandleUpdateProjectSkill(project, skillSlug, request, services.GetRequiredService<ProjectSkillService>()));

    [McpServerTool(Name = "delete_project_skill", ReadOnly = false, Destructive = true, Idempotent = true)]
    [Description("Delete a reusable project skill.")]
    public Task<JsonElement> DeleteProjectSkill(
        [Description("Project slug from list_projects.")] string project,
        [Description("Project skill slug from list_project_skills.")] string skillSlug) =>
        ExecuteAsync(project, () => Endpoints.HandleDeleteProjectSkill(project, skillSlug, services.GetRequiredService<ProjectSkillService>()));

    [McpServerTool(Name = "get_engine_health", ReadOnly = true, Destructive = false, Idempotent = true)]
    [Description("Read column-processing engine health across projects.")]
    public Task<JsonElement> GetEngineHealth() =>
        ExecuteAsync(null, () => Endpoints.HandleGetEngineHealth(services.GetRequiredService<ProjectService>(), services.GetRequiredService<ColumnProcessingEngine>()));

    private async Task<JsonElement> ExecuteAsync(string? project, Func<Task<IResult>> action)
    {
        if (project is not null && await projects.GetProjectAsync(project) is null)
            throw new McpException($"Unknown project '{project}'. Use list_projects to discover valid slugs.");
        try
        {
            var result = await action();
            var status = (result as IStatusCodeHttpResult)?.StatusCode ?? 200;
            var value = (result as IValueHttpResult)?.Value;
            if (status >= 400)
                throw new McpException($"Operation failed (HTTP {status}): " +
                    (value is null ? "Resource not found or operation rejected." :
                        JsonSerializer.Serialize(value, McpTools.SerializerOptions)));
            return JsonSerializer.SerializeToElement(value ?? new { success = true, statusCode = status }, McpTools.SerializerOptions);
        }
        catch (InvalidOperationException ex) { throw new McpException(ex.Message); }
        catch (ArgumentException ex) { throw new McpException(ex.Message); }
        catch (InvalidDataException ex) { throw new McpException(ex.Message); }
        catch (TimeoutException ex) { throw new McpException(ex.Message); }
        catch (Microsoft.Data.Sqlite.SqliteException ex) when (ex.SqliteErrorCode == 19)
        { throw new McpException("The operation conflicts with existing records or immutable history."); }
    }
}
