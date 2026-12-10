# ADR 0011: Devbook annotations are the person's data, in a Backlog-owned store, replicated through a third container

```meta
date: 2026-09-16
related: [".devbook/arc42/08-crosscutting-concepts.md#storage-and-sync", ".devbook/arc42/08-crosscutting-concepts.md#task-sync", ".devbook/arc42/08-crosscutting-concepts.md#devbook-database", ".devbook/arc42/adr/0003-sqlite-is-the-canonical-local-task-store.md", ".devbook/arc42/adr/0004-knowledge-index-is-a-generated-local-database.md", ".devbook/arc42/adr/0005-azure-hosted-task-replica-for-multi-device-sync.md", ".devbook/arc42/adr/0009-captures-are-a-document-kind-on-the-replica.md", ".devbook/domain/devbook/features.md", ".devbook/arc42/adr/0044-devbook-subject-state-lives-in-backlogs-own-store.md", ".devbook/design/interaction-guidelines.md#save-timing-and-debounce"]
c4: [backlog.desktop.devbook, backlog.cloud, backlog.cloudDb]
```

## Status

Accepted, and built: the store, the port, the third replica container, its
endpoints and the desktop exchange landed together on 2026-09-16.

> **Amended, 2026-09-18 — a push may never move a document backwards.** The
> replica this record copied from local ADR 0005 kept whichever copy of an
> annotation arrived last, and that let a device's *echo* win — the defect the
> task replica was amended for on the same day, and the same defect here,
> because the annotation exchange is the task exchange's copy. Every device
> pushes everything above its own watermark, and a document it received on a
> pull sits above that watermark exactly as an edit does — so each device
> re-sends what it pulled, once, on its next push. When the other desktop had
> resolved, deleted or reworded the remark in between, the echo replaced the
> tombstone or the edit at the replica, and the first desktop then took the
> older copy back over its own pushed one, because the merge treats the replica
> as authoritative for anything a device has already sent. A deleted remark
> came back on both desktops; an edit reverted to the version the other had
> pulled. Both annotation adapters now refuse a pushed copy that is not a later
> version than the one held — later by `updated_at`, a tombstone beating the
> live copy it replaced on a tie, an identical pair changing nothing
> (`AnnotationChangePrecedence` in the Sync module, a copy of the task rule
> rather than a shared one, on this record's terms; the Cosmos adapter reads,
> compares, and writes against the etag, re-reading on a race rather than
> letting timing decide). The push response's `accepted` count is honest about
> it, and the client already treats a short count as nothing to act on. What
> this costs is the one race arrival order was chosen for: two desktops editing
> one remark in the same interval now resolve to the later-*stamped* edit rather
> than the later-*uploaded* one, so a skewed clock can pick the winner. Both
> orderings lose one edit in that race; only arrival order also lost every
> deletion. `_ts` still orders the feed and the merge's tiebreaks are unchanged.
>
> **Amended, 2026-09-21 — nor may a pull.** The merge no longer takes an older
> copy over a local remark at or below the push watermark; it applies the
> replica's own rule on the pull side and the watermark no longer enters it.
> The same change, for the same reason, as ADR 0005's amendment of the same
> date, which carries the account.
>
> **Amended, 2026-10-14 — one remark the service refuses no longer refuses the
> rest.** The endpoint still refuses a batch whole, and the desktop pushed every
> remark it held, so one it could never store — a remark filed under no
> repository alias, which is where a remark on the storage-folder devbook or
> with nothing scoped lands — had every push answered
> `sync.annotation_invalid`, the watermark stood still, and the pull behind it
> never ran. The rule the endpoint checks is now one rule both ends run:
> `AnnotationRecordLimits.WhyRefused` in `Backlog.Modules.Sync.Abstractions`,
> shared on `SessionRecordLimits`'s precedent so the two cannot drift apart.
> Before it batches, the desktop push leaves out a remark that rule refuses — no
> repository alias, a blank chapter path, a negative block index, or a field past
> its bound — logs a Warning naming its id, its chapter path and the reason and
> never its body, counts it in `AnnotationSyncSummary.Skipped`, and moves the
> watermark past it. None of those faults mends without an edit, and an edit
> stamps the remark past the watermark again, so it is offered once more then.
> A tombstone now travels with an empty body, so a remark whose body grew past
> the bound can still be deleted on every device.
>
> **Amended, 2026-10-30 — a second Devbook record takes this arrangement.** A
> devbook subject's workflow state (local ADR 0044) is kept and replicated the way
> this record keeps a remark: one JSON file per repository under the storage
> folder, in `devbook-subjects/`, and a container of its own, `devbookSubjects`,
> with its own route, `/api/sync/devbook-subjects`. Three things differ, and ADR
> 0044 §7 gives the reasons. The id is derived from the repository and the
> subject, so two devices converge on one document. A tie in `updatedAt` changes
> nothing. Nothing is deleted, so there is no tombstone and the container has no
> TTL. `DevbookSubjectSyncWorker` is one more copy of this record's loop, so the
> extraction deferred under **Consequences** now faces five copies. It is still
> deferred. Nothing about remarks changed.
>
> **Amended, 2026-11-02 — a remark carries its kind and its branch, and a
> repository's open fences arrive as remarks once.** devbook's branch-true decision
> (`JSdotNet/devbook:.devbook/arc42/adr/chapter-schema.md#branch-true-devbook`) makes
> the tool's store, not the fence, the place an open note lives. Plan entry 6
> follows it:
>
> - **A remark is keyed by repository alias, branch and chapter path.** The branch
>   is null for the default branch, which covers a clone, a default-branch snapshot
>   and every remark stored before the field existed. A remark left on a
>   named-branch snapshot carries that branch's name, and shows on that branch
>   alone.
> - **A remark carries a `kind`** from devbook's closed set: `comment`, the
>   default, `question`, `suggestion` or `flag`.
> - **The wire gains two optional trailing members.** `AnnotationPayload` adds
>   `Kind` and `Branch` on `BlockHash`'s precedent, so a payload without them, from
>   an older build or service, reads as a `comment` on the default branch.
>   `AnnotationRecordLimits.WhyRefused` refuses an unknown kind and a branch longer
>   than 255 characters, at the endpoint and in the desktop push alike.
> - **The port gains a third kind of write.** Beside the panel verbs and `Apply`,
>   `IDevbookAnnotationStore.ImportIfAbsent` writes a remark only when the store
>   holds no document under its id, a tombstone included. Local ADR 0044 §8 runs it
>   once per repository: each open `annotation` fence on the default branch becomes
>   a remark of its kind, and a resolved one is skipped. The remark keeps the
>   fence's author, its date or else the time of the commit that added the file,
>   and its replies folded into the body. The import raises no remark
>   notification, because nobody left the note on another device.
>
> The 2026-09-25 note under **What does not change** said a fence is never
> converted into or out of a remark. That is reversed in one direction only: an
> open fence becomes a remark once, and Backlog still never writes a fence.
>
> **Amended, 2026-11-23 — an orphan in a margin stands beside its remembered
> block.** Where the read view draws remarks in a margin column (the Devbook read
> view, whenever a chapter has any), an orphaned remark is no longer gathered at
> the end. It stands level with the block at its stored index, clamped into
> range, labelled "Passage changed" and marked approximate, and is counted on
> that block. An orphaned AI proposal does the same, beside the last block when it
> names none. Drawn inline, both still gather at the end of the chapter.
> Placement is presentation only: no verb was added to the port and no anchor is
> written back. Nothing about the record, the port or the replica changed.
>
> **Amended, 2026-12-08 — a draft has no Cancel to remove it.** The remark box
> has no Save and no Cancel. Enter, Tab or focus leaving the box commits it;
> Escape reverts it and leaves the pane open. A fresh draft is removed outright
> when its box is closed empty or with Escape, and an existing remark whose text
> is cleared and committed is deleted through `Delete`, not stored blank. A
> selection's floating button and Ctrl+Alt+M open a draft on the block the
> selection starts in; the anchor is still that block. No verb was added to the
> port and the record is unchanged.
>
> **Amended, 2026-12-10 — a remark carries the passage it was left on.** The
> 2026-12-08 amendment's "the record is unchanged" no longer holds:
>
> - **A remark keeps an optional quote.** When a reader starts a remark with words
>   selected in its block, `IDevbookAnnotationStore.Add` takes them as `quote`.
>   `DevbookAnnotation.QuoteOf` clips nothing but shapes them: one line, trimmed,
>   at most 300 characters with an ellipsis. A blank selection is no quote. `Edit`
>   changes the body alone, so the quote never changes after `Add`.
> - **The anchor is unchanged.** The block index and `BlockHash` still decide where
>   a remark belongs. The quote is shown above the body, so an orphan still says
>   what it was about.
> - **The wire gains one optional trailing member.** `AnnotationPayload` adds
>   `Quote` on `BlockHash`'s precedent, so a payload without it reads as no quote.
>   `AnnotationRecordLimits.WhyRefused` refuses a quote longer than 1 000
>   characters, at the endpoint and in the desktop push alike. The bound is
>   looser than the desktop's 300, so a longer desktop cap needs no service
>   deploy first.
> - **A tombstone carries no quote**, as it carries no body
>   (`devbook.remark.deletion-carries-no-body`).
>
> A service still on the older contract drops the member, as it did `Kind` and
> `Branch`, so the service ships before or with the desktop.

