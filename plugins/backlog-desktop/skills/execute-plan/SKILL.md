---
name: execute-plan
description: Execute a whole Backlog import plan, always unattended — each prompt entry runs through run-plan-item in its own nested session, worktree and draft pull request, entries that wait on nothing in parallel and dependents once their parents land, on one integration branch or as stacked pull requests. Takes the plan by +tag from the Backlog MCP server or from a plan file in devbook's plan format; stops at task and test entries with the app started for the person, and hands entries of another repository to a session there. Invoke it only when the person, or the prompt this session was started with, gives `/backlog-desktop:execute-plan` as the command to run, not where a message only mentions or quotes it; never on your own initiative.
---

# Execute a Backlog plan

Run only when the person, or the prompt this session was started with, gives `/backlog-desktop:execute-plan` as the command to run; on any other start, say so and stop.
Open and shape the reply per `backlog-tools/resources/skill-reply.md`; `backlog-tools/` is `../../../backlog-tools/` in a checkout of this repository, else the newest version folder under `../../../../backlog-tools/`.

The layer above a flow: it orders the plan and hands out entries, and changes no file itself, except the integration branch's **Upkeep** (`assets/landing-modes.md`).
Each entry is one flow, run by one nested session per `assets/item-brief.md`.
Read `backlog-tools/resources/plan-extension.md` and the plan format its `## The plan format` finds (`## The metadata line`, `## Two levels`, `## Order`),
`assets/landing-modes.md` (modes, branch names, every merge) and `assets/handoff.md` (names, other repositories).
A run is always unattended: it asks the person nothing, from the first step to the report.

## Inputs

- **Plan**: a `+tag` → `get_plan_items` on the `backlog` MCP server, `includeBody: true` on this first read; a path → the plan file, statuses by `read_item` when the server is present; neither → stop and say so. Without the server, an entry's state is its pull request's.
- **Landing**: *branch* (default) or *stacked*, from the request (`/backlog-desktop:execute-plan +tag stacked`); a retired `<integration>` makes it *stacked*, per **Retired** in `assets/landing-modes.md`. `unattended` is ignored; `attended` or *per item* stops the run: neither mode exists.
- **Ticket** (optional): `ticket:<value>` when the plan states none, per **Repository conventions** in `assets/landing-modes.md`.
- **Parallelism**: at most 3 entry sessions working unless the person names another number — started or messaged by this run, or an earlier run's `list_sessions` row on a `<entry-branch>` of this plan, until it returns a line.

## Workflow

1. **Graph.** Title this session per **Names** in `assets/handoff.md`. With the server, `link_session` the plan's first entry with this session's id: only this link takes a dispatched plan out of the app's session queue.
   - Skip the `plan` entry; keep each `prompt`, `task`, `test` with type, status, `after:`, `repo:` and title; refuse a cycle. Resolve every branch name per **Repository conventions**, refusing a missing ticket or bad pattern.
   - Read each entry's pull request: `gh pr list --head <entry-branch> --state all --json number,state,isDraft,baseRefName,headRefName,body`.
   - *Done*: Done/Archived, or its pull request merged (into `<integration>` counts in branch mode, and on a retired branch). *Ready*: a `prompt` of this checkout's repository, not done, running, blocked or **Upkeep**, its `after:` edges met per the landing mode.
   - Check every entry's sources per **Sources** in `assets/plan-checks.md`. Show the graph, the mode, the branch names, any build warning and the first frontier; then go.
2. **Resume.** When an earlier run left pull requests, held or In progress entries, act on them first per **Resume** in `assets/plan-checks.md`.
3. **Dispatch.** Per ready entry: check **Retired** in `assets/landing-modes.md`; re-read its status and skip it when no longer ready; `transition` it to In progress and start its session per `assets/item-brief.md` (the session links itself), the plan item line, session title, ticket and `#brain:` references the step lacks added to the brief per **Backlog's lines** there, never to the stored step.
   - The host starts a session only on a turn the person typed or one chained to it by sessions finishing; a refused start goes to a sub-agent per **Fallback** there.
   - An entry ready but for its repository goes per **Handoff** in `assets/handoff.md`.
4. **Gate.** None reaches this session: an entry session parks at the first gate that applies, or runs through when Personal Validation is skipped (`landing-modes.md` **Gates**), and ends with `pr <url>`, a draft whose body is the review handoff. Message one only per **Talking to an entry session** in `assets/item-brief.md`.
5. **Land** per `assets/landing-modes.md`. Branch: check **Retired** there before each merge, merge each settled entry into `<integration>`, then `transition` it to Done. Stacked: a dependent may start on its parent's open pull request; a merge into `<base>` goes per **Resume** in `assets/plan-checks.md`.
   - Re-read the graph (`get_plan_items`, a new entry's text by `read_item`) so a follow-up filed meanwhile is dispatched; go to 3. A failure blocks the entry and its dependents only. A landed entry's session and worktree are the host's and stay.
6. **Wait.** While entries run, end the turn: entry sessions wake this session through `wake_when_done` once none is still working, a sub-agent by finishing.
   - On every wake: `list_sessions` (`linked: true`), a row's `cwd` its worktree, a sub-agent's per **Fallback**; the delivery surface's `list_runs` per working entry's worktree, which the band reads.
   - Then `list_events` with a small `limit` per session that ended a turn: the wake note quotes only 400 characters.
   - Keep one one-shot fallback wake-up pending while entry sessions work, replacing the previous one, so a lost notification does not end the run: 2 hours out, doubled after each wake that finds nothing moved, to 16 at most, and 2 again once something moves. Its prompt carries the interval, since each wake re-reads this whole session. A merge only the person makes is never waited for: go on to Stop.
7. **Stop.** No entry ready and none running: list each `task`/`test` with the prompts waiting on it, each blocked entry with its reason and dependents, each pull request waiting on the person, each handoff with its path and entries.
   - Branch mode, or leftover work on a retired branch: open the closing pull request, do its **Upkeep** in this session, and link it on the sign-off entry. Then start the app for the next manual entry per **Manual entries** in `assets/landing-modes.md`.
   - Invoking this skill again resumes from the plan's state: the session keeps nothing but what the pull requests and Backlog hold.
8. **Report** per entry: done before, landed now (pull request, draft or merged), waiting (on what), blocked (why), manual, handed off (where); then the running app's URLs and worktree.
   - The plan's tasks as the two links `open_window` answers for `surface: "tasks"`, `plan: <tag>`, `target: "web"` — the web link opens in Claude Desktop's browser pane, the `backlog://` link a native window; when the server does not answer, no links and no word of them.
   - The landed entries' sessions, listed as ready to archive (a sub-agent has none). End the run with a push notification carrying the counts and the links **Manual entries** names.

## Never

- Edit or commit in any checkout, except **Upkeep**; start a session, file an entry or open a pull request into `<integration>` for **Upkeep**; run a `task` or `test` (starting its app is setup); tick a manual entry's checks or mark it Done, except the sign-off once the person merged its closing pull requests; mark an entry Done before it reaches `<base>`, or `<integration>` in branch mode.
- Merge into `<base>` directly; force a branch other than a restacked entry's own; archive a session; ask the person anything, approve a gate, or take a pull request out of draft other than per **Merge an entry** in `assets/landing-modes.md`.
