# `refine` — implementation plan

A conversational **authoring / refinement** front-end added to the existing **no-estimates** MCP
server. It turns a bare *"refine epic X"* or *"refine story Y"* into a well-formed, richly-scoped
epic or story through host-driven Q&A, grounded in the existing backlog — and, for epics, hands the
enriched result straight into no-estimates' existing slice + forecast pipeline.

> Decisions already locked with the user:
> - **One MCP server.** This ships *inside* no-estimates, not as a separate "slasher" server.
> - **One tool, named `refine`** (action-dispatched), not `noestimates_refine_*` split tools.
> - **Brand-new items get `DRAFT-1`, `DRAFT-2`… keys.**
> - **Backlog-aware**: refinement reads the existing backlog for similar entries to suggest ideas.
> - **Epic path → pipeline. Story path → stops at a well-formed story** (no slicing/forecast).

---

## 1. Why this fits no-estimates cleanly

no-estimates already has a **thin-context gate**: `WorkflowTransitions.NextAction(...)` refuses to
slice a ticket flagged `ContextQuality.Poor` ("the ticket's context is too thin to slice from … get
answers before proposing stories"). Today a human has to satisfy that gate manually.

**Refinement is exactly the loop that clears that gate.** So we reuse:
- the same **`ContextQuality` heuristic** as refinement's *completion criterion* (an epic is "ready"
  once it is no longer `Poor`);
- the same **`IPastWorkProvider`** (already wired for both Rovo and backlog/Excel modes) for the
  backlog-aware suggestions;
- the same **state root, locking, atomic writes, and `index.json`** for persistence;
- the same **host-LLM-drives-the-conversation** model the whole server already uses (tools return
  state + next questions; the host agent talks to the user).

Nothing about the existing slicing/forecast path changes. Refinement is a **pre-pipeline stage** that
produces an enriched `Ticket` and drops the epic into the pipeline at `Phase.IssueFetched`.

---

## 2. Entry points (what the host maps your phrasing to)

| You say | `kind` | Source | Ends at |
|---|---|---|---|
| `refine epic <name>` | `epic` | brand-new → `DRAFT-n` key | slice + forecast pipeline |
| `refine epic <JIRA-KEY>` | `epic` | fetched via Rovo / backlog | slice + forecast pipeline |
| `refine story <name>` | `story` | brand-new → `DRAFT-n` key | well-formed story, **stops** |
| `refine story <JIRA-KEY>` | `story` | fetched via Rovo / backlog | well-formed story, **stops** |

---

## 3. The `refine` tool

A single action-dispatched MCP tool (matches "one tool, named `refine`").

```
refine(
  action:  "start" | "suggest" | "apply" | "finalize" | "status",
  target?: string,   // a name (new) or a Jira key (existing) — required for "start"
  key?:    string,   // the refinement session key — required for suggest/apply/finalize/status
  kind?:   "epic" | "story",   // required for "start" of a brand-new item; inferred for existing keys
  focus?:  string,   // optional lens for "suggest" (e.g. "acceptance criteria", "edge cases")
  patch?:  object,   // for "apply": fields the user answered (see draft shape below)
  estimatesMode?: bool
)
```

**Action behaviors**

- **`start`** — Resolve the target. If it's an existing Jira key, fetch it via `IIssueTracker` and
  seed the draft from the real ticket (and infer `kind` from `IssueType`). If it's a new name,
  allocate a `DRAFT-n` key and seed an empty draft of the requested `kind`. Pull an initial set of
  **similar backlog entries** (`IPastWorkProvider`) as context. Return: the session state, the
  `refine_guide` interview questions for this `kind`, the backlog suggestions, and a readiness verdict.

