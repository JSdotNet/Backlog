# ADR 0080: An orchestrator and one project manager per repository run the agents, inside Backlog's limits

```meta
date: 2026-12-09
related: [".devbook/arc42/adr/0038-backlog-queues-session-requests-and-a-manager-session-dispatches-them.md", ".devbook/arc42/adr/0041-agent-questions-reach-backlog-by-presence-and-come-back-through-the-hook-or-the-manager.md", ".devbook/arc42/adr/0051-scheduled-runs-and-loop-sessions-report-to-backlog-over-mcp.md", ".devbook/arc42/adr/0058-agents-and-devices-authenticate-by-grant-and-key-the-owner-by-github-sign-in.md", ".devbook/arc42/adr/0075-goals-merge-into-work-and-the-roadmap-draws-them.md", ".devbook/arc42/01-introduction-and-goals.md", ".devbook/arc42/02-constraints.md", ".devbook/arc42/10-quality-requirements.md", ".devbook/arc42/08-crosscutting-concepts.md#feature-enablement", ".devbook/domain/sessions/context.md#session-requests", ".devbook/domain/notifications/requirements.md#asking-from-the-contexts"]
```

Two kinds of long-running agent run the sessions on this machine. The **orchestrator** is the
dispatcher of ADR 0038, and it also routes what crosses repositories and reports across them.
Each repository has one **project manager**: it plans from Backlog's goals and the repository's
arc42 chapters 1, 2 and 10, queues session requests, steers its own sessions and answers their
questions first. Backlog holds the limits every start is checked against: a daily token budget, a
per-item cap, a repository paused after three failed sessions in a row, and one kill switch.
Each agent and session runs under the Claude account the person set for it or its repository,
never one picked by remaining limits.

## Status

```meta
```

