---
name: dispatch-answers
description: What a Backlog dispatcher — backlog-desktop's dispatch-sessions or backlog-herdr's orchestrator — does with a claim, start, delivery or mend answer other than a clean start or delivery.
---

# Dispatch answers

Read when a claim, start, delivery or mend answers anything but a clean start or delivery. Say
each once, on the tick it happens.

| Answer | Means | Do |
| --- | --- | --- |
| `claimed: false` | another dispatcher holds it | go on to the next |
| `released` | the dispatcher gave it back; it stays queued for the next tick | say why |
| `double`, or `marked: false` after a start | another dispatcher claimed the request while yours started | keep the claim; say both sessions started for <id>, naming yours and the holder's, so the person stops one |
| `held` with `all: true` (`kill-switch`, `budget`) | Backlog holds every start | hold the rest of the queue |
| `held` with `all: false` (`paused`, `cap`, `red-branch`, `plans`) | this one waits: its repository paused or red, its entry at its cap, or `plans` plan sessions running | go on to the next |
| `no-room` | no room left for a fixer | try again next tick |
| `fixing` | that pull request's fixer is still open | nothing |
| `watched` | a working session has the pull request checked out | nothing |
| `gave-up` | two fixers ran at one commit | say it; it waits for a new commit, an update fixer for the next merge |
| an error | the command or tool failed | say it |

A `held` stays held until the person lifts it (local ADR 0094 §18–§20).
