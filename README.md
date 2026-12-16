# sashimi

![sashimi CLI](docs/images/cli.png)

## The problem

Sprint commitments get built on a number nobody actually trusts: a story-point estimate for work that
hasn't really been scoped yet, on an epic too vague to size honestly. Teams don't miss dates because
they're bad at estimating — they miss because the **unit is wrong** (a point is a consensus guess from
planning poker, not a measurement; it drifts sprint to sprint, doesn't compare across teams, and still
has to be converted back to a date through velocity) and the **input is wrong** (a vague epic gets each
of its pieces guessed at before anyone has actually cut it into real, shippable pieces). By the time that
shows up, it's a blown sprint, not a cheap early signal.

## The pitch

Sashimi replaces the guess with two things forecasting tools rarely combine. First, it forces every epic
into thin, **vertical slices** — each story a complete thread through the system, not a partial layer —
so "how big is this" stops being a judgment call on a paragraph of prose. Second, it forecasts delivery
from **actual historical flow**, cross-checked two ways at once: how many stories *you* cut this epic
into, versus how many stories *comparable, already-completed epics* actually needed. Most tools do one or
the other. When Sashimi's two views disagree by 2× or more, that's not averaged away — it's the earliest,
cheapest signal that the epic is under-scoped, surfaced **before** a sprint commitment is built on top of
it, not after the sprint blows through the estimate.

> **No hours, ever.** Forecasts are empirically measured probability ranges (P50/P85/P95), not guesses. An
> opt-in `--estimates` mode assigns a small **1–3 points** per story for orgs not ready to drop estimates
> — still never hours.

> The forecasting approach draws on the **#NoEstimates** body of work initiated by **Woody Zuill**, **Vasco Duarte**, and **Neil Killick** — who connected over Twitter in October 2012 and grew it into a movement — measure flow, don't estimate it.

It runs as an **MCP server** driven by a host coding agent (Claude Code / GitHub Copilot / any MCP client) and as a thin **CLI** over the same core. It reads tickets from one of two sources: **read-only** through the secure **Atlassian Rovo MCP server**, or from a **downloaded Jira backlog export** (`.csv` or `.xlsx`) when you have no token or no Rovo access. In v1 it does **not** write to Jira — it **exports** the finished plan to Markdown / plain text / Word / Excel.

## Authoring & refinement (the `refine` tool)

