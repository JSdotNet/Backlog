# Agent Harness

```meta
rating: adopted
type: stage
```

> What every session and schedule stands on: the harness, the plugins and skills it loads,
> the MCP servers it reaches, and the stack config the flows read. `.devbook/tech/ai-development.md`
> registers each tool; these chapters record how this repository uses it.

## Plugins from versioned marketplaces

```meta
rating: adopted
type: plugin
layer: [harness]
evidence: recorded
depends-on: [".devbook/tech/ai-development.md#claude-code", ".devbook/tech/ai-development.md#claude-code-plugins", ".devbook/tech/ai-development.md#claude-code-hooks"]
related: [".devbook/ai/02-code.md#rules-wrapped-per-host", ".devbook/ai/concepts.md#deterministic-where-it-must-happen"]
date: 2026-12-01
```

Every session that changes the repository runs in Claude Code, which loads `CLAUDE.md`, and
through it `AGENTS.md`, first. Every agent, skill, hook and MCP server beyond the harness
comes from a plugin, out of three marketplaces:

- `JSdotNet/devbook` (`jsdotnet-devbook`), for the delivery engine, its schedules and
  surfaces, and the devbook convention;
- `JSdotNet/ai-plugins`, for the specialist agents the delivery roles bind to;
- this repository, for [`backlog-tools`](#backlog-tools-skills).

- **Used for** — `.claude/settings.json` declares the `jsdotnet-devbook` marketplace. The
  delivery engine, its schedules and surfaces, `devbook`, `devbook-config`, and the
  `JSdotNet/ai-plugins` agents are installed per machine, at user scope. Two more
  marketplaces, `microsoft/aspire-skills` and `dotnet/skills`, are declared and enabled for
  everyone in `.claude/settings.json` and `.github/copilot/settings.json` alike (org ADR
  0013). The hooks that run are the ones the enabled plugins ship; `.claude/settings.json`
  registers none of its own.
- **Adopted by** — every session on every machine that works on the repository.
- **Evidence** — the two settings files and the stamps under `components` in
  `.devbook/config.json`.
- **Limits** — `devbook-derived` is not used, because local ADR 0004 keeps the derived layer a
  build output and commits nothing under `_meta/`. Neither the `knowledge-base` nor the
  `claude-desktop` plugin appears in the repository or in any instruction file.
  `.tools/ai-tools.json` still records the retired `JSdotNet/Copilot` marketplace and its
  plugin set: a stale inventory, not a description of what runs.

## Skills loaded on demand

```meta
rating: adopted
type: skill
layer: [harness]
evidence: recorded
depends-on: [".devbook/tech/ai-development.md#agent-skills", ".devbook/tech/ai-development.md#aspire-agent-skills", ".devbook/tech/ai-development.md#net-agent-skills"]
related: [".devbook/ai/03-test.md#repository-procedures", ".devbook/ai/02-code.md#rules-wrapped-per-host"]
date: 2026-12-01
```

A skill loads only when invoked, so a large body of procedure costs nothing until a session
needs it.

- **Used for** — the plugin-provided `flow-*`, `phase-*` and `schedule-*` skills, and the
  repository's own [procedures](03-test.md#repository-procedures) with their wrappers; the
  `update-devbook-index` command sits beside them.
  - **Aspire skills** — `aspire describe`, `aspire logs`, `aspire otel` and the AppHost's
    resource commands, in every Claude Code and Copilot session. `aspire agent init --agents
    claude,copilot --skills aspire --mcp=false` declared the marketplace and enabled the
    plugin in each host's project settings, CLI first (org ADR 0013). It also installs
    Aspire's usage-telemetry hooks in each host's user-level configuration, outside the
    repository. The `aspire` MCP server `.mcp.json` declares stays for the `run` recipe and
    the QA agent, which read resource state through it.
  - **.NET skills** — `dotnet`, `dotnet11`, `dotnet-aspnetcore`, `dotnet-blazor`,
    `dotnet-maui`, `dotnet-nuget` and `dotnet-test`, enabled for Claude Code and Copilot at
    project scope beside the Aspire skills (org ADR 0013).
- **Adopted by** — every session; the flows invoke their phases as skills.
- **Evidence** — the enabled plugin lists in `.claude/settings.json` and
  `.github/copilot/settings.json`.
- **Limits** — `dotnet-msbuild` is left out, because it brings an MCP server of its own, as
  are the plugins for stacks this repository does not use: EF Core, WinForms, ML, templates,
  and test-framework migration.

## MCP servers for live state

```meta
rating: adopted
type: mcp-server
layer: [harness]
evidence: recorded
depends-on: [".devbook/tech/ai-development.md#model-context-protocol-servers", ".devbook/tech/testing.md#playwright"]
related: [".devbook/ai/02-code.md#backlog-as-the-delivery-tracker", ".devbook/ai/02-code.md#guidance-from-mcp-servers", ".devbook/arc42/adr/0012-backlog-is-an-mcp-server-inside-the-desktop-app.md"]
date: 2026-12-01
```

An MCP server exposes live state an agent cannot read from the repository.

- **Used for** — the servers `.mcp.json` declares:
  - `backlog`, served by the running desktop app, with a 15-minute token for the Backlog
    delivery grant that `tools/mcp/backlog-mcp-headers.mjs` prints (local ADRs 0012 and 0058
    §3);
  - `aspire`, `playwright` and `microsoft-learn`.

  Plugins add the `qa` plugin's Aspire and Playwright pair and the delivery surfaces.
- **Adopted by** — every session; the flows name `backlog` under `mcp` on their scope and
  pull-request phases.
- **Evidence** — `.mcp.json`, and the tracker calls on every run started from an entry.
- **Limits** — guidance is never read from a server: it is checked in, as
  [Guidance from MCP servers](02-code.md#guidance-from-mcp-servers) records.

## Flows configured by the stack config

```meta
rating: adopted
type: plugin
layer: [harness]
evidence: recorded
depends-on: [".devbook/tech/ai-development.md#delivery-engine", ".devbook/tech/ai-development.md#devbook-config"]
related: [".devbook/ai/02-code.md#code-gate-through-flow-code", ".devbook/ai/02-code.md#roles-bound-to-specialist-agents"]
date: 2026-12-01
```

One engine runs every change, configured by the repository rather than rewritten in it.
`flow-code` and `flow-spec` run the `phase-*` skills in order, from `phase-scope` through
`phase-verify` and `phase-personal-validation` to `phase-create-pr`.

- **Used for** — `.devbook/config.json` holds the stamps under `components`, the tracker
  binding, the policy, the gates, and one `phases` map per flow naming the agent, skill, MCP
  servers or app each phase uses. `devbook-config` owns the file whole and the personal
  overlay beside it, through four skills:
  - `update` moves the stack forward and fans out to each component's own update;
  - `doctor` reads every stamp against the disk;
  - `adoption` checks this folder against what is installed;
  - `local` writes the per-machine overlay outside the clone.
- **Adopted by** — every flow run reads the config; stack updates run by hand through
  `devbook-config:update`.
- **Evidence** — the `components` stamps and the phase maps in `.devbook/config.json`.
- **Limits** — the config holds no personal setting: those go in the per-machine overlay
  `devbook-config:local` writes outside the clone.

## Backlog Tools skills

```meta
rating: adopted
type: plugin
layer: [harness]
evidence: recorded
depends-on: [".devbook/tech/ai-development.md#backlog-tools-plugin", ".devbook/tech/ai-development.md#claude-code-hooks"]
related: [".devbook/ai/01-plan.md#import-plans", ".devbook/ai/02-code.md#plan-items-pasted-into-a-session", ".devbook/ai/02-code.md#session-telemetry-to-the-app", ".devbook/arc42/adr/0007-import-reuses-the-entry-text-grammar.md"]
date: 2026-12-01
```

This repository's own plugin, `plugins/backlog-tools`. Its skills speak Backlog's entry
grammar and MCP tools, so they ship with the product rather than in a general-purpose
marketplace.

- **Used for** — fourteen skills:
  - plans: `import-plan`, `run-plan-item`, `execute-plan`, `final-check`, `catch-up`,
    `close-merged`;
  - the Inbox: `import-inbox`;
  - the devbook: `handle-remarks`, `devbook-sweep`;
  - sessions: `dispatch-sessions`;
  - goals: `track-goals`;
  - the Brain: `tend-brain`;
  - reviews: `weekly-review`, `weekly-cost-analysis`.

  Its hooks are the plan-item nudge, the [telemetry forwarder](02-code.md#session-telemetry-to-the-app),
  the scheduled-run report, and `hooks/register.tsx`, which draws the plan-progress band and
  pane.
- **Adopted by** — the repository owner, installing it on demand from this repository as a
  marketplace (`plugins/backlog-tools/README.md`).
- **Evidence** — the plans imported and run through `import-plan` and `run-plan-item`.
- **Limits** — none of the skills is a flow: each one that changes the repository does so
  through the gate, as `CLAUDE.md` says skill by skill.

## Devbook convention and its tools

```meta
rating: adopted
type: plugin
layer: [harness]
evidence: recorded
depends-on: [".devbook/tech/ai-development.md#devbook-plugin", ".devbook/tech/ai-development.md#devbook-procedures"]
related: [".devbook/ai/01-plan.md#devbook-chapters-through-flow-spec", ".devbook/ai/03-test.md#devbook-checks-around-a-flow", ".devbook/ai/03-test.md#repository-procedures", ".devbook/arc42/adr/0016-knowledge-folders-adopt-the-devbook-convention.md"]
date: 2026-12-01
```

The `devbook` plugin owns the folder convention all five `.devbook/` folders follow, and the
repository procedures.

- **Used for** —
  - the folder rules installed as `.agents/rules/devbook-*.md`, with a wrapper per host;
  - the checker at `.devbook/_tools/devbook-meta/`, the inventory scripts at
    `.devbook/_tools/devbook-tech/`, and the scenario tools at `.devbook/_tools/scenarios/`;
  - the chapter skills `validate`, `capture-specs`, `apply-change`, `verify-change`,
    `prose-check` and `tech-update`;
  - the procedures `run`, `capture`, `diagnose` and `estimate`, whose bodies this repository
    wrote ([Repository procedures](03-test.md#repository-procedures)). The engine reaches
    `run` through `phases.flow-code.phase-verify.app`, which names the `repo:run` provider
    on the `aspire` host.

  `components.devbook` in `.devbook/config.json` stamps the release and contract, the
  adopted folders, the materialized files and the migration ledger.
- **Adopted by** — every devbook change and every flow that checks one.
- **Evidence** — the stamp and its migration ledger; the `devbook-meta.yml` and
  `devbook-metadata.yml` workflows on every pull request.
- **Limits** — the plugin also ships `prototype`, which this repository has not adopted. The
  procedures once had a plugin of their own, `devbook-procedures`; devbook 1.19.0 folded it
  in, its migration `027-procedures-in-devbook` moved the stamp and no file, and in the same
  update `002-debug-is-diagnose` renamed `debug` and `003-show-removed` removed `show`.
