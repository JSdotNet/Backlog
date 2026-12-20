---
name: run-plan-item
description: Run one item of a Backlog import plan that the user pasted into the chat. Invoked directly by the line the Backlog app puts on every entry it copies — "/backlog-tools:run-plan-item entry `<id>`:" with the entry under it — and otherwise whenever a message contains a line beginning "Backlog plan item `", the marker import-plan writes into every prompt entry, or a plan entry that opens with "Title this session `…`" (or the older "Add the plan name `…` to this session's title"), even when the paste comes with no request attached. Establishes first whether the item is still outstanding, so pasting the same item twice never redoes finished work.
---

# Run a Backlog plan item

Open and shape the reply per `../../resources/skill-reply.md`.

The user pasted an entry out of the Backlog app or a plan document: recognize it, establish whether it still needs doing, then do only what remains.
With a `backlog` MCP server in the live tool list (the connector), the entry's status is read from it and reported to it; without one, the paste is the whole input and nothing is reported.

Read `../import-plan/assets/backlog-import-grammar.md`: `## Plan item marker` and `## Entry marker` (the markers' shapes), `## Step numbers` (numbered title, session-name line), `## Sub-item conventions` (the item's `##` headings).

## Workflow

1. **Parse.**
   - Invoked as `entry `<id>`:`, the argument is the entry's stored id, the one the connector is asked for, and the text under it is the entry: title on its first line (`# ` optional), kind per the grammar's `### Reading a pasted entry's kind`.
   - `id:`, the plan tag (`+tag`; a legacy plan may write `#tag`), `repo:` and `after:` come from the metadata line when present, else the plan-item marker; `read_item` answers them too. A bare session-name line yields the tag alone: say so and continue.
   - A `Read first:` line (grammar `## Read-first line`) names the source material; the body is the instructions; `## Setup:`, the devbook reminder and `- [ ]` lines are its steps.
   - A `plan` entry, or the user's own work: say so in one line and stop.
2. **Session and place.**
   - Title the session `<tag>:<n> - <Title>` where the host allows: the session-name line's value, else the tag, a colon and the title as pasted (`<n> - ` included); an unnumbered older entry gets `<tag> - <Title>`.
   - Read `repository` (`owner/name`) off the git remote; every connector call carries it. When the item names another repository, stop and say which.
3. **Still outstanding?** Gather evidence per `resources/outstanding.md`, stopping at the first conclusive answer.
   - **Done**: report the evidence and stop. **Partly done**: list what remains and do only that.
   - **Not started**: continue. **Unsure**: ask before touching anything.
4. **Prerequisites.** Check every `after:` id per `resources/outstanding.md#prerequisites`; one missing → warn and ask whether to proceed.
5. **Do it.**
   - With the connector, `transition` the entry to In progress (already there is fine), then `link_session` with this session's id.
   - Read every `Read first:` reference — each path at its `#anchor`, each URL with the host's tool for it (an artifact by the artifact tool) — and the Devbook chapters `read_item` lists.
   - Then its `#brain:` references per `resources/brain-notes.md`. Name any you could not open; stop when the step needs it.
   - Then the `Setup:` sub-items in order, then the instructions, the way the repository's own instructions say work is done there — the flow its gate names, with its review and validation; this skill adds no execution path.
   - When the environment variable `BACKLOG_UNATTENDED` is `plan` or `orchestrator`, a gate `.devbook/config.json` lists, such as `create-pr`, follows its `unattended` value instead of asking. Personal Validation and every gate the sequencer answers stay as they are: this approves neither.
   - Tick `- [ ]` lines as they land; a sub-item's status line has no connector tool, so it stays for the person.
6. **Answer the notes** the change leaves open, with the connector, per `resources/close.md#notes`.
7. **Close.**
   - Do the devbook reminder through the repository's devbook skills.
   - Report `(tag, id)`, what was done, and the evidence behind anything skipped as done. Keep a gate handoff's prose to `../../resources/chat-reports.md`.
   - Update the entry per `resources/close.md#entry`; without the connector, say its status, sub-items and pull request link are set in Backlog by hand.

## Guardrails

- Re-pasting is expected: report finished work with its evidence and leave it as it is.
- Run a `task`, `test` or `plan` entry, or open a pull request, only when the person asks; mark an entry done only once its pull request merged into the default branch or a plan integration branch.