The pipeline below slices an epic that **already has enough scope**. Getting there — turning a bare
*"refine epic X"* into a well-scoped epic — is the job of the conversational **`refine`** tool, the
authoring front-stage. It exists to clear the very [thin-context gate](#human-intervention) the slicer
enforces (*"won't slice a bare title — get scope first"*): the host agent interviews the user, and
`refine` records the answers, grounds them in the existing backlog, and judges when there is enough to
slice.

**Entry points** (the host maps your phrasing to one `refine` call):

| You say | kind | source | ends at |
| --- | --- | --- | --- |
| `refine epic <name>` | epic | brand-new → `DRAFT-1` key | the slicing + forecast pipeline |
| `refine epic <JIRA-KEY>` | epic | fetched via Rovo / backlog | the slicing + forecast pipeline |
| `refine story <name \| JIRA-KEY>` | story | new or fetched | a finalized user story (**no** forecast) |

**One action-dispatched tool**, `refine(action, …)`:
- `start` — begin (or resume) a session from a name or key; returns the draft, initial backlog
  suggestions, gaps, and readiness.
- `suggest` — **backlog-grounded ideas**: what *similar resolved work* actually needed, offered as
  scope/criteria to accept, edit, or reject (answer-then-suggest, so scope stays grounded in reality). For
  a **story** with a known parent epic (auto-detected from the tracker's Parent/Epic Link field, or
  supplied via `apply(parentKey:…)`), this checks that epic's own already-completed sibling stories
  first — a stronger signal than a textual match from anywhere else in the backlog — and only falls back
  to the whole backlog when no sibling exists yet.
- `apply` — record the user's interview answers into the draft and re-judge readiness.
- `finalize` — an **epic** (once it clears the thin-context gate) is materialized into an enriched
  ticket and handed to the pipeline at `IssueFetched` — the host then continues with the normal
  `sashimi_*` tools. A **story** is completed as a well-formed INVEST story; there is no forecast for
  a single story. With `estimatesMode:true`, the story gets a 1–3 point estimate: a matching sibling's own
  cycle time is used directly when one was found, otherwise the median across whatever backlog history
  exists (or no points, if none does).

Start the flow with the `refine_guide` prompt. Sessions are durable under `<StateRoot>/refine/` and
resumable with `refine(action:'status', key)`. Finalized items are appended to a **local, owned**
`authored-backlog.csv` (never the source export), which is then folded into future suggestions so
authored work compounds.

## How it works

The host agent's LLM does the reasoning (and any codebase search); `sashimi` provides MCP **tools**, **prompts**, and **resumable on-disk state**. A planning run moves through these phases (each tool returns the current phase and the next action so the agent self-drives):

```mermaid
flowchart TD
    A[Created] --> B[IssueFetched]
    B --> C[ComplexityAssessed]
    C --> D[SimilarWorkGathered]
    D --> E["ReposRecorded<br/>(optional)"]
    E --> F[StoriesProposed]
    D -. "repos not known yet" .-> F
    F --> G[AcceptanceCriteriaDrafted]
    G --> H{"InThreeAmigosReview"}
    H -- "refine / add criteria" --> F
    H -- "criteria verified &<br/>questions resolved" --> I[StoriesAccepted]
    I --> J[Forecasted]
    J --> K["PointsEstimated<br/>(estimates mode only)"]
    K --> L["Exported<br/>(optional)"]
    L --> M[Completed]

    classDef optional stroke-dasharray: 4 3;
    class E,K,L optional;
```

1. **Begin** — fetch & snapshot the ticket via Rovo.
2. **Assess complexity** — *simple* (host LLM general knowledge) vs *needs_research* (past work + codebase).
3. **Find similar work** — live JQL via Rovo → resolved tickets with cycle times + candidate experts.
4. **Record repos** *(optional)* — so the agent can search code and identify experts from git history. Not known yet? Slicing may proceed without it; the tool records a non-blocking open question so repos get asked for again later instead of being assumed absent.
5. **Propose stories** — **thin vertical slices**: each a single customer-facing capability across whatever layers it needs (REST + shell + UI, not a technical layer on its own), ≤1–3 days, ordered by value. Each gets a size flag and split suggestions from a cycle-time heuristic.
6. **Acceptance criteria** + **three-amigos** refine/verify loop.
7. **Accept** stories (blocked until criteria verified and questions resolved).
8. **Forecast (optional, off by default)** — slicing is the product; the agent asks "do you also want me to forecast this?" and only forecasts on a yes. Turn it on for good with `sashimi config set FORECASTING on` (the dashboard shows the current setting). Check recent-window throughput (enough data? new team? bursty?), reconcile the inside + outside scope views into a **single** Monte Carlo → P50/P85/P95 working days / dates (or "how many by a date"), and derive the **sprint cut-line** (see below).
9. *(estimates mode)* **Estimate points** — 1–3 per story.
10. **Export** the plan to a document.

**Answer-then-ask:** open questions are first answered from past work and the recorded codebases; only if still unresolved does the tool surface the likely **expert** (ranked from git history + ticket history) to relay to.

## Human intervention

The tool is **not autonomous** — the host LLM does the reasoning, but it is instructed (via the workflow prompts) to hand control back to a human at defined checkpoints rather than guess. The intervention points, in order:

| # | When | What the tool does | What the human decides |
| --- | --- | --- | --- |
| 1 | **Repo intake** (before slicing) | The agent must **ask which repository/repositories** this epic touches before `record_repos`. It does not guess. Not a hard gate — the user may not know yet, so slicing may proceed without it; when it does, a non-blocking open question is recorded so repos get asked for again later instead of silently assumed absent. | Which repos to search, now or later. Say *"use the same repo(s) for every epic"* once and it stops re-asking and reuses them. |
| 2 | **Thin-context gate** (before slicing) | `TicketContextHeuristics` flags an epic as **poor-context** (no/short description, no labels or components). The next-action guidance then tells the agent to **stop and raise open questions** instead of slicing a bare title. | Supply the missing scope by answering the open questions. |
| 3 | **Open questions** (during refinement) | Unanswered questions are first **answered from data** (past work + recorded codebases). If still unresolved, the tool **surfaces the likely expert** (git + ticket history) to relay to. | Answer the relayed question, or confirm the data-derived answer. |
| 4 | **Story flags** (after slicing) | Each story carries a **size flag** (`too_big` / `unknown`), a **layer-only** shape flag (horizontal slice, not vertical), and a **grounding** marker (which slices are guesses vs grounded in the ticket/past work). The agent is told to **ask the human** before acting on a flag. | Which flagged stories to split or refine — or, if a flag is fine as-is, say so once: `sashimi_acknowledge_story` records that so the same nudge stops repeating every turn. |
| 5 | **Three-amigos refinement** (offered, not forced) | Once the plan is produced (forecast + export done), the agent **lists the stories that still need attention and asks** whether to run a three-amigos pass. If yes, it walks them **one story at a time**, pausing between stories. Three-amigos = developer + PO + tester/QA **perspectives the one agent adopts** — not three separate agents. | Whether to refine now, and story-by-story: intent, criteria, and answers to gaps. |
| 6 | **Accept gate** | `accept_story` **blocks** on missing/unverified acceptance criteria or unresolved open questions (override with `force=true`, which asks **you** to confirm; a client that cannot ask refuses it). A refined story must be **re-accepted**. | Verify criteria / resolve questions, or explicitly force-accept. |
| 7 | **Forecast divergence** | When the inside view (stories you sliced, `N`) and the outside reference class (`M`) **diverge ≥2×**, the forecast **widens the range and flags a human** — *"I sliced N, comparable epics needed ~M"* — rather than silently picking one. | Whether scope is under-sliced / missing, and how to react. |
| 8 | **Data-sufficiency verdict** | Throughput is graded *Sufficient* / *NewTeamSparse* / *Insufficient*; **bursty** history (many idle weeks) can make the safe sprint commitment **zero**, and the tool says so plainly. | Whether a sprint commitment is safe, or to plan at the release horizon instead. |

## Forecasting: data gate → one reconciled forecast → sprint cut-line

Sashimi has one currency — **story count** and **throughput** — and time only ever enters through throughput, never as a per-item estimate. The forecast runs in three moves.

**1. Check the data first.** Before forecasting anything, it measures the team's throughput from a recent trailing window (last **3–6 months**) and states how much history there is, right in the plan. Thin history (≈1 month) is flagged as a **new team** and uses whatever is available as the current rate rather than fabricating a window. Idle weeks are kept, so a **bursty** flow — many zero-resolution weeks — is surfaced: that is the signal that the average lies and a sprint commitment is unsafe. The verdict is one of *Sufficient*, *NewTeamSparse*, or *Insufficient*, plus a staleness note when the newest data is old.

Because a Monte Carlo is only as trustworthy as the sample it resamples, the forecast targets **≥10 resolved items** in the window. Below that, it doesn't fake precision: the delivery forecast's **upper tail (P85/P95) is widened** — by a factor that grows as the sample shrinks (up to ~2× at near-zero data) — pushing the safe dates **later, never earlier**, and the run is marked low-confidence. A thin sample therefore produces an honestly wider range, not a confident-looking wrong one.

**2. Two lenses, one reconciled forecast.** The forecast is honest about a blind spot the count hides: *did we slice this epic to the right size?* So it looks at scope two ways —

- **Inside view** (Duarte, bottom-up): the number of stories **we** sliced this epic into (`N`).
- **Outside view** (reference class — Kahneman/Flyvbjerg, expressed the Duarte/Magennis way): how many stories **comparable completed epics** actually turned out to need (median `M`).

— and **reconciles them into a single Monte Carlo**, not two forecasts and a divergence report. Each trial draws a plausible remaining-story count **centred on `N` but spread by the reference class**, then resamples recent weekly throughput. When the two lenses **agree**, the range is tight; when they **diverge** past a threshold (default **2×**), the forecast **pulls the centre toward the reference class, widens the range, and flags a human** — *comparable epics needed ~M, you sliced N — likely under-sliced or missing scope* — rather than averaging or silently picking one.

**3. The sprint cut-line.** Throughput tells you where a sprint likely cuts off — how many of the sliced stories fit one sprint, as a safe (**P85**) / likely (**P50**) / stretch commitment. On bursty history the safe commitment can be **zero**; the tool says so plainly and points you at the release horizon instead of promising a sprint.

```mermaid
flowchart TD
    W[("Recent-window throughput<br/>last 3–6 mo · idle weeks kept")]
    W --> DQ{"Enough data?<br/>new team? bursty?"}
    DQ --> GATE["Data-sufficiency verdict<br/>surfaced in the plan"]

    subgraph SCOPE["Scope — two lenses"]
        N["Inside: stories we sliced (N)"]
        M["Outside: comparable epics'<br/>real counts (median M)"]
    end
    N --> REC["Reconcile scope<br/>centre on N, widen by M"]
    M --> REC
    REC --> DIV{"Diverge ≥ 2×?"}
    DIV -- "agree" --> MC["Single reconciled<br/>Monte Carlo"]
    DIV -- "disagree" --> FLAG["Widen range +<br/>flag a human"]
    FLAG --> MC
    W --> MC
    MC --> F["Forecast P50/P85/P95"]
    W --> CUT["Sprint cut-line<br/>commit / likely / stretch"]
    F --> OUT["Plan: forecast + cut-line +<br/>data-sufficiency notes"]
    CUT --> OUT
```

The reference class, throughput window, and cut-line all come from the same source as everything else — live Jira via Rovo, or the downloaded backlog export — behind `IReferenceClassProvider`, so no extra data feed is needed. The outside view is **additive**: with no comparable epics available, the forecast is a clean bottom-up range. `"how many by a date"` mode keeps the plain Monte Carlo; the reconciliation applies to the headline `"when"` forecast.

> **Data note.** Sashimi measures scope in *stories*, not durations — so the reference class compares **story counts**, never epic calendar spans (which, on real backlogs, are dominated by idle time and say little about size).

## Solution layout

| Project | Role |
| --- | --- |
| `Sashimi.Core` | All logic — ticketing, Rovo client, persistence, workflow engine, planning, experts, forecasting, export. Fully unit-tested. |
| `Sashimi.Mcp` | MCP **server** adapter (stdio): tools + prompts + DI composition. |
| `Sashimi.Cli` | Thin CLI (`sashimi`) over the same Core. Packaged as a .NET global tool (`install.ps1` installs it alongside the MCP server). |
| `tests/*` | xUnit suites (256 tests), plus an opt-in live-Rovo integration suite. |

Every external dependency (Rovo, git, filesystem, clock, RNG) sits behind an interface, so the Core is testable without I/O and the ticketing backend is **pluggable** (`IIssueTracker` / `IPastWorkProvider` / `IReferenceClassProvider` — live Jira/Rovo and a downloaded Excel backlog today; Azure DevOps / GitHub Issues later, no Core changes).

## Build & test

Requires the .NET SDK (pinned via `global.json`; targets **net8.0**).

```bash
dotnet build Sashimi.sln
dotnet test Sashimi.sln
```

## Configuration

Set via environment variables (the MCP server and CLI read the same ones):

| Variable | Default | Purpose |
| --- | --- | --- |
| `SASHIMI_STATE_ROOT` | `./.sashimi` | Where resumable state is written. The **CLI** falls back further: if unset, it reads the data directory `install.ps1`/`install-lite.ps1` registered for the VS Code MCP server, so a standalone `sashimi list`/`status` (run outside VS Code) sees the same planning runs the host agent does, instead of an empty `./.sashimi` in whatever directory you happened to run it from. |
| `SASHIMI_TICKET_SOURCE` | `rovo` | `rovo` (live) or `excel` (downloaded backlog). Inferred as `excel` if `SASHIMI_BACKLOG_FILE` is set. |
| `SASHIMI_BACKLOG_FILE` | — | Path to a Jira backlog export used in `excel` mode. `.csv` is parsed as text (RFC 4180); any other extension (`.xlsx`) is read with ClosedXML. No Atlassian token needed. |
| `SASHIMI_DRAFT_PREFIX` | `DRAFT` | Key prefix for brand-new items authored via the `refine` tool (e.g. `DRAFT-1`). |
| `SASHIMI_AUTHORED_BACKLOG` | `<StateRoot>/authored-backlog.csv` | Where finalized authored items are appended. A separate, owned file — the source export is only ever read. |
| `ROVO_ENDPOINT` | `https://mcp.atlassian.com/v1/mcp` | Rovo MCP endpoint. Must be `https://` on `atlassian.com` or `atlassian.net`. |
| `ROVO_AUTH_MODE` | `api_token` | `api_token` or `oauth`. |
| `ROVO_TRANSPORT` | `http` | `http` (direct) or `mcp-remote` (Node proxy; required for OAuth). |
| `ROVO_CLOUD_ID` | — | Atlassian cloud id to scope reads to. |
| `ATLASSIAN_API_TOKEN` | — | Bearer token (api_token mode). Never logged; see below for how it's stored at rest. |
| `ATLASSIAN_USER_EMAIL` | — | Optional, for some endpoints. |

`ATLASSIAN_API_TOKEN` is held in memory only for the life of the process, and every Rovo request sends it over HTTPS only. OAuth mode delegates the token dance entirely to the external `mcp-remote` proxy. `SecretRedactor` (`Sashimi.Core.Auth`) scrubs it from logs/error text wherever that's wired in.

For *at-rest* storage (across restarts, without hand-editing `mcp.json`), use `sashimi config set/get/list/unset` (see [CLI](#cli) below) instead of pasting the token into `mcp.json`'s `env` block. `sashimi config set ATLASSIAN_API_TOKEN <token>` writes it to `<StateRoot>/secrets/`, encrypted with Windows DPAPI (current-user scope) via `Sashimi.Core.Auth.DpapiSecretStore` — never to `mcp.json`, which stays plaintext-token-free. `ServerOptions.FromEnvironment()` reads the `ATLASSIAN_API_TOKEN` env var first and falls back to this store, so both the MCP server and the standalone CLI pick it up the same way. On non-Windows, `FileSecretStore` is used instead (base64 only, not encrypted — Windows is the supported target for at-rest secrets). Connectivity to Rovo is **lazy** — the server starts without a token; only Jira-reading tools require one.

### Quick install (no git clone, no .NET SDK)

`install-lite.ps1` is a standalone installer script — download and run it on a bare Windows machine,
nothing else required:

```powershell
irm https://raw.githubusercontent.com/ravindranathw/sashimi/master/install-lite.ps1 -OutFile install-lite.ps1
./install-lite.ps1                # prompts for the backlog CSV, a data directory, and a tool directory
```

It downloads a prebuilt, **self-contained** win-x64 release (the .NET 8 runtime is bundled inside
`sashimi.exe` / `sashimi-mcp.exe`, so nothing needs to be installed first), extracts both exes, then does
everything `install.ps1` does below — registers the VS Code `mcp.json` entry and makes `sashimi` typeable
from a terminal. Safe and cheap to re-run any time a new release comes out (`-Version <tag>` to pin one,
or `-Zip <path>` to install from an already-downloaded/offline zip).

### Install from source (use from any repo)

To slice tickets from **any** repo without cloning this one or running `dotnet run`, install both the MCP
server and the CLI as .NET tools and register the server once at the VS Code user level. `install.ps1`
does the whole thing: it packs `sashimi-mcp` (the MCP server) and `sashimi` (the CLI), prompts for
three things — your **backlog CSV**, a **data directory** for the backlog + planning state, and a **tool
directory** to install into — then copies the backlog there, adds a `sashimi` server to your VS Code
**user** `mcp.json` (leaving your other servers untouched), and makes `sashimi` typeable from any
terminal. Use this path instead of the quick install above if you want to build from source (e.g. to run
unreleased changes) — it requires the .NET 8 SDK.

```powershell
git clone <repo> ; cd sashimi
./install.ps1                     # prompts for the backlog CSV, a data directory, and a tool directory
# or non-interactively:
./install.ps1 -BacklogCsv C:\exports\jira.csv -DataDir D:\sashimi-data -ToolPath D:\sashimi-data\tools
```

Both tools are installed with `dotnet tool install --tool-path <dir>` into the **directory you choose**,
not the default `%USERPROFILE%\.dotnet\tools` on `C:` (which many orgs lock down) — so pick any location
you can write to (the prompt defaults to `<DataDir>\tools`). The MCP config points at the server's **full
path**, so it does **not** need to be on `PATH` for VS Code to find it. Requires only the .NET 8 SDK.

To run `sashimi` by name from a fresh terminal, the tool directory needs to be discoverable. The
script tries adding it to your **User PATH** first; on machines where that's locked down by policy (common
on enterprise PCs, even without needing admin rights), it falls back to adding a `sashimi` function to
your PowerShell `$PROFILE` instead — a plain text-file edit, not a registry/environment change, so it
survives PATH-write restrictions. Either way it prints exactly what happened; worst case, run the CLI by
its full path.

Afterwards, restart VS Code, open any repo, switch Copilot to **Agent mode**, and ask it to slice a Jira
key (e.g. *"slice PROJ-123"*). Both installed tools are a snapshot — `install.ps1` is safe and cheap to
re-run any time the codebase updates, and it's idempotent (re-running with the same answers just updates
the tools and config in place). To switch backlogs later, prefer `sashimi switch-backlog <file>` over
re-running the whole script — see the CLI section below.

### Use from a host agent (e.g. Claude Code)

```jsonc
{
  "mcpServers": {
    "sashimi": {
      "command": "dotnet",
      "args": ["run", "--project", "src/Sashimi.Mcp/Sashimi.Mcp.csproj"],
      "env": {
        "SASHIMI_STATE_ROOT": "${workspaceFolder}/.sashimi",
        "ROVO_AUTH_MODE": "api_token",
        "ROVO_CLOUD_ID": "<atlassian-cloud-id>",
        "ATLASSIAN_API_TOKEN": "<token>"
      }
    }
  }
}
```

To drive the server from a downloaded backlog instead of Rovo, drop the Atlassian/Rovo `env` entries and set `"SASHIMI_BACKLOG_FILE": "<path-to-export.csv|xlsx>"` (this implies `excel` mode); the same tools then read from the file — `.csv` is parsed as text, `.xlsx` via ClosedXML.

> **stdout is the MCP channel.** `dotnet run` prints build/restore output (e.g. offline-NuGet `NU1900` warnings) to stdout on launch, which corrupts the JSON-RPC stream and drops the connection. For a stable server, **build once and point the config at the compiled DLL** — `dotnet build -c Release`, then `"args": ["src/Sashimi.Mcp/bin/Release/net8.0/sashimi-mcp.dll"]` — so launch does zero MSBuild work. Server logs go to stderr, which is fine.

To **author** an epic/story from scratch (or refine a bare one), start with the `refine_guide` prompt and
call `refine`. To plan an epic that already has scope, start with the `sashimi_workflow_guide` prompt
and call `sashimi_begin`. A refined epic flows straight from `refine(action:'finalize')` into that same
pipeline.

### CLI

The CLI reads and manages plans itself, and hands anything that needs judgment to Claude Code or
Copilot CLI: see [Ask and slice](#ask-and-slice). Everything below needs no LLM at all:

```bash
sashimi begin PROJ-123 [--estimates] [--backlog backlog.csv|backlog.xlsx]
sashimi status PROJ-123
sashimi resume PROJ-123
sashimi list
sashimi forecast PROJ-123 [--mode when|howmany] [--target 2026-09-01]
sashimi export PROJ-123 --format md|txt|docx|xlsx [--out path]
sashimi switch-backlog <file.csv|file.xlsx>
sashimi config list
sashimi config get <KEY>
sashimi config set <KEY> <VALUE>
sashimi config unset <KEY>
sashimi restart
```

`switch-backlog` copies the given file into the data directory `install.ps1` set up, points the
registered VS Code MCP server's `SASHIMI_BACKLOG_FILE` at it, and restarts the server process — the
same effect as re-running `install.ps1`, without repacking or reinstalling anything. `restart` just bounces
the running server process (e.g. after editing `mcp.json` by hand) without touching the backlog.

`config` edits the same registered server's environment directly — any of `SASHIMI_STATE_ROOT`,
`SASHIMI_TICKET_SOURCE`, `SASHIMI_BACKLOG_FILE`, `SASHIMI_DRAFT_PREFIX`, `SASHIMI_AUTHORED_BACKLOG`,
`ROVO_AUTH_MODE`, `ROVO_TRANSPORT`, `ROVO_ENDPOINT`, `ROVO_CLOUD_ID`, `ATLASSIAN_API_TOKEN`, or
`ATLASSIAN_USER_EMAIL` — then restarts the server so the change takes effect. `ATLASSIAN_API_TOKEN` is
treated specially: `config set`/`unset` route it through the at-rest secret store described above instead
of `mcp.json`, and `config get`/`list` only ever report whether it's `(set)`, never the value itself.

Installed via `install.ps1` (see above), `sashimi` prints a banner on startup in interactive terminals
(suppressed automatically when output is redirected/piped, so it won't pollute scripted output).

Run `sashimi` with **no arguments** in a real terminal and it drops into an interactive REPL — keep
typing commands (`status PROJ-123`, `switch-backlog file.csv`, `restart`, …) without relaunching the
process for each one. Type `exit` or `quit` to leave, or Ctrl+C. Scripts are unaffected: `sashimi
status PROJ-123` (with an explicit command) or any redirected/piped invocation still runs one-shot and
exits with a status code, exactly as before.

Pass `--backlog <file.csv|file.xlsx>` to read the epic, its child stories, and similar past work from a
**downloaded Jira backlog export** instead of a live Rovo connection — no Atlassian token required. A
`.csv` file is parsed as text (RFC 4180); any other extension (`.xlsx`) is read with ClosedXML.
Export the backlog from Jira (Issues → Export → Excel CSV/“all fields”) including at least the
**Key**, **Summary**, **Status**, **Created**, and **Resolved** columns; **Labels**, **Component/s**,
**Issue Type**, **Assignee**, and **Parent**/**Epic Link** improve similarity, cycle time, and child
discovery — the last of these also lets `refine story` find a story's already-completed siblings under
the same epic for a tighter estimate. Repeated columns and the common Jira date formats are handled
automatically.

### Ask and slice

These use the Claude Code or GitHub Copilot CLI you already have installed and signed in to, so usage
counts against that plan rather than an API key.

```bash
sashimi                                   # prompt: type a command, or just ask
sashimi ask "which stories are still too big?"
sashimi agent copilot                     # who answers (claude is the default)
sashimi persona plain                     # turn off the samurai master voice (on by default)
sashimi slice PROJ-123 --repo D:\code\app --doc spec.docx --url https://… --note "mobile only"
sashimi dashboard                         # epics, stories, open questions (no agent)
sashimi health                            # MCP server, ticket source, Jira, agent CLIs (no agent)
sashimi pull PROJ --months 6 --use        # download a backlog from Jira and switch to it
```

At the `sashimi>` prompt, a line that is not a command is a question, and follow-ups keep the context
until `/new`. You can ask about your plans or about sashimi itself ("teach me how to use you", "how do
you estimate?"). Commands may be written with a leading slash (`/dashboard`, `/health`).

**Questions are read-only.** The agent is started with its built-in tools off, against a sashimi MCP
server running with `SASHIMI_READ_ONLY=1`, which offers only the reading tools. It cannot slice, accept
or forecast.

**`slice` opens the agent interactively** in your terminal, with the full sashimi server and the sources
you named, so its questions and approval prompts reach you. `--repo`, `--doc`, `--url` and `--note` can
each be repeated. Word documents are converted to text. Pages behind a login are not fetched for you.

**Sashimi speaks as a samurai master** in chat and while you slice with it. It is a way of talking only:
stories, criteria and questions saved in a plan are written in plain English.

**What an agent gets.** `slice` gives Claude only reading, web fetch and questions (no shell, no file
editing), and denies Copilot shell and writing. Agents never receive `ATLASSIAN_API_TOKEN` from your
environment: store it with `config set ATLASSIAN_API_TOKEN` (you are prompted, and typing is hidden).

**`pull` needs a live Jira connection** (`ATLASSIAN_API_TOKEN`, or OAuth), even if you normally work from
a backlog file. It writes a new CSV beside the data folder and changes nothing in Jira.

If `ANTHROPIC_API_KEY` or `ANTHROPIC_AUTH_TOKEN` is set, sashimi hides it from Claude Code so that your
subscription is used; set `SASHIMI_ALLOW_API_KEY=1` to keep it.

## On-disk state

```
<StateRoot>/epics/PROJ-123/
  epic.json   canonical state (source of truth, schemaVersion)
  epic.md     regenerated human mirror
  phase.json  {phase, nextAction, updatedAt} for fast resume/list
  .lock       advisory lock (reclaimed if stale)
  exports/    generated documents
<StateRoot>/index.json              rebuildable epic list
<StateRoot>/refine/DRAFT-1/         refinement sessions (session.json + session.md; interview scratch space)
<StateRoot>/stories/PROJ-456/
  story.json  canonical finalized story (source of truth)
  story.md    regenerated human mirror
  phase.json  {status, updatedAt} for fast resume/list
<StateRoot>/authored-backlog.csv    finalized authored items (owned; source export is never written)
```

All writes are atomic (temp file + move) and idempotent, so a crash never corrupts state and any step can be resumed.

## MCP tool surface

Authoring: `refine` (action-dispatched: `start` / `suggest` / `apply` / `finalize` / `status`).
Lifecycle: `sashimi_begin`, `sashimi_status`, `sashimi_resume`, `sashimi_list`.
Planning: `sashimi_assess_complexity`, `sashimi_find_similar_work`, `sashimi_record_repos`, `sashimi_propose_stories`, `sashimi_set_acceptance_criteria`, `sashimi_verify_criterion`, `sashimi_refine_story`, `sashimi_record_open_question`, `sashimi_recommend_answer`, `sashimi_accept_story`, `sashimi_acknowledge_story`.
Forecast: `sashimi_forecast`, `sashimi_estimate_points`, `sashimi_forecast_explain`.
Export: `sashimi_export`.
Prompts: `refine_guide`, `sashimi_workflow_guide`, `sashimi_slicing_rubric`, `sashimi_three_amigos`, `sashimi_answer_then_ask`, `sashimi_forecast_explainer`.

## VSCODE mcp.json

```jsonc
{
  "mcpServers": {
    "sashimi": {
      "command": "dotnet",
      "args": ["run", "--project", "src/Sashimi.Mcp/Sashimi.Mcp.csproj"],
      "env": {
        "SASHIMI_STATE_ROOT": "${workspaceFolder}/.sashimi",
        "ROVO_AUTH_MODE": "api_token",
        "ROVO_CLOUD_ID": "<atlassian-cloud-id>",
        "ATLASSIAN_API_TOKEN": "<token>"
      }
    }
  }
}
```
![sashimi CLI](docs/images/vscode.png)
## Live Rovo integration tests (opt-in)

The integration suite no-ops unless configured:

```bash
SASHIMI_IT=1 ATLASSIAN_API_TOKEN=<token> ROVO_CLOUD_ID=<id> SASHIMI_IT_ISSUE=PROJ-123 \
  dotnet test tests/Sashimi.Integration.Tests
```

## Credits

Sashimi builds on **#NoEstimates**, started by **Woody Zuill**, **Vasco Duarte** and **Neil Killick**:
measure flow instead of estimating it. They have not reviewed or endorsed this project.

## Creator

My Master, **Ravindranath Wickramanayake**, created Sashimi.

## License

[MIT](LICENSE) — use it, fork it, ship it; just keep the copyright notice.
