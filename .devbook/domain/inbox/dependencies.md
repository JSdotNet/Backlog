# Inbox

```meta
type: dependencies
related: [.devbook/architecture/adr/0087-multi-device-sync-the-replica-its-documents-and-its-identity.md, .devbook/architecture/05-building-block-view.md#desktop-app]
```

> Dependencies this bounded context has on other bounded contexts or
> modules, and known dependents. Note the DDD relationship pattern,
> integration mechanism, and published contract for each relationship.

## Outbound dependencies

| Depends on (context/module) | DDD pattern | Integration mechanism | Contract | Why |
|---|---|---|---|---|
| [Work](../work/domain.task.md#task) | OHS + Published Language (Inbox = supplier) | In-process port and adapter ([Desktop App](../../architecture/05-building-block-view.md#desktop-app)) | `.devbook/domain/inbox/domain.md#itemtriaged` | Work creating one draft Task per assigned repository. |
| [Brain](../brain/domain.md#knowledge-note) | OHS + Published Language (Inbox = supplier) | In-process port and adapter | `.devbook/domain/inbox/domain.md#itemtriaged` | The Brain writing a Knowledge Note into its inbox area. |
| [Events](../events/context.md) | OHS + Published Language (Inbox = supplier) | In-process port and adapter ([Desktop App](../../architecture/05-building-block-view.md#desktop-app)) | `.devbook/domain/inbox/domain.md#itemtriaged`, route `events` | Events making a Spotted knowledge event. |
| [Sync](../sync/context.md) | Customer/Supplier (Inbox = customer of the intake channel) | Replica intake and outbox ([Desktop App](../../architecture/05-building-block-view.md#desktop-app)) | `.devbook/architecture/adr/0087-multi-device-sync-the-replica-its-documents-and-its-identity.md` | One sync path that brings captures in and reports their fate. |

Both routes are in-process ports the Inbox declares, not async events; their names and payloads are [Brain, Inbox, Insights and Dev PC adapters](../../architecture/05-building-block-view.md#brain-inbox-insights-and-dev-pc-adapters).

- **Tasks:** Tasks publishes its use cases' commands and queries in `Backlog.Modules.Work.Contracts`, and the Inbox's adapter injects their handlers. Several assigned repositories make sibling Tasks that name each other and share a `#from-inbox-` tag. A batch goes through Tasks' plan import. The Inbox reads the tags in use from Work.
- **Brain:** The note is written by Devbook's writer, the one the Devbook pane's Capture uses. The Knowledge Note keeps the item's title and body.
- **Sync:** The desktop sync client hands every `capture`-kind replica document, made on the phone, to the `IInboxIntake` port before the task merge. It drains the `IInboxCaptureOutbox` port into the ordinary tasks push as tombstones, which is how the phone learns a capture was dealt with.

## Inbound dependents (known)

| Consumer (context/module) | DDD pattern | Integration mechanism | Contract | What it relies on |
|---|---|---|---|---|
| [Events](../events/context.md) | One-way reference (Inbox = supplier), triage only | In-process handlers | `GetInbox.Query` and `ArchiveItem.Command`, sent to their handlers; local ADR 0085 §3, §7 | Reading an Inbox note by id, and archiving it. |
| [Capture](../capture/domain.md#capture) | OHS + Published Language (Capture = supplier) | Published event ([Desktop App](../../architecture/05-building-block-view.md#desktop-app)) | `.devbook/domain/capture/domain.md#itemcaptured` | Its items accepted into the incoming queue, keyed by one per-entry id. |
| [Insights](../insights/features.md#personal-productivity-dashboard) | Customer/Supplier (Insights = customer) | Read-side feed; not built | `.devbook/domain/inbox/features.md#queue-health` | Queue-health metrics. |

- **Events:** An event holds its Talk notes by Inbox note id until it is harvested;
  then each open one is written into the Brain and archived here. The Inbox knows no
  event. `EventsTalkNotes` in `Backlog.Modules.Brain` answers Events'
  `IEventTalkNotes` over the Inbox's `GetInbox` and `ArchiveItem` handlers.
- **Capture:** From another device, `ItemCaptured` arrives as a replica capture document through Sync. On the desktop, a source monitor (YouTube channel, website) delivers it in-process through the `IInboxIntake` port, with no replica document. The per-entry id is the same on both paths.

## Notes

- The Inbox is the hub of the capture -> triage -> backlog/knowledge/archive
  pipeline. Its contract with Tasks and Devbook is the
  [`ItemTriaged`](domain.md#itemtriaged) published language.
- A port sits in the Inbox's Contracts. The adapter that answers it sits in the
  Inbox's module or the other context's, and references both published surfaces. The Inbox and Tasks modules have no project reference
  between them, so neither sees the other.
- The Inbox's own store is `inbox_items`, `inbox_lists` and
  `inbox_groups` in `backlog.db`. The module never touches another module's
  table (`.devbook/architecture/adr/guidelines/0005-persistence.md`).
  Lists and groups never sync.
- The inbox is global, one per workspace root. Every source delivers to it, and
  repositories are assigned per item.

## Mechanisms and contracts

What the block depends on:

| Dependency | Mechanism |
| --- | --- |
| Shared kernel, UI Components | Project references |
| `Infrastructure.GitHub` | Project reference from the module UI |

What depends on the block:

| Dependent | Mechanism |
| --- | --- |
| Shell, `Backlog.Desktop.UI` | Offers the pane |
| `Backlog.Desktop`, `Backlog.Desktop.Composition` | Register the module |
| `Infrastructure.Sqlite` | Stores items |
| The Inbox's own `FileSystem/`, `Backlog.Modules.Brain` | Implement the routing ports; nothing implements `IInboxRecordingTranscriber`, so each recording's Transcribe button is disabled |
| `Backlog.Modules.Capture`, the Inbox's own `Sync/` | Hand items over through `IInboxIntake` |
| `Backlog.Channel.Mcp` | Lists the tools nested in the Inbox's use cases |
