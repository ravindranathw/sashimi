namespace Sashimi.Core.Domain;

/// <summary>Where an open question's answer came from (if any).</summary>
public enum AnswerSource
{
    None = 0,
    PastWork = 1,
    Codebase = 2,
}

/// <summary>
/// A planning question that could not be answered from the ticket alone. The workflow first tries to
/// resolve it from past work and codebase search; only if unresolved does it surface
/// <see cref="CandidateExperts"/> and a <see cref="RelayMessage"/> for a human to answer.
/// </summary>
public sealed record OpenQuestion
{
    public required string Id { get; init; }

    public required string Question { get; init; }

    /// <summary>The story this question relates to, if any.</summary>
    public string? StoryId { get; init; }

    /// <summary>
    /// Whether leaving this unanswered could change the SHAPE of the plan — how many slices there are, or
    /// where the epic's boundary sits. True by default: an epic-level question nobody has answered is a
    /// reason for caution unless we know otherwise. Epic-level questions never block a story, but a
    /// scope-affecting one undermines the story count, which is the forecast's only input — so forecasting
    /// degrades confidence while any remain open. Set false for questions that matter for hand-off but
    /// can't change the count (e.g. "which repo is this in?").
    /// </summary>
    public bool AffectsScope { get; init; } = true;

    public AnswerSource AnswerSource { get; init; } = AnswerSource.None;

    public string? Answer { get; init; }

    /// <summary>Where the answer was found (past ticket keys, file paths, URLs).</summary>
    public IReadOnlyList<string> Sources { get; init; } = [];

    public IReadOnlyList<Expert> CandidateExperts { get; init; } = [];

    /// <summary>Suggested message to relay to the top expert, when human input is needed.</summary>
    public string? RelayMessage { get; init; }

    public bool Resolved { get; init; }
}
