# Session Log

```meta
type: domain
```

## Session Log

```meta
type: aggregate
related: [.devbook/domain/sessions/domain.md#machine-registry, .devbook/domain/sessions/dependencies.md, .devbook/domain/sync/context.md, .devbook/architecture/adr/0087-multi-device-sync-the-replica-its-documents-and-its-identity.md, .devbook/domain/sessions/domain.session-log.invariants.md#session-log]
```

Everything one environment can say about the agent sessions it has a record of.

The consistency boundary is **one environment**, not one fleet. Only the environment
can read its own agents' records, so a log spanning several
would assert facts nobody had gathered. A view over many environments composes
several Session Logs, so grouping by environment is a
derivation, not a structural relationship.

The rules the log holds every reading to are in
[its invariants](domain.session-log.invariants.md#session-log).

**Records replicate, and none of those rules changes when they do.** Local ADR 0087
puts session records in the same cloud replica as tasks, so a record gathered on one
machine can be read on another. The path is built, off until switched on, and
has not yet run against provisioned infrastructure.

Replication decides whether another machine's sessions are in front of a reader, not what one of them means. Every
[rule of the log](domain.session-log.invariants.md#session-log)
survives, because what replicates is a record, not an authority:

- **Still single-writer.** A session ran on one environment, and only that
  environment holds the evidence for it. So nothing needs reconciling:
  there is no second version of another's record and no lost edit.
  [The single-writer invariant](domain.session-log.invariants.md#invariant-only-the-gathering-environment-writes-a-session-record)
  says where this is enforced. A reading knows how it came by each record: read here,
  or arrived from elsewhere.
- **Still one environment per log.** A reading that spans environments composes
  several Session Logs. A replicated record
  names the environment that gathered it, so nothing asserts a fact nobody gathered.
- **Still derived, never asserted.** `Session State`
  [never travels on the record](domain.session-log.invariants.md#invariant-state-is-derived-never-carried).
  It is worked out from the evidence that reached the reader. A state on the wire
  would freeze the gathering machine's reading of its own clock and
  go on saying `running` about a session that has ended. A
  record from another machine is stale rather than wrong, and the derivation says so
  from the timestamps.

  A record carries no liveness marker: the same record arrives whether the session is
  still going or ended a month ago. So silence past the `Stale Threshold` reads
  `finished` and never `stalled`. This context already applies that rule
  locally to an agent that leaves no marker. `stalled` claims that something is still
  there and quiet, and no record can tell that apart from something gone.
- **Only a whitelist travels.** Local
  [ADR 0087 §6](../../architecture/adr/0087-multi-device-sync-the-replica-its-documents-and-its-identity.md#6-session-records-are-single-writer-and-a-whitelist-of-fields)
  fixes it, and
  [an invariant](domain.session-log.invariants.md#invariant-only-the-published-fields-travel)
  holds every record to it.
- **The list carries this context's identity in full.** Local ADR 0087 settled that
  in the whitelist, not the pushing code. A record without its agent
  would let the receiving log merge two unrelated sessions, which
  [the identity invariant](domain.session-log.invariants.md#invariant-a-session-is-identified-by-agent-and-session-id-together)
  exists to prevent.
- **Retention is the store's, not this context's.** A replicated record expires
  after twelve months by container TTL. Nothing here reaps or deletes a record.
- **An environment keeps a [Session Record](domain.md#session-record) of each of its own
  sessions.** The record answers once the transcript is gone. The assistant
  cleans its transcripts away; Claude does so after a month by default. So the environment reads its
  sessions in full for the record's own sake and amends the local record from that
  reading, whether sync is on or not. A consumer's reading never amends it, and
  [what an amendment may change](domain.session-log.invariants.md#invariant-a-session-record-is-added-to-and-never-taken-from)
  is an invariant.
- **The answer for one session comes from the files as read now, then this
  environment's record, then what sync carried.** With sync on, the records an
  environment pushed also come back down the feed as a second copy. That does not make the log multi-writer, because
  [such a copy is never pushed again](domain.session-log.invariants.md#invariant-only-the-gathering-environment-writes-a-session-record).
  Those copies show under the environment's own identity, not the machine
  id the sync service issued.

Of the whitelisted fields, these carry a rule a reading holds to:

- **environment id:** Stamped by the sync service from the sender's token, never sent by the device.
- **turn count:** The number of the session's [human turns](domain.md#human-turn). Absent where the agent records none: absence is true of the record, zero is a claim.
- **duration:** For transport only. A reading derives it, so it never disagrees with the timestamps.
- **human turns:** The instant of each [human turn](domain.md#human-turn), never its text (local ADR 0096). Work counts the person's hours from them on every paired machine.
- **title:** It travels although the agent writes it from what the person typed. A session is recognised by its title on another machine and after its transcript is gone. A record from a device older than the field is headed by its session id.
- **usage-limit refusals:** The refusal's sentence never travels. A usage limit is the account's, so a refusal on one machine bounds the week on every other.

`working_folder` is not in the table: it describes one machine's disk and means
nothing on the other.

The desktop record's archived flag and scheduled task are not in it either:
[they never travel](domain.session-log.invariants.md#invariant-the-desktop-records-facts-never-travel).

Runs, waits and human turns are instants, like the activity
window. A record keeps three cases apart, and a reader never reads an absence as zero:

- a list of intervals;
- an empty list, where the agent's own format cannot mark a boundary;
- nothing, where the gathering environment had no parsable activity record.

**Replication is not the Collections MCP and changes nothing about it.** The
[Collections MCP](domain.md#collections-mcp) stays optional, reached through an
anti-corruption layer, and never authoritative for whether a session existed. It
supplies a second kind of evidence about a session this context already knows.
Replication moves records this context already holds.

A replicated record with no activity stream is complete. It may carry the
runs and waits its gathering environment folded, which measure the session's time and
are not a stream of what it did.

### Agent Session

```meta
type: entity
aliases: [AgentSession, session, session_id, AgentSession.Archived, ScheduledTask, AgentSession.DesktopTitle]
related: [.devbook/domain/sessions/domain.md#session-view, .devbook/domain/sessions/dependencies.md]
```

One working session of one agent. It is identified by `Session Identity`: the agent
plus the identifier that agent gave the session.

An Agent Session holds:

- the [environment](domain.md#environment) it ran on, as its display name and its `EnvironmentId`;
- a display title;
- its `Working Location`;
- its `Activity Window`;
- its `Session State`.

The display name can change while the session stays on the same machine, which is why
[a machine is told apart by its id](domain.invariants.md#invariant-an-environment-is-told-apart-by-its-id).
When external activity evidence exists, the entity also carries a
`Session Activity Stream`, a `Session Enrichment Summary`, and a `Reporting Capability`
reading for that stream.

A Claude session may also carry three facts from the Claude desktop app's own record of it:

- **archived** says whether the desktop app still holds the session in its sidebar.
  It is open, archived, or unknown. Unknown means there is no record or no flag, and [unknown is never open](domain.session-log.invariants.md#invariant-unknown-is-never-open).
- **scheduled task** names the desktop app's routine that the session is a run of. It
  is not the schedule on a [Session Row](#session-row), which is a delivery run's.
- **sidebar title** is the name the desktop app's sidebar shows for the session,
  whoever gave it. It never replaces the display title, which
  comes from the transcript, is often only the worktree folder's name, and is what a session record keeps.

The environment reads all three off its own disk and never derives them from `Session
State`. [None ever travels](domain.session-log.invariants.md#invariant-the-desktop-records-facts-never-travel).
Some running sessions, such as side sessions, have no desktop record.

Its lifecycle is not this context's to run. It appears when an agent first leaves a
record and stops changing when the agent stops writing.

### Session Identity

```meta
type: value-object
aliases: [SessionIdentity]
```

What makes a session that session: `agent` plus `session_id`. Why the agent is
part of it is
[an invariant of the log](domain.session-log.invariants.md#invariant-a-session-is-identified-by-agent-and-session-id-together).

### Working Location

```meta
type: value-object
aliases: [WorkingLocation, cwd, working_folder]
```

Where the session was working. It has four fields, and equality is by all four:

- `working_folder`;
- `repository`, optional, in `owner/name` form, as the agent recorded it;
- `resolved_repository`, optional, as this product placed it (below);
- `branch`, optional.

The repository and the branch are optional because of what the agents
write down. Copilot records both outright. Claude records the branch, which it states in its
transcript, and never the repository. A repository read off a path leaf would be a wrong fact where absence is
a true one. So a Claude session carries a branch and no repository, and a Copilot
session carries both. Absent means "the agent did not say".

A replicated session lacks the folder for a different
reason. The machine that ran the session recorded it, but it deliberately did not
travel. A path describes that machine's disk, and the reading machine would act on
it. Absent there means "cannot be shown here". Either
way nothing on this side reconstructs one:
[the log never fills a gap](domain.session-log.invariants.md#invariant-the-log-never-fills-a-gap),
whether an agent left it or the boundary made it.

The **resolved repository** is the `owner/name` of the registered repository whose
clone directory contains the working folder, on the environment that read the
session. It
[sits beside the recorded repository, never in its place](domain.session-log.invariants.md#invariant-a-resolved-repository-sits-beside-the-recorded-one).

This is not
the inference ruled out above. A path leaf is a guess about which of GitHub's
several `Backlog`s a folder is a clone of. A registered clone directory is a fact
the person stated on the Repositories screen, and a folder is either under it or
not. It is still a fact about the reading environment's registrations, not
the session. That is why it is a second field: a surface must be able to tell "the agent said" from "this product placed".

It resolves on the environment that ran the session, the only one holding both the
folder and the clone. It travels with the record, and the receiving environment keeps the sender's
resolved alias without resolving it again.

### Activity Window

```meta
type: value-object
```

When the session was alive: `started_at` and `last_activity_at`. Equality by both.
[A session always has a last activity](domain.session-log.invariants.md#invariant-a-session-always-has-a-last-activity).

### Session Activity Stream

```meta
type: value-object
aliases: [SessionActivityStream, activity stream, session updates]
```

> **Not built yet:** no code reads this stream; [TDR 0025](../../architecture/tdr/0025-the-session-activity-stream-is-unbuilt.md) records the debt.

Optional externally reported activity about one known session, ordered as that
session reported it.

The stream is keyed by `Session Identity`, not by a collection row id. The
context cares which session the activity belongs to, not how the storage keys it. It is optional because a session without Collections MCP reporting is
still complete.

### Session Activity Entry

```meta
type: value-object
aliases: [SessionActivityEntry, event_id, sequence, activity summary]
```

One externally reported milestone about a session. It holds:

- the kind of activity;
- when it happened;
- its per-session sequence;
- a short summary fit to be shown back to a person.

Identity inside the stream is by external `event_id`; order is by the session's own
sequence and then by occurrence time. Duplicates must collapse, and
late arrivals must still land in the right place.

### Session Enrichment Summary

```meta
type: value-object
aliases: [SessionEnrichmentSummary, latest activity, enrichment]
```

> **Not built yet:** no code derives this summary; [TDR 0026](../../architecture/tdr/0026-session-activity-enrichment-is-unbuilt.md) records the debt.

The one-line answer derived from a `Session Activity Stream`. It holds the latest meaningful
activity text, when external activity last arrived, and what correlation facts can be
shown beside the base session row.

It is a value object because it is a reading over the stream, not a second entity. A
new activity entry replaces the summary by deriving a later one, not by
editing a stored record.

### Delivery Run

```meta
type: entity
related: [.devbook/domain/sessions/features.md#delivery-runs-beside-their-sessions]
aliases: [DeliveryRun, run, orchestration run, flow run]
```

One orchestrated delivery run, as the run file records it. A run is a flow or
orchestration skill driven through a dashboard. It is identified by the run id
within the worktree folder it was filed under.

Two things write that file:

- a dashboard this product only reads from;
- this product itself, through `Delivery Run Recording`, for a session that chose
  Backlog as the surface it reports to.

The file has one shape either way, so a recorded run and an imported one are the same kind of thing to every reader. Which
of the two wrote it is provenance.

It holds what the file states:

- which dashboard wrote it, and the worktree key it was filed under;
- the skill and the title;
- the status word verbatim, and the change kind;
- the `Delivery Run Reference`s it names;
- when it started and when it was last updated;
- its stages, each with its status, duration, how many times it was marked done, and
  its own record of how it ran, with the round, blockers and defects it
  reported (below);
- per stage, every sub-agent call its `insights` saw, with that call's time, tokens
  and tool calls where recorded, and how many tool calls the stage made;
- its token usage in total, for delegated agents, and per stage, with the models seen;
- the owner session's context gauge, with its peak;
- its tool activity summed by category and by MCP server;
- the sessions that drove it, what started it, and a sweep's verdicts (below).

`insights` is the run file's list of the tool calls and delegated agents the driving
session reported, each filed under the stage it ran in.

The run also carries the environment its file was read on, stamped by the source as a session's is. A run file found here was written here.

The worktree key is the dashboards' own: the folder's leaf and eight hex characters
of a hash of its lower-cased path. It is one-way. `Run Attachment` derives the same key from a session's `Working Location`.

**A run can name the sessions that drove it, and then no guess is made.** A run
started through `Delivery Run Recording` with the caller's session id carries it in
`sessionIds`.
[A session that picks the run back up is added beside it](domain.invariants.md#invariant-a-session-that-picks-a-run-back-up-is-added-beside-the-others).
`Run Attachment` then
[joins such a run by identity](domain.invariants.md#invariant-a-run-that-names-its-sessions-joins-by-identity).
Only a run that names none
[is attached by worktree key and overlapping activity](domain.invariants.md#invariant-a-run-that-names-no-session-joins-by-place-and-time).
That is every dashboard file written before the field existed, and any writer that does not
send one.

**A stage can say what its pass found.** The delivery phases report three counts on a
stage's record of how it ran:

- Implement and Review report the implement ⇄ review `round`, counting from 1;
- Review reports the `blockers` it left open in that round;
- Verify reports the `defectsFound` that review had passed.

They describe the stage's latest pass, because each record replaces the one before. A
count is a whole number from zero up. A run file from before the phases sent
them, or a stage that did not run the work, reads them as absent, never as zero. Zero
is a clean round, and nobody reported one.

**A run can keep its quality facts across every pass.** A stage's counts are
its latest pass. A review that ended on a clean round reads zero blockers, and a Verify
that found a defect and re-ran clean reads zero defects.

The delivery contract's Quality
Facts are the run's cumulative record. They hold `reviewRounds` with its slices, `blockers` with a
row per round, and `escapedDefects` with the stage that found each one. `finish_run`
sends them as the run's `quality`, and the flow keeps the running count in
`runContext.quality`. A run is read from the first of the two that it holds. A reader
takes a run's rounds, blockers per round and Verify's defects from those facts where the
run carries them, else from the stages' own counts. A run with neither reads
them as absent, never as zero.

**A run can say what started it, and a sweep what it found.** Where the writer said,
a run carries its trigger, `attended` or `scheduled`. It also carries the schedule
that fired it and the repository it worked in.
[A run that says nothing reads as attended](domain.session-log.invariants.md#invariant-a-run-that-names-no-trigger-was-attended). A devbook
sync sweep closes its run with its verdicts: one row per sync unit, with each
chapter's own verdict, kept as sent. The repository is what places a scheduled run,
since every scheduled run cuts a worktree of its own.

**One run reported to two surfaces is one run here.** A flow reports its run to every
surface it is bound to. Each surface files it under an id of its own, so one piece
of work can be two files in two dashboards' folders. The reading folds such a pair
into one `Delivery Run` before anything else sees them.
[When two files are one run](domain.session-log.invariants.md#invariant-two-surfaces-reports-of-one-run-are-one-run)
is an invariant of the log.

The dashboard server keys its folder by its
own working directory, the repository's main checkout, whichever worktree the
flow ran in. The backlog surface keys by the worktree the flow named. A session id is
identity and a folder key is not, so a shared session is enough across folders and two
files naming none are not. Where partners of both kinds qualify, the one in the same
folder is taken.

[One surface's file is the merged run's record](domain.session-log.invariants.md#invariant-the-preferred-surfaces-file-is-a-merged-runs-record),
so the run shows one measurement, not the sum of two that overlap.
[It stays in the worktree the flow named](domain.session-log.invariants.md#invariant-a-merged-run-stays-in-the-worktree-the-flow-named).
Which surfaces reported it is kept beside which one wrote the file, as provenance.

The window is five minutes because a surface reattaches a run of the same skill in the
same worktree rather than opening a second. So one surface cannot hold two runs that
start close together. The window stops a run whose partner never arrived
pairing with the next run's file from the other surface.

*Delivery* run, with the adjective, because this context already has an
[activity run](domain.md#activity-run): a stretch of transcript in which an agent was
producing. A delivery run is another tool's record of work it was tracking, with a
status that tool assigned.

[Its status is the word its file wrote](domain.session-log.invariants.md#invariant-a-runs-status-is-the-word-its-file-wrote),
never derived from a reading. A surface that needs a chip normalises at the last
moment, so a new spelling degrades to a plain label, not a dropped row.

**Reading accepts every spelling; writing uses one.** A
run imported from a dashboard is somebody else's record and is reported as written,
`completed` and `success` included. A run this context records is its own, and
[is written in one status vocabulary](domain.invariants.md#invariant-a-recorded-run-is-written-in-one-status-vocabulary).

### Model Price Table

```meta
type: value-object
related: [.devbook/domain/sessions/features.md#a-price-table-for-runs-without-telemetry]
aliases: [ModelPriceTable, ModelPrice, IModelPriceStore, model prices]
```

The rates the person entered in Settings, one row per model: input, output, cache read
and cache write, each in US dollars per million tokens, each optional. Empty until filled
in. A model a run names finds its row in this order:

1. by the same id;
2. by the same model written another way, such as "Opus 5.5" for `claude-opus-5-5`;
3. by its family, such as `opus`.

A context suffix such as `[1m]` is ignored.
[An estimate with an unpriced part is no figure](domain.invariants.md#invariant-an-estimate-with-an-unpriced-part-is-no-figure). The table is this machine's, kept in the app's
local database beside the request log, and does not replicate.

### Delivery Run Reference

```meta
type: value-object
related: [.devbook/domain/sessions/features.md#the-work-a-run-is-linked-to]
aliases: [DeliveryRunReference, linked work, tracker item]
```

One piece of work a `Delivery Run` is linked to. It is the Backlog entry it was started from,
a tracker issue it was working, or a pull request it opened. It carries:

- which of those it is, and what to call it;
- the item's own title, where the file recorded one;
- its address, where it has one;
- the repository it belongs to;
- for a Backlog entry, the plan and the entry's stored id, where something named them.

Equality is by all of them.

A run holds a list of references because it has more
than one link and they differ. It starts from an item and ends in a pull
request, and a reader wants to reach either.

The address is optional, and its absence is a fact. A Backlog entry is
in this product, not on a page, and nothing here invents a URL for one. Such a reference
names the entry in one or both of two ways:

- the plan and item, where the prompt's plan item marker named them. That pair
  identifies an entry across plan versions.
- the entry's stored id, where the line the app puts on a copied entry named it.

An imported entry copied out of the app carries both markers. The stored id is the surer,
so a surface that opens the entry tries it first. Opening the entry is the
surrounding application's job; this context only names it.

A reference can also reach a run from outside its file. Where the run names no entry,
the surrounding application supplies, by session id, the entry that linked the run's
session, so this context never reads Tasks. A surface shows that entry as the
run's own outcome, not as a chip of its own.

No state rides on a reference. Whether the issue is open or the pull request merged is
a reading of the tracker, which this context has not performed. A `Session Log` that
reported one would fill a gap nobody looked into, which
[its invariants](domain.session-log.invariants.md#invariant-the-log-never-fills-a-gap) forbid for a session's own fields.

### Session Row

```meta
type: value-object
related: [.devbook/domain/sessions/domain.md#run-attachment, .devbook/domain/sessions/features.md#delivery-runs-beside-their-sessions]
aliases: [SessionRow, row]
```

One row of the session list. It is one of three things:

- an `Agent Session` and the `Delivery Run`s it drove;
- a single `Delivery Run` the list holds no session for;
- every such run that one schedule fired in one repository.

The row is the unit the list shows, because a session and a run describe the same work
from two sides, and this environment may hold either.

Every fact read off a row comes from whichever source has it, and the row says nothing
neither source said.
[A run-only row speaks with its run's facts](domain.session-log.invariants.md#invariant-a-run-only-row-speaks-with-its-runs-facts):
a schedule's row is titled by the schedule, since each of its runs cut a worktree
nobody reopens. [A session row is called what the desktop app calls it](domain.session-log.invariants.md#invariant-a-session-row-is-called-what-the-desktop-app-calls-it)
where the app's sidebar names it. [A run-only row is Finished](domain.session-log.invariants.md#invariant-a-run-only-row-is-finished).

A session row's repository is
the session's. Where the agent recorded none, it is the tracker item a run of it named.
That is a recorded fact from a second source, not the guess from a path the Session Log forbids.

A row also answers four questions, each from
whichever side recorded it, never from a default:

- **Model**: the model the session spent the most output on, else the first model a
  run of it observed.
- **Effort**: the reasoning effort the owner session ran at. Telemetry answers first:
  the effort on the owner session's most recent main-loop request in the
  `Claude API Request Log`, on the row's model. A main-loop request is one whose
  `query_source` is `repl_main_thread` or `sdk`, so a side query such as a compaction
  or a title is not one. The requests are read for the selected row, so a row reads
  telemetry once selected and the run files until then.

  Otherwise the effort is read from the latest stage of a run on the row that ran
  inline, in the owner session, and recorded its effort. A sub-agent's request and a delegated stage carry the
  sub-agent's effort, not the session's. With neither, the effort is not
  recorded.
- **Output**: the session's own output tokens, summed over its models, else its runs'
  totals.
- **Duration**: from its start to its last activity, where the start is dated.

The row's title is also read for what the session is for. That reading is the
[Session Title Reading](#session-title-reading), and the list shows it beside the title.

### Session Title Reading

```meta
type: value-object
related: [.devbook/domain/sessions/domain.session-log.md#session-row, .devbook/domain/sessions/domain.md#session-grouping, .devbook/domain/sessions/features.md#a-filter-bar-over-the-list, .devbook/domain/sessions/domain.session-log.invariants.md#invariant-a-row-shows-its-title-less-its-prefix]
aliases: [SessionTitleReading, SessionTitles, Session Purpose, SessionPurpose, purpose, Plan State, PlanState, standing session]
```

What a `Session Row`'s title says about the session. It has four parts:

- the **Session Purpose**, what the session is for;
- the **plan tag**, the plan the session belongs to, without its `+`;
- the **Plan State**, on a plan's own session only: Draft or Imported;
- the **shown title**, the title less its prefix.

People write the prefixes by hand in the Claude desktop app's sidebar, and the backlog-tools
skills write the plan run and entry titles. Those formats belong to
[execute-plan's handoff](../../../plugins/backlog-tools/skills/execute-plan/assets/handoff.md)
and to [import-plan's step numbers](../../../plugins/backlog-tools/skills/import-plan/assets/backlog-import-grammar.md#step-numbers);
this chapter only reads them.

| The title starts with | Session Purpose | Plan tag | Plan State | Shown title |
| --- | --- | --- | --- | --- |
| `📡 X` or `🧠 X` | Agent | none | none | X |
| `ARTIFACT: X` | Artifact | none | none | X |
| `DESIGN: X` | Design | none | none | X |
| `PLAN: +tag — X` or `PLAN: X` | Plan | tag, where written | Draft | X |
| `+PLAN: +tag — X` or `+PLAN: X` | Plan | tag, where written | Imported | X |
| `RESEARCH: X` | Research | none | none | X |
| `HOLD: X` | Hold | none | none | X |
| `+tag:execute-plan [@repo]` | Plan run | tag | none | `execute-plan [@repo]` |
| `tag:n - X` | Entry, step n | tag | none | `n - X` |
| `n - X`, started by a Plan run | Entry, step n | the Plan run's tag | none | `n - X` |
| anything else | Other | none | none | the whole title |

[A scheduled row is **Scheduled** whatever its title says](domain.session-log.invariants.md#invariant-a-scheduled-row-is-scheduled-whatever-its-title-says).
The purposes are ordered as in the table, with Scheduled before Other, and the Purpose grouping and filter
follow that order.

The reading follows these rules:

- Prefixes are uppercase only, so a sentence that opens "Plan: …" stays Other.
- The separator after a plan's tag is an em dash, an en dash, or a hyphen with a space
  on each side.
- A tag is a letter, then letters, digits, `_` or `-`, as a session request's plan tag
  is. A malformed tag leaves a Plan session without one.
- An unnumbered `tag - X` stays Other, because nothing tells it apart from an ordinary
  title.
- execute-plan names an entry's session `n - X`, because the desktop app's sidebar
  already nests it under the `+tag:execute-plan` session that started it. The desktop
  record's `spawnedFrom` names that parent. A numbered `n - X` is an Entry only when its
  parent's title reads as a Plan run, and it takes that run's tag. Under any other
  parent, or none, it stays Other. A `tag:n - X` keeps its own tag whatever its parent.
- [Plan tags match ignoring case and the leading plus](domain.session-log.invariants.md#invariant-plan-tags-match-ignoring-case-and-the-leading-plus).

**[A plan's state is read off all its sessions](domain.invariants.md#invariant-a-plans-state-is-read-off-the-whole-reading).**
A plan run makes a plan Imported because execute-plan only runs imported plans. This
reading uses the `+` in the title, as its writer means it. The
Backlog app's own plans are not asked, because that would make Sessions a customer of
Tasks.

Artifact, Design, Plan, Research and Hold are **standing** purposes: a session with one
is kept until it is archived, and When draws it above the days.

**Agent** is the purpose of a loop session, the one
[`standing-session.md`](../../../plugins/backlog-tools/resources/standing-session.md) titles
with its icon: `📡 SESSION DISPATCHER` or `🧠 BRAIN TENDER`. Here Agent names a purpose. The
[Agent](#agent) enum names the assistant that ran a session, and the two never stand in for each
other. An Agent session sits in the Agents section that leads every grouping
([Session Grouping](domain.md#session-grouping)), and the [Loop Register](domain.md#loop-register) reads its state.

The reading has two limits:

- A row from another machine carries no desktop title, so its hand-written prefix is not
  seen. Such a row reads Other unless its transcript's own title carries the prefix.
- A prefix a delivery surface puts in a session's title reads Other unless it matches
  this grammar.

The reading is pure and worked out once per row. Equality is by all six
parts: the four above, the step and the whole title.

### Delivery Run Catalog

```meta
type: value-object
```

What a reading of one environment's dashboards answers with. It holds every `Delivery
Run` every readable folder holds, and names the dashboards or folders that could
**not** be read. It carries no count of what was left out, because nothing is. A run
is work somebody started on purpose, there are hundreds rather than thousands, and most
attach to rows the list already has. Equality is by both parts.

### Session Catalog

```meta
type: value-object
aliases: [AgentSessionCatalog]
related: [.devbook/domain/sessions/domain.md#session-limit, .devbook/domain/sessions/features.md#say-how-much-was-left-out]
```

What a reading of one environment answers with:

- the `Agent Session` list it will describe;
- the sources it could **not** read, by name;
- how many sessions it discovered before any limit was applied;
- how many of its sessions are open ones older than the newest session the
  [Session Limit](domain.md#session-limit) dropped (`OpenBeyondCap`).

It has several parts because "no sessions" and "could not look" are
different answers. A reader who cannot tell them apart will hunt for a fault
that is not there. The fourth part keeps "the most recent" true: the list is the most
recent sessions plus the older ones still open. Equality is by all four.

### Agent

```meta
type: enum
aliases: [AgentSessionKind, agent, agent_kind]
```

Which assistant ran the session: `claude`, `copilot`.

Agent is a type on the session, not a list per vendor, which would make
"what has been running here" unanswerable without knowing how many vendors
there are.

### Session State

```meta
type: enum
aliases: [AgentSessionState, state]
```

How far along a session is, as far as the evidence goes:

- `running` — the agent is present on the environment and something moved recently.
- `stalled` — still registered as present, but nothing has moved for longer than the
  `Stale Threshold`.
- `waiting` — live, and holding an open [Waiting Question](domain.md#waiting-question): it
  asked the person something and no answer has reached it yet.
- `finished` — over. Only its record is left.

[An open Waiting Question makes a live session
Waiting](domain.session-log.invariants.md#invariant-an-open-waiting-question-makes-a-live-session-waiting).
Local
[ADR 0094 §8](../../architecture/adr/0094-agent-sessions-requests-dispatch-questions-loops-and-limits.md#8-a-question-is-registered-through-ask-and-presence-decides-when-backlog-publishes-it)
made the state derivable: the question relay registers every question a session asks.

Starting and failed are left out: neither
can be derived from what an agent leaves behind, so this context does not claim them.

### Reporting Capability

```meta
type: enum
aliases: [reporting status, capability, enabled, degraded]
```

> **Not built yet:** no code reads a reporting path; [TDR 0024](../../architecture/tdr/0024-the-collections-mcp-reporting-path-is-unbuilt.md) records the debt.

Whether a session can report activity to the optional Collections MCP:

- `enabled` — the capability is configured and reachable enough to accept updates.
- `disabled` — no Collections MCP reporting is configured for this session or environment.
- `degraded` — reporting is configured, but delivery is currently failing or the MCP
  cannot be reached.

This is about the reporting path, not the session's own health. A running
session can have degraded reporting, and a finished session an enabled
path that already delivered its last update.