A **local** decision, numbered in the local sequence. It **extends** local ADR
0005 — a third replica container beside `tasks` and `sessions`, on that
record's terms — and **leaves local ADR 0004 intact**: the generated
`_meta/devbook.db` stays a build output the app never writes, and this record
is partly about why a remark cannot live there.

## Context

**A remark had no home.** The arc42 and domain panels let a reader leave a
remark against a block of a chapter — a `MarkdownComment` in the read view's
margin — and kept those remarks in a dictionary on the panel component,
deliberately, because choosing a home was "a decision about a governed
knowledge folder rather than a detail of this panel". The cost was that the
Router remounts the pane on every route change: Settings and back, and every
remark was gone. Before anything else — an MCP tool that serves remarks, a
review flow that reads them — they had to exist in a store behind a port, and
that store had to outlive the panel and the process, and reach the person's
other desktops.

**Three homes were on the table, and two are wrong for reasons already
recorded.**

- *`_meta/devbook.db` in the repository.* Local ADR 0004 makes it a generated,
  git-ignored build output that the Node generator recreates from scratch and
  the app reads and never writes; `08-crosscutting-concepts.md#storage-and-sync`
  lists the derived knowledge layer among the state that deliberately stays on
  the machine. A remark kept there is lost on the next generator run and can
  never leave the machine — the opposite of both requirements.
