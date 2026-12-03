# ADR 0078: Sync participant ports carry the owner's decisions, and the wire stays in Sync

```meta
date: 2026-12-03
related: [".devbook/arc42/adr/0074-infrastructure-is-organised-by-technology-never-by-context.md", ".devbook/arc42/adr/0073-the-bounded-contexts-are-redrawn.md", ".devbook/arc42/adr/0011-devbook-annotations-are-a-third-replica-container.md", ".devbook/arc42/adr/0021-github-accounts-and-repository-registry-ride-the-task-feed.md", ".devbook/arc42/09-architecture-decisions.md"]
c4: [backlog.desktop.sync]
c4-touches: [backlog.desktop.work, backlog.desktop.notifications, backlog.desktop.sessions, backlog.desktop.events, backlog.desktop.inbox, backlog.desktop.repositories, backlog.mobile]
```

Every Sync exchange reaches its owner through one participant port per owning context, declared
in `Backlog.Modules.Sync.Abstractions/Services` and answered in the owner's `.Adapters/Sync/`.
A port carries the owner's decisions as operations, not only mapping. The wire payloads the
phone reads are the exchange's published language and live in
`Backlog.Modules.Sync.Abstractions/DataTransferObjects`, not in an owner's contracts.

## Status

```meta
```

Accepted, 2026-12-03, by the person; not yet built. Settles what local ADR 0074 §2 left open after JSdotNet/Backlog#2233
inverted Annotations and DevbookSubjects. A **local** decision; bare ADR numbers are local.

## Context

```meta
```

`Backlog.Modules.Sync.Adapters` still references the `.Abstractions` of Inbox, Work,
Notifications, Sessions and Events, and calls their services directly:

| Exchange | Owner | What Sync does for the owner today |
| --- | --- | --- |
| Notifications | Notifications | accepts a reply, refuses one from a foreign owner, closes a notification owned elsewhere, uploads screenshots, maps repository aliases |
| Sessions | Sessions | keeps the replica store and presents it as the owner's session and activity sources; answers `ISessionRecordPublisher` |
| KnowledgeEvents | Events | applies events, holds attachment requests |
| Task-feed kinds | Work (Goals, Impediments, Iterations, MyDay, Roadmap), Inbox (Note), Events (EventAttachment), Repositories (GitHub) | `TaskFeedMerge` routes by kind and calls owner services; `TaskSyncSession` builds each kind's push |

Two shapes block a plain copy of #2233:

- **The phone reads wire payloads declared in Sync's adapters.** `NotificationPayload`,
  `NotificationAttachments`, `PublishedRepository`, `KnowledgeEventDocuments` and
  `EventAttachmentReplicaDocuments` are read by `Backlog.Mobile.UI`, which references
  `Backlog.Modules.Sync.Adapters` and no owner module. An owner's `.Adapters` that maps them
  may not reference `Sync.Adapters` (ADR 0074 §4).
- **Some exchanges act for the owner.** `NotificationSyncSession` decides, not just copies.

## Decision

```meta
```

### 1. The wire is the exchange's language

A payload that crosses the wire, and its encoding helpers (kind discriminators, attachment
schemes, byte limits), move to `Backlog.Modules.Sync.Abstractions/DataTransferObjects/<Exchange>/`.
The phone already reads Sync's DTOs there, and every owner's adapters may reference it. The
type and member names may change; the JSON property names, kind strings and limits stay
byte-for-byte (ADR 0074 §6), pinned by a round-trip test over a recorded payload.

No `Backlog.Modules.Notifications.Contracts` project is added. `Contracts.<Consumer>` publishes
an owner's surface to one consuming layer (Devbook's `Database`, `UI`); a wire payload is not
Notifications' surface but the exchange's, and a contracts project would make the phone take a
reference to the owner for a format Sync versions.

### 2. A participant port states the owner's decisions

