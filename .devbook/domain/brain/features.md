# Features

```meta
type: features
```

> What the Brain lets a person do, in business language.

## Knowledge capture

```meta
type: feature
related: [.devbook/domain/inbox/features.md#routing, .devbook/domain/brain/features.md#capture-into-the-brain]
```

Store notes, references, ideas and learnings as Markdown from inbox triage, manual creation or import, attached to projects, topics or tags. Every note is a file in the person's [Brain](domain.md#brain); [Capture into the Brain](#capture-into-the-brain) says where notes come from.

## PARA organization

```meta
type: feature
depends-on: [.devbook/domain/brain/features.md#knowledge-capture]
related: [.devbook/domain/brain/domain.md#para-category, .devbook/domain/brain/features.md#brain-folder-setup, .devbook/domain/brain/requirements.md#para-default-gains-someday, .devbook/arc42/adr/0054-clarify-outcomes-follow-gtd-and-each-item-has-one-home.md]
```

Organize notes into areas, one top folder and one tab each. The areas the Brain's `CONVENTIONS.md` declares come first. A Brain that declares none uses the PARA set:

- an inbox for what is not filed yet;
- Projects (active, deadline);
- Areas (ongoing);
- Resources (reference);
- Someday (possibilities not committed to; local ADR 0054);
- Archive (inactive).

