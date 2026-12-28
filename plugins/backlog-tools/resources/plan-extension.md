---
name: plan-extension
description: Where a skill reads devbook's plan format, and what Backlog adds to it — what Import does with a plan, the plan item line, session title line, ticket line, Brain notes line and entry line, `#brain:` addresses, and the tokens only Backlog reads. Read by execute-plan, which writes the lines into a step's brief, by run-plan-item, which reads them, and by final-check and catch-up.
---

# Backlog's extension of a plan

The plan format is `devbook.plan@1`: entries, metadata line, order, identity, `Read first:`,
sub-items. This file holds only what Backlog adds to it, and nothing here changes how that format
reads a plan. The `devbook` plugin's `plan-write` writes a plan and its `plan-check` checks a
finished one. Backlog's `final-check` follows `plan-check` and adds the session's artifacts.

## The plan format

It is the `devbook` plugin's `resources/plan.md`, from release 1.51.0 on. Read it at the first of:

1. `../../../../jsdotnet-devbook/devbook/<version>/resources/plan.md` from this file's folder, the
   newest version folder, where the host installed both plugins.
2. `resources/plan.md` of the `devbook` plugin wherever else the host keeps its plugins.

A repository that adopted devbook 1.51.0 also holds the reader:
`node .devbook/_tools/devbook-meta/plan.mjs <file> --json` answers a plan file's entries.

With neither the page nor the reader, a plan from the `backlog` MCP server still runs, since the app
has read its metadata lines, and so does a single pasted step. A plan file does not: say to install
`devbook` 1.51.0 or newer, and stop.

