---
name: standing-session
description: How a Backlog skill a person keeps running under /loop behaves as a long-running agent — the title each such skill gives its session (marking it is Claude Desktop's alone, in backlog-desktop's mark-session.md), and, where it has a loop kind, checks in with Backlog on every tick and obeys the pause, resume or stop the answer carries; and how much a quiet tick reports — silent, brief (the default) or full, as report:<level> on the /loop line picks — passing noop so the host folds those ticks.
---

# Standing session

A skill a person starts as `/loop /<plugin>:<name>`, from `backlog-tools` or a plugin that depends on it, is a long-running agent, not a task.

| Skill | Title | Kind |
| --- | --- | --- |
| `dispatch-sessions` | `📡 SESSION DISPATCHER` | `dispatcher` |
| `orchestrator` | `🛰️ ORCHESTRATOR` | `dispatcher` |
| `project-manager` | `📋 PROJECT MANAGER` | `project-manager` |
| `tend-brain` | `🧠 BRAIN TENDER` | `brain-tender` |
| `track-goals` | `🎯 GOAL TRACKER` | — |

In Claude Desktop, where `backlog-desktop` is loaded, it marks its session with its row's title, per `backlog-desktop/resources/mark-session.md`; under herdr it marks nothing.

## Check in

Every tick of a skill whose row names a kind opens with the `backlog` server's `check_in` (local
ADR 0094 §12), before any other work: `kind` its row's kind, `sessionId` the id its skill passes, `state` `listening` unless its
skill says otherwise, `heartbeatMinutes` the `/loop` interval the person gave, else its skill's
fallback pace. The answer's `command` decides the tick:

- **`stop`** → do no work. End the loop: stop every Monitor it armed, cancel the `/loop`'s
  recurring schedule when it has one, schedule no further tick, and say so in one line —
  Backlog asked it to stop. A stop holds, in this session, until the person resumes the loop.
- **`pause`** → do no work: no claim, release, start, delivery, marking or filing. Say so once,
  on the first paused tick, then end the turn and come back at the heartbeat, so the check-ins
  go on. A first-turn step a paused turn skipped waits for the first unpaused one.
- **`resume`**, or none → carry on with the tick. After a pause, say it resumed, once.
- No `check_in` tool, or the call fails → carry on as before, say so once. A loop never stops
  or pauses on a check-in it could not make.

Backlog never stops the session itself; the loop obeys its answer.

A row with no kind never checks in: it holds nothing back, so local ADR 0094 §12 gives it no kind.

## Report

- A **quiet tick** changed nothing and holds nothing for the person. A pause, stop or resume notice, a first-turn
  mark, a *needs you* item, a failure said once or the kill switch's first notice is never quiet.
- The **level** is the `report:<level>` word after the skill on the `/loop` line, else `brief`
  (`/loop /backlog-tools:tend-brain report:silent`). On a quiet tick `silent` says nothing, `brief` one line —
  what it checked, when it comes back — and `full` the skill's own report. Any other tick reports as its skill
  says, at every level. The orchestrator reads `silent` as `brief`: local ADR 0094 §15 owes a report per tick.
- A tick that ends by scheduling its next wake-up passes `noop: true` on a quiet tick, else `noop: false`, so the
  host folds quiet ticks into one streak. A `/loop` given an interval schedules none; the level still applies.
