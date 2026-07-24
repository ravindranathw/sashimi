namespace NoEstimates.Core.Domain;

/// <summary>
/// A ticket normalized from whatever tracker produced it (Jira via Rovo in v1; Azure DevOps /
/// GitHub Issues later). Tracker-specific shapes are mapped into this canonical form so the rest
/// of the Core never depends on a particular backend.
/// </summary>
public sealed record Ticket
{
    public required IssueKey Key { get; init; }

    public required string Summary { get; init; }

    public string? Description { get; init; }

    public string IssueType { get; init; } = "Unknown";

    public string Status { get; init; } = "Unknown";

    /// <summary>The status category, e.g. To Do / In Progress / Done. Used to detect "resolved".</summary>
    public string? StatusCategory { get; init; }

    public IReadOnlyList<string> Labels { get; init; } = [];

    public IReadOnlyList<string> Components { get; init; } = [];

    public Person? Assignee { get; init; }

    public Person? Reporter { get; init; }

    public DateTimeOffset? Created { get; init; }

    public DateTimeOffset? Resolved { get; init; }

    /// <summary>When work first started (first transition into an in-progress category), when known.</summary>
    public DateTimeOffset? Started { get; init; }

    public string? Url { get; init; }

    /// <summary>Child issues (epic → stories, story → subtasks).</summary>
    public IReadOnlyList<IssueKey> Children { get; init; } = [];

    /// <summary>The parent/epic link (story → epic, subtask → story), when known.</summary>
    public IssueKey? ParentKey { get; init; }

    public bool IsResolved =>
        Resolved is not null ||
        string.Equals(StatusCategory, "Done", StringComparison.OrdinalIgnoreCase);
}
