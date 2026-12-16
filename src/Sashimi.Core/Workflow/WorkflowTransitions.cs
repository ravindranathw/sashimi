using Sashimi.Core.Domain;
using Sashimi.Core.Slicing;

namespace Sashimi.Core.Workflow;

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
    /// <remarks>
    /// <paramref name="estimatesMode"/> only affects the <see cref="Phase.Forecasted"/> message. It must
    /// read the epic's persisted <see cref="Persistence.EpicState.EstimatesMode"/> flag — set once, at
    /// sashimi_begin, or via sashimi_set_estimates_mode — rather than be phrased as a soft
    /// "optionally" suggestion. A vague "optional" nudge left the host agent free to skip
    /// sashimi_estimate_points from momentary judgment alone, even on runs where the user had
    /// explicitly asked for estimates mode earlier in the conversation. Branching on the stored flag makes
    /// the decision the tool's, not something the host has to remember and re-derive every turn.
    /// </remarks>
    public static string NextAction(Phase phase, bool estimatesMode) => phase switch
    {
        Phase.Created => "Fetch the issue with sashimi_begin.",
        Phase.IssueFetched => "Assess complexity with sashimi_assess_complexity.",
        Phase.ComplexityAssessed => "Gather similar past work with sashimi_find_similar_work.",
        Phase.SimilarWorkGathered => "Record relevant repositories with sashimi_record_repos if known, " +
            "or skip straight to sashimi_propose_stories if the repo(s) aren't known yet — that records " +
            "an open question so they get asked for later instead of being assumed.",
        Phase.ReposRecorded => "Propose right-sized stories with sashimi_propose_stories.",
        Phase.StoriesProposed => "Draft acceptance criteria with sashimi_set_acceptance_criteria.",
        Phase.AcceptanceCriteriaDrafted => "Run the three-amigos review (sashimi_refine_story / sashimi_verify_criterion).",
        Phase.InThreeAmigosReview => "Refine until satisfied, then accept stories with sashimi_accept_story.",
        Phase.StoriesAccepted => "Slicing is done. Ask the user: \"Do you also want me to forecast this?\" " +
            "Yes: if forecasting is off, switch it on with sashimi_set_forecasting(enabled:true), then run " +
            "sashimi_forecast. No: skip the forecast and export with sashimi_export.",
        Phase.Forecasted => estimatesMode
            ? "Estimates mode is ON for this epic — assign points now with sashimi_estimate_points " +
              "before exporting. Do not skip this: the user opted into estimates mode, so it is required " +
              "here, not optional."
            : "Estimates mode is OFF for this epic — export directly with sashimi_export " +
              "(sashimi_estimate_points is unnecessary; skip it unless the user turns estimates mode on " +
              "with sashimi_set_estimates_mode).",
        Phase.PointsEstimated => "Export the plan with sashimi_export.",
        Phase.Exported => "Planning is ready; mark complete or refine any step.",
        Phase.Completed => "Planning complete. Re-run any step with refresh to update.",
        _ => "Unknown phase.",
    };

    /// <summary>Back-compat overload for callers that have no epic state to read a mode from (e.g. the
    /// invalid-transition error path, which only knows the phase).</summary>
    public static string NextAction(Phase phase) => NextAction(phase, estimatesMode: false);

    /// <summary>
    /// Context-aware guidance: before stories exist, a ticket flagged <see cref="ContextQuality.Poor"/>
    /// steers the host agent to raise open questions for a human instead of slicing a bare title.
    /// The nudge stops once at least one question has been recorded — from there the normal
    /// answer/relay flow (and the accept-blocks-on-unresolved-questions rule) takes over.
    /// </summary>
    public static string NextAction(Phase phase, bool estimatesMode, ContextQuality contextQuality, int openQuestionCount)
    {
        var baseAction = NextAction(phase, estimatesMode);
        var preSlicing = phase is >= Phase.IssueFetched and <= Phase.ReposRecorded;
        if (preSlicing && contextQuality == ContextQuality.Poor && openQuestionCount == 0)
        {
            return baseAction +
                " CAUTION: the ticket's context is too thin to slice from (see contextGaps) — record what " +
                "is unclear with sashimi_record_open_question and get answers before proposing stories.";
        }

        return baseAction;
    }

    /// <summary>
    /// Story-aware guidance: once stories are proposed, a story flagged too_big or unknown steers the host
    /// agent to ASK THE HUMAN a guiding question first — using the tool's own splitSuggestions as a
    /// starting point — and only accept the flag as final if the human has no better answer. The question
    /// is recorded against the story (storyId), so accepting that story already refuses to proceed while
    /// the question is unresolved — nothing silently rides through if the human can't help. Without this
    /// nudge, a flagged story otherwise goes unaddressed until the plan is otherwise finished.
    /// </summary>
    public static string NextAction(
        Phase phase, bool estimatesMode, ContextQuality contextQuality, int openQuestionCount,
        IReadOnlyList<Story> stories)
    {
        var baseAction = NextAction(phase, estimatesMode, contextQuality, openQuestionCount);
        if (phase != Phase.StoriesProposed)
        {
            return baseAction;
        }

        // Acknowledged stories are excluded: the human has already been asked about that specific flag
        // and chosen to keep the story as-is, so repeating the same nudge every turn would just be noise.
        var tooBig = stories.Where(s => s.SizeFlag == SizeFlag.TooBig && !s.SizeFlagAcknowledged).Select(s => s.Id).ToList();
        var unknown = stories.Where(s => s.SizeFlag == SizeFlag.Unknown && !s.SizeFlagAcknowledged).Select(s => s.Id).ToList();
        var layerOnly = stories.Where(s => s.LooksLayerOnly && !s.LayerOnlyAcknowledged).Select(s => s.Id).ToList();

        var notes = new List<string>
        {
            // Asked at the cut, not before it: the epic-level doubts that matter most — "is this really one
            // epic?", "is the migration in scope?" — only become visible once you try to slice, so epic
            // refinement cannot have surfaced them. Left to the host model's initiative this gets skipped,
            // especially by a smaller one, so it is stated here as a step rather than left to the prompt.
            "SCOPE CHECK: now that the epic is cut, ask the human whether slicing revealed anything about " +
            "the EPIC itself — is this really one epic or two, is anything in/out of scope that wasn't " +
            "stated, does a decision cut across several slices? Record any of those with " +
            "sashimi_record_open_question WITHOUT a storyId (they're epic-level). They won't block a " +
            "story, but the forecast reports lower confidence while they're open, because they can change " +
            "how many stories there are. Nothing came up? Ask nothing and move on.",
        };
        if (tooBig.Count > 0)
        {
            notes.Add($"{string.Join(", ", tooBig)} flagged too_big — ASK THE HUMAN first: show them the " +
                      "tool's splitSuggestions and ask if it's really separate capabilities or one slice that " +
                      "just spans layers. Record the question against the story " +
                      "(sashimi_record_open_question(storyId:...)), then re-propose/refine with their " +
                      "answer. If they confirm it's fine as one slice, call " +
                      "sashimi_acknowledge_story(storyId:..., sizeFlag:true) so this stops repeating — " +
                      "otherwise leave it flagged; it can't be accepted unresolved.");
        }

        if (unknown.Count > 0)
        {
            notes.Add($"{string.Join(", ", unknown)} flagged unknown (no historical grounding) — ASK THE " +
                      "HUMAN first whether they know comparable past work or roughly how big this runs. " +
                      "Record the question against the story (sashimi_record_open_question(storyId:...)). " +
                      "If they confirm the size is fine, call " +
                      "sashimi_acknowledge_story(storyId:..., sizeFlag:true) so this stops repeating — " +
                      "otherwise leave it flagged; it can't be accepted unresolved.");
        }

        if (layerOnly.Count > 0)
        {
            notes.Add($"{string.Join(", ", layerOnly)} looks confined to a single architecture layer, not a " +
                      "cross-layer vertical slice (see sashimi_slicing_rubric) — ASK THE HUMAN: is this " +
                      "really the whole user-observable capability, or does it need to pair with another " +
                      "layer to be end-to-end? Non-blocking: if it's genuinely complete as-is (e.g. an " +
                      "API-only integration point), call " +
                      "sashimi_acknowledge_story(storyId:..., layerOnly:true) so this stops repeating.");
        }

        return baseAction + " " + string.Join(" ", notes);
    }
}
