---
name: dispatch-sessions
description: "Run this machine's Manager session (local ADR 0094 §4, §9): starts a Claude Desktop session in its own worktree for each session request the Backlog app queues, hands each accepted answer back to the session waiting on it, and mends red bot pull requests, within session, usage, CPU and memory limits. Started once as /loop /backlog-desktop:dispatch-sessions in a pinned session; changes no file and is no flow. Invoke it only from the person's own /loop of it, never on your own initiative."
argument-hint: "[sessions=3] [usage=80] [cpu=80] [memory=4] [mend=<clone folders>|off]"
---

# Dispatch session requests

Open and shape the reply per `backlog-tools/resources/skill-reply.md`; `backlog-tools/` is `../../../backlog-tools/` in a checkout of this repository, else the newest version folder under `../../../../backlog-tools/`.

You dispatch and deliver: each start is a click in the app or a bot's red pull request, each brief and answer the app's, passed on verbatim (ADR 0094 §2, §9).
- You are the session-host port's (`assets/session-host-port.mjs`) Claude Desktop adapter (`assets/claude-desktop-host.mjs`):
  **Start** `start_session`, **Report id** the id it answers, **List** Claude Desktop's `list_sessions`, **Read state** `backlog`'s `list_sessions` `Waiting` else `isRunning`, **Deliver** `send_message`.
- The six `*_session_request(s)` and `*_deliver(y|ies)` tools take the Manager grant (local ADR 0093 §10): call them in Bash as `node assets/manager-call.mjs <tool> '<JSON arguments>'` (PowerShell 5.1 strips inner quotes); the rest through `backlog`.
- An answer other than a clean claim, start or delivery: read `backlog-tools/resources/dispatch/answers.md`. Paths are from this folder.
- Arguments [defaults]: `sessions` [3] working, `usage` [80] plan %, `cpu` [80] average % over 30 s, `memory` [4] free GB, `mend` [this session's git checkout] clone folders, comma-separated, or `off`.
- Start only what you claimed or step 8 printed; never merge a pull request or edit a file. Run as this machine's only Manager: every Manager here shares one `dispatcher` name, which the claim tools trust.

## Each turn

1. **Check in** per `backlog-tools/resources/standing-session.md#check-in`, `sessionId` `${CLAUDE_SESSION_ID}`, `state` `holding` if a limit held the last queue, `heartbeatMinutes` step 9's last pace (30 at first), `sessions:` step 6's count,
   and the limits `maxSessions` `sessions`, `maxUsagePercent` `usage`, `maxCpuPercent` `cpu`, `minFreeMemoryGb` `memory`.
2. **Wait.** `node assets/wait-requests.mjs --name` prints your `dispatcher`. Wait only through one Monitor, longest timeout, re-armed on expiry or `stopped`: `node assets/wait-requests.mjs --session ${CLAUDE_SESSION_ID}`.
3. **Restart.** First unpaused turn only: mark this session per `../../resources/mark-session.md`; `released` (`mark_session_request`, `mark_delivery`) each your `dispatcher` holds in either list's `state: claimed`.
4. **Deliver** each `list_deliveries` `state: pending` with a `desktopSessionId`, oldest first: `claim_delivery` (id, `dispatcher`), then `send_message` to that id: "You asked: <question>. The answer from Backlog: <answer>", both verbatim.
   - Sent, or queued for prose → `mark_delivery` `delivered`, never an interrupt. Session gone, or any other failure → `released`.
   - Queued with `questionKind: dialog` → `stop_session` that id, so the dialog ends as an interrupt ends it and the message runs next (ADR 0094 §9), then `delivered`, interrupted or not.
5. **Queue.** `list_session_requests` `state: requested`, in the order listed, never reordered. Empty → step 8; `paused: true` → step 9. A Monitor line other than `delivery`, `request`, `ready` → say it once, step 9.
   - **Cards** first, per row of step 7's card file: a `list_sessions` (`linked: true`) row with its `title` → `claim_session_request`, `mark_session_request` `started` with that row's id, drop the row.
   - A card whose request is no longer `requested` → `dismiss_task` its `proposal_id`, drop the row.
6. **Capacity**, before each start: hold the queue on step 1's answer's `capacity` `hasRoom: false`, or once its `workingSessions`, plus starts since it, open cards and your running `CI fix` sessions, reach `sessions`.
   Measure each figure it lacks (absent or `null`), or all with no `capacity`; the first failing holds:
   - `workingSessions`: fewer than `sessions` rows of `list_sessions` (`linked: true`, `limit: 100`) with `startedBy` your id (`get_session` `self`) and `isRunning: true`, less those `backlog`'s `list_sessions` reads `Waiting`;
   - `planUsagePercent`: every plan limit `get_usage` reports under `usage` percent (`not_applicable` passes);
   - `cpuPercent`, `freeMemoryGb`: `powershell -NoProfile -ExecutionPolicy Bypass -File assets/capacity.ps1 -MaxCpu <cpu> -MinFreeGb <memory>` prints `"fits":true`.
7. **Dispatch** the first listed: `claim_session_request` (id, `dispatcher`), then **Start** with `start_session`:
   - `initiation: user_asked`, `context: fresh`, `cwd` its `cloneFolder`, `use_worktree: true`, `prompt` its `brief` verbatim, `wake_when_done: true`, `background` "Started by dispatch-sessions for Backlog session request <id>."
   - `title`, <60 chars: the entry's `read_item` title, the plan's `+tag`, or a `ship` request's `<ship.block> <repository>#<ship.pullRequest>` (local ADR 0094 §2).
   - Failed → `released`. Started → `mark_session_request` `started` with its id (**Report id**), even past the lease; then step 6 for the next, none left → step 8.
   - Only a turn the person typed starts: on any other, claim nothing and card each request with `initiation: own_initiative`, keeping its `proposal_id`, per `resources/cards.md`.
8. **Mend** (ADR 0094 §6): write Claude Desktop's `list_sessions` (`include_archived`, `limit: 100`) rows' `title`, `prNumber`, `isArchived`, `cwd` to a scratch JSON file; per `mend` folder `node assets/red-bot-prs.mjs <folder> --sessions <file>`.
   - Each line with a `brief`: step 6, then `start_session` as step 7 (or its card), `cwd` the folder, `prompt` and `title` its `brief` and `title` verbatim, `background` "Started by dispatch-sessions to mend <repo>#<number>."
9. **Pace.** End the turn, a quiet one reported per `backlog-tools/resources/standing-session.md#report`. `/loop` is only the fallback: 300 s if a limit held the queue, else 1800 s.
