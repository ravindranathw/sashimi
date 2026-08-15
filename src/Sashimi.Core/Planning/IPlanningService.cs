using Sashimi.Core.Domain;
using Sashimi.Core.Persistence;

namespace Sashimi.Core.Planning;

/// <summary>
/// The planning brain over the workflow engine: complexity, similar-work gathering, repos, slicing,
/// acceptance criteria, the three-amigos review loop, open questions, and the answer-then-ask expert
/// flow. Each method advances or updates durable state and returns the new <see cref="EpicState"/>.
/// </summary>
public interface IPlanningService
{
    Task<EpicState> AssessComplexityAsync(
        IssueKey key, string complexity, string? rationale, CancellationToken cancellationToken = default);

    Task<EpicState> FindSimilarWorkAsync(
        IssueKey key, FindSimilarWorkRequest request, CancellationToken cancellationToken = default);

    Task<EpicState> RecordReposAsync(
        IssueKey key, IReadOnlyList<Repo> repos, CancellationToken cancellationToken = default);

    Task<EpicState> ProposeStoriesAsync(
        IssueKey key, IReadOnlyList<StoryDraft> stories, CancellationToken cancellationToken = default);

    Task<EpicState> SetAcceptanceCriteriaAsync(
        IssueKey key, string storyId, IReadOnlyList<string> criteria, CancellationToken cancellationToken = default);

    Task<EpicState> VerifyCriterionAsync(
        IssueKey key, string storyId, string criterionId, AcceptanceStatus status, string? verifiedBy,
        CancellationToken cancellationToken = default);

    Task<EpicState> RefineStoryAsync(
        IssueKey key, string storyId, StoryChange change, CancellationToken cancellationToken = default);

    Task<EpicState> RecordOpenQuestionAsync(
        IssueKey key, string? storyId, string question, CancellationToken cancellationToken = default);

    Task<EpicState> RecommendAnswerAsync(
        IssueKey key, string questionId, AnswerSource foundIn, string? answer, IReadOnlyList<string>? sources,
        CancellationToken cancellationToken = default);

    Task<EpicState> AcceptStoryAsync(
        IssueKey key, string storyId, bool force, CancellationToken cancellationToken = default);

    /// <summary>Records that a human has been asked about a story's size/shape flag and chosen to keep it
    /// as-is, so the next-action nudge stops repeating it. Does not change the flag itself — only
    /// whether it's still surfaced as an open nudge.</summary>
    Task<EpicState> AcknowledgeStoryAsync(
        IssueKey key, string storyId, bool sizeFlag, bool layerOnly, CancellationToken cancellationToken = default);
}
