---
name: import-plan-entries
description: What import-plan writes into each entry beyond the grammar — kinds, body order, the metadata line, the closing review and sign-off — and the checks a finished plan passes.
---

# Writing the entries

Shapes, tokens and line formats are `../assets/backlog-import-grammar.md`'s; this file adds what the
grammar leaves to the writer.

## Kinds

- **`prompt`** is the default: the user prefers work an AI session runs. A step is a `task` or
  `test` only as the closing sign-off, or when interview round two offered it to an AI session and
  the user kept it.
- **`task`**: work only the user can do even with access they could grant — an action in an
  account or on a machine no session reaches, or the sign-off. A decision is asked in the
  interview, never written as a task.
- **`test`**: a hand check of landed work, where the source asks for manual acceptance or
  exploratory testing. Draft it first as a QA prompt: a session starts the application the way
  the target repository says, drives the scenarios in a browser or harness, and captures evidence
  of each pass.
- Work that needs a prompt and a manual step splits per the grammar's `## Entry kinds`.

## The `plan` entry

Per the grammar's `## Two levels`: titled with the plan subject; the `+tag`; `repo:` per target
repository; the `*priority` the source implies; `due:` only for a stated date; a
`devbook:#brain:<path>` token for a Brain note source; nothing else.

## A prompt

Body lines in this order:

1. The marker (grammar `## Plan item marker`), derived from the metadata line so the two agree.
2. The session-name line (grammar `## Step numbers`).
3. The `Read first:` line (grammar `## Read-first line`): the exact sections this step
   implements, shows or depends on, and every design or artifact its work must match, plus
   `devbook:` tokens on the metadata line for the same chapters. Leave it out only for inline
   notes, and write what the step needs from them into the instructions.
4. The instructions, concise:
   - Write every interview answer the step depends on as a settled fact: the chosen option, the
     exact name, value or wording.
   - Take a figure about the source material (rows, bullets, files, chapters) from a command run
     while writing the plan, and name that command; state none a command cannot produce.
   - The prompt runs to the end; its only stops are the target repository's own gates, and when a
     pull request opens is that process's decision, so the prompt names no pull request.
5. `## Setup: …` sub-items and the devbook reminder, per the grammar's `## Sub-item conventions`.

## A task or test

- Shaped per the grammar's `## Entry kinds`, its body addressed to the user: what to do and what
  done looks like; for a test, what to exercise, a `- [ ]` line per check, `after:` on every
  prompt whose work it checks.
- One that checks or acts on what the source describes opens with the `Read first:` line.
- Every one but the sign-off ends with `Kept manual: <reason>`, in the user's words.

## Every step's metadata line

The type; `!ready` (order is `after:`'s); `effort:<points>` from sizing; `repo:` on every step — a
prompt per repository it changes, a task or test per repository its work is in, on or for, and
every target repository when it concerns none in particular; `id:<slug>` from the title, reused
verbatim on regeneration; `after:<id>` per prerequisite, across repositories and kinds; the
`+tag`; and only the `*priority`, `@area` or `due:` the source implies.

## Closing entries

Last in every step-level plan, in this order, however small the plan:

- **Review prompt**, `Review the <plan subject> plan for anything missed`: `id:review-plan`;
  `after:` each leaf step (every step transitively, tasks and tests included, never the `plan`
  entry); `repo:` per target repository. Marker and session-name line, then a `Read first:` line
  naming all the source when it has an address; no devbook reminder. Its body: read the source
  against what landed — every entry done, nothing dropped, deferred or half-finished — and file
  anything outstanding as a new entry with the `backlog` server's `create_item`, its metadata
  line written like a step's with every token in its own backticks (bare tokens are refused),
  carrying the plan's `` `+tag` `` and a new `` `id:<slug>` ``.
- **Sign-off task**, `Sign off the <plan subject> plan`: `id:sign-off-plan`, `after:review-plan`,
  `effort:1`, `repo:` per target repository. Its body: read the review's outcome and confirm the
  plan complete, or pick up the follow-up entries it wrote; where the plan landed on a plan
  branch, merging the closing pull request linked on it is the confirmation.

## Checks

The review view's Checks mirror these; every one passes before the plan is shown.

- It opens with one `plan` entry carrying exactly one `+tag` and no `effort:` (roadmap level:
  `plan` entries only); every entry's body precedes its `##`/`- [ ]` sub-items.
- Every step is `prompt`, `task` or `test`, titled `<n> - <Title>` numbered in document order,
  with `!ready`, `effort:`, `id:`, at least one `repo:` and the `+tag`; every prompt opens with
  the marker, the session-name line, then `Read first:` when the source has an address.
- Every prompt holds only AI work and settled facts: no `Manual:` sub-item or "ask the user to…",
  no "confirm with", "decide whether", `TBD` or choice between options, no pull request
  instruction. Every task or test holds only the user's work.
- Every task or test but the sign-off was offered in round two and carries `Kept manual:`.
- `after:` expresses the order, across repositories and into tasks, within one level; the last
  two entries are the review, on every leaf, and the sign-off, on the review.
- A plan made from a Brain note carries its `devbook:#brain:` token on the `plan` entry and on
  every step built on it, and its address in those steps' `Read first:` lines.
