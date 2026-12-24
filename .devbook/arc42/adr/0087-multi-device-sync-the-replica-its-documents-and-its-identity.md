# ADR 0087: Multi-device sync: the replica, its documents and its identity

```meta
date: 2026-12-23
related: [".devbook/arc42/02-constraints.md#technical-constraints", ".devbook/arc42/06-runtime-view.md#mobile-note-sync", ".devbook/arc42/07-deployment-view.md#cloud-deployment-azure", ".devbook/arc42/07-deployment-view.md#provisioning-and-delivery", ".devbook/arc42/08-crosscutting-concepts.md#storage-and-sync", ".devbook/arc42/08-crosscutting-concepts.md#authentication-and-authorization", ".devbook/arc42/09-architecture-decisions.md", ".devbook/arc42/11-risks-and-technical-debt.md", ".devbook/arc42/adr/guidelines/0003-aspire-configuration-and-infrastructure.md", ".devbook/arc42/adr/guidelines/0005-persistence.md", ".devbook/arc42/adr/guidelines/0009-http-api.md", ".devbook/arc42/adr/guidelines/0011-security.md", ".devbook/arc42/adr/0089-devbook-knowledge-where-it-is-read-from-indexed-and-annotated.md", ".devbook/arc42/adr/0039-notifications-are-an-owned-document-kind-and-push-only-nudges.md", ".devbook/arc42/adr/0093-backlogs-mcp-server-hosting-telemetry-grants-and-scopes.md", ".devbook/arc42/adr/0085-solution-structure-modules-use-case-files-and-contracts.md", ".devbook/arc42/adr/0086-local-persistence-sqlite-units-of-work-and-the-change-journal.md", ".devbook/arc42/adr/0088-what-rides-the-task-feed.md", ".devbook/domain/sync/context.md", ".devbook/domain/capture/domain.md#capture", ".devbook/domain/devbook/context.md", ".devbook/domain/inbox/domain.md#inbox-item", ".devbook/domain/sessions/dependencies.md", ".devbook/domain/sessions/domain.session-log.md#session-log", ".devbook/domain/work/domain.task.md#task", ".devbook/domain/work/domain.md#device", ".devbook/design/interaction-guidelines.md#save-timing-and-debounce"]
c4: [backlog.cloud, backlog.cloudDb, backlog.attachments]
c4-touches: [backlog.taskStore, backlog.mobile, backlog.ide, backlog.desktop, backlog.desktop.sessions, backlog.desktop.inbox, backlog.desktop.devbook, github]
```

Azure hosts a replica of what a person's devices share, and a change feed over it. Each
device's local store stays canonical, so sync is reconciliation between equals. One service
stands in front of the replica and keeps every device inside its owner's partition.

## Status

```meta
```

Accepted, 2026-12-20, in plan `backlog-solution-refactor`. A **local** decision: it applies
inherited ADRs 0003, 0005, 0009 and 0011 to the cloud tier and keeps the differences it names.
Every bare ADR number below means the local one.

Everything here is built and in service, behind the one `sync` feature flag (Beta, off by
default), except:

| Section | Not built |
| --- | --- |
| §10 | The sparse rank key, and the end of renumbering after a delete |
| §12 | The per-address rate limits and their architecture test |
| §13 | The generated client for the VS Code extension |

Four parts were still proposed in the records they come from, and this record takes them over
as they stood: the hand-written Bicep (§4), keeping GitHub identity without an OIDC provider
(§11), the rate limits (§12) and the shared contract assembly (§13).

## Context

```meta
```

This record merges ADR 0005 (the replica), 0009 (captures), 0011 (devbook remarks), 0014
(attachments), 0063 (Bicep through `azd`), 0065 (the shared contract assembly) and 0066
(identity and rate limits).

**File sync lost data.** A workspace root on OneDrive held `backlog.db`, and two machines wrote
it. That produced six conflicted copies, and edits made on one machine were silently reverted on
the other. OneDrive cannot merge a binary file, and the `-wal` and `-shm` sidecars sync out of
step with the database, which rolls back committed transactions.

**Three constraints bound the answer** (`.devbook/arc42/02-constraints.md`): the local store is
canonical, every core workflow runs offline, and the cloud is a thin sync layer that holds no
canonical domain data. Moving the task store to Azure would break all three.

**The phone and the IDE share no folder with a desktop.** The phone pushes a capture over HTTP,
so whatever carries the state has to be reachable that way.

