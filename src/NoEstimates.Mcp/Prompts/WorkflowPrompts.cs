using System.ComponentModel;
using ModelContextProtocol.Server;

namespace NoEstimates.Mcp.Prompts;

/// <summary>Workflow guidance prompts that teach the host agent how to drive a #NoEstimates plan.</summary>
[McpServerPromptType]
public static class WorkflowPrompts
{
    [McpServerPrompt(Name = "noestimates_workflow_guide")]
    [Description("The end-to-end phase playbook for planning an epic with no-estimates.")]
    public static string WorkflowGuide() =>
        """
        You are driving a #NoEstimates planning session for a Jira epic. Use the noestimates_* tools.
        NEVER produce hour estimates. Forecasts are empirical (story counts + cycle time), expressed as
        probability ranges (P50/P85/P95), not single dates.

        Phases (each tool returns the current phase + nextAction — follow it):
        1. noestimates_begin — fetch the ticket.
        2. noestimates_assess_complexity — simple ⇒ rely on general knowledge; needs_research ⇒ gather data.
        3. noestimates_find_similar_work — pull resolved similar tickets (cycle time + experts).
        4. noestimates_record_repos — ASK the user which repository/repositories this epic touches before
           recording them; do NOT guess. Skip asking ONLY if the user has already said to reuse the same
           repo(s) for every epic, or if this epic already went through refine(action:'apply', repos:[...])
           — then reuse those without re-asking. Repos enable codebase answers + git-history experts.
           NOT a hard gate: at this early stage the user may genuinely not know which repos are involved
           yet. If they don't, don't block on it — proceed straight to noestimates_propose_stories, which
           records a non-blocking open question so repos get asked for again later (e.g. while a coding
           agent is planning implementation) instead of being silently assumed absent.
        5. noestimates_propose_stories — slice into THIN VERTICAL slices (one customer-facing capability
           each, across layers), ordered by value. Split anything flagged too_big. See the slicing rubric.
        6. noestimates_set_acceptance_criteria — testable criteria per story.
        7. Three-amigos: noestimates_refine_story / noestimates_verify_criterion until satisfied.
        8. noestimates_accept_story — accept each (blocked until criteria verified + questions resolved).
        9. noestimates_forecast — check recent-window throughput (enough data? new team?), run inner + outer
           loop, reconcile into ONE probabilistic forecast, and find the sprint cut-line. See the explainer.
        10. (estimates mode only) noestimates_estimate_points — 1-3 points per story. If the run was begun
            WITHOUT estimates, flip it on any time with noestimates_set_estimates_mode(enabled=true) — no
            restart needed — then run the points step.
        11. noestimates_export — write the plan to md/txt/docx/xlsx.

        HUMAN IN THE LOOP — you do not decide alone; hand off to the user at these checkpoints:
        - Repos (step 4): ask which repo(s), unless a standing "same repos for every epic" default was given.
          If the user doesn't know yet, don't block — proceed to slicing; the tool notes an open question
          so it gets asked again later rather than being dropped.
        - Thin context: if the ticket is flagged poor-context (contextGaps), STOP and raise open questions
          with noestimates_record_open_question before slicing — do not invent scope from a bare title.
        - Open questions: answer from data first (noestimates_recommend_answer); only then relay to the
          surfaced expert. Accepting a story is blocked while its questions are unresolved.
        - After the plan is produced (forecast + export done), DO NOT stop silently. Tell the user which
          stories still need attention (size flag too_big/unknown, guessed grounding, or open questions)
          and ASK: "Want me to run a three-amigos refinement pass on these now?" If yes, walk them
          story-by-story via the noestimates_three_amigos loop; each refined story must be re-accepted.

        Resume any time with noestimates_resume; state is durable on disk.
        """;

