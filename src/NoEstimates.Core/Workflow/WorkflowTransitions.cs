using NoEstimates.Core.Slicing;

namespace NoEstimates.Core.Workflow;

/// <summary>
/// The phase state machine. Defines which phase transitions are legal and the human/agent-facing
/// "next action" guidance for each phase. Pure and side-effect free so it is fully unit-testable;
/// <see cref="WorkflowEngine"/> consults it to reject out-of-order tool calls.
/// </summary>
public static class WorkflowTransitions
{
    // Legal forward moves from each phase. A self-transition (from == to) is always permitted so
    // mutating calls can be re-applied idempotently (e.g. adding more stories, looping the review).
    private static readonly IReadOnlyDictionary<Phase, IReadOnlyList<Phase>> Forward =
        new Dictionary<Phase, IReadOnlyList<Phase>>
        {
            [Phase.Created] = [Phase.IssueFetched],
            [Phase.IssueFetched] = [Phase.ComplexityAssessed],
            [Phase.ComplexityAssessed] = [Phase.SimilarWorkGathered],
            // Repos are useful, not mandatory: at authoring time the user may not know which repos are
            // involved yet, so slicing may proceed straight from SimilarWorkGathered. When it does,
            // PlanningService.ProposeStoriesAsync notes an open question so a human/coding agent is asked
            // for repos later instead of the tool silently assuming none exist.
            [Phase.SimilarWorkGathered] = [Phase.ReposRecorded, Phase.StoriesProposed],
            [Phase.ReposRecorded] = [Phase.StoriesProposed],
            [Phase.StoriesProposed] = [Phase.AcceptanceCriteriaDrafted],
            [Phase.AcceptanceCriteriaDrafted] = [Phase.InThreeAmigosReview],
            [Phase.InThreeAmigosReview] = [Phase.StoriesAccepted],
            [Phase.StoriesAccepted] = [Phase.Forecasted],
            [Phase.Forecasted] = [Phase.PointsEstimated, Phase.Exported, Phase.Completed],
            [Phase.PointsEstimated] = [Phase.Exported, Phase.Completed],
            [Phase.Exported] = [Phase.Completed],
            [Phase.Completed] = [],
        };

    /// <summary>True if <paramref name="to"/> may be reached directly from <paramref name="from"/>.</summary>
    public static bool CanTransition(Phase from, Phase to) =>
        from == to || (Forward.TryGetValue(from, out var next) && next.Contains(to));

    /// <summary>The legal forward phases from <paramref name="from"/> (excludes the idempotent self-move).</summary>
    public static IReadOnlyList<Phase> NextPhases(Phase from) =>
        Forward.TryGetValue(from, out var next) ? next : [];

    /// <summary>Short guidance describing what the host agent should do next from a given phase.</summary>
    public static string NextAction(Phase phase) => phase switch
    {
        Phase.Created => "Fetch the issue with noestimates_begin.",
        Phase.IssueFetched => "Assess complexity with noestimates_assess_complexity.",
        Phase.ComplexityAssessed => "Gather similar past work with noestimates_find_similar_work.",
        Phase.SimilarWorkGathered => "Record relevant repositories with noestimates_record_repos if known, " +
            "or skip straight to noestimates_propose_stories if the repo(s) aren't known yet — that records " +
            "an open question so they get asked for later instead of being assumed.",
        Phase.ReposRecorded => "Propose right-sized stories with noestimates_propose_stories.",
        Phase.StoriesProposed => "Draft acceptance criteria with noestimates_set_acceptance_criteria.",
        Phase.AcceptanceCriteriaDrafted => "Run the three-amigos review (noestimates_refine_story / noestimates_verify_criterion).",
        Phase.InThreeAmigosReview => "Refine until satisfied, then accept stories with noestimates_accept_story.",
        Phase.StoriesAccepted => "Produce the empirical forecast with noestimates_forecast.",
        Phase.Forecasted => "Optionally assign points (noestimates_estimate_points) or export with noestimates_export.",
        Phase.PointsEstimated => "Export the plan with noestimates_export.",
        Phase.Exported => "Planning is ready; mark complete or refine any step.",
        Phase.Completed => "Planning complete. Re-run any step with refresh to update.",
        _ => "Unknown phase.",
    };

    /// <summary>
    /// Context-aware guidance: before stories exist, a ticket flagged <see cref="ContextQuality.Poor"/>
    /// steers the host agent to raise open questions for a human instead of slicing a bare title.
    /// The nudge stops once at least one question has been recorded — from there the normal
    /// answer/relay flow (and the accept-blocks-on-unresolved-questions rule) takes over.
    /// </summary>
    public static string NextAction(Phase phase, ContextQuality contextQuality, int openQuestionCount)
    {
        var baseAction = NextAction(phase);
        var preSlicing = phase is >= Phase.IssueFetched and <= Phase.ReposRecorded;
        if (preSlicing && contextQuality == ContextQuality.Poor && openQuestionCount == 0)
        {
            return baseAction +
                " CAUTION: the ticket's context is too thin to slice from (see contextGaps) — record what " +
                "is unclear with noestimates_record_open_question and get answers before proposing stories.";
        }

        return baseAction;
    }
}
