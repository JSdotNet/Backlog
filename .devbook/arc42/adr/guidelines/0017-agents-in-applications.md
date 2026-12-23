# ADR 0017: Agents in applications

```meta
related: [".devbook/arc42/adr/0095-model-calls-and-audio.md", ".devbook/arc42/adr/0094-agent-sessions-requests-dispatch-questions-loops-and-limits.md", ".devbook/arc42/09-architecture-decisions.md"]
```

Inherited from the organization's app-defaults ADR 0017 (dated 2026-12-23,
`defaults/arc42/adr/0017-agents-in-applications.md`), imported 2026-12-23.

**Upstream proposes this decision.** It binds nothing here while Backlog runs no agent.

## Decision

- An agent uses Microsoft Agent Framework on `Microsoft.Extensions.AI`. Application code depends on
  `IChatClient` and `AIAgent`, never on a model SDK.
- Models come from Microsoft Foundry behind one adapter project, with a stub client for tests.
- An agent runs in the API host of the module that owns its data.
- Its tools are the app's own MCP tools or functions that call handlers. Every tool result is untrusted
  input.
- An action with side effects needs the user's confirmation.
- Each agent has an evaluation set in `tests/`, and a score that regresses fails the build.

## How Backlog applies it

**Nothing applies it: Backlog calls no hosted model** (local ADR 0095 §1), so it runs no agent of its own.

- The agents Backlog works with run outside it, in Claude Code and GitHub Copilot sessions. They reach
  Backlog through its MCP server ([0016](0016-setting-up-mcp.md)), and it queues and tracks their sessions
  (local ADR 0094 §1).
- `Backlog.Infrastructure.Claude` and `Backlog.Infrastructure.Copilot` read those tools' session files and
  usage, and the second starts the Copilot CLI.

## Deviations and gaps

- None. Once accepted, the decision binds the first agent Backlog runs itself. That agent needs a local ADR that reopens
  local ADR 0095 §1.
