# Inbox

```meta
type: features
```

> Features and sub-features this bounded context supports, described in
> business/ubiquitous language rather than implementation terms.

## Incoming queue

```meta
type: feature
related: [.devbook/domain/capture/features.md#normalized-delivery]
```

**Capture intake and acknowledgement**

The replica document and its `capture` kind token are
decided in `.devbook/arc42/adr/0009-captures-are-a-document-kind-on-the-replica.md`.

```mermaid
sequenceDiagram
    participant P as Phone / IDE
    participant S as Sync Service (replica)
    participant M as Desktop sync client
    participant I as Inbox intake
    participant O as Inbox outbox
    participant A as Attachment store (via sync)

    P->>A: PUT /api/sync/attachments/{id} (each file first)
    P->>S: POST /api/sync/inbox (title, source, attachments: metadata)
    S->>S: write document, type = capture
    M->>S: GET /api/sync/tasks?since=cursor
    S-->>M: documents, captures among them
    M->>I: ReceiveAsync(capture)
    alt unknown id, live
        I->>I: create item with the capture's id, record its attachments, save (Received)
        loop each attachment still waiting
            I->>A: GET /api/sync/attachments/{id}
            A-->>I: bytes
            I->>I: check sha256, write into the item's folder — Downloaded, or Failed with the reason
        end
    else known id, live, later stamp, new words, still open
        I->>I: take the copy's title and body (Updated)
    else known id, live
        I->>I: record attachments it lacks, fetch waiting ones (AlreadyKnown)
    else known id, tombstoned, still open
        I->>I: archive the item, owing nothing (Withdrawn)
    else otherwise
        I-->>M: AlreadyKnown / Ignored
    end
    Note over I,O: later — the reader routes or archives the item
    I->>O: acknowledgement pending
    M->>O: ListPendingAsync()
    M->>S: POST /api/sync/tasks (tombstones of the capture documents, batched)
    S-->>M: accepted
    M->>O: MarkSentAsync(ids)
    P->>S: GET /api/sync/inbox
    S-->>P: the capture is no longer listed
```

- The intake decides by id and status and parses no token. Every case has an
  answer and none is an error, because the caller is the sync client and an error
  would replay the page for ever. For the same reason, a file entry
  no fetch could honour is left off the item rather than thrown. A file that
  fails to download leaves the item Received.
