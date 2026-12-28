# 09. Architecture Decisions

```meta
```

This chapter links to the decision records rather than restating them. Two sets are numbered independently:

- **Inherited decisions** in `.devbook/architecture/adr/guidelines/` are trimmed copies of the organization's ADRs, imported on 2026-12-23 and authoritative here since. Nothing is fetched at read time.
- **Local decisions** in `.devbook/architecture/adr/` are Backlog's own.

Both start at 0001, so name the folder when citing one: *guidelines 0004* is the solution structure, *local ADR 0085* is Backlog's own.

The ASP.NET-specific inherited decisions govern the **sync service** directly; the modules, shared kernel and shared component library are .NET too (*Beyond the sync service*).

## Sync-service alignments

```meta
related: [".devbook/architecture/adr/guidelines/README.md", ".devbook/architecture/05-building-block-view.md#cloud-service", ".devbook/architecture/07-deployment-view.md#cloud-deployment-azure"]
```

The *alignment* column reads intent, not compliance; each linked document's own **Deviations and gaps** section is the accurate account.

| Decision | Current alignment for the sync service |
|---|---|
| **[0003 — Aspire, configuration and infrastructure](adr/guidelines/0003-aspire-configuration-and-infrastructure.md)** | The service is the Aspire resource `sync` and binds validated options. It deploys from hand-written Bicep (local ADR 0087 §4). |
| **[0004 — Solution structure](adr/guidelines/0004-solution-structure.md)** | The service is a host under `src/App`, `Backlog.Sync.Api`, with its Cosmos stores folded in. |
| **[0005 — Persistence](adr/guidelines/0005-persistence.md)** | Each replica writes through the Cosmos SDK, without EF Core (local ADR 0086 §3). |
| **[0007 — Application layer](adr/guidelines/0007-application-layer.md)** | Every sync route calls a command or query handler, wrapped in tracing, validation and errors (local ADR 0085 §12). |
| **[0009 — HTTP API](adr/guidelines/0009-http-api.md)** | Minimal APIs, and every failure but the OAuth endpoints' is Problem Details with a `code`. |
| **[0011 — Security](adr/guidelines/0011-security.md)** | Applied to owner, device and agent identity by local ADR 0093. The rate limits of local ADR 0087 §12 are not built. |
| **[0012 — Observability](adr/guidelines/0012-observability.md)** | Wired through ServiceDefaults (local ADR 0082), with an `ActivitySource` and counters of Sync's own. |
| **[0013 — Resilience](adr/guidelines/0013-resilience.md)** | The standard HTTP handler comes from ServiceDefaults. Cosmos sits outside it. |

- **0013 — Resilience:** Cosmos is the service's own outbound dependency and sits outside
  the standard HTTP pipeline by construction. Its timeout and retry caps are set on the
  client.
- **0009 — HTTP API:** OpenAPI and Scalar are served in Development only.

## Beyond the sync service

```meta
related: [".devbook/architecture/adr/guidelines/README.md", ".devbook/architecture/05-building-block-view.md#container-view"]
```

| Decision | Where it lands |
|---|---|
| **[0001 — Platform and build](adr/guidelines/0001-platform-and-build.md)** | `global.json`, `Directory.Build.props` and `.editorconfig`. |
| **[0002 — Package management](adr/guidelines/0002-package-management.md)** | `Directory.Packages.props` as the version catalog, `nuget.config` and the lock files. |
| **[0004 — Solution structure](adr/guidelines/0004-solution-structure.md)** | `src/Modules/`, as local ADR 0085 sets it. |
| **[0005 — Persistence](adr/guidelines/0005-persistence.md)** | The local store is hand-written SQLite, per module (local ADR 0086). |
| **[0005a — Shared transaction across modules](adr/guidelines/0005a-shared-transaction-across-modules.md)** | Proposed upstream. Nothing adopts it. |
| **[0006 — Domain layer](adr/guidelines/0006-domain-layer.md)** | The modules' `Domain/` folders, on `JSdotNet.Domain`. Local ADR 0079 holds the domain rules. |
| **[0006a — Immutable domain layer](adr/guidelines/0006a-immutable-domain-layer.md)** | Proposed upstream. One aggregate, `Goal`, derives from the immutable base. |
| **[0007 — Application layer](adr/guidelines/0007-application-layer.md)** | `Backlog.SharedKernel.Handlers`, and `JSdotNet.Results` ([local ADR 0079](adr/0079-domain-rules-are-named-return-result-and-are-proved-by-knockout-tests.md)). |
| **[0008 — Messaging](adr/guidelines/0008-messaging.md)** | Domain events in the unit of work (local ADR 0086 §6), and change notices to open pages. |
| **[0010 — Frontend](adr/guidelines/0010-frontend.md)** | Design tokens live in one file, `src/Core/Backlog.UI.Components/wwwroot/components.css`, and `DesignTokenTests` enforces it. |
| **[0012 — Observability](adr/guidelines/0012-observability.md)** | ServiceDefaults, and a `[LoggerMessage]` for every log line (local ADR 0082). |
| **[0013 — Resilience](adr/guidelines/0013-resilience.md)** | The standard handler on every `HttpClient`, with five kinds of client that size it themselves. |
| **[0014 — Testing](adr/guidelines/0014-testing.md)** | `tests/`, with the differences of local ADR 0068. Evidence runs follow local ADR 0084. |
| **[0015 — Scripts](adr/guidelines/0015-scripts.md)** | Scripts stay PowerShell in `build/` and Node in `tools/` (local ADR 0062). |
| **[0016 — Setting up MCP](adr/guidelines/0016-setting-up-mcp.md)** | The `backlog` server in the desktop app (local ADR 0093). |
| **[0017 — Agents in applications](adr/guidelines/0017-agents-in-applications.md)** | Nowhere yet: Backlog runs no agent (local ADR 0095 §1). |
| **[0018 — Agent-ready repository](adr/guidelines/0018-agent-ready-repository.md)** | Nowhere: upstream withdrew the record, and it is retired here. |
| **[0019 — Generated C4 model](adr/guidelines/0019-generated-c4-model.md)** | `workspace.dsl` beside this chapter, and the generated files under `c4/`. |

## Local system decisions

```meta
related: [".devbook/architecture/04-solution-strategy.md"]
```

`.devbook/architecture/04-solution-strategy.md` frames these product choices, which no inherited decision covers:

- **Local-first storage**, with one canonical local store per corpus: a SQLite
  database for tasks (local ADR 0086 §1), and markdown for a repository's knowledge
  folders with a generated layer over it (local ADR 0089 §1).
- **Thin cloud, rich desktop** splits the responsibilities.
- **Conflict policy** follows the glossary's *Last-write-wins* (`.devbook/architecture/12-glossary.md#terms`).
- **Capture and Inbox** stay one pipeline, with a possible later split.

A choice that hardens into a governed decision becomes a record under `adr/` through `flow-spec` and is linked here.

## Local ADRs

```meta
related: [".devbook/architecture/adr/README.md", ".devbook/architecture/04-solution-strategy.md"]
```

[adr/README.md](adr/README.md) lists every local record with its standing choice and status.
