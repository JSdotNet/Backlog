# 09. Architecture Decisions

```meta
```

This chapter links to the decision records rather than restating them. Two sets are numbered independently:

- **Inherited decisions** in `.devbook/arc42/adr/guidelines/` are the organization's ADRs, imported on 2026-08-27 and authoritative here since. Nothing is fetched at read time.
- **Local decisions** in `.devbook/arc42/adr/` are Backlog's own.

Both start at 0001, so name the folder when citing one: *guidelines 0003* is Aspire, *local ADR 0003* is SQLite.

The ASP.NET-specific inherited decisions govern the **sync service** directly; the modules, shared kernel and shared component library are .NET too (*Beyond the sync service*). The TypeScript IDE channel stays outside the .NET decision set.

## Sync-service alignments

```meta
related: [".devbook/arc42/adr/guidelines/README.md", ".devbook/arc42/05-building-block-view.md#cloud-service", ".devbook/arc42/07-deployment-view.md#cloud-deployment-azure"]
```

The *alignment* column reads intent, not compliance; each linked document's own **Deviations and gaps** section is the accurate account.

An inherited decision marked `proposed` rather than `active` is one no shipped code applies yet. Decisions 0012, 0013, 0017 and 0018 are in that state. Such a decision still binds the first work that reaches its ground.

| Decision | Current alignment for the sync service |
|---|---|
| **[0001 — .NET 10](adr/guidelines/0001-adopt-dotnet-10.md)** | Target framework of `Backlog.Modules.Sync.Api`. |
| **[0003 — .NET Aspire](adr/guidelines/0003-aspire-for-web-services.md)** | Followed: the service is an Aspire resource (`sync`) and calls `AddServiceDefaults()`. |
| **[0005 — Modular monolith structure](adr/guidelines/0005-modular-monolith-structure.md)** | Followed: the service is the `Sync` module's own `.Api` project under `src/Modules/Sync/`. |
| **[0006 — CQRS](adr/guidelines/0006-cqrs-for-api-projects.md)** | Followed: `Backlog.SharedKernel.Handlers` declares `ICommandHandler`/`IQueryHandler` once, with no mediator. |
| **[0007 — Minimal APIs](adr/guidelines/0007-minimal-apis-over-controllers.md)** | Followed: `MapGroup` plus `Results` helpers, thin lambdas over handlers, and two endpoint filters. |
| **[0010 — OpenTelemetry](adr/guidelines/0010-opentelemetry-observability.md)** | Wired through ServiceDefaults. Sync alone among the modules adds its own `ActivitySource` and counter. |
| **[0012 — External identity (OIDC)](adr/guidelines/0012-authentication-external-identity-providers.md)** | Relevant only for the GitHub OAuth callback and any future external identity flow, not for device-session auth. |
| **[0013 — Authorization & Zero Trust](adr/guidelines/0013-authorization-zero-trust.md)** | Applied to the MCP surface and to owner and device identity by local ADR 0058, built, and amended by local ADR 0059. |
| **[0014 — Persistence & repository boundaries](adr/guidelines/0014-persistence-and-repository-boundaries.md)** | Relevant for sync-state persistence and data ownership boundaries. |
| **[0015 — Resilience](adr/guidelines/0015-resilience-for-outbound-dependencies.md)** | Relevant for GitHub and push-delivery outbound calls. |
| **[0017 — Problem Details](adr/guidelines/0017-http-error-contract-and-problem-details.md)** | Implemented: every failure is RFC 7807 with a `code` extension, mapped in one file. |
| **[0018 — Configuration & options](adr/guidelines/0018-configuration-and-options-binding.md)** | Relevant for strongly typed settings and externalized secrets. |

- **0006 — CQRS:** Every sync route delegates to one of the module's ten feature slices.
- **0007 — Minimal APIs:** The service has no controllers. OpenAPI is served in
  Development only, and Scalar is not wired up.
- **0015 — Resilience:** Cosmos is the service's own outbound dependency and sits outside
  the standard HTTP pipeline by construction. Its timeout and retry caps are set on the
  client.
- **0017 — Problem Details:** Unhandled exceptions go through `UseExceptionHandler()`.
  The `proposed` marker on the record has not caught up.

## Beyond the sync service

```meta
related: [".devbook/arc42/adr/guidelines/README.md", ".devbook/arc42/05-building-block-view.md#container-view"]
```

| Decision | Where it lands |
|---|---|
| **[0002 — Central Package Management](adr/guidelines/0002-central-package-management.md)** | Adopted. `Directory.Packages.props` is the version catalog; transitive pinning is on, per org ADR 0001. |
| **[0004 — Result objects](adr/guidelines/0004-result-objects-for-expected-failures.md)** | `JSdotNet.Results` implements `Result`, `Result<T>`, and `Error` ([local ADR 0079](adr/0079-domain-rules-are-named-return-result-and-are-proved-by-knockout-tests.md)), and module handlers and aggregate behaviour return them. |
| **[0009 — Feature slices](adr/guidelines/0009-feature-slices-module-structure.md)** | `Backlog.Modules.Work` uses the prescribed layout, once under `Tasks/` and once under `Plans/`. |
| **[0011 — Centralized styling variables](adr/guidelines/0011-centralized-frontend-styling-variables.md)** | Design tokens live in one file, `src/Core/Backlog.UI.Components/wwwroot/components.css`, and `DesignTokenTests` enforces it. |

- **0009 — Feature slices:** The prescribed layout is `DomainModels/`, `Features/`, the repository port at the module root, `Services/` and `Extensions/`.

## Local system decisions

```meta
related: [".devbook/arc42/04-solution-strategy.md"]
```

`.devbook/arc42/04-solution-strategy.md` frames these product choices, which no inherited decision covers:

- **Local-first storage**, with one canonical local store per corpus: a SQLite
  database for tasks (local ADR 0003), and markdown for a repository's knowledge
  folders with a generated layer over it (local ADR 0004).
- **Thin cloud, rich desktop** splits the responsibilities.
- **Conflict policy** follows the glossary's *Last-write-wins* (`.devbook/arc42/12-glossary.md#terms`).
- **Capture and Inbox** stay one pipeline, with a possible later split.

A choice that hardens into a governed decision becomes a record under `adr/` through `flow-spec` and is linked here.

## Local ADRs

```meta
related: [".devbook/arc42/adr/README.md", ".devbook/arc42/04-solution-strategy.md"]
```

[adr/README.md](adr/README.md) lists every local record with its standing choice and status.
