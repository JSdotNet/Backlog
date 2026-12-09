# Domain

```meta
type: domain
```

## Knowledge Note

```meta
type: aggregate
related: [.devbook/domain/work/domain.task.md#task, .devbook/arc42/08-crosscutting-concepts.md#shared-data-types, .devbook/arc42/adr/0076-the-brain-gains-a-life-lens-collections-a-journal-and-books.md, .devbook/arc42/adr/0026-the-brain-is-a-personal-devbook-outside-any-repository.md, .devbook/domain/brain/domain.md#brain, .devbook/domain/brain/domain.invariants.md#knowledge-note]
aliases: [KnowledgeNote, Brain note]
```

**Knowledge note lifecycle**

```mermaid
stateDiagram-v2
    [*] --> Created : Routed To Brain from the Inbox, or captured in the Brain
    Created --> Organized : Moved out of the inbox area into another area
    Organized --> Linked : Linked to tasks or other notes
    Linked --> Organized : Links updated
    Organized --> Archived : Note no longer active
    Linked --> Archived : Note no longer active
    Archived --> Organized : Restored
```

The lifecycle states (Created, Organized, Linked, Archived) are workflow phases, not a stored enum field. The persisted state is the note's area, its `PARA Category`. A note in the Brain's inbox area (`_inbox` under the PARA default) is Created, and one in its archive area is Archived. A Brain that declares its own areas without an archive area has no Archived state.