- *A table in `backlog.db`.* Local ADR 0003's file already has three owners
  (Tasks, Roadmap, Inbox) and local ADR 0006 warns that every added shape moves
  the additive-bootstrapping mechanism towards its limit. A remark on a
  repository's chapter is Devbook's, not Tasks'.
- *The devbook `annotation` fence.* The devbook convention has its own note —
  a fenced block written into the chapter beside the passage it is about,
  shared through git, read by review mode and skipped by everything else. That
  is a repository artefact with a schema and a lifecycle the plugin governs. It
  is not what the panel's remark is: a private reading note, which must also
  work on a chapter read from a branch snapshot nobody can write to (local ADR
  0008).

**Cross-device is the ask.** "Store the annotations, including sync" meant the
person's other desktops, through the sync service — not a file a sync product
carries, which local ADR 0005 exists to rule out.

**The wire had a shape question.** Local ADR 0009 rode captures in the `tasks`
container because a capture *is* task-shaped and the desktop merge only needs
one kind token to route it. An annotation is not task-shaped: the fixed
25-field `TaskPayload` has no honest place for a repository alias, a chapter
path and a block index, and unknown JSON members are dropped by both the model
binder and the Cosmos serializer. `08-crosscutting-concepts.md#storage-and-sync`
already says why `sessions` is a separate container — its own change feed,
indexing policy and retention, at no per-container cost under serverless — and
the same reasoning applies.

## Decision

**A remark on a Devbook chapter is the person's data, kept by Backlog in a
store of Devbook's own, and replicated between the person's desktops through a
third replica container, `annotations`, on the task container's terms.**

### The record and the port

`DevbookAnnotation` (in `Backlog.Modules.Devbook.Abstractions`) names a remark
by **repository alias and repository-relative chapter path**, never by a folder
on disk, so the same remark names the same chapter on every device — the alias
is the cross-device name a repository already has (local ADR 0005 §Session
records). It is anchored by **block index and a short digest of what that block
said** (`BlockHash`, from `MdBlockDigest`), for the reason `MarkdownComment`
gives: the index says where to look, the digest says whether the block found
there is still the one the remark was about. A chapter edited above a remark is
re-anchored to the block that matches — nearest the remembered index first —
and only a remark whose block has genuinely gone, or whose wording has been
rewritten, is an orphan: it never vanishes and is labelled as having lost its
passage. Drawn inline, it shows at the end of the chapter. Drawn in a margin
column, it stands level with the block at its remembered index, clamped into
range, and is marked approximate. That placement is a guess the view makes when
it draws; it never writes the anchor back. The digest is
taken from the block's text rather than its source lines, so rewrapping or
re-emphasising a passage does not break the anchor. A remark stored before the
digest existed carries none, and is anchored by index alone exactly as it
always was.
It carries `UpdatedAt` and `DeletedAt`, which is what lets it replicate on a
task's terms: whole-document last-write-wins, and a deletion that is a
tombstone.