- Only a route, archive or delete of a
  [replica-backed item](domain.md#replica-backed-item) puts an acknowledgement
  in the outbox. An item archived *because* the replica already carried a
  tombstone owes nothing.
- The acknowledgement is durable on the item, so a decision taken offline
  reaches the phone on the first push that succeeds.
- A deleted item's acknowledgement is kept beside the item store and is all
  that is left of the item. Until it is sent, a replay of the capture is
  `AlreadyKnown` rather than a new item. A copy the phone reworded, stamped at
  or after the deletion, owes the tombstone again under a later stamp.
- The desktop's own tombstone, its [sync echo](domain.md#sync-echo), comes back
  on the next pull as a known id it has already decided on: `AlreadyKnown`,
  nothing written. A second desktop still holding the item open archives it
  instead.
- The phone's own Delete acknowledges the same way: the service tombstones the
  capture document. The tombstone wins over any live copy whatever their stamps,
  so an edit landing while the desktop decides cannot bring the capture back.

Receive normalized Inbox Items from all Capture sources into a single shared
queue. New items default to `unprocessed` and are read newest first by capture
timestamp. Every row leads with its `Content Kind` and its `Source`, so the
reader sees what a thing is and who sent it before deciding on it. The selected
item opens in a detail view shaped by its kind.

The rows are grouped by the day they were captured: **Today**, **Yesterday**,
then the date ("Thu 10 Sep", with the year when it is not this one)
([Rows are grouped by day](requirements.md#requirement-rows-are-grouped-by-day)). On the desktop the Inbox takes the whole screen in place of
the main view. It has three columns: the side menu, the rows, and the detail of
the chosen item.

**Deferred** is the one [slice](domain.md#slice) without day
headings. Its rows run in the order they come back, soonest review date first.

A row is a tile with:

- the kind's mark;
- the title;
- a line saying what kind of thing it is and where it came from ("Article · Web
  clipper");
- how long ago it arrived.

A row whose item has a [suggestion](#classification-and-enrichment)
the reader can take says **suggested** under its age. Tags and
repositories are shown in the detail, not on the row.

### Add by hand

```meta
type: sub-feature
related: [.devbook/domain/inbox/domain.md#capture-source, .devbook/domain/capture/domain.md#capture-source, .devbook/domain/capture/features.md#run-capture-now, .devbook/domain/inbox/requirements.md#columns]
tests: [unit:dotnet:Backlog.Modules.Inbox.UnitTests.CaptureItemTests]
```

The queue's header offers two ways in. The **capture field** is for a thing the
reader has in their head right now. **Capture now** runs the watched sources,
and the **Sources** button beside it opens them
([Run capture now](../capture/features.md#run-capture-now)).

The capture field sits in the header, always open. Its keys, Enter,
Shift+Enter, Ctrl+Enter and Escape, are the first four requirements of
[Columns](requirements.md#columns).

It asks only for a title and optional notes, because a field that asked where
the item goes would ask for triage before the item exists. While the notes are
open, Enter files the notes with the title too, so nothing written under it is
dropped. Escape discards the notes with the editor, so notes nobody can see are
never filed with the next Enter. A capture that fails leaves the title in the
field to try again.

The result is a [Capture (manual)](domain.md#capture-manual), captured and
received at the same instant. It lands unfiled in the queue and opens in the
detail beside it. It needs no paired device, which makes it the offline path and
the way an inbox is seeded without a phone. An assistant captures the same way
over MCP ([Work the queue over MCP](#work-the-queue-over-mcp)).

### Capture attachments

```meta
type: sub-feature
related: [.devbook/domain/inbox/requirements.md#capture-attachments, .devbook/domain/inbox/domain.md#attachment, .devbook/domain/inbox/domain.md#attachment-folder, .devbook/arc42/adr/0014-attachments-travel-through-a-blob-store-beside-the-replica.md]
tests: [unit:dotnet:Backlog.Modules.Inbox.UnitTests.AttachmentIntakeTests, unit:dotnet:Backlog.Modules.Inbox.Adapters.UnitTests.FileSystem.InboxBacklogTargetTests.A_plans_task_entries_carry_the_items_attachment_folder, unit:dotnet:Backlog.Desktop.UI.UnitTests.InboxPaneTests.A_captured_picture_is_a_thumbnail_and_a_captured_file_is_a_row_with_open, unit:dotnet:Backlog.Desktop.UI.UnitTests.InboxPaneTests.Clicking_a_picture_previews_it_in_the_app_and_open_in_external_app_hands_it_over, unit:dotnet:Backlog.Desktop.UI.UnitTests.InboxPaneTests.A_file_that_failed_to_download_shows_why_and_retry_brings_it_down, unit:dotnet:Backlog.Desktop.UI.UnitTests.InboxPaneTests.A_file_not_fetched_yet_says_it_is_waiting_and_a_picture_not_on_disk_is_a_row]
```

A thought captured on the phone often comes with a photo, a screenshot or a
PDF. The reader sees it on the desktop while deciding what to do with
the item.

The item arrives first with the list of files the
capture named, and the desktop then downloads each file into the item's
[attachment folder](domain.md#attachment-folder). A file that cannot be
downloaded [does not hold up the capture](requirements.md#requirement-a-capture-lands-whatever-happens-to-its-files)
or the rest of the sync. It shows why it did not arrive, and its **Retry**
[tries it again](requirements.md#requirement-a-person-can-retry-a-failed-file).

In the detail view, pictures show as thumbnails above the body. Clicking one
previews the picture inside the app, and the preview's **Open in external
app** hands it to the system viewer. Every other file shows as a row with its size and an **Open**
action. A file still on its way reads *Waiting to download*.
[An item's kind follows its files](requirements.md#requirement-an-items-kind-follows-its-files).

[Routed tasks carry the item's files](requirements.md#requirement-routed-tasks-carry-the-items-files)
as their attachment. Create plan hands it on the same way, and the
drafter itself never sees it.

### Organise into lists and groups

```meta
type: sub-feature
related: [.devbook/domain/inbox/domain.md#inbox-list, .devbook/domain/inbox/domain.md#inbox-group]
tests: [unit:dotnet:Backlog.Modules.Inbox.UnitTests.OrganizerTests]
```

A side menu beside the queue holds a fixed **Inbox** entry for what is unfiled
and a fixed **Deferred** entry for what was put aside (see [Defer](#defer)).
The reader's own groups and lists follow, each with a count of the items still
waiting in it. Lists and groups are created, renamed, moved between groups, ungrouped and
deleted in place, from the menu itself.
[Deleting a list returns its items to the inbox](domain.invariants.md#invariant-deleting-a-list-unfiles-its-items).
They are the reader's own, local to the machine and never synced, and a
fresh workspace is seeded once with a default set.

### Filter by content kind

```meta
type: sub-feature
related: [.devbook/domain/inbox/domain.md#content-kind, .devbook/domain/inbox/requirements.md#columns]
```

A row of pills sits over the rows, one per `Content Kind` present in the slice,
each with its count, [led by **All**](requirements.md#requirement-kind-pills-are-led-by-all).
Toggling kind pills narrows the rows to those kinds. The pills are a lens over a list, never a
place an item goes.

## Triage workflow

```meta
type: feature
depends-on: [.devbook/domain/inbox/features.md#incoming-queue]
```

Review unprocessed items one by one or in batch and take an action per item.

### Per-item triage actions

```meta
type: sub-feature
related: [.devbook/domain/inbox/requirements.md#columns, .devbook/domain/inbox/requirements.md#clarify-outcomes, .devbook/arc42/adr/0054-clarify-outcomes-follow-gtd-and-each-item-has-one-home.md]
```

The reader routes an item to Tasks or To Brain, defers, archives or deletes
it. Along the way the reader may tag it, assign repositories and annotate it.
[The source link and capture instant never change](domain.invariants.md#invariant-source-link-and-capture-instant-never-change).

Each decision is one outcome of the GTD clarify step, and each item ends in one
home (local ADR 0054): the Inbox lets it go, the Brain keeps what is not
actionable, and the backlog holds every commitment.

| Decision | Key | Outcome |
| --- | --- | --- |
| Archive | **a** | Trash, kept findable |
| Delete | — | Trash |
| To Brain | **b** | Reference, filed where the destination picker points |
| To Event | **e** | A Spotted [knowledge event](../events/domain.md#knowledge-event), while the Events area is on |
| Defer | **d** | The tickler: back on its review date |
| Someday | **s** | A note in the Brain's `someday` area |
| Done now | **n** | A task created already ticked |
| Waiting for | **w** | A task with a [waiting-for](../work/domain.md#waiting-for) |
| Move to backlog | **r** | A task, optionally with a due date or in My Day |
| Create plan | — | A plan |
| Merge | — | A comment on a task already tracked |

Someday, Done now, Waiting for, the destination picker, and the due date or My
Day on Move to backlog are built ([Route to Brain](#route-to-brain),
[Route to Tasks](#route-to-tasks)).

The decisions sit in a bar fixed at the foot of the detail, each naming its
key: **Move to backlog**, **To Brain**, **Someday**, **Done now**, **Waiting
for**, **Move to list**, **Defer** and **Archive**, with **To Event** after To Brain while the
[Events area](../events/context.md#events-area) is on
([The decisions stay at the foot of the detail](requirements.md#requirement-the-decisions-stay-at-the-foot-of-the-detail)). Delete, tags and
repositories stay in the detail itself, because they are not the decision the
item is waiting for.

### Act on several at once

```meta
type: sub-feature
related: [.devbook/domain/work/features.md#bulk-editing, .devbook/domain/inbox/requirements.md#act-on-several-at-once, .devbook/domain/inbox/features.md#filter-by-content-kind]
tests: [unit:dotnet:Backlog.Modules.Inbox.UnitTests.BatchTests, unit:dotnet:Backlog.Desktop.UI.UnitTests.InboxPaneTests]
```

Acting on several items mirrors [bulk editing](../work/features.md#bulk-editing) in the Tasks pane.
Captures that belong in the same place are handled at once instead of item by
item, and the two panes pick things the same way:

- **Select** puts a box beside every row of the open [slice](domain.md#slice).
- Shift extends a run from the last box pressed.
- A bar over the list keeps a running count of what is picked. It holds a box
  that takes every row shown, and a way back out.

Five acts are offered across the selection:

- **Archive**;
- **Move to list**;
- **Tags**, which adds tags or takes one tag off;
- **Repositories**;
- **Move to backlog**, which routes the selection as one
  [batch](#route-a-batch-to-tasks).

Each of the first four is the same decision the item's own detail makes,
[applied to each picked item in turn](requirements.md#requirement-each-item-is-decided-by-its-own-act).
Tags are [added](requirements.md#requirement-tags-are-added-not-replaced), and repositories replace what
each item targeted before. The tags and repositories of an item already routed
or archived are what that decision was made with
([A decided item keeps its tags and repositories](requirements.md#requirement-a-decided-item-keeps-its-tags-and-repositories)).

Picking a set is separate from choosing the item the detail shows.

### Quick-triage shortcuts

```meta
type: sub-feature
related: [.devbook/domain/inbox/requirements.md#triage-from-the-keyboard, .devbook/design/accessibility.md#keyboard-navigation, .devbook/domain/inbox/requirements.md#clarify-outcomes]
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.InboxKeyboardTriageTests, unit:dotnet:Backlog.Desktop.UI.UnitTests.InboxSomedayDoneNowTests, unit:dotnet:Backlog.Desktop.UI.UnitTests.InboxWaitingForTests]
```

With the Inbox pane in use, a triage session runs from the keyboard:

| Key | Act |
|---|---|
| **j** / **k** | Next / previous row |
| **a** | Archive |
| **d** | Offer review dates to defer to: tomorrow, next week, next month, or no date |
| **l** | Open Move to list |
| **r** | Move the item to the backlog |
| **b** | Route it [To Brain](#route-to-brain) |
| **e** | Route it [To Event](#route-to-event), while the Events area is on |
| **s** | Route it [Someday](#route-to-brain), into the Brain's `someday` area |
| **n** | Done now: route it to a task created already ticked |
| **w** | Waiting for: ask who it waits on, then route it to a task that waits on them |
| **g** | Go to its tags |
| **x** | Pick it for an [act on several at once](#act-on-several-at-once) |
| **t** | Start [triage mode](#triage-mode), as the header's **Start triage** button does |
| **u** | Undo the latest decision of the session ([Undo a decision](#undo-a-decision)) |
| **?** | Open the **Shortcuts** dialog |
| **Escape** | Leave the mode the reader is in |

The Tasks pane binds no letters, so **Escape** is the one key the two panes
share. [A key does what its button does](requirements.md#requirement-a-key-does-what-its-button-does),
and no more.

A key pressed while typing is typing
([A key in a field types](requirements.md#requirement-a-key-in-a-field-types)). The browser decides this as the key goes down, because a decision made on the
server arrives one key late.

The **Shortcuts** dialog in the pane's header lists the keys, and the buttons
they stand for name them in their titles.

### Triage mode

```meta
type: sub-feature
depends-on: [.devbook/domain/inbox/features.md#quick-triage-shortcuts]
related: [.devbook/domain/inbox/requirements.md#triage-from-the-keyboard, .devbook/domain/inbox/features.md#ai-triage-cards, .devbook/domain/inbox/features.md#undo-a-decision, .devbook/domain/inbox/features.md#inbox-zero]
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.InboxKeyboardTriageTests, unit:dotnet:Backlog.Desktop.UI.UnitTests.InboxTriageModeTests]
```

```mermaid
flowchart TD
    A["A decision is taken"] --> B{"Another row after this one?"}
    B -->|yes| C["The next row"]
    B -->|no| D{"An item still waiting?"}
    D -->|yes| E["The first item still waiting"]
    D -->|no| F["Inbox zero"]
```

**Start triage** in the header, or **t**, shows one item at a time, full width.
From the top down the screen holds:

- **Progress.** **Back to the list** (**Esc**), a bar, and beside it the
  session's count ([Triage counts the session](requirements.md#requirement-triage-counts-the-session)).
  The bar fills with the rows
  decided since triage began, and an item that arrives during triage is counted
  after those rows. Previous (**k**) and **Skip** (**j**) step without deciding.
- **The item**: its kind, its source and when it was captured, then its title,
  notes and tags. The tags are the field **g** goes to.
- **AI cards**, up to three, numbered from **1** — see [AI triage
  cards](#ai-triage-cards). The rule-based suggestions follow, numbered after
  them. With no AI card shown, the suggestions are numbered from 1.
- **Move to backlog in**: a repository picker with one box per configured
  repository, each with its [identity
  edge](../../design/color-scheme.md#the-identity-edge). The boxes start from
  the repositories the AI card answer named, marked **AI**, else from the
  item's own; ticking one writes the item's repositories. The hint says what
  **r** makes: "one entry", "n linked entries", or "one entry, in the Brain". With no
  repository ticked, the pickers read **Brain**, where the entry is filed.
  More than one makes one linked task per repository ([Route to Tasks](#route-to-tasks)).
- **The decisions** as large buttons, each naming its key: Move to
  backlog (**r**), To Brain (**b**), Someday (**s**), Done now (**n**), Waiting
  for (**w**), Move to list (**l**), Defer (**d**) and Archive (**a**).
- **Due** and **Add to My Day**, under the repository picker, beside Move to
  backlog: the date and the My Day choice **r** gives every task it makes
  ([Route to Tasks](#route-to-tasks)).

Beside the item an **Up next** list shows the next four items in the order
triage will show them. Under it, **Just decided** shows the session's last
decision as "*title* → *what became of it*", with **Undo** (**u**).

The decisions that move on are archive, defer, move to a list, move to the
backlog, To Brain, Someday, Done now, Waiting for and merge into a task. A reader who skipped items with **j** finds them
again past the last row, and [Inbox zero](#inbox-zero) follows when none is left.
Tags and repositories are not decisions and leave the reader where they are. Escape, or
**Back to the list**, [keeps the reader's place](requirements.md#requirement-leaving-triage-keeps-the-readers-place).

### AI triage cards

```meta
type: sub-feature
depends-on: [.devbook/domain/inbox/features.md#triage-mode]
related: [.devbook/arc42/adr/0023-inbox-items-may-be-read-by-the-foundry-model.md, .devbook/domain/inbox/requirements.md#ai-triage, .devbook/domain/inbox/features.md#merge-into-a-task, .devbook/domain/inbox/features.md#route-a-batch-to-tasks, .devbook/arc42/adr/0054-clarify-outcomes-follow-gtd-and-each-item-has-one-home.md]
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.InboxTriageModeTests, unit:dotnet:Backlog.Desktop.UI.UnitTests.InboxTriageAdviceStateTests, unit:dotnet:Backlog.Desktop.UI.UnitTests.InboxSomedayDoneNowTests, unit:dotnet:Backlog.Infrastructure.AzureFoundry.UnitTests.AzureFoundryInboxTriageAdvisorTests]
```

When the reader opens an item in triage, the Azure Foundry model reads it
against the open backlog and the rest of the inbox. Triage shows what it
noticed as at most three cards, under the heading **AI noticed**.
`.devbook/arc42/adr/0023-inbox-items-may-be-read-by-the-foundry-model.md`
settles what is sent, and when.

- **Probably a duplicate.** The open backlog task, or the other unprocessed
  capture, this item seems to repeat, with the reason in a few words, both
  shown side by side. Its main act is **Merge into the entry** ([Merge into a
  task](#merge-into-a-task)); for another capture it is **Archive as a
  duplicate**. When another unprocessed capture also matches the item, it is
  shown too, and **Merge all three** folds both captures into the task as one
  decision. **Compare** opens the two side by side; **Not a duplicate** turns
  the card down.
- **Group into a plan.** A plan name, and the other unprocessed captures that
  belong with this one, with the reason. Its main act, **Make the plan**, opens
  the [batch](#route-a-batch-to-tasks) panel on the item and those captures.
  **Dismiss** turns the card down. **Add to an existing plan…** opens a picker
  of the backlog's open plans by title, which Tasks lists to the Inbox through
  the `IBacklogPlanSource` port. A plan is open while any of its Roadmap Items is
  unfinished, by the rule the roadmap draws them with, and only a tag the route
  accepts is offered. Picking one moves those captures and then the item to the backlog as
  [Move to backlog](#route-to-tasks) does, a task per assigned repository, every
  task wearing that plan's `+tag`. It never runs a plan import,
  which would clear the plan's entries that have not started. A capture the
  route refuses stops the run there, and the item stays on screen. The whole
  addition is one decision to [undo](#undo-a-decision). With no open plan, the
  picker says so and points at **Make the plan**.
- **Someday, not now** or **Done in two minutes.** The clarify outcome the
  model reads the item as (local ADR 0054), with the reason. Its main act,
  **Keep for someday** or **Record as done**, takes [Someday](#route-to-brain)
  or [Done now](#route-to-tasks) as the decision bar does; Keep for someday is
  disabled, with the reason, while Someday is. **Dismiss** turns the card down.
- **Waiting on *who*.** The model reads the item as Waiting for and names who
  has the next step, with the reason; a reading that names no one shows no
  card. Its main act, **Set up waiting for**, opens the Waiting for dialog
  filled with that name and no follow-up date. The reader confirms or edits
  it, and confirming routes the item as **w** does. **Dismiss** turns the card
  down.

The model is asked once per item per app session. **Ask again**, in the AI
section, asks once more for the item shown. It is offered once the first answer
is in, whether that answer held cards, held none or failed, and also when the
reader has turned every card down. With no card left the section reads "No AI
cards to show". While a call is out the button reads **Asking…** and is
disabled. The cards on screen stay until the new answer replaces them, and a call
that fails leaves them as they were. A card the reader dismissed for the item comes back only when the new answer carries it.

The cards shown are numbered from **1** in that order, and each is taken with
its number key, as a suggestion is. The rule-based suggestions are numbered after
the cards. A card the model has nothing to say about is not shown.

[Without Foundry](requirements.md#requirement-without-foundry-no-ai-surface-is-shown), or
[after a failed call](requirements.md#requirement-a-failed-call-hides-the-cards), no card is shown.

### Merge into a task

```meta
type: sub-feature
depends-on: [.devbook/domain/inbox/features.md#ai-triage-cards]
related: [.devbook/domain/inbox/requirements.md#merge-into-a-task, .devbook/domain/inbox/features.md#archive, .devbook/domain/work/features.md#task-creation]
```

A capture that repeats a task already in the backlog is folded into that task
rather than filed a second time:
[the task gets a comment and the capture is archived](requirements.md#requirement-merging-comments-on-the-task-and-archives-the-capture)
as its duplicate. The task keeps everything it had.
Merging is a decision of the session and can be undone ([Undo a
decision](#undo-a-decision)).

### Undo a decision

```meta
type: sub-feature
related: [.devbook/domain/inbox/requirements.md#undo-a-decision, .devbook/domain/inbox/features.md#triage-mode]
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.InboxUndoTests, integration:dotnet:Backlog.Desktop.UI.UnitTests.UndoOutlastsSyncEchoTests, unit:dotnet:Backlog.Modules.Inbox.Adapters.UnitTests.FileSystem.InboxUndoRouteTests, integration:dotnet:Backlog.Modules.Work.UI.UnitTests.CreatePlanUndoAcrossRoadmapTests, unit:dotnet:Backlog.Modules.Inbox.UnitTests.UndoDecisionTests, unit:dotnet:Backlog.Desktop.UI.UnitTests.InboxPaneTests.Undoing_a_plan_with_a_project_note_takes_its_roadmap_item_back_too]
```

```mermaid
flowchart TD
    U["u, or Undo beside the last decision, takes the newest one not yet undone"] --> R{"The undo"}
    R -->|succeeds| O["The item is open again where it was before"]
    R -->|is refused| D["The undo is dropped, so the next u reaches the decision before it"]
    R -->|fails: the store could not take the decision back| S["The undo stays on top and says it could not be done. The decision still stands and counts. The next u tries it again"]
```

Every decision taken in this session can be taken back, newest first, until the
app closes:

- archive;
- defer;
- move to a list;
- move to the backlog;
- Create plan;
- merge into a task;
- To Brain and Someday;
- Done now;
- Waiting for, which is undone as Move to backlog is;
- To Event;
- Add to an existing plan, undone as Move to backlog is, every capture at once.

Four decisions reach outside the Inbox, and undoing them is bounded by that:

- **Move to backlog.** Undo deletes the tasks the move made,
  [only while none has started](requirements.md#requirement-undoing-a-move-to-the-backlog-deletes-only-unstarted-tasks).
- **Done now.** Undo deletes the ticked task it made while that task is still
  Done; once it is archived, the undo is refused the same way. To Brain and
  Someday leave the note they wrote, which is the person's file by then.
- **Create plan.** Undo deletes the tasks the plan made, as Move to backlog
  does. With a project note, the Roadmap Item the plan's `plan` entry laid out
  goes too, while nobody has changed it: its title, repositories, priority,
  Knowledge Ref, notes, lane and window are still the import's, and nothing
  waits on it. Once a task has started or the item was changed, the undo is
  refused with a sentence that names it, and nothing changes. The project note
  stays in the Brain, as To Brain's does.
- **Merge into a task.** [Undo keeps the comment](requirements.md#requirement-undoing-a-merge-keeps-the-comment)
  on the task, because by then it may have been read or answered.

**Link to task** and **Archive as duplicate** are decisions too and are taken
back the same way. Undoing a link leaves the task it named alone. A bulk act
over several items (a bulk archive, a bulk move, or a batch route with the
duplicates it merged) is one decision to undo and brings every item back at once.

In a bulk act, only the items that failed stay on top. The sentence says what
was refused, what failed and how many items came back.

An undo [outlasts the decision's sync echo](requirements.md#requirement-an-undone-decision-outlasts-its-sync-echo),
even one a pull delivers days later.
[Undo and a returning tombstone](domain.md#inbox-item) shows the timing.

Decisions are not remembered past the app: change an earlier session's decision
by deciding again.

### Inbox zero

```meta
type: sub-feature
related: [.devbook/domain/inbox/requirements.md#inbox-zero, .devbook/domain/inbox/features.md#defer]
```

The pane [reports the session](requirements.md#requirement-an-emptied-slice-reports-the-session) when nothing in the unfiled Inbox is still
waiting, the Brain's inbox area holds no note to file
([Queue health bar](#queue-health-bar)), and this session has decided something. It says the inbox is clear and
shows what the session did in place of the list and the detail; the side menu
stays. The report holds:

- how many items the session decided, and its count per decision: moved to
  backlog, filed in lists, deferred, archived, merged. A link to a task counts in the total only, because it
  leaves the item where it was;
- **Coming back**: the deferred items whose review date is set, soonest first,
  at most five. Each says when it comes back: today, tomorrow, a weekday
  within the week, else the date;
- **Open *list* · *n***, the list with the most items still waiting, left out
  when no list has any, and **Open Deferred**.

The counts are the undo history's, so a decision taken back stops counting, and
undoing the last one brings the item back into the list. With no decision this
session the plain first-use empty state stays. A list, or Deferred, that is empty
shows its own empty state.

### AI triage pass

```meta
type: sub-feature
depends-on: [.devbook/domain/inbox/features.md#ai-triage-cards]
related: [.devbook/arc42/adr/0023-inbox-items-may-be-read-by-the-foundry-model.md, .devbook/domain/inbox/requirements.md#ai-triage-pass, .devbook/domain/inbox/features.md#route-a-batch-to-tasks, .devbook/domain/inbox/features.md#merge-into-a-task, .devbook/domain/inbox/features.md#undo-a-decision]
tests: [unit:dotnet:Backlog.Modules.Inbox.UnitTests.TriagePassApplyTests, unit:dotnet:Backlog.Desktop.UI.UnitTests.InboxTriagePassTests, unit:dotnet:Backlog.Desktop.UI.UnitTests.InboxTriagePassDraftTests]
```

**AI triage pass Apply**

How **Apply** takes the accepted proposals of the
[AI triage pass](features.md#ai-triage-pass).

```mermaid
flowchart TD
    A["Apply"] --> B["Take the next accepted proposal, in list order"]
    B --> C{"Refused?"}
    C -->|no| D["The decision lands as one undo step"]
    D --> E{"More accepted proposals?"}
    E -->|yes| B
    E -->|no| F["Screen closes, a toast counts decisions and items left"]
    C -->|yes| G["Stop. What already landed stays"]
    G --> H["Screen keeps the proposals not taken, a note names the refused item and why"]
```

- A plan that routed only some of its members leaves the screen, and its
  members still waiting are left for the reader.

**Let AI propose the rest**, in triage's header, asks the model to read every
unprocessed item of the slice against the backlog at once. It opens a review
screen of what the model proposes, in place of the item being triaged. The
button is drawn only when Foundry is configured. While the model reads, it says
how many items it is reading. A failed pass is one sentence under the header,
and triage carries on beneath it.

The screen groups the proposals:

- **Plans to make**: items that belong together, to go to the backlog as one
  batch. Each shows a plan name, the members, the repositories, and the
  [plan tag](domain.md#plan-tag) it will carry, minted on Apply. **Edit plan**
  renames it or leaves a member out. A plan left with one member is not
  applied.
- **Likely duplicates**: an item and the open task or capture it repeats, side
  by side, with a choice of acts. For a task: merge into the entry, keep both,
  or archive the capture. For another capture: keep that one and archive this
  one as its duplicate, or keep both.
- **Move to backlog on their own**: single routes, each with the entry type the
  model reads it as and its repositories.
- **The rest**: items to file, one row per list, items to archive, and items to
  take [Someday](#route-to-brain) or [Done now](#route-to-tasks), one row each.
  Each row is accepted as a whole, and **Show** opens it to accept them one by
  one. Items to take **Waiting for** are one row per item, with who it waits
  on in a field the reader may change; a row whose name is blank or holds a
  backtick is left out of Apply until it is fixed. The
  items the model could not place are **Left for you**, with **Triage them**.

Every proposal carries its reason, and a toggle accepts it or not. A duplicate
is accepted by its choice, and **Keep both** is the unaccepted one.
[Low-confidence proposals start unaccepted](requirements.md#requirement-low-confidence-proposals-start-unaccepted). The header
counts "*accepted* of *total* accepted" and names what Apply will do, "Apply *n*
decisions".

[Nothing changes until **Apply**](requirements.md#requirement-nothing-changes-until-apply): **Discard**,
**Back** and Esc leave the screen for triage. While the screen is open, the
decision keys act on no item.

**Apply** takes every accepted proposal as the decision it names, in the order
the screen lists them:

- a plan, through the batch route with a plan tag of its own;
- a duplicate, through merge into a task or archive as a duplicate;
- a single route, by writing its repositories to the item and moving it to the
  backlog;
- a filing or an archive, through its own act;
- a Someday or a Done now, through the act its decision-bar button takes;
- a Waiting for, through the route **w** takes, with the name on its row and
  no follow-up date, due date or My Day.

[AI triage pass Apply](features.md#ai-triage-pass) shows what happens when a
decision is refused. Each decision lands as one step of the
[undo history](#undo-a-decision), so **u** takes them back newest first. A pass
with nothing to propose opens no screen and says so under triage's header.
**Triage them** puts the pass away and opens triage on the first item left for
the reader.

The entry type a single route shows is the model's reading only: the route makes
the entries Move to backlog makes.

## Classification and enrichment

```meta
type: feature
related: [.devbook/domain/inbox/requirements.md#classification-and-enrichment, .devbook/domain/inbox/domain.md#classification]
setting: .devbook/domain/inbox/context.md#inbox-routing-rules
tests: [unit:dotnet:Backlog.Modules.Inbox.UnitTests.SuggestionTests, unit:dotnet:Backlog.Desktop.UI.UnitTests.InboxPaneTests]
```

Read what an item is and propose where it goes, so triage starts from a
proposal. Nothing here is applied without the reader.

On intake, the item's `Content Kind` and source link are read from the
captured text, or from its attachments when it has any.

While an item is open, the detail shows a **Suggested** row above the pickers.
It holds up to three kinds of proposal:

- **Tags.** A `#word` written in the title or the body. Also any tag the
  backlog already files entries under that the text mentions as a whole word.
  The backlog's spelling is used, so the same tag is not spelled two ways. At
  most five tag chips are shown.
- **Repositories.** Every repository whose
  [routing rule](context.md#inbox-routing-rules) the item matches. A tag rule
  reads the tags the item carries, not the ones only suggested, so taking a
  suggested tag can bring its rule's repository onto the row.
- **One destination.**
  - *Archive* for a newsletter: the item offers to unsubscribe.
  - *Move to backlog* for an item that already has a repository, or for a note
    of the reader's own (text, code, a voice memo).
  - *Keep as knowledge* for [collected material](domain.md#collected-material).

Each suggestion is a chip with its reason on it. The reader takes a chip with
its number key (1–9, from the list or the detail but never while typing in a
field), with Enter, or with a click. Taking it does what the chip says:

- A tag chip adds the tag.
- A repository chip assigns the repository.
- *Move to backlog* routes the item.
- *Keep as knowledge* routes it [To Brain](#route-to-brain), and is offered but
  cannot be taken, with the Brain's reason, while the Brain cannot take a note.
- *Archive* archives it.

The × on a chip turns it down, and
[it does not come back](requirements.md#requirement-a-turned-down-suggestion-does-not-come-back).
[A decided item is offered nothing](domain.invariants.md#invariant-a-decided-item-is-offered-nothing).

Enriching an item with links to related knowledge notes is modelled and not
built. Related items and tasks are built ([Related items and
tasks](#related-items-and-tasks)).

These suggestions are rules, not AI, with or without a model configured. A model
may also read the item, in triage only
(`.devbook/arc42/adr/0023-inbox-items-may-be-read-by-the-foundry-model.md`).
Its proposals are the [AI triage cards](#ai-triage-cards) and the
[AI triage pass](#ai-triage-pass). In triage the suggestions are numbered after
the AI cards.

### Related items and tasks

```meta
type: sub-feature
related: [.devbook/domain/inbox/domain.md#classification, .devbook/domain/inbox/features.md#undo-a-decision, .devbook/domain/inbox/features.md#merge-into-a-task]
tests: [unit:dotnet:Backlog.Modules.Inbox.UnitTests.RelationFinderTests, unit:dotnet:Backlog.Modules.Inbox.UnitTests.RelationActsTests, unit:dotnet:Backlog.Desktop.UI.UnitTests.InboxPaneTests.The_detail_lists_related_items_and_tasks_with_their_reasons_and_offers_the_two_acts, unit:dotnet:Backlog.Desktop.UI.UnitTests.InboxPaneTests.An_open_item_with_nothing_related_says_so_and_a_decided_one_offers_neither_act]
```

The detail's **Related** section shows what the item already has to do with the
rest of the queue and the backlog, so a capture filed twice is caught before it
becomes a second task. Each row says why, in the strongest reason that holds:

- another Inbox item with the same link, nearly the same title, or on the same
  site (on GitHub and GitLab, the same repository), with that item's status;
- a task routed from this item, one with the same link, or one filed as an issue
  the item names, marked Open or Done.

An item row opens that item. With nothing related, an open item's section says
so and a decided item shows none. While the item is open, two acts sit under the rows:

- **Archive as duplicate of…** picks the item this one repeats and archives this
  one as a duplicate of it or, where that item is itself a duplicate, of the item
  at the root of its chain. A circular chain is refused.
- **Link to task…** picks a task that already carries the item, the related ones
  first (Done ones too) and then every open task, and
  records the item as routed to it, without making a new task.

Both are decisions of the session and can be undone ([Undo a
decision](#undo-a-decision)). Reading writes nothing.

## Routing

```meta
type: feature
depends-on: [.devbook/domain/inbox/features.md#triage-workflow]
related: [.devbook/domain/work/features.md#task-creation, .devbook/domain/brain/features.md#knowledge-capture]
```

**Merge and To Brain**

Both decisions write into another context first and change the item only once
that write succeeded.

```mermaid
sequenceDiagram
    participant I as Inbox (Triage)
    participant T as Tasks
    participant B as Devbook (Brain)

    Note over I,T: Merge into a task
    I->>I: refuse a decided item, or a task the backlog no longer has
    I->>T: write the item as one comment on the task
    alt Tasks takes the comment
        I->>I: archive the item, DuplicateOf names the task
    else Tasks refuses it (a heading, checklist item or fence) or the write fails
        I->>I: the item stays open
    end
    Note over I,B: To Brain
    I->>I: refuse a decided item
    I->>B: write a Knowledge Note into the Brain's inbox area
    alt the note is written
        I->>I: route the item, target devbook
    else no Brain folder is set up, or the write fails
        I->>I: the item stays open and unrouted
    end
```

- Writing first means a failure never leaves an item archived against a task
  that never heard of it, or routed to a note that was never written.

**Batch route**

Two or more items routed to Tasks together, as one plan import
([Route a batch to Tasks](features.md#route-a-batch-to-tasks)). A single item
routes on the press, without the panel.

```mermaid
flowchart TD
    A["Reader picks items, or opens a list"] --> B["Panel shows order, plan tag, tasks and dependencies"]
    B --> C{"Ask the AI to order?"}
    C -->|yes| D["Drafter adds inferred dependencies"]
    C -->|no| E["Confirm"]
    D --> E
    E --> F["Items that would spoil the document are left out by name"]
    F --> G{"Tasks imports the rest whole?"}
    G -->|yes| H["Each item is marked routed to its own tasks"]
    G -->|no| I["Nothing is routed, every item stays"]
```

- A loop among the dependencies holds Confirm until a switch breaks it, and
  Confirm waits while an ask is out.

Routing is the terminal outcome of triage
([One routing target](domain.invariants.md#invariant-one-routing-target)).

### Route to Tasks

```meta
type: sub-feature
related: [.devbook/domain/work/features.md#task-creation, .devbook/domain/inbox/domain.md#itemtriaged, .devbook/domain/inbox/domain.md#attachment-folder, .devbook/domain/inbox/requirements.md#route-to-tasks, .devbook/domain/work/domain.md#waiting-for, .devbook/arc42/adr/0054-clarify-outcomes-follow-gtd-and-each-item-has-one-home.md]
tests: [unit:dotnet:Backlog.Modules.Inbox.UnitTests.RouteToBacklogTests, unit:dotnet:Backlog.Modules.Inbox.UnitTests.AttachmentIntakeTests.Routing_hands_the_items_folder_to_the_task_as_its_attachment, unit:dotnet:Backlog.Modules.Inbox.Adapters.UnitTests.FileSystem.InboxBacklogTargetTests, unit:dotnet:Backlog.Desktop.UI.UnitTests.InboxPaneTests, unit:dotnet:Backlog.Desktop.UI.UnitTests.InboxSomedayDoneNowTests, unit:dotnet:Backlog.Desktop.UI.UnitTests.InboxWaitingForTests]
```

Create one draft task per repository assigned to the item, or a single
untargeted task when none is. Each task carries the item's id as its
provenance and the item's attachment folder as its attachment. The **Move to
backlog** button (**r**) takes this route. The item records the tasks it became
and is routed exactly once. A failure on the Tasks side leaves it unrouted.

An item assigned to several repositories makes one task per repository, and the
tasks are siblings that
[name each other and share a tag](requirements.md#requirement-sibling-tasks-name-each-other-and-share-a-tag).
A single task needs neither. The lines come before the item's notes, so notes ending in a
chapter or an open code block cannot take them in. A batch links the siblings of
each of its items the same way.

Beside **Move to backlog**, in the item's detail and in triage mode, two optional
choices go with the route. **Due** gives every task it makes a
[due date](../work/domain.md#due-date): today, tomorrow, next week (seven days
on) or a date typed in. **Add to My Day** puts every task in today's
[My Day](../work/domain.md#my-day), dated by the reader's own calendar when the
route runs. The choice is held per item until it routes, so **r** takes it too.
Without either, the route makes exactly the tasks it always did. A
[batch route](#route-a-batch-to-tasks) offers neither.

Local ADR 0054 adds two more variants of this route. Each routes the item once,
and a failure on the Tasks side leaves it open:

- **Done now (n).** One task is created already ticked, Done and `completed:`
  today: the two-minute rule. It carries the item's id as its provenance and
  its attachment folder, in the item's first repository or none; the other
  repositories get no sibling, because nothing is left to do there. A due date
  or My Day chosen beside Move to backlog does not go with it.
- **Waiting for (w).** A dialog asks who the work waits on, free text and
  required, and an optional follow-up date. The item then routes as Move to
  backlog routes it, with the repositories, due date and My Day chosen beside
  it, and every task it makes carries that
  [waiting-for](../work/domain.md#waiting-for) as `waiting:` and
  `followup:`. A name holding a backtick, which a token cannot carry, keeps
  the dialog's button off.

### Route to Event

```meta
type: sub-feature
aliases: [To Event]
feature-flag: .devbook/domain/events/context.md#events-area
related: [.devbook/domain/inbox/requirements.md#route-to-event, .devbook/domain/events/features.md#to-event-route, .devbook/domain/events/domain.md#knowledge-event, .devbook/domain/events/domain.md#event-series, .devbook/domain/capture/features.md#event-page-monitor, .devbook/domain/inbox/domain.md#event-facts]
tests: [unit:dotnet:Backlog.Modules.Inbox.UnitTests.RouteToEventTests, unit:dotnet:Backlog.Modules.Inbox.Adapters.UnitTests.FileSystem.InboxEventTargetTests, unit:dotnet:Backlog.Desktop.UI.UnitTests.InboxToEventTests]
```

```mermaid
flowchart TD
    Item[Item routed To Event] --> Match{A Series whose page is the item's watched page?}
    Match -- yes --> Same[Spotted event in that Series]
    Match -- no --> New[New Series named after the page's title]
    New --> NewEvent[Spotted event in the new Series]
```

**To Event** makes the item a [Knowledge Event](../events/domain.md#knowledge-event)
at Spotted, from its title, link, dates and place. It is the route for an edition
the [event page monitor](../capture/features.md#event-page-monitor) brought in, and
it takes any other item the person wants to track as an event. It is
[not offered while the Events area is off](requirements.md#requirement-no-to-event-route-while-the-area-is-off).

The event joins the [Event Series](../events/domain.md#event-series) of the page
the item was watched from
([The event joins the Series of its watched page](requirements.md#requirement-the-event-joins-the-series-of-its-watched-page)),
compared without regard to case or a trailing slash.
[An unknown page starts a Series named after it](requirements.md#requirement-an-unknown-page-starts-a-series-named-after-it),
or after its host when the page gave no title. An item that came from no
watched page starts no Series, and the person names one on the event.

It ends the item's triage as Route to Tasks does: the item is routed, once, and
leaves the queue, [only once the event exists](requirements.md#requirement-to-event-routes-once-after-the-event-exists).
A failure on the Events side leaves it unrouted, and a toast says the event
was not made. Undo returns the item to the queue and leaves the event in Events, as
To Brain leaves its note. What Events makes of the
dates is [the To Event route](../events/features.md#to-event-route) in Events.

**To Event** sits beside Move to backlog and To Brain in triage and in the item's
detail, and **e** takes it.

### Create plan from an item

```meta
type: sub-feature
depends-on: [.devbook/domain/inbox/features.md#route-to-tasks]
related: [.devbook/domain/work/features.md#import, .devbook/arc42/adr/0007-import-reuses-the-entry-text-grammar.md, .devbook/domain/brain/features.md#capture-into-the-brain, .devbook/domain/work/domain.plan.md#knowledge-ref]
tests: [unit:dotnet:Backlog.Modules.Inbox.UnitTests.CreatePlanTests, unit:dotnet:Backlog.Modules.Inbox.UnitTests.CreatePlanProjectNoteTests, unit:dotnet:Backlog.Infrastructure.FileSystem.UnitTests.InboxBrainTargetTests.A_project_note_lands_in_the_projects_area_naming_the_plan_s_tag, unit:dotnet:Backlog.Desktop.UI.UnitTests.InboxPaneTests.Create_plan_starts_a_project_note_only_when_the_option_is_ticked, unit:dotnet:Backlog.Desktop.UI.UnitTests.InboxPaneTests.Also_start_a_project_note_is_disabled_with_the_brain_s_reason_when_there_is_no_brain]
```

Ask an AI drafter for an import plan about the item and bring it into the
backlog through the ordinary plan import
(`.devbook/arc42/adr/0007-import-reuses-the-entry-text-grammar.md`). The plan's
entries land as Draft, whatever the drafter wrote, because nobody has read them
yet. They share a [plan tag](domain.md#plan-tag) unique to the item, so two items with one title never clear each other's plan. The plan may
name only the repositories the item was assigned, and a plan that names another
is refused whole. The item is routed to the entries the import created, the same
outcome as Route to Tasks. When no drafter is configured the action stays
visible, disabled, with its reason.

Beside it, **Also start a project note** is off by default and off again after
each plan. Ticked, Create plan also writes a new note into the Brain's projects
area through the one Brain writer
([Capture into the Brain](../brain/features.md#capture-into-the-brain)). The note
is titled as the plan, and its body is the item's notes with the source link as
the last line. Its `roadmap` field names the plan's tag, the
[Roadmap Tag](../work/domain.plan.md#roadmap-tag) the import gives the plan. The plan
gains a `plan` entry with that tag, the item's repositories, and the note's
address as a [Knowledge Ref](../work/domain.plan.md#knowledge-ref). The note is
written only once the drafter has answered with a plan. If the import then
refuses, the note stays in the Brain and the refusal is shown. With no Brain set
the option is disabled, and hovering it gives the Brain's own reason.

### Route a batch to Tasks

```meta
type: sub-feature
depends-on: [.devbook/domain/inbox/features.md#route-to-tasks, .devbook/domain/inbox/features.md#act-on-several-at-once]
related: [.devbook/domain/inbox/domain.md#batch, .devbook/domain/inbox/requirements.md#route-a-batch-to-tasks, .devbook/domain/work/features.md#import, .devbook/arc42/adr/0007-import-reuses-the-entry-text-grammar.md]
tests: [unit:dotnet:Backlog.Modules.Inbox.UnitTests.RouteBatchToBacklogTests, unit:dotnet:Backlog.Modules.Inbox.Adapters.UnitTests.FileSystem.InboxBacklogTargetTests, unit:dotnet:Backlog.Desktop.UI.UnitTests.InboxPaneTests]
```

A [batch](domain.md#batch) of captures that belong together lands in the
backlog as one plan ([Batch route](features.md#routing)). A batch is formed in two ways:

- **Move to backlog** in the selection bar routes the picked items.
- **Move list to backlog** in the list's toolbar routes every open item of the
  list the reader has open. A confirmation first gives the count and the
  [plan tag](domain.md#plan-tag). The list stays, and routed items leave it.
  Its deferred items stay with it, and the confirmation says so when there are
  any.

Each item becomes what Route to Tasks would make of it, its files as the task's
attachment, under one plan tag
([A batch is one plan](requirements.md#requirement-a-batch-is-one-plan),
[Each item keeps its own routing](requirements.md#requirement-each-item-keeps-its-own-routing)).

Some items are named and left out before Tasks is asked, and the rest still go:

- an item [already decided](requirements.md#requirement-a-decided-item-is-left-out-and-named);
- an item whose notes [would break the document apart](requirements.md#requirement-an-item-the-batch-cannot-carry-is-left-out-and-named)
  (routed on its own, it goes through);
- an item assigned to a repository the workspace no longer knows, because
  [a batch never registers a repository](requirements.md#requirement-a-batch-never-registers-a-repository).

Tasks' import takes the rest as one document, whole or not at all
([A refused batch routes nothing](requirements.md#requirement-a-refused-batch-routes-nothing)).
[Only one route runs at a time](requirements.md#requirement-one-route-at-a-time).

An item whose entries were made but which could not then be marked routed is
named along with those entries. The reader then need not route it again and
duplicate them.

[Before you route](#before-you-route) settles which item waits on which.

### Before you route

```meta
type: sub-feature
depends-on: [.devbook/domain/inbox/features.md#route-a-batch-to-tasks]
related: [.devbook/domain/inbox/domain.md#dependency-tier, .devbook/domain/inbox/domain.md#batch, .devbook/domain/work/features.md#import]
tests: [unit:dotnet:Backlog.Modules.Inbox.UnitTests.ProposeBatchTests, unit:dotnet:Backlog.Modules.Inbox.UnitTests.DependencyProposalTests, unit:dotnet:Backlog.Modules.Inbox.UnitTests.InboxBatchOrderTests, unit:dotnet:Backlog.Desktop.UI.UnitTests.InboxRouteDraftTests, unit:dotnet:Backlog.Desktop.UI.UnitTests.InboxPaneTests, unit:dotnet:Backlog.Modules.Inbox.Adapters.UnitTests.FileSystem.InboxBatchDependencyImportTests]
```

Routing two or more items opens a panel that shows what the batch would do
before it does it:

- the order the items go in;
- the plan tag and the task count;
- the repositories per item, or one choice for all;
- the items that will not go, and why;
- the dependencies the Inbox can see.

Each dependency is a switch, on by default, that puts one item after another
item of the batch or after an open task already in the backlog. The
[stated](domain.md#dependency-tier) ones are always proposed, and each switch
quotes the text that names the other thing. A person turns off any that are
wrong. A loop is named and holds Confirm until a switch breaks it. Confirm
routes the batch once, writing the switches left on as `after:` tokens.
Cancel changes nothing.

### Order a batch with the drafter

```meta
type: sub-feature
depends-on: [.devbook/domain/inbox/features.md#before-you-route, .devbook/domain/inbox/features.md#create-plan-from-an-item]
related: [.devbook/domain/inbox/domain.md#dependency-tier, .devbook/domain/inbox/requirements.md#order-a-batch-with-the-drafter, .devbook/arc42/adr/0007-import-reuses-the-entry-text-grammar.md]
tests: [unit:dotnet:Backlog.Modules.Inbox.UnitTests.InferBatchOrderTests, unit:dotnet:Backlog.Desktop.UI.UnitTests.InboxRouteDraftTests, unit:dotnet:Backlog.Desktop.UI.UnitTests.InboxPaneTests, unit:dotnet:Backlog.Modules.Inbox.Adapters.UnitTests.FileSystem.InboxBacklogTargetTests]
```

**Ask the AI to order** in the panel asks the plan drafter which item of the
batch waits on which. It is opt-in per batch
([asked only on the press](requirements.md#requirement-the-drafter-is-asked-only-on-the-press)), because
every ask costs one. Without a drafter it
[says why it cannot run](requirements.md#requirement-without-a-drafter-the-ask-says-why-it-cannot-run),
as Create plan does.

The drafter is the one Create plan uses, handed the whole batch. It answers in
the import grammar
(`.devbook/arc42/adr/0007-import-reuses-the-entry-text-grammar.md`): one entry
per item, whose `id:` is the item's id and whose `after:` tokens are its
reading of the order. The answer is only read, never imported, and
[an answer reaching outside the batch is refused whole](requirements.md#requirement-an-answer-reaching-outside-the-batch-is-refused-whole),
the rule a drafted plan is held to.

What it reads becomes [inferred](domain.md#dependency-tier) dependencies, added
to the panel as
[switches a person can turn off](requirements.md#requirement-inferred-dependencies-are-proposals-a-person-can-turn-off).
A loop still
holds Confirm, and Confirm waits while the ask is out. A refused or failed ask
says why in the panel and adds nothing. Confirm routes the batch as it would
without the ask.

### Route to Brain

```meta
type: sub-feature
aliases: [Route to Devbook, To Brain]
related: [.devbook/domain/brain/features.md#knowledge-capture, .devbook/domain/brain/features.md#capture-into-the-brain, .devbook/domain/inbox/requirements.md#route-to-brain, .devbook/arc42/adr/0054-clarify-outcomes-follow-gtd-and-each-item-has-one-home.md, .devbook/arc42/adr/0026-the-brain-is-a-personal-devbook-outside-any-repository.md, .devbook/arc42/adr/0025-notes-ride-the-task-feed.md]
tests: [unit:dotnet:Backlog.Modules.Inbox.UnitTests.RouteToBrainTests, unit:dotnet:Backlog.Infrastructure.FileSystem.UnitTests.InboxBrainTargetTests, unit:dotnet:Backlog.Desktop.UI.UnitTests.InboxToBrainTests, unit:dotnet:Backlog.Infrastructure.FileSystem.UnitTests.BrainNoteWriterTests.Routing_the_same_item_again_reuses_the_untouched_note_it_wrote, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.BrainNoteDestinationsTests, unit:dotnet:Backlog.Modules.Inbox.UnitTests.SuggestionTests.Keep_as_knowledge_says_why_it_cannot_be_taken_while_no_brain_is_set]
```

**To Brain** writes the item into the person's
[Brain](../brain/domain.md#brain) as a new note in the area its destination
picker names, keeping its title and its body. The picker starts on the Brain's
inbox area, under the default [PARA](../brain/domain.md#para-category) areas
the `_inbox` folder. It is the route for [collected material](domain.md#collected-material),
a capture the reader wants to keep rather than act on. It also takes an Inbox
[note](domain.md#note) the reader has finished with on the phone.

It ends the item's triage as Route to Tasks does: the item is routed, once, and
leaves the queue. What it writes is a Brain note, which
[never rides the task feed](requirements.md#requirement-a-brain-note-never-rides-the-task-feed)
([Note](domain.md#note) says why). A note routed To Brain stays on the
phone as the Inbox note it was. The item's text is written as text, never as
structure, and a capture that came from a link keeps the link as the note's last
line. [No Brain folder, no route](requirements.md#requirement-no-brain-folder-no-route).

**To Brain** sits beside Move to backlog in triage and in the item's detail,
and **b** takes it. Taking the *Keep as knowledge* suggestion files the item
into the inbox area at once, without the picker.

The button and **b** open the destination picker (local ADR 0054). It lists the
Brain's [areas](../brain/domain.md#para-category) in tab order, and after the
`projects` area each note under it. The inbox area is first and has the focus.
**Enter** takes the row under the cursor, and **b** again takes the inbox area,
so **b b** files the item where To Brain always did. A note filed into a project
goes beside the project's note: `projects/` for `projects/sync-rewrite.md`,
`projects/launch/` for `projects/launch/brief.md`.

The Brain may be unable to take a note: no folder is set, the folder is
missing, or the host has no Brain. Then the button is shown disabled and the
*Keep as knowledge* chip is offered but cannot be taken. Each gives the Brain's
own reason instead of being refused once pressed.

The toast names the area and the note it wrote. Undo returns the item to the queue and
leaves the note where it is, as the person's file by then. Routing the same item
To Brain again reuses that note, instead of writing a `-2` copy, while the file
still holds exactly the text the route would write. A note somebody has edited is theirs, and a second route writes a new one.
Only a route reuses: two captures in the Brain with the same words are two notes.

**Someday (s)** (local ADR 0054) is To Brain with the `someday` area chosen, in
one press, beside To Brain in triage and in the item's detail. Its toast and
its undo are To Brain's. A Brain that declares its own areas has no `someday` area, so it offers Someday
disabled, with the reason, as it does while the Brain cannot take a note.

An item is still routed once whichever destination is chosen, and the Inbox
keeps nothing of it but the record.

### Defer

```meta
type: sub-feature
related: [.devbook/domain/inbox/domain.md#inbox-item]
tests: [unit:dotnet:Backlog.Modules.Inbox.UnitTests.DeferAndResurfaceTests, unit:dotnet:Backlog.Desktop.UI.UnitTests.InboxPaneTests.Deferring_with_a_date_moves_the_row_to_the_deferred_slice_and_counts_it_there, unit:dotnet:Backlog.Desktop.UI.UnitTests.HomeInboxWiringTests.Every_opening_of_the_inbox_runs_the_resurface_sweep]
```

Put an item aside with an optional **Review on** date from its detail. The item
leaves the Inbox and appears under the side menu's fixed
**Deferred** row. That row counts every deferred item wherever it is filed and
lists them soonest review date first, undated last. A deferred item keeps its
list and can still be archived or routed.
[Deferring it again changes the date](domain.invariants.md#invariant-deferring-again-changes-the-review-date),
and **Return to inbox** brings it back at once.

It [comes back as unprocessed on its own](domain.invariants.md#invariant-a-deferred-item-resurfaces) through
the [resurface sweep](domain.md#resurface-sweep), and a toast says how many came
back.

### Archive

```meta
type: sub-feature
tests: [unit:dotnet:Backlog.Modules.Inbox.UnitTests.InboxItemTests.A_routed_item_cannot_be_archived]
```

Dismiss items that are not actionable while keeping them accessible.
[A routed item is never archived](domain.invariants.md#invariant-a-routed-item-is-never-archived), because
routing is the terminal outcome. Archiving an item that arrived through sync tells the phone to stop
offering it.

### Delete

```meta
type: sub-feature
related: [.devbook/domain/inbox/requirements.md#delete, .devbook/domain/inbox/features.md#archive, .devbook/arc42/adr/0009-captures-are-a-document-kind-on-the-replica.md]
tests: [unit:dotnet:Backlog.Modules.Inbox.UnitTests.DeleteItemTests, unit:dotnet:Backlog.Desktop.UI.UnitTests.InboxPaneTests]
```

Remove an item for good, for example a mis-capture or an archive being
cleared out. Archive keeps an item findable and delete keeps nothing, so the
detail asks before it acts and says which of the two it is. Delete is offered on
every item, decided or not, because clearing the archive is what it is for.

An item that arrived through sync
[still owes the phone the acknowledgement archiving sends](requirements.md#requirement-the-phone-hears-about-a-deleted-capture),
so the phone stops offering the capture. The item's
downloaded files go with it, unless it was routed, because routing handed that
folder to the task.

### Work the queue over MCP

```meta
type: sub-feature
depends-on: [.devbook/domain/inbox/features.md#archive]
related: [.devbook/arc42/adr/0012-backlog-is-an-mcp-server-inside-the-desktop-app.md, .devbook/domain/inbox/features.md#capture-attachments, .devbook/domain/inbox/requirements.md#capture-to-inbox-over-mcp, .devbook/arc42/adr/0054-clarify-outcomes-follow-gtd-and-each-item-has-one-home.md]
tests: [unit:dotnet:Backlog.Infrastructure.Mcp.UnitTests.InboxToolsTests, unit:dotnet:Backlog.Desktop.UI.UnitTests.InboxMcpToolsOverSqliteTests, unit:dotnet:Backlog.Desktop.UI.UnitTests.HomeInboxWiringTests.An_item_captured_and_archived_over_mcp_reaches_the_open_inbox_without_moving_the_selection, unit:dotnet:Backlog.Desktop.UI.UnitTests.InboxDesktopStateTests.A_write_outside_the_pane_is_announced_only_while_a_loaded_state_listens, unit:dotnet:Backlog.Desktop.UI.UnitTests.SurfaceWindowTests.An_inbox_capture_made_outside_the_window_reloads_its_inbox]
```

Let an assistant file captures elsewhere, such as conference notes into the Brain,
without opening the pane or the database, and capture an action it hears so it
reaches clarify (local ADR 0054). The app's MCP server always carries four tools:

| Tool | Does |
| --- | --- |
| `list_inbox_items` | Lists captures newest first, unprocessed unless `status` names another or `all`. Filters by `channel`, `kind` and a `from`–`to` range of capture days, in UTC. Each row has a body length, a short preview, an attachment count and, on a deferred item, its review day (`deferredUntil`, empty when it was deferred with no date). |
| `read_inbox_item` | Answers one capture whole: body, source URL, tags, a deferred item's review day, and each attachment's name, type, size and file path on this machine. The path is empty until the file is downloaded. |
| `archive_inbox_item` | Archives a capture once it is filed, through the same act as [Archive](#archive). The phone stops offering it, and it stays restorable. |
| `capture_to_inbox` | Captures a title, optional Markdown notes and an optional source link as a new unprocessed item, through the same act as [Add by hand](#add-by-hand). Answers the new item, its id first. |

`capture_to_inbox` files under source `manual` and meets Add by hand's guard on the
text: the title becomes one line, and the notes are kept as text. A source
link must be an `http` or `https` address. Calling it twice captures twice.
`capture_note` stays the Brain's tool for a note already judged worth keeping
([MCP Brain scope](../brain/features.md#mcp-brain-scope)), and each tool's
description tells an assistant which to call.

No tool deletes. An unknown id, an unknown status, a reversed range, a blank
title and a source link that is no web address are each refused with a code.

A capture or an archive made over MCP shows in an open Inbox at once, with its
queue health counts, without a reload by hand, in the main window and in a
popped-out one. The row being read stays chosen, the archived one included, and
focus stays where it was.

## Queue health

```meta
type: feature
related: [.devbook/domain/insights/features.md#personal-productivity-dashboard]
```

Track unprocessed count and oldest item age, surface items unprocessed for too
long, and raise configurable alerts when the queue exceeds a threshold.

### Queue health bar

```meta
type: sub-feature
related: [.devbook/domain/inbox/requirements.md#queue-health, .devbook/domain/insights/features.md#personal-productivity-dashboard, .devbook/domain/brain/features.md#brain-mode-of-the-devbook-pane]
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.InboxPaneTests, unit:dotnet:Backlog.Infrastructure.FileSystem.UnitTests.InboxBrainTargetTests]
```

The Inbox half of queue health sits at the foot of the side menu. It shows how
many items wait unprocessed, and
[a bar in three parts that splits them by age](requirements.md#requirement-the-bar-splits-the-whole-unprocessed-queue-by-age).
Each part is labelled with its count, and
the bar reads the same counts to a screen reader. A part with no items takes no
room. The header beside the pane's title repeats the short form, "n waiting ·
oldest d days".

It reads the whole queue, whichever list is open. The dashboard half, and the
configurable alerts, are Insights', and not built.

Under the lines, the Brain's inbox area is counted too: "n notes to file in the
Brain", in the Brain's teal. It counts every note in the area a route
[To Brain](#route-to-brain) lands in, its sub-folders included and its dot-folders
left out. Pressing it opens the Devbook on the Brain at that area's tab
([Brain mode of the Devbook pane](../brain/features.md#brain-mode-of-the-devbook-pane)).
With no Brain set, a Brain folder that is missing, or nothing in the area, the line
is not shown. The count is read with the queue, so a note filed away in the Brain
shows on the Inbox's next reload.

## Notes

```meta
type: feature
related: [.devbook/domain/inbox/domain.md#note, .devbook/domain/inbox/domain.md#content-kind, .devbook/arc42/06-runtime-view.md#mobile-note-sync, .devbook/domain/capture/features.md#talk-note, .devbook/domain/inbox/features.md#route-to-brain]
```

**A note on the phone**

How a note saves on the phone
([Notes on the phone](features.md#notes-on-the-phone)).

```mermaid
stateDiagram-v2
    state "Saving..." as Saving
    state "Waiting to sync" as Waiting
    [*] --> Empty : New note opens an empty editor
    Empty --> [*] : left empty, nothing is made
    Empty --> Saving : the first save with something in it creates the note
    Saving --> Waiting : the outbox still holds the note
    Saving --> Saved : the outbox has sent it
    Waiting --> Saved : the outbox sends it
    Saved --> Saving : another edit
    Waiting --> Saving : another edit
    Saved --> Removed : the desktop archived or deleted it, seen on the next pull
    Removed --> [*]
```

- A note is kept on the phone first, so it saves with no signal.
- An editor still open on a removed note says its changes are no longer kept.

Keep and edit [notes](domain.md#note) on the phone and the desktop. Every note
reaches the phone, whichever device made it, and an edit on either side
reaches the other. The later edit wins, by the rule the
[Inbox Item](domain.md#inbox-item) sets out. A [meeting](domain.md#meeting) is a
note in all of this.

An Inbox note rides the task feed between the desktop and the phone and waits
for triage (local ADR 0025). [Route to Brain](#route-to-brain) turns it into a
Brain note (local ADR 0026); the [Note](domain.md#note) term says how the
two differ.

### Notes on the phone

```meta
type: sub-feature
related: [.devbook/domain/inbox/domain.md#note, .devbook/domain/inbox/domain.md#meeting, .devbook/arc42/06-runtime-view.md#mobile-note-sync, .devbook/domain/inbox/requirements.md#notes-on-the-phone]
```

Its tab bar is Today, Inbox, Journal
([Journal on the phone](#journal-on-the-phone)), then Notifications, Stand-up
and Events where those areas are on. The phone Inbox is
[one list](requirements.md#requirement-the-phone-inbox-lists-captures-notes-and-meetings-together) of two
parts:

| Part | Leaves the phone |
| --- | --- |
| The captures this phone made | Once the desktop takes them in |
| Every note and meeting, whichever device made it | Never: they sync both ways |

[Kind chips](requirements.md#requirement-kind-chips-narrow-the-phone-inbox) narrow the list. A capture's
kind is what it holds, such as Text or Link. A note or meeting row also shows:

- the title;
- when it last changed: the time for today, "Yesterday", the weekday
  within the week, then the date;
- the opening of its body, as two lines of plain text.

With nothing to show the list says how to start. The list has no search field.

Above the list sit
[two buttons, **Note** and **Meeting**](requirements.md#requirement-the-inbox-has-a-note-and-a-meeting-button);
**Meeting** opens a new [meeting](domain.md#meeting) already recording. A tap on
a note or meeting opens it in the same editor.
[The old `/notes` address](requirements.md#requirement-the-old-notes-address-opens-the-inbox-on-notes)
still leads to notes.

The editor holds a title, a Markdown body that dictation appends to, and
attached photos and files, the [talk note's](../capture/features.md#talk-note)
tools.

[A note on the phone](features.md#notes) shows how it saves. The
[note saves itself](requirements.md#requirement-a-note-saves-itself-as-it-is-written) a second after
typing stops, and these save at once:

- leaving a field or the editor;
- picking a file;
- the app going to the background, where the phone may end it before the second
  is up.

Pinning, a linked task, a formatting toolbar and turning a line into an Inbox
item are not part of the phone's note editor.

### Journal on the phone

```meta
type: sub-feature
related: [.devbook/domain/inbox/domain.md#journal, .devbook/domain/brain/features.md#journal, .devbook/arc42/adr/0076-the-brain-gains-a-life-lens-collections-a-journal-and-books.md, .devbook/arc42/06-runtime-view.md#mobile-note-sync, .devbook/domain/inbox/requirements.md#journal-on-the-phone]
```

Jot a line on the phone without a title or a decision. Each line is stamped
with its time, `- HH:MM <text>`, may end with `#work` or `#personal`, and
starts with `[ ]` when it is meant as a task. The phone keeps one
[journal](domain.md#journal) Inbox item per day and writes every line of that
day into it. It syncs as a note does (local ADR 0025), and the desktop appends
each new line to the Brain's day file ([Journal](../brain/features.md#journal)).

A journal item is not clarified in the Inbox. Its `[ ]` lines reach the Inbox
as captures from the Brain's day file, at the time the person sets, 18:00 by
default, or on **Send to Inbox now** (local ADR 0076 §7).

The journal item is titled with its day, `yyyy-MM-dd`, and a line is saved on
the phone first, as a note edit is. The desktop Inbox never lists it, and the
phone's Inbox list leaves it out too. Each time the
desktop pulls the item, and on every start for the last week's items, it appends the lines the day's
file lacks, each ending `#phone`; the start catches up the lines held back while
no Brain folder was set or an append failed. The file is the record of what
arrived, so a line is appended once however often the item is pulled, and on a
second desktop sharing the Brain. A line is told by its minute and its place
among that minute's phone lines, not by its words: a line reworded on the phone
after it arrived, or a `#phone` line edited in the file, is not appended again,
and the file keeps what arrived first. A phone line taken out of the file
arrives again. The item stays on the phone.

The **Journal** tab follows Inbox and opens on today:

```text
 ‹                Today                  ● Synced
                Monday 30 November
[ All | Work | Personal ]
 07:40  Slept badly, coffee early.
        (Personal)
 10:05  Ask Amsterdam about the cut-off
        (Work) (→ inbox tonight)
 12:30  Lunch walk, whiteboard sketch
        (Work) (photo)
 ------------------------------------------
 [Work] [→ task]
 [ What's happening?        ] (mic) (cam) (↑)
```

- The header names the day and says **Synced**, or **Waiting to sync** while
  the outbox still holds today's journal.
- **All**, **Work** and **Personal** narrow the timeline to one life. A line
  with no life tag shows under All only.
- Each line shows its time, its words and its life. A `[ ]` line of today reads
  **→ inbox tonight**; on a past day it reads **→ inbox**, since its send was
  due at that day's end and only the desktop knows whether it ran. A sent one
  reads **→ in the Inbox**. A line sent with a photo shows a photo mark.
- The composer is pinned above the tab bar. Its life button flips between Work
  and Personal and stays between lines. **→ task** marks the next line a task
  and turns off after it. Dictation appends to the words. The camera takes or
  picks one photo for the next line.
- Unsent words belong to the day they were written for: leaving the tab keeps
  them, with **→ task** and the photo, and another day opens on its own draft.
  They last while the app runs.
- A line whose write fails keeps its words and says why; its photo, already
  readied to send, is let go rather than left in the outbox folder.
- Send stamps the time now and writes the line into today's journal item. A
  photo is attached to that item under a name that starts with the line's time,
  `HH-mm`, which is how its line is marked. The line itself names no photo; the
  desktop copies the photo next to the Brain's day file and links it at the end
  of the line it appends ([Journal](../brain/features.md#journal)).
- Every control is at least 44 px.

The header's back control, **‹**, opens the past days:

```text
 Journal
 [ Search all days                        ]
  M   T   W   T   F   S  [M]
  24  25  26  27  28  29 [30]
 +------------------------------------------+
 | Today              1 entry               |
 | Slept badly, coffee early.               |
 +------------------------------------------+
 | Fri 27 Nov         2 entries · 1 → inbox |
 | Ledger demo went well                    |
 +------------------------------------------+
```

- The week strip shows the last seven days and ends on today, which is marked.
  A day the phone holds no journal for is drawn faint.
- The search field reads every line of the journals the phone holds and keeps
  the days with a line holding its words. A card then shows the first line that
  matches.
- One card per day the phone holds a journal for, newest first: the day, its
  number of lines, its task lines (`[ ]` and sent) as **→ inbox**, and its first
  line.
- A card opens that day in the Today layout, titled with the day. It is
  editable: send writes the line into that day's journal, stamped with the
  time now. An address naming today or a day to come opens today.

### Share to journal

```meta
type: sub-feature
related: [.devbook/domain/inbox/features.md#journal-on-the-phone, .devbook/domain/inbox/features.md#capture-attachments, .devbook/domain/inbox/requirements.md#journal-on-the-phone]
tests: [unit:dotnet:Backlog.Mobile.UI.UnitTests.JournalShareTargetTests]
```

The phone's share sheet offers two Backlog entries. **Backlog** makes a capture,
as it always has. **Journal** jots what was shared into today's journal,
without opening the composer:

| Shared | Today's journal gets |
| --- | --- |
| Text or a link | `- HH:MM <text>`, the sending app's title before a link when it sends one |
| A photo | The photo, attached under the line's time, and `- HH:MM <file name>` |
| A photo with words | The photo, and the words as the line |

The line has no life tag and no task mark. It is written the way the composer's
send writes one, saved on the phone first, so a share with no signal waits to
sync. The app then opens the Journal tab on today. Only the Journal entry takes
a photo. A shared file that is no photo, or one too large to send, is not kept,
and the Inbox says why. A share whose journal write fails is not kept either:
the Inbox says why, and the photo's readied copy is deleted with it.

### Journal widget

```meta
type: sub-feature
related: [.devbook/domain/inbox/features.md#journal-on-the-phone, .devbook/domain/inbox/requirements.md#journal-on-the-phone]
tests: [unit:dotnet:Backlog.Mobile.UI.UnitTests.JournalWidgetRequestTests]
```

The phone offers a **Journal** widget for the Android home screen, two cells
wide, that reads **What's happening?** beside the journal's mark. A tap anywhere
on it opens the app on the Journal tab, on today, with the focus in the
composer's field. It opens on today from any tab or past day, and from a closed
app. A running app keeps a capture or a line typed but not sent.

The widget shows nothing that changes, so it needs no signal and no update. The
line is then written as the composer always writes one, on the phone first.

### Notes on the desktop

```meta
type: sub-feature
related: [.devbook/domain/inbox/domain.md#note, .devbook/domain/inbox/domain.md#meeting, .devbook/domain/inbox/features.md#filter-by-content-kind, .devbook/domain/inbox/requirements.md#notes-on-the-desktop]
```

A note and a meeting each show their kind on their row, with a mark of their
own, and the Notes and Meetings kind chips filter them like any kind. A meeting
is a note in everything below. The reader may edit its title and body in place in the
detail column with **Edit note**, and the edit reaches the phone on the next
sync. An archived note offers no edit, because it has left the phone. Routing,
deferring and archiving work as for any item, and [To Brain](#route-to-brain)
files it among the reader's own notes. Routing a note leaves it on the phone.
Archiving or deleting it removes it from the phone. A note an event links opens
from the event's chip: the Inbox opens on it, in the list it is filed in.

### Triage stays on the desktop

```meta
type: sub-feature
related: [.devbook/domain/inbox/domain.md#triage, .devbook/domain/capture/features.md#offline-first-sync, .devbook/domain/inbox/requirements.md#triage-stays-on-the-desktop]
```

[The phone offers no triage](requirements.md#requirement-the-phone-offers-no-triage), notes and
meetings included. Of the other captures, the
phone's Inbox shows only those the phone made itself, each with its sync state,
until the desktop decides them. Until then the phone may
[edit or delete](#edit-and-delete-a-capture-on-the-phone) each one. The desktop
decides what an item becomes, because the backlog and the repositories are there.

### Edit and delete a capture on the phone

```meta
type: sub-feature
related: [.devbook/domain/inbox/features.md#triage-stays-on-the-desktop, .devbook/domain/capture/features.md#offline-first-sync, .devbook/arc42/06-runtime-view.md#mobile-capture-and-sync, .devbook/domain/inbox/requirements.md#edit-and-delete-a-capture-on-the-phone]
```

The capture sheet of the phone's Inbox tab offers **Edit** and **Delete** on
every capture the tab lists.

- **Edit** changes the title and body. Like the
  [Notes editor](#notes-on-the-phone) it
  [has no save button](requirements.md#requirement-an-edit-on-the-phone-is-kept-without-a-save-button).
  The row shows the edit at once. A sheet whose edit cannot be kept, such as one
  with a blank title, gives the reason.
- **Delete** asks first: "Removes it from this phone and archives it on the
  desktop."

A capture still waiting in the outbox, and not being sent, is rewritten or taken
out where it waits, so a deleted one never reaches the service. On the desktop
[an edit replaces the open item's title and body](requirements.md#requirement-a-phone-edit-to-a-capture-reaches-the-open-item),
and the activity log records "edited".
[A delete archives the open item](requirements.md#requirement-a-phone-delete-archives-the-open-item), and
the archive can be undone.
[When the desktop decided first, the phone says so](requirements.md#requirement-the-phone-says-when-the-desktop-already-dealt-with-a-capture)
in one calm line.

### Meetings

```meta
type: sub-feature
related: [.devbook/domain/inbox/domain.md#meeting, .devbook/domain/capture/features.md#meeting-recording, .devbook/domain/inbox/requirements.md#meetings-on-the-phone]
```

**Meeting** in the phone Inbox opens a new [meeting](domain.md#meeting) with the
[recording](../capture/features.md#meeting-recording) already running
([Meeting opens a meeting already recording](requirements.md#requirement-meeting-opens-a-meeting-already-recording)).
The reader types notes beside it in the note editor. The desktop shows it with
the meeting mark and writes the transcript into it.
[A note given a recording stays a note](requirements.md#requirement-a-note-given-a-recording-stays-a-note).