People and the journal are [collections](#collections) after the areas, not areas (local ADR 0076 §3).

Every other top folder that holds a note follows as an area named after its folder, so a note filed into a new folder shows at once. One area is one tab: a folder on disk that reads as a declared area's, in another case or with a `_` at either end, is that area's folder, so `_archive` is the Archive tab. [An ignored folder has no tab](requirements.md#requirement-an-ignored-folder-has-no-tab), nor does a lens folder `CONVENTIONS.md` lists under `## Lens` ([Life lens](#life-lens)). [A deeper ignored folder is in no tab](requirements.md#requirement-a-deeper-ignored-folder-is-in-no-tab).

[A dated area lists newest first](requirements.md#requirement-a-dated-area-lists-newest-first). Its entries are named by date, so name descending is date descending at every level.

The Brain holds what is not actionable, and the backlog every commitment (local ADR 0054). A note points at the tasks it is about and holds none of them itself.

Moving a note to another area is moving its file to another folder. A note may name its area in its `para` field instead, which wins over the folder.

## Cross-project linking

```meta
type: feature
related: [.devbook/domain/brain/features.md#repo-links-and-backlinks]
```

Reference several projects and repos from one note, and discover notes across projects by tag. A project note names the repositories it concerns in its `repos` field. A note that points at one chapter of a repository's devbook uses a [repo link](#repo-links-and-backlinks).

## Topic and tag grouping

```meta
type: feature
related: [.devbook/domain/brain/domain.md#tag, .devbook/domain/devbook/domain.md#roadmap-contribution]
```

Group notes by topic, not just project, with cross-cutting tags, and search all knowledge content via the tag index.

These discovery tags are the context's own `#keyword`s, not a chapter's [Roadmap Contribution](../devbook/domain.md#roadmap-contribution). A chapter may also declare an [Effort](../devbook/domain.md#effort), which Devbook registers and Work only reads.

## Bi-directional linking

```meta
type: feature
related: [.devbook/domain/brain/requirements.md#bi-directional-linking, .devbook/domain/brain/domain.md#task-link, .devbook/arc42/adr/0026-the-brain-is-a-personal-devbook-outside-any-repository.md, .devbook/arc42/adr/0027-the-brain-is-a-scope-beside-the-repositories.md, .devbook/arc42/adr/0052-the-app-may-write-links-into-a-brain-note-and-move-a-finished-project-note-to-the-archive.md, .devbook/domain/brain/domain.invariants.md#cross-linking, .devbook/domain/work/features.task.md#search-filter-and-organize]
```

Link a Brain note to the tasks it is about, and see the link from both ends. A note names its tasks in its `tasks` field, one [Task Link](domain.md#task-link) per task, by the task's stored id. The Brain's database carries the field, and the app reads it both ways:

- **From the note.** Under its links into devbooks, the note shows a **Tasks** section. Each task this backlog holds is a gold chip reading its title, which opens the task in the task list. An id this backlog does not hold is a dashed chip reading *not in this backlog*. It is never an error, because one Brain is read beside more than one backlog.
- **From the task.** A task row, in the Brain scope and a repository scope, carries a teal **◆ n note** badge counting the Brain notes that name it. With one note, pressing it opens the Devbook on the Brain side at that note; with several, it lists them to pick from. Where the Devbook has no Brain to read, the press shows a *not available* toast and opens nothing.

The link is written into the note only: a task's record carries no note. The app writes one when [Create task](requirements.md#requirement-create-task-links-the-task-from-its-note) or [Plan this project](requirements.md#requirement-plan-this-project-names-the-plan-in-its-note) links the note ([Brain mode of the Devbook pane](#brain-mode-of-the-devbook-pane)). It changes nothing else in the file and adds no value the list already holds. A list written one `- id` per line stays that way, and the Brain's database reads it back as it reads `[a, b]`. It refuses a note whose top `meta` block it cannot parse (local ADR 0052). The badge is drawn only for the Brain's owner, from their own Brain (local ADR 0027 §6), so another reader of the same backlog sees none. Embedding a note's content in a task's details is not built.

## Brain scope

```meta
type: feature
related: [.devbook/domain/brain/requirements.md#brain-scope, .devbook/arc42/adr/0027-the-brain-is-a-scope-beside-the-repositories.md, .devbook/domain/work/features.task.md#search-filter-and-organize, .devbook/design/interaction-guidelines.md#shell-header, .devbook/domain/notifications/context.md#owner-screens]
```

Pick the Brain the way a repository is picked. The header's repository scope leads with a **Brain** chip, set off from the repository chips by a divider and worn in the Brain's teal. It cannot be removed and needs no repository, so the scope works for a person who has configured none.

Brain is the scope of everything filed against no repository. Pressed alone, it narrows Tasks, Board, Calendar, In progress, Insights and Sessions to the tasks with no repository. It narrows the notification centre to the notifications about no repository. It also shows the Brain when the Devbook is opened. Pull requests and the Roadmap read Brain alone as nothing pressed: every pull request belongs to a repository, and the Roadmap reads one anchor. Ctrl adds it to the repositories already pressed, and nothing pressed still means everything.

The scope is remembered with Brain in its place, so a fresh shell reopens on it. The Tasks filter bar has no *No repo* chip: Brain is the one name for those rows. The Board's column of tasks with no repository is titled **Brain**, and a task's repository picker lists Brain first; picking it clears the task's repository. With the Brain and repositories pressed together, each row's repository badge says where the task is filed: **Brain** for no repository, else the alias.

Until a Brain folder is set up, the chip reads **Set up your Brain**, still scopes the tasks, and its tooltip points to Settings › Storage. The Devbook on the Brain side then shows a **Set up your Brain** button instead of areas. It opens Settings › Storage at the Brain folder card inside the app.

## Brain folder setup

```meta
type: feature
setting: .devbook/domain/brain/context.md#brain-folder
related: [.devbook/domain/brain/requirements.md#brain-folder-setup, .devbook/arc42/adr/0026-the-brain-is-a-personal-devbook-outside-any-repository.md, .devbook/domain/brain/domain.md#para-category]
```

Choose where the Brain lives, once, in Settings › Storage. The person picks a folder outside every repository. There is no default, and OneDrive is the expected place. [Brain folder](context.md#brain-folder) says what the field accepts. The Brain card says three things:

- whether the folder is synced, as information rather than a warning;
- that its search database is built in the app's storage and never synced;
- whether the folder's `README.md` and `CONVENTIONS.md` are present.

**Create conventions** writes both files and every area folder they declare, and never overwrites an existing file. The files come from a template the app ships, the PARA set by default. A folder whose own `CONVENTIONS.md` declares areas keeps those, so a person who wrote theirs first gets their areas, not the template's. The folder then carries its own convention, so a second machine reading the synced folder sees the same areas.

The shipped `CONVENTIONS.md` declares its areas as a table under an `## Areas` heading. Each area has one row, in tab order, with its name, folder and what it holds. With no rows, the PARA set applies. Its `## Ignore` section lists `_templates`, where note templates usually live, so templates never become a tab. Its `## Collections` table declares Journal, People, Meetings, Books and Events ([Collections](#collections)), and its `## Lens` table is empty until the person lists a lens folder ([Life lens](#life-lens)).

A Brain with no `CONVENTIONS.md`, or one whose `CONVENTIONS.md` has no `## Ignore` section, [ignores `_templates` and `archive/processed` all the same](requirements.md#requirement-without-an-ignore-section-the-templates-folder-is-ignored), so a filed note's original is never counted beside its copy. A `## Ignore` section the person writes, even an empty one, replaces that default.

**Browse** opens the Windows folder picker in the installed app. A host without one, the browser harness among them, takes a typed path.

## Brain mode of the Devbook pane

```meta
type: feature
related: [.devbook/domain/brain/requirements.md#brain-mode-of-the-devbook-pane, .devbook/domain/devbook/features.md#area-selection-and-scope, .devbook/arc42/adr/0027-the-brain-is-a-scope-beside-the-repositories.md, .devbook/design/interaction-guidelines.md#shell-header]
```

Read and write the Brain in the same pane that reads a repository's devbook. [Area selection and scope](../devbook/features.md#area-selection-and-scope) says which scope shows the Brain. On the Brain, the pane carries a teal **Brain** badge after its title. The folder's path sits where a repository's branch picker would be, and there is one tab per area: the declared areas, then the discovered ones. After a divider come the [collections](#collections), and the **All / Work / Personal** [life lens](#life-lens) filters every tab.

**Show hidden** in the menu [brings back what the Brain hides](requirements.md#requirement-show-hidden-brings-hidden-folders-back), and only in the pane: the atlas, like search and the Brain database, still leaves hidden folders out. It is off by default, and the app remembers it per device in its own settings, never in the folder.

**Setup**, at the right end of the tab row beside the life lens, opens the **Brain setup** popover. [It lists the Brain's note templates first](requirements.md#requirement-setup-lists-the-brains-note-templates): each by the name its file gives, what creates notes from it (a collection or an action), and its file name; picking one opens it in the editor. Templates are setup, never a tab and never in a collection. After them come:

- **Conventions**, which opens `CONVENTIONS.md`, or [offers **Create conventions**](requirements.md#requirement-setup-offers-create-conventions-when-the-brain-has-none) when the folder has none;
- **Collections**: how many, and whether they are the defaults or declared;
- **Hidden folders**: the ignored folders, by name.

Nothing in the popover changes a file except Create conventions.

The tree, the rendered chapter and the editor are the ones a repository devbook uses, and [a Brain note is always editable](requirements.md#requirement-a-brain-note-is-always-editable). The `meta` block under a note's title is drawn as a **Properties** panel beside the note, one row per field in the block's order: the key on the left, its value on the right. The `tasks` a note names are task chips there, and each `repo:` link in `related` a repository chip. The rendered body leaves the block out, and Edit shows it as written. The reader leaves a remark on a note's block as on a chapter's, and edits, resolves or deletes it there. [The remark is the Brain's](requirements.md#requirement-a-remark-on-a-brain-note-is-the-brains), so the agent lists and resolves it on `#brain`.

A note picks work up from above its body. **Create task** [makes a draft task and links it from the note](requirements.md#requirement-create-task-links-the-task-from-its-note) ([Bi-directional linking](#bi-directional-linking)); a selected line loses its list marker or checkbox in the title.

On a note under the projects area, **Plan this project** [drafts a plan and names it in the note](requirements.md#requirement-plan-this-project-names-the-plan-in-its-note), through the plan drafter [Create plan](../inbox/features.md#create-plan-from-an-item) uses. The `plan` entry is titled from the note and carries a fresh [Roadmap Tag](../work/domain.plan.md#roadmap-tag). A plan naming a repository the note's `repos` does not is refused whole, as Create plan refuses one. Either action makes nothing while `repos` names a repository this workspace does not have, so a typo never registers one. Each drafted step is filed under the plan's tag at Draft, whatever the drafter wrote.

The line beside the buttons says what the press made. [The open note shows the link at once](requirements.md#requirement-the-open-note-shows-the-link-a-pickup-wrote), in its Properties panel, and [a refused link keeps the work](requirements.md#requirement-a-refused-link-keeps-the-work); a disabled button says why in its tooltip.

[What only a repository has is absent](requirements.md#requirement-the-brain-carries-no-repository-chrome). The tree heading's [**Open Brain in VS Code**](requirements.md#requirement-open-in-vs-code-opens-the-whole-brain) opens the whole Brain folder: the Brain is one workspace with its rules at its root. Search is the same [Unified search](../devbook/features.md#unified-search) wherever it is opened. The **Atlas** button opens the Brain's own map ([Atlas edges](#atlas-edges)). Ask AI takes no Brain note as the open chapter.

The `Brain | <repo>` switch flips the pane between the Brain and a repository and [leaves the task filter alone](requirements.md#requirement-the-switch-leaves-the-task-filter-alone). It is not remembered: any change to the scope puts the pane back on the anchor.

The header's toggle for the pane names what it shows: **Brain**, in teal, while the pane shows the Brain, and **Devbook** otherwise. The label is already right while the pane is closed, so a press opens the one it names, and it flips with the switch.

On the Brain, while the switch shows, the pane names itself *Devbook* at the start of its tab strip. The switch sits right after the title so it stays in place as the badge and path come and go.

The pane's own width decides its layout, not the window's. When the pane is narrower than a menu beside a readable column, the menu sits above the note. The note's own column does the same for its Properties panel, which sits above the note when there is no room for it beside a readable body. The menu is capped so the note still starts on screen, and a note's title wraps above its path rather than ending in an ellipsis.

With no folder set up yet, the pane on the Brain asks for one. A folder that is set but missing, or is not a path, says so in words and shows no tabs. A declared area whose folder does not exist yet still has its tab, which says the Brain has no such folder yet.

When the folder holds a OneDrive conflict copy, the pane says so and changes neither file: two edits to one note are the person's to merge. A conflict copy is `<name>-<MACHINE>.md` in the same folder as `<name>.md`, where MACHINE is the computer name OneDrive writes:

- 1 to 15 capitals, digits and hyphens;
- at least one capital.

So `plan-2.md`, `plan-draft.md` and `my-plan.md` stay ordinary notes. The warning names every pair.

## Life lens

```meta
type: feature
depends-on: [.devbook/domain/brain/features.md#brain-mode-of-the-devbook-pane]
related: [.devbook/arc42/adr/0076-the-brain-gains-a-life-lens-collections-a-journal-and-books.md, .devbook/domain/brain/domain.md#life, .devbook/domain/brain/domain.md#para-category, .devbook/domain/brain/features.md#para-organization]
```

See only the work notes, or only the personal ones, in one Brain. The Brain mode of the pane carries an **All / Work / Personal** lens beside its tabs. It filters every tab, the collections included. All is the default and shows every note, those with no [life](domain.md#life) too.

A note's life is its `life` field, `work` or `personal`. A note without it takes its life from the lens folder it is filed in, whatever that folder is called, else from a folder named `work` or `personal`, in any case, anywhere in its path. The field wins over the folder (local ADR 0076 §1 and §2).

The person's own top-level `Work/` and `Personal/` folders stay where they are; the app never moves them. `CONVENTIONS.md` lists them in a `## Lens` table, each folder with its life value, and a folder listed there is a **lens folder**, not a tab:

- a lens folder's first-level subfolder named like an area's folder merges into that area's tab, so `Work/projects/` shows under Projects with life `work`;
- every other note in a lens folder shows under the Areas tab, in a group named after the lens folder.

Every note in a lens folder takes the folder's life unless its own `life` field says otherwise, so `| Werk | work |` makes `Werk/` work. Its `para` stays the lens folder's name: the pane merges `Work/projects/` into Projects, but the database records where the file lives, as it does for every note; a note that wants another PARA area names it in its `para` field.

## Collections

```meta
type: feature
depends-on: [.devbook/domain/brain/features.md#brain-mode-of-the-devbook-pane]
related: [.devbook/arc42/adr/0076-the-brain-gains-a-life-lens-collections-a-journal-and-books.md, .devbook/domain/brain/domain.md#collection, .devbook/domain/brain/features.md#brain-folder-setup, .devbook/domain/brain/features.md#books, .devbook/domain/brain/features.md#journal, .devbook/domain/brain/features.md#people, .devbook/domain/brain/features.md#events]
```

See every note of one kind together, wherever it is filed. `CONVENTIONS.md` declares [collections](domain.md#collection) in a `## Collections` table: a name, a note `type`, and whether it is dated. Each is a tab after a divider that follows the area tabs, listing every note whose `type` it names. A list-valued `type` (`type: [book, recipe]`) joins every collection one of its values names. A dated collection lists newest first. A collection moves no file.

The shipped `CONVENTIONS.md` declares five: Journal (`journal`, dated), People (`person`), Meetings (`meeting-note`, dated), Books (`book`) and Events (`conference-session`, dated). A Brain without a `## Collections` section has those five on the PARA set and none once it declares its own areas. A `## Collections` section with no row declares none, which turns the five off. A Brain whose own `## Collections` table predates Events gets its tab by adding the row ``| Events | `conference-session` | yes |``.

A note under a deeper ignored folder, such as `archive/processed`, stays out of a collection tab as it stays out of its area's tab, and **Show hidden** brings it back in both.

A note's properties, its `type` among them, are read from its fenced `meta` block only. A note with YAML `---` front matter and no `meta` block has no `type` to the app and joins no collection. tend-brain writes a `meta` block in each copy it files (local ADR 0076 §4).

## Filing an inbox note

```meta
type: feature
depends-on: [.devbook/domain/brain/features.md#brain-mode-of-the-devbook-pane]
related: [.devbook/arc42/adr/0076-the-brain-gains-a-life-lens-collections-a-journal-and-books.md, .devbook/arc42/adr/0052-the-app-may-write-links-into-a-brain-note-and-move-a-finished-project-note-to-the-archive.md, .devbook/domain/brain/features.md#capture-into-the-brain]
```

File a note from the Brain's inbox area where tend-brain suggested, without leaving the app. A note in the inbox area whose `meta` block carries `suggested:` offers **File it** on its [clarify queue](#clarify-queue) card. The press does what tend-brain does: it writes a copy at the suggested home, then stamps the original `filed: YYYY-MM-DD` and moves it to `archive/processed/`. The app computes no home of its own: a note without `suggested:` is filed only where the reader picks with **Change…** (local ADR 0076 §5).

The copy carries the original's `meta` fields but `suggested`, its life when only its folder gave one, and `source:` naming the processed original, then a link to that original and the person's words unchanged. A meeting's words sit under `## Raw notes`. A name already taken at either end gets the next free one, `name-2.md`, so no file is ever overwritten.

## Clarify queue

```meta
type: feature
depends-on: [.devbook/domain/brain/features.md#brain-mode-of-the-devbook-pane]
related: [.devbook/arc42/adr/0054-clarify-outcomes-follow-gtd-and-each-item-has-one-home.md, .devbook/arc42/adr/0076-the-brain-gains-a-life-lens-collections-a-journal-and-books.md, .devbook/domain/brain/features.md#filing-an-inbox-note, .devbook/domain/brain/features.md#journal, .devbook/domain/brain/features.md#life-lens]
```

Clarify what waits in the Brain's inbox area, one note at a time, and send each to its one home (local ADR 0054). The inbox tab draws no menu: it is a queue beside the note being clarified. The inbox tab is the area the writer files captures into: the one named Inbox, under whatever folder `CONVENTIONS.md` declares it, or an `_inbox` or `inbox` folder. The tab carries the to-clarify count after its name, the notes the life lens lets through, and drops it when none waits.

The queue lists every note in the inbox area, its subfolders included, grouped by its `type`: **Meetings to process**, **Captures** and **Book highlights**, then any other type. A row is titled by the note's title heading, else its first line with words, never its file name. It carries the kind's letter, its life, and a meta line of kind, date and how many action lines it holds. The header counts the notes and says how old the oldest is. The search narrows the queue to the notes holding every word typed, and the [life lens](#life-lens) filters it.

The note picked shows its title and path, its properties as chips, and a **Suggested home** card with **File it** and **Change…** ([Filing an inbox note](#filing-an-inbox-note)). Under it come the six outcomes:

| Outcome | Does |
| --- | --- |
| Task | Sets the note aside, then makes a draft task from it in its life, listed in the processed note's `tasks` |
| Project | Files the note into the projects area, then runs **Plan this project** on the copy |
| Reference | Files the note into an area folder the reader picks |
| Someday | Files the note into the `someday` area |
| Journal | Adds the note to today's [journal](#journal) day as one `- HH:MM` line, its other words indented under it, then sets it aside. Retried after setting it aside failed, it finds its entry already in the day and adds none |
| Trash | Stamps the note and moves it to `archive/processed/`, kept findable |

Each says what it did, and a refusal says why and leaves the note where it was. An outcome that cannot run here stays on screen, disabled with its reason.

**Your words, unchanged** shows the note's lines after its title and `meta` block exactly as written. **Action lines found** lists, each ticked, the lines that read as actions. Those are an open `- [ ]` item, a line ending in `!`, or a line whose first word is one of a fixed list of English and Dutch verbs kept in the code. A ticked item, a heading and a fenced line never are. **Create n tasks** makes a draft task from each ticked line, tagged with the note's life (`#work`, `#personal`), and lists them in the note's `tasks`; the lines it made are unticked, so a second press makes none. The tasks follow the note when it leaves the inbox. Every outcome that moves it points each listed task's `#brain:` reference at the filed copy, or at the processed original when the note went to the journal, the trash or a task.

## Books

```meta
type: feature
depends-on: [.devbook/domain/brain/features.md#collections]
related: [.devbook/arc42/adr/0076-the-brain-gains-a-life-lens-collections-a-journal-and-books.md, .devbook/domain/brain/domain.md#book, .devbook/domain/brain/requirements.md#books-shelf]
```

Keep a shelf of the books read and wished for. A [book](domain.md#book) is a note of `type: book`, filed anywhere, and the Books collection lists them all. It carries `author`, an optional `series` and `series-index`, `status` (`read` or `wishlist`), `read` (the month or months it was read), a `rating` of 1 to 5 once read, and an optional `cover`: an image path relative to the note that stays inside the Brain, or an http(s) URL. The body is the person's own note on it. Pages, ISBN and progress are not tracked (local ADR 0076, as amended 2026-12-06).

The Books tab is the shelf itself, with no chapter tree beside it:

- **Up next**, **Read** and **Wishlist** switch the list, each with its count. Up next is selected when the tab opens.
- A search matches title, author and series. **Author** chips narrow the list and the **Series** chips to that author's books, and **Standalone** picks the books in no series.
- Read and Wishlist show **Covers** or **Table**. The table shows each book's title over the first line of its note, its series and index, its author and, on Read, its rating as stars. Both sort by series, then `series-index`, with standalone books last.
- A book with no cover, or one that cannot be shown, draws a placeholder: its title and author on a colour derived from the title, so the same title always gets the same colour.
- Beside the list, the selected book shows its cover, its series progress (*read N of M* known books in its series), its 1–5 star rating as a radio group on Read, **Mark as read** on Up next and Wishlist, its note in a text area saved when the field is left, and its file path. Mark as read sets `status: read` and adds the current month to `read`. On Wishlist the book moves to Read; on Up next the list stays and the book leaves it.
- The [life lens](#life-lens) narrows the shelf: under Work or Personal the lists, every Up next section, their counts and the Author and Series chips hold only the books of that life, and a chip the lens leaves no book under lets go. The search narrows every section and count the same way.
- **Add book** asks for a title, author, series, index and Read or Wishlist. It writes `resources/books/<slug>.md` from the Brain's `_templates/book.md`, or the shipped fields when there is none, and never overwrites a file. The template may carry an empty `cover:`.

Up next is worked out from `status`, `series` and `series-index` alone, and has three sections. A book shows in one of them at most.

| Section | Holds |
| --- | --- |
| **New in your series** | Wishlist books whose numeric `series-index` is past the highest numeric index read in that series. A non-numeric index never qualifies. |
| **Continue a series** | For each series with a read book, its lowest-indexed wishlist book that New in your series does not already show. |
| **Not started yet** | Wishlist books in a series with nothing read, and standalone wishlist books, as a grid of covers. |

Each book under New in your series says *You read #a–b · last YYYY-MM*: the lowest and highest index read in its series, and the latest month a book of that series was read. Not started yet has the chips **All**, **Series**, **Standalone** and **By authors I read**, the last picking books by an author with at least one read book.

Every change is written into the book's own `meta` block or body; the shelf keeps nothing else.

## Meetings

```meta
type: feature
depends-on: [.devbook/domain/brain/features.md#collections]
related: [.devbook/arc42/adr/0076-the-brain-gains-a-life-lens-collections-a-journal-and-books.md, .devbook/domain/brain/domain.md#meeting-note, .devbook/domain/brain/features.md#clarify-queue, .devbook/domain/brain/features.md#filing-an-inbox-note, .devbook/domain/brain/features.md#life-lens, .devbook/domain/brain/requirements.md#meetings-view]
```

See every meeting per customer, and which still wait to be processed. A [meeting note](domain.md#meeting-note) is a note of `type: meeting-note`, filed anywhere, and the Meetings collection lists them all. It is one while it waits in the inbox area and stays one once filed.

The Meetings tab is the view itself, with no chapter tree beside it:

- **To process**, **Processed** and **All** switch the list, each with its count. To process is selected when the tab opens. To process holds the meeting notes in the inbox area, its subfolders included; Processed holds those filed anywhere else. A processed original under `archive/processed` stays out, as in every collection, until **Show hidden** brings it back under Processed ([Collections](#collections)).
- A **Customer** list on the left reads **All customers**, then each `customer` value with its count under the chip picked, in alphabetical order, then *No customer* for the notes without one. A value is one customer whatever its case or spacing. Picking one narrows the list.
- A **Last 12 weeks** strip has one bar per week, Monday to Sunday, ending with the current week, which is marked. Each bar's height is how many meetings of the customer picked fall in it, against the busiest week, whatever the chip. A screen reader reads *Meetings per week over the last 12 weeks* followed by each week's count.
- The list is grouped by month, newest first, by the note's `date`; a note without a readable `date` lists last, under *No date*, and in no week. Each row shows the day number and weekday, the title as the [clarify queue](#clarify-queue) titles a row, the customer · the number of `attendees`, an actions pill and a state pill, *To process* or *Processed*. The actions pill reads *N filed* when the note's `tasks` lists any, else *N open* for its action lines, else nothing. With no row it says *No meetings match*.
- Beside the list, the selected meeting shows its title, its long date · customer, **Attendees**, each by initials and name from `attendees`, and **Action lines · N**, counting the rows shown. When its `tasks` lists any, the rows are each of those tasks, tagged *task*, and each ticked item, tagged *done*; its open action lines are not listed again. Otherwise they are its action lines, as the clarify queue finds them, tagged *open*, and each ticked item, tagged *done*. Then its file path. A meeting to process offers **Process meeting**, which opens it in the inbox tab's clarify queue and writes nothing itself.
- The [life lens](#life-lens) narrows the list, every count, the Customer list and the strip to the meetings of that life.
- **New meeting** asks for a title, a date, today by default, a customer and a life, the lens's life by default and *work* under All. It writes the note into the inbox area from the Brain's `_templates/meeting-note.md`, or the shipped template when there is none.

New meeting names the file `meeting YYYY-MM-DD.md`, by its date. It writes it into a subfolder of the inbox area named after the customer's slug, such as `_inbox/amsterdam/`, or into the inbox area itself when no customer is given. A name already taken gets the next free one, `meeting YYYY-MM-DD-2.md`, as filing does, so no file is ever overwritten. The title is the note's heading, and the date, customer and life fill the template's `date`, `customer` and `life`.

The view reads only: no file changes through it but the one New meeting writes.

## People

```meta
type: feature
depends-on: [.devbook/domain/brain/features.md#collections]
related: [.devbook/arc42/adr/0076-the-brain-gains-a-life-lens-collections-a-journal-and-books.md, .devbook/domain/brain/domain.md#person-note, .devbook/domain/brain/features.md#meetings, .devbook/domain/brain/features.md#atlas-edges, .devbook/domain/brain/features.md#life-lens, .devbook/domain/brain/requirements.md#people-view]
```

See everyone the person keeps a note on, per organisation, with the meetings they were in and the notes that name them. A [person note](domain.md#person-note) is a note of `type: person`, filed anywhere, and the People collection lists them all. Only a person note makes a card: no name is taken from a meeting's `attendees`.

The People tab is the view itself, with no chapter tree beside it. Its header reads **People** and carries **Add person**.

- A **Search** box narrows the cards to the people whose name, organisation or role holds the text typed, whatever its case.
- The cards are grouped by `organisation`, one organisation whatever its case or spacing. The groups list in alphabetical order, each with its count, then *No organisation* for the notes without one. Within a group, the cards list by name. With no card it says *No people match*.
- A card shows the person's initials, their name, as the [clarify queue](#clarify-queue) titles a row, their `role`, a *Work* or *Personal* pill from their [life](domain.md#life), none when they have none, and *met 3 Dec* from the newest meeting they attended, else nothing.
- Selecting a card shows the person's initials, name, and role · organisation. **Met · N** lists the [meeting notes](domain.md#meeting-note) whose `attendees` name the person, newest first by `date`, each by its title and long date. **Mentioned in · N** lists the Brain notes that link to the person note, read from the Brain's database as the [atlas](#atlas-edges) reads links. Each row opens its note in the pane. Then the file path. The first card is selected when the tab opens.
- An attendee names the person when it matches the person's name whatever its case or spacing. A meeting without a readable `date` lists last under Met and gives no *met* date.
- The [life lens](#life-lens) narrows the cards, the group counts, each card's *met* date, Met and Mentioned in to the notes of that life.
- **Add person** asks for a name, a role, an organisation and a life, the lens's life by default and *work* under All. It writes the note from the Brain's `_templates/person.md`, or the shipped fields when there is none: `type: person`, `role`, `organisation` and `life`.

Add person names the file `<slug>.md` after the name, and writes it into the people area: the one named People, under whatever folder `CONVENTIONS.md` declares it, or a `people` folder. A Brain with no people area gets the note in the inbox area instead. A name already taken gets the next free one, `<slug>-2.md`, so no file is ever overwritten. The name is the note's heading.

A person note or a meeting note under a deeper ignored folder, such as `archive/processed`, stays out of the view until **Show hidden** brings it back, as in every collection ([Collections](#collections)). Mentioned in never lists one, whatever Show hidden says: the Brain's database holds links from a deeper ignored folder, and the view leaves them out.

The view reads only: no file changes through it but the one Add person writes.

## Events

```meta
type: feature
depends-on: [.devbook/domain/brain/features.md#collections]
related: [.devbook/arc42/adr/0076-the-brain-gains-a-life-lens-collections-a-journal-and-books.md, .devbook/domain/brain/domain.md#conference-note, .devbook/domain/brain/domain.md#conference-session, .devbook/domain/brain/features.md#life-lens, .devbook/domain/brain/requirements.md#events-view]
```

Look back on a conference, day by day, with the notes and slide photos taken in each session. A [conference session](domain.md#conference-session) is a note of `type: conference-session`, filed anywhere, and the Events collection lists them all. Its `event` field names the [conference note](domain.md#conference-note) it belongs to by that note's `event` slug. The view reads the conference notes for the picker and the header; they are no slots themselves. It reads only the Brain's files, never the [Events](../events/context.md) context's knowledge events.

An **event** in the view is one slug: the conference note that carries it and every session that names it. A conference note without `event` carries its file name without `.md`. Sessions whose slug no conference note carries still form an event, named by the slug, and sessions with no `event` form one named *No event*, listed last.

The Events tab is the view itself, with no chapter tree beside it:

- An **Event** picker lists each event as its title · its date range, such as *Techorama 2026 · 26–28 Oct 2026*, newest first. The range is the conference note's `start` to `end`, else the first to the last session date. The newest is selected when the tab opens. With no event at all the view says *No events yet*.
- The header shows the conference note's title, as the [clarify queue](#clarify-queue) titles a row, else the slug. Under it come its `location` · the days attended, the dates that hold a session, and the counts *N sessions*, *N with notes* and *N watch later*.
- **All**, **With notes** and **Watch later** chips narrow the slots, each with its count. A session is *with notes* when its `## Notes` section holds a line with words, and *watch later* when its `status` is `watch-later`. A session can be both.
- The slots are grouped by `date` under a long day heading, such as *Monday 26 October 2026*, the days in date order. Within a day they list by `time`; a session without a readable time lists last in its day, and one without a readable date under *No date*, last. With no slot it says *No sessions match*.
- Each slot shows its time, its title as the clarify queue titles a row, its `speaker`, and a pill: *Watch later* when its status says so, else *Notes* or *No notes*.
- Beside the list, the selected session shows its day · time · `room`, its title and speaker. **Slide photos · N** shows each image of its `## Slide photos` section as a thumbnail, and pressing one opens the image outside the app. Its `## Notes` text follows as written, or *No notes yet*. From its `## Slides and links` list, **Recording** opens the first link whose text starts with *Recording*, and **Session page** the link named *Session page*, each outside the app and shown only when the list holds it. Then its file path. The first slot is selected when the tab opens, and again when a chip leaves the selected one out.
- The [life lens](#life-lens) narrows the picker, the slots, the days attended and every count to the sessions of that life. An event shows while its conference note or one of its sessions is of that life.

A slide photo's path is read relative to the session note, and a path that leaves the Brain, or names no image there, draws a placeholder with the image's alt text and still counts. A link opens only when it is an http(s) URL.

A session or conference note under a deeper ignored folder, such as `archive/processed`, stays out of the view until **Show hidden** brings it back, as in every collection ([Collections](#collections)).

The view reads only: no file changes through it.

## Journal

```meta
type: feature
depends-on: [.devbook/domain/brain/features.md#collections]
related: [.devbook/arc42/adr/0076-the-brain-gains-a-life-lens-collections-a-journal-and-books.md, .devbook/domain/brain/domain.md#journal-day, .devbook/domain/inbox/features.md#journal-on-the-phone, .devbook/domain/inbox/domain.md#journal]
```

```mermaid
flowchart LR
    Phone["A line typed on the phone"] --> Note["The day's journal Inbox note"]
    Note -->|"note sync"| Desk["Desktop"]
    Desk -->|"append"| Day["journal/YYYY/MM/YYYY-MM-DD.md"]
    Day -->|"18:00, or Send to Inbox now"| Cap["An Inbox capture per unsent [ ] line"]
```

Jot through the day, a line at a time. A [journal day](domain.md#journal-day) is one file, `journal/YYYY/MM/YYYY-MM-DD.md`, of lines `- HH:MM <text>`. A line may end with `#work` or `#personal`, which gives it its life, and starts with `[ ]` after its time when it is meant as a task.

The phone writes lines into the day's [journal](../inbox/domain.md#journal) Inbox note ([Journal on the phone](../inbox/features.md#journal-on-the-phone)). The desktop appends each new line to the day's file, creating it when it is the first.

At the time the person sets, 18:00 by default, and on **Send to Inbox now**, every `[ ]` line not yet sent becomes an Inbox capture linked back to the day, so it is clarified like any other (local ADR 0054). The app rewrites a journal file only to mark a line sent; every other byte stays the person's (local ADR 0076 §7).

On the desktop the Journal collection tab is the journal's own view, with no chapter tree beside it. A days list on the left names every day with a file, newest first, with its entry count; it opens on today, whose file is created from the Brain's `_templates/journal.md`, or the shipped template, with the day's first entry. Left open past midnight, a view on today moves to the new today; a past day picked by hand stays, and the days list names the new today. The entry box at the top appends `- HH:MM <text>` on Enter, tagged `#work` or `#personal` while the [life lens](#life-lens) shows that life; its **→ task** toggle writes `- HH:MM [ ] <text>`. Each entry shows its time, its words, which device wrote it, its life and its task mark; while the lens shows one life, the day lists that life's lines only. **Ctrl+J**, anywhere in the app, opens a box that appends to today's file without leaving the screen. The end-of-day card holds **Send journal tasks to Inbox at**, kept on the device like the lens, and **Send to Inbox now**. A sent line reads `[>]`; its capture is filed under the `journal` channel with the day's file as a `#brain:` reference, the line number and the time. A line the phone wrote ends `#phone`, and reaches the day through the same appender ([Journal on the phone](../inbox/features.md#journal-on-the-phone)). A photo sent with it is copied into the month's `journal/YYYY/MM/att/` folder as `YYYY-MM-DD-HHmm.jpg` and linked at the line's end, `![](att/2026-11-30-1230.jpg)`, once a day; the entry then reads *phone, photo*.

## Repo links and backlinks

```meta
type: feature
depends-on: [.devbook/domain/brain/features.md#brain-mode-of-the-devbook-pane]
related: [.devbook/domain/brain/requirements.md#repo-links-and-backlinks, .devbook/domain/brain/domain.md#repo-link, .devbook/arc42/adr/0027-the-brain-is-a-scope-beside-the-repositories.md]
```

Point a Brain note at the repository chapter it is about. A [repo link](domain.md#repo-link), `repo:<alias>/<devbook path>[#slug]` in the note's `related` or body, renders as a chip naming the repository's alias and the chapter:

| Link state | Chip | It adds |
| --- | --- | --- |
| The alias is configured here, and its devbook shows the section the path lies in | Gold; opens that repository's devbook at the chapter | Nothing |
| The alias is not configured on this machine | Dashed | *not on this machine* |
| The alias is configured, but the path lies in no section its devbook shows | Dashed | *not a chapter in its devbook* |

A repository counts as configured here as a clone or as a branch snapshot. The chip's tooltip is the raw link in every state. An unresolved link is never an error, because the same Brain is read on machines with different repositories. Following a gold chip leaves the header scope alone: the pane reads the repository as it does for a task's reference. The switch or the scope brings the Brain back.

The reverse is shown, never written. Under a repository chapter, a teal **From your Brain** box [lists the owner's notes that link to it and writes nothing](requirements.md#requirement-backlinks-reach-only-the-owner-and-write-nothing), so personal notes never reach shared history. A repository devbook cannot link into a Brain.

A link to any heading of the chapter's file counts. A note is listed once. It sits under the first chapter if all its links sit inside chapters, and on its own if any link is in `related` or outside every chapter. A chapter no note links to draws no box.

Each note in the box is a link that [opens it on the Brain side](requirements.md#requirement-a-backlink-opens-the-note-in-the-brain), as a Brain search result does.

## Atlas edges

```meta
type: feature
depends-on: [.devbook/domain/brain/features.md#repo-links-and-backlinks]
related: [.devbook/domain/brain/requirements.md#atlas-edges, .devbook/design/component-libraries.md]
```

See where the Brain reaches into the repositories. On the Brain, the pane's **Atlas** button maps the whole Brain: its notes, grouped by area, and the links between them, read from the Brain's own database. Each repo link, in a note's `related` or prose, is an edge to a node for the repository chapter it names. The edge is labelled with the repository's alias, and the chapters of one repository gather in one group named for that alias. One chapter is one node, whichever devbook layout or alias case a note wrote it in.

A link this machine can follow is a solid edge to a filled node. One it cannot is a dashed edge to a hollow node, like its chip. The atlas reads no repository: a repository node shows the link's own words.

An edge's label sits at the middle of its curve unless that overlaps a node, a node's label or another edge's label. It then steps along the curve or just above or below it. An edge with no free seat goes unlabelled, because the node labels are what the reader navigates by.

Selecting a repository node shows the link's chip. A gold chip opens that repository's devbook at the chapter, as a chip in a note does; a dashed one says why it cannot be followed. Selecting a note offers to open it in the pane. Both close the map. With no Brain index built yet, the atlas says so rather than drawing an empty map.

## Lobes atlas

```meta
type: feature
depends-on: [.devbook/domain/brain/features.md#atlas-edges]
feature-flag: .devbook/domain/brain/context.md#lobes-atlas
related: [.devbook/domain/brain/requirements.md#lobes-atlas, .devbook/domain/brain/features.md#para-organization, .devbook/domain/devbook/features.md#repository-devbook-areas, .devbook/design/component-libraries.md#diagram-and-graph-strategy, .devbook/design/color-scheme.md#the-brains-accent, .devbook/design/interaction-guidelines.md#motion-and-reduced-motion, .devbook/design/interaction-guidelines.md#atlas-maps, .devbook/design/accessibility.md#target-sizes-and-text, .devbook/design/accessibility.md#focus-visibility]
```

See the Brain and the devbook of every repository registered on this machine in one atlas. It opens full-window from the shell header's **Atlas**, in place of whatever was on screen. It draws each of them as a brain: drag to rotate it, scroll to zoom. Each note or chapter on a brain is a **mark**, the same thing [Atlas edges](#atlas-edges) calls a node.

Its close button, Escape and a second press of **Atlas** return to where the person was:

- the main view;
- the takeover that was up;
- the Devbook, when its button opened the atlas.

If that takeover has since been switched off, they return to the main view instead, and the tooltip names the main view.

**Scopes.** The atlas draws what the shell header's repository scope selects: one member is that scope alone; several, or none pressed (every repository), is **All** with just those. Ghost devbooks are in no repository scope, so a **Ghosts** toggle at the top right, offered while one exists, draws every ghost in All too. A change of what is drawn [eases the camera home](requirements.md#requirement-a-new-layout-eases-the-camera-home) in about half a second.

| Scope | The atlas shows |
| --- | --- |
| **All** | The Brain in the middle, each devbook in view as a smaller brain around it |
| **Brain** | The Brain alone, by region |
| One per devbook | That devbook alone, by region, with a Brain hub beside it |

When nothing in scope has a devbook, such as a repository with none pressed alone,
the atlas says so in words and offers another pick or **Ghosts**. It never draws
an empty map or everything.

**Layout.** The map fills the atlas with the title, the panel and scope card, the controls and chips, the list of marks and the foot over it. A narrow window stacks them in one column. Where each sits is [Atlas Maps](../../design/interaction-guidelines.md#atlas-maps).

**The idle turn.** The brains turn slowly on their own while nobody touches them, and **Pause** holds the turn; when it starts, stops and pauses is the recorded deviation in [Motion and Reduced Motion](../../design/interaction-guidelines.md#motion-and-reduced-motion).

**The camera.** The brains move like a globe in the hand: [a drag turns them](requirements.md#requirement-a-drag-turns-the-brains-like-a-globe-in-the-hand), and [a scroll zooms toward the pointer](requirements.md#requirement-a-scroll-zooms-toward-the-pointer). How the camera eases and how far it zooms is [Atlas Maps](../../design/interaction-guidelines.md#atlas-maps).

A press on brains still turning only stops them and selects nothing. A press on a mark that does not move selects the mark and leaves the camera where it is. [A region or Labels toggle leaves the camera as it was](requirements.md#requirement-a-region-or-labels-toggle-leaves-the-camera-as-it-was), and [reduced motion holds the atlas still](requirements.md#requirement-reduced-motion-holds-the-atlas-still).

A repository alias the Brain links to that is not registered on this machine is a **ghost devbook**. It is drawn dashed in All while **Ghosts** is on, and its row in the panel steps into it alone, with its own card. Wherever it is drawn, it shows only its outline and the chapters the notes name, in the link's own words, because the atlas reads no repository ([Atlas edges](features.md#atlas-edges)).

**Brain regions.** A note's region comes from its PARA area; its `para` field wins over its folder ([PARA organization](features.md#para-organization)).

| Region | Brain notes |
| --- | --- |
| Frontal | Projects |
| Parietal | Areas, Resources, and any area `CONVENTIONS.md` declares beyond PARA |
| Temporal | People |
| Occipital | The repository chapters the notes link to |
| Cerebellum | Journal and the inbox |
| Brain stem | The area roots and `CONVENTIONS.md` |

Archive is no region: its notes are the faint dust around the outside.

**Devbook regions.** A chapter's region comes from its folder.

| Region | Devbook folder |
| --- | --- |
| Frontal | `arc42/` |
| Parietal | `tech/` |
| Temporal | `domain/` |
| Occipital | `design/` |
| Cerebellum | `ai/` |
| Brain stem | Each folder's convention root and the reading-order roots |

[Parietal starts hidden](requirements.md#requirement-a-devbook-chapters-region-comes-from-its-folder) in each devbook's scope, and the panel still lists it with its count. All has no region chips, so technology there has a toggle of its own, **Tech**, after **Labels** and **Pause** at the top right.

**Hubs and ghost chapters.** The Brain stem holds one hub for `CONVENTIONS.md` and one for each area. Occipital draws the repository chapters the notes link to as one hub per repository alias, with a bundle to each chapter. A chapter of a note takes the note's region, and a PARA area kept under another folder name keeps its region.

A chapter a registered devbook's index does not hold is drawn dashed inside that devbook, in the link's own words, and so is every chapter the notes name in a devbook not indexed yet. [The chip says which is missing](requirements.md#requirement-a-chapter-of-a-devbook-not-indexed-yet-says-the-index-is-missing), the chapter or the index.

**Counts.** Each scope counts its marks per region, its notes or chapters without the hubs, and the Brain notes that link into it. The Brain's count is the notes that link into any devbook. In All, the tag over each brain gives its name and count; a ghost devbook, which has no count here, reads *not registered* instead.

**Colour and bundles.** Brain marks and devbook marks take the colours of [The Brain's accent](../../design/color-scheme.md#the-brains-accent), and [bundles show the links](requirements.md#requirement-brain-and-devbook-marks-keep-their-colours-and-bundles-show-the-links), as in [Atlas edges](features.md#atlas-edges). In a devbook's scope, a Brain hub floats beside the devbook with those same bundles.

**The left panel.** In All it lists the scopes in view, each with its count. A registered one's row asks the header's scope for it alone, and a ghost's row steps into that ghost. With no header to ask, the rows are a plain legend. In a single scope it lists that scope's six regions, each with what it holds and its count; a row shows or hides the region. The panel's heading names what it lists: **Scopes**, **Anatomical regions** for the Brain, **Devbook folders** for a devbook.

**The top right.** **Labels** and **Pause** sit beside the close button, then **Tech** in All and **Ghosts** while a ghost exists. In a single scope **All** and **None** follow, with one chip per region under them, named by a short code such as `FRO` or `ARC`. All has no chips.

A chip shows or hides what it names, as the panel's row does. **All** and **None** act on the current scope only, so regions hidden in another scope stay hidden.

In a scope, **None** hides the Archive dust with the regions, so nothing is left on the map or in the list, and **All** shows it again. The dust has no chip or row of its own, so showing one region after **None** leaves it hidden until **All**. The picture's **All** is named *All regions* for a screen reader or speech input.

**The scope card.** Below the list, a scope card names the scope with its counts and says when its index was last built, such as "Indexed 4 minutes ago" or "Not indexed yet". It offers one action:

| Scope | The card's action |
| --- | --- |
| All | **Step into the Brain**, which asks the header's scope for the Brain alone |
| The Brain | **Open in the pane** |
| A devbook | **Open devbook** |
| A ghost devbook | **Register repository**, which opens the Repositories settings, and **Back to all scopes** |

With no header to ask, All's card offers none. A ghost devbook has no index of its own here, so its card gives no time. Coming back from the Repositories settings reopens the atlas on that ghost, with the same way back. Once the alias is registered, the header's scope selects that repository and the atlas follows it.

**The foot.** The map's bottom edge holds the hint "Drag — rotate · Scroll — zoom", which ends with the zoom level. An orientation marker beside it draws the superior, anterior and left axes turning with the camera.

**Every control.** [Every atlas control is a full-size button](requirements.md#requirement-every-atlas-control-is-a-full-size-button), sized and focused as [Target Sizes and Text](../../design/accessibility.md#target-sizes-and-text) and [Focus Visibility](../../design/accessibility.md#focus-visibility) require.

**Selecting a mark.** A mark selected on the map or in the list opens its details, as [Atlas edges](features.md#atlas-edges) does. A Brain note offers to open it in the pane. A chapter a note links to shows the link's chip: gold opens that repository's devbook at the chapter, dashed says why it cannot be followed. A devbook's own chapter opens in its devbook. Following any of them, or the card's **Open in the pane** or **Open devbook**, gives the Devbook the screen and closes the atlas.

**Browsing the list.** [The keyboard browses the list beside the map without opening details](requirements.md#requirement-the-keyboard-browses-the-list-without-opening-details).

**No index yet.** [The atlas offers to build the index](requirements.md#requirement-without-a-brain-index-the-atlas-offers-to-build-one) instead of drawing an empty map.

Building runs the refresher that builds the index in the background. The map takes the empty state's place once the index exists. A build that fails, or finds nothing to index, says why and keeps the offer. A host that cannot build the index offers only **Back to notes**, which leaves the atlas as the close button does.

**Where it opens.** [The Devbook pane's **Atlas** button follows the flag](requirements.md#requirement-the-panes-atlas-button-follows-the-flag); no atlas draws the stack.

## Capture into the Brain

```meta
type: feature
depends-on: [.devbook/domain/brain/features.md#brain-mode-of-the-devbook-pane]
related: [.devbook/domain/brain/requirements.md#capture-into-the-brain, .devbook/domain/inbox/features.md#route-to-brain, .devbook/domain/inbox/features.md#create-plan-from-an-item, .devbook/domain/inbox/domain.md#itemtriaged]
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainCaptureTests, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainNoteWriterTests, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.BrainNoteTextTests, unit:dotnet:Backlog.Modules.Brain.UnitTests.InboxBrainTargetTests.A_project_note_lands_in_the_projects_area_naming_the_plan_s_tag, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.BrainNoteDestinationsTests, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.Mcp.BrainScopeToolsTests.A_capture_lands_in_the_inbox_area_and_reads_back_as_written]
```

```mermaid
flowchart LR
    Capture[Capture in the pane] --> Writer
    Triage[To Brain from Inbox triage] --> Writer
    Tool[capture_note over MCP] --> Writer
    Plan[Create plan's project note] --> Writer
    Writer[One writer, IBrainNoteWriter] --> Note[A new note in the inbox area, or the area or project named]
```

Get a thought into the Brain without leaving what is on screen. In Brain mode the pane header carries **Capture**: a title and a Markdown body, written as a new note with its `meta` block in the Brain's inbox area. That area is `_inbox` under the PARA default, or the area `CONVENTIONS.md` marks as the inbox. Inbox triage writes the same kind of note through its **To Brain** route, from a capture or an Inbox note, keeping the title and body.

The writer takes a target area: an area's folder, or a folder below one such as a project's (`someday`, `projects/launch`). With none it writes into the inbox area. A target that is not one of the Brain's areas, or climbs out of the Brain or into a dot-folder, is refused in words and nothing is written. The writer also lists where a note can go, which is the list To Brain's destination picker and the clarify queue's **Change…** show ([Route to Brain](../inbox/features.md#route-to-brain)). The list is the area tabs the pane draws, with the projects beside the projects area. A [lens folder](#life-lens) gives a note its life and a [collection](#collections) gathers it by its type wherever it is filed, so neither is a destination, whether declared or found on disk. A write that names such a folder still lands there. Create plan's **Also start a project note** writes through it too, into the projects area, with the plan's Roadmap Tag already in the note's `roadmap` list ([Create plan from an item](../inbox/features.md#create-plan-from-an-item)).

[Typed text never becomes structure](requirements.md#requirement-typed-text-never-becomes-structure): a heading, fence or meta block typed into a capture gets a zero-width space just before its marker, invisible when read.

The note's file is named after its title (`Ideas for the sync` is `ideas-for-the-sync.md`), in whichever folder it lands. A name already taken gets `-2`, `-3` and on, so capture never overwrites a note already in the Brain. Capture only creates notes; appending a link to an existing note is [Cross-Linking](domain.md#cross-linking)'s job, beside it ([Bi-directional linking](#bi-directional-linking), local ADR 0052). Its `meta` block says `type: note` and its [source](domain.md#note-source), `manual` from Capture and `inbox` from To Brain. Once written, the pane opens it. An assistant calls the capture tool over MCP ([MCP Brain scope](#mcp-brain-scope)).

## MCP Brain scope

```meta
type: feature
depends-on: [.devbook/domain/brain/features.md#capture-into-the-brain]
related: [.devbook/domain/brain/requirements.md#mcp-brain-scope, .devbook/arc42/adr/0012-backlog-is-an-mcp-server-inside-the-desktop-app.md, .devbook/domain/devbook/features.md#review-notes-in-a-chapter]
tests: [unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.Mcp.BrainScopeToolsTests, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.Mcp.BrainReviewToolTests, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.Mcp.DevbookToolsCreationTests.A_host_without_the_brain_ports_still_builds_the_devbook_tools]
```

Let an assistant read and write the Brain through the same tools it uses on a repository devbook. The knowledge tools the app serves over MCP take the Brain as `#brain` in place of a repository's `owner/name`. They list the contexts, read a chapter, and list and resolve the reader's [remarks](../devbook/domain.md#remark).

The spelling is not the empty string the shell stores for the Brain (local ADR 0027 §5). An empty repository argument is already refused as missing, and a session that forgot it must never be handed the person's own notes. On these tools that refusal names both things the argument can be: an `owner/name`, or `#brain`. It is not `brain`, which a repository could be called. A GitHub owner or name cannot hold a `#`, and a configured repository line that starts with one is a comment. So `#brain` matches no repository, and is matched before any repository is looked up.

A Brain note is named by its path from the Brain's root (`projects/plan.md`), never under a dot-folder and never through a link out of the folder. The remarks on it are the ones the reader left on the Brain, and a remark is resolved only under the scope it belongs to.

The same spelling addresses a note from outside the Brain: `#brain:<path from the Brain's root>`. A plan's Knowledge Ref and a task's Devbook references may hold it ([Knowledge Ref](../work/domain.plan.md#knowledge-ref), local ADR 0053). An assistant that lists a task's references gets the address, and reads the note by passing `#brain` and the path to the read tool. It resolves only for the Brain's owner; for anyone else, and where no Brain is set, it reads as unresolved.

The capture tool, `capture_note`, [writes through the pane's writer](requirements.md#requirement-the-capture-tool-writes-into-the-inbox-area). It applies the same guard on the text and writes source `manual`. A second capture with the same title is a second note. The tool answers the note's path from the Brain's root, which the read tool takes as it is. Where no Brain is set, or the host has none, the tools say so in words rather than failing.

An action an assistant hears goes to the Inbox instead, through `capture_to_inbox`, so it reaches clarify ([Work the queue over MCP](../inbox/features.md#work-the-queue-over-mcp), local ADR 0054).

`list_brain_reviews` answers the notes whose `review` date has come, oldest first, each with its path from the Brain's root ([A note's review date comes due](requirements.md#requirement-a-notes-review-date-comes-due), local ADR 0054 §6). It compares against today unless the call names a day. A note whose value is no `YYYY-MM-DD` date is listed under warnings and left out, never an error. Like `capture_note` it is the Brain's alone and takes no scope, and like it, it says so in words when no Brain is set or the host has none. Under `toArchive` it also lists every finished plan's project note still in the projects area, with the plan that gathers it ([Archiving a finished plan's project note](../work/features.plan.md#archiving-a-finished-plans-project-note), local ADR 0052 §5).

