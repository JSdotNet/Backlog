# ADR 0005: Persistence

```meta
related: [".devbook/architecture/08-crosscutting-concepts.md#storage-and-sync", ".devbook/architecture/adr/0086-local-persistence-sqlite-units-of-work-and-the-change-journal.md", ".devbook/architecture/09-architecture-decisions.md"]
```

Inherited from the organization's app-defaults ADR 0005 (dated 2026-12-23,
`defaults/arc42/adr/0005-persistence.md`), imported 2026-12-23. Events and the outbox are in
[0008](0008-messaging.md).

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
- A deployment is rolled back only while the schema is unchanged. After a migration, fix forward.
- Storage becomes a project of its own only when two hosts with different technology share the
  module's domain.

**Unit of work.**

- **A command handler saves its module's unit of work once, as its last step**
  ([0007](0007-application-layer.md)). Its domain events are handled, then every change is written in
  one transaction.
- Commands of one module that must commit together share a transaction through
  `InTransactionAsync`. Modules never share one.
- Repositories load and add. None saves, or opens a connection or a transaction of its own.
- No remote call and no file write runs inside the transaction. A store that cannot take part in it is
  written after the commit, by a step that may run twice.
- A query opens no transaction. It projects columns straight into its own `Response` from
  `IReadOnly<T>`, and loads no aggregate.

## How Backlog applies it

- **The local store is one SQLite database, and it is canonical** (local ADR 0086 §1). A task's content
  is Markdown text inside it.
- **Five modules persist in that file, and each owns its tables**: Work, Inbox, Events, Notifications
  and Sessions. No module touches another module's table.
- Each module's repositories, mapping types and bootstrap DDL sit in its own `Storage/` folders.
  `Backlog.Infrastructure.Sqlite` holds only what knows no context: opening the file, the schema stamp,
  the bootstrap runner and the change journal (local ADR 0086 §3).
- Repository ports stay in the module, such as `ITaskRepository`. Domain types carry no persistence
  attribute.
- **A query projects through a read port** and loads no aggregate (local ADR 0085 §6).
- **The sync service's replica stores** are Sync's, in `Backlog.Sync.Api/Cosmos/`, the service's host.
  They hold sync state, never canonical data.
- A task write refuses a stale version through `TaskItem.RequireLoadedAt` and answers
  `tasks.stale_write`. A goal is updated only while its `version` is the one its handler loaded. Every
  Cosmos store but the session replica checks the document's ETag when it replaces one.

## Deviations and gaps

**Deviations**, kept on purpose:

- **Backlog writes hand-written SQL, with no EF Core** (local ADR 0086 §3). `Microsoft.Data.Sqlite`
  serves the devices and the Cosmos SDK serves the sync service.
- **The handler pipeline opens and commits the unit of work**, not the handler (local ADR 0085 §12,
  local ADR 0086 §5). A command that sends another joins the transaction already open, across
  modules too. Upstream rejects a unit of work in the pipeline.
- **`Backlog.Modules.Sync.Adapters` stays a project of its own**, apart from the service's Cosmos
  stores in `Backlog.Sync.Api`. The module serves two kinds of host
  ([0004](0004-solution-structure.md#deviations-and-gaps)).
- **There is no migration runner.** The desktop and the phone bring their own file up to date when
  they start, by additive, idempotent steps (local ADR 0086 §4). A destructive migration at start-up
  stays prohibited. Bicep declares the deployed Cosmos containers (local ADR 0087 §4).
- **Five modules share one database file** without a schema per module. Ownership is per table.

**Gaps:**

- **Some commands commit each write alone.** They carry `[OutsideUnitOfWork]` with a reason, such as a
  store that is not `backlog.db`, or a remote call between two writes (local ADR 0086 §5). A sync
  pull is no unit of work either.
- A caller may leave out the version it read: `expectedUpdatedAt` is optional on the MCP tools.
- Only the task takes a version from its caller. A goal's caller sends none. No other local aggregate has
  a concurrency token, and the session replica checks no ETag.
