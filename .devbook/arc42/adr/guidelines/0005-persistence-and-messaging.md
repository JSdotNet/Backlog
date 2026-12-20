# ADR 0005: Persistence and messaging

```meta
related: [".devbook/arc42/08-crosscutting-concepts.md#storage-and-sync", ".devbook/arc42/adr/0003-sqlite-is-the-canonical-local-task-store.md", ".devbook/arc42/adr/0006-additive-schema-bootstrapping-is-the-local-migration-mechanism.md", ".devbook/arc42/adr/0064-data-access-stays-in-infrastructure-adapters-without-ef-core-or-an-outbox.md", ".devbook/arc42/adr/0071-agent-changes-are-restorable-through-a-change-journal-beside-the-store.md", ".devbook/arc42/09-architecture-decisions.md"]
```

Inherited from the organization's app-defaults ADR 0005 (as of 2026-12-20,
`defaults/arc42/adr/0005-persistence-and-messaging.md`), imported 2026-12-20.

## Decision

**Persistence.**

- EF Core is the only data-access library, used only under a module's `Storage/` folder. Mapping
  stays outside the entities.
- Each module owns its schema, migrations and repositories, and never touches another module's
  tables.
- Each app chooses its database and records the choice in its own ADR.
- Every aggregate has a concurrency token. A stale write is a `Conflict`, and clients send back the
  version they read.
- A migration-runner resource applies migrations. The API never migrates on start-up.
- Storage becomes a project of its own only when two hosts with different technology share the
  module's domain.

**Unit of work.**

- A command runs on one connection and in one transaction, which the handler pipeline opens
  ([0006](0006-application-layer.md)). A DI scope does not open it: a Blazor circuit's scope outlives
  a command.
- Repositories enlist in it. None opens a connection or a transaction of its own.
- No remote call and no file write runs inside the transaction.
- A query opens no transaction. It projects columns straight into its own `Response` through a read
  port, and loads no aggregate.

**Events.**

- Domain events stay in process. The pipeline hands them to their handlers before the commit, so a
  reaction commits with the command or neither does.
- An outbox is optional. It is for a reaction that must not be lost and cannot run inside the
  transaction. Its handler is marked `[Durable]` and is idempotent.
- Integration events are optional too, published by a durable handler. Each app that needs a broker
  chooses it in its own ADR.

## How Backlog applies it

- **The local store is one SQLite database, and it is canonical** (local ADR 0003). A task's content
  is Markdown text inside it.
- **Five modules persist in that file, and each owns its tables**: Work, Inbox, Events, Notifications
  and Sessions. No adapter touches another module's table.
- Each module's repositories, mapping types and bootstrap DDL sit in its own `.Adapters` project.
  `Backlog.Infrastructure.Sqlite` holds only what knows no context: opening the file, the schema stamp,
  the bootstrap runner and the change journal (local ADR 0074 §2).
- Repository ports stay in the module, such as `ITaskRepository`. Domain types carry no persistence
  attribute.
- **The sync service's replica stores** are Sync's, in `Backlog.Modules.Sync.Api.Adapters/Cosmos/`.
  They hold sync state, never canonical data.
- A task write refuses a stale version through `TaskItem.RequireLoadedAt` and answers
  `tasks.stale_write`. A goal is updated only while its `updated_at` is the one that was read. Every
  Cosmos store but the session replica checks the document's ETag when it replaces one.

## Deviations and gaps

**Deviations**, kept on purpose:

- **Backlog writes hand-written SQLite, with no EF Core** (local ADR 0064). `Microsoft.Data.Sqlite`
  serves the devices and the Cosmos SDK serves the sync service.
- **`Backlog.Modules.Sync.Adapters` stays a project of its own**, beside
  `Backlog.Modules.Sync.Api.Adapters`. The module serves hosts with different technology: devices on
  SQLite, and the cloud service on Cosmos DB ([0003](0003-solution-structure.md#deviations-and-gaps)).
- **There is no migration runner.** The desktop and the phone bring their own file up to date when
  they start, by additive, idempotent steps (local ADR 0006). A destructive migration at start-up
  stays prohibited. Bicep declares the deployed Cosmos
  containers (local ADR 0063).
- **Five modules share one database file** without a schema per module. Ownership is per table.

**Gaps plan `backlog-solution-refactor` closes:**

| Today | The decision | Plan step |
|---|---|---|
| Each repository opens its own connection, and some their own transaction | One connection and transaction per command | `r26-unit-of-work` |
| `ChangeSetTransaction` covers one write of one repository | One command, one change set, one commit | `r26-unit-of-work` |
| No aggregate raises a domain event; change signals such as `GoalSaved` announce a write after it | Events handled inside the transaction | `r11-domain-events` |
| Some signals are raised by a storage adapter | The module raises them, then events replace them | `r6-signals-in-module`, `r11-domain-events` |
| No outbox exists for a local reaction that must not be lost | An outbox where a handler is `[Durable]` | `r11-domain-events` |
| Queries load aggregates and map them | Queries project through a read port | `pilot-tasks-queries-project`, then each `wave3-*` step |

**Gaps no step names:**

- A caller may leave out the version it read: `expectedUpdatedAt` is optional on the MCP tools.
- The Inbox, Events and Notifications aggregates have no concurrency token in the local store, and
  the session replica checks no ETag.

The phone's `DeviceOutbox` is not this decision's outbox. It carries writes from the device to the sync
service and repeats each one until the service acknowledges it.
