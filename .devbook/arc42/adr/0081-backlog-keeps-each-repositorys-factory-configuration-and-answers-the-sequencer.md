# ADR 0081: Backlog keeps each repository's factory configuration and answers the delivery sequencer

```meta
date: 2026-12-23
related: [".devbook/arc42/adr/0038-backlog-queues-session-requests-and-a-manager-session-dispatches-them.md", ".devbook/arc42/adr/0039-notifications-are-an-owned-document-kind-and-push-only-nudges.md", ".devbook/arc42/adr/0041-agent-questions-reach-backlog-by-presence-and-come-back-through-the-hook-or-the-manager.md", ".devbook/arc42/adr/0042-repository-management-owns-pull-request-state.md", ".devbook/arc42/adr/0043-a-surface-can-open-in-its-own-window.md", ".devbook/arc42/adr/0044-devbook-subject-state-lives-in-backlogs-own-store.md", ".devbook/arc42/adr/0051-scheduled-runs-and-loop-sessions-report-to-backlog-over-mcp.md", ".devbook/arc42/adr/0058-agents-and-devices-authenticate-by-grant-and-key-the-owner-by-github-sign-in.md", ".devbook/arc42/adr/0012-backlog-is-an-mcp-server-inside-the-desktop-app.md", ".devbook/arc42/08-crosscutting-concepts.md#feature-enablement", ".devbook/arc42/09-architecture-decisions.md", ".devbook/arc42/adr/0080-an-orchestrator-and-one-project-manager-per-repository-run-the-agents-inside-backlogs-limits.md", ".devbook/design/interaction-guidelines.md#factory-map"]
c4: [backlog.desktop.factory]
c4-touches: [backlog.desktop.mcp, backlog.desktop.sessions, backlog.desktop.repositories, backlog.desktop.sync, backlog.desktop.shell, backlog.cloud.syncService]
```

Each repository commits its **factory configuration** at `.devbook/factory.json`: the lanes a
delivery run follows over delivery's building blocks. Backlog reads and checks it, proposes every
edit as a pull request, and keeps the repository's **autonomy record** with the person's level.
It answers devbook's `delivery.sequencer@1` at the commit a run pinned and holds every gate the
configuration names. The person sees both on the **Factory** tab. Only the person's click in the
desktop app, with Windows Hello, raises a level, and at Dark Backlog's merge queue merges, never
an agent.

## Status

```meta
```

