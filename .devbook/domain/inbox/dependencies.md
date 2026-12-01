# Inbox

```meta
type: dependencies
related: [.devbook/arc42/adr/0009-captures-are-a-document-kind-on-the-replica.md]
```

> Dependencies this bounded context has on other bounded contexts or
> modules, and known dependents. Note the DDD relationship pattern,
> integration mechanism, and published contract for each relationship.

## Outbound dependencies

| Depends on (context/module) | DDD pattern | Integration mechanism | Contract | Why |
|---|---|---|---|---|
| [Work](../work/domain.task.md#task) | OHS + Published Language (Inbox = supplier) | In-process port `IInboxBacklogTarget`, adapter over `ITaskItems` | `.devbook/domain/inbox/domain.md#itemtriaged` (realised as `InboxRouteRequestDto`) | Routing an item creates one draft Task per assigned repository. |
| [Brain](../brain/domain.md#knowledge-note) | OHS + Published Language (Inbox = supplier) | In-process port `IInboxBrainTarget`, adapter over `IBrainNoteWriter` | `.devbook/domain/inbox/domain.md#itemtriaged` (realised as `InboxBrainNoteRequestDto`) | Routing To Brain writes a Knowledge Note into the Brain's inbox area. |
| [Events](../events/context.md) | OHS + Published Language (Inbox = supplier) | In-process port `IInboxEventTarget` in `Backlog.Modules.Inbox.Abstractions`, answered by `InboxEventTarget` over Events' published `IKnowledgeEvents` | `.devbook/domain/inbox/domain.md#itemtriaged`, route `events` | Routing To Event makes a Spotted knowledge event. |
| [Sync](../sync/context.md) | Customer/Supplier (Inbox = customer of the intake channel) | `IInboxIntake` and `IInboxCaptureOutbox` ports, driven by the desktop sync client | `.devbook/arc42/adr/0009-captures-are-a-document-kind-on-the-replica.md` | Captures reach the desktop and the phone learns their fate over one sync path. |

`IInboxBacklogTarget` and `IInboxBrainTarget` are declared in `Backlog.Modules.Inbox.Abstractions`, and neither is an async event.

- **Tasks:** `ITaskItems` is what Tasks publishes. Several assigned repositories make sibling Tasks that name each other and share a `#from-inbox-` tag. A drafted plan goes through Tasks' plan import. The Inbox reads Work's words through two ports adapters in `Backlog.Infrastructure.FileSystem` answer: `IBacklogTagSource`, the tags in use, over `ITaskItems`, and `IBacklogPlanSource`, the open plans "Add to an existing plan…" offers, over the roadmap's `IRoadmapPlanning` and `IRoadmapItemRollup`. Adding to one routes each capture on its own, each task wearing the plan's `+tag`, never through the import.
- **Brain:** `IBrainNoteWriter` is Devbook's, the writer the Devbook pane's Capture uses. The Knowledge Note keeps the item's title and body.
- **Sync:** The desktop sync client hands every `capture`-kind replica document, made on the phone or in the IDE, to the `IInboxIntake` port before the task merge. It drains the `IInboxCaptureOutbox` port into the ordinary tasks push as tombstones, which is how the phone learns a capture was dealt with.

## Inbound dependents (known)

| Consumer (context/module) | DDD pattern | Integration mechanism | Contract | What it relies on |
|---|---|---|---|---|
| [Events](../events/context.md) | One-way reference (Inbox = supplier), triage only | `IEventTalkNotes` in Events' abstractions, answered by `EventsTalkNotes` in `Backlog.Infrastructure.Brain` over `IInboxItems` | `IInboxItems` (`GetSnapshotAsync`, `ArchiveAsync`); local ADR 0073 §8 | An event holds its Talk notes by Inbox note id until it is harvested; then each open one is written into the Brain and archived here. The Inbox knows no event. |
| [Capture](../capture/domain.md#capture) | OHS + Published Language (Capture = supplier) | Publishes `ItemCaptured` to the Inbox, through Sync or through the `IInboxIntake` port | `.devbook/domain/capture/domain.md#itemcaptured` | Normalized items accepted into the incoming queue, keyed by one per-entry id. |
| [Insights](../insights/features.md#personal-productivity-dashboard) | Customer/Supplier (Insights = customer) | Read-side queue-health feed; not built | `.devbook/domain/inbox/features.md#queue-health` | Queue-health metrics: unprocessed count, oldest age, automation run status. |

- **Capture:** From another device, `ItemCaptured` arrives as a replica capture document through Sync. On the desktop, a source monitor (YouTube channel, website) delivers it in-process through the port, with no replica document. The per-entry id is the same on both paths.

## Notes

- The Inbox is the hub of the capture -> triage -> backlog/knowledge/archive
  pipeline. Its contract with Tasks and Devbook is the
  [`ItemTriaged`](domain.md#itemtriaged) published language.
- A port sits in the Inbox's Abstractions and an adapter in
  `src/Infrastructure` references both published surfaces, as the roadmap's
  cross-context joins do. The Inbox and Tasks modules have no project reference
  between them, so neither sees the other.
- The Inbox's own store is `inbox_items`, `inbox_lists` and
  `inbox_groups` in `backlog.db`. The adapter never touches another module's
  table (`.devbook/arc42/adr/guidelines/0014-persistence-and-repository-boundaries.md`).
  Lists and groups never sync.
- The inbox is global, one per workspace root. Every source delivers to it, and
  repositories are assigned per item.