## Decision

```meta
```

### 1. What syncs, and what stays on the device

```meta
```

| Syncs | Terms |
| --- | --- |
| Tasks | Last write wins on the whole document (§5) |
| The other documents on the task feed, among them captures and notes | §7 for captures, ADR 0088 for the rest |
| Session records | One writer each, a field whitelist (§6) |
| Remarks on devbook chapters | The task terms, in a container of their own (§8) |
| Notifications and their replies | ADR 0039 |
| Devbook subject state, knowledge events, factory configurations | ADRs 0089 §14, 0101 and 0094 §22 |
| The files of a capture, a note and a notification | Beside the replica, in a blob store (§9) |

Four things stay on the device, on purpose:

- **Agent transcripts.** Prompts, tool output and file contents never leave the machine. §6 is
  the boundary that lets a session record leave it.
- **Workspace settings.** They describe one machine's disk. The repository registry and the
  GitHub account identities hold no path and no secret, so they travel (ADR 0088 §6 and §7).
- **Feature flags.** A flag records how one machine is being tried out.
- **The derived devbook layer.** It is regenerated on each machine, never shipped (ADR 0089 §1).

### 2. The store is Cosmos DB, with one container per kind of record

```meta
```

**Azure Cosmos DB for NoSQL, serverless: one account, one database.** A replica container is
partitioned on `/ownerId`. A container that has to find out the owner is partitioned on `/id`.

| Container | Partition | Holds |
| --- | --- | --- |
| `tasks` | `/ownerId` | Tasks and the documents of ADR 0088 |
| `sessions` | `/ownerId` | Session records (§6) |
| `annotations` | `/ownerId` | Remarks (§8) |
| `devbookSubjects`, `knowledgeEvents`, `factoryConfigurations` | `/ownerId` | ADRs 0089 §14, 0101 and 0094 §22 |
| `notifications`, `notificationReplies` | `/ownerId` | ADR 0039 |
| `devices`, `pairingCodes` | `/id` | The device registry (§11) |
| `assertionReplays`, `connectorCredentials` | `/id` | ADR 0093 §16 and §19 |

Cosmos, for three reasons that each hold alone:

- **Serverless has no floor.** One person's traffic costs cents a month.
- **The aggregate is already a document.** The whole task is written in one upsert.
- **The change feed is the sync protocol.** "What changed since my cursor" is native, ordered
  and durable.

**One container per kind** because a container is one change feed, one indexing policy and one
retention. Session records move more often than tasks, so on one feed they would set its pace
and its cost. Serverless charges nothing per container. A record rides the `tasks` container
only when it fits a task-shaped document (ADR 0088 §1).

**The replica is substrate.** No invariant is enforced there, no screen is answered from it, and
no domain logic runs against it. The service relays documents and reads only what routing,
precedence and the release of files need. The replica writes through the Cosmos SDK, without
EF Core (ADR 0086 §3).

### 3. Retention is container TTL, not code

```meta
```

| Container | Expires |
| --- | --- |
| `tasks`, `annotations` | A tombstone after **180 days**, stamped per document. A live document never does. |
| `sessions` | The whole record after **12 months** |
| `notifications`, `notificationReplies` | As ADR 0039 says |
| `pairingCodes` | The code's window plus a grace. The handler's own expiry check is what refuses a stale code. |
| `assertionReplays`, `connectorCredentials` | Per document (ADR 0093 §16 and §19) |
| `devices`, `devbookSubjects`, `knowledgeEvents`, `factoryConfigurations` | Never |

No reaper runs, so none can fail silently. 180 days is how long a device may plausibly stay
offline: a tombstone that expires earlier lets a returning device push its live copy and
resurrect the task. A device gone longer is paired again.

The Cosmos emulator does not honour TTL, so these numbers are deployed-only behaviour.

### 4. The service scales to zero and deploys from hand-written Bicep through `azd`

```meta
```

**Azure Container Apps, consumption plan, scale to zero**, hosts `src/App/Backlog.Sync.Api`.
A personal tool costs nothing while nobody syncs, and the AppHost models the same `sync`
resource. Local runs use the Cosmos emulator and Azurite, so no cloud account is needed.

