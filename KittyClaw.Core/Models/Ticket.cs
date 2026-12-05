namespace KittyClaw.Core.Models;

public class Ticket
{
    [System.ComponentModel.DataAnnotations.Schema.NotMapped]
    public bool HasMoreComments { get; set; }
    [System.ComponentModel.DataAnnotations.Schema.NotMapped]
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public TicketHistoryPage? CommentsPagination { get; set; }
    [System.ComponentModel.DataAnnotations.Schema.NotMapped]
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public TicketHistoryPage? ActivitiesPagination { get; set; }
    public int Id { get; set; }
    /// <summary>Stable workflow identity. Legacy projects are migrated to their default pipeline.</summary>
    public int PipelineId { get; set; }
    /// <summary>Stable column identity. <see cref="Status"/> remains synchronized for legacy clients.</summary>
    public int? ColumnId { get; set; }
    /// <summary>Incremented by SQLite on every column change, including away-and-back moves.</summary>
    public long ColumnVisit { get; set; }
    public required string Title { get; set; }
    public string Description { get; set; } = "";
    [System.Text.Json.Serialization.JsonIgnore]
    public string AcceptanceCriteriaJson { get; set; } = "[]";
    [System.ComponentModel.DataAnnotations.Schema.NotMapped]
    public List<TicketAcceptanceCriterion> AcceptanceCriteria
    {
        get => System.Text.Json.JsonSerializer.Deserialize<List<TicketAcceptanceCriterion>>(AcceptanceCriteriaJson) ?? [];
        set => AcceptanceCriteriaJson = System.Text.Json.JsonSerializer.Serialize(value);
    }
    public string Status { get; set; } = "Backlog";
    public TicketPriority Priority { get; set; } = TicketPriority.NiceToHave;
    public int SortOrder { get; set; }
    public string? AssignedTo { get; set; }
    public string CreatedBy { get; set; } = "owner";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public int? ParentId { get; set; }
    /// <summary>Whether this child must reach a success column before its parent can resume.</summary>
    public bool BlocksParent { get; set; } = true;

    /// <summary>
    /// When set (and Status == "Scheduled"), the ticket auto-promotes to <see cref="ScheduleTarget"/>
    /// once this UTC instant is reached. Cleared on promotion.
    /// </summary>
    public DateTime? FireAt { get; set; }

    /// <summary>
    /// Column the ticket moves to when <see cref="FireAt"/> fires. Defaults to "Todo".
    /// </summary>
    public string? ScheduleTarget { get; set; }

    /// <summary>
    /// Cumulative tokens consumed by agent runs on this ticket (input + output + cache read/write),
    /// accumulated at run completion. Durable — survives the 24h run-log purge.
    /// </summary>
    public long AgentTokens { get; set; }

    /// <summary>Cumulative USD cost of agent runs on this ticket.</summary>
    public double AgentCostUsd { get; set; }

    /// <summary>True when at least part of <see cref="AgentCostUsd"/> was estimated from token rates.</summary>
    public bool AgentCostEstimated { get; set; }

    public List<Comment> Comments { get; set; } = [];
    public List<ActivityEntry> Activities { get; set; } = [];
    public List<Label> Labels { get; set; } = [];
    [System.ComponentModel.DataAnnotations.Schema.NotMapped]
    public List<SubTicketInfo> SubTickets { get; set; } = [];
    /// <summary>Tickets that must complete before this one can start (populated on GET).</summary>
    [System.ComponentModel.DataAnnotations.Schema.NotMapped]
    public List<TicketDependencyInfo> BlockedBy { get; set; } = [];
    /// <summary>Tickets that this ticket blocks (populated on GET).</summary>
    [System.ComponentModel.DataAnnotations.Schema.NotMapped]
    public List<TicketDependencyInfo> Blocks { get; set; } = [];
}
