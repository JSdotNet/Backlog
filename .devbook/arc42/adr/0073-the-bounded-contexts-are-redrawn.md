# ADR 0073: The bounded contexts are redrawn

```meta
date: 2026-12-21
related: [".devbook/arc42/05-building-block-view.md", ".devbook/arc42/adr/0103-dev-pcs-is-a-second-app-in-this-repository.md", ".devbook/arc42/adr/0072-the-tasks-pane-groups-by-plan-and-a-plan-is-queued-as-a-whole.md", ".devbook/arc42/adr/0018-roadmap-plan-and-pace-ride-the-task-feed.md", ".devbook/arc42/adr/0028-progress-is-its-own-boundary-and-tasks-knows-no-sprints.md", ".devbook/arc42/adr/0035-goals-and-impediments-replace-sprints.md", ".devbook/arc42/adr/0040-the-brain-is-its-own-bounded-context.md", ".devbook/arc42/adr/0050-events-is-its-own-bounded-context.md", ".devbook/arc42/adr/0054-clarify-outcomes-follow-gtd-and-each-item-has-one-home.md", ".devbook/arc42/adr/0055-calendar-is-a-surface-of-its-own-that-reads-layers.md", ".devbook/arc42/adr/0056-the-calendar-owns-its-grid-and-tasks-is-one-layer.md", ".devbook/arc42/adr/0058-agents-and-devices-authenticate-by-grant-and-key-the-owner-by-github-sign-in.md", ".devbook/arc42/adr/0059-tokenless-mcp-calls-get-the-scopes-the-person-opens-to-them.md", ".devbook/arc42/adr/0067-each-module-ships-its-own-ui-project-and-the-apps-compose-them.md", ".devbook/arc42/adr/0069-the-backlog-mcp-server-keeps-grants-and-serves-its-own-skill.md", ".devbook/arc42/adr/0071-agent-changes-are-restorable-through-a-change-journal-beside-the-store.md"]
c4: [backlog.desktop.work, backlog.desktop.insights, backlog.desktop.repositories, backlog.desktop.devPc]
c4-touches: [backlog.desktop.brain, backlog.desktop.devbook, backlog.desktop.events, backlog.desktop.calendar, backlog.desktop.shell, backlog.desktop.mcp, backlog.desktop.sync, backlog.desktop.notifications, backlog.taskStore, backlog.mobile]
```

Eighteen bounded contexts become thirteen, with two compositions and one channel beside
them. Tasks and Roadmap Planning merge into **Work**; Monitoring & Dashboard merges into
Productivity as **Insights**; Environment folds into Repository Management as
**Repositories**; Progress is renamed **Goals**; Technology Stack is dissolved. Sync,
Notifications and the change journal are generic, the Calendar and the desktop shell are
compositions, and the MCP server is a channel. Every stored value that carries an old name
is renamed with a migration and a compatibility read.

## Status

```meta
```

Proposed, 2026-11-26. Built by the entries of the plan `+boundary-redesign` on
`plan/boundary-redesign`; each later entry implements one section below and cites it.

A **local** decision, numbered in the local sequence. Every bare ADR number below means
the local one.

The person settled every section on the boundary review of 26 November 2026, read from
`main` at `0294356` with PR #2018 (ADR 0072) and PR #2051 merged. Where this record
departs from the review's own proposal, *Rejected* says so.

## Context

```meta
```

Code facts below are reference counts in `src/`, not runtime checks.

