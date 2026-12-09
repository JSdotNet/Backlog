# ADR 0005: An Azure-hosted task replica carries multi-device sync; the local store stays canonical

```meta
date: 2026-11-24
related: [".devbook/arc42/02-constraints.md#technical-constraints", ".devbook/arc42/07-deployment-view.md#cloud-deployment-azure", ".devbook/arc42/07-deployment-view.md#provisioning-and-delivery", ".devbook/arc42/08-crosscutting-concepts.md#storage-and-sync", ".devbook/arc42/09-architecture-decisions.md", ".devbook/arc42/11-risks-and-technical-debt.md", ".devbook/arc42/adr/0003-sqlite-is-the-canonical-local-task-store.md", ".devbook/arc42/adr/0006-additive-schema-bootstrapping-is-the-local-migration-mechanism.md", ".devbook/arc42/adr/0014-attachments-travel-through-a-blob-store-beside-the-replica.md", ".devbook/arc42/adr/0018-roadmap-plan-and-pace-ride-the-task-feed.md", ".devbook/arc42/adr/0021-github-accounts-and-repository-registry-ride-the-task-feed.md", ".devbook/arc42/adr/guidelines/0012-authentication-external-identity-providers.md", ".devbook/arc42/adr/guidelines/0013-authorization-zero-trust.md", ".devbook/arc42/adr/guidelines/0014-persistence-and-repository-boundaries.md", ".devbook/domain/capture/domain.md#capture", ".devbook/domain/sessions/dependencies.md", ".devbook/domain/sessions/domain.session-log.md#session-log", ".devbook/domain/work/domain.task.md#task", ".devbook/domain/work/domain.md#device"]
c4: [backlog.cloud, backlog.cloudDb]
c4-touches: [backlog.taskStore, backlog.mobile, backlog.ide, backlog.desktop.sessions]
```

## Status

Accepted, and three parts of this record are built — tasks, session records,
then the device registry. The notes below say how far each goes, and what they deliberately do not
cover. Later records extend the replica this record set up, each on its own terms:
captures (local ADR 0009), annotations (0011), attachments (0014), notifications
(0039), devbook subject state (0044) and knowledge events (0050). Device and owner
identity follow local ADR 0058. What this record names and is still unbuilt is
listed under *Not built* below; the rest records the direction, the scope it
covers, and the questions it leaves open. The two things that had to be
true before it could be accepted are true.

**The prerequisite it named is discharged.** `updated_at` and `deleted_at` are
columns on the `tasks` table now, added by the guarded additive `ALTER TABLE` local
ADR 0006 permits and seeded for pre-existing rows from `created_at`, which is the
only honest value a row that predates the column has
(`src/Infrastructure/Backlog.Infrastructure.Sqlite/SqliteTaskRepository.cs`).
Last-write-wins is expressible, so the design below has something to stand on.

**The Storage settings copy this record asked to be rewritten is rewritten.** The
screen no longer advises pointing the workspace root at a synced folder; it says
the backlog is one SQLite database and to keep it on a local disk. The old copy is
still quoted under **Context** because it is why the loss happened, not because it
is still on screen.

