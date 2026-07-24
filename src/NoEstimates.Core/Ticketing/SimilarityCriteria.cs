using NoEstimates.Core.Domain;

namespace NoEstimates.Core.Ticketing;

/// <summary>
/// Describes what "similar past work" looks like for a target ticket. Tracker-agnostic; a backend
/// (e.g. Jira) translates it into its own query language (JQL).
/// </summary>
public sealed record SimilarityCriteria
{
    public string? ProjectKey { get; init; }

    /// <summary>When set, only consider candidates that are children of this issue (siblings under
    /// the same epic) — a stronger signal than free-text similarity alone.</summary>
    public IssueKey? ParentKey { get; init; }

    /// <summary>Free-text terms drawn from the target's summary/description.</summary>
    public IReadOnlyList<string> Terms { get; init; } = [];

    public IReadOnlyList<string> Labels { get; init; } = [];

    public IReadOnlyList<string> Components { get; init; } = [];

    public IReadOnlyList<string> IssueTypes { get; init; } = [];

    /// <summary>Only consider work resolved within this many days, when set.</summary>
    public int? SinceDays { get; init; }

    /// <summary>Restrict to resolved work (the only kind with usable flow metrics).</summary>
    public bool OnlyResolved { get; init; } = true;

    public int MaxResults { get; init; } = 20;
}