**Tasks and Roadmap Planning already act as one context.** They are the map's only
Partnership pair besides Tasks–Brain, with ids crossing both ways. Roadmap defines the plan
tag; Tasks offers it in its picker. Seven adapters in `Backlog.Infrastructure.FileSystem`
answer Roadmap ports over Tasks (`ImportedPlanSource`, `RoadmapPlanIntake`,
`RoadmapCompletedWork`, `RoadmapWorkChanges` and three more), and one answers Tasks'
`IRoadmapTagSource` from Roadmap. In Tasks, 42 of 141 files mention the roadmap; in
Roadmap, 16 of 83 use task ids or task types. The plan is a row in the same SQLite database
as the tasks, and it and the pace ride the `/tasks` feed (ADR 0018). Every consumer reads
both: Progress (task by id, plan by tag), the dashboard's plan progress, and the Calendar,
where each answers one layer port (ADR 0056). ADR 0072 then stores a plan's My Day date on
Roadmap's item while the My Day rule that reads it stays in Tasks: one rule across two
contexts.

**Capacity has three owners.** The working week is set in Productivity, travels inside
Roadmap's `planning-pace` document, and lives in the shared kernel as `WorkingHours`.

**Monitoring & Dashboard has no code of its own.** Productivity's code lives in
`Backlog.Modules.Dashboard`. Monitoring's chapter is 22 lines describing a standalone team
service; `FollowUpCaptured`, `ProductivityRecorded` and `MachineStatusChanged` have no
reference in `src/`. Productivity → Monitoring → Productivity is a loop between one built
context and one unbuilt one, and *Dashboard* names both a module and a different context.

**Environment has no code.** Its context chapter is 21 lines; `EnvironmentShortcutUsed`
and the shortcut types have no reference in `src/`. It already depends on the repository
registry, and its destinations (the local harness, staging, production, a repository's
dashboards) are facts about a registered repository.

**Progress is named for something else.** *Progress* collides with Monitoring's *Progress
Signal*. Its settings keys already say goals (`goals.iteration-length`,
`goals.iteration-anchor`), and the weekly review lives in it (ADR 0054 §8).

**Technology Stack duplicates the devbook on paper.** It has no module;
`BaselineProvided` and `TechnologyBaseline` have no reference in `src/`, and none of its
four edges is built. A repository's technology graph and its ratings are the devbook
`tech/` folder, drawn by 15 `Technology*` files in `Backlog.Modules.Devbook.UI`. Devbook's
reader already reads every registered repository's devbook for the Brain's Lobes atlas.

**Some rows on the map are not contexts.** Sync's own chapter says it is not what sets the
product apart, and Notifications reads none of its publishers' data (ADR 0039). The change
journal records changes across tasks, plans, goals, inbox triage, events and devbook state
(ADR 0071). The Calendar owns its grid and reads layers (ADR 0055, 0056), like the desktop
shell. The MCP server owns no data, passes each tool group through to one context's
Abstractions (ADR 0012), and keeps the agent grants and scopes in `SharedKernel.Mcp`
(ADR 0058, 0059, 0069); the map never mentions it.

**A Machine is modelled three times:** `DashboardMachine` in Dashboard, machine-name strings
in Dev PC Management, and the device identity in Sync. Dev PC Management owns no machine
type.

**A Talk note keeps an Inbox item alive.** An event holds each Talk note by its Inbox note
id (ADR 0050), while ADR 0054 says every Inbox item ends in one home. The link is also
missing from the map.

**Brain's screens reach into Devbook's.** `Backlog.Modules.Brain.UI` references
`Backlog.Modules.Devbook.UI`, the one module-to-module reference that skips Abstractions,
which ADR 0067's rule that each module ships its own UI breaks.

**The map misleads.** About a dozen edges touching Technology Stack, Environment and
Monitoring are drawn solid with no code behind them, while Sessions' unbuilt edges are
dashed. Edges run from supplier to consumer, but no legend says so, and `Notify → Devbook`
reads as Notifications depending on Devbook.

## Decision

```meta
```

### 1. Work

```meta
```

Tasks and Roadmap Planning merge into one core context, **Work**, with **Task** and
**Plan** as separate aggregates. The split of *priority* stays as an invariant inside it: a
task owns its execution priority, a plan its planning priority and sequence, and neither
writes or derives the other's value. Capacity — pace, the working week and day overrides —
moves into Work from Productivity. ADR 0072's split of My Day between the plan item and
the task rule ends inside Work. The modules merge into `Backlog.Modules.Work`, with
`Backlog.Modules.Work.Abstractions` and `Backlog.Modules.Work.UI`.

