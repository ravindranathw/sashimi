namespace NoEstimates.Core.Domain;

/// <summary>
/// A single historical data point drawn from a resolved, similar past ticket. These feed both the
/// empirical forecast (cycle time / throughput) and expert discovery (the people who did the work).
/// No estimates are ever stored here — only observed flow facts.
/// </summary>
public sealed record FlowSample
{
    public required IssueKey Key { get; init; }

    public required string Summary { get; init; }

    /// <summary>Calendar time from work start to resolution, when derivable; else null.</summary>
    public TimeSpan? CycleTime { get; init; }

    public DateTimeOffset? Resolved { get; init; }

    /// <summary>How well this past ticket matches the target, in [0, 1].</summary>
    public double SimilarityScore { get; init; }

    /// <summary>People who touched this ticket (assignee, reporter, commenters) — expert candidates.</summary>
    public IReadOnlyList<Person> People { get; init; } = [];

    /// <summary>A short note on how it was implemented, if captured (e.g. from description or linked PRs).</summary>
    public string? ImplementationSummary { get; init; }
}