**`infra/sync/main.bicep`, deployed by `azd` to one environment, is the infrastructure.**
GitHub Actions signs in with OIDC federated credentials, so no secret is stored. This is a
deliberate difference from the **Infrastructure** rule of inherited ADR 0003, which generates
the Bicep from the AppHost. Most of the AppHost exists for development, while the deployed
service holds the owner's only cloud data, under container names and partition keys that cannot
be recreated. Pinning every name through customization hooks would cost as much as the Bicep it
replaces.

- No deployed resource is changed in the portal. Every change lands in the Bicep.
- The AppHost models every resource that runs locally. A setting it declares is passed to the
  Bicep as a parameter of the same name.
- Revisit this when `aspire deploy` can adopt existing resources by name, or when the cloud tier
  gains a second deployable.

### 5. The later stamp wins the whole document, on both ends

```meta
```

- **Every task carries `updated_at` and `deleted_at`.** The device stamps `updated_at` in UTC on
  every mutation. `deleted_at` is a tombstone, because a row that is gone cannot replicate.
- **New items always create; edits are last write wins on the whole document.** The aggregate
  is written whole everywhere else, and the domain has no rule for merging two statuses.
- **A push never moves a document backwards.** The replica takes a pushed copy only when it is a
  later version than the one it holds: a later `updated_at`, or a tombstone against a live copy
  on a tie. An identical copy changes nothing. `TaskChangePrecedence` holds the rule. The Cosmos
  adapter reads, compares and writes against the etag, and reads again on a race. The response's
  `accepted` count leaves out what was refused.
- **A pull never does either.** The device applies the same rule to what it pulls
  (`TaskFeedMerge`), whatever its push watermark says. An older copy is refused and an equal one
  is an echo.
- **A capture's tombstone is final**, whatever the stamps (§7).
- **The server orders the feed.** Cosmos assigns `_ts` on write. Within one page the winner is
  decided by `_ts`, then the device stamp, then the device id, so two devices never flap.

Both ends need the rule because a device pushes everything above its watermark, and what it just
pulled sits above it too. When arrival order decided, that echo replaced a newer edit or a
tombstone, and deleted work came back.

**The cursor is signed and carries the owner.** A Cosmos continuation embeds its partition, so a
token minted for one owner and replayed by another would read the first owner's feed. Devices get
an HMAC-signed cursor, and the service checks its owner before it touches the replica.

**Offline is unchanged.** The device reads and writes its local database and never waits for the
network. Each feed has its own background loop, with its watermark and cursor in a per-user file,
never in `backlog.db` or under the workspace root. The loops start staggered and share no state,
so one that fails leaves the others running. All of them answer to the `sync` flag and to the
device being paired.

### 6. Session records are single-writer and a whitelist of fields

```meta
```

**One machine writes each record.** A session ran on one machine, and only that machine holds the
evidence. The document key carries the machine, the agent kind and the session id, and the
service stamps the machine from the caller's token, so a device can address nothing outside its
own records. Last write wins does not apply, because there is never a second writer. A session
that moves is pushed again as a later record. There is no tombstone: the TTL removes it.

**A record carries these twenty fields and nothing else:**

| Fields | What they are, and their bound |
| --- | --- |
| Session id, agent kind | The identity. An id alone is not one, because two agents may issue the same string. |
| Machine id, machine name | The identity of the machine, and a label that is never an identity |
| Repository alias, branch | The alias, never the path |
| Resolved repository alias | The registered clone the pushing machine found the session's folder in. A field of its own, because it is a fact about that machine's registrations and not about the session. |
| Started at, last activity at, turn count, duration | When it ran, and how much |
| Active runs, waits | Pairs of instants, at most 500 each |
| Human turns | The instants of the person's turns, at most 500 (ADR 0096) |
| Title | The session's name in a list, at most 500 characters |
| Worktree key | The folder's leaf and eight hex characters of a one-way hash of its path |
| Limit hits | The refusals for a usage limit, as instants and the assistant's own tokens, at most 100 |
| Entrypoint | Where the agent was run from |
| Pull requests | The pull requests the session linked itself to, at most 100 |
| Model usage | Token counts per model, at most 20 models |

- **A whitelist, not a filter.** A filter that misses a field leaks it; a whitelist that misses
  one omits it. **Adding a field is a decision taken in this table**, not in the pushing code.
- **Never a prompt, tool output, file contents or the working folder.** The title is the one
  exception, by the owner's decision. It can repeat words the person typed, and an id does not
  let anybody recognise a session once its transcript is gone.
