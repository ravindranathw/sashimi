using Sashimi.Core.Slicing;

namespace Sashimi.Core.Refinement;

/// <summary>The verdict on whether a draft has enough context to finalize.</summary>
public sealed record ReadinessVerdict
{
    /// <summary>True when the draft can be finalized (epic → pipeline, story → done).</summary>
    public required bool Ready { get; init; }

    /// <summary>For epics: the slicing-context grade of the composed ticket. Unknown for stories.</summary>
    public ContextQuality ContextQuality { get; init; }

    /// <summary>What is still missing, in the user's terms — the next things to ask about.</summary>
    public IReadOnlyList<string> Gaps { get; init; } = [];

    /// <summary>Non-blocking nudges — surfaced so the host keeps asking, but never gate <see cref="Ready"/>.</summary>
    public IReadOnlyList<string> Warnings { get; init; } = [];

    /// <summary>A one-line human-readable summary of the verdict.</summary>
    public string Summary { get; init; } = "";
}

/// <summary>
/// Decides when refinement has gathered "enough data". For an <b>epic</b> this reuses the exact same
/// <see cref="TicketContextHeuristics"/> gate the slicer enforces — refinement is finished precisely
/// when the composed epic would no longer be flagged <see cref="ContextQuality.Poor"/>, so the hand-off
/// clears the gate by construction. For a <b>story</b> it applies a small INVEST checklist.
/// Deterministic and side-effect free.
/// </summary>
public static class RefinementReadiness
{
    public static ReadinessVerdict Evaluate(RefinementDraft draft, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(draft);

        return draft.Kind == RefinementKind.Epic
            ? EvaluateEpic(draft, now)
            : EvaluateStory(draft);
    }

    private static ReadinessVerdict EvaluateEpic(RefinementDraft draft, DateTimeOffset now)
    {
        var gaps = new List<string>();
        if (string.IsNullOrWhiteSpace(draft.Title))
        {
            gaps.Add("The epic has no title yet.");
        }

        if (string.IsNullOrWhiteSpace(draft.Goal))
        {
            gaps.Add("No goal stated — what outcome should this epic achieve?");
        }

        var ticket = RefinementMaterializer.ToEpicTicket(draft, now);
        var (quality, contextGaps) = TicketContextHeuristics.Evaluate(ticket);
        gaps.AddRange(contextGaps);

        var ready = quality == ContextQuality.Adequate && gaps.Count == 0;
        var summary = ready
            ? "Ready: the epic has enough scope to slice — finalize to hand it to the pipeline."
            : "Not ready: gather more scope before slicing (see gaps).";

        return new ReadinessVerdict
        {
            Ready = ready,
            ContextQuality = quality,
            Gaps = gaps,
            Warnings = CommonWarnings(draft),
            Summary = summary,
        };
    }

    private static ReadinessVerdict EvaluateStory(RefinementDraft draft)
    {
        var gaps = new List<string>();
        if (string.IsNullOrWhiteSpace(draft.AsA))
        {
            gaps.Add("No role — who is this for (\"As a …\")?");
        }

        if (string.IsNullOrWhiteSpace(draft.IWant) && string.IsNullOrWhiteSpace(draft.Title))
        {
            gaps.Add("No capability — what do they want to do (\"I want …\")?");
        }

        // Shared with the slicing path (StoryQuality) so "has a real benefit" means one thing across the
        // whole tool — including rejecting a benefit that just echoes the capability back.
        var capability = string.IsNullOrWhiteSpace(draft.IWant) ? draft.Title : draft.IWant!;
        if (StoryQuality.LacksValueStatement(capability ?? string.Empty, draft.SoThat))
        {
            gaps.Add("No benefit — why does it matter (\"so that …\")? Restating the capability isn't a benefit.");
        }

        if (draft.AcceptanceCriteria.Count(c => !string.IsNullOrWhiteSpace(c)) == 0)
        {
            gaps.Add("No acceptance criteria — add at least one testable criterion.");
        }

        var ready = gaps.Count == 0;
        var summary = ready
            ? "Ready: a well-formed story with testable criteria — finalize to complete it."
            : "Not ready: complete the story shape (role / capability / benefit / criteria).";

        return new ReadinessVerdict
        {
            Ready = ready,
            ContextQuality = ContextQuality.Unknown,
            Gaps = gaps,
            Warnings = CommonWarnings(draft),
            Summary = summary,
        };
    }

    /// <summary>Non-blocking nudges shared by epics and stories — never gate <see cref="ReadinessVerdict.Ready"/>.</summary>
    private static List<string> CommonWarnings(RefinementDraft draft)
    {
        var warnings = new List<string>();
        if (draft.Repos.Count == 0)
        {
            warnings.Add("No repository recorded yet — ask the human which repo(s) this touches so a coding agent knows where to look.");
        }

        if (draft.OpenQuestions.Count > 0)
        {
            warnings.Add($"{draft.OpenQuestions.Count} open question(s) still unresolved — try to resolve them, or they'll ride along for the coding agent to ask about.");
        }

        // A parent epic is auto-detected from the tracker's Parent/Epic Link field when one exists —
        // this only fires when that lookup came up empty (a brand-new draft, or a real ticket with no
        // parent recorded). Asking is a nudge, not a requirement: with no answer, refinement just falls
        // back to searching the whole backlog for similar work, same as it always has.
        if (draft.Kind == RefinementKind.Story && draft.ParentKey is null)
        {
            warnings.Add("No parent epic on record — ask the human which epic (if any) this story belongs " +
                "to and record it with refine(action:'apply', parentKey:'KEY'). If there is none, no action " +
                "needed; similar-work search and estimates fall back to the whole backlog.");
        }

        return warnings;
    }
}
