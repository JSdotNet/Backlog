# 09. Architecture Decisions

```meta
```

This chapter links to the decision records rather than restating them. Two sets are numbered independently:

- **Inherited decisions** in `.devbook/arc42/adr/guidelines/` are trimmed copies of the organization's ADRs, imported on 2026-12-20 and authoritative here since. Nothing is fetched at read time.
- **Local decisions** in `.devbook/arc42/adr/` are Backlog's own.

Both start at 0001, so name the folder when citing one: *guidelines 0003* is the solution structure, *local ADR 0085* is Backlog's own.

The ASP.NET-specific inherited decisions govern the **sync service** directly; the modules, shared kernel and shared component library are .NET too (*Beyond the sync service*). The TypeScript IDE channel stays outside the .NET decision set.

## Sync-service alignments

```meta
related: [".devbook/arc42/adr/guidelines/README.md", ".devbook/arc42/05-building-block-view.md#cloud-service", ".devbook/arc42/07-deployment-view.md#cloud-deployment-azure"]
```

The *alignment* column reads intent, not compliance; each linked document's own **Deviations and gaps** section is the accurate account.

| Decision | Current alignment for the sync service |
|---|---|
| **[0002 — Aspire, configuration and infrastructure](adr/guidelines/0002-aspire-configuration-and-infrastructure.md)** | The service is the Aspire resource `sync` and binds validated options. It deploys from hand-written Bicep (local ADR 0087 §4). |
| **[0003 — Solution structure](adr/guidelines/0003-solution-structure.md)** | The service is the Sync module's own `.Api` project. Its Cosmos stores sit in `Backlog.Modules.Sync.Api.Adapters`. |
| **[0004 — Observability and resilience](adr/guidelines/0004-observability-and-resilience.md)** | Wired through ServiceDefaults (local ADR 0082), with an `ActivitySource` and counters of Sync's own. |
| **[0005 — Persistence and messaging](adr/guidelines/0005-persistence-and-messaging.md)** | Each replica writes through the Cosmos SDK, without EF Core (local ADR 0086 §3). |
| **[0006 — Application layer](adr/guidelines/0006-application-layer.md)** | Every sync route calls a command or query handler, wrapped in tracing, validation and errors (local ADR 0085 §12). |
| **[0007 — HTTP API](adr/guidelines/0007-http-api.md)** | Minimal APIs, and every failure but the OAuth endpoints' is Problem Details with a `code`. |
| **[0008 — Security](adr/guidelines/0008-security.md)** | Applied to owner, device and agent identity by local ADR 0093. The rate limits of local ADR 0087 §12 are not built. |

- **0004 — Resilience:** Cosmos is the service's own outbound dependency and sits outside
  the standard HTTP pipeline by construction. Its timeout and retry caps are set on the
  client.
- **0007 — HTTP API:** OpenAPI and Scalar are served in Development only.

## Beyond the sync service

```meta
related: [".devbook/arc42/adr/guidelines/README.md", ".devbook/arc42/05-building-block-view.md#container-view"]
```

| Decision | Where it lands |
|---|---|
| **[0001 — Platform and build](adr/guidelines/0001-platform-and-build.md)** | `global.json`, `Directory.Build.props`, and `Directory.Packages.props` as the version catalog. Scripts stay PowerShell and Node (local ADR 0062). |
| **[0003 — Solution structure](adr/guidelines/0003-solution-structure.md)** | `src/Modules/`, as local ADR 0085 sets it. Plan `backlog-solution-refactor` closes the listed gaps. |
| **[0005 — Persistence and messaging](adr/guidelines/0005-persistence-and-messaging.md)** | The local store is hand-written SQLite, per module (local ADR 0086). |
| **[0006 — Application layer](adr/guidelines/0006-application-layer.md)** | `Backlog.SharedKernel.Handlers`, and `JSdotNet.Results` ([local ADR 0079](adr/0079-domain-rules-are-named-return-result-and-are-proved-by-knockout-tests.md)). |
| **[0009 — Frontend](adr/guidelines/0009-frontend.md)** | Design tokens live in one file, `src/Core/Backlog.UI.Components/wwwroot/components.css`, and `DesignTokenTests` enforces it. |
| **[0010 — Testing](adr/guidelines/0010-testing.md)** | `tests/`, with the differences of local ADR 0068. Evidence runs follow local ADR 0084. |
| **[0011 — Setting up MCP](adr/guidelines/0011-setting-up-mcp.md)** | The `backlog` server in the desktop app (local ADR 0093). |
| **[0012 — Agents in applications](adr/guidelines/0012-agents-in-applications.md)** | Nowhere yet: Backlog runs no agent (local ADR 0095 §1). |
| **[0013 — Agent-ready repository](adr/guidelines/0013-agent-ready-repository.md)** | `AGENTS.md`, `.agents/` and `.mcp.json`. |
| **[0014 — Generated C4 model](adr/guidelines/0014-generated-c4-model.md)** | `workspace.dsl` beside this chapter, and the generated files under `c4/`. |
| **[0015 — Immutable domain layer](adr/guidelines/0015-immutable-domain-layer.md)** | Proposed upstream. One pilot aggregate, `Goal`, derives from the immutable base. Local ADR 0079 holds the domain rules. |

## Local system decisions

```meta
related: [".devbook/arc42/04-solution-strategy.md"]
```

`.devbook/arc42/04-solution-strategy.md` frames these product choices, which no inherited decision covers:

- **Local-first storage**, with one canonical local store per corpus: a SQLite
  database for tasks (local ADR 0086 §1), and markdown for a repository's knowledge
  folders with a generated layer over it (local ADR 0089 §1).
- **Thin cloud, rich desktop** splits the responsibilities.
- **Conflict policy** follows the glossary's *Last-write-wins* (`.devbook/arc42/12-glossary.md#terms`).
- **Capture and Inbox** stay one pipeline, with a possible later split.

A choice that hardens into a governed decision becomes a record under `adr/` through `flow-spec` and is linked here.

## Local ADRs

```meta
related: [".devbook/arc42/adr/README.md", ".devbook/arc42/04-solution-strategy.md"]
```

[adr/README.md](adr/README.md) lists every local record with its standing choice and status.