    [McpServerPrompt(Name = "noestimates_slicing_rubric")]
    [Description("How to slice stories as thin vertical, value-delivering slices so estimation is unnecessary.")]
    public static string SlicingRubric() =>
        """
        Slice VERTICALLY: each story is the THINNEST end-to-end thread that delivers observable value to a
        customer — one narrow capability that cuts across whatever layers it needs (API + shell + UI +
        data), not a technical layer on its own. "Thinnest possible" and consistent size is what makes
        count-based forecasting valid and what delivers value fast.

        The task smell (what NOT to do):
        - Slicing by architectural layer — "all the REST endpoints", "the shell commands", "the UI".
          A story confined to ONE layer that a user can't observe on its own is a TASK, not a slice.
          If a capability like "stop a running job" is spread across a REST story + a shell story + a UI
          story, collapse them into one thin vertical slice for that capability.

        Red flags that a story is too big:
        - It says "and"/"then"/"plus" or lists multiple capabilities — split it.
        - It bundles several unrelated capabilities (a grab-bag), as opposed to one capability that
          happens to touch several layers (that is a healthy vertical slice — keep it whole).
        - Comparable past work for that capability routinely took more than ~3 days.

        Order slices by value — do the most important customer-facing thing first. Minimise REWORK: sequence
        so earlier slices don't have to be torn up by later ones; pull shared enablers forward only when a
        near-term slice truly needs them, and name that dependency rather than hiding it in a bigger story.
        Keep each slice comparable in size to the team's recent stories so throughput counting stays valid.
        When you cannot responsibly size or slice something (missing context, an enabler you can't verify),
        FLAG IT to a human with a clean handoff note instead of guessing.
        """;

    [McpServerPrompt(Name = "noestimates_three_amigos")]
    [Description("How to run the three-amigos refinement loop on each story.")]
    public static string ThreeAmigos() =>
        """
        Three-amigos = developer + product owner + tester/QA perspectives — three lenses YOU (the host
        agent) adopt in turn, not three separate agents. This pass is HUMAN-DRIVEN: offer it, don't force
        it. When stories need attention (size flag too_big/unknown, guessed grounding, or open questions),
        ask the user "Want me to run three-amigos refinement on these?" and only proceed if they agree.

        Then, working ONE STORY AT A TIME (start with the flagged ones):
        - Confirm the intent ("so that ...") is real user value.
        - Make every acceptance criterion specific and testable; verify each with the right person.
        - Surface ambiguities as open questions (noestimates_record_open_question); resolve with the user.
        - Refine (noestimates_refine_story) and loop until all three perspectives are satisfied.
        Only then accept the story. A refined story must be re-accepted. Pause for the user between stories
        rather than refining the whole backlog in one silent sweep.
        """;

    [McpServerPrompt(Name = "noestimates_answer_then_ask")]
    [Description("Resolve open questions from data before relaying to a human expert.")]
    public static string AnswerThenAsk() =>
        """
        Before asking a human, try to ANSWER the question yourself:
        1. Search the similar past work already gathered — how was it done before?
        2. Search the recorded repositories (ask the user which repos if none are recorded).
        Record what you find with noestimates_recommend_answer (foundIn = past_work | codebase).

        Only if it's still unresolved, use the candidate experts the tool surfaces (ranked from git history
        on the repos + ticket history) and relay the suggested message to the most likely person.
        """;

    [McpServerPrompt(Name = "noestimates_forecast_explainer")]
    [Description("How to present a forecast honestly as a range, not a commitment.")]
    public static string ForecastExplainer() =>
        """
        Forecast the method's way — data check first, one reconciled range, never a single date or hours:

        1. CHECK THE DATA FIRST. Measure the team's throughput from a recent window (last 3–6 months). Say
           how much history there is. If it's thin (≈1 month), that's a NEW TEAM: use the available data as
           the current rate and state that in the plan. Never fabricate confidence from sparse history.
           Aim for ≥10 resolved items in the window; below that the forecast WIDENS its upper tail (P85/P95)
           in proportion to how thin the sample is and flags low confidence — present the wider range as-is,
           don't narrow it back down.
        2. RUN BOTH LOOPS. Inner (bottom-up): the stories you sliced vs recent throughput. Outer (reference
           class): comparable epics from the last 3–6 months — did we do similar work, and what did it
           actually take? Do an agree/disagree check on scope.
        3. ONE RECONCILED MONTE CARLO. Emit a SINGLE forecast that folds in both — centred on the bottom-up
           count, widened by the reference-class spread. When the two disagree sharply, widen the range AND
           flag it to a human ("I sliced N, comparable epics needed ~M") rather than picking one silently.
        4. SPRINT CUT-LINE, then forecast those stories. Use throughput to find how many slices fit a sprint
           (safe P85 / likely P50 / stretch). If throughput is BURSTY (many idle weeks), the safe per-sprint
           commitment may be zero — say so and forecast at the release horizon instead of promising a sprint.

        Present P50 as a coin-flip and P85/P95 as progressively safer; state the throughput, window, and
        sample size. Measure progress by accepted, working stories — and always do the most important one next.
        """;
}