### 2. Insights

```meta
```

Monitoring & Dashboard merges into Productivity, and the result is renamed **Insights**. It
reads Work, Sessions, Repositories and Dev PCs and owns no work. Team monitoring and
multi-repo scanning are dropped as ideas. `Backlog.Modules.Dashboard` becomes
`Backlog.Modules.Insights`.

### 3. Repositories

```meta
```

Environment folds into Repository Management, renamed **Repositories**. A repository holds
named environments, each with a launch link; a destination with no repository sits in a
no-repository group. `Backlog.Modules.RepositoryManagement` becomes
`Backlog.Modules.Repositories`. Sessions keeps its own term *Environment*, which now means
only where a session ran.

### 4. Goals

```meta
```

Progress is renamed **Goals** and stays its own context: Work knows no goals (ADR 0028,
0035). `Backlog.Modules.Progress` becomes `Backlog.Modules.Goals`.

### 5. Technology Stack is dissolved

```meta
```

A repository's technologies, ratings and deprecations live in the devbook `tech/` folder.
The tools a machine must have are Dev PCs' tool catalog. Portfolio adoption across
repositories is a Repositories read through Devbook's reader.

### 6. Generic and composition

```meta
```

Sync, Notifications and the change journal (ADR 0071) are **generic**. The Calendar and the
desktop shell are **compositions**, not contexts: they read contracts and own no state. The
MCP server is a **channel**; the agent grants and scopes (ADR 0058, 0059, 0069) belong to
it, not to a context.

### 7. Machine

```meta
```

The **Machine** and the machine list belong to the Sessions module, over Sync's device identity:
session records fill the list, and Insights reads it from there. Dev PCs, a second app since
[ADR 0103](0103-dev-pcs-is-a-second-app-in-this-repository.md), owns no Machine and needs no
machine identity: its host hands it a key for this PC's own folder.

### 8. Talk notes

```meta
```

When an event is marked Harvested, each linked Talk note is written as a new note in the
Brain's inbox, the event links it by that Brain path, and the Inbox note is archived. A path
that `tend-brain` later files away shows as missing and is relinked by the person, as any
moved Brain note is today. Events then links only into Work and the Brain, and depends on
the Inbox only for triage.

### 9. Brain.UI

```meta
```

`Backlog.Modules.Brain.UI` reaches the Devbook pane through `Backlog.Modules.Devbook.Contracts.UI`,
not through `Backlog.Modules.Devbook.UI` (ADR 0067). The contracts project is what the pane
publishes to a mode from another context: the pane mode `IDevbookPaneMode`, the atlas and
Lobes, the scope, and the chapter content, editor and parser. The viewer a note is read with,
`DevbookMarkdownView`, is in `Backlog.UI.Components`, and the chapter model it draws is in
`Backlog.SharedKernel.Devbook`. Devbook.UI references the contracts project; Brain.UI and
Devbook.UI never reference each other.

### 10. Stored values

```meta
```

Every stored value that carries an old context name — feature-flag keys, settings file
names and keys, SQLite tables and columns, sync document kind tokens, MCP tool names — is
renamed. Each rename ships with a migration and a compatibility read that still accepts the
old value from older installs and paired devices. A renamed MCP tool keeps its old name
registered as an alias, which the tool list may leave out, and the `backlog-tools` skills that call it switch to the new name
in the same change.

### 11. Map conventions

```meta
```

On the context map, arrows point from supplier to consumer, and an edge with nothing built
behind it is dashed.

## Consequences

```meta
```

- **The landscape reads five core contexts** — Capture, Inbox, Work, Brain, Devbook — six
  supporting — Goals, Sessions, Insights, Repositories, Dev PCs, Events — and two generic,
  Sync and Notifications.