- **A list above its bound is refused, not trimmed**, so a machine never believes the rest was
  stored. The pusher keeps the newest entries itself.
- **Null and empty differ.** Null says the machine had no activity record; empty says the record
  held nothing. Every store keeps the difference.
- **A spawned agent's activity does not travel.** Concurrency stays a figure about one machine.

**The machine's own records are local first.** Each machine keeps a record of each of its
sessions in `session-records`, whether or not sync is on, and a later reading adds to it without
removing anything. So a session still shows after the agent cleans its transcript away. The
machine also keeps its own records when they come back from the feed, and the local reading of a
session wins over them.

### 7. A capture is a document kind, acknowledged by a tombstone

```meta
```

A capture is a task-shaped document in `tasks` whose type token is `capture`. That token alone
says it is one. `sourceInboxId` cannot, because a task routed from the Inbox carries it too.
`capture` is not a task type, so it never enters a task table.

- **Intake.** The desktop's merge hands every `capture` document to the Inbox before it looks at
  a local task. An unknown live capture becomes an inbox item **under the capture's own id**,
  which makes a replayed page harmless. A tombstone archives an item still open here, and does
  nothing for an item already decided on or never seen. A head without an Inbox leaves the
  capture on the replica.
- **Acknowledgement.** When the desktop routes or archives the item, it owes the replica a
  tombstone. An outbox flag holds that debt, so a decision made offline is not lost. The next
  push sends the tombstones in the ordinary task batches and clears each flag once its batch is
  accepted. The phone's acknowledgement route writes the same tombstone.
- **Until then the phone may reword it.** `PUT /api/sync/inbox/{id}` changes a waiting capture's
  title and body only.
- **The wire is small.** The phone and the VS Code extension speak the inbox routes, and neither
  sees the task shape behind them.

### 8. A remark on a devbook chapter is the person's data

```meta
```

A remark is a private reading note. Backlog keeps it in a store of Devbook's own and replicates
it through the `annotations` container. It is not devbook's `annotation` fence, which lives in
the chapter, is shared through git and belongs to the repository.

**The record and the port.** A remark names its chapter by repository alias, branch and
repository-relative path, never by a folder on disk. The branch is null for the default branch.

- **The anchor is a block index and a digest of the block's text** (`BlockHash`). When the
  chapter changed above a remark, the nearest block with that digest takes it. When no block
  has it, the remark is an orphan: it is still drawn, marked as having lost its passage, and its
  anchor is never written back.
- **It may carry a quote** of the selected words, at most 300 characters, set once. The anchor
  still decides the place.
- **Its kind** is `comment`, `question`, `suggestion` or `flag`.
- **Its author** is the machine that wrote it. That machine shows it as "You", and the others show
  the name.
- **`IDevbookAnnotationStore` is the port.** `Add`, `Edit`, `SetResolved` and `Delete` stamp the
  remark. `Apply` writes a replicated copy at its own stamp. `ImportIfAbsent` writes only under
  an id the store never held, tombstones included. ADR 0089 §15 uses it once per repository to
  turn each open fence into a remark. Backlog never writes a fence.
- **A live remark with no text is a draft.** It is kept so closing the pane loses nothing, and
  never pushed.

**The store** is one JSON file per repository in `devbook-annotations/` under the storage folder,
because a remark is the person's data like the backlog beside it. It is not in `backlog.db`,
which is not Devbook's, and not in the backup (ADR 0086 §14). Tombstones stay in the file and
carry neither body nor quote.

**The wire.** `POST` and `GET /api/sync/annotations` are the task routes over this container,
with contracts of their own, and §5 decides which copy wins (`AnnotationChangePrecedence`).
The service refuses a batch whole when one remark breaks a bound. Both ends run the same check,
`AnnotationRecordLimits.WhyRefused`, so the desktop leaves such a remark out of the push, logs
its id and the reason, and sends the rest.

### 9. Attachments go through the service into a blob store beside the replica

```meta
```

One Azure Storage account holds the bytes, in one private container, `attachments`. Every byte
goes in and out through the sync service. A document carries the metadata and never the bytes.

**The store.** Standard LRS, Hot tier, no public access, and no shared keys. A blob is named
`{ownerId}/{attachmentId}`. The client mints the id, so an offline phone can name a file before
it is uploaded. The owner comes from the token and never from the request.

