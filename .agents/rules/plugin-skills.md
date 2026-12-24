---
name: plugin-skills
description: What each skill of this repository's own plugins may change, who starts it, and how it meets the delivery gate. Read before invoking one of them or editing under plugins/.
paths:
  - "plugins/**"
---

# Plugin skills and the gate

`CLAUDE.md` lists every skill by path; this file holds the detail. The gate
is `.agents/rules/context-loading.md`. A skill added to a plugin gets its path there and its
relation to the gate here.

None of the twenty skills, nor the plugins' hooks, is a flow or adds an execution path beside the
gate. The plan-progress band and pane (`plugins/backlog-desktop/hooks/register.tsx`) only read the
calls an `execute-plan` run makes.

## Plans

- **`import-plan`**, **`import-inbox`** — user-invoked (`disable-model-invocation: true`) and
  one-shot: each writes an import file for the Backlog app, so neither goes through the gate.
- **`run-plan-item`** — model-invoked when a plan item is pasted in; it checks the item is still
  outstanding, then runs its instructions *through* the gate, by the matching flow.
- **`execute-plan`** (`backlog-desktop`) — user-invoked and changes nothing itself: it hands each
  prompt entry of a plan to a nested session, with its own worktree and pull request — or, where
  the host refuses to start one, a background sub-agent that parks at the gate — that runs it
  through `run-plan-item`. Every entry still passes the gate and its own Personal Validation, moved
  onto a draft pull request: a run is always unattended.
- **`execute-plan`** (`backlog-herdr`) — the same for herdr: each entry session is a child of the
  plan's herdr tab (`hc run --bg`) in its own worktree, briefed from the same shared assets;
  user-invoked. The one file it writes is herdr's plan file under the herdr app home (local ADR
  0080 §8), outside every repository.
- **`final-check`** — user-invoked, once a plan has landed, in the session that wrote it: it reviews
  what each entry implemented against the session's specification, reads the build and test results
  from CI, running the suite locally only when the person accepts that offer, and, where
  `test-evidence` is adopted, lists every spec the plan added or touched with its proof. That
  review changes nothing; the gaps the person then accepts are fixed in that session through the gate.
- **`catch-up`** — model- or user-invoked in a session that has already produced work: it brings the
  branch level with its base, then re-checks that session's artifacts, import plans, branch and pull
  requests against what landed and republishes a stale artifact or plan view to its same link. A
  merge conflict it resolves is part of updating the branch; any other repository change it makes
  runs through the gate.
- **`close-merged`** — model-invoked when asked to close the merged items; it only moves the entries
  whose pull request merged into the default branch or a `plan/` branch to Done.

## Devbook

- **`handle-remarks`** — model-invoked when asked to handle or answer the Devbook remarks; it answers
  each note in the app's store — a default-branch note by a reply through `devbook_post_note` and
  `devbook_resolve_note`, any other in the session report and closed with `resolve_annotation` —
  writes no `annotation` fence and commits nothing: a chapter fix an answer needs goes through the
  gate.
- **`devbook-sweep`** — the target of a repository's local devbook sweep routine, unattended by
  design: it reads each sync unit's direction from the `backlog` MCP server and lands every change as
  a draft pull request a person validates, the way `delivery-schedule`'s scheduled skills do.

## Dispatchers

- **`dispatch-sessions`** (`backlog-desktop`) — started by the person alone (model-invocable only so
  `/loop` can run it), once, as `/loop /backlog-desktop:dispatch-sessions` in a pinned Claude Desktop
  session; changes no file.
  - It turns each session request the app queues into a new session whose whole prompt is the app's
    fixed `run-plan-item` or `execute-plan` brief, so that session meets the gate like a pasted entry
    (local ADR 0094 §1).
  - It hands each answer the app accepted for a waiting session back to that session as a message
    (local ADR 0094 §9), which runs nothing new.
  - With the queue empty it starts a fixer session, on a fixed brief from the repository, number and
    head commit alone, for each bot-opened pull request whose checks failed and that no session
    watches (local ADR 0094 §6); the fixer meets the gate itself.