- **The Work merge is the largest step.** Two module sets, their Abstractions and UI, the
  adapters between them, and every consumer's reference move to one; the seven
  Roadmap-over-Tasks adapters fold into the module.
- **Consumers read one supplier for tasks and plans,** Goals and the Calendar included.
- **Every rename is a stored-value migration** (§10). A device on an older build keeps
  sending the old token, so each compatibility read stays until no paired device can carry
  it.
- **Agents keep working across the rename:** an old MCP tool name still answers, through its
  alias.
- **Five unbuilt edges leave the map** with Environment, and Technology Stack's four with
  it.
- **A Talk note's link can break** when `tend-brain` files it, and the person relinks it.
- **The domain folders follow** the new contexts: `tasks/` and `roadmap/` into `work/`,
  `productivity/` and `monitoring/` into `insights/`, `environment/` into
  `repositories/`, `progress/` into `goals/`; `technology-stack/` goes.

## Rejected

```meta
```

- **Keep the modules apart under one Work context.** The review allowed one context across
  two modules; the adapters between them would stay, and the seam they cost is the evidence
  for the merge.
- **Keep the persisted names unchanged.** The review proposed it to avoid migrations. A
  stored `roadmap` or `progress` token keeps the old boundary alive in every database and
  feed, so each is renamed with a compatibility read instead.
- **Rename the Sessions term to *Host*.** With Environment folded into Repositories, the
  word means one thing in each remaining context, and Sessions' record and screens keep it.
- **Keep the `Dashboard` module name.** It is the name that collided with the Monitoring
  context.
- **Park team monitoring and multi-repo scanning as ideas.** Nothing in the product needs
  them; they are dropped, not parked.
- **Fold Goals into Work.** A goal has its own lifecycle, and Work knows no goals (ADR 0028,
  0035).
- **Expose Devbook's viewer through `Devbook.Abstractions`.** An Abstractions project holds
  contracts, not screens; `Devbook.Contracts.UI` keeps both UI projects free of each other.
- **Keep a Talk note in the Inbox.** It breaks ADR 0054's one-home rule.

## History

```meta
```

