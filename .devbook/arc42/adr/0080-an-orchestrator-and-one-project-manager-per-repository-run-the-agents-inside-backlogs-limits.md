# ADR 0080: An orchestrator and one project manager per repository run the agents, inside Backlog's limits

```meta
date: 2026-12-22
related: [".devbook/arc42/adr/0038-backlog-queues-session-requests-and-a-manager-session-dispatches-them.md", ".devbook/arc42/adr/0041-agent-questions-reach-backlog-by-presence-and-come-back-through-the-hook-or-the-manager.md", ".devbook/arc42/adr/0051-scheduled-runs-and-loop-sessions-report-to-backlog-over-mcp.md", ".devbook/arc42/adr/0058-agents-and-devices-authenticate-by-grant-and-key-the-owner-by-github-sign-in.md", ".devbook/arc42/adr/0075-goals-merge-into-work-and-the-roadmap-draws-them.md", ".devbook/arc42/adr/0081-backlog-keeps-each-repositorys-factory-configuration-and-answers-the-sequencer.md", ".devbook/arc42/01-introduction-and-goals.md", ".devbook/arc42/02-constraints.md", ".devbook/arc42/10-quality-requirements.md", ".devbook/arc42/08-crosscutting-concepts.md#feature-enablement", ".devbook/domain/sessions/context.md#session-requests", ".devbook/domain/notifications/requirements.md#asking-from-the-contexts"]
```

Two kinds of long-running agent run the sessions on this machine, and only the person queues
work, by a click. The **orchestrator** is the dispatcher of ADR 0038: it starts what was queued,
claims what each session needs, routes what crosses repositories and reports across them. Each
repository has one **project manager**: it answers its own sessions' questions first, watches and
steers them, approves Personal Validation, from an effective Assisted up, inside work the person
queued when every check passes, reviews the repository's pull requests, moves merged entries to Done and releases what its finished
sessions used. It plans and queues nothing.
Backlog holds the limits every start is checked against: a daily token budget, a per-item cap, a
repository paused after three failed sessions in a row, and one kill switch. The herdr IDE keeps
its own quotas on how much it picks up — a budget, a cap, sessions and plans at once, and Stop
all — and the stricter of the two holds. Each agent and session runs under the Claude account the
person set for it or its repository, never one picked by remaining limits. Plans reach the IDE
through a plan file it defines.

## Status

```meta
```