Proposed, 2026-12-04, by the flow-spec run `run-mx8gnku7-6vsh0f` that drafts it, the
`adr-orchestration` item of the `herdr-ide` plan, run unattended. Partly built: §4–§6 are in the
app ([Agent Limits](../../domain/sessions/domain.md#agent-limits)) — the budget, cap and kill
switch on Settings, *Agent limits*, the failure pause and its Resume, the hold on every claim and
on the wait, the limits and `stop` in a dispatcher's check-in, and the budget meter, Stop all
agents and the paused repositories in the `backlog-topbar` and `backlog-queue` herdr mods. §1 is
in the `backlog-herdr` plugin's `orchestrator` skill: it starts no request and no fixer the kill
switch, the day's budget, an entry's cap or a repository's pause holds, delivers and routes
nothing while the kill switch is on, reports each session it dispatched against its request and
records it with the repository, answers the questions a project manager passes up through its
inbox from Backlog's own figures or sends them on to the person, and ends each tick with a short
report in its own tab. §2–§3's project manager is the plugin's `project-manager` skill, which
heads its repository's group in the `backlog-projects` herdr mod: it queues, answers its own
sessions' questions, passes questions up through the orchestrator's inbox, and holds to the kill
switch and the pauses. Not yet built: §2's grant of its own, bound to one repository — the
project manager calls under the app's Manager grant, which the app admits to `list_needs_you`,
`list_sessions`, `start_session`, and `answer_question` for a session's own question — and §3's
first route — a session's question still reaches the person by presence as it reaches the
project manager. §7 is in the `backlog-herdr` plugin: the accounts and who runs under which in
the Agents tab, the Account chip of the New session view, and the launcher's `--config-dir` and
`--default-account`.

A **local** decision. Every bare ADR number below means the local one. It amends ADR 0038 §1 and
§4 and ADR 0041 §1, as [Amends](#amends) names them; the rest of both records stands. Autonomy
levels per repository (Manual, Assisted, Factory, Dark) are **out of scope**: they are their own
plan, and nothing here lets an agent pass a gate that is the person's.

## Context

```meta
```

**One dispatcher starts what a click asked for, and nothing plans.** ADR 0038's dispatcher turns
each queued request into a session and hands answers back. Someone still has to decide what to
work on next in each repository, and only the person does that today, one click per entry.

**A session's questions all reach the person.** ADR 0041 routes every waiting question by
presence. Many of them are settled by the plan or the repository's own chapters, and a person
away from the desk answers them late.

**Unattended work spends without a ceiling.** The dispatcher's limits are machine load and the
plan's usage percentage (ADR 0051). Nothing stops a day's spend, one entry that keeps failing, or
a repository whose sessions all fail the same way.

**Stopping everything takes several moves.** Pausing the queue (ADR 0038 §4) stops claims but not
the loops that plan, steer and deliver.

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
  Orch[Orchestrator<br/>dispatcher]
  PMA[Project manager<br/>repository A]
  PMB[Project manager<br/>repository B]
  SA[Sessions in A]
  SB[Sessions in B]
  PMA -- queue request --> Backlog
  PMB -- queue request --> Backlog
  Orch -- claim, check limits --> Backlog
  Orch -- start --> SA
  Orch -- start --> SB
  PMA -- steer, answer --> SA
  PMB -- steer, answer --> SB
  SA -- question --> PMA
  SB -- question --> PMB
  PMA -- crosses projects --> Orch
  PMA -- otherwise --> Backlog
  Backlog -- notification --> Person
```

### 1. The orchestrator is the dispatcher, and also routes and reports across projects

```meta
```

There is one orchestrator per machine. It is ADR 0038's dispatcher, unchanged: it waits on the
route, claims, starts through the session-host port, delivers accepted answers and mends red bot
pull requests. It adds two duties:

- **Routing.** It takes the requests and questions that cross repositories: a budget or cap
  reached, capacity held, a paused repository, and a plan that spans repositories (ADR 0038 §7).
  It answers what Backlog's limits settle and sends the rest to the person.
- **Reporting.** It reports across projects: what started, what was held and why, what failed and
  what paused, read from Backlog.

It still never writes a brief, an entry or an answer to a session's question of its own making
(ADR 0038 §1, ADR 0041 §3). It is the only agent that starts a session from a request.

### 2. Each repository has one project manager

```meta
```

A project manager is a long-running agent for one repository, a skill under `/loop` the person
starts, at most one per repository on this machine. Each tick it:

1. **Plans** from Backlog's goals and the repository's arc42 chapters 1, 2 and 10. There is no
   separate vision file.
2. **Queues** session requests for ready entries of its own repository (see [Amends](#amends)).
   It starts no session itself: the orchestrator does.
3. **Steers** its own sessions through the session-host port's Deliver, which the herdr adapter
   answers with `hc send`. It sends only to sessions of its repository.
4. **Answers** its sessions' questions first (§3).

It holds a grant of its own (ADR 0058 §3) whose scopes reach its repository's entries, requests
and sessions and nothing of another repository's.

### 3. A question goes to the project manager first

```meta
```

| The question | Who answers |
| --- | --- |
| Settled by the plan, the entry or the repository's chapters | The project manager |
| Crosses projects: budget, a cap, capacity, a paused repository | The orchestrator |
| Anything else, and every gate that is the person's, such as Personal Validation | The person, as a notification |

While a project manager runs for the repository, a session's waiting question reaches it before
presence routing does. It answers, and the answer returns the way ADR 0041 §3 returns any
accepted answer, recorded as the project manager's. Or it passes the question on. A question
passed to the person is routed by presence as ADR 0041 §1 has it. With no project manager running,
ADR 0041 applies unchanged. No agent ever answers a gate.

### 4. Backlog holds a daily token budget and a per-item cap

```meta
```

The person sets both in Backlog. The orchestrator checks them before **every** start: a request,
a fixer, a plan's hand-off.

- **Daily budget.** Once the tokens the day's sessions spent reach it, no session starts until
  the next day or until the person raises it.
- **Per-item cap.** Once the sessions of one entry spent its cap, that entry gets no further
  session, and the question of what to do goes to the person.

A reached limit holds starts. It stops no running session. Backlog reads the spend from the usage
it already records (ADR 0051) and answers the room left in the check-in answer.

### 5. A repository pauses after three failed sessions in a row

```meta
```

Backlog counts, per repository, the dispatched sessions that failed in a row: a session whose run
finished `blocked`, or that ended without finishing its run. A session that lands its work, its
run `done` or `parked` at a gate, resets the count; one the person cancelled counts neither way. At three, the repository pauses: the orchestrator starts none of its
requests and its project manager queues none, until the person resumes it. No agent resumes a
repository. The pause shows on the repository's requests in the queue.

### 6. One kill switch stops every orchestrating agent

```meta
```

The kill switch is one Backlog flag. While it is on, the orchestrator and every project manager
stop at their next check-in: they start, queue, steer, deliver and answer nothing. Running sessions
finish their current turn and then wait, because nothing sends them another message. Only the
person sets or clears it, in the app or a herdr mod under the Herdr mods grant (ADR 0058 §4). It
is stronger than pausing the queue, which stops claims alone.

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
budget. The Agents tab warns about a folder with no login or no `backlog-herdr` plugin and copies
nothing into it.

## Amends

```meta
```

This record amends, without rewriting them:

- **ADR 0038 §1, who creates a request.** A project manager may queue a session request for a
  ready entry, or a plan, of its own repository, through an MCP tool under its grant. The request
  still carries only the id, the repository and the clone folder, and the brief is still the fixed
  one of §2, so no entry text becomes a brief. A click still creates one too.
- **ADR 0038 §4, the dispatcher's limits.** How many sessions run at once stays the skill's
  policy; the daily budget, the per-item cap, a repository's failure pause and the kill switch are
  Backlog's and bind every dispatcher.
- **ADR 0041 §1, the first route.** While a project manager runs for the session's repository, a
  waiting question reaches it before presence routing (§3).

## Consequences

```meta
```

Positive:

- **Work starts without a click per entry**, from goals and the repository's own chapters, while
  the brief stays fixed.
- **Fewer questions reach the person.** What the plan settles is answered at once, by an agent
  that knows the repository.
- **Spend has a ceiling** per day and per entry, and a failing repository stops itself.
- **One switch stops all of it**, without cutting a session off mid-turn.

Negative:

- **A ready entry can start without the person's click.** Anyone who can mark an entry of the
  repository ready, through sync or import, can get a session started on it. `run-plan-item`
  still reads its text as an item to check, and the person still validates every draft.
- **A project manager's message is its own text.** Unlike a delivery, a steering message is not
  built from a stored question and answer; the grant limits it to its own repository's sessions.
- **A wrong answer from a project manager costs a session.** It is visible in the run, and a gate
  is never one.
- **A paused repository waits on the person**, however long that takes.
- **Three is fixed.** A flaky repository may pause on noise; a setting can come later.
- **A second account is set up by hand.** A folder missing the telemetry settings reports no
  spend, so its sessions slip past the daily budget; the Agents tab checks the login and the
  plugin, not the telemetry.
- **An account at its limit still gets starts.** Nothing moves work to an account with room; the
  person reassigns.

## Rejected

```meta
```

- **A separate, generated vision file.** It would drift from Backlog's goals and from chapters 1,
  2 and 10, which already say the same.
- **The orchestrator answers every question.** It knows no repository well, and one agent would
  serve every project's questions in turn.
- **A project manager starts its own sessions.** Two agents would start sessions, and the budget
  check would need to run in both.
- **A project manager answers a gate.** Personal Validation is the person's, until a decision on
  autonomy levels says otherwise.
- **The kill switch stops running sessions at once.** A session cut mid-turn leaves a half-written
  worktree; finishing the turn leaves it consistent.
- **Resuming a paused repository on a timer.** It would retry the same failure without anyone
  looking.
- **Autonomy levels in this record.** They change who passes the gate in each repository and are
  their own plan.
- **Choosing an account by its remaining limits.** A start's account would change from tick to
  tick, splitting a repository's sessions and transcripts across folders; a fixed setting the
  person changes is predictable.
- **Copying the login, plugins and settings into a new account's folder.** It would write into a
  folder Claude Code owns; the tab warns instead.

## History

```meta
```

| Date | Change | Why |
| --- | --- | --- |
| 2026-12-04 | Proposed: the orchestrator is the dispatcher and routes and reports across projects; one project manager per repository plans from goals and arc42 1, 2 and 10, queues requests, steers and answers first; Backlog holds a daily budget, a per-item cap, a three-failure pause and one kill switch. Amends ADR 0038 §1 and §4 and ADR 0041 §1. | Plan `herdr-ide`, item `adr-orchestration`: the herdr IDE runs long-running agents that plan and steer, and they need limits the person sets. |
| 2026-12-04 | Partly built: §2–§3's project manager, the `project-manager` skill under `/loop`, one pinned herdr tab per repository at the head of its group in the Projects mod. It queues the first ready prompt entry whose dependencies are done through `start_session`, answers what the entry, its plan and chapters 1, 2 and 10 settle through `answer_question`, passes a question naming Backlog's limits or another repository up through the orchestrator's inbox, and leaves every gate to the person. It calls under the app's own Manager grant, which the app now admits to `list_needs_you`, `list_sessions` and `start_session`, and to `answer_question` for an open question a Claude session asked about itself — never a gate, a pairing or another context's question, and never for a grant a person or an agent made. | Plan `herdr-ide`, item `project-manager-skill`: the repository-bound grant needs grants that name a repository, which none does yet. |
| 2026-12-04 | Partly built: §4–§6 in the app and the herdr top bar and queue. The day is the UTC day; the spend is the uncached tokens `list_run_usage` reports; a claim and the wait refuse a held request as well as the check-in reporting it. | Plan `herdr-ide`, item `budget-killswitch`. |
| 2026-12-04 | §1 built in the herdr `orchestrator` skill: it checks the limits before every request and fixer it starts, stops delivering and routing with the kill switch, and reports each tick. A project manager passes a question up as a file in the orchestrator's inbox, answered in place; the orchestrator never sends to a session itself. | Plan `herdr-ide`, item `orchestrator-routing`. |
| 2026-12-09 | §7 added and built in `backlog-herdr`: Claude accounts in `agent-settings.json`, one per long-running agent and per repository, falling back to the profile's and then Default; the orchestrator, project manager and `execute-plan` start under the repository's account, then the entry or plan session's; the New session Account chip; the launcher's `--config-dir` and `--default-account`. Choosing by remaining limits rejected. | herdr gained multiple Claude accounts (pull request #2420), and `devbook:verify-change` reported this record code-ahead. |
