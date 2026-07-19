namespace NoEstimates.Core.Refinement;

/// <summary>
/// A single backlog-grounded idea surfaced during refinement — a scope item, capability, or acceptance
/// criterion the user might adopt, traced back to the resolved past ticket it was drawn from. Produced
/// by <c>IRefinementSuggester</c>; snapshotted on the session so it survives resume.
/// </summary>
public sealed record RefinementSuggestion
{
    /// <summary>The suggested idea, phrased for the user to accept, edit, or reject.</summary>
    public required string Text { get; init; }

    /// <summary>The backlog ticket key this idea was grounded in, if any.</summary>
    public string? SourceKey { get; init; }

    /// <summary>The source ticket's summary, for context.</summary>
    public string? SourceSummary { get; init; }

    /// <summary>How relevant the source was to the current draft, in [0, 1].</summary>
    public double Relevance { get; init; }
}
