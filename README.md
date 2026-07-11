# no-estimates

A C#/.NET tool that turns a Jira epic into a set of **right-sized stories** and an **empirical, probabilistic delivery forecast** — following **#NoEstimates** (Vasco Duarte, Woody Zuill). It slices work small and consistent enough that estimation becomes unnecessary, and forecasts from historical flow (story-count throughput + cycle time of similar past work) instead of guessing hours.

It runs as an **MCP server** driven by a host coding agent (Claude Code / GitHub Copilot / any MCP client) and as a thin **CLI** over the same core. It reads tickets from one of two sources: **read-only** through the secure **Atlassian Rovo MCP server**, or from a **downloaded Jira backlog export** (`.xlsx`) when you have no token or no Rovo access. In v1 it does **not** write to Jira — it **exports** the finished plan to Markdown / plain text / Word / Excel.

> **No hours, ever.** Forecasts are probability ranges (P50/P85/P95). An opt-in `--estimates` mode assigns a small **1–3 points** per story for orgs not ready to drop estimates — still never hours.

## How it works

The host agent's LLM does the reasoning (and any codebase search); `no-estimates` provides MCP **tools**, **prompts**, and **resumable on-disk state**. A planning run moves through these phases (each tool returns the current phase and the next action so the agent self-drives):

```mermaid
flowchart TD
    A[Created] --> B[IssueFetched]
    B --> C[ComplexityAssessed]
    C --> D[SimilarWorkGathered]
    D --> E[ReposRecorded]
    E --> F[StoriesProposed]
    F --> G[AcceptanceCriteriaDrafted]
    G --> H{"InThreeAmigosReview"}
    H -- "refine / add criteria" --> F
    H -- "criteria verified &<br/>questions resolved" --> I[StoriesAccepted]
    I --> J[Forecasted]
    J --> K["PointsEstimated<br/>(estimates mode only)"]
    K --> L["Exported<br/>(optional)"]
    L --> M[Completed]

    classDef optional stroke-dasharray: 4 3;
    class K,L optional;
```

1. **Begin** — fetch & snapshot the ticket via Rovo.
2. **Assess complexity** — *simple* (host LLM general knowledge) vs *needs_research* (past work + codebase).
3. **Find similar work** — live JQL via Rovo → resolved tickets with cycle times + candidate experts.
4. **Record repos** — so the agent can search code and identify experts from git history.
5. **Propose stories** — sliced to ≤1–3 days; each gets a size flag and split suggestions from a cycle-time heuristic.
6. **Acceptance criteria** + **three-amigos** refine/verify loop.
7. **Accept** stories (blocked until criteria verified and questions resolved).
8. **Forecast** — Monte Carlo over throughput → P50/P85/P95 working days / dates (or "how many by a date"), read through **two lenses** (see below).
9. *(estimates mode)* **Estimate points** — 1–3 per story.
10. **Export** the plan to a document.

**Answer-then-ask:** open questions are first answered from past work and the recorded codebases; only if still unresolved does the tool surface the likely **expert** (ranked from git history + ticket history) to relay to.

## Forecasting: two lenses

#NoEstimates has one currency — **story count** and **throughput** — and time only ever enters through throughput, never as a per-item estimate. The forecast is honest about a blind spot the count hides: *did we slice this epic to the right size?* So it looks at the same question two ways and compares them.

- **Inside view** (Duarte, bottom-up): the number of stories **we** sliced this epic into (`N`), run through a Monte Carlo bootstrap over the team's observed weekly throughput.
- **Outside view** (reference class — Kahneman/Flyvbjerg, expressed the Duarte/Magennis way): ignore our slicing and ask how many stories **comparable completed epics** actually turned out to need. Each Monte Carlo trial **bootstraps a real story count** from that reference class *and* resamples throughput — so it carries both "how big is this really" and "how fast do we deliver" uncertainty.

