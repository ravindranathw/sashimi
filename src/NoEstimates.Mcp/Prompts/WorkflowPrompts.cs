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
        4. noestimates_record_repos — list repos you can search; enables codebase answers + git experts.
        5. noestimates_propose_stories — slice into 1-3 day stories. Split anything flagged too_big.
        6. noestimates_set_acceptance_criteria — testable criteria per story.
        7. Three-amigos: noestimates_refine_story / noestimates_verify_criterion until satisfied.
        8. noestimates_accept_story — accept each (blocked until criteria verified + questions resolved).
        9. noestimates_forecast — produce the probabilistic forecast.
        10. (estimates mode only) noestimates_estimate_points — 1-3 points per story.
        11. noestimates_export — write the plan to md/txt/docx/xlsx.

        Resume any time with noestimates_resume; state is durable on disk.
        """;

    [McpServerPrompt(Name = "noestimates_slicing_rubric")]
    [Description("How to slice stories small and consistent so estimation is unnecessary.")]
    public static string SlicingRubric() =>
        """
        Slice for CONSISTENCY, not size labels. Every story should be doable in ≤1-3 days and follow
        INVEST. Consistency is what makes count-based forecasting valid.

        Red flags that a story is too big:
        - It says "and"/"then"/"plus" — that's multiple stories. Split on the conjunctions.
        - It spans multiple layers or components with little shared work.
        - Comparable past work routinely took more than ~3 days.

        Prefer vertical slices that each deliver observable value. When the tool flags a story too_big,
        use its split suggestions as a starting point and re-propose.
        """;

    [McpServerPrompt(Name = "noestimates_three_amigos")]
    [Description("How to run the three-amigos refinement loop on each story.")]
    public static string ThreeAmigos() =>
        """
        Three-amigos = developer + product owner + tester/QA perspectives. For each story:
        - Confirm the intent ("so that ...") is real user value.
        - Make every acceptance criterion specific and testable; verify each with the right person.
        - Surface ambiguities as open questions (noestimates_record_open_question).
        - Refine (noestimates_refine_story) and loop until all three perspectives are satisfied.
        Only then accept the story. A refined story must be re-accepted.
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
        Present forecasts as probability ranges, never a single date or an hour figure:
        - P50 = coin-flip; P85/P95 = progressively safer commitments.
        - State the throughput and sample size you used.
        - If low confidence is flagged (sparse or noisy history), say so plainly and widen the range;
          suggest gathering more comparable history rather than inventing precision.
        Measure progress by accepted, working stories — and always do the most important story next.
        """;
}