**The transport.**

| Route | Meaning |
| --- | --- |
| `PUT /api/sync/attachments/{id}` | Streams the body to the blob and checks it against the `X-Attachment-Sha256` header. The same id with the same hash succeeds and writes nothing; with another hash it is a conflict. |
| `GET /api/sync/attachments/{id}` | Streams the file back as a download, with `nosniff`, so a browser never renders it as active content. |

The service enforces two limits, both settings under `Modules:Sync:Attachments`: 25 MB per file,
and an allowlist of images, PDF, plain text, Markdown, CSV, Office Open XML and AAC audio. The
list exists to refuse executables, scripts and HTML.

**The capture document.** It lists each file's `id`, `name`, `contentType`, `sizeBytes` and
`sha256`. A client uploads every file before it posts the document that names them, and the
service refuses a capture that names a file it does not hold. The desktop fetches the files when
it takes the capture in, checks the hash and keeps its own copy. The blob is a courier, not a
home. Notes use the same path (ADR 0088 §8), and so do a notification's images (ADR 0039 §7).

**Lifecycle.** The tombstone of a capture or a note releases its blobs, and so does a note edit
that drops a file. The service reads the list from the copy **it already holds**, so a request
cannot delete a file its document never named, and it releases only after the replica holds the
change. The delete is best effort. A storage rule that deletes any blob not modified for 30 days
is the backstop for an orphan and a failed delete.

**A task's attachment stays on the machine that set it.** It travels as a path, which another
machine may not resolve.

### 10. Manual rank is synced, and needs a sparse key

```meta
```

**A rank set by hand is an edit.** The domain pairs `order` with `area`, and calls neither a
display preference. So `SetOrder` stamps `updated_at`, and the sequence reaches the other
devices.

**Today one gesture floods the feed.** After a drag and after a delete, the desktop writes every
row's list position back as its rank (`NormalizeOrderAsync`). Every changed row is stamped and
pushed, and each one can overwrite an unrelated edit made on another machine. Two corrections
follow, in this order:

1. **Stop renumbering after a delete.** Removing a row does not change the order of the others.
   This needs no schema change.
2. **Make the rank sparse**, so a drag writes one row. It is a nullable column added beside
   `sort_order` and seeded where it is null. `sort_order` is never re-keyed in place: ADR 0086
   §4 forbids overwriting a value a person set.

### 11. A device proves itself, and the service keeps it in its owner's partition

```meta
```

**There is one owner and no account to create.** The owner signs in with GitHub when the first
device enrols and for recovery, matched by the numeric user id. Another device joins with a
short pairing code. A device holds a hardware-bound key and exchanges a signed assertion for a
30-minute token. Only a device without such a key holds a registration credential, in the OS
credential store. A remote agent uses OAuth 2.1 on the same service. ADR 0093 §15, §16 and §19 hold these rules.

**No external OIDC provider is added**, a deliberate difference from inherited ADR 0011. GitHub
is the identity provider, and that ADR does not cover devices.

**The service is the boundary between owners, not Cosmos.** It reaches Azure with a managed
identity, so there is no key or connection string to leak. That identity's data roles span every
owner. What keeps a device inside its partition is the service, which takes the owner from the
token and never queries outside it (`OwnerScopeFilter`, behind a fallback-deny policy). A defect
there exposes data, so its tests assert the refusal, and a cursor that names another owner's feed
is refused and counted (`SyncTelemetry.CursorRejected`), never passed over quietly.

**The registry is not a replica.** `devices` and `pairingCodes` have no feed and are partitioned
on `/id`, because minting a token starts from the device id alone. A device's document holds its
name, its owner, the device that paired it, and its public key or its credential's hash. A pairing
code is stored as a hash. Neither container holds a secret. A pairing code burns on an etag-conditioned replace, so two devices racing on one code
get one success.

### 12. Every anonymous route gets a rate limit

```meta
```

**Every anonymous route of the service carries a rate-limiting policy, partitioned per client
address, and a rejected call answers 429 Problem Details.** An architecture test fails on an
`.AllowAnonymous()` route without `.RequireRateLimiting(...)`.

Not built. Today two policies exist, for enrolment and for the connector's routes, and each is
one window for the whole service. Registering a device, redeeming a pairing code, exchanging an
assertion for a token and the root `/` have none. The token limit has to allow the normal cadence
of several devices behind one address.

