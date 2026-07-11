using NoEstimates.Core.Domain;

namespace NoEstimates.Core.Planning;

/// <summary>Extra knobs for a similar-work search beyond what the ticket already implies.</summary>
public sealed record FindSimilarWorkRequest
{
    public IReadOnlyList<string> ExtraTerms { get; init; } = [];

    public IReadOnlyList<string>? Labels { get; init; }

    public IReadOnlyList<string>? Components { get; init; }

    public int MaxResults { get; init; } = 20;
}

/// <summary>A story the host agent proposes; sizing/splits are computed by the service.</summary>
public sealed record StoryDraft
{
    public required string Title { get; init; }

    public string? Intent { get; init; }

    /// <summary>What evidence grounded this slice, so reviewers can spot the guesses.</summary>
    public StoryGrounding GroundedIn { get; init; }
}

/// <summary>A change to an existing story during three-amigos refinement (null fields are unchanged).</summary>
public sealed record StoryChange
{
    public string? Title { get; init; }

    public string? Intent { get; init; }

    /// <summary>When set, replaces the story's acceptance criteria text.</summary>
    public IReadOnlyList<string>? AcceptanceCriteria { get; init; }
}
