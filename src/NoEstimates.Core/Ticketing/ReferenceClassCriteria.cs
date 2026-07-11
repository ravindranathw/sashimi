using NoEstimates.Core.Domain;

namespace NoEstimates.Core.Ticketing;

/// <summary>
/// Describes the class of comparable past <em>epics</em> to draw an outside-view forecast from. The
/// analogue of <see cref="SimilarityCriteria"/> but at epic granularity: instead of scoring individual
/// resolved issues, it selects whole completed epics whose actual delivery span becomes a data point.
/// </summary>
public sealed record ReferenceClassCriteria
{
    public string? ProjectKey { get; init; }

    /// <summary>Free-text terms drawn from the target epic's summary/description.</summary>
    public IReadOnlyList<string> Terms { get; init; } = [];

    public IReadOnlyList<string> Labels { get; init; } = [];

    public IReadOnlyList<string> Components { get; init; } = [];

    /// <summary>The epic being forecast — excluded from its own reference class to avoid leakage.</summary>
    public IssueKey? ExcludeKey { get; init; }

    /// <summary>
    /// An epic joins the class only once at least this fraction of its children are resolved. Default 1.0
    /// (fully complete), so the span reflects a finished delivery, not work still in flight.
    /// </summary>
    public double MinResolvedFraction { get; init; } = 1.0;

    public int MaxResults { get; init; } = 10;
}
