---
name: track-goals
description: "Keep the person's Backlog goals current through the backlog MCP server, so the stand-up and the weekly update read correct facts and each goal says what to do next: attach new work to the goal that holds what it depends on, propose pull request links, other attachments and impediments, apply each only on the person's yes, and report per goal its standing, what finished, the next step and its impediments. Use when asked to update, track or tidy the goals — once, or under /loop /backlog-tools:track-goals to keep doing it. Writes only to Backlog's goals, impediments and pull request links; changes no file and is no flow."
argument-hint: "[weekly] [blocked=2] [failing=1]"
---

# Track the goals

Open and shape the reply per `../../resources/skill-reply.md`.

Goals and impediments are Work's (local ADR 0097): a refusal names a `work.*` code. A goal **holds** a plan (and each entry with its
`+tag`), a task (and its linked pull requests) or a pull request. Backlog's store is the only state: a tick over unchanged work changes
nothing. Arguments [defaults]: `weekly` (a week, worded for a stakeholder), `blocked` [2] worked days, `failing` [1] day of failed checks.
**Attended** is a run the person started in chat; a `/loop` tick is not.

It writes only attachments, asks and what a yes applies — no `transition`, `set_blocked`, `comment`, an entry's text, a tag to stand for a goal, `delete_goal`,
a session attachment (local ADR 0097 is not built), a file or a commit. `create_goal`, `update_goal`, `link_change`,
`moveFromOtherGoal: true`, and raising or resolving an impediment (local ADR 0097; `readyToResolve` is a reading) need the person's yes.

## Each tick

0. **Mark.** No `backlog` server → say so, stop. Under `/loop`, first turn only, with `backlog-desktop` loaded: mark this session per
   `backlog-desktop/resources/mark-session.md` (`../../../backlog-desktop/` in a checkout, else the newest version under
   `../../../../backlog-desktop/`), its title in `../../resources/standing-session.md`.
1. **Read** `read_iterations` (`length: week` with `weekly`): windows, standings, impediments; and `list_goals`: what each goal holds,
   by `id`. Repositories: this remote's and each a held item names.
2. **Candidates**, per repository: tasks in progress (of `list_entries`, `status: ["draft", "ready", "in_progress"]`, the facts of held tasks and plans too); `get_planned_work` tags with an open entry; pull requests
   (`gh pr list --repo <owner/name> --state all --search "updated:>=<last.first>" --json number,headRefName,body,state,statusCheckRollup`),
   each standing for the entry `find_item` (`repoId` its `owner/name`, `externalId` its number) finds.
   - Held, directly or by its plan's `+tag` → skip: attaching a task past its plan moves its count.
   - A pull request with no entry whose branch or body names a held entry id or `+tag` is that work, never attached: propose
     `link_change` (`id` the entry, `repository`, `externalId`); a tag alone → *needs you*.
3. **Attach** a task or plan with `dependsOn` items, one goal holding them all: `attach_to_goal` (`taskId` or `planTag`). Weak: no
   `dependsOn`; title words; an unlinked pull request naming nothing held (`repository`, `number`). No goal, several, or
   `work.goal.item-belongs-to-one-goal` refused → *needs you*.
4. **Propose** each weak one with its evidence; `raise_impediment` (naming what it holds back) for a held task `blockedSince` ≥ `blocked`
   worked days or a held open pull request with checks failing ≥ `failing` days that no open impediment holds back;
   `set_impediment_state` `resolved` for one reading `readyToResolve`.
   - Attended → ask in chat. A `/loop` tick → one `ask` (`Yes`, `No`) per proposal not yet asked this session, delivered by the
     Manager (local ADR 0094 §9) or read by one `get_answer` per tick, at most 4 for one `ask`, then *needs you* once. No re-ask after a no; apply each yes.
5. **Report** per goal: standing, `landsOn` against due; finished in `last` — `doneInWindow` and its `finished` items; next step — held
   items in progress and not blocked, then each held plan's first `ready` entry in plan order (`get_plan_items`, `status: ["ready"]`) not
   blocked; open impediments, ready to resolve marked. Then what this tick attached, and *needs you*: proposals waiting or
   with `ask` refused, unplaced candidates, refusals; orientation card only when it holds any. `weekly` → full sentences; a quiet `/loop` tick reports per
   `../../resources/standing-session.md#report`.
6. **Pace.** Under `/loop`, end the turn and come back in 1800 s, also while an `ask` waits.