Proposed, 2026-12-04, by the flow-spec run `run-mx8gnku7-6vsh0f`, the `adr-orchestration` item of
the `herdr-ide` plan. Amended 2026-12-15, proposed, by the flow-spec run `run-mxote9tz-xlg38h`, the
`amend-adrs` item of the `orchestrator-pm-roles` plan, and since then as [History](#history) lists.
Both runs were unattended, so the record stays *proposed* until a person accepts it.

Every section is built and merged to `main` but §3's amendment of 2026-12-21, whose rows read
*not built*. The skills named below are in the `backlog-herdr` plugin, the herdr mods and the
launcher in `herdr-ide`.

| Section | What is built | Where |
| --- | --- | --- |
| §1 | The `plans` limit, red default branch first, resume after a usage limit, idle flag, budget warning | `orchestrator` skill (#2538) |
| §1 | Claims the worktree, tab and `backlog.worktree` label at a session's start | `orchestrator` skill (#2540) |
| §1 | Works out the room left in code, and counts a resumed plan's children | `orchestrator` skill (#2667, #2714) |
| §1 | Routes the questions a project manager passes up, and reports each tick | `orchestrator` skill |
| §1 | Resumes a usage-limit stop under the account recorded at its start, and never a plan's child | `orchestrator` skill |
| §1 | Labels a plan's child sessions with their worktree | `execute-plan` skill |
| §2 | A grant bound to one repository, and the `project-manager` loop kind | App, `mcpServer.grants.projectManagers` (#2539, #2564) |
| §2 | Steers, follows up blocked sessions, moves merged entries to Done | `project-manager` skill (#2549) |
| §2 | Reviews pull requests with a verdict and a merge order | `project-manager` skill (#2558) |
| §2 | Watches a plan's child sessions, a resumed plan's older ones included | `project-manager` skill (#2562, #2708, #2714) |
| §2 | Releases finished work, except a worktree any Claude still runs in | `project-manager` skill (#2667, #2714) |
| §2 | Releases `execute-plan`'s finished children under the same rules | `project-manager` and `execute-plan` skills |
| §2 | The digest of every kind of record, earlier days included | App, the project manager's card (#2550, #2564, #2708) |
| §3 | Holds questions and gates for one tick; refuses late answers and decisions | App (#2550, #2561, #2708) |
| §3 | Holds the person's Personal Validation question for that tick, and asks it once if undecided | App |
| §3 | Records a delegated approval, tied to the request the run started from | App (#2550, #2561) |
| §3 | Matches a request that names the Claude Desktop session id | App |
| §3 | Knows a herdr run's target branch from the merge base its starter writes | App, `orchestrator` and `execute-plan` skills |
| §3 | Judges a gate in a fresh context | `project-manager` skill (#2558) |
| §3 | Refuses an approval that fails a check Backlog can know itself | App, `decide_gate` (#2667) |
| §3 | Lets a requirement or invariant chapter pass the path check | Not built: plan `proof-of-intent`, item `standin-specs` |
| §3 | Reads the specs the change touched with their proof, and names them in the approval's note | Not built: plan `proof-of-intent`, item `judge-proof` |
| §3 | A plan's entries wait at their gates while a project manager is checked in | `execute-plan` skill (#2560) |
| §4–§6 | Budget, cap, failure pause and kill switch, held on every claim and the wait | App, [Agent Limits](../../domain/sessions/domain.md#agent-limits) |
| §4–§6 | Paused repositories | `backlog-queue` herdr mod |
| §4, §6 | The IDE's `quotas.json`, its Agents tab fields, the spend from transcripts, the top bar's budget meter and Stop all on the IDE's quotas | `backlog-area` and `backlog-topbar` herdr mods, `herdr-ide` 0.62.0 |
| §4, §6 | The orchestrator and project managers merge `quotas.json` into Backlog's limits | `orchestrator` and `project-manager` skills |
| §5 | A session stopped on a usage limit counts neither way | App (#2667) |
| §7 | The accounts, the Account chip, the launcher's two arguments | `herdr-ide` plugin |
| §8 | `execute-plan` writes the plan file | `execute-plan` skill, `assets/write-plan-file.mjs` |
| §8 | The Delivery tab's Plan view and Projects read only the plan file | `backlog-delivery` and `backlog-projects` herdr mods, `plan-file.js`, `herdr-ide` 0.63.0 |

This repository is set up for gate approval since 2026-12-20: it binds `backlog-herdr:sequencer`
and commits `.devbook/factory.json` (ADR 0081 §8). Three limits remain:

- **It needs the `factory` flag on in the app.** It is off by default, and without it Backlog holds
  no gate (ADR 0081 §2).
- **A delegated approval needs delivery 1.47.0 on the machine that runs the session.** With an older
  delivery plugin the run parks below Factory.
- **Nothing has run live from end to end.** Unit, component and script tests are the only proof. The
  live run is an open entry of the `orchestrator-pm-roles` plan (`live-orchestration-check`).

A **local** decision. Every bare ADR number below means the local one. It amends ADR 0038 §4 and
ADR 0041 §1, as [Amends](#amends) names them; the rest of both records stands. Autonomy levels per
repository (Manual, Assisted, Factory, Dark) are ADR 0081's. §3's approval inside work the person
queued is ADR 0081 §5's stand-in for that work; choosing work from the vision is a later scout's,
at Dark, in a record of its own.

## Context

```meta
```

**One dispatcher starts what a click asked for.** ADR 0038's dispatcher turns each queued request
into a session and hands answers back. Deciding what to work on next is the person's, one click
per entry or plan, and an agent that chose from the goals would pick work nobody asked for.

**A session's questions and gates all reach the person.** ADR 0041 routes every waiting question
by presence. Many of them are settled by the plan or the repository's own chapters, and a person
away from the desk answers them late. An unattended step parks at Personal Validation even when
every check passed, so the plan's next step waits on the person too.

**Nobody watches a running session, or what finished work leaves behind.** The dispatcher sees a
session running or ended, not stuck. Open pull requests fall behind each merge, and the worktrees,
tabs, containers and volumes of merged work stay on the machine.

**Unattended work spends without a ceiling.** The dispatcher's limits are machine load and the
plan's usage percentage (ADR 0051). Nothing stops a day's spend, one entry that keeps failing, or
a repository whose sessions all fail the same way.

**Stopping everything takes several moves.** Pausing the queue (ADR 0038 §4) stops claims but not
the loops that steer, answer and deliver.

**The herdr IDE is to leave this repository.** Its top bar reads and sets Backlog's limits
(`get_agent_limits`, `set_kill_switch`), and its Plan view and Projects read a plan from
`get_plan_items`. So the IDE cannot limit what it picks up by itself, and cannot show a plan that
does not come from Backlog.

**The goal already lives in two places.** Backlog holds goals (ADR 0075), and every repository's
devbook holds its goals, constraints and quality requirements in arc42 chapters 1, 2 and 10. A
third, generated "vision file" would drift from both.

## Decision

```meta
```

```mermaid
flowchart LR
  Person([Person])
  Backlog[(Backlog: goals, queue,<br/>budget, pauses, kill switch)]
  Quotas[(herdr IDE: quotas.json)]
  Orch[Orchestrator<br/>dispatcher]
  PMA[Project manager<br/>repository A]
  PMB[Project manager<br/>repository B]
  SA[Sessions in A]
  SB[Sessions in B]
  Person -- queue request --> Backlog
  Person -- set quotas, Stop all --> Quotas
  Orch -- claim, check limits --> Backlog
  Orch -- check quotas --> Quotas
  PMA -- check quotas --> Quotas
  Orch -- start, claim, resume --> SA
  Orch -- start, claim, resume --> SB
  PMA -- steer, answer, approve gate, release --> SA
  PMB -- steer, answer, approve gate, release --> SB
  SA -- question, gate --> PMA
  SB -- question, gate --> PMB
  PMA -- verdict, merge order, digest --> Backlog
  PMA -- crosses projects --> Orch
  PMA -- otherwise --> Backlog
  Backlog -- notification --> Person
```

### 1. The orchestrator is the dispatcher, and also routes and reports across projects

```meta
```

There is one orchestrator per machine. It is ADR 0038's dispatcher, unchanged: it waits on the
route, claims, starts through the session-host port, delivers accepted answers and mends red bot
pull requests. It adds three duties:

- **Routing.** It takes the requests and questions that cross repositories: a budget or cap
  reached, capacity held, a paused repository, and a plan that spans repositories (ADR 0038 §7).
  It answers what the limits of §4–§6 settle and sends the rest to the person.
- **Housekeeping.** Each tick:
  - **A red default branch comes first.** While a repository's default branch has failing checks,
    it starts none of that repository's requests and starts the branch's fixer before anything
    else, on a fixed brief built from the repository, the branch and its head commit alone, as
    ADR 0038 §6 builds a fixer's.
  - **A session stopped on a usage limit resumes** once that limit resets, in its own worktree and
    tab, through the launcher's resume command, under the account recorded at its start (§7). It
    resumes no session that ended any other way, and no plan's child session: a child shares its
    plan session's account and stops with it, and the plan session's own Resume reaches each live
    child. Relaunching a child in a new tab would detach it from the plan's wait.
  - **A long-idle session is flagged** where no project manager has checked in for its repository,
    ticking within the pace it declares plus 10 minutes: one with no transcript activity for 30
    minutes reaches the person as a notification, once per idle spell, recorded only once it was
    sent. Where one has, watching progress is the project manager's (§2).
  - **A session's resources are claimed at its start.** It creates the session's worktree and
    tab and hands the session its worktree, so every container the session starts — Aspire
    `--isolated` runs and its devcontainer included — carries the label
    `backlog.worktree=<path>`. Volumes and networks carry no label: §2 releases them with
    their containers and by name. `execute-plan` hands each child session its worktree the same
    way. The orchestrator releases nothing: that is the repository's project manager's (§2).
- **Reporting.** It reports across projects: what started, what was held and why, what failed and
  what paused, read from Backlog. It warns early when the day's spend rate would reach the daily
  budget (§4) before the day ends.

The room a start may take is worked out once, in the orchestrator's host adapter: `sessions`
(§4) less the working sessions, the working fixers and the plans' working child sessions, none
while Backlog answers no room. A dispatch, a red branch's fixer, a resume and a mend each read
it themselves, and a mend starts at most two fixers a tick within it.

It still never writes a brief, an entry or an answer to a session's question of its own making
(ADR 0038 §1, ADR 0041 §3), and it stops no running session. It is the only agent that starts a session
from a request.

### 2. Each repository has one project manager

```meta
```

A project manager is a long-running agent for one repository, a skill under `/loop` the person
starts, at most one per repository on this machine. It plans nothing and queues nothing: only the
person queues, by a click, and it starts no session. Each tick it:

1. **Checks in** with its repository under a loop kind of its own (ADR 0051), so Backlog shows a
   stalled project manager and §3 knows one is running. The answer carries the kill switch and
   the repository's pause (§5–§6); it reads the IDE's quotas beside it (§4).
2. **Answers** its sessions' questions first (§3). It reads Backlog's goals and the repository's
   arc42 chapters 1, 2 and 10, beside the entry and its plan, only to answer them; there is no
   separate vision file.
3. **Approves Personal Validation** of a step inside work the person queued, from an effective
   Assisted up, when every check of §3 passes, and sends every other gate to the person.
4. **Watches** its own sessions' progress, fixers included. A session with no transcript activity
   for 30 minutes counts as stalled; the person can set another span.
5. **Steers** a stuck or stalled session with a message it sends with `hc send`, to its own
   repository's sessions only: a nudge, a fact from the entry or the plan, or a review finding to
   look at. A steer never answers a gate, never stops a session and never changes its brief.
6. **Follows up** a session that ended blocked: it reads why and proposes to the person a retry, a
   split or a drop. The person decides.
7. **Reviews** its repository's open pull requests at each new head commit: the fit to the entry,
   the readiness — checks, behind its base, conflicts, open threads — and the overlap with the
   files other pull requests touch. It records a verdict note in Backlog against the entry and
   proposes a merge order. A verdict only advises: it approves, marks ready, merges and posts to
   GitHub nothing.
8. **Moves** its repository's entries whose pull request merged to Done.
9. **Releases** what its repository's finished sessions used, the orchestrator's sessions and
   `execute-plan`'s child sessions alike, once a session's pull request merged
   or closed and its tab ended: the worktree, freeing its disk, and the tab. It also removes the
   Docker containers labelled with that worktree and their anonymous volumes — `docker compose
   down -v` where every container of the compose project carries the label, `docker rm -v` one
   by one otherwise. Then it removes the labelled volumes and networks, the worktree's Aspire
   network by name once no container uses it, and the devcontainer when it carries the label.
   An unlabelled container whose compose or devcontainer folder lies inside the worktree is
   warned about, never removed. It reads the kill switch and the limits by a check-in of its own
   when it releases, and releases nothing while the switch or the IDE's Stop all is on (§6) or the
   limits cannot be read. It never
   touches a resumed session until the orchestrator has recorded its new terminal. It keeps what
   it released in its own state and only reads the records the orchestrator and `execute-plan`
   keep. It skips a worktree with
   uncommitted changes and says so, releases nothing of another repository's, and never runs
   `docker system prune`. Where no project manager has checked in for a repository, nothing of
   it is released: the worktree, its disk, its tab and its labelled resources stay until one
   runs.
10. **Records** each answer, steer and gate decision, with the line of the entry, plan or chapter
   that settled it, in a digest the person reads.

No spot-check samples its answers or approvals: the digest is their record.

It holds a grant of its own, bound to its repository (ADR 0058 §3), that reaches the tools
[ADR 0058 §4](0058-agents-and-devices-authenticate-by-grant-and-key-the-owner-by-github-sign-in.md#4-scopes-decide-who-may-call-a-tool-that-is-switched-on)
lists, and nothing of another repository's. It holds no `start_session`. Releasing needs no grant: it runs on this machine through `git worktree remove`,
herdr's tab close and the Docker CLI, for its own repository's worktrees alone.

### 3. A question or a gate goes to the project manager first

```meta
```

| The question or gate | Who answers |
| --- | --- |
| A question the plan, the entry or the repository's chapters settle | The project manager |
| A question that crosses projects: budget, a cap, capacity, a paused repository | The orchestrator |
| Personal Validation of a step inside work the person queued, from an effective Assisted up, every check below passing | The project manager, recorded as delegated |
| Anything else: an `approval` gate or a notification `ask`, any gate at Manual, a gate a check fails, every fixer's gate, the merge of a pull request no project manager approved, a decision record or other devbook path that is no spec, a protected path, an unchaptered criterion, a change of scope or budget | The person, as a notification |

While a project manager has checked in for the repository, Backlog holds a session's waiting
question and each Personal Validation it reaches for one of the project manager's ticks before
routing them by presence as ADR 0041 §1 has it. An `approval` gate, an `ask` and every gate at
Manual go to the person at once: the delivery engine takes no delegated answer there
(ADR 0081 §5), so a project manager's decision on one is refused. An answer returns the way ADR 0041 §3 returns any accepted answer,
recorded as the project manager's. Once the hold ends the question or gate is the person's: a
project manager's answer or decision after it is refused, saying to pass it on. With no project
manager checked in, ADR 0041 applies unchanged and every gate is the person's.

The person's notification asking to approve or revise a held Personal Validation waits with the
gate. Backlog sends it once when the hold ends undecided, and never when the project manager
decided the gate.

**Queueing is the approval.** The person's click that queues a plan or a single entry approves
that work: its entries, their acceptance criteria and its budget. Inside that approval the
project manager approves a step's Personal Validation, from an effective Assisted up, only when
every check passes:

- the change stays inside the entry's scope and its acceptance criteria;
- its evidence is present: tests, QA captures, and its review findings closed;
- every spec it touched is proved, and its Scope recorded no unchaptered criterion, as below;
- its checks are green;
- it touches no protected path, and nothing under `.devbook/` but its specs;
- its spend is within the daily budget and the item's cap, Backlog's and the IDE's (§4).

**A spec is proof, not a decision.** A spec here is a requirement or invariant chapter in the
domain folder. A change may add, edit or remove one while it is built, and that alone no longer sends
the gate to the person.
Every other path under `.devbook/` still does, a decision record above all.

The run's trace marks each spec the change touched: added, changed, or with a changed test. The
approval reads those marks:

| The run's trace or Scope | The gate |
| --- | --- |
| Every marked spec reads `passed`, with no flag of severity `error` | The judge reads each spec against the change and its evidence, and decides |
| A marked spec has another result, or a flag of severity `error` | Goes to the person, naming the spec |
| No spec is marked | This check passes; the others still hold |
| The run has no trace of its own | Goes to the person, unless Build & Test and Spec Check were both skipped for a recorded reason |
| Scope recorded an unchaptered criterion: one that no requirement or invariant states | Goes to the person, who alone may accept it |

- **The evidence is the run's own**: the trace its Spec Check reported, for its own branch. The
  approval never waits for the nightly run and never reads that run's trace.
- **A removed spec owes no proof.** The trace lists it apart, and the judge sees that it went.
- **The approval's note names each spec** the change added, changed or removed, with its result and
  a link to its evidence; a removed one is only named as removed. The digest keeps that note, so the person sees every adjusted spec even
  when the change merged without them.

The proof is a condition of the approval, not of Done: an entry still moves to Done when its pull
request merges where work lands (§2).

The approval is recorded as delegated, naming the project manager and the queueing it rests on:
the request the run was started from — the one whose session runs it, or for a plan's entry the
plan request whose session still runs the plan, queued before the run started. A request matches
whether it names that session by its Claude Desktop id or its transcript id. An older request
for the same entry approves no later run of it. A
check that fails sends the gate to the person with the reason, and the session waits. Every
fixer's gate, a decision record, a protected path, an unchaptered criterion, and a change of scope or
budget go to the person whatever the checks say. Each approval runs in a fresh context that never saw the
build, on a provider and model the person configures (ADR 0081 §5).

**An approved pull request may merge without the person.** Once a project manager approves a run's
Personal Validation, that run takes a pull request that targets `main` out of draft. This repository's
`.github/workflows/auto-merge.yml` merges every pull request that is not a draft once its required
checks pass, so it may then merge this one. The workflow merges into `main`, never an agent.

**Such a change reaches `main` unseen by a person.** Only the checks above, the fresh-context
judge and the required checks stand before it. The digest names it afterwards, with each spec it
adjusted. A commit pushed after the approval, such as a branch update or a check fix, has only the
required checks before it.

Every other merge into `main` stays the person's:

- a pull request no project manager approved, including one whose approval Backlog refused;
- a stacked pull request whose base moved to `main` after its approval, because the approval judged
  another head commit;
- a plan's closing pull request from its `plan/` branch.

Backlog holds the checks it can know itself. It refuses a project manager's `approve` through
`decide_gate`, saying to pass the gate on, with one of these codes:

| Code | When |
| --- | --- |
| `sequencer.judge_not_independent` | The project manager's own session worked on the run |
| `sequencer.checks_not_green` | The run's merge checks or its pull request's checks are not green |
| `sequencer.protected_path` | The change touches a protected path |
| `sequencer.decision_record` | The change touches a decision record, or any other path under `.devbook/` but a requirement or invariant chapter |
| `sequencer.limit_reached` | The day's budget or the entry's cap is spent |
| `sequencer.unread_fact` | One of these facts cannot be read, the sessions that worked on the run included |

A herdr run's target branch, which the checks read, is the merge base its starter writes on the
branch (`gh-merge-base`), else its upstream (ADR 0081 §1).

If the pull request's checks are still running, or no pull request is open yet, the approval is
refused with `sequencer.checks_pending`. The project manager tries again on its next tick, within
its hold. Backlog refuses only an approval, never a revise or a decline. The scope, the
evidence with its specs' proof, the unchaptered criteria and the repository's own `protected` globs
stay the project manager's to judge. So does that its judge started in a fresh context: Backlog sees
only which session decided. `decide_gate` records the provider and model that judged the gate, and refuses any decision that leaves them
unknown (ADR 0081 §5).

### 4. Backlog and the herdr IDE each hold a budget and a cap, and the stricter holds

```meta
```

The person sets Backlog's in Backlog, and the IDE's quotas in herdr. The orchestrator checks both
before **every** start: a request, a fixer, a plan's hand-off, a resume.

- **Daily budget.** Once the tokens the day's sessions spent reach it, no session starts until
  the next day or until the person raises it. Both count a UTC day.
- **Per-item cap.** Once the sessions of one entry spent its cap, that entry gets no further
  session, and the question of what to do goes to the person.

A reached limit holds starts. It stops no running session. Backlog reads the spend from the usage
it already records (ADR 0051) and answers the room left in the check-in answer.

How many run at once is the orchestrator's policy, two limits the person passes it when starting
it, and the IDE's quotas of the same names:

- **`sessions`**, 10 by default: the sessions running at once, fixers included. A plan's child
  sessions, which its plan session starts itself, count toward it, so the orchestrator starts
  nothing while they fill it.
- **`plans`**, 2 by default: the plan sessions running at once. A plan request waits while it is
  reached, and an entry request may still start.

**The herdr IDE's quotas.** They limit how much the IDE picks up from Backlog's queue. The person
sets them in the Agents tab of the herdr Backlog settings (§7), and the IDE keeps them in
`<herdr app home>/backlog/quotas.json`:

```json
{
  "version": 1,
  "dailyTokens": 2000000,
  "itemCapTokens": 400000,
  "sessions": 6,
  "plans": 1,
  "stopAll": false
}
```

| Field | Means | Absent or `null` |
| --- | --- | --- |
| `version` | The shape, `1`; a reader refuses a higher one | The file is unreadable |
| `dailyTokens` | The IDE's daily budget, in uncached tokens | No IDE budget |
| `itemCapTokens` | The IDE's per-entry cap, in uncached tokens | No IDE cap |
| `sessions`, `plans` | The IDE's sessions and plan sessions at once | The orchestrator's own limit |
| `stopAll` | The IDE's Stop all (§6) | Off |

The IDE counts the spend itself, from the transcripts of the sessions it started — those labelled
`backlog.entry`, `backlog.agent` or `backlog.request` — as the uncached tokens Backlog counts, over the UTC day. An
entry's spend is the sum over the sessions labelled with its id.

The orchestrator and every project manager merge the file into Backlog's limits, and the stricter
value wins: the smaller budget, cap, `sessions` and `plans`, either budget or cap reached, either
switch on. So Backlog's own budget, cap and kill switch keep holding, set from the app or the
phone. A missing file limits nothing more than Backlog does. An unreadable file, a `version` the
reader does not know, or a field of the wrong type is read as absent, and the orchestrator reports
it each tick until it reads again; a file that sets some fields limits by those alone. Backlog's
`decide_gate` refuses an approval on its own limits only (§3); the project manager passes a gate
on itself when the IDE's budget or cap is spent.

The IDE's top bar shows and sets the IDE's quotas and Stop all, not Backlog's
(`get_agent_limits`, `set_kill_switch`).

### 5. A repository pauses after three failed sessions in a row

```meta
```

Backlog counts, per repository, the dispatched sessions that failed in a row: a session whose run
finished `blocked`, or that ended without finishing its run, unless it stopped on a usage limit.
§1 resumes such a session, and it counts neither way. A session that lands its work, its
run `done` or `parked` at a gate, resets the count; one the person cancelled counts neither way. At three, the repository pauses: the orchestrator starts none of its
requests until the person resumes it. No agent resumes a
repository. The pause shows on the repository's requests in the queue.

The pause stays Backlog's, with the queue and the dispatch pause (ADR 0038 §4): the IDE's quotas
pause no repository.

### 6. Backlog's kill switch and the IDE's Stop all each stop every orchestrating agent

```meta
```

The kill switch is one Backlog flag; Stop all is the IDE's `stopAll` (§4). While either is on,
the orchestrator and every project manager stop at their next check-in: they start, resume, steer,
deliver, answer and approve nothing. Running sessions finish their current turn and then wait,
because nothing sends them another message. Only the person sets or clears them: the kill switch
in the app or on the phone, Stop all on the IDE's top bar. Either is stronger than pausing the
queue, which stops claims alone.

### 7. Each start runs under the Claude account set for it

```meta
```

An **account** is a Claude config folder — the `CLAUDE_CONFIG_DIR` Claude Code reads its login,
settings, plugins and transcripts from — with an id, a name and a provider, `claude` being the
only one a launcher exists for. The person keeps them in the Agents tab of the herdr Backlog
settings, stored in `<herdr app home>/backlog/agent-settings.json` beside the launch profiles.
**Default** is `~/.claude` and is not added: with no account added, every start launches as
before.

The person assigns an account to each long-running agent, to the long-running agents' profile,
to each repository, and to the entry sessions' profile. Every start runs under the first that is
set:

| Start | Runs under |
| --- | --- |
| A long-running agent | its own account; the long-running agents' account; Default |
| A project manager | its repository's account; the long-running agents' account; Default |
| A dispatched session or fixer (orchestrator) | the account of its clone's `origin` repository; the entry sessions' account; Default |
| A plan entry (`execute-plan`) | the plan repository's account; the account the plan session runs under; the entry sessions' account; Default |
| New session | the account picked on its Account chip, shown once an account exists, preset to the chosen repository's; else as a dispatched session |

So a repository's project manager and its sessions share one account. The orchestrator and
`execute-plan` report the account a start ran under and why; the project manager chooses none.
An account removed falls back down its row.

herdr passes a tab no environment, so the account travels as an argument of `start-claude.ps1`:
`--config-dir <folder>` sets `CLAUDE_CONFIG_DIR` for Claude, and `--default-account` clears an
inherited one when Default is chosen on purpose while accounts exist. The launcher takes both out
of Claude's arguments, keeps them in the resume command so a restored terminal returns under the
same account, and refuses a folder that does not exist rather than start under `~/.claude`.

Setting up an account's folder is the person's: a login, the plugins every start loads, the
`backlog` MCP server, and the telemetry settings of ADR 0024 so its spend counts against §4's
budget. The Agents tab warns about a folder with no login or no `herdr-ide` plugin and copies
nothing into it.

### 8. A plan reaches the herdr IDE as a plan file

```meta
```

```mermaid
flowchart LR
  Backlog[(Backlog:<br/>get_plan_items)]
  GitHub[(GitHub issues<br/>with a status, later)]
  EP[execute-plan<br/>backlog-herdr]
  File[[backlog/plans/tag.json<br/>in herdr's app home]]
  Delivery[Delivery tab: Plan view]
  Projects[Projects]
  EP -- reads --> Backlog
  EP -- writes --> File
  GitHub -. a later source writes .-> File
  File -- reads --> Delivery
  File -- reads --> Projects
```

The IDE defines the plan file, one per plan, at `<herdr app home>/backlog/plans/<tag>.json`:

```json
{
  "version": 1,
  "source": "backlog",
  "tag": "herdr-sources",
  "title": "The herdr IDE reads its own sources",
  "writtenAt": "2026-12-22T09:00:00Z",
  "entries": [
    { "id": "…", "title": "…", "type": "prompt", "status": "in-progress", "effort": 3, "after": ["…"], "repo": "JSdotNet/Backlog" }
  ]
}
```

`source` names the writer, `after` the entry ids an entry waits on, `effort` its story points and
`repo` its repository as `owner/name`. A writer replaces the whole file at once.

- **Backlog's `execute-plan`** (`backlog-herdr`) writes it each time it reads `get_plan_items`, so
  the file is as fresh as the plan session's own view.
- **The Delivery tab's Plan view and Projects** read only the file. Between two writes a merged
  pull request and the entry's run file still mark it done or under way. With no file, or one they
  cannot read, they show the plan as unknown and say so.
- **Another source** — GitHub issues with a status — may write the same file later.
- **Claude Desktop's `execute-plan`** (`backlog-desktop`) does not write it: its plans do not run
  in herdr.

The Queue tab's progress of a plan not yet started keeps reading `get_plan_items`: the queue is
Backlog's (§5).

The file belongs in this record because `execute-plan` is one of the skills it governs (§1–§3),
and no other record says how the IDE learns a plan.

## Amends

```meta
```

This record amends, without rewriting them:

- **ADR 0038 §4, the dispatcher's limits.** How many sessions and plans run at once stays the
  skill's policy (§4); the daily budget, the per-item cap, a repository's failure pause and the
  kill switch are Backlog's and bind every dispatcher. The herdr IDE's quotas bind its
  orchestrator beside them, the stricter holding.
- **ADR 0041 §1, the first route.** While a project manager has checked in for the session's
  repository, a waiting question reaches it for one of its ticks before presence routing (§3).

It no longer amends ADR 0038 §1: a project manager queues no request, so only a click creates one,
beside the requests ADR 0081 §6 lets the app create.

## Consequences

```meta
```

Positive:

- **The person decides what runs.** Nothing starts that a click did not queue, beside ADR 0038
  §6's fixers and ADR 0081 §6's two cases, and the brief stays fixed.
- **Fewer questions and gates reach the person.** What the plan settles is answered at once, by an
  agent that knows the repository, and a queued plan passes a step's Personal Validation when every
  check holds instead of parking at it.
- **A stuck session is noticed**, by the project manager that knows what it should be doing, or by
  the orchestrator where none runs.
- **The person validates in a known order.** Each pull request carries a verdict note, and the
  project manager proposes the order to merge them in.
- **Spend has a ceiling** per day and per entry, and a failing repository stops itself.
- **Finished work leaves nothing running**: its worktree, tab, containers and volumes go with it.
- **One switch stops all of it**, without cutting a session off mid-turn.
- **The herdr IDE limits its own pickup** without Backlog's limit tools, and Backlog's limits,
  the phone's kill switch included, still hold over it.
- **A plan reaches the IDE from any source** that writes the plan file, and the IDE reads no plan
  tool of Backlog's.

Negative:

- **A wrong approval reaches `main` with no person having looked.** The checks bound it and the
  digest names the line that settled it, but no one re-checks it before auto-merge lands it and the
  next step builds on it. Undoing it is a revert.
- **A spec can change with no person having agreed to it first.** The person reads it afterwards in the
  digest, beside its proof, and undoing it is a revert.
- **A project manager's message is its own text.** Unlike a delivery, a steering message is not
  built from a stored question and answer; the grant limits it to its own repository's sessions.
- **A wrong answer from a project manager costs a session.** It is visible in the run and the
  digest.
- **Thirty minutes is a guess.** A long build or test run reads as stalled and draws a nudge; the
  person sets another span.
- **A plan can fill the sessions.** Its child sessions count toward `sessions`, so a wide plan
  holds back single entries until its children finish.
- **The project manager waits on the person more often than it acts alone.** Every fixer's gate, a
  decision record, a protected path and an unchaptered criterion still go to the person, so a plan of
  decision records parks as before.
- **A paused repository waits on the person**, however long that takes.
- **Three is fixed.** A flaky repository may pause on noise; a setting can come later.
- **A second account is set up by hand.** A folder missing the telemetry settings reports no
  spend, so its sessions slip past the daily budget; the Agents tab checks the login and the
  plugin, not the telemetry.
- **An account at its limit still gets starts.** Nothing moves work to an account with room; the
  person reassigns.
- **Two budgets, counted two ways.** The IDE counts only the sessions it started, from their
  transcripts; Backlog counts the usage it records. The two meters differ, and the top bar shows
  only the IDE's.
- **A plan shown in the IDE is as old as its last write.** A plan no `execute-plan` in herdr runs,
  Claude Desktop's included, shows as unknown.

## Rejected

```meta
```

- **A separate, generated vision file.** It would drift from Backlog's goals and from chapters 1,
  2 and 10, which already say the same.
- **The orchestrator answers every question.** It knows no repository well, and one agent would
  serve every project's questions in turn.
- **A project manager starts its own sessions.** Two agents would start sessions, and the budget
  check would need to run in both.
- **A project manager queues from goals and chapters.** It would start work nobody asked for.
  Choosing work from the vision is a scout's, at Dark, in a later record; until then only the
  person's click queues.
- **A project manager answers every gate.** A decision record, a protected path and a
  change of scope or budget were never in what queueing the work approved.
- **Every spec change waits for the person.** Specs may be adjusted while a change is built, so most
  steps would park; the spec and its proof reach the judge, then the digest.
- **The approval waits for the nightly run's evidence.** Each step would wait up to a day, and that run
  reads `main`, not the step's branch.
- **An approved pull request stays in draft until the person merges it.** The person declined it on
  2026-12-20: every queued step would still wait on them.
- **A project manager stops a session or changes its brief.** A steer would then decide what the
  person queued; a message leaves the session its brief and its gate.
- **A spot-check of the project manager's approvals.** Each approval rests on checks the digest
  records with the line that settled it; a sampled re-check asks the person again for work their
  queueing approved.
- **The orchestrator releases a finished session's resources.** It knows no repository's review,
  so it cannot tell finished work from work set aside; the repository's project manager, which
  closes merged entries, can, and one repository's release then never touches another's.
- **The orchestrator watches progress.** It knows no repository's plan, so it cannot tell stuck
  from slow; it flags only an idle session where no project manager runs.
- **`docker system prune` after merged work.** It removes every unused container, volume and
  network on the machine, other worktrees' and the person's own.
- **The kill switch stops running sessions at once.** A session cut mid-turn leaves a half-written
  worktree; finishing the turn leaves it consistent.
- **Resuming a paused repository on a timer.** It would retry the same failure without anyone
  looking.
- **Autonomy levels in this record.** They are ADR 0081's; §3's approval is ADR 0081 §5's
  stand-in for the work the person queued.
- **Choosing an account by its remaining limits.** A start's account would change from tick to
  tick, splitting a repository's sessions and transcripts across folders; a fixed setting the
  person changes is predictable.
- **Copying the login, plugins and settings into a new account's folder.** It would write into a
  folder Claude Code owns; the tab warns instead.
- **The IDE's quotas replace Backlog's limits.** The phone's kill switch and the app's budget would
  stop binding herdr's agents.
- **The IDE takes the queue, the dispatch pause or the failure pause.** The person decided on
  2026-12-20 that Backlog keeps the queue; the pauses act on it.
- **The top bar shows both Backlog's limits and the IDE's quotas.** It would keep a Backlog call
  the move removes; Backlog's limits stay in the app.
- **The Plan view and Projects keep reading `get_plan_items`.** The IDE could then show only a
  Backlog plan, and only while Backlog runs.

## History

```meta
```

| Date | Change | Why |
| --- | --- | --- |
| 2026-12-23 | Status: the Delivery tab's Plan view and Projects read only the plan file, built in `herdr-ide` 0.63.0. No decision changes. | Neither calls a Backlog tool any more; the Queue still reads `get_plan_items`. |
| 2026-12-22 | §4's spend also counts the sessions labelled `backlog.request`, the orchestrator's dispatched ones, toward the day; an entry's spend stays the sessions labelled with its id. Status: the IDE's `quotas.json`, its Agents tab fields, the spend and the top bar on the IDE's quotas are built in `herdr-ide` 0.62.0. | The orchestrator labels a dispatched session `backlog.request`, not `backlog.entry`, so counting only the other two would leave most of what the IDE picks up out of its budget. |
| 2026-12-22 | Status: `execute-plan` writes the plan file, built. No decision changes. | `backlog-herdr`'s `execute-plan` writes it at each plan read. |
| 2026-12-22 | §4, §6 built in the `orchestrator` and `project-manager` skills: both read `quotas.json` at every step and the stricter limit holds, each hold naming whose. The IDE's budget and cap are held against Backlog's count of the spend — the check-in's spend today, and an entry's from `list_run_usage`, which the orchestrator asks for only when the IDE's cap is the stricter — so the IDE's own meter may show another figure; a spend Backlog does not answer holds nothing more. Stop all stops both as the kill switch does. No decision changes. | The quotas the IDE keeps hold Backlog's agents too, with no spend written by the IDE. |
| 2026-12-22 | Proposed, not built. §4: the herdr IDE keeps its own quotas in `<herdr app home>/backlog/quotas.json`, version 1 — a daily budget counted over the UTC day from the transcripts of the sessions it started, a per-entry cap, `sessions`, `plans` and Stop all — set in its Agents tab; the orchestrator and project managers merge it into Backlog's limits and the stricter wins; a missing, unreadable or partial file limits nothing more than Backlog does; the top bar shows and sets the IDE's quotas, not Backlog's. §5: the queue and both pauses stay Backlog's. §6: Stop all stops the agents as the kill switch does, and the kill switch stays the app's and the phone's. §8 added: the plan file the IDE defines, written by `backlog-herdr`'s `execute-plan` at each `get_plan_items` read and read alone by the Plan view and Projects; other sources may write it later, Claude Desktop's `execute-plan` does not. | The herdr IDE moves to its own repository. The person's words: "Backlog keeps the queue, herdr IDE has quotas on how much it may pickup", and "Plan file can come from multiple sources"; the IDE's day is the UTC day, like Backlog's. |
| 2026-12-22 | The lead, §2 and §3's opening and the Consequences say a project manager approves Personal Validation, from an effective Assisted up, where they still said a step's gate. §1: a project manager counts as checked in for the pace its heartbeat declares plus 10 minutes, where the orchestrator assumed 30; the idle notification's title is fitted to Backlog's 80 characters and recorded only once it was sent. No decision changes. | Plan `orchestrator-pm-roles`'s fifth final check found the lead wider than the 2026-12-20 decision, freshness fixed at 40 minutes for a pace of 1 to 1440, and a long title refused and never retried. |
| 2026-12-21 | §3 amended, proposed, not built: an approval needs every spec the run's own trace marks as touched to read `passed` with no flag of severity `error`, never waiting for the nightly run. An unchaptered criterion goes to the person. A requirement or invariant chapter the change adds, edits or removes no longer does; the approval's note names each with its result and evidence. Any other path under `.devbook/` still goes to the person, and Done is unchanged. | Specs may be adjusted while a change is built, so the change's proof is the specs it touched. An approved pull request may merge unseen, so the digest has to show them. Plan `proof-of-intent`, item `judge-decision`. |
| 2026-12-21 | §7 and Status name `herdr-ide` for the mods and the launcher; the four skills stay in `backlog-herdr`. No decision changes. | The herdr plugin was split into the IDE and Backlog's skills. |
| 2026-12-20 | §1: a session stopped on a usage limit resumes under the account recorded at its start, and the orchestrator resumes no plan's child, which the plan session's Resume reaches. §1 and §2: `execute-plan` labels its children with their worktree, and the project manager releases them from their own records under the same rules. §3: the person's Personal Validation question waits out the project manager's hold and is asked once if the hold ends undecided; a herdr run's target branch is the merge base its starter writes; a request naming the Claude Desktop session id matches. | Plan `orchestrator-pm-roles`'s fourth final check found approvals refused for an unknown target, the person asked during the hold, plan children never released, and a resume under the clone's current account. |
| 2026-12-20 | §3 amended: a pull request whose Personal Validation a project manager approved leaves draft, and this repository's auto-merge workflow may merge it into `main` without the person. Every other merge stays the person's, and no agent merges. Status: this repository binds the sequencer and commits `.devbook/factory.json`, so gate approval is set up. | The person decided it, in their words "Start with auto-merge"; §3 sent every merge to the person, which an approved pull request leaving draft would have broken. Plan `orchestrator-pm-roles`, item `bind-backlog-sequencer`. |
| 2026-12-20 | §3, proposed and built: a project manager decides Personal Validation alone, from an effective Assisted up. An `approval` gate, a notification `ask` and every gate at Manual go to the person without a hold, and its decision there is refused. Its approval is also refused when its own session worked on the run. | The delivery engine takes a delegated answer at that gate only, and leaves the judge's independence to Backlog (ADR 0081 §5). Plan `orchestrator-pm-roles`, item `send-delegated-approval`. |
| 2026-12-20 | Status brought level with what landed: every section is built, by section and pull request, and what is not built or not proved is named. §2 points at ADR 0058 §4 for the tools a project manager's grant reaches, where it kept a shorter list. No decision changes. | The code entries of plan `orchestrator-pm-roles` left this record to one closing pass, item `close-devbook-status`. |
| 2026-12-17 | Partly built, and §1, §2 item 9, §3 and §5 now say how. §1: Docker labels go on containers only; the room left is worked out in the orchestrator's code, less the working fixers and the plans' child sessions, and a mend starts at most two fixers a tick; the orchestrator's Clean up step is gone. §2 item 9 is the `project-manager` skill's Release step: containers go with their anonymous volumes (`docker rm -v`), the worktree's Aspire network goes by name once unused, an unlabelled container in the worktree is warned about and never removed, nothing is released while the kill switch is on or the limits are unread, and a resumed session is never touched before its new terminal is recorded. §3: Backlog refuses a project manager's `approve` with `checks_not_green` at Personal Validation, and with `protected_path`, `decision_record`, `limit_reached` or `unread_fact` at any gate; `checks_pending` is retried on the next tick within the hold; `decide_gate` records the judge's provider and model. §5: a session stopped on a usage limit counts neither way. | Plan `orchestrator-pm-roles`'s final check found release still with the orchestrator, §3's checks left to the project manager alone, and usage-limit stops pausing repositories. |
| 2026-12-16 | §1 and §2 amended: the orchestrator claims a session's worktree, tab and Docker label at its start and releases nothing; the repository's project manager releases a finished session's worktree and its disk, tab, labelled Docker containers, volumes and networks and devcontainer, skipping a worktree with uncommitted changes, never with `docker system prune` and never another repository's. With no project manager checked in, nothing of that repository is released. The orchestrator releasing them is rejected. Not yet built. | The plan's final check (`orchestrator-pm-roles`): the person wants the owner of the work, which closes merged entries, to release what it used; the orchestrator's Clean up step released it across every repository. |
| 2026-12-15 | §3 closed in the app: a project manager's `decide_gate` once the gate's hold has ended — or when none was set — is refused with `sequencer.hold_ended`, and its `answer_question` on a question Backlog no longer holds for it, due or published to the person, with `relay.hold_ended`; each refusal says to pass it on, and the `project-manager` skill routes a question no longer held to the person. The queue approval is tied to the request the run was started from: the request whose started session is one of the run's sessions, or a plan request whose session the session inventory reads as not finished, queued no later than the run started. The entry-id match is gone. | Plan `orchestrator-pm-roles`, item `pm-first-routing-findings`: two review findings pull request #2550 left open — the first answer wins, so a late project manager raced the person; and an old request approved a later run of the same entry. |
| 2026-12-15 | Proposed, §1–§6 amended: the project manager plans and queues nothing — only the person queues, by a click — and reads goals and arc42 chapters 1, 2 and 10 only to answer. It checks in under a loop kind of its own, watches its sessions (30 minutes without transcript activity is stalled, configurable) and steers a stuck one with `hc send` to its own repository's sessions only, never answering a gate, stopping a session or changing a brief; it follows a blocked session up with a retry, split or drop for the person, reviews its repository's pull requests with a verdict note and a merge order, moves merged entries to Done and keeps a digest of each answer, steer and gate decision. Its own grant, bound to its repository: the read tools, `list_needs_you`, `list_sessions`, `answer_question`, `decide_gate` and `transition`, no `start_session`. §3: questions and gates go to a checked-in project manager first for one tick; queueing a plan or entry approves it, and inside it the project manager approves a step's gate when every check passes, recorded as delegated, in a fresh context on a configurable provider and model, with no spot-check; everything else goes to the person. §1 and §4: a `plans` limit beside `sessions` (10 and 2 by default), a plan's child sessions counting toward `sessions`; the orchestrator puts a red default branch first, resumes a session stopped on a usage limit, flags an idle session where no project manager runs, warns early about the budget and cleans up what merged or closed work's worktree owns, never with `docker system prune`. §5 drops the project manager's queueing. The ADR 0038 §1 amendment is withdrawn; autonomy levels point at ADR 0081. The table now reads newest first. | Plan `orchestrator-pm-roles`, item `amend-adrs`: the person wants to decide what runs, have the project manager keep its sessions on track and pass a step's gate inside work they approved; nobody watched a session's progress, the open pull requests a merge left behind, or the worktrees and containers of merged work. |
| 2026-12-09 | §7 added and built in `backlog-herdr`: Claude accounts in `agent-settings.json`, one per long-running agent and per repository, falling back to the profile's and then Default; the orchestrator, project manager and `execute-plan` start under the repository's account, then the entry or plan session's; the New session Account chip; the launcher's `--config-dir` and `--default-account`. Choosing by remaining limits rejected. | herdr gained multiple Claude accounts (pull request #2420), and `devbook:verify-change` reported this record code-ahead. |
| 2026-12-04 | §1 built in the herdr `orchestrator` skill: it checks the limits before every request and fixer it starts, stops delivering and routing with the kill switch, and reports each tick. A project manager passes a question up as a file in the orchestrator's inbox, answered in place; the orchestrator never sends to a session itself. | Plan `herdr-ide`, item `orchestrator-routing`. |
| 2026-12-04 | Partly built: §4–§6 in the app and the herdr top bar and queue. The day is the UTC day; the spend is the uncached tokens `list_run_usage` reports; a claim and the wait refuse a held request as well as the check-in reporting it. | Plan `herdr-ide`, item `budget-killswitch`. |
| 2026-12-04 | Partly built: §2–§3's project manager, the `project-manager` skill under `/loop`, one pinned herdr tab per repository at the head of its group in the Projects mod. It queues the first ready prompt entry whose dependencies are done through `start_session`, answers what the entry, its plan and chapters 1, 2 and 10 settle through `answer_question`, passes a question naming Backlog's limits or another repository up through the orchestrator's inbox, and leaves every gate to the person. It calls under the app's own Manager grant, which the app now admits to `list_needs_you`, `list_sessions` and `start_session`, and to `answer_question` for an open question a Claude session asked about itself — never a gate, a pairing or another context's question, and never for a grant a person or an agent made. | Plan `herdr-ide`, item `project-manager-skill`: the repository-bound grant needs grants that name a repository, which none does yet. |
| 2026-12-04 | Proposed: the orchestrator is the dispatcher and routes and reports across projects; one project manager per repository plans from goals and arc42 1, 2 and 10, queues requests, steers and answers first; Backlog holds a daily budget, a per-item cap, a three-failure pause and one kill switch. Amends ADR 0038 §1 and §4 and ADR 0041 §1. | Plan `herdr-ide`, item `adr-orchestration`: the herdr IDE runs long-running agents that plan and steer, and they need limits the person sets. |
