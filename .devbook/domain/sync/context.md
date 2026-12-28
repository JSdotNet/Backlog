# Sync

```meta
index: root
type: context
c4: [backlog.desktop.sync]
related: [.devbook/architecture/05-building-block-view.md#cloud-service, .devbook/architecture/05-building-block-view.md#desktop-app, .devbook/architecture/adr/0087-multi-device-sync-the-replica-its-documents-and-its-identity.md, .devbook/architecture/adr/0089-devbook-knowledge-where-it-is-read-from-indexed-and-annotated.md, .devbook/architecture/adr/0039-notifications-are-an-owned-document-kind-and-push-only-nudges.md, .devbook/architecture/adr/0101-events-its-own-context-and-its-map.md, .devbook/architecture/02-constraints.md#technical-constraints, .devbook/architecture/07-deployment-view.md#cloud-deployment-azure, .devbook/architecture/08-crosscutting-concepts.md#storage-and-sync, .devbook/architecture/adr/0093-backlogs-mcp-server-hosting-telemetry-grants-and-scopes.md, .devbook/domain/capture/domain.md#capture, .devbook/domain/sessions/domain.session-log.md#session-log, .devbook/domain/sync/domain.md#device-assertion, .devbook/domain/sync/domain.md#ownerid, .devbook/domain/work/domain.task.md#task, .devbook/domain/sessions/features.md#sessions-from-another-machine]
code: [src/Modules/Sync]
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
    [ADR 0089 §14](../../architecture/adr/0089-devbook-knowledge-where-it-is-read-from-indexed-and-annotated.md)),
    each read through a signed [SyncCursor](domain.md#synccursor);
  - the notification feed with its reply mailbox (local
    [ADR 0039](../../architecture/adr/0039-notifications-are-an-owned-document-kind-and-push-only-nudges.md));
  - the knowledge event feed (local
    [ADR 0101](../../architecture/adr/0101-events-its-own-context-and-its-map.md));
- telling a device to pull: the Web PubSub nudge to desktops and the
  Android push to phones;
- the push installation registry: one installation per phone, deleted when the
  phone is revoked (local
  [ADR 0039 §4](../../architecture/adr/0039-notifications-are-an-owned-document-kind-and-push-only-nudges.md#4-the-feed-is-the-truth-and-the-realtime-channel-only-nudges));
- which pushed copy of a document wins, by
  [Change Precedence](domain.md#change-precedence);
- attachment blobs, stored under the owner and served only through the sync
  service (local [ADR 0087 §9](../../architecture/adr/0087-multi-device-sync-the-replica-its-documents-and-its-identity.md));
- the claude.ai connector: the OAuth 2.1 authorization server for its one
  [Connector Client](domain.md#connector-client), its
  [Connector Authorizations](domain.md#connector-authorization) and
  [Connector Refresh Tokens](domain.md#connector-refresh-token), and the `/mcp` resource server that takes
  its [Connector token](domain.md#connector-token) (local
  [ADR 0093 §19](../../architecture/adr/0093-backlogs-mcp-server-hosting-telemetry-grants-and-scopes.md#19-a-remote-agent-comes-through-oauth-21-on-the-sync-service));
- the service's version, and whether an app may sync with it at all
  ([Syncing between devices](requirements.md#syncing-between-devices); local
  [ADR 0087 §14](../../architecture/adr/0087-multi-device-sync-the-replica-its-documents-and-its-identity.md)).

Outside it: what each document means.

- A task document is [Work](../work/domain.task.md#task)'s.
- A session record is [Sessions](../sessions/domain.session-log.md#session-log)'.
- An annotation and a [devbook subject's state](../devbook/domain.md#subject-state)
  are [Devbook](../devbook/context.md)'s.
- A knowledge event and an event series are
  [Events](../events/domain.md#knowledge-event)'.
- A repository's autonomy record is the Factory's (local
  [ADR 0094 §22](../../architecture/adr/0094-agent-sessions-requests-dispatch-questions-loops-and-limits.md#22-the-repository-commits-its-factory-configuration-and-backlog-keeps-the-autonomy-record)).
- A `capture`-kind document becomes an inbox item in the
  [Inbox](../inbox/domain.md#inbox-item) (local
  [ADR 0087 §7](../../architecture/adr/0087-multi-device-sync-the-replica-its-documents-and-its-identity.md)).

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
[Cloud Service](../../architecture/05-building-block-view.md#cloud-service) building block
and the [Desktop App](../../architecture/05-building-block-view.md#desktop-app)'s Sync Client
and Devices settings.

**Task Sync**

Local ADR 0087 settles the direction for the Task aggregate. All of it is built, including the identity model (pairing, tokens and the query-scoping check) and the Cosmos replica with its change feed and reconciliation.

The service is provisioned by hand (`.devbook/architecture/07-deployment-view.md#provisioning-and-delivery`). The desktop half sits behind the `Beta`-status `sync` feature flag, off by default. Tombstone expiry is the one behaviour here that nothing local can exercise.

