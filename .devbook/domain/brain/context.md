# Brain

```meta
index: root
type: context
c4: [backlog.desktop.brain]
related: [.devbook/arc42/adr/0040-the-brain-is-its-own-bounded-context.md, .devbook/arc42/adr/0026-the-brain-is-a-personal-devbook-outside-any-repository.md, .devbook/arc42/adr/0027-the-brain-is-a-scope-beside-the-repositories.md, .devbook/arc42/adr/0073-the-bounded-contexts-are-redrawn.md, .devbook/arc42/05-building-block-view.md, .devbook/arc42/08-crosscutting-concepts.md]
```

The Brain is one person's own notes: one devbook-shaped folder per user, outside every repository (local ADR 0026). It is also the scope of everything that person files against no repository (local ADR 0027). Its notes are [Knowledge Notes](domain.md#knowledge-note), organized under [areas](domain.md#para-category), linked to [Work](../work/domain.task.md#task) by id and, one way, into a repository's devbook. The person and their agent own its structure, as a repository owns its devbook.

What the context owns is [local ADR 0040 §1](../../arc42/adr/0040-the-brain-is-its-own-bounded-context.md#1-the-brain-is-a-bounded-context), plus the folder's `CONVENTIONS.md`.

Outside it:

- the reading machinery and the [planning fields](../devbook/domain.md#shared-value-objects), which [Devbook](../devbook/context.md) supplies and registers ([local ADR 0040 §2–3](../../arc42/adr/0040-the-brain-is-its-own-bounded-context.md#2-devbook-supplies-the-reading-machinery-as-customersupplier));
- the folder's sync between machines, which the folder's own sync product does;
- the header scope's storage and the chip strip, which the desktop shell owns;
- the work items a note links to, which [Work](../work/domain.task.md#task) answers;
- triage, which the [Inbox](../inbox/domain.md#inbox-item) does before it routes an item **To Brain**.

## Brain folder

```meta
type: setting
key: brain.settings.json
scope: user
default: none
related: [".devbook/domain/brain/features.md#brain-folder-setup", ".devbook/arc42/adr/0026-the-brain-is-a-personal-devbook-outside-any-repository.md", ".devbook/domain/brain/requirements.md#requirement-a-folder-that-cannot-hold-the-brain-is-refused"]
tests: [unit:dotnet:Backlog.Infrastructure.FileSystem.UnitTests.BrainSettingsStoreTests, unit:dotnet:Backlog.Desktop.UI.UnitTests.SettingsBrainFolderTests, unit:dotnet:Backlog.Infrastructure.FileSystem.UnitTests.BrainFolderWatchTests, unit:dotnet:Backlog.Infrastructure.FileSystem.UnitTests.BrainFolderSourceTests, unit:dotnet:Backlog.HostComposition.UnitTests.MauiDesktopCompositionTests.The_maui_head_composes_the_brain_beside_the_repository_devbook]
```

The folder that holds the person's Brain, chosen on the Brain card in Settings › Storage. It ships with no value, because no path suits every person. Until one is chosen, the Brain has no notes, the Brain chip still scopes tasks, and the Devbook pane on the Brain asks for a folder.

| What the person enters | What happens |
| --- | --- |
| A folder outside every repository (a OneDrive folder is the expected one) | Kept as the Brain folder |
| A folder that does not exist yet | Created, then kept |
| A folder inside a repository's working tree, a relative path, or a file | Refused ([A folder that cannot hold the Brain is refused](requirements.md#requirement-a-folder-that-cannot-hold-the-brain-is-refused)) |
| Nothing (the field blanked) | The setting is cleared |

**Storage.** The path is kept on this machine, in a file of its own beside the workspace settings ([Brain, Inbox, Insights and Dev PC adapters](../../arc42/05-building-block-view.md#brain-inbox-insights-and-dev-pc-adapters)). The app must know the path before it can read the folder, so [the path stays out of the folder](requirements.md#requirement-the-path-stays-out-of-the-folder). It is not one of the workspace settings, which decide where the backlog lives and are backed up; moving the backlog never moves the Brain.

**Readers.** Every reader takes the setting through the port the [building block view](../../arc42/05-building-block-view.md#desktop-app) names. `BrainSetup` holds the chip's two names and the link to the card.

**Live reload and database keying.** A change of folder shows without a restart, and choosing another folder builds another database; how the watch and the database follow the setting is [Devbook Database](../../arc42/08-crosscutting-concepts.md#devbook-database).

## Lobes atlas

```meta
type: feature-flag
key: atlas-lobes
default: off
related: [".devbook/domain/brain/features.md#lobes-atlas", ".devbook/domain/brain/requirements.md#lobes-atlas"]
```

With the `atlas-lobes` flag on, the Devbook pane's **Atlas** button opens the [Lobes atlas](features.md#lobes-atlas) on the header's repository scope, whose anchor the pane reads. The shell header offers the atlas. Off, the button opens today's atlas and the header offers none. The Technology section keeps its own views either way.

It ships off, marked in development, while the Lobes atlas is finished. How a switch is listed and kept is [Feature Enablement](../../arc42/08-crosscutting-concepts.md#feature-enablement).

## Over MCP

This context has no tool group on the [MCP channel](../../arc42/05-building-block-view.md#mcp-channel) (local ADRs 0012, 0073 §6). The Brain is a scope on Devbook's groups instead: `repository: "#brain"` reads, captures into and lists the review dates of the Brain through [`DevbookTools`](../devbook/context.md#over-mcp). `DecisionTools` and `SyncDirectionTools` refuse the scope, since the Brain keeps no workflow state and no sync direction.

## Dependencies

The Brain is downstream of Devbook, whose reading machinery it uses, and of the Inbox, which routes items **To Brain**. It is a partner of Tasks.

### Outbound dependencies

| Depends on (context/module) | DDD pattern | Integration mechanism | Contract | Why |
|---|---|---|---|---|
| [Devbook](../devbook/context.md) | Customer/Supplier (Devbook = supplier), conforming to the devbook convention as Published Language | In-process use of the supplier's reading machinery | The devbook convention (local ADR 0016); local ADR 0040 §2 | Reading, indexing and rendering a note. |
| [Devbook](../devbook/context.md) | Customer/Supplier (Devbook = supplier), read-only | In-process read of each registered repository's devbook database | The devbook database and its reader (local ADR 0015); local ADR 0040 §2 | The Lobes atlas's repository devbooks. |
| [Devbook](../devbook/context.md) | One-way reference | A [repo link](domain.md#repo-link) resolved against the configured repositories | `.devbook/domain/brain/domain.md#repo-link`; local ADR 0027 §6 | The repository chapter a note is about. |
| [Work](../work/domain.task.md#task) | Partnership | Id-based cross-link, both ways | `.devbook/domain/brain/domain.md#cross-linking`; local ADR 0052 | The tasks and plans a note names. |
| [Repositories](../repositories/context.md) | Customer/Supplier (Repositories = supplier) | Registry lookup by alias | The configured repository aliases | Resolving a repo link's alias. |

The mechanism behind each row, and the one-way rules, are [Strategic rules](../../arc42/08-crosscutting-concepts.md#strategic-rules) and [local ADR 0040](../../arc42/adr/0040-the-brain-is-its-own-bounded-context.md#4-links-stay-one-way-and-neighbours-follow-the-brain).

- **Tasks.** When the app makes a task or a plan from a note, [Cross-Linking](domain.md#cross-linking) appends the task's id to the note's `tasks` field, or the plan's Roadmap Tag to its `roadmap` list.
- **Repositories.** The registry also lists the repositories whose devbooks the Lobes atlas draws. An alias the notes name that the registry does not hold is a ghost devbook there.

### Inbound dependents (known)

| Consumer (context/module) | DDD pattern | Integration mechanism | Contract | What it relies on |
|---|---|---|---|---|
| [Inbox](../inbox/domain.md#inbox-item) | OHS + Published Language (Inbox = supplier) | Published event, `ItemTriaged` (knowledge route) | `.devbook/domain/inbox/domain.md#itemtriaged` | A Knowledge Note for each item routed **To Brain**. |
| [Work](../work/domain.task.md#task) | Partnership | Reference read model plus bi-directional link | `.devbook/domain/brain/domain.md#cross-linking` | Counting the notes that name a task. |
| [Events](../events/context.md) | One-way reference (Brain = supplier) | In-process write and read through adapters ([building block view](../../arc42/05-building-block-view.md#desktop-app)) | A note's path from the Brain's root; local ADR 0073 §8 | A Knowledge Note for each harvested Talk note, which never names the event. |

An item routed **To Brain** from the Inbox may be a capture or an Inbox note; the Brain treats them alike. A harvested Talk note arrives the same way, source `inbox`, its words unchanged. When `tend-brain` files it away from the inbox area, the event's link to its old path reads as missing, as any moved note's does.