Both lenses use the *same* throughput engine; only the story count differs. When they **agree**, that's confidence. When they **diverge** past a threshold (default **2×** on P85), the tool doesn't average them or pick one — it **surfaces the gap to a human**: *comparable epics needed ~M stories, you sliced N — likely under-sliced or missing scope.*

```mermaid
flowchart TD
    subgraph IN["Inside view — our slices"]
        S["Stories we sliced<br/>for THIS epic"] --> N["Story count N"]
    end
    subgraph OUT["Outside view — reference class"]
        RC["Comparable completed epics<br/>from history"] --> RM["Their real story counts<br/>(e.g. 16–30, median 20)"]
    end
    TP[("Throughput history<br/>resolved stories / week")]

    N --> MC1["Monte Carlo<br/>over throughput"]
    RM --> MC2["Monte Carlo<br/>bootstrap scope × throughput"]
    TP --> MC1
    TP --> MC2

    MC1 --> FI["Inside forecast<br/>P50 / P85 / P95"]
    MC2 --> FO["Outside forecast<br/>P50 / P85 / P95"]

    FI --> DIV{"Diverge<br/>≥ 2× on P85?"}
    FO --> DIV
    DIV -- "agree" --> OK["Higher confidence<br/>in the range"]
    DIV -- "disagree" --> FLAG["Surface to human:<br/>likely under-sliced /<br/>missed scope"]
```

The reference class is built from the same source as everything else — live Jira via Rovo, or the downloaded backlog export — behind `IReferenceClassProvider`, so no extra data feed is needed. The outside view is **additive**: with no comparable epics available, the forecast is exactly the inside view as before.

> **Data note.** #NoEstimates measures scope in *stories*, not durations — so the reference class compares **story counts**, never epic calendar spans (which, on real backlogs, are dominated by idle time and say little about size).

## Solution layout

| Project | Role |
| --- | --- |
| `NoEstimates.Core` | All logic — ticketing, Rovo client, persistence, workflow engine, planning, experts, forecasting, export. Fully unit-tested. |
| `NoEstimates.Mcp` | MCP **server** adapter (stdio): tools + prompts + DI composition. |
| `NoEstimates.Cli` | Thin CLI (`noestimates`) over the same Core. |
| `tests/*` | xUnit suites (247 tests), plus an opt-in live-Rovo integration suite. |

Every external dependency (Rovo, git, filesystem, clock, RNG) sits behind an interface, so the Core is testable without I/O and the ticketing backend is **pluggable** (`IIssueTracker` / `IPastWorkProvider` / `IReferenceClassProvider` — live Jira/Rovo and a downloaded Excel backlog today; Azure DevOps / GitHub Issues later, no Core changes).

## Build & test

Requires the .NET SDK (pinned via `global.json`; targets **net8.0**).

```bash
dotnet build NoEstimates.sln
dotnet test NoEstimates.sln
```

## Configuration

Set via environment variables (the MCP server and CLI read the same ones):

| Variable | Default | Purpose |
| --- | --- | --- |
| `NOESTIMATES_STATE_ROOT` | `./.noestimates` | Where resumable state is written. |
| `NOESTIMATES_TICKET_SOURCE` | `rovo` | `rovo` (live) or `excel` (downloaded backlog). Inferred as `excel` if `NOESTIMATES_BACKLOG_FILE` is set. |
| `NOESTIMATES_BACKLOG_FILE` | — | Path to a Jira backlog export (`.xlsx`) used in `excel` mode. No Atlassian token needed. |
| `ROVO_ENDPOINT` | `https://mcp.atlassian.com/v1/mcp` | Rovo MCP endpoint. |
| `ROVO_AUTH_MODE` | `api_token` | `api_token` or `oauth`. |
| `ROVO_TRANSPORT` | `http` | `http` (direct) or `mcp-remote` (Node proxy; required for OAuth). |
| `ROVO_CLOUD_ID` | — | Atlassian cloud id to scope reads to. |
| `ATLASSIAN_API_TOKEN` | — | Bearer token (api_token mode). Never logged or persisted to state. |
| `ATLASSIAN_USER_EMAIL` | — | Optional, for some endpoints. |