An organized unit of project knowledge stored as Markdown, and the boundary for its own organization and links. Its rules are in [its invariants](domain.invariants.md#knowledge-note).

A Knowledge Note lives in the [Brain](#brain) as one Markdown file, a devbook chapter like any other. It keeps the devbook `meta` block and `annotation` fences (local ADR 0016) and adds three fields to the block (local ADR 0026). Local ADR 0054 adds an optional fourth, `review`, read from the top block only:

| Field | Holds | Value object |
|---|---|---|
| `para` | The note's area, derived from its top folder; written only to override it. | [PARA Category](#para-category) |
| `repos` | The repositories a project note concerns. Project notes only. | [Project Ref](#project-ref) |
| `tasks` | The tasks the note links to. | [Task Link](#task-link) |
| `review` | An optional `YYYY-MM-DD` the weekly review reads, to look at the note again. The Brain's database keeps it as written. The app answers which notes' dates have come, today over `list_brain_reviews`, and a value that is no date is a warning beside them. The app never writes it. | none |
| `life` | Optional: `work` or `personal`, which the life lens filters by; else derived from the note's path (local ADR 0076 §1). | [Life](#life) |

The fields live in the note's fenced `meta` block only. YAML `---` front matter is not read: a note with only front matter has no fields to the app (local ADR 0076 §4). A note's `type` puts it in a [Collection](#collection); a [Book](#book) adds fields of its own.

The file is the note. What the app derives from it stays out of the folder ([Nothing derived lands in the folder](requirements.md#requirement-nothing-derived-lands-in-the-folder)). The folder's own sync carries the note between machines, not the task feed, which tells it apart from an Inbox [Note](../inbox/domain.md#note) (local ADR 0025). An Inbox Note waits for triage, and triaging it **To Brain** makes a Knowledge Note of it.

As any devbook chapter, a note may also carry the two [planning fields](../devbook/domain.md#shared-value-objects), an Effort and a `roadmap` list. Devbook registers and owns them; the Brain only writes them.

The person and their agent write the note, and the pane saves the person's own edits. Of its own accord, the app changes an existing note in two ways only (local ADR 0052):

- **A link.** [Cross-Linking](#cross-linking) appends a task id to the `tasks` field, or a [Roadmap Tag](../work/domain.plan.md#roadmap-tag) to the `roadmap` list ([Only the two lists change](domain.invariants.md#invariant-only-the-two-lists-change)).
- **An archive move.** When the plan a project note names in its `roadmap` list is done, the person may press to move the note's file into the Brain's archive area. The move changes no byte inside the file, and a Brain without an archive area gets no offer.

The aggregate has no independently identified child entities; `Project Ref`, `Tag` and `Task Link` are value objects owned by the root.

### Project Ref

```meta
type: value-object
aliases: [ProjectRef, repo_id]
```

A scope link to a project/repo: `repo_id` and `project_name`. Equality is by value. A note may be scoped to any number of projects or repositories, none included.

### Task Link

```meta
type: value-object
aliases: [TaskLink, task_id]
```

A link from a note to one Task, by the task's stored id. A note writes it as one value of its `tasks` field, and the id is a GUID. [A task link is the task's id](requirements.md#requirement-a-task-link-is-the-tasks-id) says how it is read. A value that is no GUID links no task, and the note lists it as written.

A Task Link is not an address and not an edge. The Brain's database keeps a note's `tasks` values on the note's own node, as written. The app reads them from there both ways: the tasks a note names, and the notes that name a task. A task's record carries no note.

A Task Link is written into the note, either by the person or their agent, or by [Cross-Linking](#cross-linking) when the app makes a task from the note ([A present value is not added again](domain.invariants.md#invariant-a-present-value-is-not-added-again), local ADR 0052).

### Tag

```meta
type: value-object
```

A `#keyword` for cross-cutting discovery (e.g. `#architecture`, `#performance`). Equality is by canonical `name`.

It is **this context's own** vocabulary: a person invents a `#keyword` to find notes across projects later, and it means what they use it to mean. It is not a [Roadmap Contribution](../devbook/domain.md#roadmap-contribution).

### PARA Category

```meta
type: value-object
aliases: [PARACategory, Brain area, para]
related: [.devbook/arc42/adr/0026-the-brain-is-a-personal-devbook-outside-any-repository.md, .devbook/arc42/adr/0054-clarify-outcomes-follow-gtd-and-each-item-has-one-home.md, .devbook/arc42/adr/0076-the-brain-gains-a-life-lens-collections-a-journal-and-books.md, .devbook/domain/brain/features.md#brain-folder-setup]
```

The area a note is organized under: one top folder of the [Brain](#brain), shown as one tab. The list is open, with two parts:

- the **declared areas**: those the Brain's `CONVENTIONS.md` declares, each with its name, folder and place in the tab order, or the PARA set when it declares none;
- the **discovered areas**: every other top folder that holds at least one note anywhere below it, named after its folder, with no `Holds`.

A dot-folder is never an area, and [a note sits in one area](domain.invariants.md#invariant-a-note-sits-in-one-area). Equality is by folder name. Local ADR 0026 records why the folders on disk decide the areas and `CONVENTIONS.md` only adds to them.

`CONVENTIONS.md` declares the areas under a heading named `Areas`, at any level. It writes them as a table with a `Folder` column (optionally `Area` or `Name`, `Holds` and `Order`) or as a list. A list item names the folder in backticks.

Which declarations count is [An area is one plain folder, declared once](domain.invariants.md#invariant-an-area-is-one-plain-folder-declared-once), and their order is [Declared areas keep the order written](domain.invariants.md#invariant-declared-areas-keep-the-order-written). A declared area keeps its tab while its folder is empty or missing, so a capture always has a target.

The discovered areas follow the declared ones, by folder name ([Discovered areas follow the declared ones](domain.invariants.md#invariant-discovered-areas-follow-the-declared-ones)).

`CONVENTIONS.md` lists the folders that are never areas under a heading named `Ignore`. It writes them as list items naming the folder in backticks or bare, or a table with a `Folder` column. An ignored folder stays out even when `Areas` declares it ([An ignored folder is never an area](domain.invariants.md#invariant-an-ignored-folder-is-never-an-area)). Markdown files at the Brain's root, such as `README.md` and `CONVENTIONS.md`, belong to no area.

When `CONVENTIONS.md` declares no areas, the PARA set applies ([The areas are the declared ones, then the discovered ones](requirements.md#requirement-the-areas-are-the-declared-ones-then-the-discovered-ones)), in this order:

- `_inbox`: notes not yet filed; where a capture lands.
- `projects`: active work with a goal and a deadline.
- `someday`: possibilities not committed to (local ADR 0054).
- `areas`: ongoing responsibilities without a deadline.
- `resources`: reference material and collected knowledge.
- `people`: notes about the people the work involves.
- `journal`: dated entries.
- `archive`: inactive notes preserved for future search.

The Inbox's Someday decision files into `someday` ([The PARA default holds someday after projects](requirements.md#requirement-the-para-default-holds-someday-after-projects), local ADR 0054).

A top folder `CONVENTIONS.md` lists in its `## Lens` table is a [lens folder](#lens-folder), not an area. Its first-level subfolder named like an area's folder belongs to that area; its other notes are grouped under the `areas` area by the lens folder's name (local ADR 0076 §2).

The name stays *PARA Category* because PARA is the default vocabulary a person starts from. A Brain with its own areas still files one area per note.

### Note Source

```meta
type: enum
```

Origin of the note: `inbox` (routed **To Brain** from triage), `manual` (written in the Brain, through the pane's **Capture** or an assistant's capture over MCP), or `import`.

### Life

```meta
type: enum
related: [.devbook/arc42/adr/0076-the-brain-gains-a-life-lens-collections-a-journal-and-books.md, .devbook/domain/brain/features.md#life-lens]
aliases: [life, life lens]
```

Which of the person's lives a note belongs to: `work` or `personal`. A note's `life` field sets it. Without the field, a folder named `work` or `personal`, in any case, anywhere in the note's path sets it, and a [lens folder](#lens-folder) sets its own value. The field wins over the folder. A note with neither has no life and shows under All only.

### Collection

```meta
type: value-object
related: [.devbook/arc42/adr/0076-the-brain-gains-a-life-lens-collections-a-journal-and-books.md, .devbook/domain/brain/features.md#collections]
aliases: [collection, Collections]
```

A view of every note of one `type`, wherever it is filed: a name, the note `type`, and whether it is dated. `CONVENTIONS.md` declares the collections in a `## Collections` table, in tab order. The shipped default declares Journal (`journal`, dated), People (`person`), Meetings (`meeting-note`, dated), Books (`book`) and Events (`conference-session`, dated). A collection is not an area: it owns no folder and moves no file.

## Cross-Linking

```meta
type: domain-service
related: [.devbook/domain/work/domain.task.md#task, .devbook/domain/work/domain.plan.md#roadmap-tag, .devbook/arc42/adr/0052-the-app-may-write-links-into-a-brain-note-and-move-a-finished-project-note-to-the-archive.md, .devbook/domain/brain/domain.invariants.md#cross-linking]
```

Cross-Linking writes a link from a Knowledge Note to a Task or a plan into the note. When the app makes a task from a note, the service appends the task's id to the note's `tasks` field. For a plan, it appends the plan's [Roadmap Tag](../work/domain.plan.md#roadmap-tag) to the `roadmap` list (local ADR 0052). It is a service because the link crosses two contexts: the note is the Brain's, and the task or plan it names is not.

The service only appends, and only to those two lists ([Only the two lists change](domain.invariants.md#invariant-only-the-two-lists-change)). A missing field is added as the last line of the block. Its rules are in [its invariants](domain.invariants.md#cross-linking).

It is a second writer beside capture, which only creates notes ([local ADR 0052 §6](../../arc42/adr/0052-the-app-may-write-links-into-a-brain-note-and-move-a-finished-project-note-to-the-archive.md#6-capture-stays-create-only-and-the-link-writer-is-a-second-port)). Removing or reordering a link stays the person's edit to the note.

Invocation semantics: invoked when the app makes a task or a plan from a note. [An unparsable block is not written](domain.invariants.md#invariant-an-unparsable-block-is-not-written), and the caller is told why.

## Ubiquitous Language

```meta
type: ubiquitous-language
```

### Brain

```meta
type: term
aliases: [Brain, Second Brain, SecondBrain, brain scope, Brain scope]
related: [.devbook/arc42/adr/0026-the-brain-is-a-personal-devbook-outside-any-repository.md, .devbook/arc42/adr/0027-the-brain-is-a-scope-beside-the-repositories.md, .devbook/arc42/12-glossary.md#terms, .devbook/domain/brain/features.md#brain-scope]
```

The person's own notes: one devbook-shaped folder per user, outside every repository, whose [Knowledge Notes](#knowledge-note) are organized under its [areas](#para-category). Those are the ones its `CONVENTIONS.md` declares, then every other top folder that holds a note. The app builds its database into its own storage, never into the folder. It names its own bounded context (local ADR 0040). *Second Brain* is an alias: until 2026-09-15 it named the whole Devbook context, and now means only the person's own notes.

**Brain** is also the scope of everything filed against no repository: the first chip of the header's repository scope. Pressed, it narrows every view that reads the scope to the tasks with no repository, and opens the Brain in the Devbook pane. Both senses are one person's own things, work with no repository and notes outside every repository, which is why they share a name. Where the scope is stored, Brain is the empty string, a value no repository alias can take.

### Lens folder

```meta
type: term
aliases: [lens folder, Work folder, Personal folder]
related: [.devbook/arc42/adr/0076-the-brain-gains-a-life-lens-collections-a-journal-and-books.md, .devbook/domain/brain/features.md#life-lens]
```

A top folder of the person's Brain, such as `Work/` or `Personal/`, that `CONVENTIONS.md` lists in its `## Lens` table with a [life](#life) value. It is kept as the person made it and never migrated, and it is no tab: its notes show in the area tabs with its life (local ADR 0076 §2).

### Book

```meta
type: term
aliases: [book, book note, Books]
related: [.devbook/arc42/adr/0076-the-brain-gains-a-life-lens-collections-a-journal-and-books.md, .devbook/domain/brain/features.md#books]
```

A [Knowledge Note](#knowledge-note) of `type: book`. Its `meta` block carries `author`, an optional `series` and `series-index`, `status` (`read` or `wishlist`), `read` (a `YYYY-MM` month or a list of them), `rating`, 1 to 5, only when read, and an optional `cover`. A cover is an image path relative to the note that stays inside the Brain, or an http(s) URL. Its body is the person's note on the book.

### Meeting note

```meta
type: term
aliases: [meeting note, meeting-note, Meetings]
related: [.devbook/arc42/adr/0076-the-brain-gains-a-life-lens-collections-a-journal-and-books.md, .devbook/domain/brain/features.md#meetings, .devbook/domain/inbox/domain.md#meeting]
```

A [Knowledge Note](#knowledge-note) of `type: meeting-note`. Its `meta` block carries `life`, `date`, `customer`, `attendees` and `tasks`, the tasks made from it. Its body holds Summary, Decisions, Open questions, Actions as `- [ ]` items and the notes as taken under Raw notes. It is **to process** while it sits in the inbox area and **processed** once filed anywhere else. An Inbox [Meeting](../inbox/domain.md#meeting) is an item on the phone, not this note.

### Person note

```meta
type: term
aliases: [person note, People]
related: [.devbook/arc42/adr/0076-the-brain-gains-a-life-lens-collections-a-journal-and-books.md, .devbook/domain/brain/features.md#people, .devbook/domain/brain/domain.md#meeting-note]
```

A [Knowledge Note](#knowledge-note) of `type: person`, about one person the work or life involves. Its heading is the person's name, and its `meta` block carries `role`, `organisation` and `life`. Its body holds the Brain owner's own notes on them. A [meeting note](#meeting-note) names the person in its `attendees`; that name is not a person note until one is written.

### Conference note

```meta
type: term
aliases: [conference note]
related: [.devbook/domain/brain/features.md#events, .devbook/domain/brain/domain.md#conference-session, .devbook/domain/events/domain.md#knowledge-event]
```

A [Knowledge Note](#knowledge-note) of `type: conference`, about one conference the person attended. Its heading is the conference's name, and its `meta` block carries `event`, the slug its sessions name, `location`, `start` and `end`, both dates, and `life`. Its body holds the person's own outline, such as the sessions per day. Without `event`, its slug is its file name without `.md`. It is a file the person writes, not the Events context's [Knowledge Event](../events/domain.md#knowledge-event), and neither names the other.

### Conference session

```meta
type: term
aliases: [conference session, conference-session, session note]
related: [.devbook/domain/brain/features.md#events, .devbook/domain/brain/domain.md#conference-note]
```

A [Knowledge Note](#knowledge-note) of `type: conference-session`, about one session the person attended or means to watch. Its heading is the session's title, and its `meta` block carries `event`, the slug of its [conference note](#conference-note), `date`, `time` as `HH:MM`, `room`, `speaker`, `status` and `life`. `status: watch-later` marks a session still to watch. Its body holds three sections:

- `## Notes`, the person's notes;
- `## Slide photos`, images relative to the note, such as `![Slide 1](<slug>/slide-01.jpg)`;
- `## Slides and links`, a list whose links named *Recording…* and *Session page* the Events view opens.

### Journal day

```meta
type: term
aliases: [journal day, journal line, journal file]
related: [.devbook/arc42/adr/0076-the-brain-gains-a-life-lens-collections-a-journal-and-books.md, .devbook/domain/brain/features.md#journal, .devbook/domain/inbox/domain.md#journal]
```

One day's journal: a Brain file `journal/YYYY/MM/YYYY-MM-DD.md` of lines `- HH:MM <text>`. A line may end `#work` or `#personal`, and ends `#phone` when the phone wrote it. A line meant as a task starts `[ ]` after its time, and `[>]` once that task was sent. A line the phone sent a photo with ends, after its tags, with an image link to the photo's copy in the month's `att/` folder, `![](att/YYYY-MM-DD-HHmm.jpg)`. The desktop appends the lines the phone wrote into the day's Inbox [journal](../inbox/domain.md#journal) note. A `[ ]` line, once sent, becomes an Inbox capture, and the file changes only to mark it sent (local ADR 0076 §7).

### Repo link

```meta
type: term
aliases: [repo link, RepoLink, From your Brain]
related: [.devbook/arc42/adr/0027-the-brain-is-a-scope-beside-the-repositories.md, .devbook/domain/brain/features.md#repo-links-and-backlinks]
```

A link from a Brain note into a repository devbook, written `repo:<alias>/<devbook path>[#slug]` in the note's `related` or body. It runs one way: a repository devbook never links into a Brain. Its reverse is the **From your Brain** list, the Brain notes a repository chapter shows as linking to it. Who sees that list, and what reading it writes, is [Backlinks reach only the owner and write nothing](requirements.md#requirement-backlinks-reach-only-the-owner-and-write-nothing).
