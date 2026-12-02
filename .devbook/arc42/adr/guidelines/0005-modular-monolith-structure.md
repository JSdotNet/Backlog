# ADR 0005: Modular monolith structure

```meta
related: [".devbook/arc42/05-building-block-view.md", ".devbook/arc42/09-architecture-decisions.md"]
```

Inherited from the organization's ADR 0005 (decided 2025-11-10,
`guide/adrs/0005-modular-monolith-structure.md`), imported 2026-08-27.

## Decision

Each domain module is its own folder and set of projects, forming an internal
boundary — module boundaries without distributed-system cost.

`src/` is organized as:

| Folder | Purpose |
|---|---|
| `App/` | The frontend applications |
| `Aspire/` | Aspire orchestration projects (see [0003](0003-aspire-for-web-services.md)) |
| `Core/` | Shared CQRS interfaces and cross-cutting abstractions every module uses |
| the module folders | One per domain module / bounded context |

A module folder holds the module project (domain plus feature slices), an
`.Abstractions` project (its published contracts), optionally an `.Api` host, and
optionally a data adapter project. Test projects live under the root `tests/`.

Boundary rules:

- No cross-module domain entity sharing — cross a boundary with a DTO from
  `.Abstractions`.
- Infrastructure types never leak out of the data adapter.
- Domain projects stay persistence-agnostic: no ORM attributes, no SDK
  references.
- Inter-module communication goes through `.Abstractions` interfaces.
- **Repository interfaces live in the module implementation project**, not in
  `.Abstractions`. They are internal persistence ports; only cross-module service
  contracts are published.
- Each module wires itself up through one registration extension method.

Start simple: introduce `.Abstractions` when another module actually needs a
stable contract, not before.

## How Backlog applies it

- `src/App/` holds the four channels (`Backlog.Desktop`, `Backlog.Mobile`, their
  `.UI` render libraries, and `Backlog.Ide.VsCode`); `src/Aspire/` the AppHost and
  ServiceDefaults; `src/Core/` the `Backlog.SharedKernel` and the shared
  `Backlog.UI.Components` library.
- Modules live under `src/Modules/<Context>/`, named `Backlog.Modules.<Context>` plus the
  `.Abstractions`, `.Adapters`, `.UI`, `.Api` and `.Contracts.*` projects each one
  needs. A context's rules, adapters, MCP tools and screens all sit in that one folder.
- **A module's adapters are its own.** `Backlog.Modules.<Context>.Adapters` answers the
  module's ports over a technology, holds its cross-context joins, its MCP tool group,
  its persisted mappings and bootstrap DDL, and one registration extension the
  composition roots call (local ADR 0074 §2). Sync, with two deployables, has two:
  `.Adapters` on the desktop and the phone, `.Api.Adapters` in the sync service.
- **`src/Infrastructure/` knows technology only.** Each project is named for a storage
  engine, protocol, external service or file format, references no module, and
  implements no port (local ADR 0074 §1).
- Boundaries are **enforced by tests**, not by review alone:
  `tests/Backlog.ArchitectureTests/ModuleBoundaryTests.cs`,
  `ModuleSurfaceTests.cs`, `InfrastructureKnowsNoContextTests.cs`,
  `DesktopDomainBoundaryTests.cs`, and `UiLibraryBoundaryTests.cs`.
- `Backlog.Modules.Work` shows the intended shape end to end: domain models,
  feature slices, repository ports at the module root, a published `.Abstractions`
  surface, and its SQLite, file-system, GitHub, spec-manager, sync and MCP adapters in
  `Backlog.Modules.Work.Adapters` — see
  `.devbook/arc42/adr/0002-backlog-module-owns-the-entry-text-language.md`.

## Deviations and gaps

- **Modules are nested under `src/Modules/`** rather than sitting at the top of
  `src/`. Deliberate: with fourteen contexts plus `App`, `Aspire`, `Core`, and
  `Infrastructure`, a flat `src/` stops being readable.
- **`src/Infrastructure/` is a fifth top-level folder** the organization's layout
  does not name. It holds the context-free technology projects — Sqlite, Cosmos,
  FileSystem, GitHub, Claude, Copilot, AzureFoundry, Web and the MCP host — that the
  modules' `.Adapters` projects are written over. One `.Adapters` project per module
  stands where the organization has one `Data.<Provider>` project per module and
  provider. See [0014](0014-persistence-and-repository-boundaries.md) and local ADR 0074.
- **Each module carries a `.UI` project.** The organization's layout assumes a
  web frontend calling module APIs; Backlog renders module screens in-process
  inside the MAUI hosts, so a module publishes Razor components alongside its
  contracts.
- **A module's `.UI` project also publishes its shell surface.** Besides its Razor
  components, it registers the `ShellSurface` that puts its screen in the desktop
  shell and its windows (local ADR 0043).
- Every context now has a module implementation project. Brain, DevPc, Devbook and
  Sessions were the last without one, their logic in the UI and infrastructure layers,
  until local ADR 0074 §3 gave each a `Backlog.Modules.<Context>`, as `Inbox` gained
  one on 2026-09-15 (local ADR 0009).
- Only `Sync` has an `.Api` project. The other modules are in-process and need no
  HTTP host.