- **`orchestrator`** (`backlog-herdr`) — the same dispatcher for herdr, started by the person as
  `/loop /backlog-herdr:orchestrator` in a pinned herdr tab: each session it starts is a herdr tab in
  its own worktree whose whole prompt is the same fixed brief, a plan brief mapped to
  `/backlog-herdr:execute-plan` with its tag and landing kept.
- **`project-manager`** (`backlog-herdr`) — started by the person once per repository, as
  `/loop /backlog-herdr:project-manager` in a pinned herdr tab (local ADR 0094 §16); changes no
  repository file and queues nothing.
  - It answers its own sessions' waiting questions through Backlog, from the plan and arc42 chapters
    1, 2 and 10.
  - It approves a step's gate Backlog holds for it only inside work the person queued and when every
    check passes, judged in a fresh context, and passes every other gate to the person (local ADR
    0094 §17). A pull request into `main` whose Personal Validation it approved then leaves draft,
    and `.github/workflows/auto-merge.yml` may merge it without the person.
  - It steers a stuck session of its repository with a message that never answers a gate or changes
    its brief, and follows up a blocked run with a proposal to the person.
  - It reviews its repository's open pull requests read only, with a verdict note on the entry and a
    proposed merge order, moves merged entries to Done, and releases the worktree, tab and labelled
    Docker resources of its repository's finished sessions.
  - It answers a herdr note left on its own session and marks it resolved under the herdr app home,
    or leaves it open and reports the chapter or code change it needs; it never adds a note.
- **`sequencer`** (`backlog-herdr`) — invoked by delivery's flow-runner, once per operation, where a
  repository binds it as its `delivery.sequencer` provider; it relays the operation to Backlog — a run's
  start only while the repository's project manager is checked in, else unavailable, and every later
  operation on that run whatever the heartbeat. It writes nothing and
  answers inside a flow already past the gate.

## Pull requests

- **`pr-walkthrough`** (`herdr-ide`) — user-invoked and changes no repository: it reads a pull
  request as the repository's GitHub account and walks the person through it step by step against its
  lines, posts nothing, never checks out the branch, and keeps its walkthrough and the person's
  remarks, for the herdr Remarks tab, under the herdr app home.
- **`pr-review`** (`herdr-ide`) — user-invoked and changes no repository: it reads a pull request
  the same way at its head commit, drafts its remarks beside the person's under the herdr app home,
  replacing its own undecided ones on a rerun, and posts nothing.

## The person's own records

- **`tend-brain`** — model- or user-invoked, once or under `/loop`; changes only the Brain folder it
  runs in (local ADR 0092), outside every repository, by the rules that folder carries, plus the
  Backlog `task` and `plan` entries it files for the follow-ups the person routes there or the app's
  inbox holds, and the app inbox items it archives once their Brain copy exists. For a YouTube item it
  runs the `watch:watch` skill, when installed, on captions alone, in a temporary folder it deletes.
- **`track-goals`** — model- or user-invoked, once or under `/loop`; changes no file. It attaches a
  task or plan whose dependencies, one or more, one goal holds, through the `backlog` server — and
  writes an impediment, a goal, a pull request link or a move between goals only on the person's yes
  (local ADR 0097) — then reports where each goal stands and its next step.
- **`weekly-review`** — model- or user-invoked and changes nothing: it reads the Inbox, the Brain and
  the backlog over the `backlog` server and ends on the GTD weekly review checklist (local ADR 0100
  §8) — each line an entry or note and the action to take.
- **`weekly-cost-analysis`** — model-invoked and changes nothing: it reads the `backlog` server's
  `list_run_usage` and ends on a report of what the window's runs cost, across every repository.
