@AGENTS.md

`AGENTS.md` holds this repository's standing rules; the import above expands it at launch, so
everything it says applies here. Claude-specific notes follow.

# Backlog — Claude Code instructions

Backlog is a local-first, AI-first work management product: desktop, mobile, and IDE
channels plus a thin cloud sync service. Solution: `Backlog.slnx`. Product code under
`src/` (including development-time hosts under `src/Harness/`), tests under `tests/`.

## Delivery gate

**Before the first `Edit` or `Write` to any file under `src/` or `tests/`, invoke the
matching flow:**

| Change | Flow |
| --- | --- |
| Code, and tooling, CI, scripting, documentation outside `.devbook/`, housekeeping; a dependency, package or framework move; creating, governing or scaffolding a repository | `delivery:flow-code` |
| A devbook chapter, decision record or debt record under `.devbook/` | `delivery:flow-spec` |

Changes under `plugins/`, `tools/`, `build/`, `.github/` and `.claude/` are the first
row's tooling, CI and scripting, so they route through `delivery:flow-code` as well.

Reading, searching, and exploring are always allowed first — the gate is on the first
write, not the first action, so orienting yourself does not consume it.

Apply the gate literally:

- **Size is not a criterion.** A one-control UI tweak and a multi-service feature route
  the same way.
- **A missing specification is not an exemption.** Ad-hoc requests with no story,
  acceptance criteria, or approved design still route through `flow-code`; its Scope
  Discovery stage derives the missing scope.
- **Unmet preconditions are not an exemption.** If the flow's stated inputs are absent,
  invoke it anyway and derive them inside it.
- Never proceed straight from exploration to implementation.

**Standing authorization.** The repository owner authorizes running any `flow-*` skill
and the agents it hands stages to for work that hits this gate, without per-session
confirmation. A session-level instruction restricting agent spawning does not exempt code
changes from the gate — treat this paragraph as the request.

Routing (which category maps to which flow) comes from the `delivery` plugin's
`SessionStart` context. If that context is not present in your session, treat this file as
the source of the gate and `.agents/rules/context-loading.md` as the detail.

This repository ships no repo-native `flow-*` skill; every flow comes from the `delivery`
plugin. It, `delivery-schedule` and `devbook` are installed at user scope from the
`jsdotnet-devbook` marketplace `.claude/settings.json` declares; their hooks pick the repository
up from its `.devbook/` markers, so the project-scope `enabledPlugins` list does not name them.
That list holds only the agent skills org ADR 0013 installs for every session: the Aspire skills
`aspire agent init --skills aspire` wrote (CLI first, its MCP not configured by it) and the
`dotnet/skills` plugins. `.github/copilot/settings.json` carries the same list for Copilot.
`.devbook/config.json` holds the bindings, phase maps, and policy the flows read, and
`.devbook/factory.json` the lanes a run walks: steered by Backlog through
`backlog-herdr:sequencer` while the repository's project manager is checked in, else locally with
every gate asked in the session (local ADR 0081 §8).

This repository ships three plugins of its own, installed on demand rather than auto-enabled, from
the `jsdotnet-backlog` marketplace `.claude-plugin/marketplace.json` lists:

| Plugin | Holds | Install in |
| --- | --- | --- |
| `plugins/backlog-tools` | the twelve skills and the telemetry hook every host runs | Claude Desktop and herdr |
| `plugins/backlog-desktop` | `execute-plan`, `dispatch-sessions`, the scheduled-run report hooks and the plan-progress band and pane | Claude Desktop, beside `backlog-tools` |
| `plugins/backlog-herdr` | the Backlog herdr layout, its `backlog-area`, `backlog-queue` and `backlog-usage` mods, the `start-claude.ps1` resume launcher and `mods.lock.json`, `orchestrator`, the herdr dispatcher, `project-manager`, one per repository, `execute-plan`, which runs a plan through child sessions of its herdr tab, `sequencer`, a `delivery.sequencer@1` provider that relays to Backlog, `pr-walkthrough`, which walks the person through a pull request before they review it, and `pr-review`, which drafts the remarks of a review for the person to decide | herdr, beside `backlog-tools` |

