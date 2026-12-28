# Devbook

```meta
type: dependencies
related: [.devbook/architecture/08-crosscutting-concepts.md#storage-and-sync, .devbook/domain/devbook/context.md]
```

## Outbound dependencies

| Depends on (context/module) | DDD pattern | Integration mechanism | Contract | Why |
|---|---|---|---|---|
| [Sync](../sync/context.md), for remarks | OHS + Published Language (Sync = supplier) | Replica push and pull ([Storage and Sync](../../architecture/08-crosscutting-concepts.md#storage-and-sync)) | `.devbook/domain/sync/domain.md#change-precedence`; local ADR 0087 §8 | Carrying a [Remark](domain.md#remark) to the person's other desktops. |
| [Sync](../sync/context.md), for subject states | OHS + Published Language (Sync = supplier) | Replica push and pull ([Storage and Sync](../../architecture/08-crosscutting-concepts.md#storage-and-sync)) | `.devbook/domain/sync/domain.md#change-precedence`; local ADR 0089 §14 | Carrying a [Subject State](domain.md#subject-state) to the person's other desktops. |

- **Sync, for remarks:** A remark travels on a task's terms: whole, and never
  moved backwards by a push.
  Sync stores it unread; its anchor and text stay with Devbook.
- **Sync, for subject states:** A state arrives whole, under the one id its
  subject has on every device, and a push never moves it backwards. A service
  without the route yet answers a quiet "not yet", not a failure. Sync stores the
  state unread; the allowed states and what approving one means stay with Devbook.

## Inbound dependents (known)

| Consumer (context/module) | DDD pattern | Integration mechanism | Contract | What it relies on |
|---|---|---|---|---|
| [Brain](../brain/context.md) | Customer/Supplier (Brain = customer), the devbook convention as Published Language | In-process reuse ([Devbook building block](context.md)) | The devbook convention (local ADR 0089 §2); local ADR 0092 §8 | Reading, indexing, rendering and searching a Brain note like a chapter. |
| [Work](../work/domain.plan.md#plan) | Customer/Supplier (Work = customer) | Read-side gather | `.devbook/domain/devbook/domain.md#shared-value-objects` | Chapters resolvable by reference or tag, with their `effort` and `roadmap`. |
| [Repositories](../repositories/dependencies.md) | Customer/Supplier (Repositories = customer) | Project references from `Backlog.Modules.Repositories.UI` ([ADR 0085 §5](../../architecture/adr/0085-solution-structure-modules-use-case-files-and-contracts.md#5-a-modules-projects)); not built | `IDevbookFolderSource`, `DevbookSourceSelection` | A repository's devbook folder and the source the repository card picks. |
| [Factory](../factory/context.md) | Customer/Supplier (Factory = customer) | Project reference from `Backlog.Modules.Factory.UI` ([ADR 0085 §5](../../architecture/adr/0085-solution-structure-modules-use-case-files-and-contracts.md#5-a-modules-projects)) | [The supplied tab](context.md#interfaces) | A place after the pane's own tabs, and the repository the pane shows. |

- **Brain:** The Brain also relies on its three fields (`para`, `repos`, `tasks`)
  being carried to the note's node. A repo link into a repository chapter is read
  one way, and Devbook never links back. The reading machinery is:
  - the Markdown and `meta` reader;
  - the database builder and refresher;
  - the chapter viewer;
  - search and remarks.
- **Work:** A Roadmap Item gathers the chapters it references
  by `<path>#<slug>` (`knowledge_refs`) and those whose `roadmap` list names its tag, and totals their
  `effort`. It only reads, never writing a chapter or owning an effort value.

## Notes

- A chapter's `roadmap` list is **not** a link and reconciles nothing, so it needs
  no consistency service. Each entry is a
  [Roadmap Contribution](domain.md#roadmap-contribution).
- A repository's devbook folders are read **in place and never owned**
  ([A devbook that stays current](features.md#a-devbook-that-stays-current)), so
  A plan's gather reads chapters by reference and by tag, not by an
  index. Whether an index exists is no part of the contract.

## Mechanisms and contracts

What the block depends on:

| Dependency | Mechanism |
| --- | --- |
| UI Components | Project reference; the C4 diagrams, zoom explorer and Code view are drawn there |
| `Infrastructure.Copilot`, `Infrastructure.GitHub` | Project references from the module UI |
| Work, Notifications and Sync contracts | Project references from `Backlog.Modules.Devbook` |
| `Infrastructure.FileSystem`, `Infrastructure.Mcp` | Project references from `Backlog.Modules.Devbook` |

What depends on the block:

| Dependent | Mechanism |
| --- | --- |
| Shell, `Backlog.Desktop.UI` | Offers the pane |
| `Backlog.Desktop.Composition` | Registers the adapters in `AddDevbookAdapters` |
| Brain, `Modules.Brain` and `Modules.Brain.UI` | Read the Brain's database through `Devbook.Contracts` and reuse the panels through `Devbook.UI` |
| Factory, `Modules.Factory.UI` | Adds its tab through `Devbook.UI` |
| `Modules.Work` | Reads the devbook database through `Devbook.Contracts` |
