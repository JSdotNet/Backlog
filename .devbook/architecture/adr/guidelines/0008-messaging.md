# ADR 0008: Messaging

```meta
related: [".devbook/architecture/08-crosscutting-concepts.md", ".devbook/architecture/adr/0086-local-persistence-sqlite-units-of-work-and-the-change-journal.md", ".devbook/architecture/adr/0085-solution-structure-modules-use-case-files-and-contracts.md", ".devbook/architecture/09-architecture-decisions.md"]
```

Inherited from the organization's app-defaults ADR 0008 (dated 2026-12-23,
`defaults/arc42/adr/0008-messaging.md`), imported 2026-12-23.

## Decision

- **Domain events stay in process.** They are handled inside the save of the command that raised them, so
  a reaction commits with the command or neither does.
- **An outbox is optional.** It is for a reaction that must not be lost and cannot run inside the
  transaction. Its handler is marked `[Durable]`.
- A durable handler runs at least once, so it is idempotent. It gets one aggregate's events in order. After
  ten attempts the row waits for a person.
- **Integration events are optional too.** One is a past-tense, minimal, versioned contract, published by a
  durable handler. Each app that needs a broker chooses it in its own ADR.
- **A screen learns of a change through a change notice**: the kind, id and new version of what was saved,
  never its data. The screen reads the current state through its own query.
- A notice is raised after the commit and may be lost, so a screen also reloads when it opens and when its
  connection returns.
- One SignalR hub per API host forwards notices to the users allowed to see them. A local-first app that
  hosts its modules in process subscribes directly.

## How Backlog applies it

- The pipeline's events step hands a command's events to their handlers inside the unit of work (local ADR
  0085 §12, local ADR 0086 §6).
- These aggregates raise events: the goal, the plan, the task, the Inbox item, the knowledge event, the
  event series and the notification.
- The outbox and its dispatcher are built, in `OutboxWriter` and beside it.
- **Change notices run in process**, one per kind, such as `ITaskChangeNotice` and `IInboxChangeNotice`.
  Each is raised after the save, whoever saves, and an open page reads again ([Change Notices](../../08-crosscutting-concepts.md#change-notices)).
- Between devices, the sync service sends a nudge over Web PubSub or a push. It names what to pull and
  carries no content (local ADR 0087).

## Deviations and gaps

- **Six of the seven notices carry nothing**, neither an id nor a version, so a page reads its whole view
  again. The notification's notice carries the change itself.
- There is a notice interface per kind instead of one `IChangeNotices`.
- **There is no SignalR hub.** The only API serves devices, which pull from the replica after a nudge.
- No handler is `[Durable]` yet, so no host keeps an outbox.
- The impediment, the Inbox list, the Inbox group and the attachment request raise no event. Their module
  announces a write only through its change notice.

The phone's `DeviceOutbox` is not this decision's outbox. It carries writes from the device to the sync
service and repeats each one until the service acknowledges it.
