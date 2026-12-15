# Devbook

```meta
type: features
```

> Features and sub-features this bounded context supports, described in
> business/ubiquitous language rather than implementation terms.

## Unified search

```meta
type: feature
depends-on: [.devbook/domain/devbook/features.md#devbook-retrieval]
related: [.devbook/domain/devbook/requirements.md#unified-search, .devbook/domain/devbook/context.md]
```

```mermaid
flowchart LR
    T[The reader types] --> W[Words answer drawn]
    T -->|typing pauses, switched on, a model there| M[Meaning answer]
    W --> G[Merged within each source]
    M --> G
    G --> R[Results grouped by source, the Brain first]
```

Ask one question of the Brain and every configured repository's devbook at once.
The search offers scope chips (**Everywhere**, **Brain**, and one per
repository). It searches by words and by meaning, as
[Devbook retrieval](#devbook-retrieval) does for one devbook, over each source's
own database. [A source with no database yet is named](requirements.md#requirement-a-source-with-no-database-is-named)
rather than silently left out.

Search by meaning is additive, as for one devbook. The words answer is drawn
while the meaning answer is on its way. Within a source the two are merged by where
each put a chapter, never by their scores, which are on different scales. A
chapter both found is one result, and
[it opens in its own devbook](requirements.md#requirement-a-result-opens-in-its-own-devbook).

## Repository devbook areas

```meta
type: feature
related: [.devbook/domain/repositories/features.md#repository-devbook-folder-settings, .devbook/domain/work/features.task.md#search-filter-and-organize, .devbook/domain/devbook/requirements.md#repository-devbook-areas]
```

Read the devbook a repository already carries alongside its code, next to the
backlog. A devbook is grouped into named areas:

- working instructions;
- domain;
- architecture;
- technology;
- design.

Each is backed by the repository's own folder for that subject. Tasks are not an
area: they are their own workspace section, read and written rather than browsed,
so a repository's backlog folder is not one.

Areas are browsed in the Devbook, which takes the whole screen in place of the task
list and keeps it underneath. One press moves between the devbook and work (local
ADR 0022, amendment of 2026-10-15).

A repository's [review folders](domain.md#review-folder) are browsed beside its
areas, as plain folders. They are not areas: see [Review folders](#review-folders).

### Area selection and scope

```meta
type: sub-feature
related: [.devbook/domain/brain/features.md#brain-mode-of-the-devbook-pane, .devbook/arc42/adr/0027-the-brain-is-a-scope-beside-the-repositories.md, .devbook/domain/repositories/requirements.md#archiving-a-repository]
```

Switch between areas, and between repositories when more than one is registered,
so what the pane shows always belongs to a known repository or to the Brain.

| Scope | The pane shows | The `Brain \| <repo>` switch |
| --- | --- | --- |
| Nothing pressed | The [Brain](../brain/features.md#brain-mode-of-the-devbook-pane) | Absent |
| Brain alone | The Brain | Absent |
| Repositories, no Brain | The anchor's repository | Absent |
| Brain and at least one repository | The anchor's side | Shown |

With Brain as the anchor and several repositories, the switch's other side is the
first of them. The pane reads one devbook at a time, even when the backlog beside
it is scoped to several. It follows the scope's anchor, the first chip taken into
that scope, so widening the list never moves the chapter being read. Nothing
pressed shows the Brain, which is always there. The switch flips what the pane
shows and leaves the task filter alone (local ADR 0027).

The folder the backlog is kept in is never read as a devbook of its own. Every
area is opt-in, can be switched off, and can be pointed at a non-standard folder.
When none is on and no [review folder](#review-folders) is listed, the pane says
there is nothing to browse instead of offering an empty tab strip.

### Review folders

```meta
type: sub-feature
related: [.devbook/domain/devbook/requirements.md#repository-devbook-areas, .devbook/domain/repositories/features.md#repository-devbook-folder-settings, .devbook/domain/devbook/features.md#remarks-on-a-chapter, .devbook/arc42/adr/0077-review-folders-are-read-only-areas-beside-the-devbook-sections.md]
```

Read and review what a repository publishes for others without making it part of
the repository's devbook. `defaults/` in `JSdotNet/app-defaults` is an example: it
holds defaults other repositories adopt, not how `app-defaults` is built. Pointing
an area at it would mix the two subjects, so the person lists it as a
[review folder](domain.md#review-folder) instead.

Each review folder is one tab after the area tabs. It lists the folder's
subfolders and Markdown files with none of an area's conventions: no outline, no
domain units, no special pages. It is read from the same source as the rest of the
devbook, the local clone or a branch (local ADR 0008).

- **Does:** shows each file rendered, takes [remarks](#remarks-on-a-chapter) on
  any file, and keeps a decision or debt record's state for a file in an `adr/` or
  `tdr/` folder inside it.
- **Never:** offers Edit, even in a clone.
- **Never:** turns up in a search, because the devbook database indexes only the
  areas (local ADR 0077).

A file that an area also reads is one chapter, so its remarks are kept once,
under the area's name for it, and a record's state once, under its path. An archived repository's review folders read
as its devbook does: no remark and no state is set. A repository that lists review
folders shows their tabs even when it has no area switched on.

### Rendered devbook documents

```meta
type: sub-feature
feature-flag: [.devbook/domain/devbook/context.md#devbook-editing, .devbook/domain/devbook/context.md#devbook-status]
related: [.devbook/domain/devbook/requirements.md#rendered-devbook-documents, .devbook/domain/devbook/scenarios.md#read-a-journeys-published-evidence, .devbook/domain/work/features.task.md#acceptance-from-scenario-parts, .devbook/domain/devbook/domain.md#subject-state, .devbook/arc42/adr/0044-devbook-subject-state-lives-in-backlogs-own-store.md]
```

Present each area's documents as readable content, not raw files: headings and
sections, the metadata each chapter declares, cross-references between documents,
and diagrams rendered as diagrams.

A cross-reference may name a chapter in the repository's backlog folder, though
that folder is not a browsable area. It is read with that folder's own status
vocabulary, not as an unknown one.

Two parts are switches of their own, both off by default.
[Devbook status](context.md#devbook-status) draws the status and decision state
beside each file and chapter, and the state the app keeps for a decision or debt
record. [Devbook editing](context.md#devbook-editing) offers Edit on a repository
chapter; a Brain note keeps Edit either way. What follows about status or decisions
holds while status is on. Off, the file still states them, the app still keeps a
record's state, and the app draws none of it.

Documents appear in the order the convention gives them:

1. each directory's introducing document first;
2. numbered chapters by their number;
3. a folder's usual chapters in their usual places;
4. the rest by name.

A repository never writes its reading order down, and a file that tries to is
ignored. Inside a bounded context, the rules a domain page's types enforce are a
page of their own that reads directly after it. The menu lists it as the page's
invariants: "Invariants", or "Order invariants" beside a page split out for one
aggregate. A context that still keeps its rules in the older single invariants file
has them read and listed where they always were.

The metadata is read against the devbook convention the repository's own checks
enforce, folder by folder, so a chapter the app shows as fine is not one those
checks reject:

- **A status at rest says nothing.** Architecture, domain and design chapters that
  are current carry no status and are shown as current. The app writes no status
  into them, and a status one states anyway is shown as a badge. A chapter that
  spells out "current" is pointed out. Technology and AI-adoption chapters are
  ratings, so the file always states theirs. The app reads a rating from `rating`,
  and from `status` until the repository migrates, and writes the reader's pick
  into whichever of the two the chapter carries.
- **A decision is state, not content.** A domain chapter can state that it stands
  approved (someone agreed it), and above that accepted (someone saw the built
  work against it and accepted it). A review on the way there is state too:
  requested, changes requested or cleared, and who owes the next move. The app
  shows them as the chapter states them and never writes them
  ([requirements](requirements.md#rendered-devbook-documents)). No other area has
  them, and a chapter outside the domain that carries one is pointed out.
- **A record's workflow state is the app's.** The app keeps the state of a
  decision record and a debt record itself, never in the file
  ([Subject State](domain.md#subject-state), local ADR 0044). The states a
  repository's default branch still writes in its Markdown are
  [imported once](requirements.md#requirement-the-default-branchs-states-are-imported-once),
  and [the record shows its state](requirements.md#requirement-a-records-state-is-shown-from-the-apps-store).
  Three cases differ:
  - A debt record's state is picked there, on a branch snapshot too, because
    picking it writes no file.
  - A decision record's state is shown and never picked. It is kept per pull
    request, which the panel does not know, so the panel shows the state set most
    recently for that path, in any pull request.
  - A change proposal is approved and accepted by the person, in the
    Instructions area's Proposals tab: one row per change under
    `openspec/changes/`, with its state, who decided and when, and Approve and
    Accept. A decision at a fingerprint the change has since moved from reads as
    lapsed. An assistant can only set a proposal back to draft over the app's MCP
    server, recorded as *agent via MCP* (local ADR 0058 §7).
- **Kinds.** Each area that classifies its chapters is read with its own set of
  kinds. A domain context's set covers:

  - its boundary document;
  - its requirements and invariants and the single rules inside them;
  - its switches and settings;
  - its actors;
  - a page of its own that the convention does not name.

  A requirements
  or invariants page is shown under the title it carries, which names what it
  holds. How a bounded context ships, as a service of its own or as a module in a
  shared host, is shown with it. The app says so when the context map and the
  boundary document disagree.
- **Everything else a chapter declares** is shown as written: the tests that back
  it, its number and place in the reading order, and the day it records. State
  another tool keeps under its own name is
  [carried as written](requirements.md#requirement-another-tools-state-is-carried-as-written).
- **[Planning fields are not drawn](requirements.md#requirement-planning-fields-are-not-drawn)**,
  though the app still reads them for tasks and the knowledge graph.

A bounded context's click demo, the one HTML file a context holds, is shown with
the page it belongs to. It pairs with a page in two ways. By name, `demo.html`
belongs to the context's boundary document and `<page>.demo.html` to the page
beside it. By field, a chapter's `demo` metadata names a demo and the places in it
that show the chapter. The context view shows the context's own demo, and every other
page shows the demos paired with it. In the new Domain view each demo is a **Demo**
option of the page's view switch, after Unit view and As written; a page with
several names each by its file, *Demo · features*. The chosen demo takes the page's
place at the pane's full height, one demo at a time. Moving to another row returns
to the last view that was not a demo. A demo that cannot be read leaves no Demo
option, and the page still shows.

Each demo runs in a frame of its own, isolated from the app, and can go full
screen. It keeps its own look, so the pane never forces its dark theme onto it.
Every place a chapter names in the demo is a chip above the frame. The first place
opens when the demo says it is ready, and picking another chip moves the demo
there. Notes on a demo are placed in spec-manager, so the pane neither pins notes
nor follows where the reader clicks inside the demo.

A scenarios file is listed in the bounded context it lives in, at any depth: the
context's `scenarios.md`, or a split `scenarios.<name>.md`. Each `##` chapter with
`type: scenario` is one end-to-end journey, and its `###` parts are the outcomes
the actor reaches. The scenario register the repository's devbook commits says
which files hold journeys. A repository with no register is read for the scenarios
files whose journeys say so themselves.

In the menu each scenarios file carries the scenario mark and one dot for the last
runs of all its journeys: passed, failed, stale, or never run. The dot takes the
first of never run, stale and failed that any journey is, and reads passed only
when every journey passed. How the dot and its legend are drawn is
[Devbook Status Marks](../../design/interaction-guidelines.md#devbook-status-marks). The legend shows only while the repository has a journey, and never for a Brain.

A journey's run and its screenshots are read from the repository's
[evidence source](../repositories/features.md#repository-devbook-folder-settings)
first, the branch its test runs are published to, and fetched from it only when a run or a screenshot is shown, so
opening the pane never waits on GitHub. Only when that branch holds no run for the
journey, or the repository has none, is the run committed beside the scenarios file
read, at `<scenarios file without .md>/<journey>/run.json`
([requirements](requirements.md#requirement-a-journeys-run-is-read-from-the-evidence-branch-first)).
The app reads all three run versions:

- version 3 names the journey;
- version 2 names the journey page it ran before journeys moved into scenarios files;
- version 1 is the older format spec-manager's test tooling writes.

It reads the register at schema 2 only and treats any other as none. Staleness is
worked out, never stored: the app signs each journey as it reads now, the way
devbook computes a journey signature. A run that proved a different signature is
stale, and so is a version 1 run, which proves no signature.

Opening a scenarios file shows each journey's run above the file. The run shows the
setup the journey runs under:

- where it starts;
- who is signed in;
- the profile;
- the data sets;
- the flag and setting overrides.

Under the setup is a summary line, then each part with its outcome and
screenshots. A failed part also shows the screenshot taken where it failed.

A reference can name one of a journey's parts, such as a part pressed in a task's
acceptance checklist. The journey then opens at that part, marks it and scrolls it
into view. The mark stays until the reader picks another chapter and belongs to
the repository the reference named.

An image written `scenario:<scenarios file>#<label>` in any chapter shows that
screenshot from the last run of the journey that holds the label. The file is named
by its path inside the domain folder, such as `work/scenarios.md`, and a label is
unique in its file. Inside the scenarios file itself, `shot:<label>` is enough. A
source line under the image names the journey, the part, the run's state and the
time of the capture, and ends on the evidence branch's commit, *evidence @e1e2e3e*,
when the run came from there. Two such images in one paragraph sit side by side.

The image reports what went wrong:

- A label the file does not have lists the labels it does have.
- A scenarios file that does not exist says so.
- A label the run never captured says that too.
- A capture older than the last run says so on its source line.

### Remarks on a chapter

```meta
type: sub-feature
related: [.devbook/arc42/adr/0011-devbook-annotations-are-a-third-replica-container.md, .devbook/arc42/08-crosscutting-concepts.md#storage-and-sync, .devbook/domain/devbook/requirements.md#remarks-on-a-chapter]
```

Let a reader leave a [remark](domain.md#remark) against one block of a chapter
while reading it. A remark has a kind (comment, question, suggestion or flag) and
sits beside the prose. It belongs to the person: the app keeps it, it moves with
the person's backlog, and it reaches their other devices through sync.

Because a remark stays out of the repository, a reader can remark on a chapter read
from a branch nobody can edit
([the Remark invariants](domain.invariants.md#remark)). A remark can be resolved,
which keeps it visible and quiet, or deleted.

A remark is kept
[per branch](requirements.md#requirement-a-named-branchs-remarks-show-only-on-that-branch).
It [keeps the words the reader selected](requirements.md#requirement-a-remark-keeps-the-passage-the-reader-selected)
when it was started, so it still says what it was about after the passage changes.

A remark is not a [Review Note](domain.md#review-note), the `annotation` fence a
repository writes into a chapter, shown under
[Review notes in a chapter](#review-notes-in-a-chapter). A repository's open
review notes on its default branch
[arrive as remarks once](requirements.md#requirement-open-review-notes-are-imported-once-as-remarks),
but the app never turns a remark into a review note.

A remark is anchored to the block it was left on and remembers what the block said,
so the chapter can change under it without losing it. See
[the requirements](requirements.md#remarks-on-a-chapter) for where the read view
then shows it.

### Review notes in a chapter

```meta
type: sub-feature
related: [.devbook/arc42/adr/0011-devbook-annotations-are-a-third-replica-container.md, .devbook/arc42/adr/0012-backlog-is-an-mcp-server-inside-the-desktop-app.md, .devbook/domain/devbook/features.md#remarks-on-a-chapter, .devbook/domain/devbook/requirements.md#review-notes-in-a-chapter]
```

Show the [review notes](domain.md#review-note) a repository keeps in its own
chapters as notes attached to their passage, open or resolved, not as the raw text
they are stored in. Each shows its kind and its replies. Whoever reviews the
chapter reads the same notes, and they leave with the change that resolves them.

A review note is never read as what the chapter says, because an open question
about whether a rule still holds is not the rule. See
[the requirements](requirements.md#review-notes-in-a-chapter) for what that keeps
out of an assistant's read, search and excerpts.

The convention's own tooling writes these notes; the app only shows them, apart
from the reader's [remarks](#remarks-on-a-chapter). The default branch's open notes
are imported once into remarks (local ADR 0011).

### Sync verdicts beside a chapter

```meta
type: sub-feature
related: [.devbook/domain/devbook/domain.md#sync-verdict, .devbook/domain/sessions/features.md#what-started-a-run-and-what-it-found, .devbook/domain/insights/features.md#drift-at-a-glance, .devbook/domain/devbook/requirements.md#sync-verdicts-beside-a-chapter, .devbook/domain/devbook/scenarios.md#read-a-journeys-published-evidence]
```

Show beside each chapter heading its [Sync Verdict](domain.md#sync-verdict): the
last verdict a sweep reached on it (aligned, code ahead, spec ahead, in conflict,
or unresolved). The root chapter of a [Sync Unit](domain.md#sync-unit) also shows
the unit's own verdict and what the sweep did about it. Each badge leads to the
pull request or drift issue the sweep opened, where the verdict is argued.

[The requirements](requirements.md#sync-verdicts-beside-a-chapter) say which
verdict a chapter shows and how an unknown word looks. A chapter no sweep has
checked carries nothing.

Each verdict also keeps the unit's sync direction as the sweep resolved it, and
where it was inherited from. The dashboard's
[Drift at a glance](../insights/features.md#drift-at-a-glance) part reads the
same verdicts a unit at a time and groups them by that direction.

Beside the badge, a requirement or an invariant shows how far its proof reached
in the last published run: linked, ran, passed, proven. The mark reads the trace
table devbook's check writes beside a run's evidence, from the repository's
[evidence source](../repositories/features.md#repository-devbook-folder-settings). Its tooltip names the flags the trace raised, a failing one
first. A repository whose evidence holds no trace table shows no mark.

### A devbook that stays current

```meta
type: sub-feature
related: [.devbook/domain/devbook/context.md]
```

```mermaid
flowchart LR
    O[The reader opens a chapter] --> C{Does the prepared view prove itself current?}
    C -->|yes| V[Shown from the prepared view]
    C -->|no, or nothing prepared| F[Read directly from the folder]
```

Show what a repository's folders actually say, including when a chapter was
edited outside the app, by another tool, a pull request, or hand. The folders are
the source of truth and the app never owns them.

A repository where nothing has been prepared is a normal state, not an error: its
devbook is still browsable, only slower, and preparing it is never a precondition
for reading it.

Preparation happens unasked and unawaited. It never slows opening the app or holds
back a pane ready to show something. A chapter edited moments ago is shown from the
folder itself, so what is on screen is never older than what is on disk.

The prepared view is kept with the app, never in the repository, so nothing is
added to a repository's folders or needs ignoring. It is prepared per copy of the
repository, so two clones or worktrees are each prepared from their own files. A
repository read from a branch without a clone is prepared too.

### The devbook on the repository's latest version

```meta
type: sub-feature
related: [.devbook/domain/repositories/features.md#repository-devbook-folder-settings, .devbook/domain/repositories/requirements.md#archiving-a-repository]
```

```mermaid
flowchart TD
    O[The pane first opens on the repository in an app session] --> Q[Background check of the clone]
    P[Somebody presses for a check] --> Q
    Q --> S{What stands in the way?}
    S -->|being behind, nothing else| U[Warns a pull is needed and offers Pull latest]
    S -->|behind, and something else| W[Warns a pull is needed, with git's reason]
    S -->|not behind| R[Reports the state as it stands]
    U -->|somebody presses| N[The chapters on screen become the chapters that arrived]
```

Say whether the devbook in view is the latest version the repository has, and
bring it up to date when it is not. A local clone falls behind in silence: every
chapter still opens, and nothing says somebody has revised it since.

The first question is asked on its own, beside loading
[its branches](#choosing-where-the-devbook-is-read-from). It reaches for the
repository itself, so opening a folder never waits on
it. A clone found behind shows a warning that a pull is needed as soon as its
check lands, with no "Check now" first, and is offered "Pull latest" when a pull
would work. The check runs once per session, so a repository that moves later is
found by pressing "Check now".

The question concerns only the local clone, so
[the control shows only for it](requirements.md#requirement-the-version-control-is-offered-only-for-the-clone). A branch snapshot keeps itself current on its own cadence
(local ADR 0008).

The answer says how far behind the clone is. Three other states are not reconciled for the reader:

- a clone carrying edits nobody has committed;
- a clone holding revisions the repository does not have;
- a clone whose history has parted from the repository's.

Whoever owns the clone decides what to do about those. When such a clone is
also behind, the warning still shows, with git's reason beside it. A devbook kept outside a
repository has no latest version and is not asked about, nor is that of an
[archived repository](../repositories/domain.md#archived-repository),
which [is read-only](../repositories/requirements.md#requirement-an-archived-repositorys-devbook-is-read-only).

Updating happens only when somebody presses for it, because a pull touches a
working tree somebody may be editing in.

### Choosing where the devbook is read from

```meta
type: sub-feature
related: [.devbook/domain/devbook/requirements.md#choosing-where-the-devbook-is-read-from, .devbook/arc42/adr/0008-knowledge-reads-from-a-branch-snapshot-when-there-is-no-clone.md, .devbook/domain/repositories/features.md#repository-devbook-folder-settings, .devbook/design/typography-and-layout.md#iconography]
```

Read a repository's devbook from its local clone or any of its branches, chosen
beside the area strip and not in settings. A chapter under review lives on a branch
long before the default one, and its reader rarely has that branch checked out. A
repository nobody has cloned has only its branches (local ADR 0008).

The choice is one field the reader types into. It suggests the default branch, the
local clone where there is one, and the branches that change the devbook, narrowed
to the typed text. A branch that touches no devbook area has nothing the default branch lacks, so it
is not suggested but can be typed by name.

[Each branch says what it changes and how far it is from the default branch](requirements.md#requirement-each-branch-says-what-it-changes-and-how-far-it-is-from-the-default-branch),
and [the clone how far it is from its upstream](requirements.md#requirement-the-clone-says-how-far-it-is-from-its-upstream).

```mermaid
flowchart TD
    T[The reader types in the source field] --> L[The suggestions narrow to the typed text]
    L --> N{Does the reader name a source?}
    N -->|no, leaves the field mid-search| X[Nothing switches]
    N -->|yes| H{Does the list hold it?}
    H -->|yes| S[The pane switches and says what it reads]
    H -->|no| G{Does GitHub have the branch?}
    G -->|yes| S
    G -->|no| R[Says so and leaves the source alone]
```

Knowing what a branch changes means one comparison call per branch with the default
branch, so
[the branches load once per session, in the background](requirements.md#requirement-branches-load-once-per-session-in-the-background).
Reopening the picker, switching tabs or source, or a second window reuses that load.

The pane never waits on it: the field works from the
start, and "Loading branches…" marks a load still running. "Refresh branches" asks
again. The list stops at a ceiling instead of paging without end.

A load, or part of it, can fail, and
[the known sources stay offered](requirements.md#requirement-a-failed-branch-load-leaves-the-known-sources-offered).
GitHub is asked about
[a typed branch](requirements.md#requirement-a-typed-branch-is-checked-before-it-is-refused)
because the list may be older than the branch.

[Switching says what is read](requirements.md#requirement-switching-says-what-is-read). The settings screen offers the same choice with the same
entries.

### Reviewing what a branch changed

```meta
type: sub-feature
depends-on: [.devbook/domain/devbook/features.md#choosing-where-the-devbook-is-read-from]
related: [.devbook/domain/devbook/requirements.md#reviewing-what-a-branch-changed, .devbook/arc42/adr/0008-knowledge-reads-from-a-branch-snapshot-when-there-is-no-clone.md]
```

See what a branch did to the devbook before it is merged, commit by commit, in the
pane that already shows the branch. A pull request's diff shows Markdown as lines;
a devbook reviewer wants the chapters that moved and what moved in each.

```mermaid
flowchart LR
    B[The pane reads a branch] --> R[Review changes]
    R --> C[The branch's own commits, and the whole branch]
    C --> H[The devbook chapters it changed, other files counted]
    H --> S[One chapter compared section by section]
    R -. close, switch to the clone, or another repository .-> P[Back to the chapters]
```

**Review changes** is
[never offered for the local clone](requirements.md#requirement-only-a-branch-can-be-reviewed),
whose history is the reader's own working copy, not a proposal.

The review is read from GitHub and held only for the session: nothing is cloned,
written to disk or prepared, so it leaves no trace in the repository or the app's
storage.

## C4 zoom navigation

```meta
type: feature
depends-on: [.devbook/domain/devbook/features.md#rendered-devbook-documents]
related: [.devbook/domain/devbook/requirements.md#c4-zoom-navigation, .devbook/arc42/adr/0046-c4-zoom-navigation-is-a-second-tab-read-from-devbook-meta.md, .devbook/domain/devbook/context.md, .devbook/design/accessibility.md#reduced-motion]
```

```mermaid
flowchart LR
    L[Landscape: every system] --> C1[1 Context: one system]
    C1 -->|zoom in| C2[2 Containers: one system]
    C2 -->|zoom in| C3[3 Components: one container]
    C3 -->|zoom in| C4[4 Code: one component]
    C4 -. zoom out .-> C3
    C3 -. zoom out .-> C2
    C2 -. zoom out .-> C1
    C2 --- D[Dynamic: a numbered flow]
    C2 --- P[Deployment: one environment]
```

Walk the architecture one C4 level at a time, and see beside every element the
chapters, decisions and debt about it. The architecture surface is one model a
reader zooms through.

**Where it sits.** The architecture panel is always one surface, and the pane's own
architecture menu stands down. A repository with no C4 model shows its chapters on
the surface with no picture. No switch turns the surface off, and a `c4-zoom` or
`c4-diagrams` value still stored in `features.json` is ignored. The surface opens on the System context view. The first time it opens it
shows a hint, which the reader can dismiss, naming the ways to move.

**The surface.** It has four parts:

- the zoom bar across the top, always there
- a left navigation, headed by a find field for elements, chapters, ADRs and TDRs,
  then the C4 views as a tree, the chapters that document the open view, and the
  decision and debt records with their counts
- the open view, headed by its title with the overlay switch and the − / Fit / +
  beside it, or a chapter or record opened in its place
- a right panel: the inspector, a summary of the open view while nothing is
  selected, or the panel that goes with the open chapter or record

A press on the zoom bar while a chapter or record is open returns to the view. The
overlay switch is hidden while a chapter, a record or the Code level is open, because
none of them draws cards to put records on.

**With nothing selected**, the right panel sums up the open view:

- its kind, and what it draws: "7 systems, 1 owned" on the landscape, the cards
  counted by kind elsewhere
- the view's own description
- a way into each element that has a deeper view
- the elements a reader can select from there: the external systems on the
  landscape and a system context, every card on another view

**The zoom bar.** A bar heads the surface with four steps: 1 Context › 2 Containers ›
3 Components › 4 Code. Each step shows the element its level is about: the system
for Context and Containers, a container for Components, a component for Code. The
current step is ringed. A step behind the reader always works. A deeper step stays
greyed, reading "pick a container" or "pick a component", until an element that
fills it is selected. Landscape, Dynamic and Deployment sit beside the bar under
**Also**, because they are not levels of the chain.

**Ways to move.**

- **Zoom in:** double-click an element, use its **Zoom in** chip, or press Enter
  on the focused element. Only an element with a deeper view shows the chip.
- **Zoom out:** pick an earlier step in the zoom bar, or press Backspace. The
  element the reader zoomed out of stays selected.
- **Jump:** any zoom bar step whose element is known, a view in the left
  navigation's tree, or an element the find field turns up.
- **Sideways:** Landscape sits above level 1; Dynamic and Deployment sit beside
  level 2; records open from an element's inspector.

Enter and Backspace act only while the diagram has focus. Typing elsewhere in the
app is never taken as a move.

**The inspector.** Selecting an element opens it beside the diagram, with:

- its kind, description and technology
- on a system context view, the lines into and out of it there, under
  "Relationships · n"
- under "Documented in arc42", the arc42 chapters that document a view showing
  it, and no chapter of another devbook folder
- the decisions (ADRs) that name it, tallied "n accepted · n proposed", five
  listed and **Show all n** for the rest
- the debt (TDRs) that names it, and on a container the debt on its components,
  each marked "On component <name>"
- a zoom-in button when a deeper view exists

A decision still proposed carries a "proposed" chip. Debt on the element itself is
drawn as a card: its severity and title, the debt in a sentence, a stepper of the
debt ladder, the preferred remediation, and the decisions its `## Origin` section
cites. The card leaves out what the record's file does not state. Other debt shows
its severity and its rung on the debt ladder. Each chapter and record opens on the
surface in place of the view.

A section with nothing to list says so. On a system context view, an element no
record names shows one "Records at this level" note in place of the two empty
record sections. A deployment node opens the same inspector, with the container
instances it runs.

**Overlays.** The switch on the top row reads None, Decisions or Debt, and the
choice holds as the reader zooms. Decisions puts an "n ADR" chip on each card the
decisions name. Debt puts an "n TDR" chip on each card that open debt names (debt
not yet resolved), and draws that card on the error surface. A card counts the
records the inspector lists for it, those that touch it included. Under the
diagram a line counts the records that name no element on the view but one
nested below a card on it. A reader finds those by zooming in. While Debt is chosen,
a cross-cutting tray under the diagram shows open debt that names no element, which
has no place on a card.

**Code is generated, never authored.** Level 4 is drawn from the source on demand:
a component whose building block names code folders opens their types with their
members. A component with no code folders stops at level 3. A branch snapshot
holds no source, so in a repository read from one the Code view finds no types. Nothing at this level is written by hand, so
it cannot drift from the source it shows.

The level opens on a lens, never on every type at once. Domain, where the code marks
a domain model with `IAggregateRoot`, `IEntity` or `IValueObject`, has a tab per
aggregate root, then Shared for what two aggregates hold and Unowned for the marked
types no root holds. Application has a tab per namespace of the other public types.
Everything is the whole level, every use drawn, and only on request. Past eight tabs
the strip becomes an Aggregate or Namespace picker. Names, Public or All is one
detail for every lens and tab: below All the private and nested types are hidden; All shows
them with every member. A type another tab owns is drawn by its name alone where
this tab's types hold it. Only holding and inheriting are arrows — solid for holds,
dashed for inherits — and a badge on a type counts the other types it uses.

The type panel beside the picture lists the selected type's files, the decisions
its component implements, and its technical debt. That debt is the TDRs whose title
names the type, or else its component's TDRs. A − / Fit / + control sizes the
class boxes, as on the other levels.

**The supplementary views.** A dynamic view plays its numbered steps one by one,
the current step drawn apart from the others. Its steps panel heads the right panel
beside the picture, with the inspector of a selected element under it. Under the
steps, "Decisions on this path" lists the ADRs that name an element on the view.

Play walks every step on its own, under reduced motion too, as
[Reduced Motion](../../design/accessibility.md#reduced-motion) has it. A change of
that preference while the surface is open takes effect at once.

A deployment view switches between its environments from one switch in the view
heading, beside the overlay switch, and draws another
environment as a dashed door into its own view. Every deployment node is framed and
selectable however deep it nests, so a machine that holds only packages has a frame
too. A selected deployment node shows what it is, and the container instances it
runs, each a way into the containers view.

The groups the DSL declares are drawn as bands. A band holding no person stacks in
one column to the right of the element most related to it. Several relationships
between one element and a band share one line. That line carries their wording when
they all say the same thing, and reads "n relationships" when they differ. A
chapter's embedded views and the Code level draw with the same bands and gaps.

**From the chapters.** An ADR opens on the surface beside the decision log, and a
TDR beside the debt list, each with a panel. An All / Accepted / Proposed filter
heads the decision log, each choice with its count. Accepted keeps the decisions in
force, a record that states no status included. A compact container view rings the
containers the record decides (`c4`), marks those it touches (`c4-touches`, a
component landing on its container), and dims the rest. **Open in the C4 model**
returns to the picture on that view with the decided element selected. The panel also lists the arc42 sections whose
`related:` cite the record and, for an ADR, the TDRs that name it.

The decision chain draws a proposed ADR dashed, and lists:

- what the record supersedes and what supersedes it, read from the `## History` rows
  below the standing choice that open by naming another ADR
- what it builds on: its `related:` ADRs
- what builds on it: the ADRs whose `related:` name it

Guideline ADRs, under `adr/guidelines/`, take part as local ones do, except in
supersession. They number from 0001 too, so each chip marks a guideline as one.

A TDR's panel shows its severity and its rung on the debt ladder. Its chain is the
ADRs its `related:` names: those its `## Origin` section cites are listed as
Origin, the rest as Related.

An arc42 chapter opens on the surface beside the chapter list, with a panel of the
views it documents, the decisions citing it and the debt on its elements. A view
the chapter embeds as `![…](c4:<view key>)` is drawn where the embed sits. A view
only `_c4/references.json` gives the chapter is drawn under the section it names.
Where that section's own C4 mermaid fence and the model disagree, the chapter flags
the elements in the model but missing from the fence, and the reverse. The chapter
stays the text that is read; the model is what is drawn.

The app reads these from the chapter files' own devbook metadata, never from the
devbook database or a file kept beside the model (local ADR 0046):

- which element a record names
- a TDR's severity
- which ADR supersedes which
- which code a component maps to

Nothing tells the app that a file changed outside it. Each load checks the files the
model was read from, so a building block, an ADR, a domain chapter or `workspace.dsl`
that a pull or an editor changed is read again on the next load. A change to the
chapters alone keeps the parsed workspace and its layout.

A TDR's rung and an ADR's
proposed mark are the record's state in Backlog's subject store, as the file header
shows it, and the record's own `status` only where nothing is stored (local ADR
0044). A record that states none, as devbook's contract 38 has it, rests: no proposed
mark, the `identified` rung.

## Technology view

```meta
type: feature
depends-on: [.devbook/domain/devbook/features.md#repository-devbook-areas]
related: [.devbook/domain/devbook/requirements.md#technology-view, .devbook/tech/technology-graph.md#graph, .devbook/design/component-libraries.md#diagram-and-graph-strategy, .devbook/design/color-scheme.md#chart-roles, .devbook/arc42/adr/0004-knowledge-index-is-a-generated-local-database.md#how-a-reader-degrades]
```

See what a repository's technology stack rests on and what would break if one part
changed, in the Technology area of the Devbook pane. A layer file reads one
technology at a time, but a reader asks about the links: what sits under this, what
uses it, and how far a change travels. The view answers from the stack's own
`depends-on` metadata, so it needs nothing a repository does not already write. The
agreed design is the artifact <https://claude.ai/artifact/D5xzbYTojBsrWQwaN89QBK>.

The area shows five views, switched from one tab bar, in place of its earlier Atlas
and Layers tabs:

| View | What it answers |
| --- | --- |
| **Overview** | Everything in use: a table narrowed by type, sorted by measure, with an inspector beside it. |
| **Dependencies** | What one technology sits on and what sits on it, hop by hop: a change's reach. |
| **Complexity** | Blast radius against depth: how many use each technology and how much sits under it. |
| **Clusters** | The whole stack by layer: open a layer to see its technologies, then follow one's links. |
| **Type lenses** | One technology read through the lens its type chooses. |

One technology is selected at a time, and
[the selection is shared across the views](requirements.md#requirement-the-selection-is-shared-across-the-views).

**Measures.** Every number the views show is computed from `depends-on`, the edges
each technology chapter declares to what it sits on:

| Measure | What it counts |
| --- | --- |
| **Used by** | The technologies whose `depends-on` names this one. |
| **Breaks if it changes** | Those users, transitively: everything that sits on this one at any distance. |
| **Rests on** | Its `depends-on`, transitively: everything under it. |
| **Depth** | The longest `depends-on` chain from it down to a technology with none. |
| **Complexity** | Rests on plus depth, banded Low below 6, Medium from 6 to 9, and High from 10. |

A technology with nothing under it is a foundation; one nothing uses is a leaf. The
measures come from the layer files' own metadata, so a repository whose devbook
database has not been built shows the same numbers (local ADR 0004).

**Cycles.** The metadata permits a cycle, though a stack should not have one. A
cycle is recorded on the graph and not walked forever, and inside it the longest
chain has no end, so
[the members of a cycle share one depth](requirements.md#requirement-the-members-of-a-cycle-share-one-depth).
[A technology naming itself is not its own user](requirements.md#requirement-a-technology-naming-itself-is-not-its-own-user).

**Technologies from other folders.** A `depends-on` may name a chapter in another
devbook folder. It is not one of the folder's technologies, so it is
[measured, not counted](requirements.md#requirement-a-technology-from-another-folder-is-measured-not-counted),
as a foundation of its own. The Dependencies view
shows it where it is reached, and the inspector links to its chapter.

**Complexity.** The scatter places each technology by used by across and rests on up.
[The used-by axis is square-root scaled](requirements.md#requirement-the-used-by-axis-is-square-root-scaled),
so the long tail of technologies with one or two users stays apart. The
rests-on axis is linear and runs to one above the largest rests on, never short of 5.
[The quadrants split at used by 3.5 and rests on 4.5](requirements.md#requirement-the-complexity-quadrants-split-at-35-and-45):

| Quadrant | Where | Its line |
| --- | --- | --- |
| **Deep leaves** | Rests on 5 or more, used by 3 or fewer | Rest on a lot, nothing rests on them. They break when anything under them moves. |
| **Hubs** | Rests on 5 or more, used by 4 or more | Many users and a deep stack. |
| **Foundations** | Rests on 4 or fewer, used by 4 or more | Load-bearing. Upgrade on purpose, never in passing. |
| **Leaves** | Rests on 4 or fewer, used by 3 or fewer | Cheap to change or replace. |

A quadrant with no technology adds "None today." to its line. [Technologies at one place are one point](requirements.md#requirement-technologies-at-one-place-are-one-point),
showing three names and a count of the rest when crowded. The point is filled while any of
its technologies is adopted. Beside the scatter, Most complex lists the six that
rest on the most, and Widest blast radius the five used by the most.

**Dependencies.** The view walks out from the selected technology hop by hop, on the
side the reader chooses: what it sits on, what uses it, or both. The reader limits the
hops to 1, 2 or all, and
[groups the cards by hop or by layer](requirements.md#requirement-dependencies-groups-by-hop-or-by-layer).
[A technology shows once, at its nearest hop](requirements.md#requirement-dependencies-shows-a-technology-at-its-nearest-hop)
("also 3, 4 hops", "via ASP.NET Core"). Below the board, the view lists
[at most 10 paths down to a foundation](requirements.md#requirement-at-most-ten-paths-to-a-foundation).

**Clusters.** The view
[opens on the selected technology's layer](requirements.md#requirement-clusters-opens-on-the-selections-layer),
and [an open layer groups its technologies by type family](requirements.md#requirement-an-open-layer-groups-its-technologies-by-type-family),
in the order listed below. Each technology followed from the open layer joins
[a trail of the last 6](requirements.md#requirement-the-clusters-trail-keeps-the-last-six),
and pressing a step goes back to it.

The Back button steps to the previous technology on the trail, then out to its
layer, then to All layers. The breadcrumb reads All layers, the open layer and the
technology in focus, and its layer step takes the technology out of focus without
clearing the shared selection.

On All layers every dot is a button,
[each cluster is one tab stop](requirements.md#requirement-each-cluster-on-all-layers-is-one-tab-stop),
and [a dot opens its layer on its technology](requirements.md#requirement-a-dot-on-all-layers-opens-its-layer-on-its-technology).

**Type lenses.**
[The board shows one card per type in use](requirements.md#requirement-type-lenses-shows-one-card-per-type-in-use),
the types with the most technologies first. The Lens per type table says what each
lens shows and which metadata it reads.

**Type families and status.** The thirteen technology types fall into eight
families:

1. framework;
2. platform;
3. runtime;
4. language and package;
5. library, tool and plugin;
6. skill;
7. agent, service and format;
8. protocol.

How a family colours a technology, and how a status other than `adopted` is drawn
apart from colour, is [Chart roles](../../design/color-scheme.md#chart-roles).

**The inspector and its lenses.**
[The inspector opens on status, sits on and used by](requirements.md#requirement-the-inspector-opens-on-status-sits-on-and-used-by).
Below them comes a section its type chooses: a package's version, a framework's
stack above and below it, the alternatives a tool was chosen over.
[A lens shows only what the chapter and the graph record](requirements.md#requirement-a-lens-shows-only-what-the-chapter-and-the-graph-record):
`version`, `alternatives`, `related`, `depends-on`.

[Status is changed from the inspector](requirements.md#requirement-status-is-changed-from-the-inspector).

**Drawn as buttons, operated from a list.** How the Clusters map and the
Complexity scatter are drawn, and why the canvas atlas leaves the stack out, is
[Diagram and Graph Strategy](../../design/component-libraries.md#diagram-and-graph-strategy).

[Every pointer view has a list companion](requirements.md#requirement-every-pointer-view-has-a-list-companion),
so a reader without a mouse or with a screen reader
loses nothing but the picture.

## Domain view by unit

```meta
type: feature
feature-flag: .devbook/domain/devbook/context.md#new-domain-view
depends-on: [.devbook/domain/devbook/features.md#rendered-devbook-documents]
related: [.devbook/domain/devbook/requirements.md#domain-view-by-unit, .devbook/arc42/adr/0047-the-domain-view-reads-by-unit.md, .devbook/design/color-scheme.md#domain-view-element-tones, .devbook/design/color-scheme.md#the-brains-accent]
```

Read a repository's domain one unit at a time: the context map, then each bounded
context, then each file inside it. Every row in the Domain area's menu is a unit,
and the page it opens is drawn for the kind of file the unit is. A reader who
wants to know what a context does reads its functional pages. A reader who wants
field types reads Model.

| Menu row | The file | The page |
| --- | --- | --- |
| Context map | The C4 workspace `workspace.dsl`, the elements each `context.md` names in `c4` | **Map** draws the contexts and their relations; **List** names them in reading order |
| A context | `context.md` | One page with no tabs: its neighbours, from `dependencies.md`, then its **Overview** — the context's boundary, what it holds, how well it is proved and settled, its switches and its pages |
| Domain | `domain.md` and its splits | A unit picker. An aggregate opens **About** and **Always true**; a domain service opens one page; the **Glossary**, from the Ubiquitous Language chapter, is the bar's last tab |
| Features | `features.md` | The features and their sub-features |
| Requirements | `requirements.md` | Each requirement and its scenarios |
| Model | `model.md` | **Diagram**, **Fields** and **Events** |
| Its heading | Any other file — `actors.md`, `skills.md`, a page a context adds | The file as written: title, lead, chapters, related |

[The menu lists files in the devbook reading order](requirements.md#requirement-the-menu-lists-the-files-in-reading-order),
and [a split file nests under its kind's row](requirements.md#requirement-a-split-file-is-a-child-of-its-kinds-row). A rules file, a click demo and `dependencies.md` get no row of
their own. Each one shows on the page it belongs to: the rules as the **Always
true** tab, the demo as a **Demo** option of the page's view switch, the
dependencies as the neighbours at the top of the context's page. Above a page
the view switch reads **Unit view | As written | Demo**: the page drawn by unit, the
file as written, or the page's demo in its place. A
file whose name starts with `_` stays hidden, and so does the `assets` folder,
whose images the chapters show. How each file maps to a row is
local [ADR 0047](../../arc42/adr/0047-the-domain-view-reads-by-unit.md).

A kind's row is titled by its base file's heading, so Fincent's `actors.md`
reads *Actoren*, and it counts the rows under it at its far edge. Since devbook
contract 37 there is no Flow page: a legacy `flow.md` and its splits are
pages like any other, each a row labelled by its file name that opens the file
as written, and no kind row takes its heading or nests its splits. A heading that only repeats the context's name keeps the kind's
own name, as every row does before the devbook database is built.

**Wording comes from the chapters**
([Wording is the chapters' own](requirements.md#requirement-wording-is-the-chapters-own)). A relation among the neighbours reads
the "Why" column of the dependency tables. No chapter gains a field for the view,
so a devbook reads the same in the app and in a Markdown viewer.

**A context reads one way however it is reached.** The Context map, a related
link, a link to its `dependencies.md` and its menu row all open the same page. It
opens on the neighbours diagram and the Overview follows below it, so no tab
decides what the reader sees first. The neighbours' middle card names the
context over its subdomain, deployment and status, *Core · module · draft*,
each left out where the chapters do not give it.

**The context map speaks of parts of the product.** Map's and List's sentences
and Map's legend call the contexts *parts of the product*, a word a reader who
has not met *bounded context* follows. On List, a published language's Owner
opens the owner's Model on Events at that event when the contract names an
event the owner's domain files document, and the owner's page otherwise.

**A context's Overview reads its `context.md` as the board draws it.** The
name and the boundary's lead come first, under its subdomain, deployment and
status; the deployment badge is the chapter's own word with its first letter
raised, *Module* for `module`. The *Inside the boundary:* paragraph becomes the Inside card. The
*Outside it:* paragraph becomes the Outside card, one question per clause, each
linked to the contexts its sentence says answer it. Tiles count the domain and
feature chapters. Two cards read *N promises · M scenarios* and *N guarantees ·
M open*, each saying how many are *linked to a test*, whatever the test's level.
Where the chapters still state a rating or a status, one bar shows how settled
they are. The switches table links the features each switch gates.

Events is offered as a page of its own when the
context raises a domain event. Model asks only what the context is made of,
naming its aggregate when it has exactly one, *What is a task made of?*, and
*What is it made of?* otherwise. The switches table shows no `DEV` mark: whether a
switch is still being built is the feature catalog's release state, not something
a chapter states, and the view reads no workflow state from a chapter. The page's
own words are its section headings, the two card labels, the line under Switches,
the note under How settled, and the question beside each page it
offers; every other word is a chapter's. A diagram in the boundary's prose shows a process no chapter owns, and is drawn in
the lifecycle's style, as a unit's flows are.

**[Technical detail lives on Model](requirements.md#requirement-technical-detail-is-on-model-only).**
The functional pages, from the
context's Overview to its Glossary, say what the domain does in its own
language.

**Diagram reads the model file's stereotypes.** Each class of a `classDiagram`
carries the building block its `domain.md` chapter names, as one of five
stereotypes: `<<aggregate root>>`, `<<entity>>`, `<<value object>>`,
`<<enumeration>>` and `<<domain service>>`. A type another context owns carries
none. A stereotype is never a list of names: a type's variants are written in
the relationship notes. Composition (`*--`) draws a part inside its root's
boundary, a dashed line (`..>`) a type held by id outside it. A class no
aggregate holds, such as a shared value object or another context's type, is a
card outside every boundary. A domain service's card carries what calls it:
the first sentence of its chapter's *Invocation semantics:* prose as written,
its full stop dropped. Only a diagram that does not parse, or names no
aggregate root, is drawn with mermaid. Diagram draws no proposed state. No
`classDiagram` or service reading states one, and past devbook contract 38 no
chapter does, so a dashed line there means only a reference by id.

**Fields reads the model file's own groups.** Fields heads the aggregate root
with its kind, its chapter's status and aliases, its name and its chapter's first
sentence. It then lists the root's fields in the purpose groups the model file's
`## Fields` chapter writes: one `###` per group, its first paragraph the question
the group answers, and one bullet per field naming it in backticks with what it
means. A bullet that ends in `Rules:` and links to invariants shows how many it
points at, and the count opens them under the row. A field no group names stands under *Other fields*. A model file with
no `## Fields` chapter is grouped by what the types say. Beside the groups,
*Owned by the …* lists the root's entities, value objects, enums with their
values, and domain services. Under *Domain services · how they run* each
service is a card of facts: **Invocation**, its *Invocation semantics:* prose,
or a line saying the chapter does not say; **Why a service**, from its *It is a
service because …* sentence; **Raises**, each event that names it as raiser
with its state, said once when they share one; and **Relies on**, the rules
about its chapter and what its `related` names, one line per group as *Unit ·
heading (n)*, each opening its rules in place. A fact the chapters do not give,
other than Invocation, has no row.

**Events is an index with one contract open.** Events heads the page *What
‹context› tells other contexts*. It lists every event with who raises it, when,
who consumes it and whether it is emitted. Beneath, it shows the picked event's
contract, each raiser followed by its kind, *Projection service*, and, where a
lifecycle the context draws raises it, the moves it fires on, under *Would fire
on* until it is emitted and *Fires on* after. A move opens the Domain page on the
unit whose chapter draws that lifecycle, on About, with the lifecycle focused.
*What ‹context› listens to* reads the dependency tables' rows in which
another context supplies a published language.

**The Domain page reads one unit at a time.** An unsplit `domain.md` offers its
aggregates, domain services and Glossary in a chapter bar inside the page, under
a caption naming the file, drawn as
[Domain View Element Tones](../../design/color-scheme.md#domain-view-element-tones)
says; a split
`domain.<name>.md` opens on its one aggregate. An aggregate's **About** is a
summary of its chapter, not its prose. A card at the top holds the kind and
status, the heading, the chapter's first sentence, a tile per group of its rules,
and links to **Always true**, how it moves, how it is built on Model, and the
Glossary. How it moves focuses the first lifecycle its chapter draws on the
page, else the first a member's chapter draws. How it is built opens the Model file named for the domain file,
`model.<name>.md` beside `domain.<name>.md`, else the one the file's or a
chapter's `related` names, else `model.md`, else the context's first Model file. Below it
sit a card per entity or value object it owns, with its first sentence and how
many rules are about it, a count that opens them on the card, and its enums as
rows of values read as words. Each enum row is led by the words its chapter
puts before its values, and the one a lifecycle on the page draws links to it.
Last come the events it raises with who hears them, under *What the rest of
‹domain› hears*, ‹domain› being the context map's heading, and *Not sent yet.*
where the chapters say they are not emitted. An enum row reads the words its
chapter puts before its values, such as *Lifecycle state*, rather than a
question such as *Where the work is*: the chapter does not write the question,
and ADR 0047 §5 keeps the view's wording the chapters'. A summary that closes on a list
of fields reads as far as the colon, so no field shows. Below them About draws each
lifecycle and process the aggregate's chapter opens with, and those of the
typed chapters inside it, as [Flows draw in their chapter](#domain-view-by-unit)
says.
**Always true** sits beside it, read from the invariants file beside the page
(`domain.invariants.md`, or `domain.<name>.invariants.md` beside a split). Each
rule reads as its heading, marked ✓ when its chapter names a test, ○ when it
names none, and ? when its `Enforced at:` line is `open`; the tab's title counts
the rules and the bar counts each mark. The rules sit in a card per group. A
group is one the chapter writes itself, a `type: invariants` heading inside the
aggregate's chapter with its rules beneath it, headed by its words with what its
`related` names linked beside them. A rule outside every such group sits under
the entity, value object or enum its `Enforced at:` line names, else under the
aggregate, and that card's heading opens the concept on About. A rule's first
sentence and where it is enforced name fields and code, so they show only once
**Show where each is enforced** is pressed. A
shared value object's or enum's rules show on the base page, as a **Shared Value
Objects** or **Shared Enums** unit in its chapter bar. A domain service's page is its kind and status, its
heading and first sentence, the requirements it is held to under **You can count
on**, each opening on Requirements, what is always true of the units its
`related` names, links to its promises, the aggregate it names
and how it runs on Model, the events it raises, and the processes its chapter
opens with. The rest of its prose says how
it is invoked, which is Model's. A promise reads no *Later:*: since contract
38 no chapter states what is built, and the view reads no workflow state from
prose. A unit's events are the domain-event
chapters whose `related` names it, and a service's requirements are those whose
`related` names it or that its own `related` names.

**A unit's rules show wherever they apply.** Always true is the full list; every
other page that draws a thing the invariants constrain shows the rules about it
in place, in one list. A rule is about a thing when a group of the invariants
names it in `related`, when its `Enforced at:` line names its type, or when the
thing is the unit itself. Features shows them under a feature's promises,
Requirements under a feature's heading, Model behind a field's rule count on
Fields and a part's on Diagram and behind a service's *Relies on* line, About
behind a member card's count, a domain service's page for the units it names,
and the Glossary behind a row's count. Each rule reads as Always true
draws it, its claim behind its ✓, ○ or ? mark; pressing it shows its first
sentence and where it is enforced, and a link to its row on its unit's Always
true tab, which opens with the row marked and focused. A list shows three rules
and the rest behind *n more*, or all four when there are four.

**Flows draw in their chapter.** Since devbook contract 37 a context has no flow
page: each lifecycle and process opens the chapter it draws, under its `meta`
block and a bold line naming it. The Domain page draws every such diagram of a
unit below its About card or its service summary, titled by that line, with the
words before the fence as its lead and the chapter inside the unit named beside
it. A `stateDiagram-v2` is drawn as one row of states. The forward transitions
run above the row, the ways back run below it, and the way from the last state
back to the first loops round the outside, and an event chip opens Model on that
event's contract. A flowchart and a sequence are drawn
in the same cards, lines and type, so no diagram of a domain file is left to
Mermaid. A state diagram the row cannot hold, such as one with composite
states, is not one of a unit's flows. A devbook that still has a `flow.md`
opens it as any other file, as written.

**No workflow state is read from a chapter.** Contract 38 took `status` out of
every domain chapter, so the view reads a block's `rating`, else its `status`,
as the devbook reader does. Past 38 no kicker, card or Glossary row shows a
status, and the Overview draws no How settled bar.

**The Glossary is the context's words, A to Z.** The chapter bar's Glossary
lists every term under `## Ubiquitous Language` and every model chapter of the
context's domain files in one card, under a lead that says so. Each row shows
its kind, its aliases as code chips and its first sentence with its links kept,
and a model chapter's row ends on *Open the model*. That opens the Model file
the row's own domain file pairs with, as How it is built picks it: on Fields,
a domain event on its contract on Events, and a domain service on Diagram. Where a chapter still states a
`proposed` or `deprecated` status, as one from before devbook contract 38 does,
its row carries that badge and a `deprecated` chapter is struck through. A find box matches
a heading or an alias. Beside it, one-choice pills with counts show All, Model,
Terms or Borrowed, the last only when a term is borrowed. A term is **borrowed**
when its `related` names its own heading in another context; its row links
there. With All picked and nothing typed, a list of more than twenty rows shows
its first fifteen and the rest behind *n more*. Beside the list, **Easily
confused** gives one card to each group of terms that name each other in
`related`, and **Across contexts** lists the borrowed words.

**Features stand by what they build on.** The Features page sets a context's
features in columns by how many of its features each builds on through
`depends-on`. The page opens on its title, *What* the context *lets a person
do*, a lead counting its features, and a legend that tells a flag, decided at
release, from a setting, chosen by a person. A card shows the feature's
title, its sub-feature count, its flag or setting, each led by its kind's glyph,
*n req · m tested* when it
has requirements and, past the first column, what it comes after. Proposed and
deprecated features are drawn apart, as [Devbook Status Marks](../../design/interaction-guidelines.md#devbook-status-marks)
says. Picking a card shows what it builds on and the
flag it is gated by or the setting it is configured by. That chapter's scope and
default show where its `context.md` states them. The card then shows its
sub-features, and the model chapters and decision records its `related` names,
each record by its number. Beside them stands what it promises: its
requirement count, how many a test proves as a bar, a link to Requirements, and
what is always true of what it uses — the rules its requirements lean on.

**Requirements read per feature.** The Requirements page shows each requirement
with its SHALL sentence set apart and whether it is proved, and each scenario as
Given, When and Then rows, a row that joins clauses with ", and" read as one
bullet each. A feature's requirements rest on an aggregate's rules when they name the aggregate,
a chapter inside it, or a concept its rules are about. There, **What is always
true** lists those rules under the feature's heading, counted, instead of a sentence
explaining them.
A split `features.<name>.md` or `requirements.<name>.md` reads the same way for
its one feature. The page opens on a card saying what a requirement is, with
how many are tested. Where the features lean on rules, a second card counts them
and opens Domain on the first such unit's Always true tab. Each requirement is a
card with a *Test linked* or dashed *No test linked* mark and its scenarios on
its foot. A feature with more than three requirements opens the first two and
lists the rest as rows that open in place. A feature's heading shows the flag or setting its feature chapter
hangs on.

**The Brain and the tasks show where they link.** Under each unit, feature and
glossary term, the [From your Brain](../brain/features.md#repo-links-and-backlinks) box lists the
owner's Brain notes linking to that chapter or to one inside it, and a feature's
card, a model part and a glossary term carry a **◆ n note** badge counting them. A note
linking to the whole file names no unit, and shows only in the box under the
page, which still lists every note linking anywhere in the file. A feature's
detail and each requirement show the tasks whose Devbook references name the
chapter as task chips: one this backlog holds opens the task, and one it does not
reads *not in this backlog*. Their tones, and the box's and badge's, are
[The Brain's accent](../../design/color-scheme.md#the-brains-accent).

The view is built behind the [New domain view](context.md#new-domain-view)
switch, and [with it off the Domain area reads as it always has](requirements.md#requirement-the-flag-off-keeps-todays-domain-view).

## Instruction optimization

```meta
type: feature
feature-flag: .devbook/domain/devbook/context.md#instruction-optimization
depends-on: [.devbook/domain/devbook/features.md#repository-devbook-areas]
related: [.devbook/domain/devbook/domain.md#instruction-review, .devbook/domain/repositories/features.md#repository-devbook-folder-settings]
```

Review the working instructions as documents whose readers are mostly not people:
the coding agents in the repository read them on every run, each tool its own
files. The area grows by addition, because adding a rule feels safe and removing
one feels risky. Findings say what an instruction set costs, where it disagrees
with itself, and what would make it sharper. The repository owns every word, so a
finding is a proposal and nothing is rewritten unattended.

Two costs are named separately and never traded silently: the
[Context Load](domain.md#context-load), and the person's own cost of knowing which
document to reach for. That second cost is not a number to drive to zero. An instruction set
that got smaller while the agents got worse has failed, and the review reports
that and not a saving.

### Instruction set inventory

```meta
type: sub-feature
related: [.devbook/domain/devbook/domain.md#instruction-set]
```

See every [Instruction Set](domain.md#instruction-set) the repository carries,
document by document, with what each costs to load and whether always or only on
the branch that reaches it. A document of a tool the product does not recognize is
listed as such and not dropped, because a new tool is a normal event.

### Context-load budget

```meta
type: sub-feature
related: [.devbook/domain/devbook/domain.md#context-load]
```

Weigh a repository's always-loaded instruction weight against a budget and rank
what carries it, heaviest first, with the one change that would lighten each. The
ranking follows what a line costs across the turns that pay for it, not its file's
length. A short document loaded every run outranks a long one reached twice a
month.

### Duplicate rule detection

```meta
type: sub-feature
related: [.devbook/domain/devbook/domain.md#instruction-alignment]
```

Surface a rule stated in more than one place, across two documents or twice inside
one, and name the single place that should own it. The same meaning in different
words matters most; identical sentences are the easy case. A candidate is offered
for judgement, not merged, because two rules that read alike may differ.

### Cross-tool alignment validation

```meta
type: sub-feature
related: [.devbook/domain/devbook/domain.md#instruction-alignment]
```

Check whether the instruction sets different tools read for one repository still
agree where they overlap, and surface a rule one tool is told and another is not.
Documents in [Instruction Alignment](domain.md#instruction-alignment) are not
duplicates, so a finding is a disagreement or an omission, never that both exist.
Documents maintained as a pair are named as a pair, so editing one raises the other
as unfinished work.

### Pointer and phrasing review

```meta
type: sub-feature
```

Judge the wording that is supposed to do the work. A line naming a document held
elsewhere is judged on whether it will make an agent reach for that document and
whether its conditions cover the cases the document handles. Must-have guidance
behind wording that only sometimes fires is worse than none, because it fails
unpredictably.

A rule written as a prohibition is offered back stated as the wanted behaviour,
since naming the banned behaviour puts it in front of the reader.

### Prune candidates

```meta
type: sub-feature
```

Surface the lines that no longer earn their load:

- guidance the agent already follows without being told;
- guidance that has gone stale against the behaviour it describes;
- guidance that restates what the repository's own configuration, scripts, or
  folder layout already state, a copy that can only drift out of date.

These are proposals for review. Running the agent without an instruction settles
whether it changes anything.

### Reviewed change proposals

```meta
type: sub-feature
related: [.devbook/domain/devbook/domain.md#instruction-review]
```

Apply an accepted proposal one at a time on an explicit yes, with the previous
wording recoverable exactly. Then measure what the change did, and offer to
withdraw it when the effect is not an improvement. Code blocks, commands, paths and
error strings pass through a rewrite unchanged, because they have to be exact.

### Saving evidence

```meta
type: sub-feature
related: [.devbook/domain/devbook/domain.md#saving-evidence]
```

Show every claimed reduction with its [Saving Evidence](domain.md#saving-evidence).
A figure with none is not shown.

## Devbook retrieval

```meta
type: feature
related: [.devbook/domain/brain/features.md#topic-and-tag-grouping, .devbook/domain/devbook/features.md#repository-devbook-areas, .devbook/domain/work/features.task.md#search-filter-and-organize, .devbook/domain/devbook/context.md]
```

Find the chapter that answers a question across every area and every note at once.
Search works by the words a chapter uses and by what it means, so a recollection
that does not share the author's vocabulary still lands. Results name the chapter
they came from, because a chapter address is what this context links by.

Devbook-backed AI assistance reads the same surface, so an answer can cite the
chapters behind it. Retrieval by meaning is additive: when unavailable, words alone
still answer, and neither is a precondition for browsing an area.

A repository nothing has prepared cannot offer retrieval, because reading every
chapter on each question is no answer. Where browsing falls back to the folder,
search says plainly that it has nothing to search yet and what would make it
available.

Click demos are indexed beside the chapters, each with the page it pairs with by
name and every chapter `demo` field pointing into it. A demo is not a chapter, so
it has no place in the reading order and is not searched. An assistant that reads
a page is told which demos it has, by path and by the place each field names. It
never receives a demo's HTML, which runs to hundreds of kilobytes. It can open the
file from its own checkout.