Tasks are one kind of the synced state under [Storage and Sync](../../architecture/08-crosscutting-concepts.md#storage-and-sync); session records travel on different terms ([Session Record Sync](context.md)).

**Reconciliation between equals, not client and server.** Each device's SQLite
database is canonical for that device. Azure holds a replica and the change feed
over it. That replica carries no invariants, query paths, or domain logic.

```mermaid
sequenceDiagram
    participant A as Desktop A (canonical)
    participant S as Sync Service
    participant C as Cosmos DB (tasks container)
    participant B as Desktop B (canonical)

    Note over A: Edit applied locally first — never blocks on network
    A->>A: status = in_progress, stamp updated_at
    A->>S: POST /api/sync/tasks (changed since watermark)
    S->>C: Upsert document, Cosmos assigns _ts
    B->>S: GET /api/sync/tasks?since={token}
    S->>C: Read change feed from token
    C-->>S: Changed documents, ordered by _ts
    S-->>B: Documents + next token
    B->>B: Last-write-wins, then persist locally
```

- **Every task carries `updated_at` and `deleted_at`.** The device stamps the
  first on each mutation. The second marks a tombstone
  (`.devbook/domain/work/domain.md#tombstone`), because a deletion has to
  replicate and a row that is simply gone cannot.
- **The server orders, the device does not.** The Cosmos `_ts` assigned on write
  orders the feed, `updated_at` breaks ties, and the device id breaks those, so a
  skewed clock discards no edit ([local ADR 0087](../../architecture/adr/0087-multi-device-sync-the-replica-its-documents-and-its-identity.md#5-the-later-stamp-wins-the-whole-document-on-both-ends)).
- **Nothing moves a document backwards.** Whether a copy *replaces* one already
  held has one answer at both ends. The replica on a push and the device on a pull
  take only a later version by `updated_at`, or a tombstone of the very version
  held (local ADR 0087).
- **Resolution is per whole document**, as the aggregate is persisted everywhere
  else ([local ADR 0087](../../architecture/adr/0087-multi-device-sync-the-replica-its-documents-and-its-identity.md#5-the-later-stamp-wins-the-whole-document-on-both-ends)).
- **A local write is pushed within seconds, not on the next tick.** The
  five-minute schedule is the budget for a quiet machine. It is also the whole
  window in which two machines can edit one task without either knowing, and
  whole-document resolution drops one side when they do. The repository announces
  every local write, and the loop runs a cycle a few seconds after the last one, so
  the window is seconds wide. A document applied from the replica is written
  through the same repository and is deliberately not announced.
- **Progress belongs to one identity.** The push watermark says what one owner's
  replica has accepted from one device, and the pull cursor is signed for one
  owner. Carried over to another owner, the watermark would hold back everything below it, so
  [both start over](requirements.md#requirement-sync-progress-belongs-to-one-owner-and-device)
  on a desktop that forgot its registration and registered or paired again. The rule
  holds for the task, session, annotation, devbook subject, knowledge event and factory
  feeds. The notification feed
  [keeps its progress](requirements.md#requirement-notification-progress-survives-pairing-again-under-one-owner)
  under the same owner.
- **Pairing, and one owner sign-in.** The first device enrols through the owner's
  GitHub sign-in, under the pinned `Owner:OwnerId` or an id derived from the GitHub
  user id ([OwnerId](domain.md#ownerid)). A second device is paired
  with a short code entered once, out of band. Each signs a short-lived
  [Device assertion](domain.md#device-assertion) with its own
  non-exportable key and exchanges it for a short-lived JWT. A host with no key
  store holds a registration credential instead; today that is the mobile web
  harness.
  `ownerId` is the Cosmos partition key of the replica
  containers. The registry that holds the devices and codes is persisted in
  Cosmos as well, so a pairing survives a restart of the service.
  The desktop that showed a code learns of its redemption by reading the owner's
  device list while the code is open; the service sends it nothing. It then asks
  "Pair *device name*?" in a notification only that desktop can answer
  ([Notifications](../notifications/context.md)).
- **The partition key authorizes nothing.** The service confines a device ([Storage and Sync](../../architecture/08-crosscutting-concepts.md#storage-and-sync)), because Cosmos cannot authorize a device-session principal it has never heard of.
- **Tombstones expire after 180 days** ([Storage and Sync](../../architecture/08-crosscutting-concepts.md#storage-and-sync)).
  The number outlasts how long a device may stay offline, so no returning device resurrects a deleted task ([local ADR 0087](../../architecture/adr/0087-multi-device-sync-the-replica-its-documents-and-its-identity.md#3-retention-is-container-ttl-not-code)). The adapter stamps the expiry on every tombstone, but **nothing local can show it working**, since the Cosmos emulator does not honour TTL.
- **A cycle against a newer service sends nothing.** While the service reports a
  version above the app's (local ADR 0087 §14), each cycle stops
  before its first request, and the person reads why. The push watermark and the
  pull cursor do not move, so everything waiting goes once the app is updated or
  the service rolled back.

**Session Record Sync**

Session records replicate through the same service and the same pairing identity
into the `sessions` container. They reconcile on different terms, as a consequence
of who writes them.

`Backlog.Sync.Api` serves two session operations (local ADR 0087 §6), over the
`sessions` container that the AppHost and `infra/sync/main.bicep` declare:

- `POST /api/sync/sessions` pushes the records a machine has read since its
  watermark.
- `GET /api/sync/sessions?since={token}` pulls the other environments' records
  from a cursor.

Both sit behind the paired-device identity and the query-scoping check task sync
uses. On the device, an exchange runs on its own schedule. What it pulls is
composed into the session list a person already reads, not shown apart from it.

The desktop half sits behind the one `Beta`-status `sync` feature flag, off by default, that also gates pairing and the task loop. One switch is enough because the question is whether this machine takes part in sync at all, and the [sanitization boundary](../../architecture/12-glossary.md#terms) makes that answer safe to give.

Two behaviours rest on a store nothing local has exercised. The change feed the
pull reads needs a real Cosmos, emulator or deployed, and the unit suite runs
against an in-memory replica instead. The twelve-month container `defaultTtl`
([Storage and Sync](../../architecture/08-crosscutting-concepts.md#storage-and-sync)) is deployed-only behaviour, because the
emulator does not honour TTL.

A device keeps the records it pushed when they come back down the feed. A session
whose transcript the assistant has cleaned away is therefore still answered from
its record. The local reading of a session wins wherever there is one.

A pull keeps what it read in one write, made when the pull ends. That holds
whichever way it ends: at the end of the feed, on a failed page, on an exception or
on a cancellation. Only then does it save the cursor that covers those records. The
activity log names the sessions the pull received only after both writes.

The replica store writes its file to a sibling and moves it over the original, so the
file is replaced whole or not at all. The cursor therefore never runs ahead of the
records it covers. A pull the process did not survive is read again from the last
cursor it saved. That costs repeated work and loses nothing, because a record
merges idempotently on its identity and server timestamp.

A cycle against a sync service newer than the app sends nothing, as under [Task Sync](context.md). The watermark and cursor stay put, and the records still to push go once the app is updated.

- **Single-writer, so last-write-wins does not apply.** A session ran on one
  machine and only that machine holds the evidence for it, so there is never a
  second version to discard. The conflict policy under
  `.devbook/architecture/08-crosscutting-concepts.md#task-sync`, and the silent loss it accepts,
  is not reachable here.
- **Machine-stamped and append-only.** Each record names the machine that wrote
  it, and that machine is not on the wire. The service stamps it from the caller's
  validated token, so a caller cannot compose a record attributed to another box.
  The document is keyed on that machine, the agent kind and the session id
  together. That puts single-writer in the shape of the store rather than in a
  check somebody has to keep. A machine can only address records under its own
  device id. A session that moves gets a later record rather than an edit to an
  earlier one, so the container needs neither a tombstone nor an `updated_at`.

**The sanitization boundary is a whitelist, not a filter.** A filter that misses a
field leaks it; a whitelist that misses one merely omits it. A record carries these
fields and nothing else:

| Group | Fields |
|---|---|
| Identity | session id, agent kind, machine id, machine name |
| Place | repository alias, resolved repository alias, branch, worktree key |
| Time | started at, last activity at, turn count, duration, runs and waits, human turns, usage-limit refusals |
| Description | title, entrypoint (`claude-desktop`, `cli`), the pull requests the session linked, token usage per model |

- **Identity:** the service stamps the machine id from the token. The machine name is a
  display label only.
- **Place:** The repository alias is never a path. The resolved repository alias names the
  registered clone the working folder lay in, as an alias. The worktree key is the
  folder's leaf and eight hex characters of a one-way hash of its path.
- **Time:** Runs and waits are pairs of timestamps, and human turns are instants.

A record never carries a prompt, tool output, file contents or a working folder's path. The title is the one prompt-derived exception. Adding a field is a decision taken in local ADR 0087, which argues each one, never in the pushing code.

- **Sections key on the machine id.** The machine name is a label, and a rename
  does not move the id.
- **The intervals travel because a transcript does not.** The Dashboard folds
  per-machine active and waiting time out of transcript bodies. The machine that
  holds them folds, and the result crosses.
- **Lists are capped.** Runs, waits and human turns are capped at 500 per list,
  and the service refuses a longer one. Null means "no record", and an empty list
  means "a record that held nothing". The wire, the replica file and the store all
  keep that distinction.

## Taking part in sync

```meta
type: feature-flag
key: sync
default: off
related: [".devbook/domain/sync/features.md#pairing-a-device", ".devbook/domain/sync/features.md#syncing-between-devices", ".devbook/domain/sync/features.md#carrying-captures-to-the-inbox", ".devbook/architecture/08-crosscutting-concepts.md#feature-enablement"]
```

The flag switches whether this machine talks to the sync service at all. Turning
it on lets the device:

- register;
- pair a second device;
- push its task changes, session records, remarks, devbook subject states, autonomy records and knowledge events;
- pull back what the other devices changed.

A session record travels as metadata only: it never carries a prompt, a
transcript, a working folder or a title (local ADR 0087 §6).

It replaced three flags, `device-pairing`, `task-sync` and `session-sync`, whose
keys the app no longer reads; one switch is enough, as
[Session Record Sync](context.md)
says.

It ships off and marked `BETA`
([Feature Enablement](../../architecture/08-crosscutting-concepts.md#feature-enablement)).
Its key and where a person's choice is kept are [Sync and Notifications adapters](../../architecture/05-building-block-view.md#sync-and-notifications-adapters). The flag is retired when sync leaves `BETA`.

## Over MCP

This context has no tool group on the [MCP channel](../../architecture/05-building-block-view.md#mcp-channel) (local ADRs 0093 §1, 0085 §2). The sync service runs a `/mcp` endpoint of its own for the claude.ai connector, apart from this channel. It files a capture on the replica, and the desktop picks it up at its next sync (local [ADR 0093 §19](../../architecture/adr/0093-backlogs-mcp-server-hosting-telemetry-grants-and-scopes.md#19-a-remote-agent-comes-through-oauth-21-on-the-sync-service)).

## Interfaces

**Errors at the sync edge.** Every failure the sync service answers under `/api/sync` is an
RFC 9457 Problem Details body, as org ADR 0009 asks. The body carries
`type`, `title`, `status`, `traceId`, and for a handler's error also `detail` and the `code` a
client branches on. A handler's error is a `Result`'s `Error`, from the
[JSdotNet.Domain](../../architecture/building-blocks/jsdotnet-domain.md) building block.

| Failure | Answered by | Status |
| --- | --- | --- |
| A body missing a field its request record marks `[Required]` | built-in minimal-API validation (`AddValidation()`) | 400, with an `errors` extension |
| A body that is not JSON | the framework, through the exception handler | 400 |
| No valid device token | the bearer handler's challenge | 401 |
| A handler's `Error` | `SyncResults`, one switch over its code, then its `ErrorType` | 400, 403, 404 or 409 by type; 401, 403, 413, 415, 429, 502 or 503 for named codes |
| An exception nobody expected | the exception handler | 500, without internals |

- **Validation stays at the edge:** the attributes say only that a field is present. What a
  value means, such as a device name the model accepts, stays with the handler and the model,
  which answer with their own code.
- **Proved per route:** `SyncProblemDetailsCoverageTests` reads every route the service maps
  and probes each one without a token, with an empty object and with a body that is not JSON.
  `SyncResultsProblemTests` renders every code in `SyncErrorCodes` under every `ErrorType`.
- **Routes with a contract of their own:** the OAuth authorization server answers RFC 6749
  error bodies and browser pages (local ADR 0093 §19). The GitHub callback is a browser
  redirect, `/mcp` answers JSON-RPC, and `/` describes the service. The coverage test pins
  this list, so a new root route must be placed on one side.
- **API reference:** in Development the service maps its OpenAPI document and renders it with
  Scalar at `/scalar`. A deployed service maps neither.

## Structure

| Project | Holds |
| --- | --- |
| `Backlog.Modules.Sync.Contracts` | The wire contracts, routes and error codes both halves share, and the participant ports each owner answers |
| `Backlog.Modules.Sync` | The service's aggregates, its ports, its in-memory adapters and one file per use case |
| `Backlog.Sync.Api` | The sync service's HTTP host under `src/App`, with the connector's OAuth and `/mcp` endpoints and the service's Cosmos, Blob Storage, Web PubSub and Notification Hubs adapters |
| `Backlog.Modules.Sync.Adapters` | The sync client: pairing, the device's keys, and the push and pull loops |
| `Backlog.Modules.Sync.UI` | The Devices settings |

`code` names the module's folder alone, because the C4 component level draws this chapter's
element, a component of the desktop app, from it. `Backlog.Sync.Api` is the
[Cloud Service](../../architecture/05-building-block-view.md#cloud-service), a container of its own.

Sync keeps its adapters out of the module
([local ADR 0085 §11](../../architecture/adr/0085-solution-structure-modules-use-case-files-and-contracts.md#11-sync-stays-apart-and-its-ports-carry-the-owners-decisions)).
The desktop and the phone run the client half, the cloud host runs the service's domain on Cosmos
DB, and `Backlog.Modules.Sync` references no `Backlog.Infrastructure.*` project. Inside it a use
case takes the shape Work's Tasks pilot set
([local ADR 0085 §6](../../architecture/adr/0085-solution-structure-modules-use-case-files-and-contracts.md#6-a-use-case-is-one-file)),
as one area in the module's own namespace. Each of the 43 is a `public static class` at the
module's root holding its `Command` or `Query` and its `Handler`, such as `PushTasks` or
`RedeemPairingCode`. Its callers are the cloud host's endpoints alone, so none is published in
`Sync.Contracts` and the module has no tool.

A handler answers a wire record from `Sync.Contracts`, or its own `Response` where the answer is
the module's: `CaptureInboxItem`, `CompleteConnectorSignIn`, `StoreAttachment` and
`DescribeConnectorConsent`. The sign-in steps answer the redirect `Uri`. The queries read the
exchange's own stores, whose documents are the wire records, rather than a read port; each is a
written exception in `UseCaseFileTests`. No aggregate takes more than one data input, and Sync
raises no change signal.

```text
Backlog.Modules.Sync/
├── PushTasks.cs …        one file per use case: Command or Query, Handler, its own Response
├── Domain/               the aggregates, the owner scope, cursors and the precedence rules
├── Ports/                the stores the use cases need: replicas, registry, attachments, channels
├── Adapters/             the in-memory stores the module runs on before Cosmos does
├── Services/             what the use cases share: CaptureDocuments, the connector helpers, the crypto ports
├── Observability/        SyncTelemetry
└── Extensions/           AddSyncModule()
Backlog.Modules.Sync.Contracts/
├── DataTransferObjects/  the wire records the desktop, the phone and the cloud share
└── Services/             the participant ports each owner answers, and the triggers Sync answers
```

`Backlog.Modules.Sync` holds six aggregates: a device, a pairing code, an enrolment ticket,
and the connector's client, authorization and refresh token. They run in the sync service,
not on the desktop that hosts this context's component:

![Code — Sync](c4:backlog-desktop-sync-code)

## Dependencies

Sync is upstream of the contexts whose documents it carries. It publishes the
replica protocol as an open host service. Each downstream context reaches it
through an adapter and never sees inside another context's documents. The routes,
containers and adapters are the
[Cloud Service](../../architecture/05-building-block-view.md#cloud-service) building block's.

### Outbound dependencies

| Depends on (context/module) | DDD pattern | Integration mechanism | Contract | Why |
|---|---|---|---|---|
| Shared kernel device identity | Conformist (Sync = conformist) | Shared kernel port | `.devbook/domain/work/domain.md#device` | The installation identity to map its own [DeviceId](domain.md#deviceid) back onto. |

- **Shared kernel device identity:** The service issues its DeviceId at registration, and local readers stamp the installation identity. The client maps this machine's records back onto the shared-kernel identity, so one machine never reads as two.

### Inbound dependents (known)

| Consumer (context/module) | DDD pattern | Integration mechanism | Contract | What it relies on |
|---|---|---|---|---|
| [Work](../work/domain.task.md#task) | OHS + Published Language (Sync = supplier) | Replica push and pull | The Work documents of [Sync and Notifications adapters](../../architecture/05-building-block-view.md#sync-and-notifications-adapters); local ADR 0087 | A task document comes back whole, never moved backwards ([Change Precedence](domain.md#change-precedence)). |
| [Sessions](../sessions/domain.session-log.md#session-log) | OHS + Published Language (Sync = supplier) | Replica push and pull | The Sessions documents of [Sync and Notifications adapters](../../architecture/05-building-block-view.md#sync-and-notifications-adapters); local ADR 0087 §6 | No machine can overwrite another's record ([Session Record Key](domain.md#session-record-key)). |
| [Devbook](../devbook/context.md) | OHS + Published Language (Sync = supplier) | Replica push and pull | The remark documents of [Sync and Notifications adapters](../../architecture/05-building-block-view.md#sync-and-notifications-adapters); local ADR 0087 §8 | A remark replicates on a task's terms, under Change Precedence. |
| [Devbook](../devbook/domain.md#subject-state) | OHS + Published Language (Sync = supplier) | Replica push and pull | The subject-state documents of [Sync and Notifications adapters](../../architecture/05-building-block-view.md#sync-and-notifications-adapters); local ADR 0089 §14 | A subject's state comes back whole, under Change Precedence with no tombstone. |
| [Notifications](../notifications/context.md) | OHS + Published Language (Sync = supplier) | Replica push and pull, a reply mailbox, and push-only nudges | The Notifications documents of [Sync and Notifications adapters](../../architecture/05-building-block-view.md#sync-and-notifications-adapters); local ADR 0039 | Each notification has one writer, and a reply reaches only its own owner. |
| [Inbox](../inbox/domain.md#inbox-item) | Customer/Supplier (Inbox = customer of the intake channel) | Async handoff through an intake port and an outbox | local ADR 0087 §7; attachments, local ADR 0087 §9 | A capture reaches the desktop once, keyed by its own id. |
| [Events](../events/context.md) | OHS + Published Language (Sync = supplier) | Replica push and pull | The Events documents of [Sync and Notifications adapters](../../architecture/05-building-block-view.md#sync-and-notifications-adapters); local ADR 0101 | A document comes back whole under Change Precedence, a removed event as a tombstone. |

The routes, workers and merges behind each row are the
[Cloud Service](../../architecture/05-building-block-view.md#cloud-service) building block
and the [Desktop App](../../architecture/05-building-block-view.md#desktop-app)'s Sync Client.

- **Tasks:** The merge writes to the local store, and a task document is stored whole. Other kinds ride the task feed under their owners' kind tokens:
  - roadmap plans (local ADR 0088 §4);
  - GitHub settings (local ADR 0088 §6 and §7);
  - notes (local ADR 0088 §8);
  - Work's `goal` and `impediment` documents, with the phone's `stand-up-context` and `impediment-edit` (local ADR 0097 §7, §8);
  - the phone's `event-attachment-request`, which a desktop hands to Events (local ADR 0101).

  A `sprint-series` document an older build pushed is read and dropped, never taken as a task.
- **Sessions:** Only whitelisted metadata travels.
- **Devbook, subject state:** The merge applies each pulled state to the subject state store. The replica keeps a state under the one id its subject has on every device. A service not yet deployed with the route reads as "not yet" ([Cloud Service](../../architecture/05-building-block-view.md#cloud-service)).
- **Notifications:** A viewer posts a reply, and the owner lists and deletes replies. A desktop asks for its nudge socket, and a phone registers for the push, which goes only on a transition (local [ADR 0039 §4](../../architecture/adr/0039-notifications-are-an-owned-document-kind-and-push-only-nudges.md#4-the-feed-is-the-truth-and-the-realtime-channel-only-nudges)).
- **Inbox:** How the client hands a capture over and acknowledges it is the [Desktop App](../../architecture/05-building-block-view.md#desktop-app)'s Sync Client. The capture is made on the phone, and its attachments are on the blob store before it names them. A capture is a `capture`-kind document on the task feed, with no second sync path. The phone rewords one through the inbox edit route and withdraws one through the acknowledgement route; the desktop's route or archive goes back as a tombstone.