Proposed, 2026-12-04, by the unattended flow-spec run of the `backlog-decision` item of plan
`factory-configuration`. §1's store is built — the Factory context's versioned configuration
per repository, its checker held to devbook's conformance vectors, and its exchange through the
`factoryConfigurations` container (item `configuration-store`). §1's autonomy record and §3's
level change are built (item `autonomy-record`), and the record replicates beside the
configuration as kind `autonomy`. §4's tools and the sequencer behind them are built, with §5's Personal Validation and
`approval` rows and the stand-in at Factory and Dark (item `sequencer-tools`). §2's Factory map is built behind the same flag (item `factory-map`): the map and Grid of the selected repository's lanes, the step, lane and gate panel, New lane and the validity chip, every edit auto-saved; and its Autonomy panel with the level previewed on the map, the Show for target preview, the ship flow band at Dark and the four figures (item `factory-map-panels`); the Needs you strip that item also built is dropped from §2, and removed from the code (PR #2321); and the settings panel collapses to a rail so the map takes the full width (PR #2336). §5's notification
and fact gates and §6's resume request are built (item `run-gates`), §6's ship request
(item `ship-sessions`), and §7's merge queue at Dark (item `merge-queue`) and at Factory with
auto-merge on, inside the open pull requests and failures in a row limits. Not yet built: the reviewer on another provider that stands in at Factory and Dark — none is registered, so Personal Validation waits for the person there, as `reviewer.ifUnavailable: wait` says, and a head pushed in the ship flow waits until its seven days are spent — the work in the lanes, and the surface.

The 2026-12-16 amendment is built, in PR #2617: §1's committed file, its pull-request edits and
the one-time export, §2's map of the file, §3's split of the autonomy record, and §4's narrowed
tools with §5's pause gate, and §7 reads `autoMerge` from the file. The versioned store and the configuration's replication described
above are retired. The store keeps this device's draft, the pending pull request, the export, and the last
file read, which the autonomy policy is read from between reads; it opens the earlier versioned
store read-only, for the export alone. `factoryConfigurations` carries the autonomy record alone.

It answers devbook's sequencer decision, `JSdotNet/devbook:.devbook/arc42/adr/0099-sequencer.md`,
merged in JSdotNet/devbook#445 and amended in JSdotNet/devbook#489. It answers the contract
`plugins/delivery/resources/factory-contract.md` that delivery 1.45.0 shipped (JSdotNet/devbook#490).
Backlog embeds delivery 1.46.0's copy, which changes only descriptions.
It amends local ADR 0038 §1 and §2. A **local** decision; bare ADR numbers are local.

Amended 2026-12-15, proposed, by the `amend-adrs` item of plan `orchestrator-pm-roles`: §5's
stand-in at Personal Validation for work the person queued is the repository's project manager
(local ADR 0080 §3). Built; since 2026-12-20 it answers in the engine's delegated shape. Amended
2026-12-21, proposed: §5 lets a requirement or invariant chapter pass the stand-in's path check. Not
built: plan `proof-of-intent`, item `standin-specs`, builds it.

Amended 2026-12-16, proposed, by the flow-spec run that records `backlog-herdr:sequencer`: §8 adds
the herdr session's provider, which reaches Backlog's tools only while the repository's project
manager is checked in, and the Context reads delivery 1.46.0's binding shapes. Since 2026-12-20 only
starting a run needs that check-in; an operation on a run Backlog holds is relayed whatever the project manager's heartbeat reads. Built, in PR #2613;
this repository binds it and commits `.devbook/factory.json` since 2026-12-20, the version the app
kept: the default lanes, with the Feature lane's Review reading each slice while Implement builds
the next. The 2026-12-16 amendment of §1 and §2 moves the configuration into
`.devbook/factory.json`, as devbook's decision now commits it.

## Context

```meta
```

**The engine now asks for its order.** Devbook's sequencer decision makes the order a run
follows a capability, `delivery.sequencer@1`, of six operations: `get_configuration`,
`start_run`, `next_step`, `complete_step`, `wait_gate` and `decide_gate`. A run with no provider
walks the repository's file itself, and a repository with no file follows the engine's built-in
order. A repository binds its provider as `bindings["delivery.sequencer"]` in `.devbook/config.json`
(`JSdotNet/devbook:plugins/delivery/resources/engine-contract.md`, "The Sequencer"):

| Binding | The runner calls |
| --- | --- |
| `{ "provider": "mcp", "server": "<server>" }` | that MCP server's six tools; Backlog's own binds as `{ "provider": "mcp", "server": "backlog" }` |
| `{ "provider": "<plugin>:<skill>" }` | the skill, once per operation with its name and arguments, reading its answer as the tool's |
| `null` | no provider |
| absent | the one server that lists all six |

A provider that answers `{ unavailable: true, reason }` sends the runner to walk the committed
`.devbook/factory.json` with its local sequencer. Delivery 1.46.0 names no provider. The same
release binds the tracker as `bindings["delivery.tracker"]` `{ "provider": "mcp", "server": "backlog" }`
in place of `backlog`, through devbook's migration `delivery/migrations/002-tracker-mcp-server`. The
decision leaves to Backlog how the file is shown and edited, where each person's level lives, and
how its gates are answered.

**The repository now commits the configuration.** Devbook's decision, amended in
JSdotNet/devbook#489, keeps it in `.devbook/factory.json`, reviewed by pull request and versioned
by git, so a team shares one order. It leaves the level to a provider, per person.

**Autonomy takes a person out of a gate.** At Factory and Dark a reviewer on another provider
plus every merge check answer Personal Validation, and at Dark the ship flow carries a change
to merged. Everything that raises autonomy has to stay the person's own act, as ADR 0058 §6
keeps what is hard to undo.

**A parked run cannot resume on its own.** ADR 0038 §1 lets only a click create a session
request, so a run that parked on a fact gate, or a Dark pull request whose checks went red,
waits for the person to start a session again.

## Decision

```meta
```

| § | Decides |
| --- | --- |
| 1 | Where the configuration and the autonomy record live, how edits reach the repository, what replicates, and what a run pins |
| 2 | The Factory tab and its flag |
| 3 | Who raises and lowers a level, and the ceiling |
| 4 | The scope the sequencer tools need |
| 5 | How each gate kind is answered |
| 6 | The two session starts no click makes (amends ADR 0038) |
| 7 | The merge queue at Dark |
| 8 | How a herdr session reaches the sequencer |

### 1. The repository commits its configuration, and Backlog keeps the autonomy record

```meta
```

| What | Lives in | Changed by |
| --- | --- | --- |
| Lanes, ship flow, and the team's `limits`, `switches`, `reviewer` and `autoMerge` | `.devbook/factory.json`, in the repository | A merged pull request |
| The person's `level` with `levelSetAt`, and the protected paths | The Factory's autonomy record, per repository | The person on the Factory tab (§3) |
| An edit the checker refuses | A local draft in Backlog | The person, until it passes |

**Backlog reads the file and checks it.** The Factory reads `.devbook/factory.json` from the
selected repository's clone, or from its default branch on GitHub when this machine has none. It checks
the file against devbook's `plugins/delivery/resources/factory.schema.json` and reports each refusal
by its code, as delivery's checker `plugins/delivery/tools/factory/check.mjs` does at the version
devbook ships. A repository without the file shows the built-in order, and Backlog seeds nothing.

**An edit is a pull request.** A map or Grid edit that passes the check is written to the file on a
new branch, and Backlog opens a pull request through its GitHub adapters. The map shows that pull
request until it merges or closes. An edit the checker refuses stays a local draft in Backlog,
never committed or replicated. Backlog never writes the file to a branch a run uses.

**The store is a cache and a draft holder.** The Factory's store keeps the file it last read and
the person's drafts, and no longer holds a configuration of record. Git history replaces the
version list and Revert.

**The autonomy record keeps the level.** The file's autonomy is the team's policy, and the record
keeps what is each person's. The record's limits, switches, reviewer and `autoMerge` leave it once
the repository's file holds them, while the protected paths stay until a later change commits
them. The checker refuses a committed `level` as `shape`.

**Every run pins what it started with.** `start_run` records the commit and the file's text at it,
the lane Scope chose, the target branch fixed at Update Base, and the level it applies (§3). The
target is the branch's `gh-merge-base`, which herdr's starters write, else its upstream. A run
that starts with neither reads it once more when an approval comes; a known target never moves. A
later merge, a retargeted entry or a raised level never reaches a run in flight. The one exception
is a lower level, which a running run takes at its next gate, so a run never gains autonomy and
loses it at once.

**Only the autonomy record replicates.** Git carries the configuration. The record copies
ADR 0044 §7 as kind `autonomy` in the `factoryConfigurations` container: partitioned on
`/ownerId`, a deterministic id from the repository alias and the kind, strictly later `updatedAt`
winning whole, a tie refused, and no deletion. The desktop exchanges it through
`/api/sync/factory-configurations` behind the `sync` flag and a paired device, under its own push
watermark, as one version whose text is the record as JSON. A sync service older than the kind
refuses it as invalid, and it waits until the service knows the kind.

A level a pull brings in applies only when it is lower than this desktop's and a person set it
later than this desktop's level was set. A higher one is kept as the other device's and shown,
never applied (§3), and a push carries this desktop's own level alone. So a device that never
raised cannot lower one that did by saving a setting. The rest of the record follows its
`updatedAt`.

**A one-time export moves each stored configuration into its repository.** For each repository
with a stored configuration, Backlog opens a pull request that adds `.devbook/factory.json` from the
stored live version. The file takes the limits, switches, reviewer and `autoMerge`, and the level
stays in the record. A stored `withReview` is rewritten as the contract's "Retired: `withReview`"
says. The person merges it.

### 2. The Factory tab is one page per repository

```meta
```

The Factory registers one `ShellSurface` (ADR 0043 §1), id `factory`, a takeover, behind the
feature flag `factory`, off by default
([Feature Enablement](../08-crosscutting-concepts.md#feature-enablement)). It shows the
repository the shell has selected: the Factory map of the lanes its file holds with the work in
them, an edit's pending pull request, the editor for lanes, steps, gates and autonomy, and the four
figures against their limits. Like any surface it pops out (ADR 0043 §4). A repository with no clone
on this machine is read from its default branch on GitHub and edited through a pull request.

The editor's settings panel collapses, so the map can take the full width: Hide settings panel
folds it to a 2.75rem Show settings panel rail, and selecting a step, lane, gate, ship step or
Grid row, or pressing Autonomy, opens it again — the tab's own first selection when it opens a
repository does not. Each device remembers the choice in the shell's navigation file, expanded
by default, and beside it the Map or Grid view and the map's orientation, Horizontal or Vertical:
[Factory Map](../../design/interaction-guidelines.md#factory-map).

The four figures are tokens moved today, runs under way, blocked runs in a row, and open pull
requests against the file's limits. The map lists no open notifications: a missed scheduled
run or a Personal Validation wait is about a running process, not the configuration the map
edits, so it stays in the notification centre (ADR 0039), and the map keeps the first screen
however many are open.

The flag also gates the sequencer tools: off, the tools leave the endpoint (ADR 0012 §7), a
run finds no provider in Backlog, and it walks its committed `.devbook/factory.json` or follows the
built-in order.

### 3. Only the person raises a level, and the ceiling caps it

```meta
```

- **Raising is a click in the desktop app, with Windows Hello.** The Factory page's level
  control asks for Windows Hello through `IUserConsent.VerifyEveryTimeAsync`, every time, as
  ADR 0058 §6 does for allowing an agent. A cancelled or unavailable prompt raises nothing.
- **Lowering needs no confirmation.** One click, and it takes effect at the next gate of every
  run in flight.
- **Nothing else raises one.** No MCP tool, import, sync pull, phone answer or settings file
  raises a level. `get_configuration` merges the person's level into the file's autonomy, and no
  tool writes the record.
- **The level is never the file's.** It stays per person in the autonomy record. The limits,
  switches, reviewer and `autoMerge` are the file's, and the Autonomy panel edits them as a pull
  request.
- **The ceiling wins.** A run applies the lower of the person's level and the repository's committed
  `policy["autonomy.ceiling"]` in `.devbook/config.json`, read at `start_run` from the clone
  the run works in. Absent means `assisted`. The page shows the ceiling and offers no level above
  it; raising the ceiling is a pull request in that repository.

### 4. The sequencer tools sit behind a scope of the Backlog delivery grant

```meta
```

A new scope, `factory:sequence`, admits `get_configuration`, `next_step`, `complete_step`,
`wait_gate` and `decide_gate`. The Backlog delivery grant holds it; the Manager grant does not.
`get_configuration` takes `repository` and `commit` and answers the file at that commit, with
`configuration: ".devbook/factory.json"`, `version` the commit sha, and `autonomy.level` the
person's level. A commit without the file answers `{ none: true }`, and the run follows the built-in
order. `start_run` keeps its `runs:write` scope and takes `configuration` (the path), `version` (the
commit sha) and `entryId`. `next_step` and `complete_step` keep their shapes, and Backlog's walk
answers each of devbook's walk vectors, `plugins/delivery/resources/factory/walks/*.json`, exactly
as delivery's `sequencer.mjs` does. `get_configuration` declares no `entryId`: the configuration is per repository, and one
a caller sends is an argument the schema does not name, which the tools leave unbound. This adds one row to ADR 0058 §4's table and changes no other scope. `wait_gate`
long-polls inside the MCP call, at most 50 seconds per call as the session-request wait route
holds (ADR 0038 §4), and the runner calls it again until it answers.

### 5. Gates reuse what Backlog already asks and watches

```meta
```

| Gate | Answered by | Maps to the engine |
| --- | --- | --- |
| `personal-validation`, `approval` | The Personal Validation question and its four answers; `personal-validation` alone also a stand-in, below (ADR 0039, [Asking from the contexts](../../domain/notifications/requirements.md#asking-from-the-contexts)) | Approve → `approve`; Approve + follow-up → `approve` with `followUpEntryId`; Revise → `revise` with its text; Reject → `decline` |
| `notification` · `ask` | A waiting question through MCP `ask` (ADR 0041 §1), routed by presence | the reply, as `approve` or `decline` |
| `notification` · `inform` | A notification that holds nothing (ADR 0039) | none: the run continues |
| `pr-checks` | Pull-request state through Repository Management's contract (ADR 0042 §2) | `cleared`, or `parked` at its timeout |
| `dependencies`, `no-impediment`, `in-iteration` | Work's dependencies, impediments and iterations | `cleared`, or `parked` at its timeout |
| `pause` | The person's Pause and Resume on the Factory map | `cleared` once resumed; `decide_gate` with `approve` resumes |

Backlog holds the `pause` gate itself, and the file never names it. While the person has paused a
run, `next_step` answers `{ gate: { id: "pause", kind: "pause" } }`.

The first answer wins, from chat through `decide_gate` (`by: session`) or from any paired
device. The run records who answered — `person`, `session` or `stand-in` — and a fact never
counts as an answer. A fact gate that times out parks the run and asks the person, through the
Personal Validation question, whether to continue. Approve + follow-up still files its entry
as ADR 0038 §1's 2026-10-27 amendment has it; the runner files none.

**For work the person queued, the stand-in is the repository's project manager** (local
ADR 0080 §2–§3). The person's click that queued the plan or the entry is the approval it
stands in under. Where a project manager has checked in, it approves `personal-validation`
for a step of that work only when every check of local ADR 0080 §3 passes, and sends the gate
to the person otherwise. It answers in a fresh context that never saw the build, on the
provider and model the person configures as the record's reviewer.

**Its decision is a delegated answer.** From delivery 1.47.0 the engine takes one at Personal
Validation from an effective Assisted up. `wait_gate` and `decide_gate` answer it
`by: stand-in`, with the judge's `provider` and `model`, and with `delegated`:

| Field | Holds | Example |
| --- | --- | --- |
| `delegated.to` | The stand-in, always `project-manager` | `project-manager` |
| `delegated.queued` | What the person queued | `entry`, or `plan +checkout` |
| `delegated.at` | When they queued it, in ISO 8601 with its offset | `2026-12-20T03:15:02.0000000+01:00` |

- **Backlog's record still says `project-manager`.** The run keeps the queueing with the decision,
  so a later `wait_gate` answers the same after a restart. A decision recorded before the queueing
  was kept answers `by: project-manager` as before, which the engine reads as no answer.
- **No other answer carries `delegated`**: not the person's, the session's or the stand-in's at
  Factory and Dark.
- **The judge is always named.** `decide_gate` takes the provider and model, and fills what is left
  out from the project manager's own session. With either still unknown it refuses the decision
  with `sequencer.judge_unknown`.
- **Every other gate is the person's.** The engine takes no delegated answer at an `approval` gate,
  a `notification` `ask`, or any gate at Manual. Backlog holds none of them for a project manager
  and refuses its decision with `sequencer.gate_is_the_persons`, saying to pass the gate on.
- **Below Factory the engine leaves two checks to Backlog.** The judge is independent of the build:
  a project manager whose session worked on the run may not approve it. A protected path, or a
  devbook change other than a spec, goes to the person. Local ADR 0080 §3 lists both with their codes.

**A spec does not send the gate to the person.** A spec is a requirement or invariant chapter in the
domain folder. The stand-in's own path check keeps every other devbook path for the person, at every
level a stand-in answers:

| The change touches | The gate |
| --- | --- |
| `.devbook/domain/**/requirements*.md` or `.devbook/domain/**/*invariants*.md` | The stand-in's, with the spec's proof (local ADR 0080 §3) |
| Any other path under `.devbook/`, a decision record above all | The person's, while the `devbookChanges` switch is on, as by default |
| A path protected always or by the record | The person's, while the protected-areas switch is on, as by default |

A run on the spec lane is the person's too while the `devbookChanges` switch is on, even when it
touches specs alone: with no code behind it, it has no evidence to show. Below Factory no switch
lifts the last two rows, and a spec-lane run goes to the person because it has no trace.

The runner echoes the answer onto the run's record with a note opening `by: stand-in, delegated`,
which never reads as the person's answer. An approval takes a pull request that targets `main`
out of draft, and the repository's own auto-merge workflow may then merge it (local ADR 0080 §3).

**A gate in `.devbook/config.json` is not one of these.** The engine holds it beside its phase, on a
lane as in the built-in order, and Backlog never sees it. This repository's `create-pr` gate, with
`unattended: proceed`, asks the person in an attended run and lets an unattended one go on. A
session Backlog's dispatcher starts for an entry is unattended: its launcher sets
`BACKLOG_UNATTENDED`, which `run-plan-item` reads. The gate stays out of the lanes: as a lane's
`approval` gate it would hold every queued run for the person.

### 6. A session may start without a click in two cases

```meta
```

This amends ADR 0038 §1 and §2. The app creates a session request itself, with a fixed brief,
in two cases only:

| Case | When | Brief |
| --- | --- | --- |
| Resume | A run parked on a fact gate, and the fact cleared | `/backlog-tools:run-plan-item entry `<id>`:`, the entry request's own brief |
| Ship event | A run at Dark whose pull request's checks failed, conflicts with its base, or got a review comment from someone the repository trusts | built from the repository, the pull request number, its head commit and the event kind alone |

Both are covered by the click that queued the run: the app makes one only for a run that a
session request started and whose entry id the run pinned. No entry text, pull request title,
body, branch name, check log or comment text ever reaches the brief. The request joins the
queue like any other: a paused queue holds it, the person orders and cancels it, and the
dispatcher claims it with the Manager grant. A resumed session's `start_run` reattaches, and
`next_step` continues from the gate.

### 7. At Dark the merge queue merges, and reverts a merge that turns the target red

```meta
```

No agent merges, at any level. At Dark, and at Factory once the repository's file turns `autoMerge` on,
Backlog's **merge queue** merges a pull request whose Personal Validation the stand-in passed,
whose checks are green through ADR 0042's contract, and whose head `pr-merge-ready` scored
`merge-ready` — the head the stand-in and every merge check cleared, read again just before the
merge. It merges one at a time per target branch, only onto a target whose checks are green,
through Repository Management's merge command and so the repository's own merge method, at most
the repository's merges per day.

Below Factory the queue merges nothing. The repository's own auto-merge workflow is not the queue,
reads neither this section's limits nor `autoMerge`, and may merge what a project manager approved
(local ADR 0080 §3).

Its other two limits stop the repository's factory at an effective Factory or Dark; below it the
person, or a project manager inside work they queued, approves every run. A merge only lowers the
count of open pull requests, so that limit is held where a pull request starts: `start_run` refuses while the repository's open and draft pull
requests, together with its runs at an effective Factory or Dark under way — not done, not blocked
— that have not yet opened theirs, are at the limit, or while the pull requests cannot be counted.
A run that stops blocked pauses the repository once its runs pinned at Factory or Dark that ended
since the person last resumed it end in as many failures in a row as the limit — a red
target lifting on its own does not start the count afresh; runs pinned lower
neither count nor break the row. That pause lifts only when the person presses
Resume on the Factory map, which changes no level and so asks no Windows Hello, and a red target
never replaces it: a red target's pause that lands while it holds, or that it lands on, is kept
beneath it and lifts once the target is green, after the person's Resume. A Resume that lifts
nothing says why on the map.

At Factory the ship flow's watch runs only so the queue has a cleared, scored head: a failing
check, a branch behind or in conflict, a trusted comment or a push queues no session there — fixing
them is Dark's — but stops the watch and comes to the person. A merged change that turns `autoMerge` off stops the
next merge as lowering the level does.

After each merge the queue watches the target branch's checks for two hours. When they turn red
it opens a pull request reverting the newest merge into that branch, merges it once its own
checks pass, and pauses the repository. A paused repository starts no run and merges nothing
until its target branch reads green again, and the person is told when it pauses and when it
resumes. Pausing changes no level.

The **spot-check share** of the switches is set aside from the queue's merges: each such merge
asks the person, through a notification question, **Looks right** or **Revert**. Revert opens and
merges a revert pull request the same way, without pausing the repository.

### 8. In herdr, a run reaches the sequencer through `backlog-herdr:sequencer`

```meta
```

A herdr session binds `{ "provider": "backlog-herdr:sequencer" }`. The skill takes each of the six
operations and its arguments, unchanged, to Backlog's own tools of the same name (§4), and returns
Backlog's answer as it stands. Starting a run needs the repository's project manager to steer
(local ADR 0080 §2–§3).

| Case | Answer |
| --- | --- |
| `get_configuration` or `start_run`, and the project manager's heartbeat, `~/.config/herdr-app/backlog/project-manager/checked-in/<owner__name>.json`, ticked within the pace it declares (`heartbeatMinutes`, 30 when absent) plus 10 minutes — the rule `execute-plan`'s `managerOf` applies | Backlog's answer: the operation forwarded to the app's loopback listener (ADR 0012) under the Backlog delivery grant's `factory:sequence` (§4, ADR 0058 §4) |
| `get_configuration` or `start_run`, and no heartbeat that fresh | `{ unavailable: true, reason }` |
| `next_step`, `complete_step`, `wait_gate` or `decide_gate` on a run Backlog already holds, whatever the heartbeat | Backlog's answer, forwarded the same way |
| No Backlog delivery grant, Backlog not answering, or the grant refused | `{ unavailable: true, reason }` |
| The tool itself refuses | the tool's error, never `unavailable` |

While the project manager steers, Backlog holds each Personal Validation from an effective
Assisted up for one of its ticks (local ADR 0080 §3): the project manager approves a step inside work the person queued through `decide_gate`, or
passes it to the person, and the runner's `wait_gate` long-polls for that answer (§4). On
`unavailable` the runner walks `.devbook/factory.json` locally and asks every gate in the session.
A run whose project manager stops mid-run keeps its relay, and Backlog routes its gates to the
person (local ADR 0041). A host without the `backlog-herdr` plugin, such as Claude Desktop, finds no provider behind the
binding and does the same.

The repository is the operation's `repository` argument, else the checkout's `origin` as
`owner/name`. The skill writes nothing and decides nothing: it chooses no step, gate answer or
outcome, and it adds no path beside the delivery gate, because the flow-runner invokes it inside a
flow already past it.

## Consequences

```meta
```

Positive:

- **The team shares one configuration through git**, reviewed like code, and the map stays
  where it is drawn.
- **An unattended run waits on a fact instead of stopping**, and resumes when it clears.
- **Every gate answer has one source.** The question, the waiting question and pull-request
  state the app already has answer the Factory's gates too.

Negative:

- **An edit reaches runs only once merged.** A map edit is a pull request, so every run started
  before the merge follows the committed file.
- **Backlog needs a call that opens a pull request.** Its GitHub adapters open none today, so the
  edit path and the export wait on one.
- **A raised level does not follow the owner to another device.** Each desktop raises its own,
  so a second desktop runs lower until the person raises it there; its Autonomy panel names the
  higher level the other device holds.
- **The merge queue needs the app running.** A Dark repository merges nothing while the desktop
  is closed, and a merge's two-hour watch ends early when it closes; it resumes the watch on
  start.
- **Two sessions may start without a person present.** The trust is that the click which queued
  the run asked for both; a person who did not want them lowers the level or pauses the queue.

Neutral:

- **A new bounded context, Factory.** Its domain chapters follow in its own change.

## Rejected

```meta
```

- **The configuration as a key in `.devbook/config.json`.** It lives in its own file: a key would
  mix the team's lanes into the stack configuration every flow reads, and into its overlays.
- **The configuration kept per owner in Backlog's store and replicated.** Devbook's decision,
  amended in JSdotNet/devbook#489, moved it into the repository, so a team shares one order,
  reviewed and versioned by git.
- **A committed level.** Whoever can merge the file would take the person out of the gate.
- **The drafts and the autonomy record inside Sessions' run store or Work's task store.** They
  have their own lifecycle and the record its own replica, so they are their own context's.
- **A level raised by an MCP tool, an import or a sync pull.** Whoever can write an entry or
  reach a paired device could take the person out of the gate.
- **A Needs you strip of the repository's open notifications on the map.** It repeated the
  notification centre with running work the map does not configure, and a long list pushed the
  map off the first screen.
- **The sequencer tools under `runs:write` or the Manager grant.** `runs:write` would hand the
  order to every surface caller, and the Manager grant is for dispatching alone (ADR 0058 §3).
- **The ship flow merging from the session.** An agent that merges can merge what no one
  validated; the queue merges only what its own checks pass.
- **A resume or ship session started from the pull request's or the entry's text.** Anyone who
  can comment on a pull request or write an entry would choose a session's instructions.
- **A herdr session binding `{ "provider": "mcp", "server": "backlog" }` directly.** It works, but
  Backlog then steers with nobody watching when no project manager runs; the skill falls back to
  the local walk instead, every gate asked in the session.
- **`hc send` into the project manager's terminal.** It types text one way and brings no answer
  back, and a project manager ticks only every 30 minutes.
- **A file mailbox in the project manager's folder.** It is answered only on the project
  manager's tick, too slow for `next_step`.

## History

```meta
```

| Date | Change | Why |
| --- | --- | --- |
| 2026-12-23 | §2: each device also remembers the Factory tab's Map or Grid view and the map's Horizontal or Vertical orientation, as `factoryView` and `factoryMapOrientation` in the shell's navigation file, each written only while off its default, the Map and Horizontal (`ShellFactoryViewPreferences`, `ShellNavigationStore`). The map lines its lanes up by role, a slot per role across every lane (`FactoryMapSlots`); how it reads and moves is [Factory Map](../../design/interaction-guidelines.md#factory-map). No decision changes. | The map gained a vertical orientation and role-aligned lanes on `feat/factory-map-orientation` (PR #2836), and §2 named only the settings panel among what a device remembers. |
| 2026-12-22 | §8: a heartbeat is fresh for the pace the project manager declares plus 10 minutes, where it was 40 minutes for every pace. No decision changes. | A project manager's pace runs from 1 to 1440 minutes (local ADR 0080 §2); at a slower one the sequencer answered unavailable between ticks. |
| 2026-12-21 | §5 amended, proposed, not built: a requirement or invariant chapter in the domain folder no longer sends the stand-in's gate to the person. Every other path under `.devbook/` still does, and a run on the spec lane too while the `devbookChanges` switch is on. | Such a chapter is proof the judge reads with its evidence, not a decision (local ADR 0080 §3). Plan `proof-of-intent`, item `judge-decision`. |
| 2026-12-20 | §8: an operation on a run Backlog already holds is relayed whatever the project manager's heartbeat; only `get_configuration` and `start_run` answer unavailable without one. §1: the target branch is read from the branch's `gh-merge-base`, then its upstream, and read once more at approval when still unknown. | A run whose project manager went quiet answered unavailable mid-run, against the text that it keeps waiting; and herdr's worktrees have no upstream, so every approval was refused for an unknown target. Plan `orchestrator-pm-roles`'s fourth final check. |
| 2026-12-20 | Status: §8 is built, and this repository binds the provider and commits `.devbook/factory.json`. §5 says an approval takes the pull request out of draft, and that a gate in `.devbook/config.json` stays the engine's. §7 says the repository's own auto-merge workflow is not the merge queue, and who approves below Factory. §8 names a host without the plugin. | The person chose auto-merge for what a project manager approved (local ADR 0080 §3), and the `create-pr` gate had to keep working on the lanes. Plan `orchestrator-pm-roles`, item `bind-backlog-sequencer`. |
| 2026-12-20 | §5, proposed and built: a project manager's decision answers `by: stand-in` with `provider`, `model` and `delegated: { to, queued, at }`, and the run keeps the queueing. It decides Personal Validation alone, from an effective Assisted up; an `approval` gate, an `ask` and every gate at Manual are the person's, held for no project manager and refused with `sequencer.gate_is_the_persons`. A decision whose judge stays unknown is refused. | Delivery 1.47.0 takes a delegated answer in that shape and at that gate only, and read `by: project-manager` as no answer, so the run parked. Plan `orchestrator-pm-roles`, item `send-delegated-approval`. |
| 2026-12-17 | §5: a project manager's gate decision names the provider and model that judged it, its own session's by default, and the run records them. | Local ADR 0080 §3 has the approval judged on a configured provider and model, and nothing recorded which one judged it. Plan `orchestrator-pm-roles`'s final check. |
| 2026-12-16 | Status: the amendment of §1 to §5 and §7 is built, in PR #2617. The versioned store and the configuration's replication are retired. The embedded contract is delivery 1.46.0's, whose rules are 1.45.0's. §8 stays not built. No decision changed. | PR #2617 merged, and the Status still called the amendment unbuilt. |
| 2026-12-16 | §1 rewritten and retitled: the repository commits `.devbook/factory.json`; Backlog reads it from the clone or the default branch on GitHub, checks it, and proposes edits as pull requests; a refused edit stays a local draft; the store is a cache and draft holder, and git history replaces versions and Revert. The configuration's replication retires and the autonomy record keeps its own. The file holds limits, switches, reviewer and `autoMerge`; the record keeps the level and the protected paths; a committed level is refused. A one-time export opens a pull request per stored configuration. §2 maps the file and its pending pull request, and with the flag off the runner walks the file. §3 splits the record. §4 narrows `get_configuration` and `start_run` to the commit, and §5 adds the `pause` gate. §7 reads `autoMerge` from the file. Consequences and Rejected follow. Decided, not built. | Devbook's sequencer decision, amended in JSdotNet/devbook#489, commits the configuration in the repository; its contract ships in JSdotNet/devbook#490 (delivery 1.45.0). |
| 2026-12-16 | Proposed, §8 added: a herdr session binds `backlog-herdr:sequencer`, which forwards the six operations to Backlog's tools under the Backlog delivery grant while the repository's project manager has ticked within 40 minutes, with Backlog holding each gate for one tick (local ADR 0080 §3), and answers `{ unavailable: true, reason }` otherwise, so the runner walks `.devbook/factory.json`; it writes and decides nothing. The Context reads delivery 1.46.0's binding shapes in place of the retired `delivery-backlog` proxy, and the tracker's move to `{ "provider": "mcp", "server": "backlog" }`. Devbook's decision now commits the configuration as `.devbook/factory.json`, where §1 and §2 keep it in the Factory's store: left open for a later decision. | Delivery 1.46.0 names no sequencer provider, and herdr has no request-and-answer transport into a session, so a herdr run reaches its project manager through Backlog. |
| 2026-12-15 | Proposed, §5 amended: for work the person queued, the stand-in at Personal Validation is the repository's project manager (local ADR 0080 §3). It answers `personal-validation` and `approval` only when every check of that section passes, in a fresh context on the provider and model the person configures, recorded `by: stand-in` as delegated under the queueing; anything else goes to the person. | Plan `orchestrator-pm-roles`, item `amend-adrs`: the stand-in had no reviewer, and a queued plan parked at every step's gate. |
| 2026-12-08 | §1 and §7 hold in two more cases. A desktop that keeps a lower level a person set after the level of a later record whose settings it takes stamps the combined record past that record, so the service, already holding it, takes the lower rather than refusing a tie; a higher level kept is never stamped on. Lowering here clears the higher level shown as another device's. Only the person's Resume of a failures pause starts the failures in a row afresh; a red target's pause lifting on its own records no resume. | Review of the replication found a lower lost when another desktop's later setting reached the service first, and a red target's lift quietly resetting the failures count. Plan `factory-configuration`'s final gaps. |
| 2026-12-08 | Status names what is not yet built: no reviewer on another provider is registered, so at Factory and Dark Personal Validation waits for the person (`reviewer.ifUnavailable: wait`) and a head pushed in the ship flow is never cleared. ADR 0038's Status and the decision index now read its 2026-12-04 amendment as built. | The final check of plan `factory-configuration` found the Status claiming a stand-in that cannot answer. How Backlog reaches a reviewer on another provider is a question this decision does not settle. |
| 2026-12-08 | §1's autonomy record replicates through the `factoryConfigurations` container and the configuration's loop, behind the same `sync` flag and paired device: kind `autonomy` under `FactoryConfigurationIds.For(alias, "autonomy")`, one version whose text is the record as JSON, so the service's shared rule holds it to the configuration's alias, size and by bounds and reads no further. The settings — limits, switches, reviewer, protected paths, and `autoMerge`, saved by a plain checkbox — follow whole-record last-write-wins on `updatedAt`. The level does not: the record carries `levelSetAt`, when a person's raise or lower last set it — absent on a record saved before, which reads as never set — and a pulled lower level applies only when its `levelSetAt` is later than this desktop's, even from an older record, which is then stamped past every record this desktop holds, of either kind, and past now, so it stands past the push watermark and the lower travels on to a third desktop. The other device's level is the newest level-setting any pulled record carried after this desktop's own, whether or not that record's settings or level are taken; while higher it is shown on the Autonomy panel ("Dark on another device"), never applied or pushed. Runs in flight take a pulled lower at their next gate, as a lower made here. The autonomy records are pushed after the configurations, in batches of their own under their own watermark, so a service older than the kind, which refuses it as invalid, holds them back without stopping the configurations or the pull. | Whole-record last-write-wins alone would let a device that never raised lower one that did by saving a switch, and would carry a raise to another device. Plan `factory-configuration`'s final gaps. |
| 2026-12-08 | §5's `approval` gate is held to its text through `wait_gate`: a run stands at it, `wait_gate` answers `{ pending: true }` until the person answers the Personal Validation question, then Approve and Approve + follow-up read `approve` and Revise `revise` with the person's words, all `by: person`; an answer decided before the run reached the gate leaves it pending; and one call holds on the clock until the answer comes, or gives up after its 50 seconds. No behaviour changed. | The sequencer's approval gate had no test that reached it and answered it through the long poll. Plan `factory-configuration`'s final gaps. |
| 2026-12-08 | §4: `get_configuration` no longer declares the contract's optional `entryId`, which it discarded unread; an `entryId` the delivery-backlog proxy forwards is left unbound, as the tools' argument check leaves any argument the schema does not name to the binder, which ignores it. The sequencer writes' MCP notice no longer says no page shows a sequenced run: none is raised, and the run shows in the Sessions pane and the Factory map's figures, each read on request. | The parameter promised a use it never had, and the notice predated the Factory map. Plan `factory-configuration`'s final gaps. |
| 2026-12-08 | §7's open pull requests and failures in a row limits built, at an effective Factory or Dark only. `start_run` counts the repository's open and draft pull requests through `IPullRequests.ListOpenAsync`, as the map's figure does, and refuses with `sequencer.open_pull_requests` at the limit or when the count cannot be read; a pinned run still reattaches. A run that reports `blocked` through `complete_step` keeps when (`blockedAt`, cleared by any later outcome; `doneAt` marks a run that passed its last step); when the repository's runs that ended since its last resume, newest first, end in `pauseAfterFailures` blocked runs, the repository pauses, the pause recording its cause — one kept on disk before causes reads as a red target's — with a critical alert. `start_run` refuses it with `sequencer.repository_paused`, saying the person resumes it. The merge queue lifts only a red target's pause; the person lifts a failures pause with Resume on the Factory map's pause banner, one click, which records the resume time and sends the resumed alert. A repository already paused keeps its pause. §7 now says where the open pull requests limit is held. | §7 listed both limits, the map showed them as figures, and nothing enforced them. Plan `factory-configuration`'s final gaps. |
| 2026-12-08 | §7's limits hold under concurrency: a red target's pause never replaces a failures pause — the store keeps the failures pause on top and the red target's beneath it, whichever arrived first, so the person's Resume lifts the failures pause and leaves the red target's to lift once green — and every resume lifts a pause only if it still has the cause expected, in one step with that check, so a pause that changed while the target was read or the person clicked is left alone. `start_run` reads the level and the open pull requests before the sequencer's lock, and counts beside them the repository's runs at Factory or Dark under way that have not opened their pull request, so parallel starts cannot all pass the limit. The failures in a row count only runs pinned at Factory or Dark. A Resume that lifts nothing says why on the map. | Review of the limits found a red target's pause downgrading a failures pause, so a green target resumed what only the person may, a Resume racing a new pause, and parallel starts overshooting the open pull requests limit. Plan `factory-configuration`'s final gaps. |
| 2026-12-08 | §7 built at Factory: one predicate, `AutonomyLevels.QueueMerges`, says the queue merges at an effective Dark and at an effective Factory while the record's `autoMerge` is on, read at every look, so switching it off stops the next merge as lowering does. The ship flow watches wherever the queue merges, because the queue merges only the head the watch cleared and `pr-merge-ready` scored; at Factory it queues only the `ready` event, and a failing check, a branch behind or in conflict, a trusted comment or a push stops the watch with the ship flow's notice rather than queuing a session. Auto-merge off, or a level below Factory, stops a running watch without a notice. The Factory map's Merge band at Factory with auto-merge says what still comes back to the person. | §7 named Factory with auto-merge on, and nothing read the switch. Plan `factory-configuration`'s final gaps. |
| 2026-12-07 | Renumbered from 0079 to 0081, with every citation of it. Main took 0079 for named domain rules and 0080 for the orchestrator and project managers while plan `factory-configuration` ran. | Two decisions cannot share a number. |
| 2026-12-07 | §2's settings panel collapses: Hide settings panel folds it to a 2.75rem Show settings panel rail and the map takes the full width; selecting a step, lane, gate, ship step or Grid row, or pressing Autonomy, reopens it, the tab's first selection on opening a repository does not; each device remembers the choice as `factoryPanelCollapsed` in the shell's navigation file, expanded by default, as the Calendar keeps its own (`IFactoryViewPreferences`, PR #2336). | The person asked for the full width for the diagram: the map needs it, and a fixed panel took it. Plan `factory-configuration`. |
| 2026-12-06 | §2's Factory map drops the Needs you strip: open notifications — missed scheduled runs, Personal Validation waits — stay in the notification centre alone. The four figures stay on the map. The strip is removed from the code: the map no longer reads the repository's open notifications (PR #2321). | The strip was about running processes, not the configuration the map edits; it duplicated the notification centre; and with many open notifications it pushed the map off the first screen. Plan `factory-configuration`. |
| 2026-12-04 | Proposed: the Factory context keeps one versioned configuration and an autonomy record per repository, replicated as ADR 0044 §7; the `factory` surface and flag; raising only by click with Windows Hello, under the committed ceiling; `factory:sequence` on the delivery grant; gates mapped onto the question, the waiting question and pull-request state; two click-free session starts (amends ADR 0038); the Dark merge queue with its two-hour watch and revert. | Devbook's sequencer decision named Backlog its first provider (plan `factory-configuration`, item `backlog-decision`). |
| 2026-12-04 | §1's configuration store built: `Backlog.Modules.Factory` and its adapters, a seed stamped at the floor so it never outranks a saved version, a configuration bounded by its escaped size so 40 versions stay inside one Cosmos document. | Plan `factory-configuration`, item `configuration-store`. |
| 2026-12-04 | §1's autonomy record and §3's level change built: a record per repository in the Factory's `factory-autonomy` folder (Assisted, 5 agents, 5 pull requests, 5 merges a day, a pause after 3 failures, every switch on, a 10% spot-check, a reviewer on another provider). Raising goes one level at a time, refused before Windows Hello is asked while a precondition is missing: the ceiling read from `.devbook/config.json` on the default branch on GitHub, and for Factory and Dark a daily budget, required pull request checks, branch protection and a protected path. An unread fact counts as missing. Lowering writes at once. The protected paths live in the record. The record does not replicate yet. | Plan `factory-configuration`, item `autonomy-record`. |
| 2026-12-04 | §4 built behind the `factory` flag, off by default: the five tools under `factory:sequence`, and `start_run`'s `configuration` (the repository's registry alias) and `entryId`. A run pins its version and text, the target branch (the worktree's upstream), and the lower of the record's level and the committed ceiling; its place is kept in the Factory's `factory-runs` folder, so a resumed session reattaches. `complete_step` checks each outcome against its block, picks the lane by Scope's kind (or the kind the run recorded), passes a step whose `when` does not hold, sends a spent budget to the next gate, passes a gate whose `appliesWhen` does not match and records why, and moves the entry to `entry.onStart` once. §5: the question's choice maps as the table says; only an answer given after the run reached the gate counts; the first answer wins. At an effective Factory or Dark the stand-in answers Personal Validation once the devbook-changes and protected-areas switches leave it the change and every merge check of the run passed; no reviewer on another provider is registered yet, so the run waits for the person. The waiting question and the fact gates park the run, and an inform is passed, until their own item. A level lowered since the start applies at the next gate. | Plan `factory-configuration`, item `sequencer-tools`. |
| 2026-12-04 | §7 built at Dark behind the `factory` flag: the ship flow gains a `ready` event that queues `pr-merge-ready` once per cleared head with green checks and nothing else blocking; the Factory's merge queue merges a watched pull request whose head it scored `merge-ready`, read fresh just before the merge, onto a green target only, one at a time per target branch until the last merge's checks there read green, and at most the record's merges a day per repository (5 by default), through `IPullRequests.MergeAsync`. It watches the target's checks for two hours (`IBranchChecks`); red reverts the newest merge into it through GitHub's `revertPullRequest` (`IPullRequestReverts`), merges the revert once green, and pauses the repository — `start_run` refuses with `sequencer.repository_paused` and nothing merges — until the target reads green again, with a critical alert on pause and an informational one on resume. A merge drawn in the spot-check share asks Looks right or Revert as a notification question; Revert opens and merges a revert without a pause. Its place is the `factory-merge-queue` folder. The section said the person resumes a paused repository; the entry asked for it to resume once the target is green, so §7 now says so. Open pull requests and failures in a row are not yet enforced by the queue, nor is Factory with auto-merge on. | Plan `factory-configuration`, item `merge-queue`. |
| 2026-12-04 | §6's ship case built behind the `factory` flag: once a run at an effective Dark reports its pull request opened, the Factory's ship flow watches it for up to 7 days from the state Repository Management already reads (ADR 0042), keeping its place in the `factory-ship` folder apart from the run. A conflict or a branch behind queues `update-pr-branch`, failing checks `fix-pr-checks`, and a review or comment after the last block from a non-bot author GitHub's collaborator permission names write, maintain or admin queues `pr-merge-ready` — one request per event and head, as a `Ship` session request (ADR 0038) only for a run an entry request started, in its clone folder. `next_step` and `complete_step` take the brief's repository, number and head in place of a run id. 3 rounds on checks, 3 on branch updates, 3 on comments (or the configuration's `ship.<event>.budget`), and 7 days in all (`ship.watchDays` may shorten it): one spent, or a block ending `spent`, `needs-person` or `blocked`, stops the flow with an alert notification for the person. A new head with green checks goes through the stand-in's merge checks and reviewer again; anything but an approval stops the flow. | Plan `factory-configuration`, item `ship-sessions`. |
| 2026-12-04 | §2's Factory map built: `Backlog.Modules.Factory.UI` registers the `factory` takeover behind the `factory` flag for the shell's anchor repository — the shared start, Which lane? with each kind's lane, the lanes' steps and gates, a plus between steps that adds a gate (an approval or ask gate whose revise goes back carries a 3-round limit, so the loop stays bounded), Implement and Review together in one box or in turns, the panel's agent, model, effort, limit and applies-when, New lane (a copy of the Bug lane that stays a draft until it takes a kind), a Map or Grid switch and the validity chip with each refusal said where it applies. Every edit saves at once, typing after a pause or on leaving the field; an invalid one is the draft beside the live version. | Plan `factory-configuration`, item `factory-map`. |
| 2026-12-04 | §5's notification and fact gates and §6's resume request built behind the `factory` flag. An `inform` is sent as an alert as the run passes it. An `ask` becomes a waiting question of the run's last session, routed by presence and read back as its hook would — Continue `approve`, Stop `decline`, the person's own words `revise` — or a notification question when the run names no session; `decide_gate` answers it too and withdraws the question. A fact gate reads its fact through Work and Repository Management — `dependencies` every `after:` done or archived, `no-impediment` no open impediment on the entry or its plan, `pr-checks` the open pull request from the worktree's branch with passing checks (none is no pass) and an approving review where asked, `in-iteration` the entry's goal due by the current iteration's last day, an entry no goal holds never held — and answers `cleared`; at its ISO 8601 `timeout` from reaching the gate it answers `parked` and a notification asks Continue anyway or Keep waiting. A fact that cannot be read holds. Every five minutes the app looks at each parked gate again; one whose fact cleared, or whose person chose Continue, is cleared and an entry request with the fixed brief is queued, only when a session request for that entry started a session before. | Plan `factory-configuration`, item `run-gates`. |
| 2026-12-04 | §2's panels built on the Factory map: the Autonomy button and panel — four levels, a picked one previewed on the map (the reviewer and checks at Personal Validation from Factory, the person kept on the spec lane while the devbook-changes switch is on, the scout at the queue and the ship flow at Dark), what each level hands over, §3's preconditions as a checklist, the switches, limits and protected paths saved into the record, Raise with Windows Hello one level at a time and Lower at once. Show for target marks each gate whose target condition skips it, taking `main` or an empty target as the default branch. Below Dark a Merge band says who merges. The Needs you strip lists the repository's open notifications, worked out as the notification centre's scope is, and each opens the centre on itself: the map keeps no inbox and no answer. The four figures read the repository's delivery runs — tokens moved today, runs under way, blocked runs in a row — and its open pull requests against the record's limits; an unread figure shows as unknown. | Plan `factory-configuration`, item `factory-map-panels`. |