### 13. The clients share the service's contract assembly

```meta
```

**The desktop and phone clients are hand-written over `Backlog.Modules.Sync.Contracts`**, the
assembly the service maps its routes from (`SyncRoutes`) and takes its request and response types
from. A route or a type both sides use is declared once there and never repeated in a client.
The **Clients** rule of inherited ADR 0009 asks for the same: a typed client over the contracts inside
the app. A renamed route already breaks the build on both sides,
and the behaviour around each call (assertions, the coded 503, the outbox, streaming) would be
hand-written either way.

**A client in another language or repository is generated from the OpenAPI document.** The VS
Code extension calls the service through hand-written TypeScript
(`src/App/Backlog.Ide.VsCode/src/sync-client.ts`), so it does not follow this rule yet.

### 14. The service's version alone decides whether an app may sync

```meta
```

The service can move its contract past an app still installed somewhere, and that app would lose
the fields it does not know.

- **The anonymous root `GET /` reports `version`**, the `<Version>` in
  `Backlog.Sync.Api.csproj`. It also reports `release`, the release it was deployed
  under, which no client reads to decide.
- **The app compares before it sends.** While the service's version is the higher one, the client
  sends nothing and answers each request itself with 426 `sync.client_outdated`. The person reads
  "Update Backlog to keep syncing."
- **Nothing waiting is lost.** Watermarks, cursors and the phone's outbox stay where they are.
- **The verdict is asked again** after ten minutes. A root that does not answer, or reports a
  version the app cannot read, stops nothing and is asked again after one minute.
- **Raising `<Version>` is the breaking change.** It is done on purpose, in the change that
  breaks older clients. A release never moves it.

### 15. The database keeps the name `backlog.db` on every device

```meta
```

A name per device would stop two machines from fighting over one file on a synced folder. It
would also turn a loud failure into a silent one, because the two backlogs would diverge and
nothing would say so. Renaming an existing file is not additive either (ADR 0086 §4).

The app warns instead: `SyncedFolderDetector` recognises a folder of a known sync provider, and
the Storage screen says so. The check covers the whole root, not one file in it.

## Why

```meta
```

- **The reported loss is structurally gone.** Devices reconcile through a store built for
  concurrent writers instead of racing to overwrite one file.
- **Local-first survives whole.** Every core workflow runs offline, and the cloud is additive.
- **One trust boundary.** Documents and files pass the same check, and a lost phone is a device
  to revoke, not a storage key to rotate.
- **Little runs.** Retention is configuration, the service scales to zero, and the expected cost
  is well under €5 a month.

## Rejected

```meta
```

| Option | Why not |
| --- | --- |
| A per-device append-only log in a shared folder | It needs no service and loses no edit, but the phone cannot mount a folder. It stays the shape for a corpus only desktops touch. Running both transports gives one aggregate two reconciliation rules. |
| Azure SQL or PostgreSQL | A fixed monthly charge for an idle database, a second relational schema, and a feed built by hand. |
| One container for everything | One feed, one index and one retention for workloads that want different ones. |
| Per-field merge | The domain has no rule for reconciling two statuses. |
| A rank kept on the device | Leaving one field out of a whole-document push is per-field merge by another name. |
| Accepting the rank cascade | It reverts real edits on another machine, with nothing shown. |
| A remark in the generated devbook database | The generator recreates it, and the app never writes it (ADR 0089 §1). |
| A remark in `backlog.db`, or on the task feed | A task-shaped document has no honest place for an alias, a path and a block index. |
| A remark as an `annotation` fence | It writes into a governed folder, and cannot exist on a branch snapshot. |
| Image bytes inside the capture document | It covers only small pictures, and bills every byte on write, on the feed and on each pull. |
| SAS URLs handed to clients | A SAS cannot cap a file's size, owner scope becomes a second check, and a logged URL is a credential to the file. Revisit if upload volume makes the service the bottleneck. |
| `aspire publish` and `aspire deploy` | The live replica would be redeployed under a new generator, for no capability Backlog lacks. |
| Generating only new resources from the AppHost | Two IaC sources for one resource group. |
| Generating the desktop and phone clients | The shared assembly already catches drift at compile time. |
| Entra ID or another OIDC provider | A tenant and app registrations for one person who already signs in with GitHub. |

## Consequences

```meta
```

- **Last write wins loses an edit by design.** Two devices that edit one document before either
  syncs keep the later stamp, and nobody is told. A skewed clock can pick the winner.
