using NoEstimates.Core.Domain;

namespace NoEstimates.Core.Refinement;

/// <summary>
/// The canonical, machine-readable state for one refinement conversation — persisted to
/// <c>session.json</c> under the state root. The Markdown mirror is regenerated from it.
/// <see cref="SchemaVersion"/> guards forward evolution, mirroring <c>EpicState</c>.
/// </summary>
public sealed record RefinementSession
{
    public int SchemaVersion { get; init; } = 1;

    public required RefinementDraft Draft { get; init; }

    /// <summary>The most recent backlog-grounded suggestions surfaced to the user (snapshot for resume).</summary>
    public IReadOnlyList<RefinementSuggestion> LatestSuggestions { get; init; } = [];

    public DateTimeOffset CreatedAt { get; init; }

    public DateTimeOffset UpdatedAt { get; init; }
}

/// <summary>A compact row for listing refinement sessions, newest first.</summary>
public sealed record RefinementSummary
{
    public required IssueKey Key { get; init; }

    public RefinementKind Kind { get; init; }

    public RefinementStatus Status { get; init; }

    public string Title { get; init; } = "";

    public DateTimeOffset UpdatedAt { get; init; }
}
