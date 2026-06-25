namespace NoEstimates.Core.Domain;

/// <summary>How a story's size looks against the 1–3 day #NoEstimates target.</summary>
public enum SizeFlag
{
    /// <summary>Not enough signal to judge (e.g. no comparable past work).</summary>
    Unknown = 0,

    /// <summary>Looks right-sized.</summary>
    Ok = 1,

    /// <summary>Likely too big — split it; see <see cref="Story.SplitSuggestions"/>.</summary>
    TooBig = 2,
}

/// <summary>
/// A candidate story sliced from the epic. Sized for consistency (≤1–3 days) rather than labelled
/// with hours. <see cref="Points"/> is populated only when estimates mode is on (1–3, never hours).
/// </summary>
public sealed record Story
{
    public required string Id { get; init; }

    public required string Title { get; init; }

    /// <summary>The user-value intent ("so that…") behind the story.</summary>
    public string? Intent { get; init; }

    public SizeFlag SizeFlag { get; init; } = SizeFlag.Unknown;

    /// <summary>Suggested smaller stories when <see cref="SizeFlag"/> is <see cref="SizeFlag.TooBig"/>.</summary>
    public IReadOnlyList<string> SplitSuggestions { get; init; } = [];

    public IReadOnlyList<AcceptanceCriterion> AcceptanceCriteria { get; init; } = [];

    public bool Accepted { get; init; }

    /// <summary>1–3 points, assigned only in estimates mode. Never hours.</summary>
    public int? Points { get; init; }
}