> **Implemented, 2026-09-07 — the task half, and not the whole of this record.**
> `Backlog.Modules.Sync.Api` reads and writes the Cosmos `tasks` container
> through a new adapter project, `Backlog.Infrastructure.Cosmos`, which holds the
> SDK dependency and implements a port the Sync module declares. The two
> operations the **Compute** table names for tasks exist and no more:
> `POST /api/sync/tasks` pushes the documents a device changed since its
> watermark, `GET /api/sync/tasks?since={token}` pulls the change feed from a
> cursor. The three `/api/sync/inbox` routes keep their exact request and
> response shapes and are served from the same container, so a capture is a task
> document as **Scope** says it should be and the in-memory stand-in is deleted;
> an ack clears the capture's source rather than writing a tombstone, because
> under whole-document last-write-wins a tombstone would delete that task on
> every device. On the device side, `TaskSyncSession` drives the exchange,
> `TaskReplicaMerge` is the single place the replica overwrites local canonical
> data, and a file-backed store holds the push watermark and the pull cursor —
> not in `backlog.db`, which local ADR 0006 warns against growing, and not in
> workspace settings, which live under the root whose syncing is the whole
> hazard.
>
> **The `since` token is not a Cosmos continuation**, and that is a security
> decision rather than an encapsulation one. Every `ChangeFeedStartFrom` factory
> in the v3 SDK takes a `FeedRange` except `ContinuationToken`, where the range
> is embedded in the token — so a continuation minted for one owner and replayed
> by another reads the first owner's partition, which per **Identity** below is
> exactly what the account-scoped managed identity will not stop. Devices are
> given an HMAC-signed cursor carrying the owner instead, verified against the
> caller before the replica is touched, and the port accepts only a cursor type
> that carries a verified owner, so an unchecked one cannot reach the adapter.
>
> **In service since 2026-09-14.** A local run of `build/Deploy-Azure.ps1`
> provisioned `infra/sync/` into resource group `JS-AI` that day, and the service
> now deploys through Deploy Sync
> (`.devbook/arc42/07-deployment-view.md#provisioning-and-delivery`). The desktop
> half sits behind the one `sync` feature flag, `Beta` since 2026-09-16 and off by
> default (`src/App/Backlog.Desktop.UI/Settings/AppFeatures.cs`). The
> Cosmos path is proven against the emulator by QA rather than by the unit suite,
> which runs on an in-memory replica.
>
> **Implemented, 2026-09-08 — the session half, on the terms Session records
> below sets.** `POST /api/sync/sessions` and `GET /api/sync/sessions?since={token}`
> exist, served from the `sessions` container through the same adapter project and
> the same paired-device identity, and the desktop exchanges records on a schedule
> and reads what arrives back through the port its session list already uses. The
> single-writer rule is in the shape of the store rather than in a check: the
> document key carries the machine, the agent kind and the session id, and the
> machine is stamped from the caller's token rather than accepted from the body,
> so a device can address nothing outside its own. The desktop half was once
> behind its own flag, separate from `task-sync` (as of 2026-09-14 the two, and
> `device-pairing`, are one `sync` flag). The twelve-month container TTL is unverifiable
> locally for the reason the 180-day one is.
>
> **Implemented, 2026-09-14 — the device registry, which is the deferred half
> of Identity.** Device registrations and pairing codes are persisted in two
> more containers on the same account, `devices` and `pairingCodes`, through
> `CosmosDeviceRegistry` and `CosmosPairingCodeStore` in the same adapter
> project, registered ahead of the module exactly as the **Scope** paragraph
> promised — one line, not a fork. A paired device now survives a restart,
> a redeploy, and a scale-to-zero of the service. Neither container is a
> replica: no change feed is ever read from them, and they are partitioned on
> `/id` rather than `/ownerId`, because the one read on every token mint has
> only the device id in hand and would otherwise be a cross-partition query on
> every sync. A code burns by an etag-conditioned replace, so two devices racing
> on one code still get exactly one success. Pairing-code documents carry a
> per-document TTL of the window plus a grace, which is housekeeping rather
> than enforcement — the handler's own expiry check is what turns a stale code
> away — and like the tombstone TTL it is unverifiable locally.
>
> **Not built, and not to be read into any of the above.** The sparse rank key
> and the `NormalizeOrderAsync` trigger fix under **Manual rank** do not exist,
> nor do task attachments or the local tombstone reaper the open questions leave
> open. A capture's files do travel now, beside the replica rather than on it
> (local ADR 0014); a task's attachment still stays on the machine it was made on.
> The 180-day tombstone TTL is stamped per document, and **it cannot be verified
> locally at all** — the Cosmos emulator does not honour TTL, so that number is
> deployed-only behaviour rather than something a test or a QA run here has
> shown.
>
> **Amended, 2026-09-16 — the external-change poll is retired.** *The database
> filename* below argued against a per-device name partly because it "would
> disable the only cross-device freshness the product has": `TasksDesktopState`
> polling the database's timestamp for a second machine writing through a
> synced folder. That poll, and its "Pick up changes from disk" setting, are
> gone. Its one reason was the shared folder this record exists to replace and
> the Storage tab now warns against, and it was also — by accident of writing
> the same file — what made a sync pull show up in the Tasks pane. The shell
> now reloads the pane when `TaskSyncWorker` reports a cycle that applied
> something, keeping the poll's one guard: a reload that arrives under a live
> caret is owed and lands when the caret goes. A second machine on a shared
> folder sees nothing until restart, which is the arrangement, not a regression
> in it. The filename argument stands on its other two legs.
>
> **Amended, 2026-09-18 — a push may never move a document backwards.** *The
> sync model* below made arrival order the whole of the replica's authority:
> the store kept whichever copy of a task arrived last, and `updated_at` only
> broke ties in the feed. That let a device's *echo* win. Every device pushes
> everything above its own watermark, and a document it received on a pull sits
> above that watermark exactly as an edit does — so each device re-sends what it
> pulled, once, on its next push. When the other machine had deleted or edited
> the task in between, the echo replaced the tombstone or the edit at the
> replica, and the first machine then took the older copy back over its own
> pushed one, because this record makes the replica authoritative for anything a
> device has already sent. A deleted plan came back on both machines; an edit
> reverted to the version the other machine had pulled an hour before. Both
> replica adapters now refuse a pushed copy that is not a later version than
> the one held — later by `updated_at`, a tombstone beating the live copy it
> replaced on a tie, an identical pair changing nothing (`TaskChangePrecedence`
> in the Sync module; the Cosmos adapter reads, compares, and writes against the
> etag, re-reading on a race rather than letting timing decide). The push
> response's `accepted` count is honest about it, and the client already treats
> a short count as nothing to act on. What this costs is the one race arrival
> order was chosen for: two machines editing one task in the same interval now
> resolve to the later-*stamped* edit rather than the later-*uploaded* one, so a
> skewed clock can pick the winner. Both orderings lose one edit in that race;
> only arrival order also lost every deletion. `_ts` still orders the feed and
> the tiebreak on the pull side is unchanged.
>
> **Amended, 2026-09-21 — nor may a pull.** The device's merge kept the other
> half of the original authority after the amendment above: an inbound copy
> *older* than the local row was still taken whenever that row sat at or below
> the push watermark — "the replica is authoritative for anything a device has
> already sent". That branch was written for a replica that kept whichever push
> arrived last, and with the replica refusing a stale push it had no healthy
> case left, only an unhealthy one: a task completed on one machine, pushed, and
> handed back as an older copy was un-completed on the very machine that had
> completed it. The merge now applies the replica's own rule on the pull side
> (`TaskReplicaMerge.ShouldApply`, and `AnnotationReplicaMerge.ShouldApply` for
> ADR 0011's feed): a later version by `updated_at`, or a tombstone of the very
> version held, is taken; an identical version is an echo and writes nothing;
> an older one is refused whatever the watermark says. The push watermark no
> longer enters the merge at all. An unsent local edit is kept as before — it is
> the newer version — and a device that has pushed nothing takes every later
> version it is handed, as before. The activity log stops listing a batch as
> *sent* when the replica took nothing from it, which is what the echo of a pull
> looks like on every cycle and what made the person think the older copy had
> gone back.

A **local** decision, numbered in the local sequence — not to be confused with
inherited ADR 0005 (modular monolith structure) under `.devbook/arc42/adr/guidelines/`.
Every reference below to ADR 0001–0005 without a qualifier means the local one.

It **amends** local ADR 0003 rather than superseding it. ADR 0003's decision —
that the canonical task store is one local SQLite database, and that a task's
content is markdown text inside it — survives this record intact. What changes is
the answer to a question ADR 0003 did not ask: what happens when the same person
runs the desktop on two machines.

## Scope

**Three kinds of state sync: the Task aggregate, session records, and the phone's
captures.** The first is what this record was originally written for, and its scope
said "the Task aggregate only". That is now too narrow. The other two are already
cross-device by their nature — a session record describes work done on a machine
the person is not sitting at, and a capture is made on a phone precisely so it can
be dealt with on a desktop — and a transport that carries tasks past them would
leave the two channels that most need it exactly where they are.

- **Tasks.** The aggregate local ADR 0003 made canonical in local SQLite,
  replicated and reconciled as the rest of this record describes.
- **Session records.** What the coding agents have been doing, as
  `.devbook/domain/sessions/domain.session-log.md#session-log` models it — machine-stamped,
  append-only, and cut back to the sanitization boundary stated under **Session
  records** below.
- **The phone's captures.** The one path the sync service already carries.
  `Backlog.Modules.Sync.Api.SyncStore` was an in-memory TTL dictionary standing in
  for a durable store; a capture is a task in the making, so it becomes a task
  document in the `tasks` container rather than a third shape with a store of its
  own, and the in-memory stand-in retired with it on 2026-09-07.

**Four things stay out, and stay out deliberately:**

- **Agent transcripts.** The prompts, the tool output and the file contents a
  session touched never leave the machine. Only the metadata listed under **Session
  records** does. This is not an omission to be filled in later — it is the
  sanitization boundary, and it is the reason session records can sync at all.
- **Workspace settings.** They describe one machine's disk. Replicating a path that
  means nothing on the other machine is worse than not replicating it, because the
  other machine would then act on it.
  *Amended 2026-10-05 by local ADR 0021: the repository registry and
  the GitHub account identities travel. They hold no path and no secret. Tokens,
  credential kinds and clone directories stay per device. See
  `.devbook/arc42/adr/0021-github-accounts-and-repository-registry-ride-the-task-feed.md`.*
- **Feature flags.** Per-device on purpose. A flag records how one machine is being
  tried out; it is not a fact about the person, and a flag that travelled would
  turn an experiment on one machine into a change on both.
- **The derived knowledge layer.** Local ADR 0004 makes it generated and
  uncommitted. A derived artifact is regenerated on the second machine, not shipped
  to it, and shipping it would create exactly the second copy that record exists to
  remove.

The roadmap plan is on neither list, and the reason changed on 2026-09-05. It used
to have the same file-sync hazard as the database, because it was a file under the
same root; it is a row in `backlog.db` now, so that half is closed by construction
rather than by a mitigation. What is still open is whether it **syncs**, and on what
terms. The row carries `updated_at`, so it *can* replicate on the same terms as a
task whenever this record's transport is built — which is the point of having added
the column before anything needed it. It stays an open question below on those
narrower grounds. *Amended 2026-09-29: local ADR 0018 answers it. The
plan, and the planning pace with it, ride the `tasks` container as two whole
documents with kind tokens of their own, the way a capture does.*

## Context

**The failure this decision exists to prevent has already happened.** The
workspace root is configurable, and pointing it at a cloud-synced folder was
behaviour the Storage settings screen actively invited — its copy described the
pre-ADR-0003 world in which every entry was its own markdown file:

> Every entry is a markdown file with YAML frontmatter, readable and editable
> without this app. Point this at a synced or version-controlled folder and the
> backlog travels with it.

Since ADR 0003 that is one binary file, and OneDrive cannot merge one. Two
machines writing `backlog.db` through a file-sync product produced six conflicted
copies — `backlog-JS-DESKTOP.db` through `backlog-JS-DESKTOP-6.db` — and status
edits made on one machine were silently reverted on the other. WAL mode makes it
worse: the `-wal` and `-shm` sidecars sync independently of the database, so a
sidecar arriving without its matching file rolls back transactions that were
already committed. ADR 0003 predicted this in its Negative consequences and
accepted the trade; the accepted trade turned out to be the primary workflow.

**File sync is the wrong mechanism, not the wrong idea.** The requirement
underneath is multi-device use, which the architecture has always intended to
serve through the cloud tier rather than through the file system.
`.devbook/arc42/08-crosscutting-concepts.md#storage-and-sync` already commits to it, down
to the conflict policy — *"Optional cloud sync for multi-device. Conflict
resolution: new items always create; edits are last-write-wins"* — and
`.devbook/arc42/07-deployment-view.md#cloud-deployment-azure` already names Cosmos DB as
the cloud data store. None of it had ever been built for tasks. The only
sync code that existed when this was written,
`Backlog.Modules.Sync.Api.SyncStore`, was an in-memory TTL dictionary carrying
mobile inbox captures. What has since replaced it is under **Status**.

**Three standing constraints bound the answer**, and a naive reading of "host the
task database on Azure" breaks all three. `.devbook/arc42/02-constraints.md` requires
local-first canonical storage, requires every core workflow to run offline with
the cloud additive only, and confines the cloud to a thin sync layer with *"no
inbox fetching, domain CRUD, or full-text search"*. Inherited ADR 0014 puts the
same boundary in one sentence: *"The cloud tier persists only sync-oriented
state, never canonical domain data."*

Moving the canonical task store into Azure would overturn all four positions,
make the product useless on a plane, and buy nothing the replica model does not
already buy for the problem at hand.

**The one prerequisite this record named has since been met.** When it was
written, the `tasks` table carried `created_at` and no modification timestamp, and
last-write-wins is not expressible without one — no sync design of any shape could
proceed until the aggregate could say when it last changed. It can now: `updated_at`
and `deleted_at` were added additively and the existing rows were seeded, exactly as
local ADR 0006 requires. When this record was accepted that was the only part of it
that was built; the note under **Status** says what has been built since.

## Decision

**Azure hosts a replica of the person's tasks and session records, and the change
feed over each. Each device's local store remains canonical for what that device
owns.** Sync is reconciliation between equals, not a client talking to a system of
record.

### Storage

**Azure Cosmos DB for NoSQL, serverless. One account, one database, two
containers — `tasks` and `sessions` — both partitioned on `/ownerId`.**

Cosmos rather than Azure SQL or PostgreSQL Flexible Server for three reasons that
each hold on their own:

- **Serverless bills per request with no floor.** A single user's sync traffic
  costs cents per month. The cheapest always-on relational tier is a fixed
  monthly charge for a database that is idle almost all of the time.
- **The aggregate is already a document.** The SQLite adapter writes the whole
  task in one upsert, and `sub_items`, `projections`, `usage_events`, `tags`, and
  `repo_ids` are already JSON columns. A document store stores what the
  application already has, and adds no second relational schema to version.
- **The change feed is the sync protocol.** A device asks "what changed since my
  continuation token" and Cosmos answers it natively, ordered and durable. Built
  on a relational store, that is a polling query plus a watermark table plus the
  correctness argument that goes with them.

Neither container holds anything but replicated documents. No invariant is
enforced there, no query serves the UI from them, and no domain logic runs against
them — they are replication substrate. That is what keeps inherited ADR 0014
satisfied: the cloud copies are replicas, and the canonical record stays on the
device that owns it.

#### Two containers, not one

Each container carries its own indexing policy, its own TTL and its own change
feed, and under serverless the split is free: serverless bills per request against
the account and levies no per-container charge, so a second container costs
nothing. On provisioned throughput it would be a second minimum, and the argument
would be a real trade; here there is no charge to trade against.

Free is only half of it. The other half is that merging them would be actively
worse in three ways, and each one holds on its own:

- **One container is one change feed.** Every device pulling tasks would drag
  session traffic through the same feed and discard it client-side. Session records
  are the higher-volume and faster-moving of the two, so they would set the pace and
  the cost of task sync — the one thing this record argues Cosmos serverless on.
- **One container is one indexing policy over two workloads that want different
  ones.** Tasks are read by id and by owner; session records are read by owner and
  recency. Indexing for both means indexing for neither.
- **One container is one TTL**, and the two retentions below are deliberately
  different. Merging would force the longer one on both, which means keeping task
  tombstones for a year to suit sessions, or expiring session history at six months
  to suit tombstones.

#### Retention is Cosmos TTL, not code

Both retentions are container TTL settings enforced by Cosmos. No reaper runs, no
scheduled job exists to fail silently, and nothing in the sync service has to be
trusted to delete anything — which matters most for the case where the service is
down or wrong, since that is exactly when a code-based reaper stops running and
nobody notices.

| Container | TTL | What expires |
|---|---|---|
| `tasks` | **180 days** | Task tombstones — a document with `deleted_at` set. A live task document carries no expiry. |
| `sessions` | **12 months** | The whole record. A session record is history, and history that old answers a question nobody is asking. |
| `assertionReplays` | **Per document** | A spent assertion id, 60 seconds after its assertion stops being acceptable (local ADR 0058 §2). |
| `connectorCredentials` | **Per document** | A refresh token a day after its own expiry, and a revoked family's marker after 92 days. The client document never expires (local ADR 0058 §8). |

180 days is chosen against how long a device may plausibly stay offline, and the
number matters in one specific direction: a tombstone that expires *before* a
device comes back lets that device push its still-live local copy and resurrect a
task the person deleted. Half a year is generous for a machine somebody actually
uses. A device gone longer than that is a re-pair, not a reconciliation, and this
record says so rather than letting the failure arrive unannounced.

### Compute

**Azure Container Apps, consumption plan, scale-to-zero**, hosting the existing
`Backlog.Modules.Sync.Api`. The deployment view already offered "App Service or
Container Apps"; this record settles it on Container Apps because scale-to-zero
means a personal tool costs nothing while nobody is syncing, and because the
Aspire AppHost already models `sync` as a container resource, so local topology
and deployed topology stay the same shape.

The service exposes four operations over the two containers, and no more:

| Operation | Meaning |
|---|---|
| `POST /sync/tasks` | Push the caller's task documents changed since its last push watermark. A capture pushed from the phone arrives here as a new task document. |
| `GET /sync/tasks?since={token}` | Pull the task change feed from a continuation token. |
| `POST /sync/sessions` | Append the caller's session records. A caller may only write records stamped with its own machine id. |
| `GET /sync/sessions?since={token}` | Pull the session change feed from a continuation token. |

### The sync model

- Every task carries **`updated_at`** — UTC, stamped by the device on every
  mutation — and **`deleted_at`**, a tombstone. Deletion has to replicate, and a
  row that is simply gone cannot.
- **New items always create; edits are last-write-wins on the whole document.**
  This is the policy `.devbook/arc42/08-crosscutting-concepts.md` already states, applied
  unchanged. Whole-document rather than per-field because the aggregate is
  already written whole everywhere else, and a per-field merge would invent a
  reconciliation the domain has no rule for.
- **Ordering authority is the server, not the device clock.** Two machines'
  clocks disagree, and last-write-wins decided by a skewed clock loses real
  edits. The Cosmos `_ts` assigned on write orders the change feed; the device's
  `updated_at` is carried for display and used only to break ties, with the
  device id as the final deterministic tiebreak so two devices never flap.
  **Amended 2026-09-18:** the replica accepts a pushed copy only when it is a
  later version than the one it holds, by `updated_at` and then by tombstone —
  a push may never move a document backwards. **Amended 2026-09-21:** and the
  device applies the same rule to what it pulls, so neither end ever moves a
  document backwards. See the amendment notes under **Status** for why arrival
  order alone could not hold, and why the device's "older wins once pushed"
  branch had to go with it.
- **Offline is unchanged.** The device reads and writes its local database and
  never blocks on the network. Sync is a background reconciliation; losing
  connectivity costs cross-device freshness and nothing else.

Everything in this section is about tasks. Session records reconcile on different
terms, and the next section says why.

### Session records

Session records sync on different terms from tasks, and the difference is not a
special case bolted on — it falls out of who writes them.

**They are single-writer.** A session ran on one machine, and only that machine
holds the evidence for it. `.devbook/domain/sessions/domain.session-log.md#session-log` puts the
consistency boundary at one environment for exactly that reason: an environment is
the only thing that can read its own agents' records, so a log spanning several
would be asserting facts nobody gathered. No second device has anything to say
about a session it did not run.

**So last-write-wins does not apply to session records, and they have no
lost-edit failure mode.** The conflict policy this record accepts for tasks — and
the silent loss it accepts along with it — is not reachable here. Two devices
cannot both write one record, so there is never a second version to discard. This
is worth stating rather than leaving to be inferred, because the natural reading of
a record whose conflict policy is last-write-wins is that the policy covers
everything it syncs, and here it does not.

**They are machine-stamped and append-only.** Each record carries the id of the
machine that wrote it, and the service accepts a record only from the machine it
names. A session that moves gets a later record rather than an edit to an earlier
one, which is the same shape the domain already has — a session's state is derived
from the evidence available, never asserted, so evidence accumulates instead of
being revised. The `sessions` container therefore needs neither a tombstone nor an
`updated_at`: the TTL above is what removes a record, and nothing else does.

**The sanitization boundary is a whitelist, not a filter.** A session record
carries exactly this, and nothing else:

| Field | What it is |
|---|---|
| Session id | The identifier the agent gave the session. |
| Agent kind | Which assistant ran it — Claude or Copilot. |
| Machine id | Which environment ran it. |
| Machine name | What the operating system calls that environment. A display label, never the identity. |
| Repository alias | The repository's alias — not its path, which would describe the machine's disk. |
| Branch | The branch the session worked on. |
| Started at | When the session began. |
| Last activity at | When it was last seen alive. |
| Turn count | How many turns it has taken. |
| Duration count | How long it has been running. |
| Resolved repository alias | The repository the pushing machine placed the session in, from its working folder lying inside a registered clone — again the alias, never the folder. |
| Active runs | The stretches in which the agent was producing, as pairs of timestamps. |
| Waits | The stretches in which the agent had stopped and nothing had prompted it yet, as pairs of timestamps. |
| Title | What the session is called in a list — the agent's own name for it, or the folder's leaf. Cut to 500 characters. |
| Worktree key | The delivery dashboards' key for the working folder: its leaf and eight hex characters of a one-way hash of its path. |
| Limit hits | The moments the agent was refused for a usage limit: the instant, the kind, the raw bucket, the reset, and the overage status, reset, reason and in-use flag the refusal carried. |
| Entrypoint | Where the agent was run from — `claude-desktop`, `cli`. |
| Pull requests | The pull requests the session linked itself to: repository, number, URL, and when. |
| Model usage | The tokens the session spent per model — input, output, cache creation and cache read counts. |

**Never prompts, never tool output, never file contents.** That is the whole reason
a session record can leave the machine at all: the record is metadata *about* work,
not a copy *of* it, and everything the session actually said, read or wrote stays
where it happened. A whitelist rather than a filter because the two fail in
opposite directions — a filter that misses a field leaks it, a whitelist that
misses a field merely omits it. A field not in this table does not sync, and
adding one to the table is a decision to be taken here, not an implementation
detail to be settled in the pushing code.

**The table stood at eight when this record was accepted and at ten as of
2026-09-08.** Widening it is precisely the decision the sentence above reserves to
this record, so it is taken here and argued here rather than filed as a note about
a change made somewhere else. Both additions are of the same kind as the original
eight — they say which tool ran and which box it ran on — and neither carries a
word the session produced.

- **Agent kind, because a session id is not an identity on its own.**
  `.devbook/domain/sessions/domain.session-log.md#session-log` puts session identity at the agent plus
  the session id, never the id alone, because two agents may issue the same string;
  a record that arrived without its agent would let the receiving log merge two
  unrelated sessions, which is the one failure that rule exists to prevent. The
  surface fails more visibly than the model does: it offers a section per assistant
  and names the assistant on every row, so without this field every record that
  arrived from another machine would read as an unknown assistant and the grouping
  the pane offers would collapse to a single section of them. Withholding it buys
  nothing, and the honest reason it is not a leak is that it names the tool that
  ran, not the work it did — the same distinction the paragraph above draws between
  metadata *about* work and a copy *of* it.
- **Machine name, because the lookup that was supposed to supply it does not
  exist.** This record assumed the id was enough and that a name could be resolved
  on arrival; `.devbook/domain/sessions/dependencies.md` writes that assumption down as a
  machine-name lookup against Dev PC Management's machine registry, and marks it
  **Not built** — there is no such registry anywhere in `src/`, and nothing is
  scheduled to build one. Meanwhile the pane heads an environment's section with
  the name carried by the newest session in it, so a machine the reading device has
  never been told the name of is headed by a raw GUID. Recognising the box is the
  whole job that heading does, and a GUID does not do it.

**Carrying the name does not collapse the id-and-name distinction this record
argues elsewhere, and is not to be read as doing so.** A section is still keyed on
the machine id, exactly as it is locally, because a name can be shared by two
machines and changed on one — the reasons `.devbook/domain/work/domain.md#device` gives
and the reasons **The database filename** below rejects `Environment.MachineName`
as a device identity. The name travels only as the label on a section the id has
already defined, refreshed from the operating system at the source like every other
reading of it. Nothing here identifies anything by name.

**The table stands at eleven as of 2026-09-22.** The eleventh is the resolved
repository alias, and it is argued here on the same terms as the two before it.

- **Resolved repository alias, because Claude records no repository and a scope
  needs one.** The header's repository scope reaches the session list, and it
  admits a session by its recorded repository — which Claude never writes, in any
  file, so a scoped list hid every Claude session on the machine, running ones
  included. The reading device now places each local session inside a registered
  clone where it can: the person registered a clone directory against an
  `owner/name` on the Repositories screen, and a working folder is either under it
  or not. That is a lookup against a fact the product holds, not the path-leaf
  inference `.devbook/domain/sessions/domain.session-log.md#working-location` forbids — and it stays a
  **second field** for exactly that chapter's reason: a recorded repository is a
  fact about the session, a resolved one is a fact about the reading machine's
  registrations, and a receiving machine cannot tell the two apart once they share
  a slot. It travels because only the origin machine ever has both the folder and
  the clone it lies under; a replicated record has no folder to resolve from, so
  what its origin resolved is the only answer any other device can hold. What
  leaves is the alias (or the `owner/name`), the same word the recorded field
  travels as, and never the folder — the folder stays exactly as excluded as it
  was. The service stores the field and indexes nothing on it; nothing queries by
  it. A device that predates the field sends none and reads it back as null, and
  a service that predates it drops the property on the floor, so the field is
  carried end to end only once both sides have been deployed with it.

**The table stood at eleven and stands at thirteen, also as of 2026-09-22.** The
two additions are the agent's active runs and its waits, each a list of timestamp
pairs, and they are argued here for the reason the previous three were: widening
the table is this record's decision.

- **They are timestamps *about* work, never content.** A run says an agent was
  producing from one instant to another; a wait says it had stopped and nothing had
  prompted it yet. Neither carries a prompt, a tool result, a file or a word the
  session produced — they are the same kind of fact as *Started at* and *Last
  activity at*, only more of them, and they sit on the metadata side of the line
  the paragraph above draws for the same reason those two do.
- **They exist so a machine dimension can carry utilisation the reading device
  could not compute.** The Dashboard's per-machine breakdown measures a machine's
  active and waiting time by folding its agents' transcript bodies, and a
  transcript stays where it was written. Before these two fields a session from
  another machine was a row the Dashboard could count and could not measure, so a
  second machine read as having done nothing all week beside a session list saying
  otherwise. Folding on the machine that holds the transcript and sending the
  result is the only honest way to fill that cell.
- **Null and empty mean different things, and both survive the trip.** Null in
  both lists says the pushing machine had no parsable activity record for the
  session — an older client, a transcript it could not open, a session that left
  one lone event — and the reading device counts that as "no record", exactly as it
  counts a local session it could not fold. An empty list says the record was read
  and this is what it held: every Copilot session travels with empty waits, because
  Copilot cannot mark that boundary, and that is a fact about the session rather
  than a gap in the record. The wire, the replica file and the store all keep the
  distinction; collapsing it would have every Copilot session on every other
  machine reading as unmeasured.
- **Each list is capped at 500 intervals, refused above it, and the pusher keeps
  the newest.** The service refuses a longer list rather than trimming it, on the
  rule every other bound at that edge follows: a push that silently kept part of
  a record and answered 200 would leave the machine believing the rest was stored.
  The pusher therefore cuts to the cap itself, from the front, because a reader's
  window covers the end of a record before its beginning. A batch is also weighed —
  four thousand intervals across its records — beside the two-hundred-record count,
  because the count stopped bounding the body the day a record could carry a
  thousand of these.
- **The fold threshold is assumed identical on every machine rather than becoming
  a fourteenth field.** A run ends after five minutes of silence, and that number
  is a judgement the folding machine made. Every build folds with the same one, so
  carrying it would be sending a constant; the day two builds disagree is the day
  this record widens again, and the replicated source says "no opinion" on the
  threshold rather than repeating a number it did not use.
- **Sub-agent activity does not travel.** The agents a session spawns are folded
  beside it locally and never sent, so the Dashboard's concurrency figures stay
  figures about this machine. Adding them is a separate decision with its own
  weight argument — a session's spawned agents can outnumber its own runs many
  times over — and is not taken here.

**The table stands at sixteen as of 2026-09-23, and one of the three reverses a
rule this record had kept.** The owner decided all three, and the argument for each
is written here because widening the table is this record's decision.

- **Title, by the owner's decision, against the prompt rule.** A title is written
  out of what the person typed, so it is a fragment of a prompt, and until now it
  stayed home on exactly that ground — a replicated session was headed by its id.
  The owner reversed that: the replica is theirs alone, scoped to their own paired
  machines, and a record is now also how a session of this machine's stays on
  screen once its transcript is cleaned away (below). An id does not let a person
  recognise either. The exception is to the title and nothing else — prompts, tool
  output and file contents stay out on the terms above — and the title is cut to
  500 characters so it cannot become a way of carrying a prompt whole.
- **Worktree key, so a session whose folder does not travel can meet its delivery
  runs.** The Sessions pane places a delivery run under the session that drove it
  by the dashboards' key for the worktree, derived from the session's folder, and
  the folder stays exactly as excluded as it was. The key is one-way above the
  folder's own name: it names the leaf, and the hash cannot be turned back into the
  path. Only the folder's own key travels, not the keys of the folders above it,
  because those would send every parent folder's name along; a session started
  below its worktree's top level is matched on the machine that ran it and not from
  its record.
- **Limit hits, because a usage limit belongs to the account and not the machine.**
  A refusal on one machine is a fact about the week on every other, and the
  Dashboard cuts its weeks and draws its walls on them. Each hit carries the
  instant, the kind the pusher mapped it to — by name, because an older transcript
  named its limit only in prose and the pusher is the only machine that read it —
  the raw bucket, the reset instant, and what the refusal said about paid overage.
  They are the assistant's own tokens and instants, never the refusal's sentence.
  Null, empty and capped on the runs' terms: null where the pusher had no activity
  record, at most 100 per record, refused above, newest kept.

**A machine's own session records are local first, and sync second, as of
2026-09-23.** Every machine keeps a record of each of its own sessions in a folder of
its own beside the per-user settings (`session-records`), whether or not sync is on.
Every reading of a local session amends its record — a value the reading has wins, a
value it lacks keeps what the record held, runs and waits before the reading's first
instant are kept and limit hits are a union — so nothing is ever removed or replaced
whole. The record keeps what never leaves the machine, the working folder included,
and answers for a session once its files are gone. The Sessions pane amends the
records of the sessions that moved each time it opens, and its **Update records**
button amends every one the files still hold and, with sync on, sends every record
again. What leaves the machine is still exactly the whitelist above, built from the
local reading or, once the files are gone, from the local record.

**The pushing machine also keeps its own replicated records.** A pull used to
drop the records stamped with the device's own machine id, because keeping them put
a second copy of every local session on screen. It now keeps them, and the reading
side gives way to the local reading of a session wherever there is one — keyed on
the agent and the session id — so the record answers only once the transcript is
gone. The service holds a record for twelve months; the assistant cleans a
transcript away after a month by default. Nothing about who writes changes: a
record read back is never pushed again, because only a session read locally is.
A device that dropped its own records before this has had its cursor carried past
every one, so its first pull after the change reads the feed from its start, once.
The service issues the machine id at pairing, and it is not the installation
identity the local readers stamp, so a record of this machine's is shown under the
installation identity rather than as a second environment with the same name.

**The table stands at nineteen, also as of 2026-09-23**, by the owner's decision, and
none of the three carries a word the session produced. The entrypoint names the tool
that ran, like the agent kind. A pull request link is Claude's own `pr-link` line — a
repository, a number and an address, all of which are public to anyone who can see the
repository — and it answers the question a session row is most often opened to ask:
what did this produce. Model usage is counts: the assistant's own token figures summed
once per message and per model, over the session's own transcript and not its spawned
agents'. Each list is capped and refused above its cap on the runs' terms — 100 pull
requests, 20 models.

*Amended 2026-10-03 by local ADR 0019 (proposed), which adds a twentieth field:
the instants of the person's human turns on the activity record, timestamps only,
so the roadmap can count the hours the person worked on every paired machine.*

**Nineteen fields is still a whitelist, on the same terms eight was.** The boundary
did not move to accommodate a screen: each addition had to be argued past it
separately, and a field the receiving surface would merely find convenient is still
a field that does not sync until this table says it does.

### Manual rank

**A task's manual rank is synced aggregate state, and this record now says so.**
`.devbook/domain/work/domain.md` names `order` and `area` together as the attributes that
"place it in the person's own working set rather than in any external system",
both "freely re-settable" and carrying "no lifecycle invariant of their own". It
withholds from `order` the disclaimer it gives `view`, the one attribute it does
call "a display preference rather than domain state". `area` travels; nothing in
the domain separates rank from it. So `TaskItem.SetOrder` restamping `updated_at`
is correct and stays — a rank set by hand is an edit, and an edit that did not
travel would be the sequence the person arranged quietly reverting on their other
machine.

**But the gesture that sets rank is the gesture that floods the feed.** The
desktop writes every row's list position back as its rank after a drag and after
a delete — `NormalizeOrderAsync` at
`src/Modules/Tasks/Backlog.Modules.Tasks.UI/TasksDesktopState.cs:2261`, called
from the two delete paths at `:994` and `:1001` and from `MoveEntryAsync` at
`:1041`. Every row it renumbers is a genuine mutation, so every one restamps and
every one becomes due to push. Ordinary work does not do this: both new-row paths
append (`:736`, `:810`) and touch a single row, and an ordinary flush save
normalizes nothing. It is drag and delete specifically, and the worst case is the
first such gesture on a backlog nobody has ranked. Those rows all share the
default `0`, so the handler's skip test `order == index`
(`src/Modules/Tasks/Backlog.Modules.Tasks/Features/ReorderTasks/ReorderTasksCommand.cs:25`)
matches only index 0 and a single deletion rewrites every other row in the
backlog. Under whole-document last-write-wins each of those rewrites overwrites
the other machine's copy of that task — including a real, unrelated edit made
there. One gesture, O(backlog) push volume and O(backlog) blast radius.

**The second cost is this record's own cost argument.** *"Serverless bills per
request with no floor"* is the first reason given for Cosmos above, and a write
amplification that scales with the size of the backlog on every drag and every
delete is levied straight against it.

**Two corrections follow, and their order matters.** The first is the trigger.
Renumbering the rows below a deletion is pure waste: removing a row does not
change the relative order of any row that survives it, so rewriting their ranks
reproduces the identical sequence at the cost of a write and a stamp apiece.
Those calls go. That costs no schema change, no new semantics and no new
concurrency question, and it stands on its own — it is worth doing whether or not
anything here is ever built.

**The second is the encoding, and only a drag needs it.** Dense ranks are
positions, so moving a row past *k* others necessarily moves *k* of them; no
amount of care makes a drag touch one row while rank means "index in the list".
The rank key therefore becomes sparse — a nullable column **added alongside**
`sort_order` and seeded where it is null, leaving the existing column as it
stands. That is two of the three shapes local ADR 0006 permits, *"Add a column"*
and *"Seed a new column for existing rows"*, and it is the same pattern
`updated_at` itself uses here.

**Re-keying `sort_order` in place is forbidden, and not as a matter of taste.**
ADR 0006 rules out *"any `UPDATE` that overwrites a value the previous version
wrote deliberately"*, which a person's hand-made ordering is precisely. Nor could
such a statement be written safely: multiplying every rank to open gaps is not
idempotent — on the next open it multiplies again — where that record requires
every statement be *"idempotent by construction rather than by bookkeeping: true
after it runs, and matching nothing the next time"*. Done that way the change
would trip ADR 0006's own boundary and supersede it, buying the versioned
migration mechanism it exists to defer.

Three alternatives were weighed and rejected:

- **Accept the cascade and document it.** Free, and wrong. It reproduces R9's
  failure through a new mechanism — a real edit on one machine silently reverted
  on the other, with nothing shown to the person — and it contradicts the premise
  this record argues Cosmos on.
- **Make rank device-local and unsynced.** Structurally worse than it sounds.
  Excluding one field from a whole-document push obliges the pull side to merge
  that field out of every inbound document, which *is* per-field merge — the
  machinery rejected above, reintroduced for one field and without saying so. The
  domain objects independently: it pairs `order` with `area`, and it reasons about
  per-device storage explicitly when it explains why even `view` lives on the
  task, because *"a preference kept in a sidecar or in a per-device setting would
  not survive the file being shared"*. A rank is the stronger case, not the
  weaker one.
- **Per-field merge for rank alone.** Out of scope by the position already taken
  here. In fairness the general argument is weaker for rank than elsewhere: two
  statuses have no reconciliation the domain can name, but two sparse rank keys
  are independently comparable and do have a defensible one. That is a reason to
  revisit per-field merge deliberately, not a reason to make rank the exception
  that arrives without the decision.

**None of the rank work is built.** The constraint binds the first implementation
of the sync model rather than describing what the desktop does today. The trigger fix
needs nothing from this record, and should not wait for it.

### Identity

**Device pairing, not an account.** `.devbook/arc42/02-constraints.md` requires that
personal use need no login, and inherited ADR 0012 confirms device-session JWTs
rather than a user identity.

A first device generates an `ownerId` and a pairing secret. A second device is
paired by entering a short code, out of band, once. Each device then holds its
own long-lived registration credential in the OS credential store — DPAPI on
Windows — and exchanges it for a short-lived JWT (15–60 minutes, per inherited
ADR 0012) on each sync. The `ownerId` is the partition key of both containers.

**Amended 2026-11-24 by local ADR 0058 §1 and §2.** The first device enrols, and
recovery runs, through the owner's GitHub sign-in. The `ownerId` is the pinned
`Owner:OwnerId`, or one derived from the owner's GitHub user id. A device proves itself
with a hardware-bound key and a `private_key_jwt` assertion. Only a device without a key
still gets a registration credential. The paragraph above stays as the first choice.

**The sync service, not Cosmos, is what keeps a device inside its own partition.**
An earlier draft of this record said the partition key itself enforced it — that a
device "can only ever read the partition its token names" — and that was wrong.
Service-to-Azure access uses **managed identity** with a Cosmos data-plane role
assignment, and that role is scoped to the account: as far as Cosmos is concerned,
the service may read every partition in both containers. What actually constrains a
device is service code, which reads the `ownerId` out of the device's JWT and
refuses to issue a query outside the partition that JWT names.

The difference is recorded rather than smoothed over, because it moves where the
isolation lives. It is not a property of the storage layer that holds however the
service behaves; it is one check in one service, standing in front of a credential
that can see everything. It is also the only place the check could go, given the
identity model this record chose: Cosmos cannot authorize a principal it has never
heard of, and device-session JWTs are principals it has never heard of. Inherited
ADR 0012's device sessions and per-partition data-plane authorization are not
available at the same time, and this record takes the device sessions.

Managed identity still buys what it was chosen for: no connection strings, no
account keys, nothing in configuration to leak — the posture inherited ADR 0013
asks for. What it does not buy is per-partition authorization, and the query-scoping
check is the part of the service that carries that weight instead.

> **Implemented, 2026-09-07 — for the inbox surface, ahead of the Cosmos store.**
> First-device registration, pairing-code issuance and redemption, and
> short-lived (30-minute HS256) device tokens are built in
> `Backlog.Modules.Sync.Api`, `Backlog.Modules.Sync`, and the client-side
> `Backlog.Infrastructure.Sync`. The service validates every field this section
> asks for — issuer, audience, lifetime, signature, and a pinned algorithm — and
> the query-scoping check described above exists as `OwnerScopeFilter`, in front
> of a fallback-deny authorization policy. Device registrations and pairing
> codes lived behind ports in an in-memory adapter at first, so the registry did
> not survive a restart; that persistence gap was the deferred half of this
> section, not the identity model itself.
>
> **Implemented, 2026-09-14 — the deferred half.** The two ports are served from
> Cosmos: a `devices` container holding one document per registration and a
> `pairingCodes` container holding one per live code, both on the account the
> replicas use and reached under the same managed identity. Nothing about the
> isolation story above moves: the identity can still see every partition, and
> the check in code is still what keeps an owner inside their own devices. What
> is worth saying is that these containers are partitioned on `/id` — the device
> id, and the code hash — rather than on `/ownerId` like the replicas. The read
> that runs on every token mint is the one that *finds out* the owner, so it has
> nothing but the device id to address a partition with; on `/id` it is a point
> read, and the two owner-scoped reads behind the Devices tab pay for that with a
> cross-partition count bounded by how many machines one person owns. The
> documents hold hashes only, as before: a copy of either container is not a
> copy of any secret.
>
> **Amended, 2026-11-24 — two more containers and one more count (local ADR 0058).**
> `assertionReplays` holds one document per spent device assertion, created once and
> never indexed (§2). `connectorCredentials` holds the remote connector's client,
> refresh tokens and family markers (§8). Both are partitioned on `/id`. The guard that
> refuses enrolment on a deployed service with no pinned owner (§1) runs one more
> cross-partition count over `devices`, `AnyOutside`, bounded like the Devices tab's
> reads.

### The transport that was considered and deferred

**A per-device single-writer append-only log**, held in a shared folder or a git
repository. Each device writes only its own log and reads everybody else's, and
the current state of a task is a fold over all of them. It is deferred, not
dismissed, because it is a genuinely good answer to the problem as this record
first stated it.

What it buys is not small. Single-writer per file means file sync has nothing to
merge, so the R9 failure mode disappears without any service existing at all — no
Azure account, no managed identity, no monthly cost however small, and none of the
trust boundary the **Identity** section above has to argue about. Its conflict
story is also the stronger one: reconciling append-only logs is a fold over
recorded intent, where this record's whole-document last-write-wins discards one
side of a concurrent edit and cannot say that it did.

**What it cannot do is serve the phone or a second machine's IDE, and that is why
it lost.** The log lives in a folder, so a participant has to be something that
mounts that folder. The phone does not: it pushes a capture over HTTP and shares no
filesystem with any desktop. Neither does an IDE extension on a second machine with
no synced folder configured. Both are named channels in this architecture, both
already speak to the sync service, and both are in this record's scope. A transport
that reaches only the desktops would leave them exactly where they are now, which is
the problem this record exists to solve, solved halfway.

Adopting both was considered and is worse than either: two transports means two
reconciliation rules over one aggregate, and the question of which one wins when
they disagree has no good answer.

It stays on the table for the narrower case it answers well. If some corpus that
only desktops touch ever needs to travel and a cloud replica of it is unacceptable,
the append-only log is the shape that corpus should take — and this record is where
to find the reasoning rather than rediscovering it.

### The database filename

**The local database stays `backlog.db` on every device.** A per-device filename
is rejected as a pre-sync mitigation, and left available to the sync slice, where
the device identity above already exists to supply the name.

The question is whether `SqliteTaskRepository.DatabaseFileName` — today a constant
`"backlog.db"`, combined with whatever root the workspace points at — should
become something like `backlog-JS-DESKTOP.db`, so that two machines sharing a
synced root never contend for one file.

It would work as far as it goes. Two devices would write two files; the `-wal` and
`-shm` sidecars derive from the database name and would separate with it, so the
worst hazard — a sidecar arriving without its matching file and rolling back
committed transactions — goes with them; and OneDrive would have nothing to
conflict. **It would also convert a loud failure into a silent one.** Each device
reads only its own file, so the two backlogs diverge and nothing says so. The loss
recorded as R9 was noticed at all because edits visibly reverted; two quietly
divergent backlogs would be discovered weeks later, and file sync would go on
replicating both files to both machines for no benefit. That is not a smaller
failure than the one it prevents. It is a less visible one.

Three further things make it the wrong change to make first:

- **It would disable the only cross-device freshness the product has.**
  *(Retired 2026-09-16 — see the amendment under Status.)* `TasksDesktopState`
  polled the newest timestamp across `backlog.db` and its two sidecars for
  exactly one reason, which its own summary stated: two machines could share one
  `backlog.db` through a synced folder, and the second had no way to be told
  about the first one's writes. A per-device name would have left that watcher
  watching a file no other machine ever writes. The poll is gone now, so this
  leg of the argument is gone with it.
- **It needs a device identity, and the product should have exactly one.** The
  device id that pairing assigns is it. `Environment.MachineName` exists
  today and is the obvious shortcut, but a machine can be renamed and two machines
  can share a name, so a file named from it is neither stable nor unique — and
  adopting it would leave two device identities free to disagree. Naming the file
  from the pairing identity means the rename cannot precede pairing.
- **Renaming an existing database is not additive.** Local ADR 0006 permits three
  shapes and this is none of them; it is precisely the non-additive change that
  supersedes 0006 and forces a versioned migration mechanism to be built. Spending
  that on a file name, against a hazard the sync service removes anyway, inverts
  the order of the work.

**What the residual hazard needs is detection, not a rename.** R9's mitigation now
rests on the user keeping the workspace root off a synced disk, and nothing in the
app checks: a root already on OneDrive stays there. A startup check that
recognises a known sync provider's folder — OneDrive, Dropbox, Google Drive,
iCloud — and says so on the Storage screen closes that gap without touching the
schema. It also covers the whole root rather than one file in it, which is the
durable argument for putting the check on the root: a per-device filename would have
to be invented separately for every file the root holds, and the root's contents are
not fixed.

When this was written the roadmap plan was the standing example — `_roadmap/plan.json`
sat under the same root with the same hazard. It no longer does; it moved into
`backlog.db` on 2026-09-05, which removed that file rather than mitigating it. The
argument is left standing on its own terms because the check is still the right shape,
and because the workspace settings and feature flags remain per-device JSON files
under the same root by deliberate choice.

Once the sync service ships, the workspace root goes back to being a local folder
and the hazard is structural rather than advisory. Per-device filenames stay
available then as belt and braces, on terms this record states in advance: named
from the pairing identity, and adopted for **new roots only**, leaving an existing
`backlog.db` where it is so the change stays additive and ADR 0006 stands. That is
a judgement for the slice that builds sync, not a prerequisite for it.

### Deployment

**Bicep under `infra/sync/`, provisioned and deployed with `azd`**, alongside the
existing `infra/foundry/`. One environment (`prod`) is enough for a personal
tool. GitHub Actions deploys on push to `main` using **OIDC federated
credentials**, so no publish profile or service principal secret is stored in the
repository.

Provisioned resources: Container Apps environment and app, Cosmos DB serverless
account with the `tasks` container, Key Vault, Log Analytics, and Application
Insights. OpenTelemetry already flows through `AddServiceDefaults()`, so
observability needs wiring, not designing.

Local development runs against the **Cosmos DB emulator** as an Aspire resource,
so no cloud account is required to build or test the sync path.

Indicative cost at single-user volume: Cosmos serverless a few cents per month,
Container Apps zero while scaled to zero, Key Vault and Log Analytics within
free grants. Well under €5/month.

### Version compatibility

The service ships by hand and the desktop and the phone from their own tags, so
the service can move its contract past an app still installed somewhere. An app
that went on syncing against it would lose the fields it does not know. **The
service's version alone decides whether an app may sync.**

*Amended 2026-10-21: the infrastructure still ships by hand, but the service now
ships with every Release All run, under the number the desktop and the phone
carry (`.devbook/arc42/07-deployment-view.md#release`). That number is not the
version below, and a release never moves the version. The reasoning stands,
because an app installed from an older release can still meet a newer service.*

- **The service says its version.** The anonymous root, `GET /`, reports it as
  `version`. The number is the `<Version>` in `Backlog.Modules.Sync.Api.csproj`,
  not the SDK default. *Amended 2026-10-21:* beside it, `GET /` reports the
  release the service was deployed under as `release`, stamped by Release All
  through the MSBuild property `BacklogRelease`, and null on a service deployed
  any other way. No client reads `release` to decide whether to sync.
- **The app compares before it sends.** Each sync client compares that number with
  its own app version, part by part, a missing part counting as zero. While the
  service's is higher, the client sends nothing, the token request included. It
  answers each request itself with a 426 `sync.client_outdated`, so every caller
  reads it as it reads any other failure, and the person reads "Update Backlog to
  keep syncing."
- **Nothing waiting is lost.** The desktop's watermarks and cursors stay where they
  were, and the phone's outbox holds its entries rather than refusing them.
- **The verdict is asked again.** It is kept per service address for ten minutes, so
  a service rolled back to a version the app matches is synced with again without a
  restart.
- **An unreadable answer stops nothing.** A root that does not answer, or reports a
  version the app cannot read, leaves sync as it was before the check, and is asked
  again after a minute.
- **Raising `<Version>` is the breaking change.** It is raised on purpose, in the
  change that breaks older clients, and the deploy then stops every client below it.
  The service is deployed before the first client release that carries the check
  (`.devbook/arc42/07-deployment-view.md#provisioning-and-delivery`).

## Consequences

Positive:

- The reported data loss becomes structurally impossible. Two devices reconcile
  through a store built for concurrent writers instead of racing to overwrite one
  file.
- Local-first survives fully. Every core workflow still runs offline, and the
  cloud stays additive exactly as `.devbook/arc42/02-constraints.md` requires.
- The workspace root goes back to being a local folder. The Storage screen's
  advice to point it at a synced folder becomes both correct and harmless again
  once it is rewritten, because the database no longer travels by file sync.
- The cloud tier finally does the job it was documented to do. The Azure
  deployment view, the sync module, and the conflict policy stop being aspirational.
- The mobile and IDE channels get multi-device task access as a by-product; they
  already speak to this service.
- Manual ordering survives multi-device use. The sequence a person arranged by
  hand is one of the things they would notice losing, and it travels as ordinary
  aggregate state rather than being dropped at the device boundary.
- **Session records become answerable from a device that did not run them.** The
  machine that ran a session stops having to be the machine the person is sitting
  at, which is the whole point of a fleet view and is not achievable while the
  evidence never leaves the environment that gathered it.
- **The phone's captures stop being transient.** `SyncStore`'s in-memory dictionary
  loses everything it holds when the container scales to zero, which is most of the
  time. A capture that lands in the `tasks` container is durable from the moment the
  phone pushes it, and it retires the stand-in rather than adding to it.

Negative:

- **A modification timestamp was a schema change to a store with live user data**,
  and this repository had no migration mechanism — the gap inherited ADR 0014
  records. This decision forced that story to be written, and it was: local ADR 0006
  names additive, idempotent bootstrapping as the mechanism, and `updated_at` and
  `deleted_at` were its first live-data change. That cost has been paid, and it was
  paid before this record was accepted rather than after.
- **Last-write-wins loses edits by design.** Two devices editing the same task
  while both offline will keep one version and discard the other. This is the
  policy the architecture already chose, and it is accepted here rather than
  re-litigated, but it is a real loss and the user is not told when it happens.
- **A replica of personal task content now lives in Azure.** The threat model
  changes: content that was purely local is now in a cloud account, and Key
  Vault, managed identity, and the service's query scoping are what stand in front
  of it.
- **The sync service is a trust boundary, and one check inside it carries the
  isolation.** Per **Identity** above, the managed identity is account-scoped and
  Cosmos does not enforce per-partition access; the service refusing to query
  outside the partition the device JWT names is what does. A bug there is not a
  degraded experience, it is a data-exposure defect, and it deserves tests that
  assert the negative case rather than only the positive one.
- **A second kind of personal state now leaves the machine.** Session metadata —
  which repository, which branch, when, for how long — describes a person's working
  patterns even with prompts and file contents withheld. The whitelist under
  **Session records** is what bounds that, and a whitelist is only as good as the
  code that honours it.
- **A task can sync while its attachment does not.** A task's attachment is a
  path on the desktop file system, and this record does not move it. The blob
  store that `.devbook/arc42/07-deployment-view.md` now provisions carries a
  capture's files only (local ADR 0014), and hands them to the desktop that
  receives the capture. The second machine therefore receives a task
  referencing a file it does not have and has no way to fetch. For tasks this is
  deferred rather than solved, and it is stated here so that "the task synced" is
  not read as "everything about the task synced".
- **A second store to keep consistent.** ADR 0003's own argument against
  many-files was that no two of them can be allowed to disagree; a replica is by
  definition a second copy that can. The change feed and the tombstones exist to
  bound that, not to eliminate it.
- **The sparse rank key is a second schema change riding the same mechanism.**
  ADR 0006 noted that its bootstrap ran on every open, so its cost grew with the
  number of statements; this adds a column and a seeding `UPDATE` to that list,
  and moves the mechanism nearer the boundary at which it stops being enough.
  *Amended 2026-10-13: the bootstrap now runs only on an open whose file is not
  stamped with the store's current schema definition (local ADR 0006), so the
  list's cost is paid once per file per definition rather than on every open.*
- **Two callers derive rank from a list index and have to stop.** The importer
  starts new entries at `existing.Count`
  (`src/Modules/Tasks/Backlog.Modules.Tasks/Features/ImportPlan/ImportPlanCommand.cs:101`)
  and the desktop saves a new entry with its row index as its rank
  (`TasksDesktopState.cs:2195`). Both assume rank is a position, and neither
  survives a sparse key unchanged.
- Cosmos serverless has a 20 GB logical partition ceiling. Irrelevant at personal
  scale, and a hard wall if the product ever stops being single-user.
- **The file-sync hazard survives until this decision is built.** The filename
  decision above deliberately declines the one change that would blunt it early,
  on the grounds that it trades a visible failure for an invisible one. What
  stands in its place until then is a warning the user can ignore, plus detection
  that is not written yet.

Neutral:

- The Task aggregate has gained `updated_at` and `deleted_at`. Both are
  infrastructure-shaped, and neither carries a lifecycle invariant, but they are
  domain-visible enough to belong in `.devbook/domain/work/domain.md`.
- Soft delete changes what "delete" means locally: the row persists as a
  tombstone until it is reaped. How long the *cloud* keeps one is settled above at
  180 days of container TTL; how long the *local* database keeps one is a separate
  question and is still open below.
- Retention stops being something anybody writes. Both numbers — 180 days for task
  tombstones, 12 months for session records — are container TTL settings, so the
  open question this record used to carry about tombstone retention is closed.
- `Backlog.Modules.Sync.Api.SyncStore` has retired — deleted 2026-09-07. It was
  always described in its own doc comment as an in-memory stand-in for a TTL-backed
  store; the `tasks` container is that store, and the capture path was the first
  thing to reach it.
- `0` stops meaning "never ranked". The current read leans on it — unranked rows
  share the default, sort ahead of ranked ones and fall back to recency
  (`SqliteTaskRepository.cs:179`) — so the sparse key needs its own answer for a
  row nobody has ordered.
- Nothing here makes Azure canonical for anything, and nothing here changes what
  canonical means for a task. ADR 0003 stands.
- The database file keeps the name `backlog.db` on every device, so nothing that
  reads a workspace root by that name changes: `WorkspaceSettingsStore.DatabasePath`,
  local ADR 0010's backup, and the tests that pin the path all stand as written.

## Open questions

- **How long the local database keeps a tombstone.** The cloud side is settled —
  180 days of Cosmos TTL on the `tasks` container, 12 months on `sessions`. What a
  device does with its own soft-deleted rows is not: nothing purges them today, and
  a local reaper has to expire no earlier than the cloud one or it will re-push a
  row the replica has already let go.
- **Attachments — answered for captures by local ADR 0014, still open for tasks.**
  **The gap this record leaves is that a task can sync while its attachment does
  not** — the second machine gets the task and a reference to a file it cannot
  reach. Local ADR 0014 (accepted, built) answers the half the phone needs: an Azure
  Storage account beside this replica, reached only through the sync service,
  carries a capture's files, and the capture document carries their metadata but
  never their bytes. It deliberately leaves a task's attachment — a path to a
  desktop folder or archive — machine-local, so for tasks the choice is still
  between putting those bytes in that store too and an explicit statement, on the
  screen, that attachments are machine-local.
- **Roadmap plan — half answered, and the half that remains is narrower.** Its share
  of the *hazard* is closed outright: as of 2026-09-05 the plan is a `roadmap_plan`
  row in `backlog.db` rather than `_roadmap/plan.json`, so there is no second file
  under the root for a sync product to conflict, and no second sync protocol to keep
  correct. The row was given `updated_at` in the same change, written from the table's
  first day, so last-write-wins is expressible for a plan without the back-seeding the
  `tasks` table needed. What is still open is whether the plan **replicates** at all
  and on what terms — whether it becomes a third container, a document in one of the
  two, or stays local like the settings. Nothing here decides that; the point is that
  the decision is now free to be made on its merits rather than forced by a file.
  *Amended 2026-09-29: answered by local ADR 0018. The plan replicates
  as one whole document in the `tasks` container, under the kind token
  `roadmap-plan`. Its JSON is carried in `ContentMd` and it is last-write-wins on
  `roadmap_plan.updated_at`. The planning pace travels beside it as a second
  document, `planning-pace`. No third container is added, and the replica still
  does not look inside either payload.*
- **Whether the sync slice adopts per-device filenames after all.** This record
  declines them now and states the terms on which they could land later — named
  from the pairing identity, new roots only. Whether that belt and braces earns its
  cost once the hazard is already structural is a judgement for the slice that
  builds sync.
- **Whether `sort_order` is frozen or dual-written** while the sparse key is
  introduced. Freezing it is simpler and leaves an older build reading a stale
  order; dual-writing keeps that build correct and reintroduces on every drag the
  cascade the sparse key was added to remove.
- **What an unranked row sorts as** under the sparse key, now that `0` no longer
  carries that meaning.
- **The reorder path has no tests at all.** Neither `ReorderTasksCommandHandler`
  nor `NormalizeOrderAsync` is covered anywhere, so the skip-if-unchanged test
  that bounds every number above is unverified. Not a precondition for this
  record, which chooses a direction; a precondition for the trigger fix, because
  that change is judged entirely by which rows it stops writing.
- **Recovering the six conflicted copies** is a data-recovery task, not an
  architecture one, and is tracked separately.

## History

```meta
```

| Date | Change | Why |
| --- | --- | --- |
| 2026-11-24 | Identity follows local ADR 0058: GitHub sign-in at enrolment and recovery, a pinned or derived owner id, and hardware-bound device keys. `assertionReplays` and `connectorCredentials` join the containers, and the unpinned-owner guard adds a cross-partition count over `devices`. | Plan `zero-trust-auth` final check, PR #1971. |
| 2026-09-23 | A replicated session record carries its title, cut to 500 characters. | The replica is the owner's alone, and an id does not let a person recognise a session once its transcript is cleaned away. |
| 2026-09-05 | Session records ride the replica under a field whitelist, and the title stays home. | A title is a fragment of a prompt, and prompts stay on the machine. |
| 2026-09-03 | An Azure-hosted replica carries multi-device sync; the local store stays canonical. | Two machines writing `backlog.db` through file sync produced conflicted copies and reverted edits. |
