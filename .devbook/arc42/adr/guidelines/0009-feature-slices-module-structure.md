# ADR 0009: Feature slices inside a module

```meta
related: [".devbook/arc42/05-building-block-view.md", ".devbook/arc42/adr/0002-backlog-module-owns-the-entry-text-language.md", ".devbook/arc42/adr/0042-repository-management-owns-pull-request-state.md", ".devbook/arc42/09-architecture-decisions.md"]
```

Inherited from the organization's ADR 0009 (decided 2026-04-07,
`guide/adrs/0009-feature-slices-module-structure.md`), imported 2026-08-27. It
refines [0005](0005-modular-monolith-structure.md) and supersedes the
organization's ADR 0008 for physical layout.

## Decision

How a feature is physically added to a module.

**Two core projects.** `Backlog.Modules.<Module>` holds domain logic, handlers,
and feature slices. `Backlog.Modules.<Module>.Abstractions` is the module's
public surface: DTOs, port interfaces, domain event declarations. Callers outside
the module depend on Abstractions only, never on the implementation project.

**One namespace per feature.** Features sit under a `Features` sub-namespace,
each in its own nested namespace — `…Features.CreateEntry`,
`…Features.GetEntryById`. A feature folder holds its command or query record and
its handler, and nothing else.

**DTOs are centralized** in `Abstractions/DataTransferObjects/`, so payload types
cannot drift into domain or handler namespaces.

**Endpoints map, they do not decide.** An endpoint receives the DTO, maps it onto
the internal command, dispatches, and maps the result back.

**One registration extension method** per module, living in the module project
rather than in Abstractions, wires handlers and infrastructure.

The intended reflex: to find the code for a feature, open
`{Module}/Features/{FeatureName}/`.

## How Backlog applies it

- `Backlog.Modules.Work` follows the layout once per aggregate (local ADR 0073 §1): its
  `Tasks/` folder holds `DomainModels/`, `Features/`, the `ITaskRepository` port,
  `Services/` and `Extensions/`, and `Plans/` holds the same for the plan.
- `Backlog.Modules.Work.Abstractions` publishes, under `Tasks/`, the vocabulary enums, the
  DTOs, the `ITaskItems` service port, and `EntryTextParser`.
- `Backlog.Modules.Repositories` follows the layout since PR #1617
  (2026-11-02, local ADR 0042 §1; renamed from `RepositoryManagement` by local ADR 0073):
  `Features/` holds one slice per query and command, from
  `ListOpenPullRequests` through `RerunFailed`, then `Services/` and `Extensions/`,
  whose one registration extension is `AddRepositoriesModule`. Its published
  surface is `Backlog.Modules.Repositories.Abstractions`: the DTOs and the
  ports `IPullRequests`, `IPullRequestSource`, `IRegisteredRepositories` and
  `ISettledPullRequestStore`.
- `tests/Backlog.ArchitectureTests/ModuleSurfaceTests.cs` keeps the published
  surface from quietly growing.

## Deviations and gaps

- **`EntryTextParser` sits in Abstractions**, although this decision describes
  Abstractions as contracts rather than behavior. Local ADR 0002 takes that
  position deliberately: the entry text format *is* the published contract of
  this context — an editor that cannot read and write it cannot edit an entry at
  all. Read
  `.devbook/arc42/adr/0002-backlog-module-owns-the-entry-text-language.md` before
  treating it as an inconsistency.
- **Repository Management's pull-request rules sit in Abstractions** as pure
  statics, in the same shape as `EntryTextParser`: `PullRequestVerdict.Of`,
  `PullRequestStacks.Of`, `OfPlaced` and `PlaceAmong`, `PullRequestMerges.For`, and
  `PullRequestLabelFilter.Passes`. The pull requests pane, the session card and the
  Tasks adapter all call the same rule without referencing the implementation
  project, so the three cannot drift apart. Local ADR 0042 §2 and §6 take that
  position.
- `Backlog.Modules.Inbox` follows the same layout since 2026-09-15 —
  `DomainModels/`, `Features/` (one slice per command, `ReceiveCapture` through
  `EnsureDefaultOrganizer`), the `IInboxItemRepository` and
  `IInboxOrganizerRepository` ports at the module root, `Services/`,
  `Extensions/` — with its published surface in
  `Backlog.Modules.Inbox.Abstractions`: the DTOs, the `IInboxItems` facade, and
  the four ports the hosts and adapters answer (`IInboxIntake`,
  `IInboxCaptureOutbox`, `IInboxBacklogTarget`, `IInboxPlanDrafter`). See local
  ADR 0009.
- `Capture` was born sliced — `Features/RunCapture/` behind an `ICaptureRunner`
  facade — with its source-adapter port and no adapter yet behind it.
- `Knowledge`, `DevPc` and `Sessions` remain UI-only, with an `.Abstractions`
  project each and no module implementation project, so they have not been
  carved into feature slices yet.
