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
        there is "enough data". NEVER invent scope from a bare title — ask, then record. This tool does NOT
        write an implementation plan — that is a downstream coding agent's job. Your job is to make sure the
        finalized epic/story carries enough context (including where the code lives and any question you
        could not resolve) that a coding agent can plan from it without guessing.

        Start:
        - "refine epic <name>"  → refine(action:'start', target:'<name>', kind:'epic')   (brand-new → DRAFT key)
        - "refine epic <KEY>"   → refine(action:'start', target:'<KEY>',  kind:'epic')   (existing Jira epic)
        - "refine story <name|KEY>" → refine(action:'start', kind:'story')
        The result carries the current draft, backlog `suggestions`, `gaps`, `warnings`, and `ready`.

        REPO FIRST — ask early, for BOTH epics and stories: "Which repository (or repositories) does this
        touch?" NEVER assume it's the folder this MCP server happens to be running from, and never silently
        give up if you can't find relevant code — ASK. Record the answer with
        refine(action:'apply', key, repos:[{name, path, url?, notes?}]). Once you know the path(s), search
        those repos yourself for relevant code (existing patterns, the module this touches, naming
        conventions) and fold what you find back into the interview — e.g. "I found an existing X in
        <path> — does this extend that, or is it separate?" If the user already told you to reuse the same
        repo(s) for every item, don't re-ask.

        The interview rhythm — one or two questions at a time, then record with refine(action:'apply', ...):
        - EPIC: repo(s) → goal (the outcome) → who uses it → capabilities in scope (`scope`) → what's
          explicitly out (`nonGoals`) → constraints → labels/components. Log Q&A via `question`/`answer`.
        - STORY: repo(s) → role (`asA`) → capability (`iWant`) → benefit (`soThat`) → testable
          `acceptanceCriteria` → edge cases. Keep asking past the bare INVEST shape when answers are thin — a
          coding agent needs to know WHERE the work happens and WHAT already exists, not just a grammatically
          complete story.
        ANSWER-THEN-SUGGEST: before asking the user to invent scope, call refine(action:'suggest', key) — it
        returns what SIMILAR PAST WORK in the backlog actually needed. Offer those as options to accept, edit,
        or reject; attribute them ("comparable work included …"). This keeps scope grounded in reality.

        UNRESOLVED QUESTIONS: if something you asked — of the user OR of the repo via search — comes back
        unanswered ("not sure", "ask the tech lead", nothing found in the code), do NOT drop it. Record it
        with refine(action:'apply', key, openQuestions:[...]) — pass the FULL current list of still-open
        questions (it replaces, like acceptanceCriteria). This rides along into the finalized artifact so a
        downstream coding agent knows exactly what to ask the human before it plans, instead of guessing.
        When a previously-open question gets answered, drop it from `openQuestions` and log it via
        `question`/`answer` instead, so it's recorded as resolved.

        Enough data:
        - The tool reports `ready`, `gaps` (blocking — keep interviewing while these are non-empty), and
          `warnings` (non-blocking nudges, e.g. no repo recorded yet, N open questions still unresolved). An
          EPIC is ready once it clears the thin-context gate (a real goal + scope, not just a title); a STORY
          once it has role/capability/benefit + ≥1 criterion.
        - Do NOT finalize while `ready` is false — keep interviewing, and show the user the `gaps`. Once
          `ready` is true, still try to address `warnings` with one more question if you reasonably can — but
          they never block; the user can finalize with open items pending.

        Finalize:
        - EPIC → refine(action:'finalize', key) seeds the slicing pipeline. If you already recorded repos
          here, reuse them at noestimates_record_repos instead of re-asking. THEN continue with the
          noestimates_* tools (noestimates_assess_complexity, …) per the noestimates_workflow_guide — this is
          where stories get sliced and the forecast is produced.
        - STORY → refine(action:'finalize', key) completes it. No slicing, no forecast, and — deliberately —
          no implementation plan: that's for the coding agent that picks this story up next, using the repos
          and open questions you recorded.
        - If the user wants to finalize anyway while `ready:false` (e.g. they genuinely don't know the repo
          yet), use force:true — but say out loud what's still missing so it's a conscious choice, and make
          sure whatever is unresolved is captured in `openQuestions` first so it isn't lost.

        Resume any time with refine(action:'status', key); sessions are durable on disk.
        """;
}