Secrets are never logged (redacted in errors), sent over HTTPS only, and stored at rest via `ISecretStore` (Windows DPAPI; file fallback). Tokens are never written to the state folder. Connectivity to Rovo is **lazy** — the server starts without a token; only Jira-reading tools require one.

### Use from a host agent (e.g. Claude Code)

```jsonc
{
  "mcpServers": {
    "no-estimates": {
      "command": "dotnet",
      "args": ["run", "--project", "src/NoEstimates.Mcp/NoEstimates.Mcp.csproj"],
      "env": {
        "NOESTIMATES_STATE_ROOT": "${workspaceFolder}/.noestimates",
        "ROVO_AUTH_MODE": "api_token",
        "ROVO_CLOUD_ID": "<atlassian-cloud-id>",
        "ATLASSIAN_API_TOKEN": "<token>"
      }
    }
  }
}
```

To drive the server from a downloaded backlog instead of Rovo, drop the Atlassian/Rovo `env` entries and set `"NOESTIMATES_BACKLOG_FILE": "<path-to-export.xlsx>"` (this implies `excel` mode); the same tools then read from the file.

Start the workflow with the `noestimates_workflow_guide` prompt, then call `noestimates_begin`.

### CLI

The CLI handles the non-LLM steps; story slicing and three-amigos refinement are driven by a host agent.

```bash
noestimates begin PROJ-123 [--estimates] [--backlog backlog.xlsx]
noestimates status PROJ-123
noestimates resume PROJ-123
noestimates list
noestimates forecast PROJ-123 [--mode when|howmany] [--target 2026-09-01]
noestimates export PROJ-123 --format md|txt|docx|xlsx [--out path]
```

Pass `--backlog <file.xlsx>` to read the epic, its child stories, and similar past work from a
**downloaded Jira backlog export** instead of a live Rovo connection — no Atlassian token required.
Export the backlog from Jira (Issues → Export → Excel CSV/“all fields”) including at least the
**Key**, **Summary**, **Status**, **Created**, and **Resolved** columns; **Labels**, **Component/s**,
**Issue Type**, **Assignee**, and **Parent**/**Epic Link** improve similarity, cycle time, and child
discovery. Repeated columns and the common Jira date formats are handled automatically.

## On-disk state

```
<StateRoot>/epics/PROJ-123/
  epic.json   canonical state (source of truth, schemaVersion)
  epic.md     regenerated human mirror
  phase.json  {phase, nextAction, updatedAt} for fast resume/list
  .lock       advisory lock (reclaimed if stale)
  exports/    generated documents
<StateRoot>/index.json   rebuildable epic list
```

All writes are atomic (temp file + move) and idempotent, so a crash never corrupts state and any step can be resumed.

## MCP tool surface

Lifecycle: `noestimates_begin`, `noestimates_status`, `noestimates_resume`, `noestimates_list`.
Planning: `noestimates_assess_complexity`, `noestimates_find_similar_work`, `noestimates_record_repos`, `noestimates_propose_stories`, `noestimates_set_acceptance_criteria`, `noestimates_verify_criterion`, `noestimates_refine_story`, `noestimates_record_open_question`, `noestimates_recommend_answer`, `noestimates_accept_story`.
Forecast: `noestimates_forecast`, `noestimates_estimate_points`, `noestimates_forecast_explain`.
Export: `noestimates_export`.
Prompts: `noestimates_workflow_guide`, `noestimates_slicing_rubric`, `noestimates_three_amigos`, `noestimates_answer_then_ask`, `noestimates_forecast_explainer`.

## Live Rovo integration tests (opt-in)

The integration suite no-ops unless configured:

```bash
NOESTIMATES_IT=1 ATLASSIAN_API_TOKEN=<token> ROVO_CLOUD_ID=<id> NOESTIMATES_IT_ISSUE=PROJ-123 \
  dotnet test tests/NoEstimates.Integration.Tests
```