- **Personal content lives in Azure.** Managed identity and the service's owner check stand in
  front of it. Session metadata describes a person's working pattern even without prompts, and
  the whitelist of §6 is its bound.
- **A desktop away for more than 30 days loses a waiting capture's files.** The capture survives,
  and the intake says so on the item.
- **The service is deployed before a client that sends a new field**, because an older service
  drops what it does not know.
- **Seven copies of the sync loop.** The extraction is deferred: the copies keep each feed failing
  alone.
- **The remark loop has no settings surface.** The Devices tab shows and resets the task exchange
  only.
- **Two descriptions of the cloud tier stay in step**: the AppHost and the Bicep. A resource in
  one and not the other is a local run that works and a deploy that fails.
- **TTL and the storage rule cannot be tested locally.** Neither emulator runs them.
- **Cosmos serverless caps a logical partition at 20 GB.** That is irrelevant for one person.

## Open questions

```meta
```

- **How long the local database keeps a tombstone.** Nothing purges one today. A local reaper may
  expire it no earlier than the replica does, or the device pushes the row back.
- **Whether a task's attachment ever travels.** Its bytes could go to the store of §9, or the
  screen could say that they stay on the machine.
- **The sparse rank's migration.** Whether `sort_order` is frozen or written beside the new key,
  and what an unranked row sorts as once `0` no longer means "never ranked". The importer and a
  new row both take their rank from a list index, and have to stop.

## History

```meta
```

| Date | Change | Why |
| --- | --- | --- |
| 2026-12-23 | §13: hand-written clients over the contract assembly are no longer a difference from the inherited **Clients** rule. No decision changes. | Plan `backlog-solution-refactor`, entry `reimport-renumbered-guidelines`: app-defaults changed the rule in its ADR 0009, 0007 until then. |
| 2026-12-23 | §4 and the version check name the service's host `Backlog.Sync.Api`, under `src/App`. | Plan `backlog-solution-refactor`, entry `adr-0085-status-current`: the host moved there with its adapters (ADR 0085 §11). |
| 2026-12-20 | One record for multi-device sync, merging ADRs 0005, 0009, 0011, 0014, 0063, 0065 and 0066. | Plan `backlog-solution-refactor`. |
| 2026-12-15 | Foundry leaves the cloud tier. | ADR 0095 §1 removed the hosted models. |
| 2026-12-10 | A remark keeps the words it was left on. | An orphan still says what it was about. |
| 2026-11-25 | Hand-written Bicep, the shared contract assembly, GitHub identity, and a rate limit on every anonymous route (were ADRs 0063, 0065 and 0066). | Three differences from the org ADRs had no local decision. |
| 2026-11-24 | Enrolment and recovery through GitHub, and hardware-bound device keys. | ADR 0093 §15 and §16. |
| 2026-11-10 | A note edit that drops a file releases its blob. | Only a tombstone released one before. |
| 2026-11-02 | A remark carries a kind and a branch, and open fences are imported once. | devbook keeps an open note in the tool's store. |
| 2026-10-14 | The desktop leaves out a remark the service would refuse. | One bad remark blocked every push, and the pull behind it. |
| 2026-10-05 | The registry and the GitHub accounts leave the list of what stays on the device. | They hold no path and no secret (ADR 0088 §6 and §7). |
| 2026-10-03 | The session whitelist reaches twenty fields, with the human turns. | The roadmap counts the hours worked on every machine (ADR 0096). |
| 2026-09-25 | Attachments travel through a blob store (was ADR 0014). | The phone captures photos and documents. |
| 2026-09-23 | A session record carries its title. A machine keeps its own records locally. | An id does not let a person recognise a session once its transcript is gone. |
| 2026-09-21 | A pull never moves a document backwards. | An older copy un-completed a task on the machine that completed it. |
| 2026-09-18 | A push never moves a document backwards. | A device's echo brought deleted work back. |
| 2026-09-16 | Devbook remarks are the third replica container (was ADR 0011). | A remark was lost on every route change. |
| 2026-09-15 | A capture is a document kind, acknowledged by a tombstone (was ADR 0009). | A routed task carries the field that used to mark a capture. |
| 2026-09-03 | An Azure-hosted replica carries multi-device sync (was ADR 0005). | File sync produced conflicted copies and reverted edits. |
