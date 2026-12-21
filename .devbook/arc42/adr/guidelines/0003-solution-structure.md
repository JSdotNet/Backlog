# ADR 0003: Solution structure

```meta
related: [".devbook/arc42/05-building-block-view.md", ".devbook/arc42/adr/0096-entry-text-import-and-the-roadmap.md", ".devbook/arc42/adr/0102-the-repository-registry-accounts-credentials-archive-renames-and-pull-requests.md", ".devbook/arc42/adr/0085-solution-structure-modules-use-case-files-and-contracts.md", ".devbook/arc42/09-architecture-decisions.md"]
```

Inherited from the organization's app-defaults ADR 0003 (as of 2026-12-20,
`defaults/arc42/adr/0003-solution-structure.md`), imported 2026-12-20.

## Decision

**One shape: a modular monolith with feature slices per module.**

- A module owns a business capability, its data and its public contract. Modules talk only
  through those contracts or integration events, never each other's internals.
- Solution files are `.slnx`. Tests live under the root `tests/` folder only.

| Project | Holds |
|---|---|
| `{Module}` | Domain model, use cases, repository and read ports, storage, registration |
| `{Module}.Contracts` | The commands and queries other code sends, `I…Spec` interfaces and wire records, nothing else |

**Layout.** An area is one aggregate with its use cases. It holds `Domain/`, `Storage/`, one file
per use case, and its two ports. A module with several areas gives each a folder. Technology stays
out of `Domain/` by folder rules the architecture tests check. Storage becomes a project of its own
only in the case [0005](0005-persistence-and-messaging.md) names.

**A use case is one file**: a `static class` named after it, with its `Command` or `Query`,
`Response`, `Handler`, endpoint mapping and, where an agent calls it, its MCP `Tool`.

- The handler builds its own `Response`. No use case returns another's, and there is no
  `DataTransferObjects/` folder or mapper per aggregate.
- A behaviour that takes more than one data input takes one `I…Spec` interface from `.Contracts`.
  The command implements it. The clock, ids and services stay separate parameters.
- Every caller in the process injects `ICommandHandler<,>` or `IQueryHandler<,>`. No façade or
  service port sits in front of a handler.
- One `Add{Module}Module` registers every handler under its interface, inside the handler pipeline
  ([0006](0006-application-layer.md)).

**Descriptions.** Every production project but `.Contracts` has a `<Description>`, and a module's
main project has `<C4Tags>` ([0014](0014-generated-c4-model.md)).

## How Backlog applies it

- The solution is `Backlog.slnx`. `Backlog.WithoutAppHeads.slnf` filters out the MAUI heads, and
  no test project sits inside `src/`.
- Fourteen modules sit under `src/Modules/<Context>/`: Brain, Calendar, Capture, DevPc, Devbook,
  Events, Factory, Inbox, Insights, Notifications, Repositories, Sessions, Sync and Work. Each has a
  `Backlog.Modules.<Context>` project, an `.Abstractions` project that publishes its contracts, and
  an `.Adapters` project.
- Work is split into areas, `Tasks/`, `Plans/` and `Goals/`, each with its own domain, features and
  repository ports (local ADR 0085 §1, local ADR 0097).
- Capture, Inbox, Repositories, Sync and Work group their handlers by feature, one folder per use case
  under `Features/`.
- The boundaries are tests, not review alone: `ModuleBoundaryTests`, `ModuleSurfaceTests`,
  `InfrastructureKnowsNoContextTests`, `DesktopDomainBoundaryTests` and `UiLibraryBoundaryTests`.

## Deviations and gaps

**Deviations**, kept on purpose:

- **Sync keeps `Backlog.Modules.Sync.Adapters` as a project of its own.** One module serves two kinds
  of host. `Sync.Adapters` is the client half, for the desktop and phone: it calls the sync service
  and references only Sync's contracts and the shared kernel. `Sync.Api.Adapters` is the cloud half,
  on Cosmos DB. One project would make each host carry the other's providers (local ADR 0085 §11).
- **Each module carries a `.UI` project**, Repositories excepted
  ([local ADR 0085 §5](../0085-solution-structure-modules-use-case-files-and-contracts.md)).
  Module screens render in the desktop process, so a module publishes its Razor components and shell
  surfaces beside its contracts.
- **Modules sit under `src/Modules/`**, not at the top of `src/`. Fourteen contexts beside `App`,
  `Aspire`, `Core`, `Harness` and `Infrastructure` would make a flat `src/` unreadable.
- **`src/Infrastructure/` is a folder the decision does not name.** It holds technology projects that
  know no context and that the modules' adapters are written over (local ADR 0085 §9).
- **Rules several callers apply sit in the contracts project** as pure functions, although the
  decision keeps logic out of it. `EntryTextParser` is there because the entry text format is the
  published contract (local ADR 0096), and `PullRequestVerdict.Of` and its siblings because three
  readers share one rule (local ADR 0102).

**Gaps plan `backlog-solution-refactor` closes:**

| Today | The decision | Plan step |
|---|---|---|
| Storage, file-system and MCP code sit in an `.Adapters` project per module | Inside the module, storage under `Storage/` | `pilot-fold-work-adapters`, then each `wave3-*` step |
| The contracts project is `.Abstractions` and holds service ports | `.Contracts`, without a service interface | `pilot-work-contracts`, then each `wave3-*` step |
| A use case is a folder of several files; MCP tools are grouped per module | One file per use case, its tool included | `pilot-tasks-use-case-files`, then each `wave3-*` step |
| No `I…Spec` interface exists; handlers unpack their command | The command is the spec | `r5-status-through-aggregate`, then the use-case steps |
| Callers of a module not yet stepped go through its façade; Tasks' callers inject its handlers since `pilot-tasks-drop-facades`, the Inbox's since `wave3-inbox` | They inject the handler interface | Each `wave3-*` step |
| Use cases outside Tasks and the Inbox share `DataTransferObjects/` and mappers; Tasks' answer a `Response` each since `pilot-tasks-drop-facades`, the Inbox's since `wave3-inbox` | A `Response` per use case | Each `wave3-*` step |
| Brain, Calendar, DevPc, Devbook, Events, Factory, Insights, Notifications and Sessions have no handlers | Every write is a use case with a handler | Their `wave3-*` steps |
| The sync service's host sits in the module | The refactor's own choice: a host under `src/App/` | `r19-sync-api-host` |

**Gap no step names.** Seven production projects have a `<Description>` and `<C4Tags>`: the main
projects of Events, Factory, Inbox, Notifications, Sync and Work, and `Backlog.Modules.Devbook.Adapters`.
Every other one has neither.

**Another gap no step names.** Repositories' pull-request handlers are not registered by `AddRepositoriesModule`:
the one `PullRequests` builds them over its cache (local ADR 0102 §10). `ModuleHandlerRegistrationTests`
resolves every other handler from its module's registration and names these as its exception.