`IDevbookAnnotationStore` is the port the panels see. Its four panel verbs
(`Add`, `Edit`, `SetResolved`, `Delete`) stamp `UpdatedAt` from the store's
clock; `Apply` writes a replicated document stamps and all; `ListChangedSince`
is what a push selects. A live remark with an empty body is a **draft** — kept so
closing the pane does not lose it, opened straight into its textarea when the
chapter is shown again, never pushed, and removed outright rather than
tombstoned when its box is closed empty or with Escape *(amended
2026-12-08)*. The panels resolve the port optionally and fall back
to a session-scoped store when a host composed none, so the storybook and every
existing panel test render unchanged.

### The store

`DevbookAnnotationStore` (in `Backlog.Infrastructure.FileSystem`) keeps **one
JSON file per repository** in `devbook-annotations/` under the storage folder —
beside `backlog.db`, following the workspace root the way the inbox repository
does, and listed in `WorkspaceSettingsStore.OwnedRootFolders` so a move takes
the remarks along. Under the storage folder rather than beside the per-user
settings because a remark is the person's data on the same terms as their
backlog, not this machine's bookkeeping about it. The file is meant to be read:
camelCase, indented, named after the alias with a digest beside it. Tombstones
stay in it — the store cannot know when every device has seen one, and the
file is small.

The author is the writing machine's name, shown as "You" on the machine that
wrote it and as that machine's name elsewhere.

### The wire

`AnnotationPayload`, `AnnotationChange`, `AnnotationChangeRecord` and the
push/pull request and response records are the task contracts over the
annotation shape; `POST` and `GET /api/sync/annotations` are the task routes
over the third container; `IAnnotationReplica` has exactly the two operations
`ITaskReplica` relays with and nothing beside them — no `Find`, no listing, no
query a screen could be answered from. The endpoint validates at the edge the
way the session endpoint does (a remark with no alias or no chapter path could
not be placed on any device; bounded fields keep a caller out of durable
per-request-billed storage) and still refuses the whole batch: it never answers
200 for a remark it did not store. A device's watermark moves past only what
was stored, or what the device itself left out and logged because the same
rule would refuse it (`AnnotationRecordLimits.WhyRefused`; see the 2026-10-14
amendment under **Status**).

The `annotations` Cosmos container is partitioned on `/ownerId`, default
indexing, `defaultTtl` -1 with the 180-day retention stamped per tombstone from
`Sync__Cosmos__AnnotationTombstoneTtlSeconds` — the task container's
arrangement, because an annotation is edited and deleted like a task. It is
declared in the AppHost and in `infra/sync/main.bicep` beside the other two,
and the in-memory replica the endpoint tests and a bare `dotnet run` get is a
copy of the task one.

### The desktop exchange

`AnnotationSyncClient`, `AnnotationReplicaMerge`, `AnnotationSyncSession` and
`AnnotationSyncWorker` (in `Backlog.Modules.Sync.Adapters/Annotations`) are the
task pipeline's client, merge, exchange and loop over the third feed, with
their own progress file (`annotation-sync-state.json`, per-user, never the
workspace root). The merge's rules are the task merge's exactly — replica
stamp, then device stamp, then device id within a page; against the local copy,
a later version wins and nothing else does — because two devices have to agree
on them. **Amended 2026-09-18 and 2026-09-21:** the replica accepts a pushed
copy only when it is a later version than the one it holds, by `updated_at` and
then by tombstone, and the merge takes a pulled copy on the same terms; the
rule "an older copy may overwrite one this device has already sent" is gone.
See the amendment notes under **Status**. The worker is a third sibling of the other two loops rather than a
third exchange inside one, for the whole of the reasoning `SessionSyncWorker`
records, staggered eleven seconds behind the app's start so three exchanges do
not fire into the same moment. It answers to the one `sync` feature switch and
to this device being paired.

