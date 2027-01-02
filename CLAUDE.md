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
  stage derives the missing scope.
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
That list holds only the agent skills org ADR 0018 installs for every session: the Aspire skills
`aspire agent init --skills aspire` wrote (CLI first, its MCP not configured by it) and the
`dotnet/skills` plugins. `.github/copilot/settings.json` carries the same list for Copilot.
`.devbook/config.json` holds the bindings, phase maps, and policy the flows read, and
`.devbook/factory.json` the lanes a run walks: steered by Backlog through
`backlog-herdr:sequencer` when a run starts while the repository's project manager is checked in, else locally with
every gate asked in the session (local ADR 0094 §28).

This repository ships three plugins of its own, installed on demand rather than auto-enabled, from
the `jsdotnet-backlog` marketplace `.claude-plugin/marketplace.json` lists:

| Plugin | Holds | Install in |
| --- | --- | --- |
| `plugins/backlog-tools` | the eleven skills and the telemetry hook every host runs | Claude Desktop and herdr |
| `plugins/backlog-desktop` | `execute-plan`, `dispatch-sessions`, the scheduled-run report hooks and the plan-progress band and pane | Claude Desktop, beside `backlog-tools` |
| `plugins/backlog-herdr` | `orchestrator`, the herdr dispatcher, `project-manager`, one per repository, `execute-plan`, which runs a plan through child sessions of its herdr tab, and `sequencer`, a `delivery.sequencer@1` provider that relays to Backlog | herdr, with `herdr-ide` and `backlog-tools`, its dependencies |

The herdr IDE, `herdr-ide`, is a plugin of JSdotNet/herdr-ide and installs from its own marketplace, `jsdotnet-herdr`.

Each README says what it holds. None of their seventeen skills, nor their hooks, is a flow or adds
an execution path beside the gate: one that changes this repository does it through the matching
flow. `.agents/rules/plugin-skills.md` says what each may change and who starts it; read it
before invoking one of them or editing under `plugins/`.

## Delivery surfaces

Every flow reports its stages to the bound delivery surfaces — the `delivery-surface-*`
MCP servers, `mcp__plugin_delivery-surface-backlog_delivery-surface-backlog__*` and
`mcp__plugin_delivery-surface-dashboard_delivery-surface-dashboard__*`. Skip surface calls
only when a surface answers unavailable; do not substitute chat-only tracking
when the tools are present but erroring.