| Addition | Where it stands | Who writes it |
| --- | --- | --- |
| [Plan item line](#plan-item-line), [session title line](#session-title-line) | A `prompt` step's body | `execute-plan` in the brief; an older plan's stored step already carries them |
| [Ticket line](#ticket-line) | A step's or `plan` entry's body | The plan's writer; `execute-plan` in the brief |
| [Brain notes line](#brain-notes-line) | A step's brief | `execute-plan` alone |
| [Entry line](#entry-line) | Above a copied step | The Backlog app; `execute-plan` in the brief |

A plan from devbook's `plan-write` carries none of the lines, which is a complete plan: a step runs
without them.

## What Import does with a plan

The app's side, which the format leaves to its reader:

- **A step** becomes a task. A `repo:` name Backlog does not know is registered. Its `devbook:`
  tokens become the task's Devbook references and leave the text, so a copied step names its chapters
  only on its `Read first:` line.
- **A `plan` entry** becomes the Roadmap Item with its tag, never a task, and the item gathers the
  steps that carry the tag. Without exactly one `+tag` it is skipped and reported. An unknown
  `repo:` is held as written, `due:` is the item's end, the body its notes, and each `devbook:` a
  Knowledge Ref, set only when Import creates the item.
- **An `after:`** that names nothing in the document is read as a stored entry; one that names only
  the other level is dropped and reported. A circle among `plan` entries refuses every
  `plan` entry of the document; the steps are still written.
- **Refused whole:** a document with two steps of one `id:`, or with a `devbook:` value that names no
  page. Another application's `#` address is left out instead.
- **A new version** of a plan, the same tag brought in again, replaces its `draft` and `ready` steps,
  the ones it no longer lists included. A replaced step that states no status keeps the status it
  had, matched by its `id:`, so one held at `draft` stays held until a version writes `!ready`. An
  `in-progress` step is updated in place, matched by its `id:`, and keeps its Devbook references
  unless the new version names some; a `done` or `archived` one stays as it is. A Roadmap Item is updated by its tag and never deleted.
- **A legacy plan** may write its tag `#tag`; `+tag` is what a plan writes now.

The `backlog` MCP server's `import_plan` brings in the same document without the dialog. It takes the
whole plan each time, and differs from the dialog in four ways:

- **In place.** A `draft` or `ready` step already held is matched by its plan and `id:` and updated
  under its own entry id. Without a stated status it keeps the one it had.
- **Archived, not deleted.** A `draft` or `ready` step the document leaves out is archived, so never
  send part of a plan: to add a step, add it to the document and send it whole. A step archived this way is not
  revived when a later version lists it again: the answer names it as skipped.
- **Nothing it could not match again.** The whole document is refused for a step without a title, an
  `id:` or exactly one `+tag`, a metadata line without its backticks, or a code block that is not closed. So it is
  for a step the backlog already holds without an import, such as one filed by `create_item`: leave that
  step out, or give it another `id:`. A legacy plan with a bare `#tag` goes through the dialog, and so
  does a plan the dialog filed under another tag its steps share: the refusal names that plan.
- **No new repository.** An unknown `repo:` on a step refuses the whole document.

A status the document states is applied, to an `in-progress` step too. Leave the status out of a step
that is already held, unless the change is the status.

## Sub-items of a prompt

The format makes a `##` heading a sub-item and gives no title a meaning. In a `prompt`, `plan-write`
and older plans write two that `run-plan-item` acts on:

- `## Setup: <what>`, ahead of every other sub-item: what the repository needs before the
  instructions make sense, done first.
- `## Update <repository>'s own devbook once this prompt lands`, last: the devbook reminder.

A `task` or `test` has neither, and work only a person can do is a step of its own, never a sub-item
of a `prompt`.

## Lines execute-plan adds

`execute-plan` writes these into the step's brief, between the entry text's metadata line (its title,
when it has none) and the rest of the body, a blank line around each, in this order:

1. The **plan item line**, from the step's plan tag, `id:`, `repo:` and `after:`. A stored `after:`
   holds a backlog id: write the `planItemId` `get_plan_items` answers for it, or the backlog id
   when it has none. A step without an `id:` gets no plan item line.
2. The **session title line**, from the plan tag and the step's title.
3. The **ticket line**, with the step's ticket per `repository-conventions.md`; none when it has no
   ticket.
4. The **Brain notes line**, with every `#brain:` reference the step or its roadmap item holds and
   the step's body does not name; none when nothing is left. The step's are its `devbook:` tokens and
   `read_item`'s `devbookReferences`. The roadmap item's are the `knowledgeRefs` of the
   `get_planned_work` item whose `tag` is the plan's without `+`, or, from a plan file, the
   `devbook:` tokens of its `plan` entry.

- **Never twice.** Leave out each line the step's body already carries, in its older spelling too.
  The step's own line wins, even where its value differs.
- **The brief only.** The step's own text goes into the brief as written, and the stored step and
  the plan file stay untouched: no connector call or file edit writes a line back.

A step as `plan-write` wrote it, and the same step in its brief:

```markdown
# 2 - Add the export command
`prompt` `!ready` `+export` `id:add-command` `after:reserve-publisher` `repo:acme/desktop` `effort:5`

Read first: `.devbook/domain/export/features.md#export-command`.

Add the command to the palette.
```

```markdown
# 2 - Add the export command
`prompt` `!ready` `+export` `id:add-command` `after:reserve-publisher` `repo:acme/desktop` `effort:5`

Backlog plan item `add-command` of plan `export` for `acme/desktop`, after `reserve-publisher` — run it with the `run-plan-item` skill.

Title this session `export:2 - Add the export command` before you start.

Ticket: ACME-12

Brain notes: `#brain:projects/export.md`.

Read first: `.devbook/domain/export/features.md#export-command`.

Add the command to the palette.
```

## Plan item line

Restates a step's plan tag, `id:`, `repo:` and `after:` in its body, because the app's copy button
hands over the title and the body, never the metadata line:

```
Backlog plan item `<id>` of plan `<tag>` for `<repo>`[, `<repo>`…][, after `<id>`[, `<id>`…]] — run it with the `run-plan-item` skill.
```

- Clauses in exactly that order; the `after` clause is omitted when the step waits on nothing.
  `(tag, id)` is the pair Backlog matches an entry by across plan versions.
- The tag is written bare, not as `+tag` or `#tag`: the parser scans a sigil in body prose as a tag.
- It is prose with backtick values in it. A body line of backtick tokens alone would be read as a
  metadata line once a copied step is pasted back into Backlog.
- Older plans name the skill `backlog-run-plan-item` here; that spelling is still recognized.

## Session title line

```
Title this session `<tag>:<n> - <Title>` before you start.
```

The bare plan tag, a colon, then the step's title exactly as written, number included. Plans written
before numbering carry ``Add the plan name `<tag>` to this session's title before you start.``; that
line is still recognized.

## Ticket line

Optional, and only when the source or the request states a ticket; nobody makes one up. One body line
of its own, on the `plan` entry for the whole plan or on a step to override it:

```
Ticket: <value>
```

It is prose, not a token: Backlog stores it as text and knows no tracker. `execute-plan` fills
`{ticket}` with it, per `repository-conventions.md`.

## Brain notes line

```
Brain notes: `#brain:<path>[#anchor]`[, `#brain:<path>[#anchor]`…].
```

A line of its own rather than an addition to `Read first:`, which stands at most once and is the
step's own text. `run-plan-item` reads its notes the same way.

## Entry line

The app puts it above every step its copy button hands over, a `task` or `test` included. No plan
holds it, because it names the **stored** id, never the `id:` slug:

```
/backlog-tools:run-plan-item entry `<id>`:
<Title>

<body>
```

- It is a slash command, so a paste that opens with it invokes `run-plan-item` with everything under
  it. The title follows on the next line, no blank line between.
- The id is the only value it carries. The plan, the repositories and the dependencies are the
  connector's to answer; without one, only a plan item line has them.
- Older copies open with `/backlog-tools:backlog-run-plan-item`; the hook and the run reader still
  recognize it.

## Reading a pasted step's kind

The first that answers:

1. **The step's metadata line**, a backtick line directly under the title. One under a `##` or `###`
   heading is that sub-item's status line, and its `task` word says nothing about the step.
2. **`read_item`**, by the id on the entry line.
3. **A plan item line or session title line** in the body: a `prompt`.
4. **None of them**, a copied step without the lines and no connector: a `Kept manual:` line, or a
   body asking for what only a person can do, is the user's own work; anything else is run as a
   `prompt`, and the report says that was assumed.

A `plan` is a roadmap item that Import brings in, never run: its steps are what to paste. A `task` or
`test` is the user's own work.

## Brain note address

A note in the person's Brain is no repository file, so it has an address of its own (local ADR 0092
§1 and §13, `.devbook/domain/brain/features.md#mcp-brain-scope` in the Backlog product repository):

```
#brain:<path from the Brain's root>[#anchor]
```

- The path runs from the Brain's root — `#brain:projects/sync.md` — never under a dot-folder and
  never out of the folder. The prefix is matched without regard to case; write it lower-case, the
  spelling a task's Devbook reference is stored in.
- It is `#brain:`, never a bare `brain:`, which a repository could be called; no repository name
  holds a `#`.
- It goes where a chapter goes: `devbook:#brain:<path>` on a step's metadata line becomes one of the
  task's Devbook references, on a `plan` entry the roadmap item's Knowledge Ref; in a `Read first:`
  or Brain notes line it is `` `#brain:<path>` ``.
- In body prose it is always in backticks. Bare, after a space, `#brain` is scanned as a general tag.
- It resolves only for the Brain's owner, from their own Brain; for anyone else, and where no Brain
  is set, it reads as unresolved, never as an error. An assistant reads the note with the knowledge
  read tool, `repository` `#brain` and the path without its prefix.
- A plan made from a note carries `devbook:#brain:<path>` on its `plan` entry and on every step built
  on the note, and names the address on those steps' `Read first:` lines. Whoever writes it reads the
  note as above, or takes its text from the person where no Brain answers. It copies from the note only
  what a step needs: the note is the person's own, and a plan's text reaches every reader of the
  backlog.
- Import never writes into the note. The plan's Roadmap Tag reaches the note's `roadmap` list only
  when the person writes it there (local ADR 0092 §11).

## Tokens only Backlog reads

Each stands on the metadata line in its own backticks; a devbook reader ignores it, and a plan is
complete without any.

| Token | States |
| --- | --- |
| `idea` | A type Backlog holds, which no plan writes |
| `@<slug>` | Area |
| `#<slug>`, `#@<slug>` | A general tag, a context |
| `due:`, `remind:`, `repeat:` | Due date, reminder, recurrence |
| `myday:`, `at:`, `for:` | My Day date, agenda start and length |
| `started:`, `completed:`, `blocked:` | The dates the app writes for those moments |
| `waiting:`, `followup:` | Who the task waits on, and when to follow up |
| `files:`, `view:` | An attached folder or archive; a retired view preference |
| `devbook:#brain:<path>` | A [Brain note](#brain-note-address) as the chapter reference |

The values of the scheduling tokens are
`.devbook/design/content-editing.md#scheduling-and-dependency-tokens` in the Backlog product
repository. Of these a plan writes `@`, `#`, `due:` and `devbook:#brain:` alone.