`AddAnnotationSyncStore` and `AddAnnotationSyncClient` are opt-in, on the terms
`AddSessionSyncClient` sets: a head that composes no annotation store composes
unchanged, and the mobile heads compose nothing of this.

### What does not change

The mobile and IDE heads: neither reads the annotation feed, and nothing they
do read changed. The `tasks` and `sessions` containers, their contracts and
their endpoints. Local ADR 0004: the generator is still the only writer of
`_meta/devbook.db`. The devbook `annotation` fence: a repository artefact with
its own lifecycle, which this store does not write and nothing yet promotes a
remark into.

> **Where the two meet, 2026-09-25.** The chapter views now show the fence as a
> read-only *review note* attached to its passage
> (`.devbook/domain/devbook/features.md#review-notes-in-a-chapter`), drawn apart from
> the margin remarks this record stores and never converted into or out of one.
> `DevbookAnnotationFence` reads the fence; `DevbookAnnotation` remains the
> remark. Nothing in C# writes a fence — the convention's `annotations.mjs` is
> its only writer — so this record's boundary holds unchanged.
>
> *Amended 2026-11-02:* the default branch's open fences are now imported once
> into remarks (see the amendment of that date under **Status**). A remark is
> still never turned into a fence.

## Consequences

Positive:

- **A remark outlives the panel, the process and the machine.** The failure
  this exists to remove is gone, and the store sits behind a port an MCP tool
  or a review flow can serve from.
- **No shape abuse.** Annotations have their own contracts and container
  rather than riding in `TaskPayload` fields that mean something else.
- **The two note conventions stay distinct.** A private reading note and the
  repository's shared review fence are different things with different owners,
  and neither pretends to be the other.
- **Same rules, same guards.** The exchange copies the task pipeline's
  watermark, cursor and merge rules, and every host guard
  (`*SyncClientRegistrationTests`, the provider validation) has an annotation
  counterpart.

Negative, and accepted:

- **Three copies of the loop.** `TaskSyncWorker`, `SessionSyncWorker` and
  `AnnotationSyncWorker` share a mechanism by copy. A third copy is where an
  extraction normally pays; it is deferred because the two existing loops were
  out of scope to refactor and the copy keeps their "fail separately" property
  by construction. *(Amended 2026-10-30: `NotificationSyncWorker`, local ADR
  0039, and `DevbookSubjectSyncWorker`, local ADR 0044, make five copies. The
  extraction is still deferred, on the same reasoning.)*
- **~~No re-anchoring.~~** *Resolved.* This originally read: a chapter edited
  above a remark moves the block the remark points at, and the read view shows
  an orphan at the end rather than dropping it. `BlockHash` on the record and
  the search in `MarkdownView` close it — see **The record and the port** above.
  What remains accepted is narrower: a passage whose *wording* is rewritten is a
  different block by design, so a remark on it is orphaned rather than carried
  onto prose it was never about. Its anchor is not moved, and where the margin
  draws it beside the block at its remembered index it says so ("Passage
  changed", an approximate marker) rather than presenting itself as about that
  block. Two blocks in one chapter that say exactly the same thing are told apart
  only by which is nearer the remembered index.
- **No settings surface for the third loop.** The Devices tab shows the task
  exchange's summary and offers its two resets; the annotation loop has neither
  a button nor a reset. Whoever adds them must copy the pending-flag mechanism
  `TaskSyncWorker` uses, not only the method.
- **Not in the backup.** Local ADR 0010 backs up the database and only the
  database; the remark files under the storage folder are carried by a move
  and by replication, not by the backup.
- **Emulator-only TTL blindness**, as for every tombstone here: expiry is
  deployed-only behaviour no test observes.

## Alternatives considered

- **`_meta/devbook.db`** — rejected: regenerated, ignored, never written by the
  app (local ADR 0004), and cannot sync.
- **A table in `backlog.db`, synced as a task document kind** — rejected: a
  fourth owner of the task file, and a task-shaped wire for a thing that is not
  task-shaped.
- **The devbook `annotation` fence** — rejected as the home for this remark: it
  is a repository review artefact, writes into governed folders, and cannot
  exist on a branch snapshot. Promoting a remark into one is a possible later
  flow, not a substitute.
- **Riding in the `tasks` container with `type: "annotation"`** (the ADR 0009
  pattern) — rejected: no honest place in `TaskPayload` for the annotation's
  fields, and the container's feed would carry two kinds with different
  retention needs.