Never skip Personal Validation, and never mark a pull request ready or a flow complete without
explicit user approval, or a project manager's delegated approval of work the person queued (local
ADR 0094 §17). The one exception is a skip the sequencer itself answers with `small`: that change
needs no approval to be marked ready (local ADR 0094 §26). Never judge a change small yourself.
The draft the review handoff opens needs neither. One approval covers marking the pull request
ready and the merge that follows: never ask for either again. Personal Validation applies to work
into `main`; a plan entry is validated in its plan's closing pull request, and only `execute-plan`
takes that entry out of draft. Once that pull request has merged, each unmerged entry is validated
on its own draft instead, under the approval rules above. That draft must target `main` before it
leaves draft, and a project manager's approval counts only for an entry cut from `main`.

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
dotnet build Backlog.WithoutAppHeads.slnf
dotnet test --solution Backlog.WithoutAppHeads.slnf --no-build
```

Build after every edit, then test with `--no-build`: it runs whatever was built last. Name no
configuration, so all local work stays in Debug, as `aspire start` does; a Release AppHost opens
the real `Backlog` workspace instead of `Backlog.Debug`. CI builds Release. The filter leaves out
the MAUI heads, which need the MAUI workloads (NETSDK1147 without them); CI's `app-heads` job
builds them.

Wait for a run you started in one call, since every look rereads the whole context: run it in the
foreground with the Bash `timeout` at 600000, or, when it is already in the background and you
cannot end the turn on it, in one loop that breaks on the run's last line and gives up after nine
minutes.

An agent isolated in its own worktree is refused a git command that runs in another checkout: read
another branch from its own worktree with `git show <ref>:<path>`.

## Devbook

The devbook folders sit under `.devbook/`, adopted through the `devbook` plugin
(`components.devbook` in `.devbook/config.json`). `AGENTS.md` and
`.agents/rules/devbook-*.md` are their rules. Check them before committing — the check
writes nothing, and `.github/workflows/devbook-meta.yml` runs it in CI:

```powershell
node .devbook/_tools/devbook-meta/build.mjs --check
```

A clean tree still prints over 4,000 advisory lines (local TDR 0003), and an error can sit among
them, out of reach of a `tail`. Read it once, through `2>&1 | grep -vE '\[(warning|info)\]'`: what
is left is about thirty lines, and an `[error]` line is a failure.

Never hand-edit `.devbook/_tools/`, the `AGENTS.md` markers, the `devbook-*` rule trios
(`devbook:update` owns them), or anything under `_meta/`. The reading order is derived —
`index: root`, the folder's convention root, then filename numbers; there is no
`_reading-order.json` (local ADR 0089 §2).

The derived layer is one SQLite database per repository path, built by the app in the
background into its own storage and never into a repository (local ADR 0089 §1 and §6) —
`%LOCALAPPDATA%\Backlog.Debug\devbook-cache\_databases\` for a debug build and the
harness. The Devbook panels read it and degrade to the Markdown, then to scanning the
folder, so browsing always works; search alone needs the database.
`Backlog.Modules.Devbook.Contracts`, under `Database/`, publishes the reader, its rows and the
refresher port other contexts read through; `Backlog.Modules.Devbook`'s `Storage/` holds the
builder and the refresher (local ADR 0085 §8). The
product reads `.devbook/<name>` first and a root-level `.<name>` as the legacy fallback.

`tools/devbook/build-database.mjs` is the reference the C# builder is held to:
`DevbookBuilderParityTests` builds `.devbook/` both ways and compares the tables (Node
22.5+). A devbook release that changes the parse fails it; port the change into the parser in
`Backlog.Modules.Devbook/Chapters/` or the rows in `Backlog.Modules.Devbook/Storage/Building/`
in the same pull request.
`tools/devbook/check-metadata.mjs` is the repo-native metadata half of the gate, run by
`.github/workflows/devbook-metadata.yml` beside the installed `devbook-meta.yml`.
`.claude/commands/update-devbook-index.md` runs the build check.

## Authoritative guidance

Repository guidance is **checked in, not fetched**; `.agents/rules/mcp-usage.md` holds the
authority order and what replaces a guidelines MCP server. `.devbook/architecture/adr/guidelines/`
and `.devbook/architecture/adr/` both number from 0001, so name the folder when citing a decision.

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
- `.agents/rules/plugin-skills.md` — what each skill of the three plugins may change, who starts
  it, and how it meets the gate:
  - `plugins/backlog-tools/skills/catch-up/SKILL.md`
  - `plugins/backlog-tools/skills/close-merged/SKILL.md`
  - `plugins/backlog-tools/skills/devbook-sweep/SKILL.md`
  - `plugins/backlog-tools/skills/final-check/SKILL.md`
  - `plugins/backlog-tools/skills/handle-remarks/SKILL.md`
  - `plugins/backlog-tools/skills/import-inbox/SKILL.md`
  - `plugins/backlog-tools/skills/run-plan-item/SKILL.md`
  - `plugins/backlog-tools/skills/tend-brain/SKILL.md`
  - `plugins/backlog-tools/skills/track-goals/SKILL.md`
  - `plugins/backlog-tools/skills/weekly-cost-analysis/SKILL.md`
  - `plugins/backlog-tools/skills/weekly-review/SKILL.md`
  - `plugins/backlog-desktop/skills/dispatch-sessions/SKILL.md`
  - `plugins/backlog-desktop/skills/execute-plan/SKILL.md`
  - `plugins/backlog-herdr/skills/execute-plan/SKILL.md`
  - `plugins/backlog-herdr/skills/orchestrator/SKILL.md`
  - `plugins/backlog-herdr/skills/project-manager/SKILL.md`
  - `plugins/backlog-herdr/skills/sequencer/SKILL.md`