- **`suggest`** — Backlog-aware idea generation. Build similarity terms from the current draft
  title/description, query `IPastWorkProvider`, and return grounded ideas ("comparable epics needed
  X, Y — consider these scope items / acceptance criteria"). `focus` narrows the lens. *This is the
  "look into existing backlog when suggesting ideas" requirement.*

- **`apply`** — Merge `patch` into the draft (incremental, idempotent). Recompute the readiness
  verdict (is context still `Poor`? which gaps remain?) and return the next interview questions.

- **`finalize`** —
  - **epic:** require the draft to have cleared `Poor`. Materialize an enriched `Ticket`
    (description, labels, components filled in), seed an `EpicState { Phase = IssueFetched, Ticket = … }`
    under the **same key**, append to the authored backlog, and return a handoff pointer:
    *"ready — continue with `noestimates_assess_complexity`."* From here the **existing pipeline runs
    unchanged**.
  - **story:** emit the finalized INVEST story (`title`, as-a/I-want/so-that `intent`, acceptance
    criteria) + a short doc, append to the authored backlog, mark the session `Ready`. **No pipeline.**

- **`status`** — Return the current session/draft and readiness verdict (also surfaced via the
  existing `noestimates_list`).

---

## 4. New Core module: `NoEstimates.Core/Refinement/`

Kept in its own namespace so refinement is cohesive and could be split into a separate server later.

- **`RefinementDraft`** (record) — the working document:
  - common: `Kind` (Epic|Story), `Origin` (New|Existing), `Key`, `Title`, `Description`,
    `Labels`, `Components`, `QaLog` (list of `{question, answer}`), `Status` (Drafting|Ready).
  - epic-specific: `Goal`, `Scope` (list), `NonGoals` (list), `Constraints` (list).
  - story-specific: `AsA` (role), `IWant` (capability), `SoThat` (benefit),
    `AcceptanceCriteria` (list).
- **`RefinementSession`** (record) — `Draft`, `Suggestions` snapshot, timestamps, `SchemaVersion`.
- **`IRefinementStore`** + `FileSystemRefinementStore` — persists a session under
  `<StateRoot>/refine/<KEY>/session.json` (+ regenerated `session.md` mirror), reusing the atomic
  temp-file+move pattern from `FileSystemWorkStateStore`.
- **`IRefinementSuggester`** + `BacklogRefinementSuggester` — wraps the registered
  `IPastWorkProvider` and `SimilarityCriteriaFactory` to turn a draft into grounded suggestions.
- **`IDraftKeyAllocator`** + `FileSystemDraftKeyAllocator` — hands out `DRAFT-1, DRAFT-2, …`
  (counter persisted in the state root, allocated under a lock so it never collides).
- **`RefinementReadiness`** — reuses the existing `ContextQuality` heuristic to grade an epic draft
  (`Poor` → not ready; lists remaining gaps) and applies a simple INVEST checklist to a story draft.
- **`RefinementService`** — orchestrates the five actions over the store, suggester, allocator,
  issue tracker, and (for epic finalize) the `IWorkflowEngine`.

---

## 5. Persistence & backlog behavior

- **Session state:** `<StateRoot>/refine/<KEY>/session.json`, resumable and lock-guarded like epics.
- **DRAFT keys:** `<StateRoot>/refine/.counter` (or similar) holds the allocator counter.
- **Reading the existing backlog:** if `NOESTIMATES_BACKLOG_FILE` is configured (or a backlog is
  found on the PC), it is read **read-only** for suggestions. **Your source export is never mutated.**
- **Authored backlog:** finalized epics/stories are appended to a *separate*
  `<StateRoot>/authored-backlog.csv` (Key, Summary, Description, Issue Type, Status, Created, Labels,
  Components, Parent). This store is also folded into future suggestions, so authored work compounds.

---

## 6. Epic → pipeline handoff (the key integration)

`finalize(epic)` writes an `EpicState`:

```
EpicState {
  EpicKey = <same key>,
  Phase   = Phase.IssueFetched,     // pipeline resumes here
  Ticket  = <enriched Ticket>,      // rich description/labels/components → clears the Poor gate
  CreatedAt/UpdatedAt = now,
  NextAction = "Assess complexity with noestimates_assess_complexity."
}
```

Because every downstream phase (`assess_complexity`, `find_similar_work`, `propose_stories`, …)
reads `state.Ticket`, seeding it directly means **no re-fetch and no pipeline changes** — the host
agent just continues calling the existing `noestimates_*` tools. (During implementation I'll confirm
`PlanningService` reads `state.Ticket` and doesn't assume a fresh tracker fetch; if it does, I'll
route through `IWorkflowEngine.BeginAsync` with an injected snapshot instead.)

---

## 7. Story finalize path

Produces a well-formed INVEST story and stops:
- validates the story draft (role / capability / benefit present, ≥1 acceptance criterion),
- emits a `Story` record + a Markdown doc under the session folder,
- appends a Story row (with `Parent` if refined under an epic) to the authored backlog,
- marks the session `Ready`. No complexity/forecast phases are entered.

---

## 8. MCP layer (`NoEstimates.Mcp`)

- **`Tools/RefineTools.cs`** — the single `refine` tool, styled like `LifecycleTools` /
  `PlanningTools` (`[McpServerToolType]` / `[McpServerTool(Name = "refine")]`), delegating to
  `RefinementService`. Returns a small view object per action (session + questions + suggestions +
  readiness + nextAction).
- **`Prompts/RefineGuide.cs`** — a `refine_guide` prompt (peer of `noestimates_workflow_guide`) that
  instructs the host how to run the interview: the epic question ladder (goal → users → scope →
  non-goals → constraints → done-ness) vs the story ladder (role → capability → benefit → acceptance
  criteria → edge cases), the *answer-then-suggest-from-backlog* rhythm, and when to declare "enough
  data" (epic: context no longer `Poor`; story: INVEST checklist satisfied).
- **`Composition.cs`** — register `IRefinementStore`, `IRefinementSuggester`, `IDraftKeyAllocator`,
  and `RefinementService` (all singletons, matching the existing style). No changes to existing
  registrations.
- **`ServerOptions.cs`** — add optional config: authored-backlog path (default
  `<StateRoot>/authored-backlog.csv`) and DRAFT key prefix (default `DRAFT`), read from env like the
  rest.

---

## 9. Tests (`tests/NoEstimates.Core.Tests`, xUnit — matches the existing 256-test suite)

- `RefinementReadiness`: `Poor` epic draft → not ready; enriched draft → ready; story INVEST checks.
- `FileSystemRefinementStore`: round-trip, atomic write, resume.
- `FileSystemDraftKeyAllocator`: sequential, no collision under repeated allocation.
- `BacklogRefinementSuggester`: given a fake `IPastWorkProvider`, returns grounded suggestions.
- `RefinementService`:
  - `start` (new + existing), `apply` raises context above `Poor`,
  - `finalize(epic)` seeds `EpicState` at `IssueFetched` with the enriched ticket,
  - `finalize(story)` produces a valid story and does **not** enter the pipeline,
  - authored-backlog append; source export untouched.
- One MCP-level test that `refine` dispatches each action (mirrors existing tool tests).

Everything uses the existing fakes/clock/RNG seams so no live I/O is needed.

---

## 10. Docs

- New **"Authoring & refinement"** section in `README.md`: the three entry points, the `refine` tool,
  the guide prompt, backlog-aware suggestions, and the epic→pipeline handoff (with an updated mermaid
  showing the refinement front-stage feeding `IssueFetched`).
- Note the authored-backlog file and that the source export is read-only.

---

## 11. Milestones (order I'll build & verify in)

1. **Core model + store + allocator + readiness** (+ unit tests). `dotnet build` + `dotnet test` green.
2. **Suggester** over `IPastWorkProvider` (+ tests).
3. **`RefinementService`**: start / suggest / apply (+ tests).
4. **finalize(epic)** handoff into the pipeline (+ test proving pipeline continues).
5. **finalize(story)** path (+ test).
6. **MCP `refine` tool + `refine_guide` prompt + DI + options** (+ MCP test).
7. **Authored-backlog persistence** (+ test).
8. **README/docs**; final full `dotnet build` + `dotnet test`.

I'll keep the build green at every milestone and report progress per milestone.

---

## 12. Assumptions & things I'll confirm during build

- `PlanningService` / later phases read `state.Ticket` (so seeding at `IssueFetched` is sufficient).
  If any phase re-fetches from the tracker, I'll add a snapshot-injecting begin path instead.
- Backlog-aware suggestions require a past-work source: in **backlog mode** the file provides it; in
  **Rovo mode** it needs a token. With neither, `suggest` degrades gracefully to "no backlog context
  available" and the interview proceeds on the user's answers alone.
- Refinement never writes to Jira (consistent with no-estimates v1).

## 13. Out of scope for v1

- Writing back to Jira / creating real tickets.
- Auto-detecting `kind` from a bare name (the host passes `kind` from your phrasing).
- A standalone "slasher" server (folded into no-estimates per your decision; the empty
  `D:\Git\Repos\slasher` folder is left untouched).
