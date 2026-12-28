# AI-Assisted Development Stack

```meta
rating: adopted
related: [".devbook/tech/technology-graph.md", ".devbook/architecture/02-constraints.md#organizational--process-constraints"]
```

> The agent harnesses, plugins, protocols, and file conventions this repository
> is built *with*, registered at the maturity each has here as a technology.
>
> Each chapter holds a tool's version and rating. How it is used, at which stage,
> by whom, and how far, is the AI adoption record,
> [`.devbook/ai/`](../ai/adoption-map.md), which points here with `depends-on`
> and maps the AI vocabulary to this repository.

## Claude Code

```meta
rating: adopted
type: tool
related: [".devbook/tech/shared.md#anthropic-claude-platform"]
```

The agent harness this repository is built with, in its CLI and desktop-app
forms.

## Claude Code Plugins

```meta
rating: adopted
type: plugin
depends-on: [".devbook/tech/ai-development.md#claude-code"]
related: [".devbook/tech/ai-development.md#agent-skills", ".devbook/tech/ai-development.md#devbook-plugin", ".devbook/tech/ai-development.md#delivery-engine"]
```

The distribution unit for every agent, skill, hook, and MCP server beyond the
harness.

## Agent Skills

```meta
rating: adopted
type: skill
depends-on: [".devbook/tech/ai-development.md#claude-code-plugins", ".devbook/tech/shared.md#markdown", ".devbook/tech/shared.md#yaml"]
related: [".devbook/tech/ai-development.md#repository-instruction-files"]
```

`SKILL.md`: a Markdown file with YAML front matter, loaded on demand by name.

## Aspire Agent Skills

```meta
rating: adopted
type: skill
depends-on: [".devbook/tech/ai-development.md#claude-code-plugins", ".devbook/tech/tooling.md#aspire-cli"]
related: [".devbook/tech/ai-development.md#model-context-protocol-servers"]
```

The `aspire` plugin from `microsoft/aspire-skills`, which teaches an agent to
read a running app through the Aspire CLI.

## .NET Agent Skills

```meta
rating: adopted
type: skill
depends-on: [".devbook/tech/ai-development.md#claude-code-plugins", ".devbook/tech/tooling.md#net-sdk"]
```

The `dotnet/skills` marketplace (`dotnet-agent-skills`), the .NET team's skills
for coding agents.

## Subagents

```meta
rating: adopted
type: agent
depends-on: [".devbook/tech/ai-development.md#claude-code-plugins"]
```

Specialist agents a flow hands a stage to, from the `JSdotNet/ai-plugins`
marketplace.

## Delivery Engine

```meta
rating: adopted
type: plugin
depends-on: [".devbook/tech/ai-development.md#claude-code-plugins"]
related: [".devbook/tech/ai-development.md#delivery-surfaces", ".devbook/tech/ai-development.md#subagents"]
version: "1.50.0"
date: 2026-10-06
```

The `delivery` plugin: the `flow-*` skills, the shared phases they run through,
and the stack config they read.

## Delivery Schedule

```meta
rating: trial
type: plugin
depends-on: [".devbook/tech/ai-development.md#delivery-engine", ".devbook/tech/ai-development.md#claude-code"]
version: "1.34.0"
date: 2026-10-06
```

The `delivery-schedule` plugin: a catalog of `schedule-*` entry points and the
skills that register them with the host's scheduler.

## Delivery Surfaces

```meta
rating: adopted
type: plugin
depends-on: [".devbook/tech/ai-development.md#model-context-protocol-servers", ".devbook/tech/ai-development.md#delivery-engine"]
version: "1.18.0"
date: 2026-10-06
```

The `delivery-surface-backlog` and `delivery-surface-dashboard` plugins: the MCP
servers a flow run reports its stages to, released together with the engine.

## Model Context Protocol Servers

```meta
rating: adopted
type: protocol
depends-on: [".devbook/tech/ai-development.md#claude-code"]
related: [".devbook/tech/ai-development.md#delivery-surfaces", ".devbook/tech/testing.md#playwright", ".devbook/architecture/adr/0093-backlogs-mcp-server-hosting-telemetry-grants-and-scopes.md"]
```

The tool-server protocol that gives agents capabilities they do not ship with.

## Repository Instruction Files

```meta
rating: adopted
type: format
depends-on: [".devbook/tech/shared.md#markdown"]
related: [".devbook/tech/ai-development.md#claude-code", ".devbook/tech/ai-development.md#agent-skills"]
alternatives: ["prompt-only conventions"]
```

The standing brief an agent loads at session start, plus the scoped rule files
it pulls in per task.

## Claude Code Hooks

```meta
rating: adopted
type: tool
depends-on: [".devbook/tech/ai-development.md#claude-code"]
related: [".devbook/tech/tooling.md#powershell", ".devbook/tech/shared.md#nodejs"]
```

Deterministic commands the harness runs around a session event or a tool call.

## Backlog Tools Plugin

```meta
rating: adopted
type: plugin
depends-on: [".devbook/tech/ai-development.md#claude-code-plugins", ".devbook/tech/ai-development.md#agent-skills", ".devbook/tech/ai-development.md#claude-code-hooks"]
related: [".devbook/architecture/adr/0096-entry-text-import-and-the-roadmap.md", ".devbook/architecture/adr/0096-entry-text-import-and-the-roadmap.md"]
version: "0.58.0"
```

This repository's own plugin, `plugins/backlog-tools`, with a Claude Code
manifest.

## Devbook Plugin

```meta
rating: adopted
type: plugin
depends-on: [".devbook/tech/ai-development.md#claude-code-plugins", ".devbook/tech/ai-development.md#agent-skills", ".devbook/tech/shared.md#nodejs"]
related: [".devbook/tech/ai-development.md#delivery-engine", ".devbook/tech/shared.md#net-aspire", ".devbook/tech/tooling.md#devbook-meta-generator", ".devbook/tech/tooling.md#devbook-tech-inventory-scripts", ".devbook/architecture/adr/0089-devbook-knowledge-where-it-is-read-from-indexed-and-annotated.md"]
version: "1.51.0"
date: 2026-10-13
```

The `devbook` plugin from `JSdotNet/devbook`, which owns the devbook folder
convention and the repository procedures.

## Devbook Config

```meta
rating: adopted
type: plugin
version: "1.18.0"
depends-on: [".devbook/tech/ai-development.md#claude-code-plugins", ".devbook/tech/shared.md#json"]
related: [".devbook/tech/ai-development.md#devbook-plugin", ".devbook/tech/ai-development.md#delivery-engine"]
date: 2026-10-06
```

The `devbook-config` plugin: the owner of `.devbook/config.json` as a whole and
of the personal overlay beside it.

## Devbook Procedures

```meta
rating: retired
type: skill
version: "1.13.0"
depends-on: [".devbook/tech/ai-development.md#claude-code-plugins", ".devbook/tech/ai-development.md#agent-skills"]
related: [".devbook/tech/ai-development.md#devbook-plugin"]
date: 2026-10-06
```

The `devbook-procedures` plugin, which owned the repository procedures until
devbook 1.19.0 folded it into the [`devbook` plugin](#devbook-plugin).