| Date | Change | Why |
| --- | --- | --- |
| 2026-12-21 | §7's amendment is built: `Machine`, `MachineId` and `IMachineRegistry` are in `Backlog.Modules.Sessions.Abstractions`, and Insights reads them there. Dev PCs keeps this PC's choices under a `PcFolder` key the Backlog host fills with the device identity. | Plan `dev-pcs-app`, entry `cut-ties` (local ADR 0103). |
| 2026-12-20 | §7 amended by ADR 0103: the Machine and the machine list move to the Sessions module; Dev PCs owns no Machine. | Dev PCs becomes an app of its own that must run without Backlog, and only session records fill the list. |
| 2026-12-20 | §10 for Devbook, completed: ADR 0058 §4 now names `devbook_read_chapter` and `devbook_list_chapters`, so of the two records the row below names, only ADR 0077 keeps the old names. | ADR 0058's scope tables are where an agent's access is read, and the old names there read as tools the list no longer offers. |
| 2026-12-20 | §10 for Devbook. Renamed: the MCP tools `list_knowledge_contexts`, `list_knowledge_chapters` and `read_knowledge_chapter` to `devbook_list_contexts`, `devbook_list_chapters` and `devbook_read_chapter`, the `backlog-tools` and `backlog-herdr` plugins switched. Each old name still answers, under the same scope and grants, but is an alias the tool list leaves out, unlike `get_roadmap`. ADRs 0058 and 0077 keep the names they were written with. | The tools serve the devbook, and their siblings already say so. An old name in the list would offer an agent the same tool twice. |
| 2026-12-02 | §10 for Work, second step. The task feed now writes the plan under `work-plan`, and desktop and phone still read `roadmap-plan`. A device whose push mark sits under `roadmap-plan` sends the plan once more under `work-plan`. The replica refuses that same-stamp push, so it keeps the old token until the plan is next edited. | Every paired device runs v0.1.154 or later, the first build that reads `work-plan` (plan entry `paired-devices-read-work-plan`). Plan entry `write-work-plan-token`. |
| 2026-12-02 | §10 for Insights, recorded after the fact. Renamed: the stored shell surface id `dashboard`, and the enum name `Dashboard` written before it, to `insights` (`ShellNavigationStore` in `Backlog.Infrastructure.FileSystem`); the Settings page id `dashboard` to `insights` through `SettingsPages.RetiredIds`. Both read the old value back as the new one, and the next save writes the new id. | PR #2065 built both with the Dashboard module's rename and left no History row. |
| 2026-12-02 | §6 reaches the Domain view: a context folder the map names as a composition, as it names the Calendar, shows as a composition rather than a supporting context and states no subdomain type. The Calendar's `context.md` says it is a composition. Inherited ADR 0009 names `Backlog.Modules.Repositories` and `AddRepositoriesModule`, and the building-block view names Insights and `InsightsAiContentSource` among the Ask AI sources. | The devbook gaps the boundary redesign's final check found. |
| 2026-11-26 | §9 names the project: Brain.UI reaches the Devbook pane through `Backlog.Modules.Devbook.Contracts.UI` — the pane mode, the atlas and Lobes, the scope, and the chapter content, editor and parser — with the viewer `DevbookMarkdownView` in `Backlog.UI.Components`, where §9 said only *a shared component*. The context map's Devbook–Brain edge, Devbook's dependency row and the building-block view name the same project. | PR #2077 published a wider surface than one component. |
| 2026-11-26 | §10 for the names agents hold. Renamed: the MCP grant scopes `tasks:read`, `tasks:write` and `tasks:admin` to `work:read`, `work:write` and `work:admin`, each old name read as its new one wherever a scope arrives — a stored grant, an access request and the Unauthenticated row are read under the new names without a version bump, so no token is retired and no grant asks the person again, a token minted before the rename passes a `work:*` policy, and an agent asking for an old name is given the new one; every Goals error code `progress.*` to `goals.*`, `progress.goal_not_found` and `progress.item_in_other_goal` among them, with no read for the old codes, which are answers and never stored. The `track-goals` skill, the Goals chapters and ADRs 0012, 0058, 0059, 0069 and 0071 name the new values; their History rows keep the names they were written with. | Plan entry `agent-facing-renames`. |
| 2026-11-26 | §10 for Work. Renamed: the SQLite table `roadmap_plan` to `work_plan` and its stamp owners `roadmap` and `journal:roadmap_plan` to `work_plan` and `journal:work_plan`, the row copied once and the old table kept unread; the change journal kind `roadmap-plan` to `work-plan`, the old kind still restored; the phone's table `roadmap_plan` to `work_plan`, renamed once with its cursor kept; the task feed kind token `roadmap-plan` to `work-plan`, in two steps: both tokens are read on desktop and phone from this build, and `roadmap-plan` is still written until no paired device runs a build without that read, because an older phone would list a `work-plan` document as a task; the notification subject context `tasks` to `work`, the old one read as the new; the MCP tool `get_roadmap` to `get_planned_work`, `get_roadmap` kept as its alias and the `backlog-tools` skills switched. Kept, as names of a thing rather than the context: the `tasks` table and its columns, the `task` kind, `planning-pace`, `task-sync-state.json`, `planning-velocity.json`, `my-day-preferences.json`, the `tasks` and `roadmap` surface ids, and the `roadmap` metadata field. | Plan entry `work-stored-values`. |
| 2026-11-26 | Proposed: Work, Insights, Repositories and Goals; Technology Stack dissolved; Sync, Notifications and the change journal generic, the Calendar and the shell compositions, MCP a channel; Dev PCs owns the Machine; Talk notes move to the Brain on harvest; Brain.UI off Devbook.UI; every old-name stored value renamed with a migration; supplier-to-consumer arrows, unbuilt edges dashed. | The boundary review the person settled for `+boundary-redesign`. |
