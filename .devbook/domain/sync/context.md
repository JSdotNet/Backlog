# Sync

```meta
index: root
type: context
c4: [backlog.desktop.sync]
related: [.devbook/arc42/05-building-block-view.md#cloud-service, .devbook/arc42/05-building-block-view.md#desktop-app, .devbook/arc42/08-crosscutting-concepts.md#task-sync, .devbook/arc42/08-crosscutting-concepts.md#session-record-sync, .devbook/arc42/adr/0005-azure-hosted-task-replica-for-multi-device-sync.md, .devbook/arc42/adr/0009-captures-are-a-document-kind-on-the-replica.md, .devbook/arc42/adr/0011-devbook-annotations-are-a-third-replica-container.md, .devbook/arc42/adr/0044-devbook-subject-state-lives-in-backlogs-own-store.md, .devbook/arc42/adr/0014-attachments-travel-through-a-blob-store-beside-the-replica.md, .devbook/arc42/adr/0039-notifications-are-an-owned-document-kind-and-push-only-nudges.md, .devbook/arc42/adr/0050-events-is-its-own-bounded-context.md]
```

Sync keeps one person's data the same on each of their devices. It knows which
devices belong together and carries the documents other contexts write from
one device to the next. It is never the authority for what those documents say.

Inside the boundary:

