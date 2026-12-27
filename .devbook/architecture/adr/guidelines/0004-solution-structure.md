# ADR 0004: Solution structure

```meta
related: [".devbook/architecture/05-building-block-view.md", ".devbook/architecture/adr/0096-entry-text-import-and-the-roadmap.md", ".devbook/architecture/adr/0102-the-repository-registry-accounts-credentials-archive-renames-and-pull-requests.md", ".devbook/architecture/adr/0085-solution-structure-modules-use-case-files-and-contracts.md", ".devbook/architecture/09-architecture-decisions.md"]
```

Inherited from the organization's app-defaults ADR 0004 (dated 2026-12-22,
`defaults/arc42/adr/0004-solution-structure.md`), imported 2026-12-23.

## Decision

**One shape: a modular monolith with feature slices per module.**

- A module owns a business capability, its data and its public contract. Modules talk only
  through those contracts or integration events, never each other's internals.
- Solution files are `.slnx`. Tests live under the root `tests/` folder only, one project per
  production project.

| Project | Holds |
|---|---|
| `{Module}` | Domain model, use cases with their endpoints, repository ports, storage, registration |
| `{Module}.Contracts` | The commands and queries other code sends, `I…Spec` interfaces and wire records, nothing else |
| `{Module}.Api` | The module's host ([0009](0009-http-api.md)) |

**Layout.** An area is one aggregate with its use cases. It holds `Domain/`, `Storage/`,
`Commands/`, `Queries/` and its repository port. A module with several areas gives each a folder.
Architecture tests check each dependency rule by namespace. Storage becomes a project of its own
only in the case [0005](0005-persistence.md) names. The UI sits under `src/App/`.

**A use case is one file**, in the folder of its kind: a `static class` named after it, with its
`Command` or `Query`, `Response`, `Handler`, endpoint mapping and, where an agent calls it, its MCP
`Tool`.

- The handler builds its own `Response`. No use case returns another's, and there is no
  `DataTransferObjects/` folder or mapper per aggregate.
- A command handler loads through a repository and saves through `I{Module}UnitOfWork`. A query
  handler projects from `IReadOnly<T>`.
- A behaviour that takes more than one data input takes one `I…Spec` interface from `.Contracts`,
  named after that behaviour and used by it alone. The command implements it. The clock, ids and
  services stay separate parameters.
- Every caller in the process injects `ICommandHandler<,>` or `IQueryHandler<,>`. No façade or
  service port sits in front of a handler. An app in another process uses a typed client.
- A published use case is `XCommand` and `XResponse` in `.Contracts`.
- One `Add{Module}Module` registers every handler under its interface, inside the handler pipeline
  ([0007](0007-application-layer.md)).

**Descriptions.** Every production project but `.Contracts` has a `<Description>`, and a module's
main project has `<C4Tags>` ([0019](0019-generated-c4-model.md)).

## How Backlog applies it

- The solution is `Backlog.slnx`. `Backlog.WithoutAppHeads.slnf` filters out the MAUI heads, and
  no test project sits inside `src/`.
- Fourteen modules sit under `src/Modules/<Context>/`: Brain, Calendar, Capture, DevPc, Devbook,
  Events, Factory, Inbox, Insights, Notifications, Repositories, Sessions, Sync and Work. Each has a
  `Backlog.Modules.<Context>` project and a `.Contracts` project.
- Storage, file-system, HTTP and MCP code sits inside the module, in folders. No technology
  reaches `Domain/`, and `InfrastructureKnowsNoContextTests` holds that.
- Work is split into areas, `Tasks/`, `Plans/` and `Goals/`, each with its own domain, use cases,
  repository and read ports (local ADR 0085 §5, local ADR 0097).
- **A use case is one file** with its handler and tool, and `UseCaseFileTests` holds the shape for
  every module.
- One `Add<Context>Module` registers the handlers inside the pipeline.
  `ModuleHandlerRegistrationTests` resolves each one.
- The boundaries are tests, not review alone: `ModuleBoundaryTests`, `ModuleSurfaceTests`,
  `InfrastructureKnowsNoContextTests`, `DesktopDomainBoundaryTests`, `DesktopUiReferenceRatchetTests`
  and `UiLibraryBoundaryTests`.

## Deviations and gaps

**Deviations** a local decision keeps:

- **Sync keeps `Backlog.Modules.Sync.Adapters` as a project of its own** (local ADR 0085 §11). One
  module serves two kinds of host. `Sync.Adapters` is the client half, for the desktop and phone. The
  cloud half, on Cosmos DB, sits in the service's host, `src/App/Backlog.Sync.Api`. One project
  would make each host carry the other's providers.
- **Each module carries a `.UI` project**
  ([local ADR 0085 §5](../0085-solution-structure-modules-use-case-files-and-contracts.md#5-a-modules-projects)).
  Module screens render in the desktop process, so they call the handlers and need no typed client.
- **Modules sit under `src/Modules/`**, not at the top of `src/`. Fourteen contexts beside `App`,
  `Aspire`, `Core`, `Harness` and `Infrastructure` would make a flat `src/` unreadable.
- **`src/Infrastructure/` is a folder the decision does not name.** It holds technology projects that
  know no context and that the modules' adapters are written over (local ADR 0085 §9).
- **Rules several callers apply sit in the contracts project** as pure functions.
  `EntryTextParser` is there because the entry text format is the published contract (local
  ADR 0096), and `PullRequestVerdict.Of` and its siblings because three readers share one rule
  (local ADR 0102).
- **A published use case keeps its nested names**, `X.Command` and `X.Response`, beside an `XHandler`
  in the module. Its named rule moves to `.Contracts` with it (local ADR 0085 §7).
- **Queries read through a port per area**, such as `ITaskReads`, not `IReadOnly<T>` (local ADR 0085
  §6). `IReadOnly<T>` is an EF Core query, and Backlog writes its SQL by hand.
- **Dev PCs, Insights and the Factory publish service ports** beside their handlers, and Repositories
  publishes `IPullRequests`, whose handlers no module registers (local ADR 0085 §6).
- **Seventeen aggregate behaviours take several data inputs without a spec.** Five of them are to get
  one (local ADR 0085 §7).
- **An adapter folder at a module's root may be named for its technology** (local ADR 0085 §8).
- **Use cases sit flat in their area's folder.** There is no `Commands/` or `Queries/` folder (local
  ADR 0085 §6).

**Gaps:**

- **Only the fourteen main module projects have a `<Description>` and `<C4Tags>`.** The `.UI`, app,
  infrastructure, core, Aspire and harness projects have no description.
- A spec is named after its use case, and some serve more than one behaviour. The decision names it
  after the one member that takes it.