A port is one interface per owning context, named `I<Context>Replication`, as
`ITaskReplication`, `IAnnotationReplication` and `IGitHubSettingsReplication` are. Beside
`ListChangedSince` and `Offer`, it carries one operation per decision the owner makes, phrased
in the exchange's DTOs and answered with an outcome the exchange can act on:

| Stays in Sync (the exchange) | Behind the port (the owner) |
| --- | --- |
| transport, watermarks, retries, ordering by server time, idempotency of a processed record, deleting a consumed server record | whether an inbound record is accepted, refused or already settled, and why |
| device roster and pairing checks, the audit line for a refused device | whether the sender may act on this item (owner check) |
| picking one server copy per id (`TaskFeedMerge.Wins`, `AnnotationMergeOutcome`, `KnowledgeEventMergeOutcome`) | whether that copy beats the local one |
| uploading bytes and reporting the upload | which files belong to a push and recording that they were sent |
| routing a feed record by its kind string | what a kind means and where it is stored |

So `NotificationSyncSession` calls `INotificationReplication.AcceptReply(reply)` and
`CloseOwnedElsewhere(ids)`, and asks it for the screenshots to upload; the reply services, the
owner check and `PublishedRepository.Of` move to `Backlog.Modules.Notifications.Adapters/Sync/`.

### 3. One port per context, extended per exchange

| Port | Answered in | Exchanges |
| --- | --- | --- |
| `ITaskReplication` (extended) | `Work.Adapters/Sync` | tasks, Goals, PhoneGoals, Impediments, Iterations, MyDay, Roadmap |
| `INotificationReplication` | `Notifications.Adapters/Sync` | Notifications |
| `ISessionReplication` | `Sessions.Adapters/Sync` | Sessions; the replica store and the replicated session and activity sources move with it |
| `IEventReplication` | `Events.Adapters/Sync` | KnowledgeEvents, EventAttachment |
| `INoteReplication` | `Inbox.Adapters/Sync` | Note, inbox attachments |
| `IGitHubSettingsReplication` (extended) | `Repositories.Adapters/Sync` | the GitHub feed kinds |

An owner port that Sync answered by wrapping its worker, as `SessionSyncRecordPublisher` answers
`ISessionRecordPublisher`, moves to the owner's adapters over a trigger port Sync declares in
`Sync.Abstractions/Services`, so neither adapters project references the other.

### 4. The ratchet

`Backlog.Modules.Sync.Adapters` drops each owner `.Abstractions` reference when its last
exchange moves. A §4 rule in `InfrastructureKnowsNoContextTests` pins that Sync's client
adapters reference no module but Sync, listing today's five as exceptions that each move
deletes.

## Consequences

```meta
```

- Sync's adapters become owner-blind; adding a feed kind is an owner change plus a kind string.
- `Sync.Abstractions/DataTransferObjects` grows by the phone-read payloads; it is versioned with
  the wire, as it already is for the records.
- `Backlog.Mobile.UI` keeps referencing Sync only; it reads the moved payloads from
  `Sync.Abstractions`.
- Each extended port is touched by several exchanges in turn, so those moves run one after
  another per context.

## Rejected

```meta
```

- **A `Notifications.Contracts` (and `Events.Contracts`) project for the phone-read payloads.**
  Puts an exchange format in the owner and adds an owner reference to the phone; see §1.
- **A mapping-only port, with the owner's behaviour left in Sync.** Leaves Sync deciding
  replies and closures, the rule leak ADR 0074 §3 removes.
- **Sync calling the owner's services directly from a new owner-referencing project.** A
  second project with the same references moves the problem, not the dependency.
- **One port per feed kind.** Seven Work ports for one owner and one registration; the person
  chose one port per context.

## History

```meta
```

| Date | Change | Why |
| --- | --- | --- |
| 2026-12-03 | Proposed and accepted. | Entry 17 of plan `infra-by-technology` was only partly doable; the person asked to design the rest. |