- the [Owner](domain.md#owner) a set of devices shares, and the partition every
  replicated document is stored under;
- the owner's GitHub sign-in, which enrols the first device and recovers one,
  through [Enrolment Tickets](domain.md#enrolment-ticket);
- device registration: each [Device](domain.md#device), its
  [Device key](domain.md#device-key) or, without one, its
  [Registration credential](domain.md#registration-credential), and the
  [Device token](domain.md#device-token) it trades a
  [Device assertion](domain.md#device-assertion) or that credential for;
- pairing: the [Pairing Code](domain.md#pairing-code) that joins a second device
  to an owner;
- the owner-scoped replicas:
  - the task feed, the session-record feed, the annotation feed and the devbook
    subject feed (local
    [ADR 0044](../../arc42/adr/0044-devbook-subject-state-lives-in-backlogs-own-store.md)),
    each read through a signed [SyncCursor](domain.md#synccursor);
  - the notification feed with its reply mailbox (local
    [ADR 0039](../../arc42/adr/0039-notifications-are-an-owned-document-kind-and-push-only-nudges.md));
  - the knowledge event feed (local
    [ADR 0050](../../arc42/adr/0050-events-is-its-own-bounded-context.md));
- telling a device to pull: the Web PubSub nudge to desktops and the
  Android push to phones;
- the push installation registry: one installation per phone, deleted when the
  phone is revoked (local
  [ADR 0039 §4](../../arc42/adr/0039-notifications-are-an-owned-document-kind-and-push-only-nudges.md#4-the-feed-is-the-truth-and-the-realtime-channel-only-nudges));
- which pushed copy of a document wins, by
  [Change Precedence](domain.md#change-precedence);
- attachment blobs, stored under the owner and served only through the sync
  service (local [ADR 0014](../../arc42/adr/0014-attachments-travel-through-a-blob-store-beside-the-replica.md));
- the claude.ai connector: the OAuth 2.1 authorization server for its one
  [Connector Client](domain.md#connector-client), its
  [Connector Authorizations](domain.md#connector-authorization) and
  [Connector Refresh Tokens](domain.md#connector-refresh-token), and the `/mcp` resource server that takes
  its [Connector token](domain.md#connector-token) (local
  [ADR 0058 §8](../../arc42/adr/0058-agents-and-devices-authenticate-by-grant-and-key-the-owner-by-github-sign-in.md#8-a-remote-agent-reaches-backlog-through-oauth-21-on-the-sync-service));
- the service's version, and whether an app may sync with it at all
  ([Syncing between devices](requirements.md#syncing-between-devices); local
  [ADR 0005 §Version compatibility](../../arc42/adr/0005-azure-hosted-task-replica-for-multi-device-sync.md)).

Outside it: what each document means.

- A task document is [Work](../work/domain.task.md#task)'s.
- A session record is [Sessions](../sessions/domain.session-log.md#session-log)'.
- An annotation and a [devbook subject's state](../devbook/domain.md#subject-state)
  are [Devbook](../devbook/context.md)'s.
- A knowledge event and an event series are
  [Events](../events/domain.md#knowledge-event)'.
- A repository's factory configuration and autonomy record are the Factory's (local
  [ADR 0081 §1](../../arc42/adr/0081-backlog-keeps-each-repositorys-factory-configuration-and-answers-the-sequencer.md#1-one-versioned-configuration-per-repository-in-the-factorys-own-store)).
- A `capture`-kind document becomes an inbox item in the
  [Inbox](../inbox/domain.md#inbox-item) (local
  [ADR 0009](../../arc42/adr/0009-captures-are-a-document-kind-on-the-replica.md)).

Sync stores a document whole, orders it by its stamp and tombstone, and hands it
back. It reads no payload field, and the merge into a device's local store
stays with the owning context. A notification's push preview is
not the payload. The owner writes it on the envelope, so Sync can send the
Android push without opening the document.

The machine itself is the shared
kernel's [Device](../work/domain.md#device). Sync's own
[DeviceId](domain.md#deviceid) names that machine's registration with the sync
service, and is not the same identifier.

Sync runs in two places. The sync service holds the owners, devices, pairing codes
and replicas in the cloud. The sync client, on the desktop and the phone, is the
adapter each downstream context reaches the replica through, and the version check
sits there too. Their projects, routes and containers are the
[Cloud Service](../../arc42/05-building-block-view.md#cloud-service) building block
and the [Desktop App](../../arc42/05-building-block-view.md#desktop-app)'s Sync Client
and Devices settings.

## Taking part in sync

```meta
type: feature-flag
key: sync
default: off
related: [".devbook/domain/sync/features.md#pairing-a-device", ".devbook/domain/sync/features.md#syncing-between-devices", ".devbook/domain/sync/features.md#carrying-captures-to-the-inbox", ".devbook/arc42/08-crosscutting-concepts.md#feature-enablement"]
```

The flag switches whether this machine talks to the sync service at all. Turning
it on lets the device:

- register;
- pair a second device;
- push its task changes, session records, remarks, devbook subject states, factory records and knowledge events;
- pull back what the other devices changed.

A session record travels as metadata only: it never carries a prompt, a
transcript, a working folder or a title (local ADR 0005 §Session records).

It replaced three flags, `device-pairing`, `task-sync` and `session-sync`, whose
keys the app no longer reads; one switch is enough, as
[Session Record Sync](../../arc42/08-crosscutting-concepts.md#session-record-sync)
says.

It ships off and marked `BETA`
([Feature Enablement](../../arc42/08-crosscutting-concepts.md#feature-enablement)).
Its key and where a person's choice is kept are [Sync and Notifications adapters](../../arc42/05-building-block-view.md#sync-and-notifications-adapters). The flag is retired when sync leaves `BETA`.

## Over MCP

This context has no tool group on the [MCP channel](../../arc42/05-building-block-view.md#mcp-channel) (local ADRs 0012, 0073 §6). The sync service runs a `/mcp` endpoint of its own for the claude.ai connector, apart from this channel: it files a capture on the replica, and the desktop picks it up at its next sync (local [ADR 0058 §8](../../arc42/adr/0058-agents-and-devices-authenticate-by-grant-and-key-the-owner-by-github-sign-in.md#8-a-remote-agent-reaches-backlog-through-oauth-21-on-the-sync-service)).

## Dependencies

Sync is upstream of the contexts whose documents it carries. It publishes the
replica protocol as an open host service. Each downstream context reaches it
through an adapter and never sees inside another context's documents. The routes,
containers and adapters are the
[Cloud Service](../../arc42/05-building-block-view.md#cloud-service) building block's.

### Outbound dependencies

| Depends on (context/module) | DDD pattern | Integration mechanism | Contract | Why |
|---|---|---|---|---|
| Shared kernel device identity | Conformist (Sync = conformist) | Shared kernel port | `.devbook/domain/work/domain.md#device` | The installation identity to map its own [DeviceId](domain.md#deviceid) back onto. |

- **Shared kernel device identity:** The service issues its DeviceId at registration, and local readers stamp the installation identity. The client maps this machine's records back onto the shared-kernel identity, so one machine never reads as two.

### Inbound dependents (known)

| Consumer (context/module) | DDD pattern | Integration mechanism | Contract | What it relies on |
|---|---|---|---|---|
| [Work](../work/domain.task.md#task) | OHS + Published Language (Sync = supplier) | Replica push and pull | The Work documents of [Sync and Notifications adapters](../../arc42/05-building-block-view.md#sync-and-notifications-adapters); local ADR 0005 | A task document comes back whole, never moved backwards ([Change Precedence](domain.md#change-precedence)). |
| [Sessions](../sessions/domain.session-log.md#session-log) | OHS + Published Language (Sync = supplier) | Replica push and pull | The Sessions documents of [Sync and Notifications adapters](../../arc42/05-building-block-view.md#sync-and-notifications-adapters); local ADR 0005 §Session records | No machine can overwrite another's record ([Session Record Key](domain.md#session-record-key)). |
| [Devbook](../devbook/context.md) | OHS + Published Language (Sync = supplier) | Replica push and pull | The remark documents of [Sync and Notifications adapters](../../arc42/05-building-block-view.md#sync-and-notifications-adapters); local ADR 0011 | A remark replicates on a task's terms, under Change Precedence. |
| [Devbook](../devbook/domain.md#subject-state) | OHS + Published Language (Sync = supplier) | Replica push and pull | The subject-state documents of [Sync and Notifications adapters](../../arc42/05-building-block-view.md#sync-and-notifications-adapters); local ADR 0044 | A subject's state comes back whole, under Change Precedence with no tombstone. |
| [Notifications](../notifications/context.md) | OHS + Published Language (Sync = supplier) | Replica push and pull, a reply mailbox, and push-only nudges | The Notifications documents of [Sync and Notifications adapters](../../arc42/05-building-block-view.md#sync-and-notifications-adapters); local ADR 0039 | Each notification has one writer, and a reply reaches only its own owner. |
| [Inbox](../inbox/domain.md#inbox-item) | Customer/Supplier (Inbox = customer of the intake channel) | Async handoff through an intake port and an outbox | local ADR 0009; attachments, local ADR 0014 | A capture reaches the desktop once, keyed by its own id. |
| [Events](../events/context.md) | OHS + Published Language (Sync = supplier) | Replica push and pull | The Events documents of [Sync and Notifications adapters](../../arc42/05-building-block-view.md#sync-and-notifications-adapters); local ADR 0050 | A document comes back whole under Change Precedence, a removed event as a tombstone. |

The routes, workers and merges behind each row are the
[Cloud Service](../../arc42/05-building-block-view.md#cloud-service) building block
and the [Desktop App](../../arc42/05-building-block-view.md#desktop-app)'s Sync Client.

- **Tasks:** The merge writes to the local store, and a task document is stored whole. Other kinds ride the task feed under their owners' kind tokens:
  - roadmap plans (local ADR 0018);
  - GitHub settings (local ADR 0021);
  - notes (local ADR 0025);
  - Work's `goal` and `impediment` documents, with the phone's `stand-up-context` and `impediment-edit` (local ADR 0035 §8, §9);
  - the phone's `event-attachment-request`, which a desktop hands to Events (local ADR 0050).

  A `sprint-series` document an older build pushed is read and dropped, never taken as a task.
- **Sessions:** Only whitelisted metadata travels.
- **Devbook, subject state:** The merge applies each pulled state to the subject state store. The replica keeps a state under the one id its subject has on every device. A service not yet deployed with the route reads as "not yet" ([Cloud Service](../../arc42/05-building-block-view.md#cloud-service)).
- **Notifications:** A viewer posts a reply, and the owner lists and deletes replies. A desktop asks for its nudge socket, and a phone registers for the push, which goes only on a transition (local [ADR 0039 §4](../../arc42/adr/0039-notifications-are-an-owned-document-kind-and-push-only-nudges.md#4-the-feed-is-the-truth-and-the-realtime-channel-only-nudges)).
- **Inbox:** How the client hands a capture over and acknowledges it is the [Desktop App](../../arc42/05-building-block-view.md#desktop-app)'s Sync Client. The capture is made on the phone or in the IDE, and its attachments are on the blob store before it names them.
