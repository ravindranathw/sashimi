namespace NoEstimates.Core.Domain;

/// <summary>
/// A completed epic drawn from history, reduced to the one fact #NoEstimates cares about: how many
/// stories it actually turned out to contain. It is the unit of the outside-view (reference-class)
/// forecast — "epics like this one really needed this many stories" — which is fed through the same
/// story-count + throughput engine as the inside view. No durations or estimates are stored: in
/// #NoEstimates, time enters only through throughput, never as a per-item measure.
/// </summary>
public sealed record EpicOutcome
{
    public required IssueKey Key { get; init; }

    public required string Summary { get; init; }

    /// <summary>The number of stories the epic actually delivered (its resolved children).</summary>
    public required int StoryCount { get; init; }

    /// <summary>How well this epic matches the target being forecast, in [0, 1].</summary>
    public double SimilarityScore { get; init; }
}