Each README says what it holds. None of their twenty skills, nor their hooks, changes the
paragraph above; the plan-progress band and pane (`plugins/backlog-desktop/hooks/register.tsx`)
only read the calls an `execute-plan` run makes. `import-plan` and `import-inbox` are user-invoked
(`disable-model-invocation: true`) and one-shot: each writes an import file for the Backlog
app, so neither is a flow and neither goes through the gate. `run-plan-item` is
model-invoked when a plan item is pasted in, but it runs the item's instructions *through*
the gate — the matching flow — rather than adding an execution path beside it.
`execute-plan` is user-invoked and changes nothing itself: it hands each prompt
entry of a plan to a nested session — or, where the host refuses to start one, a
background sub-agent that parks at the gate — that runs it through `run-plan-item`, so every entry
still passes the gate and its own Personal Validation, moved onto a draft pull request: a run is
always unattended. `backlog-herdr`'s `execute-plan` is the same for herdr: each entry session is a
child of the plan's herdr tab (`hc run --bg`), briefed from the same shared assets.
`final-check` is user-invoked: run once a plan has landed, it reviews what each entry
implemented against the session's specification and runs the build and tests, and that review
changes nothing; the gaps the person then accepts are fixed in that session through the gate, so
it is no flow and adds no path beside it.
`catch-up` is model- or user-invoked in a session that has already produced work: it brings the
branch level with its base, then re-checks that session's artifacts, import plans, branch and pull
requests against what landed and republishes a stale artifact or plan view to its same link. It is
no flow: a merge conflict it resolves is part of updating the branch, and any other repository
change it makes runs through the gate.
`close-merged` is model-invoked when asked to close the merged items; it only moves the entries
whose pull request merged into the default branch or a `plan/` branch to Done, so it is no flow.
`handle-remarks` is model-invoked when asked to handle or answer the Devbook remarks; it answers
each note in the app's store — a default-branch note by a reply through `devbook_post_note` and
`devbook_resolve_note`, any other in the session report and closed with `resolve_annotation` —
writes no `annotation` fence and commits nothing: a chapter fix an answer needs goes through the
gate.
`dispatch-sessions` is started by the person alone (model-invocable only so `/loop` can run it)
and changes no file: started once as
`/loop /backlog-desktop:dispatch-sessions` in a pinned Claude Desktop session, it turns each
session request the app queues into a new session whose whole prompt is the app's fixed
`run-plan-item` or `execute-plan` brief, so that session meets the gate like a pasted entry (local
ADR 0038). It also hands each answer the app accepted for a waiting session back to that session
as a message (local ADR 0041), which runs nothing new. With the queue empty it starts a fixer session, on a fixed
brief from the repository, number and head commit alone, for each bot-opened pull request whose
checks failed and that no session watches (local ADR 0038 §6); the fixer meets the gate itself. It is no flow and adds no execution path
beside the gate.
`orchestrator` (`backlog-herdr`) is the same dispatcher for herdr, started as
`/loop /backlog-herdr:orchestrator` in a pinned herdr tab: each session it starts is a herdr tab in
its own worktree whose whole prompt is the same fixed brief, a plan brief mapped to
`/backlog-herdr:execute-plan` with its tag and landing kept, so it too is no flow and adds no path beside the gate.
`project-manager` (`backlog-herdr`) is started by the person once per repository, as
`/loop /backlog-herdr:project-manager` in a pinned herdr tab (local ADR 0080 §2), and changes no
repository file and queues nothing: it answers its own sessions' waiting questions through Backlog,
approves a step's gate Backlog holds for it only inside work the person queued and when every check
passes, judged in a fresh context, after which that pull request leaves draft and
`.github/workflows/auto-merge.yml` may merge it without the person, and passes every other gate to
the person (local ADR 0080 §3),
steers a stuck session of its repository with a message that never answers a gate or changes its
brief, follows up a blocked run with a proposal to the person, reviews its repository's open pull
requests read only, with a verdict note on the entry and a proposed merge order, moves merged
entries to Done and releases the worktree, tab and labelled Docker resources of its repository's
finished sessions, so it is no flow and adds no path beside the gate.
`sequencer` (`backlog-herdr`) is invoked by delivery's flow-runner, once per operation, where a
repository binds it as its `delivery.sequencer` provider; it relays the operation to Backlog and
returns the answer, writes nothing and is no flow: it answers inside a flow already past the gate.
`pr-walkthrough` (`backlog-herdr`) is user-invoked and changes no repository: it reads a pull
request as the repository's GitHub account, posts nothing, never checks out the branch, and keeps
its walkthrough and the person's remarks under the herdr app home, so it is no flow.
`pr-review` (`backlog-herdr`) is user-invoked and changes no repository: it reads a pull request the
same way, drafts its remarks beside the person's under the herdr app home and posts nothing, so it
is no flow.
`tend-brain` is model- or user-invoked and changes only the Brain folder it runs in, outside every
repository, by the rules that folder carries, plus the Backlog `task` and `plan` entries it files for the
follow-ups the person routes there or the app's inbox holds, and the app inbox items it archives
once their Brain copy exists — so it is no flow and never meets the gate.
`weekly-cost-analysis` is model-invoked and changes nothing: it reads the `backlog` server's
`list_run_usage` and ends on a report of what the window's runs cost, so it is no flow.
`weekly-review` is model- or user-invoked and changes nothing: it reads the Inbox, the Brain and
the backlog over the `backlog` server and ends on the GTD weekly review checklist (local ADR 0054
§8) — each line an entry or note and the action to take — so it is no flow.
`track-goals` is model- or user-invoked, once or under `/loop`, and changes no file: it writes
only goal attachments through the `backlog` server — and an impediment, a goal, a pull request
link or a move between goals only on the person's yes (local ADR 0035) — then reports where each goal stands, so it is
no flow.
`devbook-sweep` is the target of a repository's local devbook sweep routine, unattended by
design: it reads each sync unit's direction from the `backlog` MCP server and lands every change
as a draft pull request a person validates, the way `delivery-schedule`'s scheduled skills do —
so it is no flow and adds no execution path beside the gate.

