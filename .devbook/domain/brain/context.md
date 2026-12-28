# Brain

```meta
index: root
type: context
c4: [backlog.desktop.brain]
related: [.devbook/architecture/adr/0092-the-brain-a-personal-devbook-and-its-own-context.md, .devbook/architecture/adr/0085-solution-structure-modules-use-case-files-and-contracts.md, .devbook/architecture/05-building-block-view.md, .devbook/architecture/08-crosscutting-concepts.md]
code: [src/Modules/Brain]
```

The Brain is one person's own notes: one devbook-shaped folder per user, outside every repository (local ADR 0092 §1). It is also the scope of everything that person files against no repository (local ADR 0092 §9). Its notes are [Knowledge Notes](domain.md#knowledge-note), organized under [areas](domain.md#para-category), linked to [Work](../work/domain.task.md#task) by id and, one way, into a repository's devbook. The person and their agent own its structure, as a repository owns its devbook.

What the context owns is [local ADR 0092 §7](../../architecture/adr/0092-the-brain-a-personal-devbook-and-its-own-context.md#7-the-brain-is-a-bounded-context), plus the folder's `CONVENTIONS.md`.

Outside it:

- the reading machinery and the [planning fields](../devbook/domain.md#shared-value-objects), which [Devbook](../devbook/context.md) supplies and registers ([local ADR 0092 §8](../../architecture/adr/0092-the-brain-a-personal-devbook-and-its-own-context.md#8-devbook-supplies-the-reading-machinery-as-customersupplier));
- the folder's sync between machines, which the folder's own sync product does;
- the header scope's storage and the chip strip, which the desktop shell owns;
- the work items a note links to, which [Work](../work/domain.task.md#task) answers;
- triage, which the [Inbox](../inbox/domain.md#inbox-item) does before it routes an item **To Brain**.

## Use cases

Every write the Brain's screens, the Inbox's **To Brain** and a harvested Talk note make is a use case (local ADR 0085 §6): its request — `WriteNote`, `FileInboxNote`, `JournalInboxNote`, `ProcessInboxNote`, `RateBook`, `SetBookNote`, `MarkBookRead`, `AddBook`, `AddMeeting`, `AddPerson`, `CreateConventions`, `CreateTaskFromNote`, `CreateTasksFromNote`, `RepointNoteTasks`, `AppendJournalEntry`, `SendJournalTasksToInbox` — in `Backlog.Modules.Brain.Contracts`, and its `<UseCase>Handler` at the module's root. `capture_note` and `list_brain_reviews` are the module's own `CaptureNote` and `ListBrainReviews`.

A note is a file, which no transaction holds, so a Brain command runs in no unit of work. Sent alone, it writes at once and answers what the write did. Sent from inside another command's unit of work, it is refused.

**To Brain** and the harvest send `WriteNote` alone and ask for its write to be tried three times. They change their own record only once the note is written: the item is then routed, the Talk note then linked and archived. A write that still fails leaves the item or the Talk note open in the Inbox. **To Brain** says why; the harvest logs it. A later try finishes the file a broken one left, so one note never becomes two files.

The stores the handlers write through stay in the Contracts as ports, beside the settings the person picks — the Brain folder, Show hidden, the lens, the journal's send time — which are no use case.

## Brain folder

```meta
type: setting
key: brain.settings.json
scope: user
default: none
related: [".devbook/domain/brain/features.md#brain-folder-setup", ".devbook/architecture/adr/0092-the-brain-a-personal-devbook-and-its-own-context.md", ".devbook/domain/brain/requirements.md#requirement-a-folder-that-cannot-hold-the-brain-is-refused"]
tests: [unit:dotnet:Backlog.Modules.Brain.UnitTests.FileSystem.BrainSettingsStoreTests, unit:dotnet:Backlog.Desktop.UI.UnitTests.SettingsBrainFolderTests, unit:dotnet:Backlog.Modules.Brain.UnitTests.FileSystem.BrainFolderWatchTests, unit:dotnet:Backlog.Modules.Brain.UnitTests.FileSystem.BrainFolderSourceTests, unit:dotnet:Backlog.HostComposition.UnitTests.MauiDesktopCompositionTests.The_maui_head_composes_the_brain_beside_the_repository_devbook]
```

The folder that holds the person's Brain, chosen on the Brain card in Settings › Storage. It ships with no value, because no path suits every person. Until one is chosen, the Brain has no notes, the Brain chip still scopes tasks, and the Brain window asks for a folder.

| What the person enters | What happens |
| --- | --- |
| A folder outside every repository (a OneDrive folder is the expected one) | Kept as the Brain folder |
| A folder that does not exist yet | Created, then kept |
| A folder inside a repository's working tree, a relative path, or a file | Refused ([A folder that cannot hold the Brain is refused](requirements.md#requirement-a-folder-that-cannot-hold-the-brain-is-refused)) |
| Nothing (the field blanked) | The setting is cleared |

**Storage.** The path is kept on this machine, in a file of its own beside the workspace settings ([Brain, Inbox, Insights and Dev PC adapters](../../architecture/05-building-block-view.md#brain-inbox-insights-and-dev-pc-adapters)). The app must know the path before it can read the folder, so [the path stays out of the folder](requirements.md#requirement-the-path-stays-out-of-the-folder). It is not one of the workspace settings, which decide where the backlog lives and are backed up; moving the backlog never moves the Brain.

**Readers.** Every reader takes the setting through the port the [building block view](../../architecture/05-building-block-view.md#desktop-app) names. `BrainSetup` holds the chip's two names and the link to the card.

**The conventions file.** `CONVENTIONS.md` at the Brain's root carries the tables the app reads: `## Areas` (name, folder, what it holds, in tab order; no rows means the PARA set), `## Ignore` (`_templates` and `archive/processed` while the section is absent), `## Collections` (name, note `type`, dated) and `## Lens` (folder, `life`). A folder on disk matches a declared one whatever its case or a `_` at either end, so `_archive` is Archive. A Collections table that predates Events gains it with the row ``| Events | `conference-session` | yes |``. A note's fields are read from its fenced `meta` block only.

**Files the app writes.** Every write keeps the file already there and takes the next free name (`name-2.md`). Capture names a note after its title (`ideas-for-the-sync.md`). File it writes the copy with the original's `meta` fields but `suggested`, plus `source:`, then stamps the original `filed: YYYY-MM-DD` and moves it to `archive/processed/`; a meeting's words go under `## Raw notes`. Add book writes `resources/books/<slug>.md`, New meeting `meeting YYYY-MM-DD.md` in the inbox area's `<customer-slug>/` folder, and Add person `<slug>.md` in the people area, else the inbox; each from its `_templates/` file, else the shipped one. A journal day is `journal/YYYY/MM/YYYY-MM-DD.md`, a phone photo lands in that month's `att/` as `YYYY-MM-DD-HHmm.jpg`, and a sent task line reads `[>]`.

**Action lines.** The clarify queue reads as an action an open `- [ ]` item, a line ending in `!`, or a line whose first word is on a fixed list of English and Dutch verbs. A ticked item, a heading or a fenced line is none.

**Conflict copies.** OneDrive writes a conflict copy as `<name>-<MACHINE>.md` beside `<name>.md`, MACHINE being 1 to 15 capitals, digits and hyphens with at least one capital, so `plan-2.md` stays a note. The pane names every pair and changes neither file.

**Live reload and database keying.** A change of folder shows without a restart, and choosing another folder builds another database; how the watch and the database follow the setting is [Devbook Database](../devbook/context.md).

## Lobes atlas

```meta
type: feature-flag
key: atlas-lobes
default: off
related: [".devbook/domain/brain/features.md#lobes-atlas", ".devbook/domain/brain/requirements.md#lobes-atlas"]
```

With the `atlas-lobes` flag on, the Brain window's **Atlas** button opens the [Lobes atlas](features.md#lobes-atlas) on the Brain, in one window of its own. The shell header offers the atlas on its repository scope. Off, the button opens today's atlas of the Brain in that one window, and the header offers none. The Devbook's Technology section keeps its own views either way.

It ships off, marked in development, while the Lobes atlas is finished. How a switch is listed and kept is [Feature Enablement](../../architecture/08-crosscutting-concepts.md#feature-enablement).

## Over MCP

This context has no tool group on the [MCP channel](../../architecture/05-building-block-view.md#mcp-channel) (local ADRs 0093 §1, 0085 §2). The Brain is a scope on Devbook's groups instead: `repository: "#brain"` reads, captures into and lists the review dates of the Brain through [Devbook's chapter tools](../devbook/context.md#over-mcp). Its decision and sync-direction tools refuse the scope, since the Brain keeps no workflow state and no sync direction.

The scope is `#brain`, not the empty string the shell stores (local ADR 0092 §9). No GitHub owner or name holds a `#`, and a configured repository line starting with one is a comment, so the scope matches no repository and is checked first. From outside, `#brain:<path from the Brain's root>` addresses a note; a plan's Knowledge Ref and a task's Devbook references may hold it (local ADR 0092 §13), and it resolves for the Brain's owner only. `capture_note` writes source `manual` and answers the note's path. `list_brain_reviews` answers the notes whose `review` date has come, a value that is no date as a warning, and under `toArchive` each finished plan's project note still in the projects area (local ADR 0092 §12). An action an assistant hears goes through `capture_to_inbox`.

## Dependencies

The Brain is downstream of Devbook, whose reading machinery it uses, and of the Inbox, which routes items **To Brain**. It is a partner of Tasks.

### Outbound dependencies

| Depends on (context/module) | DDD pattern | Integration mechanism | Contract | Why |
|---|---|---|---|---|
| [Devbook](../devbook/context.md) | Customer/Supplier (Devbook = supplier), conforming to the devbook convention as Published Language | In-process use of the supplier's reading machinery | The devbook convention (local ADR 0089 §2); local ADR 0092 §8 | Reading, indexing and rendering a note. |
| [Devbook](../devbook/context.md) | Customer/Supplier (Devbook = supplier), read-only | In-process read of each registered repository's devbook database | The devbook database and its reader (local ADR 0089 §6); local ADR 0092 §8 | The Lobes atlas's repository devbooks. |
| [Devbook](../devbook/context.md) | One-way reference | A [repo link](domain.md#repo-link) resolved against the configured repositories | `.devbook/domain/brain/domain.md#repo-link`; local ADR 0092 §10 | The repository chapter a note is about. |
| [Work](../work/domain.task.md#task) | Partnership | Id-based cross-link, both ways | `.devbook/domain/brain/domain.md#cross-linking`; local ADR 0092 §11 | The tasks and plans a note names. |
| [Repositories](../repositories/context.md) | Customer/Supplier (Repositories = supplier) | Registry lookup by alias | The configured repository aliases | Resolving a repo link's alias. |

The mechanism behind each row, and the one-way rules, are [Strategic rules](../../architecture/08-crosscutting-concepts.md#strategic-rules) and [local ADR 0092 §10](../../architecture/adr/0092-the-brain-a-personal-devbook-and-its-own-context.md#10-links-run-from-the-brain-into-a-repository-never-back).

- **Tasks.** When the app makes a task from a note, [Cross-Linking](domain.md#cross-linking) appends the task's id to the note's `tasks` field.
- **Repositories.** The registry also lists the repositories whose devbooks the Lobes atlas draws. An alias the notes name that the registry does not hold is a ghost devbook there.

### Inbound dependents (known)

| Consumer (context/module) | DDD pattern | Integration mechanism | Contract | What it relies on |
|---|---|---|---|---|
| [Inbox](../inbox/domain.md#inbox-item) | OHS + Published Language (Inbox = supplier) | Published event, `ItemTriaged` (knowledge route) | `.devbook/domain/inbox/domain.md#itemtriaged` | A Knowledge Note for each item routed **To Brain**. |
| [Work](../work/domain.task.md#task) | Partnership | Reference read model plus bi-directional link | `.devbook/domain/brain/domain.md#cross-linking` | Counting the notes that name a task. |
| [Events](../events/context.md) | One-way reference (Brain = supplier) | In-process write through the `WriteNote` use case, and read through the module's `Storage/` ([building block view](../../architecture/05-building-block-view.md#desktop-app)) | A note's path from the Brain's root; local ADR 0085 §3 | A Knowledge Note for each harvested Talk note, which never names the event. |

An item routed **To Brain** from the Inbox may be a capture or an Inbox note; the Brain treats them alike. A harvested Talk note arrives the same way, source `inbox`, its words unchanged. When `tend-brain` files it away from the inbox area, the event's link to its old path reads as missing, as any moved note's does.
