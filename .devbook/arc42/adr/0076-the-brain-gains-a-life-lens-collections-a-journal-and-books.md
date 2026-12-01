# ADR 0076: The Brain gains a life lens, collections, a journal and books

```meta
date: 2026-12-01
related: [".devbook/arc42/adr/0026-the-brain-is-a-personal-devbook-outside-any-repository.md", ".devbook/arc42/adr/0040-the-brain-is-its-own-bounded-context.md", ".devbook/arc42/adr/0052-the-app-may-write-links-into-a-brain-note-and-move-a-finished-project-note-to-the-archive.md", ".devbook/arc42/adr/0054-clarify-outcomes-follow-gtd-and-each-item-has-one-home.md", ".devbook/arc42/adr/0025-notes-ride-the-task-feed.md", ".devbook/domain/brain/features.md#life-lens", ".devbook/domain/brain/features.md#collections", ".devbook/domain/brain/features.md#filing-an-inbox-note", ".devbook/domain/brain/features.md#books", ".devbook/domain/brain/features.md#journal", ".devbook/domain/brain/domain.md#knowledge-note", ".devbook/domain/brain/domain.md#para-category", ".devbook/domain/inbox/domain.md#journal", ".devbook/domain/inbox/features.md#journal-on-the-phone"]
```

A Brain note may say whether it belongs to work or personal life, and the Brain
mode of the Devbook pane filters every tab by it. The person's own `Work/` and
`Personal/` folders stay where they are. Notes of one `type` gather in a
collection tab wherever they are filed. Notes keep their properties in the
devbook `meta` block. The app may file a note from the Brain's inbox area where
tend-brain suggested. A book is a note with five fields. A journal is one file per
day that the phone writes into through the Inbox, and its task lines reach the
Inbox once a day.

## Status

```meta
```

Accepted, 2026-12-01, by the repository owner after the final check of plan
`brain-lens-journal-books`. Proposed the same day by that plan's first entry
(`adr-brain-lens`). Every section is built. §1's All / Work / Personal lens
filters every Brain tab. §2's lens folders and §3's collections are declared in
`CONVENTIONS.md` and drawn as tabs. §4's `meta` block shows as a Properties
panel, and tend-brain converts front matter to it. §5's **File it** files where
`suggested:` points. §6's Books collection is a shelf. §7's journal is written
on the phone and on the desktop, a phone photo lands beside its line in the
month's `att/` folder, and its task lines reach the Inbox. The
repository owner settled every point below in the design canvas *Brain — PARA,
inbox and books*, and plan `brain-lens-journal-books` built it.

A **local** decision, numbered in the local sequence. Every bare ADR number below
means the local one. Numbered 0076 because an open branch already claims 0075.

It **extends** three records:

- **ADR 0026 §3.** A note may carry a fifth field, `life`, and a `book` note its
  own fields.
- **ADR 0052.** The app may now write a new note from an inbox-area note and move
  the original, as tend-brain does (§5).
- **ADR 0025.** A new Inbox content kind, `journal`, rides the note sync.

It leaves ADR 0054 §1 as it is: a journal's task line becomes an Inbox capture,
and the task it is clarified into lives in the backlog, not in the journal.

## Context

```meta
```

**One Brain holds two lives.** The person keeps work and personal notes in one
folder. Today every tab shows both, and nothing in a note says which it is.

**The person already sorted by life.** Their Brain has top-level `Work/` and
`Personal/` folders from before its PARA areas. Today each shows as a discovered
area, so a person's work projects and their PARA projects sit in two tabs.

**Some notes are a kind, not a place.** A meeting note, a person and a book are
filed under the project or area they concern, but the person also wants to see
all of one kind together.

**Two property conventions.** Notes written by other tools carry YAML `---`
front matter. The Brain is a devbook, whose properties live in a fenced `meta`
block, and the app reads only that.

**Filing is done outside the app.** tend-brain files each inbox-area note: it
writes a copy where the rules say and moves the original to the processed folder.
It records where it would file an undecided note in a `suggested:` field. The
person cannot act on that suggestion from the app.

**A thought during the day has nowhere quick to go.** A capture asks to be
clarified; a note asks for a title. The person wants a timestamped line, on the
phone, and wants the lines that are tasks to reach the Inbox without retyping them.

## Decision

```meta
```

```mermaid
flowchart LR
    P["Phone: a journal line"] -->|"journal Inbox note, one per day (ADR 0025)"| D["Desktop"]
    D -->|"append"| J["journal/YYYY/MM/YYYY-MM-DD.md"]
    J -->|"18:00, or Send to Inbox now: each unsent [ ] line"| I["Inbox capture, linked to the day"]
    J -->|"mark the line sent"| J
    N["Inbox-area note with suggested:"] -->|"File"| C["Copy at the suggested home"]
    N -->|"stamp, move"| A["archive/processed/"]
```