`.agents/rules/context-loading.md` says how a change confined to `.devbook/` is verified.

## Delivery surfaces

Every flow reports its stages to the bound delivery surfaces — the `delivery-surface-*`
MCP servers, `mcp__plugin_delivery-surface-backlog_delivery-surface-backlog__*` and
`mcp__plugin_delivery-surface-dashboard_delivery-surface-dashboard__*`. Skip surface calls
only when a surface answers unavailable; do not substitute chat-only tracking
when the tools are present but erroring.

Never skip Personal Validation, and never mark a pull request ready or a flow complete without
explicit user approval, or a project manager's delegated approval of work the person queued (local
ADR 0080 §3). The draft the review handoff opens needs neither.

## Runtime configuration

The runtime facts a flow needs are the procedures': the `run` skill
(`.claude/skills/run-backlog/SKILL.md`) runs the Aspire AppHost, says what healthy startup
looks like and which harness answers which question; `.agents/skills/diagnose.md` finds a
cause from logs and traces. QA depth is the engine's per change
kind, capped by `policy` in `.devbook/config.json`.

This repository configures no model overrides.

## Running and testing

```powershell
aspire start --isolated --non-interactive --apphost src\Aspire\Backlog.Aspire.AppHost\Backlog.Aspire.AppHost.csproj
```

Use `--isolated` for worktree sessions and any other parallel local session so Aspire
assigns independent ports and user-secrets state per run. **Ports are dynamic** — every
host binds `localhost:0`. Never hard-code a port or reuse one from a previous session;
read the actual URLs from the Aspire dashboard or AppHost startup output.

```powershell
dotnet build Backlog.slnx
dotnet test Backlog.slnx
```

`.claude/skills/run-backlog/SKILL.md` names the resources whose healthy state is `NotStarted`.

