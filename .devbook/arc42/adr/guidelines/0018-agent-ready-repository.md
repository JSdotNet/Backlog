# ADR 0018: Agent-ready repository

```meta
related: [".devbook/ai/06-harness.md", ".devbook/arc42/09-architecture-decisions.md"]
```

Inherited from the organization's app-defaults ADR 0018 (dated 2026-12-15,
`defaults/arc42/adr/0018-agent-ready-repository.md`), imported 2026-12-20.

**Upstream withdrew this record on 2026-12-23** and keeps the subject as a guide,
`defaults/ai/copilot-instruction-file-setup.md`. The copy here still governs Backlog until a person
retires it.

## Decision

- One `AGENTS.md` at the root holds the standing rules. Each host gets a thin wrapper that imports it, and
  no rule is copied into a wrapper.
- Rules for one kind of file live in `.agents/rules/<topic>.md`, wrapped per host.
- `aspire agent init --skills aspire` installs the Aspire skills. Agents use the Aspire CLI. The dashboard
  MCP server is only for a host without a shell.
- The `dotnet/skills` skills are installed beside them.
- `.mcp.json` points at the `jsdotnet-app-defaults` server through `dnx`.

## How Backlog applies it

- `AGENTS.md` holds the rules every host shares, and `CLAUDE.md` imports it.
- `.agents/rules/` holds the path-scoped rules, wrapped under `.claude/rules/` and
  `.github/instructions/`.
- `.claude/settings.json` and `.github/copilot/settings.json` enable the Aspire skills and the
  `dotnet/skills` plugins.
- `.mcp.json` declares `jsdotnet-app-defaults`, beside `backlog` and `microsoft-learn`.
- This folder wins where it differs from what that server answers (`.agents/rules/mcp-usage.md`).

## Deviations and gaps

- **`CLAUDE.md` holds more than a wrapper**: the delivery gate, the plugin list and the running commands are
  written there.