### 1. A note's life is its field, else its folder

```meta
```

A note may carry `life: work` or `life: personal` in its top `meta` block. A note
without the field takes its life from a folder named `work` or `personal`, in any
case, anywhere in its path. The field wins over the folder. A note with neither
has no life and shows under All only.

The Brain mode of the Devbook pane carries an **All / Work / Personal** lens. It
filters every tab, collections included. All is the default.

### 2. Lens folders stay and are not tabs

```meta
```

The person's top-level `Work/` and `Personal/` folders are kept. The app never
migrates, moves or renames them. `CONVENTIONS.md` may list them in a `## Lens`
table, one row per folder with its life value. A folder listed there is a
**lens folder** and is not a tab.

A lens folder's first-level subfolder whose name matches an area's folder merges
into that area's tab, its notes taking the lens folder's life. Every other note
in a lens folder shows under the Areas tab, in a group named after the lens
folder.

### 3. Collections gather notes by type

```meta
```

`CONVENTIONS.md` may declare a `## Collections` table: a name, a note `type`, and
whether the collection is dated. Each collection is a tab after a divider that
follows the area tabs. It lists every note of that `type` wherever it is filed. A
dated collection lists newest first.

The shipped `CONVENTIONS.md` declares four:

| Collection | `type` | Dated |
| --- | --- | --- |
| Journal | `journal` | yes |
| People | `person` | no |
| Meetings | `meeting-note` | yes |
| Books | `book` | no |

### 4. Notes use the devbook `meta` block, never YAML front matter

```meta
```

Every Brain note, a meeting note included, keeps its properties in a fenced
`meta` block. The app does not read YAML `---` front matter: a note that has only
front matter has no fields to the app. tend-brain converts front matter into a
`meta` block in each copy it files, and never changes the original.

### 5. The app may file an inbox-area note where tend-brain suggested

```meta
```

A note in the Brain's inbox area with a `suggested:` field offers **File**. The
press does exactly what tend-brain does: it writes a copy at the suggested home,
then stamps the original and moves it to `archive/processed/`. The suggested home
is the `suggested:` value tend-brain wrote. The app computes none, and a note
without one offers no File.

### 6. A book is a note with five fields

```meta
```

A `book` note carries:

| Field | Holds |
| --- | --- |
| `author` | Who wrote it |
| `series`, `series-index` | Optional: the series and the book's place in it |
| `status` | `read` or `wishlist` |
| `read` | A month, `YYYY-MM`, or a list of months, for a book read more than once |
| `rating` | 1 to 5, only when `status` is `read` |

The body is the person's own note on the book. Nothing else is tracked.

### 7. A journal is one file a day, fed from the phone

```meta
```

A journal day is one file, `journal/YYYY/MM/YYYY-MM-DD.md`, of lines
`- HH:MM <text>`. A line may end with `#work` or `#personal`, and starts with
`[ ]` after its time when it is meant as a task.

The phone writes journal lines into an Inbox note of a new content kind,
`journal`, one per day. It rides the existing note sync (ADR 0025). The desktop
appends each new line to the day's Brain file.

At a time the person sets, 18:00 by default, and when they press **Send to Inbox
now**, every `[ ]` line not yet sent becomes an Inbox capture linked back to the
day. The app rewrites a journal file only to mark a line sent.

## Consequences

```meta
```

Positive:

- **One Brain serves both lives.** The lens hides the other life without a second
  folder.
- **Nothing moves.** The person's `Work/` and `Personal/` folders and every file in
  them stay put.
- **A kind is one tab away.** People, meetings and books gather wherever they are
  filed.
- **A suggestion is one press.** The person files what tend-brain suggested
  without leaving the app.
- **A thought is a line.** The phone journals with no title and no triage, and the
  task lines still reach clarify.

Negative:

- **The Brain has a third writer.** File writes a new note and moves a file, beside
  capture and the link writer of ADR 0052, and the journal appender writes the
  day's file.
- **Front matter is invisible.** A note copied in from another tool shows no fields
  until tend-brain files a converted copy.
- **The Inbox gains a kind.** `journal` is a third kind both sides edit, so the
  phone, the replica and the classifier learn it.
- **A synced folder can meet a conflict copy.** An append or a sent mark on one
  machine can cross an edit on another (ADR 0026 §5).

Neutral:

- **Collections are views.** They move no file and add no area.

## Rejected

```meta
```

- **Migrating `Work/` and `Personal/` into the PARA areas.** It rewrites years of
  the person's filing and breaks every link into it.