## Devbook

The devbook folders sit under `.devbook/`, adopted through the `devbook` plugin
(`components.devbook` in `.devbook/config.json`). `AGENTS.md` and
`.agents/rules/devbook-*.md` are their rules. Check them before committing — the check
writes nothing, and `.github/workflows/devbook-meta.yml` runs it in CI:

```powershell
node .devbook/_tools/devbook-meta/build.mjs --check
```

Never hand-edit `.devbook/_tools/`, the `AGENTS.md` markers, the `devbook-*` rule trios
(`devbook:update` owns them), or anything under `_meta/`. The reading order is derived —
`index: root`, the folder's convention root, then filename numbers; there is no
`_reading-order.json` (local ADR 0016).

The derived layer is one SQLite database per repository path, built by the app in the
background into its own storage and never into a repository (local ADRs 0004 and 0015) —
`%LOCALAPPDATA%\Backlog.Debug\devbook-cache\_databases\` for a debug build and the
harness. The Devbook panels read it and degrade to the Markdown, then to scanning the
folder, so browsing always works; search alone needs the database.
`Backlog.Modules.Devbook.Contracts.Database` publishes the reader, its rows and the
refresher port other contexts read through; `Backlog.Modules.Devbook.Adapters` holds the
builder and the refresher (local ADR 0074 §2). The
product reads `.devbook/<name>` first and a root-level `.<name>` as the legacy fallback.

`tools/devbook/build-database.mjs` is the reference the C# builder is held to:
`DevbookBuilderParityTests` builds `.devbook/` both ways and compares the tables (Node
22.5+). A devbook release that changes the parse fails it; port the change into the parser in
`Backlog.Modules.Devbook/Chapters/` or the rows in `Backlog.Modules.Devbook.Adapters/Sqlite/Building/`
in the same pull request.
`tools/devbook/check-metadata.mjs` is the repo-native metadata half of the gate, run by
`.github/workflows/devbook-metadata.yml` beside the installed `devbook-meta.yml`.
`.claude/commands/update-devbook-index.md` runs the build check.

## Authoritative guidance

Repository guidance is **checked in, not fetched**; `.agents/rules/mcp-usage.md` holds the
authority order and what replaces a guidelines MCP server. `.devbook/arc42/adr/guidelines/`
and `.devbook/arc42/adr/` both number from 0001, so name the folder when citing a decision.

## Further guidance

Path-scoped rules are authored once under `.agents/rules/` and wrapped in
`.claude/rules/<topic>.md` (`paths`). `.agents/rules/README.md` is the convention.

- `.agents/rules/context-loading.md` — the repository context file: the full gate, the
  bound agents and procedures, how a no-runtime change is verified, and which devbook
  folders a workflow may load.
- `.agents/rules/ui-components.md` — shared component adoption in the
  application screens.
- `.agents/rules/storybook.md` — authoring a storybook page and a
  story, and the rules every page and story keeps.
- `.agents/rules/testing.md` — what a test proves and at which level, Backlog's test stack,
  and which practices are expected, allowed, or not decided.
- `.agents/rules/code-comments.md` — what a comment in `src/` and `tests/` says: the
  member's contract and a local reason; a domain term, rule or decision linked, never retold.
- `.agents/rules/mcp-usage.md` — guidance authority order and which MCP servers remain in use.
- `.claude/skills/run-backlog/SKILL.md` — the `run` procedure; `.agents/skills/` holds the
  `capture`, `diagnose` and `estimate` procedures.
- `plugins/backlog-tools/skills/import-plan/SKILL.md` — generates a Backlog import
  plan (ADR 0007) from an agreed specification; user-invoked only.
- `plugins/backlog-tools/skills/run-plan-item/SKILL.md` — runs one item of such a
  plan pasted back out of the Backlog app, after checking it is still outstanding.
- `plugins/backlog-desktop/skills/execute-plan/SKILL.md` — runs a whole plan by
  running its prompt entries in nested sessions, one worktree and pull request each; user-invoked only.
- `plugins/backlog-tools/skills/final-check/SKILL.md` — closes a finished plan once, in the
  session that wrote it: what each entry implemented, that it all builds, and the accepted gaps
  fixed through the gate; user-invoked only.
- `plugins/backlog-tools/skills/catch-up/SKILL.md` — brings a long-running session level with
  its base branch and re-checks its artifacts, import plans, branch and pull requests against
  what landed; no flow, its repository changes go through the gate.
- `plugins/backlog-tools/skills/import-inbox/SKILL.md` — turns an export from another
  to-do tool into an inbox import manifest (ADR 0017); user-invoked only.
- `plugins/backlog-tools/skills/handle-remarks/SKILL.md` — handles the reading notes left
  on Devbook chapters in the Backlog app, answering and resolving each in the app's store.
- `plugins/backlog-tools/skills/close-merged/SKILL.md` — moves the Backlog entries whose
  pull request merged into the default branch or a `plan/` branch to Done.
- `plugins/backlog-desktop/skills/dispatch-sessions/SKILL.md` — the Manager session that
  dispatches the app's session requests (local ADR 0038) and delivers the answers the app
  accepted to the sessions waiting on them (local ADR 0041); started by the person under `/loop`, no flow.
- `plugins/backlog-tools/skills/tend-brain/SKILL.md` — tends a person's Brain folder (local
  ADR 0026) by its own root rules, once or under `/loop`; no flow.
- `plugins/backlog-herdr/skills/orchestrator/SKILL.md` — the herdr dispatcher: the same
  session requests and answers as `dispatch-sessions`, each session a herdr tab in its own
  worktree; started by the person under `/loop`, no flow.
- `plugins/backlog-herdr/skills/project-manager/SKILL.md` — one repository's project manager in
  herdr: answers its sessions' questions from the plan and arc42 chapters 1, 2 and 10, approves a
  gate only inside work the person queued when every check passes, judged in a fresh context, and
  passes every other to the person, steers a stuck session, follows up a blocked run, reviews open
  pull requests read only with a verdict note and a merge order, closes merged entries and
  releases what its finished sessions used; it queues nothing and changes no repository file;
  started by the person under `/loop`, no flow.
- `plugins/backlog-herdr/skills/execute-plan/SKILL.md` — runs a whole plan in herdr, each
  prompt entry a child session of the plan's tab in its own worktree; user-invoked only.
- `plugins/backlog-herdr/skills/sequencer/SKILL.md` — answers one `delivery.sequencer@1` operation
  for the flow-runner by relaying it to Backlog while the repository's project manager is checked
  in, else unavailable; no flow.
- `plugins/backlog-herdr/skills/pr-walkthrough/SKILL.md` — walks the person through a pull
  request before they review it, step by step against its lines, and keeps their remarks for the
  herdr Remarks tab; posts nothing to GitHub; user-invoked only.
- `plugins/backlog-herdr/skills/pr-review/SKILL.md` — reviews a pull request at its head commit
  and drafts remarks for the herdr Remarks tab, replacing its own undecided ones on a rerun; posts
  nothing to GitHub; user-invoked only.
- `plugins/backlog-tools/skills/weekly-review/SKILL.md` — runs the GTD weekly review over the
  Inbox, the Brain and the backlog and reports what to clarify, chase, plan or drop; no flow.
- `plugins/backlog-tools/skills/weekly-cost-analysis/SKILL.md` — reports what the delivery runs
  on this machine cost in tokens, across every repository, from `list_run_usage`; no flow.
- `plugins/backlog-tools/skills/track-goals/SKILL.md` — keeps the goals current: attaches a
  task or plan whose dependencies, one or more, one goal holds; proposes the rest, pull request
  links and impediments; and reports each goal's next step, once or under `/loop`; no flow.
- `plugins/backlog-tools/skills/devbook-sweep/SKILL.md` — levels a devbook and its code in the
  direction Backlog keeps per sync unit, as draft pull requests; the per-repository routine's
  target, no flow.
