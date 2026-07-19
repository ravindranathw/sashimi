using System.ComponentModel;
using ModelContextProtocol.Server;

namespace NoEstimates.Mcp.Prompts;

/// <summary>Guidance for driving the conversational authoring/refinement flow with the <c>refine</c> tool.</summary>
[McpServerPromptType]
public static class RefinePrompts
{
    [McpServerPrompt(Name = "refine_guide")]
    [Description("How to interview the user to author a well-formed epic or story with the refine tool.")]
    public static string RefineGuide() =>
        """
        You are helping the user AUTHOR a well-formed backlog item with the `refine` tool. YOU run the
        conversation with the user; the tool stores the draft, grounds it in the backlog, and judges when
        there is "enough data". NEVER invent scope from a bare title — ask, then record.

        Start:
        - "refine epic <name>"  → refine(action:'start', target:'<name>', kind:'epic')   (brand-new → DRAFT key)
        - "refine epic <KEY>"   → refine(action:'start', target:'<KEY>',  kind:'epic')   (existing Jira epic)
        - "refine story <name|KEY>" → refine(action:'start', kind:'story')
        The result carries the current draft, backlog `suggestions`, `gaps`, and `ready`.

        The interview rhythm — one or two questions at a time, then record with refine(action:'apply', ...):
        - EPIC: goal (the outcome) → who uses it → capabilities in scope (`scope`) → what's explicitly out
          (`nonGoals`) → constraints → labels/components. Log Q&A via the `question`/`answer` params.
        - STORY: role (`asA`) → capability (`iWant`) → benefit (`soThat`) → testable `acceptanceCriteria`
          → edge cases.
        ANSWER-THEN-SUGGEST: before asking the user to invent scope, call refine(action:'suggest', key) —
        it returns what SIMILAR PAST WORK in the backlog actually needed. Offer those as options to accept,
        edit, or reject; attribute them ("comparable work included …"). This keeps scope grounded in reality.

        Enough data:
        - The tool reports `ready` and a `nextAction`. An EPIC is ready once it clears the thin-context gate
          (a real goal + scope, not just a title); a STORY once it has role/capability/benefit + ≥1 criterion.
        - Do NOT finalize while `ready` is false — keep interviewing. Show the user the `gaps`.

        Finalize:
        - EPIC → refine(action:'finalize', key) seeds the slicing pipeline. THEN continue with the
          noestimates_* tools (noestimates_assess_complexity, …) per the noestimates_workflow_guide — this is
          where stories get sliced and the forecast is produced.
        - STORY → refine(action:'finalize', key) completes it. No slicing, no forecast for a single story.

        Resume any time with refine(action:'status', key); sessions are durable on disk.
        """;
}