- **A lens tab per life.** A tab is an area; a life cuts across every area.
- **Reading YAML front matter beside `meta`.** Two property syntaxes in one Brain,
  and the Brain's database and the devbook check would each need both.
- **The app computing where a note goes.** Filing rules live in the Brain's own
  root files, which tend-brain reads; a second rule engine in the app would drift.
- **Tracking more about a book** (pages, ISBN, cover, progress). The person wants a
  shelf and their own note, not a catalogue.
- **The journal as Inbox captures.** Each line would wait to be clarified, and most
  lines are not actions.

## Verification

```meta
```

Look for tests that show these behaviours:

1. **The field wins.** A note under `Work/` with `life: personal` shows under
   Personal and not under Work.
2. **The folder decides otherwise.** A note under `projects/personal/` without the
   field shows under Personal.
3. **A lens folder is no tab.** A Brain listing `Work/` under `## Lens` has no Work
   tab, and `Work/projects/` merges into the Projects tab.
4. **A collection lists by type.** Every `book` note shows in Books, wherever it is
   filed, and the lens filters it.
5. **Front matter is not read.** A note with only `---` front matter has no fields.
6. **File does what tend-brain does.** The copy lands at `suggested:`, and the
   original is stamped and moved to `archive/processed/`.
7. **A journal line reaches the day's file.** A line typed on the phone is appended
   to `journal/YYYY/MM/YYYY-MM-DD.md` on the desktop.
8. **A task line is sent once.** Send to Inbox now makes one capture per unsent
   `[ ]` line and marks it sent; a second press makes none, and nothing else in the
   file changes.

## History

```meta
```

| Date | Change | Why |
| --- | --- | --- |
| 2026-12-01 | Accepted. The final check found every section built on `main` (plan merged through #2155). | The owner accepted it after the plan's final check. |
| 2026-12-01 | §7's photos reach the Brain: a photo the phone attached under a line's time is copied into the month's `journal/YYYY/MM/att/` folder, named `YYYY-MM-DD-HHmm.<ext>` (then `-2`, `-3` for another of the same minute), and the line is appended ending `![](att/<name>)` after its tags. A photo is linked once a day; one that arrives after its line was appended stays on the Inbox item, since the file is append-only. The desktop entry reads *phone, photo*. | Plan entry brain-lens-journal-books:16 (`journal-photos`), found by the plan review. |
| 2026-12-01 | §7's share target built: the phone's share sheet offers **Journal** beside the capture entry, and a shared text, link or photo becomes a line in today's journal. | PR #2147. |
| 2026-12-01 | §7's past days built: the phone's Journal opens past days from a back control, and a past day takes new lines. | PR #2146. |
| 2026-12-01 | §7's desktop half built: the Brain's Journal collection shows each day's lines, and **Send to Inbox now**, or the set time, sends each unsent `[ ]` line to the Inbox once. | PR #2142. |
| 2026-12-01 | §6 built: the Books collection tab is a shelf of `book` notes. | PR #2141. |
| 2026-12-01 | §1 built: the Brain pane's All / Work / Personal lens filters every tab, collections included. | PR #2139. |
| 2026-12-01 | §4 and §5's suggestion built in tend-brain: it converts YAML front matter to the `meta` block, sets `life:`, writes `suggested:` and files meeting and book notes. | PR #2140. |
| 2026-12-01 | §2 and §3 built: `CONVENTIONS.md` declares the lens folders and the four collections, lens folders are no tabs, and the collections follow the areas after a divider. `someday` moved after `resources` in the PARA default. | PR #2138. |
| 2026-12-01 | §4 shown in the app: a note's top `meta` block is a Properties panel beside it. | PR #2136. |
| 2026-12-01 | §7's phone page built: a Journal tab after Inbox opens on today, with the All / Work / Personal lens, the day's lines as a timeline and a composer whose send stamps the time and writes the line into today's journal item. A photo sent with a line is attached to that item under a name that starts with the line's time; the line names no photo. | Plan entry brain-lens-journal-books:10 (`journal-phone-today`). |
| 2026-12-01 | §7's phone half built: a `journal` content kind rides the note sync, one item a day titled with the day, kept out of the desktop queue; the desktop appends each line its day's file lacks, ending `#phone`, and the file is the record of what arrived. | Plan entry brain-lens-journal-books:9 (`journal-sync`). |
| 2026-12-01 | §5 built: the inbox tab is a clarify queue whose **File it** writes the copy at `suggested:` and moves the stamped original to `archive/processed/`. | Plan entry brain-lens-journal-books:6 (`inbox-clarify`). |
| 2026-12-01 | Proposed: the life lens, lens folders, collections, `meta` over front matter, File, books and the journal. | The owner settled them in the design canvas (plan `brain-lens-journal-books`, entry `adr-brain-lens`). |
