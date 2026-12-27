# ADR 0085: Solution structure: modules, use-case files and contracts

```meta
date: 2026-12-27
related: [".devbook/arc42/adr/0103-dev-pcs-is-a-second-app-in-this-repository.md", ".devbook/arc42/adr/guidelines/0004-solution-structure.md", ".devbook/arc42/adr/guidelines/0005-persistence.md", ".devbook/arc42/adr/guidelines/0007-application-layer.md", ".devbook/arc42/adr/guidelines/0010-frontend.md", ".devbook/arc42/adr/0086-local-persistence-sqlite-units-of-work-and-the-change-journal.md", ".devbook/arc42/adr/0096-entry-text-import-and-the-roadmap.md", ".devbook/arc42/adr/0102-the-repository-registry-accounts-credentials-archive-renames-and-pull-requests.md", ".devbook/arc42/adr/0098-the-desktop-shell-stack-view-switch-and-windows.md", ".devbook/arc42/adr/0094-agent-sessions-requests-dispatch-questions-loops-and-limits.md", ".devbook/arc42/adr/0097-goals-and-impediments-replace-sprints.md", ".devbook/arc42/adr/0079-domain-rules-are-named-return-result-and-are-proved-by-knockout-tests.md", ".devbook/arc42/05-building-block-view.md", ".devbook/arc42/09-architecture-decisions.md"]
c4: [backlog.desktop, backlog.mobile, backlog.desktop.work, backlog.desktop.insights, backlog.desktop.repositories, backlog.desktop.devPc, backlog.desktop.sync]
c4-touches: [backlog.desktop.brain, backlog.desktop.devbook, backlog.desktop.factory, backlog.desktop.events, backlog.desktop.calendar, backlog.desktop.inbox, backlog.desktop.sessions, backlog.desktop.notifications, backlog.desktop.shell, backlog.desktop.mcp]
```

Backlog is a modular monolith with one module per bounded context. A module is its own
project, a `.Contracts` project and a `.UI` project. Inside it a use case is one file, storage
sits beside the use cases, and no technology reaches `Domain/`. Sync alone keeps its client
adapters in a project of their own.

## Status

```meta
```

Accepted, 2026-12-20, in plan `backlog-solution-refactor`. A **local** decision: it applies
inherited ADRs 0004, 0005, 0007 and 0010 to this repository and keeps the differences it names.
Every bare ADR number below means the local one.

The sections below are built, with §11 as Sync's own layout, and the steps that carried them have
landed. This table names what the code does differently, or only in part, and what settles each row:

| Section | Today | Settled by |
| --- | --- | --- |
| §6 | Only Work's, the Inbox's, Repositories', Events', Notifications' and the Calendar's queries project through a read port (Repositories' through `IPullRequestReads`, the one cache, and `IRepositoryReads`, the registry's rows, since GitHub holds a pull request and the module has no aggregate to load; Events' through `IKnowledgeEventReads` and `IEventSeriesReads`; Notifications' through `INotificationReads`; the Calendar's through `ICalendarPlanReads`, `ICalendarTaskReads` and `ICalendarEventReads`, answered by its joins over the owners' published queries, since it owns no data); the Inbox's `InboxReads` maps the aggregates its repositories load rather than selecting columns, and `Suggest`, `SuggestMany`, `Related` and `ProposeBatch` keep the repository as written exceptions, as do Events' `GetKnowledgeEvent`, `ListPendingAddressLookups`, `GeocodeEventAddress` and `ListBrainNoteCandidates` and Notifications' `ListNeedsYou` and `ListChangeSets`; Sync's fifteen queries read the exchange's own stores, whose documents are the wire records, Sessions' eight project the records of the Contracts ports its pane reads too, since it holds no aggregate, the Brain's `ListBrainReviews` reads the review dates over the Brain's database, the Devbook's seven read the devbook folders, the chapter files and its own stores, since it builds no aggregate, Dev PCs' two read `IDevToolService`, the one port over this PC's catalog file and its CLIs, Insights' fourteen read the derivation that computes each figure, since it owns no data, and the Factory's seven read its configurations, autonomy record, pauses and sequencer, over a committed file and this device's JSON files, as written exceptions; no module's query handler loads its aggregate through the write repository any more | Kept: written exceptions (§13) |
| §6 | Dev PCs' `IDevToolService`, Insights' seven derivations (`IProductivityInsights` to `IAttentionInsights`) and the Factory's `IFactoryConfigurations`, `IFactoryAutonomy`, `IAutonomyLevelChanges` and `IFactoryPauses` stay published ports the handlers send through | Kept, accepted on 2026-12-23 |
| §6 | `DevPcsMcpTools`, the six tools of the Dev PCs app's own MCP server (ADR 0103 §6), is one class in `Backlog.Modules.DevPc`'s `Mcp/` rather than a `Tool` per use case | Kept: an exception §6 names, accepted on 2026-12-23 |
| §6 | Repositories' pull-request handlers are built inside the one `PullRequests` over its cache, not registered, behind the published port `IPullRequests` (ADR 0102 §9) | Kept, accepted on 2026-12-23 |
| §7 | Every module's contracts project is `.Contracts`; Work's, the Inbox's, Capture's, Events', Notifications', the Calendar's, the Brain's, the Devbook's, Dev PCs', Insights' and the Factory's hold the use cases other code sends, the Brain's beside the stores its handlers write through, the Devbook's beside its stores' ports and, in `Database/`, the devbook database's reader, Repositories' `IPullRequests` and its pure rules, Sessions' its records and the ports its pane and the other contexts read, `IDeliverySurfaceLifecycle` and `IQuestionRelay` among them, since only an agent sends its use cases, and Sync's the wire records and participant ports of §11, since its own cloud host alone sends its use cases; the ports that Dev PCs, Insights and the Factory also publish are the §6 row's | Kept |
| §7 | Eleven specs, each over the data of a use case: Work's `IChangeTaskStatusSpec`, `IRoadmapItemSpec`, `IRescheduleItemSpec`, `IPutPlanOnMyDaySpec`, `IMilestoneSpec`, `IEditGoalSpec` and `IMoveImpedimentSpec`, the Inbox's `IEditNoteSpec`, Events' `IEventDatesSpec` and `IStartEventSeriesSpec`, and Notifications' `ISubjectCloseSpec`. Seventeen behaviours still take several data inputs: five of `TaskItem`, three import behaviours of the plan, seven of `InboxItem` and two of the knowledge event, each with its reason in the test of §13. Sync's aggregates take one data input or none | Kept, accepted on 2026-12-23 |
| §8 | Every module but Sync, which keeps its client adapters apart for good (§11), has folded its `.Adapters` project in; Repositories, Capture, the Calendar, Sessions, the Brain, the Devbook, Dev PCs, Insights and the Factory hold no aggregate and so no `Domain/` folder, a written exception to the domain scan (`Repository.FoldedModulesWithoutADomain`) | Kept: written exceptions (§13) |
| §8 | An adapter that joins areas or answers another context sits at the module root in a folder named for its technology, not for what it does: Work's `FileSystem/`, `GitHub/` and `SpecManager/`, and the like in the other folded modules | Kept, accepted on 2026-12-23 |
| §12 | Tracing, validation, errors, unit of work and events wrap every registered handler. Repositories' pull-request handlers are not registered, so they run unwrapped. Sessions', the Brain's, the Devbook's, Dev PCs', Insights' and the Factory's commands run in no unit of work, since each port commits its own write: a Brain note is a file, the Devbook's remarks, subject states and sync directions are JSON files of its own beside a rebuildable index, a Dev PC write changes this PC's CLIs and files, an Insights refresh drops a cache in memory, and a Factory write changes this device's JSON files beside a repository or opens a pull request. To Brain and the Talk-note harvest run in none either: each writes its Brain note first, tried three times, and saves its own record after | Kept: §12 allows `[OutsideUnitOfWork(reason)]`. Repositories' handlers follow their §6 row |
| §12 | The goal, the plan, the task, the Inbox item, the knowledge event, the event series and the notification raise events. The impediment raises none and keeps its signal (§8); the Inbox's list and group and Events' attachment request raise none either. Sync's records and the Devbook's, which are no `AggregateRoot<TId>`, raise none | Kept, accepted on 2026-12-23 |
| §12 | A command is validatable where one of its rules is a named guard that needs only the command, and its handler answers a `Result`: `SetPlannedHours`, and commands of the goal, the impediment, the plan, the knowledge event, the event series, the Inbox's item, lists and groups, `PublishNotification`, and Sync's two that name a device. A command whose handler answers its payload, as every agent's tool does, cannot carry the refusal, and hands it on from the validated command it sends; a refusal that is no named guard, such as `roadmap.title_required`, is still the handler's. Two commands with such a guard stay out: `SkipKnowledgeEvent`, whose reason is asked for only after its event is known not to be final, and Sync's device key (`sync.device.key-is-p256`), whose guard judges an imported key the handler disposes | Kept, accepted on 2026-12-23 |
| §12 | Only the goal is an immutable aggregate, and its handlers save a new version over the `Version` they loaded (ADR 0079 §10); every other handler changes its aggregate in place | Kept, accepted on 2026-12-23 |

**Kept** means the state is final: this record already held it so with no step due, a
section allows it, or a person accepted it on the date given. Where a test of §13 covers a row, it
holds the modules to the *Today* column.

## Context

```meta
```

This record merges ADR 0067 (module UI projects), 0073 (the bounded contexts redrawn), 0074
(infrastructure by technology) and 0078 (Sync participant ports), and adds the solution refactor.

**The boundaries hold; the inside of a module costs too much.** One change to a task passes a
screen, a façade, a port, a handler, a shared DTO, a mapper and an adapter in another project.
The façades add nothing to the handlers behind them, and one DTO serves several use cases, so
none of them can change it alone.

**Two earlier reasons have lapsed.** ADR 0074 kept technology out of the module project because
inherited ADR 0004 forbade it there. That record now puts storage inside the module and
keeps only the domain clean. ADR 0074 also rejected folding the adapters for that same reason.

**Sync is different in code.** `Backlog.Modules.Sync.Adapters` is the client half: HTTP clients,
device keys and the push and pull loops of the desktop and the phone. It references Sync's
contracts and the shared kernel, and neither Sync's domain nor SQLite. `Backlog.Modules.Sync`
holds the service's domain, and only the cloud half references it: the host
`src/App/Backlog.Sync.Api`, on Cosmos DB, Blob Storage, Web PubSub and Notification Hubs.

## Decision

```meta
```

### 1. The bounded contexts

```meta
```

| Subdomain | Contexts |
| --- | --- |
| Core | Capture, Inbox, Work, Brain, Devbook |
| Supporting | Sessions, Insights, Repositories, Dev PCs, Events, Factory |
| Generic | Sync, Notifications |

**Each module is named by one `context.md`.** Every folder under `src/Modules/` is named in the
`code` of exactly one `context.md` under `.devbook/domain/` (the Calendar's is a composition's,
§2), so each module has one chapter that documents its boundary, and the C4 component level
draws it from that `code`.

- **Work** holds tasks, plans and goals, with **Task**, **Plan**, **Goal** and **Impediment**
  as separate aggregates (ADR 0097 for the last two). A task owns its execution priority, a
  plan its planning priority and sequence, and neither writes or derives the other's value.
  Capacity belongs to Work: pace, the working week and day overrides.
- **Insights** reads Work, Sessions and Repositories, and owns no work. Team
  monitoring and multi-repository scanning are dropped as ideas.
- **Repositories** holds each repository's named environments, each with a launch link. A
  destination with no repository sits in a no-repository group. In Sessions, *Environment*
  means only where a session ran.
- **Technology Stack is no context.** A repository's technologies and ratings live in the
  devbook `tech/` folder, and the tools a machine must have in Dev PCs' catalog. Adoption
  across repositories is a Repositories read through Devbook's reader.

On the context map an arrow points from supplier to consumer, and an edge with nothing built
behind it is dashed.

### 2. Generic, composition and channel

```meta
```

Sync, Notifications and the change journal ([ADR 0086 §7](0086-local-persistence-sqlite-units-of-work-and-the-change-journal.md#7-the-change-journal))
are **generic**. The Calendar and the desktop shell are **compositions**, not contexts: they
read contracts and own no state. The MCP server is a **channel**, in a project of its own,
`Backlog.Channel.Mcp` (§8). The agent grants and scopes (ADR 0093 §10 to §13) belong to it and
not to a context.

### 3. Who owns a shared thing

```meta
```

- **Machine.** Sessions owns the **Machine** and the machine list, over Sync's device identity:
  session records fill the list, and Insights reads it from there. Dev PCs, a second app since
  ADR 0103, owns no Machine and needs no machine identity: its host hands it a key for this PC's
  own folder.
- **Talk notes.** When an event is marked Harvested, each linked Talk note is written as a new
  note in the Brain's inbox, the event links it by that Brain path, and the Inbox note is
  archived. A path that `tend-brain` later files away shows as missing, and the person relinks
  it. Events links only into Work and the Brain, and depends on the Inbox only for triage.
- **The Devbook pane in the Brain.** `Backlog.Modules.Brain.UI` reaches it through
  `Backlog.Modules.Devbook.UI`, which publishes the pane mode, the atlas and Lobes, the scope,
  and the chapter content, editor and parser, and sends the pane's writes as Devbook's use
  cases. Devbook.UI never references the Brain.
- **The Factory tab in the Devbook.** `Backlog.Modules.Factory.UI` supplies its page as a tab,
  through an extension point `Backlog.Modules.Devbook.UI` publishes beside the pane mode. The mode
  replaces the whole devbook, and a tab adds one to it. Devbook.UI never references the Factory
  and names no supplier.

These two and the devbook part of Repositories' card (§5) are the only references from one module's
screens to another's, each a written exception.

### 4. Stored values and names

```meta
```

**A context rename renames what it stored, once.** Feature-flag keys, settings files and keys,
SQLite tables, sync document kinds and MCP tool names that carried an old context name are
renamed. Each rename ships with a migration and a compatibility read of the old value, which
stays until no paired device can still send it. A renamed MCP tool keeps its old name as an
alias, which the tool list may leave out.

**A code move renames nothing stored.** These are literal strings, named after what the owner
stores, and they survive every project, folder and namespace move:

- the SQLite tables in `backlog.db`
- `devbook.db`, the `devbook-cache` folder and the other workspace file and folder names
- the Cosmos containers
- the replica document kinds, settings files, MCP tool names, the CNG key name and the
  `HttpClient` names

Two values derive from the assembly. The `generatedBy` stamp in `devbook.db` takes the assembly's
name, and a schema resource keeps an explicit `LogicalName` in its project file.

### 5. A module's projects

```meta
```

| Project | Holds |
| --- | --- |
| `Backlog.Modules.<C>` | The domain, the use cases, the ports, the storage and adapters, one registration |
| `Backlog.Modules.<C>.Contracts` | What other code sends to the module (§7) |
| `Backlog.Modules.<C>.UI` | The module's screens, as a Razor class library |

**Areas.** An area is one aggregate with its use cases, and a module with several areas gives
each a folder. Work has `Tasks/`, `Plans/` and `Goals/`.

```text
Backlog.Modules.Work/
├── Tasks/
│   ├── Domain/            the aggregate, its rules and value objects
│   ├── Storage/           repositories, read ports' SQL, mappings, DDL
│   ├── CreateTask.cs      one file per use case
│   ├── ITaskReads.cs      the read port the queries project through
│   └── ITaskRepository.cs
├── Sync/                  a slice folder: the answer to one outside port
└── WorkModuleRegistration.cs
```

**A domain folder is named `Domain/`** in every module.

**A test project mirrors the project it tests,** as `<Project>.UnitTests`, and a test's namespace
is that project's name followed by its folder: `Backlog.Modules.Work.UnitTests.Tasks`, never
`Backlog.Modules.Work.Tasks.UnitTests`. A module's tool tests sit with the code that ships its tools.

**The UI stays with its module.** A module's screens live in its own `.UI` project and register
their surfaces there (ADR 0098). The shared components are `src/Core/Backlog.UI.Components`. The
heads and shells under `src/App/` compose the module libraries, and the hosts under
`src/Harness/` serve them in a browser. Only shell-wide chrome goes in a `src/App/` shell. This
meets inherited ADR 0010's rule that the UI is its own app: no UI code is in an Api project. A
screen reads and writes no file and starts no process; an adapter does.

**A part named for one context, which no other context draws, sits in that context's `.UI`,** not
in the shared library. It goes in the project's `Components/` folder and draws from its parameters
alone: it injects no handler, port or store. Its style rules ship in the module's stylesheet; the
badge tones stay in `components.css`, with every other tone. A part several contexts draw, or one
that names no context, stays in the library.

**The storybook may reference a module's `.UI`** to show the parts in its `Components/` folder, so
that a part stays reviewable on its own after it leaves the library. `Backlog.UI.Storybook`
registers no module, and `No_story_shows_a_modules_screen` keeps it to those parts. Its missing
references no longer prove the library free of the domain; `The_shared_ui_library_never_references_a_module_or_infrastructure` does.
`The_storybook_harness_hosts_only_the_library_and_module_parts` holds the references,
`Every_component_in_the_library_is_rendered_by_a_story` asks a story for each part, and
`A_module_part_injects_only_the_script_runtime` keeps a part drawable with nothing behind it.

**The desktop shell is chrome only.** `Backlog.Desktop.UI` holds the shell's own screens and
composes the modules' `.UI` projects. A module's settings page sits in that module's `.UI`, as
Repositories' and the GitHub accounts' pages do in `Backlog.Modules.Repositories.UI`. A file the
shell reads or writes sits behind a port, and its adapter in the port's owner, or in
`Backlog.Infrastructure.*` when it is pure technology, registered by the composition root
(`AddShellStorePorts`). The shell references no `Backlog.Infrastructure.*`, `.Adapters` or module
implementation project and names none of their namespaces. What a module's `.UI` references does not
flow on to it either: its project sets `DisableTransitiveProjectReferences`.
`DesktopUiReferenceRatchetTests` holds both. Each store's port and owner:

| Store | Port | Owner of port and adapter |
| --- | --- | --- |
| Workspace settings file: root folder, backup repository and schedule, devbook cache, change history; the tray and MCP server settings | `IWorkspaceStorage`, `IDesktopHostSettings` in `Backlog.SharedKernel.Storage` | `Backlog.Infrastructure.FileSystem`, pure technology |
| Backup, change history's Clear, agent checkpoints | `IStorageBackup`, `IChangeHistoryCleanup`, `IAgentCheckpoints` in `Backlog.SharedKernel.Storage` | `Backlog.Infrastructure.FileSystem` |
| The shell's navigation file and remembered windows | `IShellNavigation`, `IRememberedSurfaceWindow` in `Backlog.SharedKernel` | `Backlog.Infrastructure.FileSystem` |
| Calendar, Factory, notification centre and Tasks view preferences | Each module `.UI`'s own port | The composition root, `Backlog.Desktop.Composition.Shell` |
| Claude accounts and their check | `IClaudeAccounts` in Insights' `.Contracts` | Insights (`Claude/ClaudeAccounts`) |
| Azure Maps key | `IEventMapKey` in Events' `.Contracts` | Events (`AzureMaps/`) |
| Brain folder card | `IBrainFolderCard` in the Brain's `.Contracts` | The Brain (`FileSystem/BrainFolderSetup`) |
| Pull request pins, the registry the pane reads, the feedback report's issue | `IPullRequestPins`, `IPullRequestRepositories`, `IIssueFiling` in Repositories' `.Contracts` | Repositories (`GitHub/`) |
| The GitHub connection, accounts and usage endpoint on Settings and the AI page | `GitHubSettingsState` in `Backlog.Modules.Repositories.UI` | Repositories |

**What Repositories' pages reach.** `Backlog.Modules.Repositories.UI` references neither Work nor
the Inbox, which sit downstream of Repositories on the context map:

- **The rename cascade, the open-task count and the refile on archive** go through a port of
  Repositories' own in `Backlog.Modules.Repositories.Contracts`, `IRepositoryFollowers`. The
  desktop shell answers it by sending Work's `RenameRepository`, `ListTasks` and
  `RefileRepositoryTasks` and the Inbox's `RenameRepository`, as ADR 0102 §11 composes the
  readers of a pull request.
- **The repository card's devbook part** takes `Backlog.Modules.Devbook.Contracts` (the folder
  source, `IDevbookFolderSource`) and `Backlog.Modules.Devbook.UI` (`DevbookSourceSelection`). The
  context map has Repositories as Devbook's customer, and the architecture tests' cross-context
  allow-list names both edges.
- **The GitHub connection and the CLI accounts** are a `GitHubSettingsState` in
  Repositories.UI. The Settings screen holds it and passes it to its pages, so the AI providers
  page and the menu's badge read the same state as the GitHub accounts page.
- **The pull requests pane** and its surface registration are Repositories', in
  `PullRequests/`. The pane matches a pull request to its session, so Repositories.UI takes
  `Backlog.Modules.Sessions.Contracts` (`IAgentSessionSource`, `IDeliveryRunEvidence`). The
  context map draws that edge and the allow-list names it. No Sessions project references
  Repositories, so the two form no cycle.
- **The task a pull request belongs to** goes through `PullRequestsSurfaceWiring` in
  Repositories.UI, which the desktop shell fills per window: the repository scope and hues, the
  task, and the jumps to a task and a session. The shell asks Work's `ITaskLookup`, as ADR 0102
  §11 says, so Repositories.UI still references no Work project.
- **What joins two other contexts' screens stays in the shell:** `SessionPullRequestStatuses`,
  the session card's verdict, and `PullRequestSubjects`, which closes a session's notifications.

**Who references what:**

| Project | May reference | Never |
| --- | --- | --- |
| `Backlog.Infrastructure.<Technology>` | `Backlog.SharedKernel`, other technology projects | any `Backlog.Modules.*` project |
| `Backlog.Modules.<C>` | `Backlog.SharedKernel`, its own and other modules' `.Contracts`, technology projects | another module's implementation, any `.UI` |
| `Backlog.Modules.<C>.Contracts` | `Backlog.SharedKernel` | its own module, any technology project |
| `Backlog.Modules.<C>.UI` | `Backlog.SharedKernel`, `Backlog.UI.Components`, its own module and `.Contracts`, technology projects; another module's `.Contracts` or `.UI` only where the context map draws the relationship and the cross-context allow-list names the edge | another module's implementation |
| `Backlog.Channel.Mcp` | `Backlog.SharedKernel`, `Backlog.Infrastructure.Mcp` and other technology projects, every module whose `McpToolSet` it lists, modules' `.Contracts` | any `.UI`, a head or a composition root |
| `Backlog.Desktop.UI`, the shell | `Backlog.SharedKernel`, `Backlog.UI.Components`, modules' `.UI` and `.Contracts` | any module implementation, `Backlog.Channel.Mcp`, any `Backlog.Infrastructure.*` or `.Adapters` project |
| composition roots: `Backlog.Desktop.Composition`, the heads and the web harnesses | every module they register, `Backlog.Channel.Mcp` | — |
| `Backlog.UI.Storybook` | `Backlog.UI.Components`, `Backlog.Aspire.ServiceDefaults`, a module's `.UI` whose `Components/` parts it shows | any module implementation or `.Contracts`, any `.Adapters` or `Backlog.Infrastructure.*` project, a head or a shell |

Sync differs, as §11 says: its `.Adapters` project references Sync's contracts, the shared kernel and
technology, and `Backlog.Modules.Sync` references neither it nor a technology.

### 6. A use case is one file

```meta
```

A use case is a `static class` named after it, in one file in its area's folder. It holds its
`Command` or `Query`, its `Response`, its `Handler` and, where an agent calls it, its MCP `Tool`.
A command or query that other code sends is declared in `.Contracts` instead (§7).

- **A response per use case.** The handler builds its own `Response`. No use case returns
  another's, and there is no `DataTransferObjects/` folder or mapper per aggregate. A command
  answers its `Response`, a bare `Result` or nothing; a query may answer a read record that
  several contexts truly share, declared once in `.Contracts` — Tasks' is `TaskView`, which a
  `Response` carries as its `Entry`. The exceptions are Sync's wire shapes (§11) and an MCP wire
  record two tools answer alike; each is listed with its reason in the test of §13.
- **A query projects into its response.** Its handler takes its area's read port, never the
  repository or another query's handler. The port sits beside the repository port, as
  `Tasks/ITaskReads.cs` beside `Tasks/ITaskRepository.cs`, and is implemented in
  `<Area>/Storage/` beside the repository, as `SqliteTaskReads`. Each member selects the columns
  one query answers straight into that query's `Response`, or into a `Row` the use case declares
  where its handler still groups, as `ListDisconnectedSources.Row`, and builds no aggregate. A
  value the aggregate works out as it loads a row, such as the count of done sub-items or a
  trimmed area, is written out in the projection, and a test compares the two on the same rows.
  The port writes no row of the aggregate, begins no transaction of its own and tracks nothing;
  it opens the file as the repository's reads do, so a command that reads after its own write reads that write. Tasks'
  queries are the pattern each later module's read port follows; Plans' `IPlanReads` and Goals'
  `IGoalReads` and `IImpedimentReads` follow it.
- **No façade.** A screen, an MCP tool and another module inject `ICommandHandler<,>` or
  `IQueryHandler<,>`. No service port sits in front of a handler. A screen that needs many
  handlers may take them as one parameter object, such as Work.UI's `TasksDesktopHandlers`,
  which maps nothing and adds no behaviour. An adapter that answers another context's port, such
  as the Calendar's `TasksCalendarTasks`, injects the handlers it calls and maps their
  `Response` into its own port's shape.
- **Three modules keep service ports, by exception.** Dev PCs, Insights and the Factory publish ports
  their handlers send through. The tools pane reads a port's `Changed` event, a derivation caches what
  the providers answered for the scope, and the Factory's sequencer, ship flow and replication read
  its ports too.
- **Repositories publishes `IPullRequests`, by exception** (ADR 0102 §9). `PullRequests` builds its
  handlers itself, unregistered, because it owns the one cache, the kept statuses and the `Changed`
  event every reader redraws on.
- **One registration.** `Add<C>Module` registers every handler under its interface, inside
  the pipeline of §12.
- **A tool only maps.** The nested `Tool` is an `[McpServerToolType]` class whose one
  constructor argument is its own use case's handler. Its one tool method builds the `Command`
  or `Query` from its arguments and returns what the handler answers. The tool's name is its
  `Name` constant. A tool use case is named for the agent operation, such as `TransitionItem`
  for `transition`, so it sits beside the screen's `ChangeTaskStatus` until their responses
  meet; where the screens' use case already holds the operation's name, the tool's takes
  `ForAgent`, as `CreateGoalForAgent` for `create_goal` beside `CreateGoal`. Its handler answers
  the tool's payload and refuses with the `McpException` a session reads. The wire records
  several tools share stay in `<Area>/Mcp/`, with the helpers their handlers share. An old tool
  name still listed is a use case of its own, as `GetRoadmap` beside `GetPlannedWork`.
- **`DevPcsMcpTools` is the one exception in a module.** The six tools of the Dev PCs app's own server are one
  class in `Backlog.Modules.DevPc`'s `Mcp/`. They read the list that app has open, which Backlog's
  hosts do not compose. A person accepted this on 2026-12-23
  ([PR #2852](https://github.com/JSdotNet/Backlog/pull/2852)).

Work's Tasks area is the pattern every later module follows:

```text
Backlog.Modules.Work/Tasks/
├── ChangeTaskStatus.cs        ChangeTaskStatusHandler; its Command and Response in .Contracts (§7)
├── TransitionItem.cs          public static class: Command, Response, Handler, Tool
├── ListTasks.cs               ListTasksHandler(ITaskReads): projects, loads no TaskItem
├── …                          one file per use case
├── ITaskRepository.cs         the write port the command handlers save through
├── ITaskReads.cs              the read port the query handlers project through
├── Domain/                    the aggregate, its rules, no technology
├── Mcp/                       wire records several tools share, their helpers
├── Services/                  ports and helpers no single use case owns
├── Storage/                   SqliteTaskRepository, SqliteTaskReads, DDL
└── Extensions/                Add<C>Module
```

### 7. Contracts hold what callers send

```meta
```

`Backlog.Modules.<C>.Contracts` holds:

- **the commands and queries** other code sends, each with its response. The use case is split
  at the assembly line: `.Contracts` holds `public static class X { Command; Response }` and the
  module holds `XHandler` in the file of the same name. A rule the command's validation needs
  moves with it, so `.Contracts` registers that validation itself. Both differ from inherited
  ADR 0004, which names a published pair `XCommand` and `XResponse` beside a module class `X`,
  and leaves a `[Rule<T>]` to the aggregate: the nested names keep `X` one name on both sides of
  the line and every `X.Command` call site as it was, and `SetPlannedHours` keeps the refusal by
  its rule's own id that its screens read;
- **`I…Spec` interfaces.** A domain behaviour that takes more than one data input takes one
  spec, and the command implements it. The clock, ids and services stay separate parameters.
  Seventeen behaviours keep several data inputs, each with its reason in the test of §13. Most take
  one answer or one row a worker, the importer or a replica read, not a person's command. Five are to
  get a spec: `RemoveProjectionRef` and `RenameRepository` of `TaskItem`, `RenameRepository` of
  `InboxItem`, and the plan's `AddImportedItem` and `ReviseFromImport`;
- **wire records**, such as those of §11.

Two things beside them stay. A rule several callers apply is published as a pure function, as
the entry text parser (ADR 0096) and the pull request verdict (ADR 0102) are. Sync's participant
ports are interfaces in Sync's contracts, because Sync and the owner both need them (§11).

A module publishes no other contract project. Devbook's devbook database reader sits in its
`.Contracts`, under `Database/`, and the pane's extension points, the mode and the tab (§3), in its
`.UI`.

### 8. Storage and adapters sit in their module

```meta
```

Each `.Adapters` project folds into its module. This replaces ADR 0074 §4's rule that a module
sees no technology. A folder rule takes over the project's job: nothing under `Domain/` uses a
SQLite, MCP, HTTP or file-system namespace.

| Adapter | Where it sits |
| --- | --- |
| Repositories, the read ports' implementations, mappings and bootstrap DDL | `<Area>/Storage/` |
| An MCP tool | Its use case's file (§6) |
| A port answered over a technology or another context | A slice folder named for what it does. One at the module's root may be named for its technology, such as Work's `GitHub/`, because its files serve several use cases or areas |
| A replication port's answer | The owner's `Sync/` folder (§11) |

- **The context that declares a port owns the join.** A join over another module's published
  surface lives with the port's owner, never with the supplier, and references that module's
  contracts only. A replication port is the exception: Sync declares it and the owner of the
  data answers it.
- **A module's tables are declared in the module that owns them.** No code touches another
  module's table.
- **The channel composes the MCP tools.** A module publishes its tools as one static
  `McpToolSet`. The channel project `Backlog.Channel.Mcp`, under `src/App/`, references each
  module whose set it lists and holds `BacklogMcpTools`, which lists every set once,
  `BacklogMcpServerRegistration`, `McpToolScopes` and `McpAccessDesk`. The MAUI head and
  `Backlog.Desktop.WebHarness` both reference it, so the desktop listener and the web harness
  cannot list different tools (ADR 0093 §2). The module's registration adds no tool, and
  `Backlog.Infrastructure.Mcp` keeps the host, the transport and the scope checks.
- **An aggregate that raises a domain event needs no signal.** After the commit, one event handler
  raises the notice its readers re-read on, published in `.Contracts`, once per command. The task,
  the plan and the goal have more handlers, one of which hands the change to the sync loop
  ([ADR 0086 §6](0086-local-persistence-sqlite-units-of-work-and-the-change-journal.md#6-domain-events)).

  | Aggregate | Event | Notice |
  | --- | --- | --- |
  | Task | `TaskChanged`, or `TaskStatusChanged` where the status moves | `ITaskChangeNotice` |
  | Plan | `PlanChanged` | `IPlanChangeNotice` |
  | Goal | `GoalChanged` | `IGoalChangeNotice` |
  | Inbox item | `InboxItemChanged` | `IInboxChangeNotice` |
  | Knowledge event, event series | `KnowledgeEventChanged`, `EventSeriesChanged` | `IKnowledgeEventChangeNotice` |
  | Notification | `NotificationUpdated` | `INotificationChangeNotice`, once per notification |

  A pulled task, plan or goal raises no event, so it is never pushed back. A pulled plan or goal
  still raises its notice, so its readers show it. A notice the sync loop resolves from the root
  provider, and the handler that raises it, are never scoped.
- **Any other change signal is raised by its module after the save,** never by a storage adapter, a
  tool or another context's adapter. Work's `ImpedimentChanges` raises `IImpedimentChangeNotice`,
  and the Sessions module's `DeliveryRunWrites` raises `IDeliveryRunChangeSignal` for each run write.
  The impediment keeps its signal rather than an event, and the Inbox's list and group and Events'
  attachment request raise neither, since nothing listens.

Every module follows this but Sync.

### 9. Infrastructure knows technology only

```meta
```

A project under `src/Infrastructure/` is named `Backlog.Infrastructure.<Technology>`, for a
storage engine, a protocol, an external service or a file format. It knows no bounded context:

- **No reference to a module**, and no project, folder or namespace named after one.
- **Only context-free code:** clients, connections and pooling, the bootstrap runner, file-store
  primitives, and readers that return the technology's own model, such as a Claude transcript
  or an RSS item.
- **No module port.** The module answers its own ports (§8).

A technology one context alone uses gets no project. Its code sits in that context until a
second context needs it, as Roslyn does in Devbook.

A workspace store whose contract one context alone reads belongs to that context. One that
answers no module port stays in `Backlog.Infrastructure.FileSystem`, even when its name mentions
a context:

| Store | Why it stays |
| --- | --- |
| `ShowArchivedRepositories` | Answers the kernel's `IShowArchivedRepositories`, which Work's and the Inbox's screens and the shell's navigation store read |
| `WorkingHoursSettingsStore` | Answers the kernel's `IWorkingHoursSettings`, which Work and Insights read |
| `PullRequestDetailCache`, `ActivityListingCache`, `AiCreditUsageCache` | Answer the GitHub clients' own cache contracts, declared in `Backlog.Infrastructure.GitHub` |
| `RepositoryAliasMapping`, `StoredPresence` | Parts of the shared workspace settings file `WorkspaceSettingsStore` keeps |
| `FileMcpGrantStore`, `FileMcpAccessRequestStore`, `McpInstalledGrants` | The MCP channel's grant and access-request files, which no context owns |
| `DeviceIdentityStore`, `AppFeatureSettingsStore` | Answer the host-wide kernel contracts `IDeviceIdentitySource` and `IAppFeatureSettings` |
| `ShellWindowStore`, `ShellNavigationStore` | Keep the desktop shell's own window and navigation state |
| `SyncedFolderDetector` | A file-system fact, which `WorkspaceSettingsStore` and the Brain's folder setup both use |

An `InternalsVisibleTo` that names a module's project is not a reference. The rule allows it when
the technology keeps a member for one door, as `Backlog.Infrastructure.GitHub` does for the
replica half of its settings store.

### 10. A rule belongs to its module

```meta
```

A rule an adapter would decide sits in the module of the context it belongs to: which question
to ask, when an alert is raised or ended, what becomes a task, which tool needs a refresh. The
devbook chapter format, its parser and its write guard are Devbook's language and sit in
`Backlog.Modules.Devbook`.

An exchange rule stays in Sync. Picking one server copy per page is the exchange's own rule, as
`TaskFeedMerge.Wins`, `AnnotationMergeOutcome` and `KnowledgeEventMergeOutcome` are. Whether that
copy beats the local one is the owner's rule, behind its participant port (§11).

### 11. Sync stays apart, and its ports carry the owner's decisions

```meta
```

**Two halves, two projects beside the module.** The client half is `Backlog.Modules.Sync.Adapters`.
The service half is the cloud host, `src/App/Backlog.Sync.Api`, which alone uses its adapters and so
holds them, in `Cosmos/`, `BlobStorage/`, `WebPubSub/` and `NotificationHubs/`.
`Backlog.Modules.Sync` references no `Backlog.Infrastructure.*` project. The halves share the
contracts and nothing else. Folding the client half into `Backlog.Modules.Sync` would put the
service's domain on every device, and the device key stores and sync loops in the cloud host.

**The wire is the exchange's language.** A payload that crosses the wire, with its kind strings,
attachment schemes and byte limits, lives in Sync's contracts, not in an owner's. The phone
reads the envelope there. It also reads Work's and Notifications' contracts, for the goal, task and
notification shapes inside it. Type names may change. The JSON property names, kind
strings and limits stay byte for byte, pinned by a round-trip test over a recorded payload.

**One participant port per owning context,** named `I<Context>Replication`, declared in Sync's
contracts and answered by the owner. Beside `ListChangedSince` and `Offer` it carries one
operation per decision the owner makes, answered with an outcome the exchange can act on:

| Stays in Sync (the exchange) | Behind the port (the owner) |
| --- | --- |
| Transport, watermarks, retries, ordering by server time, idempotency of a processed record, deleting a consumed server record | Whether an inbound record is accepted, refused or already settled, and why |
| Device roster and pairing checks, the audit line for a refused device | Whether the sender may act on this item |
| Picking one server copy per id | Whether that copy beats the local one |
| Uploading bytes and reporting the upload | Which files belong to a push, and recording that they were sent |
| Routing a feed record by its kind string | What a kind means and where it is stored |

| Port | Owner | Exchanges |
| --- | --- | --- |
| `ITaskReplication` | Work | tasks, goals, impediments, iterations, My Day, roadmap |
| `INotificationReplication` | Notifications | notifications |
| `ISessionReplication` | Sessions | sessions, with the replica store and the replicated sources |
| `IEventReplication` | Events | knowledge events, event attachments |
| `INoteReplication` | Inbox | notes, inbox attachments |
| `IGitHubSettingsReplication` | Repositories | the GitHub feed kinds |
| `IAnnotationReplication`, `IDevbookSubjectReplication` | Devbook | remarks, subject states |
| `IFactoryConfigurationReplication` | Factory | factory configurations |

An owner that needs to start an exchange calls a trigger port Sync declares, such as
`ISessionSyncTrigger`. So neither side's adapters reference the other's, and `Sync.Adapters`
references no module but Sync.

### 12. The handler pipeline

```meta
```

One pipeline wraps every handler a module registers, whoever calls it. The exception is
Repositories' eight pull-request handlers, which the
`PullRequests` singleton builds over its one cache ([ADR 0102 §10](0102-the-repository-registry-accounts-credentials-archive-renames-and-pull-requests.md#10-one-set-of-commands-and-one-cache)) and which run unwrapped.
From outer to inner:

| Step | What it does | Query |
| --- | --- | --- |
| Tracing | An activity and a log scope per call, with the rule id on a failure (ADR 0082) | yes |
| Validation | Checks the attributes on the command or query | yes |
| Errors | Turns an unexpected exception into a `Failure` | yes |
| Unit of work | One connection and one transaction ([ADR 0086 §5](0086-local-persistence-sqlite-units-of-work-and-the-change-journal.md#5-one-unit-of-work-per-command)) | no |
| Events | Handles the events the command raised, inside that transaction ([ADR 0086 §6](0086-local-persistence-sqlite-units-of-work-and-the-change-journal.md#6-domain-events)) | no |

One small `Decorate` helper in `Backlog.SharedKernel` does the wiring. There is no mediator and
no scanning library. An expected outcome stays a `Result` (ADR 0079 §3).

`HandlerPipeline` in `Backlog.SharedKernel.Handlers` lists each kind's steps. A module registers
its handlers inside `services.AddHandlers(handlers => …)`, which wraps only those registrations
and keeps each one's lifetime. A step that resolves a service during a call opens a scope of its
own for it, since the scope the handler came from can end before the call does. The steps work over Backlog's own handler interfaces, whose
result is not always a `Result`:

- **Tracing** starts an activity on the `Backlog.SharedKernel.Handlers` source, named after the
  use case, and opens a log scope. A failure adds its error codes to the span and the log; a
  refusal leaves the span's status unset. The request itself is never recorded.
- **Validation** runs `JSdotNet.Validation`'s command validator over a request marked
  `[ValidatableType]` and returns its `Failure` before the handler runs. A request without the
  attribute passes untouched. The module that declares a validatable command calls
  `AddValidation()` from its own registration, or its contracts project's
  `Add<Module>ContractsValidation()` where the command is published, and its handler answers a
  `Result`. A command names its rule through a `RuleAdapter` onto the guard the aggregate enforces,
  so both refuse with one id and one message; the guard of a published command sits in the
  contracts project (§7). A rule that needs loaded state or the clock stays in the aggregate or the
  handler. Validation runs first, so a broken command is refused before the handler could answer
  that what it names is gone. Three kinds of command stay out: one whose handler answers its payload,
  since the refusal has no `Result` to travel in, `SkipKnowledgeEvent`, whose guard needs the loaded
  event, and Sync's device key, whose guard needs the imported key.
- **Errors** turns an unexpected exception into `Error.Unexpected("app.unexpected", …)`, logged
  and without its detail, when the handler answers a `Result`. A cancellation the caller asked
  for, an exception that implements `IExpectedHandlerException`, one a host names with
  `ExpectHandlerException<T>()`, and every exception of a handler that answers something else
  reach the caller as before. `StaleTaskWriteException` (which `StaleWriteRefusal` answers as a
  stale write) and `SyncReplicaException` (which the sync service renders as its problem code) carry
  the interface; the sync service names Kestrel's `BadHttpRequestException`, which its
  attachment endpoint answers as the too-large refusal.
- **Unit of work** begins one `UnitOfWork` per outermost command through the host's
  `IUnitOfWorkFactory` ([ADR 0086 §5](0086-local-persistence-sqlite-units-of-work-and-the-change-journal.md#5-one-unit-of-work-per-command)).
  It commits when the handler answers anything but a `Failure`, and rolls back on a failure or an
  exception, before errors answers that exception. A command sent inside another joins the outer
  unit of work, and its failure is the outer handler's to answer. A host with no factory, such as the sync service, and a command marked
  `[OutsideUnitOfWork(reason)]` begin none.

- **Events** drains, after anything but a `Failure`, the events of every aggregate the command
  tracked, and hands each to its `IDomainEventHandler<T>`s inside the unit of work, or writes a
  `[Durable]` handler's outbox row ([ADR 0086 §6](0086-local-persistence-sqlite-units-of-work-and-the-change-journal.md#6-domain-events)).
  A handler's refusal becomes the command's `Failure`, or a `DomainEventRefusedException` for a
  handler that answers no `Result`, and the unit of work rolls back. A command in no unit of work
  still has its events handled. A command sent inside another leaves its events to the outer
  command's step when it tracks into the outer's unit of work; one that begins its own, under an
  outer command marked `[OutsideUnitOfWork]`, drains its own before that unit of work commits. A
  command in no unit of work has stored each write as it made it, so its events are handed on when it
  fails or throws too, and its own ending reaches the caller; what its event handlers queue with
  `UnitOfWork.AfterCommit` runs once every event is handed on, so a once-per-command notice reads the
  last state. A module registers its event handlers with `services.AddEventHandlers(handlers => …)`.

### 13. The tests that hold the rules

```meta
```

Most are architecture tests in `tests/Backlog.ArchitectureTests`. The `tests` id check is
`tools/devbook/check-metadata.mjs`. The handler registration test and the port guard sit in
`tests/Backlog.HostComposition.UnitTests`: one composes each module's registration, the other reads
the compiled assemblies, and the architecture tests reference no project.

| Rule | Held today by | Added or changed by |
| --- | --- | --- |
| §1: every folder under `src/Modules/` is named by exactly one context's `code` | `Every_module_folder_is_named_by_exactly_one_context` | — |
| §5, §9: infrastructure references no module | `No_infrastructure_project_references_a_module_project` | — |
| §9: nothing in infrastructure is named after a context | `No_infrastructure_project_folder_or_namespace_names_a_context` | — |
| §9: the infrastructure graph has no cycle | `InfrastructureGraphTests` | — |
| §5: a module never references another module | `A_module_never_references_another_module` | — |
| §5, §7: a module publishes one contracts project, `.Contracts`, which never references its own module | `Contracts_never_reference_their_own_module`, `Every_module_publishes_a_contracts_project`, `A_module_publishes_one_contract_project` | `pilot-work-contracts` renamed them and listed Work; each rename step lists its module; `wave3-devbook` added the last, when Devbook's `.Contracts.Database` and `.Contracts.UI` folded |
| §5: a screen asks only published surfaces | `A_module_ui_asks_only_its_own_modules_published_surface`, `A_module_ui_may_take_an_adapter_but_never_another_modules_implementation` | — |
| §5: the shell references no technology, adapters, MCP channel or module implementation project, names none of their namespaces, and is compiled against none of their assemblies, whichever project brings them along | `The_shell_references_no_technology_project`, `The_shell_references_no_module_implementation`, `The_shell_reaches_the_mcp_channel_only_through_contracts`, `No_shell_file_names_a_technology_or_module_implementation_namespace`, `The_shell_compiles_against_no_technology_adapter_channel_or_implementation` in `DesktopUiReferenceRatchetTests` | `desktop-ui-transitive-refs` added the last |
| §5: a screen does no file or process I/O | `ModuleUiIoTests` | — |
| §5: the storybook references only the library, `Backlog.Aspire.ServiceDefaults` and the `.UI` projects whose `Components/` parts it shows, and shows no screen; every component of the library and every such part has a story; a part injects nothing but the script runtime | `The_storybook_harness_hosts_only_the_library_and_module_parts`, `No_story_shows_a_modules_screen`, `Every_component_in_the_library_is_rendered_by_a_story`, `A_module_part_injects_only_the_script_runtime` | `ui-components-context-moves` |
| §5: the shared library references no module and no infrastructure | `The_shared_ui_library_never_references_a_module_or_infrastructure` | — |
| §8, §11: a module that keeps its adapters apart, today only Sync, references no technology | `A_module_references_neither_its_adapters_nor_a_technology`, `A_module_never_references_infrastructure`, `No_module_reaches_infrastructure_through_its_compiled_references`, `An_adapters_project_references_only_its_module_and_published_surfaces` | `Repository.FoldedModules` lists the modules they pass over |
| §8: a folded module has no `.Adapters` project, its adapter folders exist, and it references no `.Adapters` project | `A_folded_module_has_no_adapters_project_and_its_adapter_folders_exist`, `A_module_references_neither_its_adapters_nor_a_technology` | `pilot-fold-work-adapters` |
| §8: in a folded module, no type under a `Domain/` folder uses a SQLite, MCP, HTTP, file-system or adapter-folder namespace, and every file there declares a `Domain` namespace | `Nothing_under_a_folded_modules_Domain_folder_uses_a_technology_namespace`, `Every_file_under_a_folded_modules_Domain_folder_declares_a_Domain_namespace`, `The_domain_scan_finds_technology_where_the_adapters_use_it`, `A_type_is_a_technology_by_its_namespace`; a module in `Repository.FoldedModulesWithoutADomain` (Repositories, Capture, Calendar, Sessions, Brain, Devbook, DevPc, Insights, Factory) is held to having no `Domain/` folder instead, each with its reason | `pilot-fold-work-adapters`; `wave3-repositories-capture` added the modules without a domain; `wave3-events-notifications-calendar` added the Calendar; `wave3-sessions` added Sessions; `wave3-brain` added the Brain; `wave3-devbook` added the Devbook; `wave3-factory-insights-devpc` added Dev PCs, Insights and the Factory |
| §5: no folder is named `DomainModels` | `No_folder_under_src_is_named_DomainModels` | — |
| §8: no adapter type raises a module's change signal, in an `.Adapters` project or a folded module's adapter folder | `No_adapters_type_raises_a_module_signal`, `The_modules_still_raise_their_signals`, `The_scan_reads_a_folded_modules_adapter_folders_and_not_its_raisers` | `pilot-fold-work-adapters` added the folder form |
| §5: every `dotnet` `tests` id in a chapter names a real test, by its namespace now | `tools/devbook/check-metadata.mjs` | `r2-test-namespaces` |
| §6: in each of Work's areas, in the Inbox and in Sync, a handler sits directly in its area's namespace, a use-case class holds at most one handler, every tool is the nested `Tool` of a use case, a tool takes only its own use case's handler and publishes one tool, and a public behaviour of `TaskItem`, `RoadmapPlan`, `Goal`, `Impediment` or `InboxItem`, or of Sync's `PairingCode`, `EnrolmentTicket`, `ConnectorAuthorization` or `ConnectorRefreshToken`, takes at most one data argument besides the clock, ids and services | `UseCaseFileTests` (`Backlog.Modules.Work.UnitTests`), a theory over Tasks, Plans, Goals, the Inbox, Sync, Repositories, Capture, the Calendar, Events, Notifications, Sessions, the Brain, the Devbook, Dev PCs, Insights and the Factory; five `TaskItem` behaviours, the plan's `AddImportedItem`, `ReviseFromImport` and `PlaceByImport`, and seven `InboxItem` behaviours (`SetKind`, `RenameRepository`, `MarkAttachmentDownloaded`, `MarkAttachmentFailed`, `RouteToBacklog`, `ApplyNote`, `ApplyCaptureEdit`) and the knowledge event's `RecordLookup` and `ReplaceNoteLink` are its written exceptions; Sync, whose own cloud host alone sends its use cases, publishes none and holds no tool (`SyncPublishesNoUseCase`); Repositories, whose pull-request use cases every reader reaches through `IPullRequests`, publishes none (`RepositoriesPublishesNoUseCase`); Sessions, whose use cases only an agent sends, publishes none (`SessionsPublishesNoUseCase`); the Calendar's handlers send only the owners' published commands (`The_calendars_handlers_send_only_published_commands`) | `pilot-tasks-use-case-files`, for Tasks; `wave3-work-plans-goals` widened it to Plans and Goals; `wave3-inbox` to the Inbox; `wave3-sync` to Sync; `wave3-repositories-capture` to Repositories and Capture; `wave3-events-notifications-calendar` to the Calendar, Events and Notifications; `wave3-sessions` to Sessions; `wave3-brain` to the Brain; `wave3-devbook` to the Devbook; `wave3-factory-insights-devpc` to Dev PCs, Insights and the Factory |
| §6: a command handler's result type is its own, a bare `Result` or nothing, or a type of `Backlog.Modules.Sync.Contracts`; a use case published in `.Contracts` has its one `XHandler` in the module | `A_command_handlers_result_type_is_declared_in_its_use_case`, `A_published_use_case_has_its_one_handler_in_the_module` in `UseCaseFileTests`; `CreateItem` and `SetItemDevbookReferences`, which answer a wire record a query tool answers too, the eight goal and impediment tools that answer the `GoalPayload` or `ImpedimentPayload` every tool of theirs answers, and eight Inbox handlers that answer a shared read record (`InboxItemDto`, `InboxListDto`, `InboxGroupDto`, `InboxRoutedDto`, `InboxIntakeOutcome`, `InboxItemSummaryPayload`), Sync's `CompleteOwnerSignIn`, `StartConnectorAuthorization` and `DecideConnectorConsent`, which answer the redirect `Uri`, Events' nineteen edits, `StartEventSeries` and `AddKnowledgeEventForAgent`, which answer the `KnowledgeEventDto`, `EventSeriesDto` or `KnowledgeEventPayload` the pane and the tool share, and Notifications' `AcceptNotificationReply` and `AnswerNotification`, which answer the accepted answer, and its seven MCP commands, which answer the payload `tools/list` publishes, and Sessions' thirteen MCP commands that answer, which answer the payload `tools/list` publishes or the one their query or route answers too (`SessionsSharedAnswers`), and the Brain's fourteen writes, which answer the outcome record its store answers and the pane reads, and `capture_note`, which answers the payload `tools/list` publishes (`BrainSharedAnswers`), and the Devbook's seven pane writes that answer, which answer the record its store answers and the panes read, and its five MCP commands, which answer the payload `tools/list` publishes (`DevbookSharedAnswers`), and Dev PCs' twelve writes, which answer the `DevToolActionResult` the tools port answers (`DevPcSharedAnswers`), and the Factory's three sequencer writes, which answer the protocol's JSON, and its eight tab writes, which answer the result its port answers (`FactorySharedAnswers`), are its written exceptions | `pilot-tasks-drop-facades`, for Tasks; `wave3-work-plans-goals` widened it to Plans and Goals; `wave3-inbox` to the Inbox; `wave3-sync` to Sync; `wave3-repositories-capture` to Repositories and Capture; `wave3-events-notifications-calendar` to the Calendar, Events and Notifications; `wave3-sessions` to Sessions; `wave3-brain` to the Brain; `wave3-devbook` to the Devbook; `wave3-factory-insights-devpc` to Dev PCs, Insights and the Factory |
| §6: no query handler depends on a write repository or another query's handler, and each reads through its area's read port, an `I…Reads` in the area | `No_query_handler_depends_on_a_write_repository` in `UseCaseFileTests`; `SqliteTaskReadsTests`, `SqlitePlanReadsTests`, `SqliteGoalReadsTests` and `SqliteImpedimentReadsTests` (`Backlog.Modules.Work.UnitTests`) `InboxReadsTests` (`Backlog.Modules.Inbox.UnitTests`), `KnowledgeEventReaderTests` (`Backlog.Modules.Events.UnitTests`) and `SqliteNotificationRepositoryTests.The_read_port_answers_what_the_aggregate_it_stores_would_read` (`Backlog.Modules.Notifications.UnitTests`) compare each read with the aggregate loaded from the same rows; the Inbox's `Suggest`, `SuggestMany`, `Related` and `ProposeBatch`, Events' `GetKnowledgeEvent`, `ListPendingAddressLookups`, `GeocodeEventAddress` and `ListBrainNoteCandidates`, and Notifications' `ListNeedsYou` and `ListChangeSets` are its written exceptions (`QueriesOverTheAggregate`), and Sync's fifteen queries, Sessions' eight, the Brain's one, the Devbook's seven, Dev PCs' two, Insights' fourteen and the Factory's seven are excepted from the read port alone (`SyncQueriesWithoutAReadPort`, `SessionsQueriesWithoutAReadPort`, `BrainQueriesWithoutAReadPort`, `DevbookQueriesWithoutAReadPort`, `DevPcQueriesWithoutAReadPort`, `InsightsQueriesWithoutAReadPort`, `FactoryQueriesWithoutAReadPort`); `ListRepositoriesTests` (`Backlog.Modules.Repositories.UnitTests`) holds `list_repositories` to the registry's rows | `pilot-tasks-queries-project`, for Tasks; `wave3-work-plans-goals` widened it to Plans and Goals; `wave3-inbox` to the Inbox; `wave3-sync` to Sync; `wave3-repositories-capture` to Repositories; `wave3-events-notifications-calendar` to the Calendar, Events and Notifications; `wave3-sessions` to Sessions; `wave3-brain` to the Brain; `wave3-devbook` to the Devbook; `wave3-factory-insights-devpc` to Dev PCs, Insights and the Factory |
| §6: a Dev PCs, Insights or Factory screen sends the module's use cases and calls no port: the tools pane reads only `IDevToolService.Changed`, no Insights part injects a derivation, and the Factory tab holds none of its ports, only asking whether the host keeps one | `The_dev_pc_screens_send_the_use_cases_rather_than_call_the_port`, `The_insights_screens_send_the_use_cases_rather_than_call_the_derivations`, `The_factory_tab_sends_the_use_cases_rather_than_hold_a_port` | `wave3-factory-insights-devpc` |
| §6, "No façade": no screen or module writes through a port past the use cases, and no port only forwards to its own module's handlers | `PortGuardTests` (`Backlog.HostComposition.UnitTests`). `AcceptedPorts` names each port a decision lets a caller use. `PortBaseline` lists the cases that predate the guard, and that list only shrinks | — |
| §6: every handler resolves, under each handler interface it implements, from its `Add<C>Module` | `ModuleHandlerRegistrationTests` (`Backlog.HostComposition.UnitTests`); Repositories' pull-request handlers are its written exception | — |
| §11: Sync's client half references no module but Sync | `Sync_client_adapters_reference_no_module_but_sync` | — |
| §11: `Backlog.Modules.Sync` references no `Infrastructure.*` project and compiles in none of their files, and Sync is never listed as folded | `The_sync_module_references_no_infrastructure_project`, `A_module_references_neither_its_adapters_nor_a_technology` | `wave3-sync` added the first, which holds Sync by name |
| §12: every handler resolves wrapped in its kind's pipeline, in this order | `ModuleHandlerRegistrationTests` | — |
| §12: the unit-of-work step commits a success, rolls back a failure or an exception, and lets a nested command join | `UnitOfWorkStepTests` (`Backlog.SharedKernel.UnitTests`) | — |
| §12: the events step hands each event on inside the unit of work, queues a durable handler's, and a refusal or a rollback drops them; a nested command in a unit of work of its own hands its own on; a command in no unit of work hands on what it wrote when it fails or throws, and its after-commit work runs once its events are handed on | `EventsStepTests` (`Backlog.SharedKernel.UnitTests`), `OutboxTests` (`Backlog.Infrastructure.Sqlite.UnitTests`) | `wave3-work-plans-goals` added the nested case; `wave3-events-notifications-calendar` the case in no unit of work |
| §12: a validatable request is handled by a handler that answers a `Result` | `Every_validatable_request_is_handled_by_a_handler_that_answers_a_result` | — |
| §12: a module's own registration brings the validation metadata of every validatable request it handles, and a broken command is refused before any port is asked | `ModuleHandlerRegistrationTests` | — |
| §12: every `RuleAdapter<,>` has a `[ProofFact]` that names it and its rule's id | `RuleAdapterProofTests` | — |

The context names these tests use are the folder names under `src/Modules/`, so a new context is
covered with no change. An exception carries a written reason.

## Why

```meta
```

- **A use case is read and changed in one place.** Its input, its answer, its logic and its
  tool sit in one file, and no other use case depends on its shape.
- **A context is changed in one folder.** Its rules, storage, tools and screens all sit under
  `src/Modules/<C>/`.
- **The domain stays clean by a rule a test checks,** which costs less than a project per module.
- **The phone stays small.** It reads Sync's wire records and owners' contracts, never an
  owner's storage.

## Rejected

```meta
```

- **Keep one `.Adapters` project per module.** It held the technology out of the module while
  inherited ADR 0004 asked for that. It now only splits one change over two projects.
- **One `{Module}.Data.{Provider}` project per module and technology.** About thirty projects,
  for no rule a folder test cannot hold.
- **Fold Sync's client adapters too.** §11 says what each host would then carry.
- **One mapper file per area** (proposal R4). A use case builds its own `Response` (§6), so most
  mappers go, and tidying them first would have been work thrown away.
- **Adapter folders by area inside `.Adapters`** (proposal R8). Folding those projects into their
  modules moved the same files into `<Area>/Storage/` and the use-case files (§8).
- **Fold `.UI` into the desktop-only modules** (proposal R17). It was optional. Another module's
  screen, the shell and the storybook reference a `.UI` alone (§5). Folded, each would reference the
  module's implementation too.
- **A handler and a change notice instead of the ports three modules publish, and registered handlers
  for Repositories' pull requests** (§6). Each reader of a cache or a `Changed` event would move for no
  behaviour a person sees.
- **An immutable base for every aggregate** (§12). `Goal` stays the only one; ADR 0079 §10 lets the
  others stay on `AggregateRoot<TId>`.
- **Upstream's `Commands/` and `Queries/` folders, `IReadOnly<T>` and `XCommand` names** (inherited
  ADR 0004). The layout of §6 and §7 is built and tested, and moving again gains no rule.
- **A mediator.** A handler interface and one `Decorate` helper give the same pipeline.
- **Move every module's UI into one project under `src/App/`.** It would undo the module-owned
  surfaces of ADR 0098, and the tests would have to police folders inside one project.
- **An owner's contracts project for the payloads the phone reads.** It puts an exchange format
  in the owner.
- **A replication port that only maps.** Sync would keep deciding replies and closures for the
  owner.
- **One port per feed kind.** Seven Work ports for one owner and one registration.
- **Keep tasks and the roadmap as two modules under one context.** The adapters between them
  were the evidence for the merge.
- **Keep old context names in stored values.** A stored `roadmap` or `progress` token keeps the
  old boundary alive in every database and feed.
- **Keep a Talk note in the Inbox.** It breaks ADR 0100's one-home rule.

## Consequences

```meta
```

- **A module project references technology.** Only the folder test of §13 keeps it out of the
  domain, so that test lands with the first fold.
- **Written exceptions stay beside the rules.** The *Status* table and the tests of §13 name each one.
- **A response is written per use case,** so similar records repeat instead of being shared.
- **Adding a feed kind is an owner change plus a kind string.** Sync's adapters stay blind to
  the owner.
- **A device on an older build keeps sending an old token,** so each compatibility read of §4
  stays until no paired device can carry it.
- **A Talk note's link can break** when `tend-brain` files it, and the person relinks it.

## History

```meta
```

| Date | Change | Why |
| --- | --- | --- |
| 2026-12-27 | §12: a step that resolves a service during a call does so from a scope of its own. | A window's scope ended while its last save still ran, and the save was lost (ADR 0086 §6). Plan `devbook-brain-windows`, entry `save-on-disconnect`. |
| 2026-12-25 | Status: §3's extension point for a tab is built, as `DevbookSuppliedTab`, so its row goes. No decision changes. | `Backlog.Modules.Factory.UI` supplies its page through it (ADR 0094 §23). |
| 2026-12-25 | §3: the Factory supplies its page to the Devbook as a tab, through a second extension point in `Backlog.Modules.Devbook.UI`. Not built. §3 also counts the reference §5 already gives Repositories' card, where it called the Brain's the only one. | The Factory page moves into the Devbook (ADR 0094 §23), and Devbook stays free of its customers. |
| 2026-12-24 | §12: To Brain writes its note before it routes the item, tried three times, and runs in no unit of work. A write that still fails leaves the item unrouted and says why. The harvest writes its Talk notes the same way. `WriteNote` no longer writes after another command's commit and is refused inside one. §13 names the port guard. | A person decided both. A note that failed after the commit left an item routed to a note that did not exist, and only the log said so. |
| 2026-12-23 | A person accepted the seven choices of Proposed, and the section goes: the ports of Dev PCs, Insights and the Factory and Repositories' unregistered handlers (§6), the behaviours without a spec, five of which are to get one (§7), adapter folders named for a technology (§8), and which writes raise no event, which commands are not validatable and `Goal` as the only immutable aggregate (§12). Upstream's folders and names are declined. §3's Machine is accepted with ADR 0103. | The person, on [PR #2806](https://github.com/JSdotNet/Backlog/pull/2806): each is built, and changing it would move code for no behaviour a person sees. |
| 2026-12-23 | Status §5's row on technology that reached the shell through module UIs goes: `Backlog.Desktop.UI` no longer takes transitive references. §13 names the shell's tests. §5, §7 and §13 no longer describe a module with an `.Abstractions` or an `.Adapters` project of its own, which only Sync's client half still is. Inherited ADRs are cited by their new numbers. No decision changes. | Plan `backlog-solution-refactor`, entry `reimport-renumbered-guidelines`: entry `desktop-ui-transitive-refs` cut the flow, and app-defaults renumbered its records. |
| 2026-12-23 | Status follows the landed layout: the rows of landed steps go, the shell's transitive references gain one, and every other row says what settles it. Proposed added: it writes today's state as the candidate choice where no step changes it, and accepts none of it. §6 and Status name `DevPcsMcpTools` as an accepted exception, which a person confirmed on 2026-12-23 (PR #2852). §8: the task raises events, and `ITaskChangeSignal`, `SignalledTaskRepository` and `Suppress()` are gone. Context and §11 name the cloud host `src/App/Backlog.Sync.Api`, which holds its own adapters. §13 gains the storybook's rows. Rejected gains proposals R4, R8 and R17. | Plan `backlog-solution-refactor`, entry `adr-0085-status-current`: its review found the record describing steps that had landed. |
| 2026-12-23 | §5: the pull requests pane belongs to Repositories and sits in `Backlog.Modules.Repositories.UI`. It takes Sessions.Contracts, a new edge of the context map, and reaches Work through `PullRequestsSurfaceWiring`, which the desktop shell fills. Status drops the pane's row. | Plan `backlog-solution-refactor`, entry `pull-requests-pane-home`: every other screen lives in its context's `.UI`. A Work.Contracts reference was left out, since Work references Repositories and the two would form a cycle. |
| 2026-12-23 | §12: commands with a named rule that needs only the command are validatable where their handler answers a `Result`, and the guards published commands share with their aggregate moved to the contracts projects. §13 gains `RuleAdapterProofTests` and the metadata and refusal checks of `ModuleHandlerRegistrationTests`. The Inbox refuses a nameless list or group and a person among the tags with the rule's id, where it had `inbox.list.needs_name`, `inbox.group.needs_name` and `inbox.tag.person_not_a_tag`. | Plan `backlog-solution-refactor`, entry `validate-commands`: the pilot had left one validatable command. |
| 2026-12-23 | §5: a part named for one context, which no other draws, sits in that context's `.UI`, in `Components/`, and `Backlog.UI.Storybook` may reference a module's `.UI` to show those parts. The capture sheet and row move to `Backlog.Modules.Capture.UI`, the notification card and asker badge to `Backlog.Modules.Notifications.UI`. | Plan `backlog-solution-refactor`, entry `ui-components-context-moves`. The library named two contexts only so that the storybook could show their parts; a storybook per module would split the one review surface. |
| 2026-12-23 | Carried from ADR 0073 §7 as amended on `main` (`8586805df`, PR #2787, landed by `2ea88ff9e`). §3: the Machine and the machine list belong to Sessions, as `Machine`, `MachineId` and `IMachineRegistry` in `Backlog.Modules.Sessions.Contracts`; Dev PCs keeps this PC's choices under a `PcFolder` key its host fills. §2 and §8: the Dev PCs app and its harness compose the folded `Backlog.Modules.DevPc`, which references no other Backlog module, and Backlog's registration in Claude's folders is `Backlog.Channel.Mcp`'s, reached through `IBacklogClaudeRegistrar` in the kernel. | Plan `dev-pcs-app`, entry `cut-ties` (ADR 0103): Dev PCs must run without Backlog, and only session records fill the list. ADR 0103 is still proposed, so §3 marks this part proposed. |
| 2026-12-22 | §5: what Repositories' pages reach. Work and the Inbox follow a rename, count open tasks and take a refile through Repositories' own port `IRepositoryFollowers`, which the desktop shell answers with their handlers; Repositories.UI may take Devbook.Contracts and Devbook.UI for the card's devbook part; a `GitHubSettingsState` in Repositories.UI holds the GitHub connection and CLI accounts, passed to its pages by the Settings screen; the pull requests pane stays in the shell. The reference table's `.UI` row allows another module's `.Contracts` or `.UI` only along an allow-listed edge of the context map, as the architecture tests already hold. Status gains the pane's row. | Plan `backlog-solution-refactor`, entry `r18d0-repositories-ui-spec`: `r18d-repositories-ui` was blocked at scope, since a plain move broke the architecture tests and the Settings menu's rule; the person accepted these four decisions on 2026-12-22. |
| 2026-12-22 | §2, §5 and §8: the MCP channel is its own project, `Backlog.Channel.Mcp`, holding `BacklogMcpTools`, `BacklogMcpServerRegistration`, `McpToolScopes` and `McpAccessDesk`, referenced by the MAUI head and the web harness, rather than `Backlog.Desktop.UI`. Repositories gains `Backlog.Modules.Repositories.UI` like every other module, so §5's "Repositories has none" goes. `Backlog.Desktop.UI` is the shell only, referencing no module implementation, `Infrastructure.*` or `.Adapters` project, and its file stores go behind ports decided store by store. §5's reference table gains the channel and the shell. Status gains the rows the `r18b` to `r18e` entries close. | Plan `backlog-solution-refactor`, entry `r18a-adr-0085-amend`: moving the desktop UI's wiring into its composition root (`r18-desktop-ui-composition`) needed a home for the channel and the Repositories pages, since a UI project that references every module is what that step removes; a channel project keeps the composition root to wiring and lets any later host share the one tool list. |
| 2026-12-22 | §6 to §8 carried out for Dev PCs, Insights and the Factory, the last modules: their `.Abstractions` are `.Contracts`, their `.Adapters` projects and tests are folded into the modules and their test projects — Dev PCs' in `Cli/` and `FileSystem/`, Insights' in `GitHub/`, `Claude/` and `FileSystem/`, the Factory's in `FileSystem/`, `Git/`, `GitHub/`, `Sync/`, `Sessions/`, `Work/`, `Gates/`, `Repositories/`, `Notifications/` and `Mcp/`, its ship timer in `Shipping/` — and `Repository.FoldedModules`, `FoldedModulesWithoutADomain` and `ContractsModules` list all three, so every module's contracts project is `.Contracts`. Each read and write a screen sends is a use case published in its Contracts with its `<UseCase>Handler` at the module root: the tools pane's fifteen over `IDevToolService`, the Insights parts' fourteen queries and four refreshes over the derivations, and the Factory tab's twelve over its configurations, autonomy and pauses; the screens send the handlers and the architecture tests hold them to it. The Factory's six sequencer tools are use-case files at its root, `GetConfiguration` to `ListHeldGates`, each `Tool` sending its own handler, one group per tool, and `RaiseAutonomy` and `LowerAutonomy` join the level change no MCP tool may name (ADR 0094 §24). Every command of the three runs in no unit of work. `ISpendBudgetSettings.Changed` retires, since nothing listened; the three hold no aggregate, so no spec is added, and the ports the handlers send through stay as written exceptions (Status). `WorkEntryStatus`, the Factory's status mover, has its tests. The published tool list is byte-identical. §13's rules are theories over all three. Status: the row of a history entry that sat in its table moves here. | Plan `backlog-solution-refactor`, entry `wave3-factory-insights-devpc` (proposals R11, R13, R14, R15, R16 and R25; R22 finds nothing to change). |
| 2026-12-22 | §6 to §8 carried out for the Devbook: `Backlog.Modules.Devbook.Abstractions` is `Backlog.Modules.Devbook.Contracts`, its one contract project — `.Contracts.Database` folds into its `Database/` folder, namespace kept, and `.Contracts.UI`, the pane's extension point, into `Backlog.Modules.Devbook.UI`, so Brain.UI takes Devbook.UI and Devbook.Contracts (proposal R21) — and `Backlog.Modules.Devbook.Adapters` and its tests are folded into the module and its test project, in `Storage/`, `FileSystem/`, `Roslyn/`, `Sync/`, `Mcp/` and `Remarks/`; `Repository.FoldedModules`, `FoldedModulesWithoutADomain` and `ContractsModules` list it, and `A_module_publishes_one_contract_project` holds the one contract project. The `generatedBy` stamp in `devbook.db` is `Backlog.Modules.Devbook` (§4). The twelve MCP tools are use-case files at the module root, `ListContexts` to `ListSyncDirections`, each `Tool` sending its own handler through the pipeline, registered by `AddDevbookUseCases`; `DevbookTools`, `DecisionTools` and `SyncDirectionTools` are gone and what the tools share is in `Mcp/`. The pane writes — the six remark writes, `SetSubjectState`, `ApproveSubject`, `AcceptSubject` and `SetSyncDirection` — are published in its Contracts with their `<UseCase>Handler` in the module, and the Devbook panes and the Brain's Devbook panel send them through `DevbookWrites`. Every Devbook command runs in no unit of work: its stores are JSON files of its own and `devbook.db` a rebuildable index, never `backlog.db`. The chapter editor's save, the Technology rating write, and the import worker's seeding of the stores from committed notes (`ImportIfAbsent`) and its ledger mark are still adapter calls; the architecture test names the worker as the one screen file allowed a store write. A pane sends its writes through `DevbookWrites`, which takes the host's handler where the pane reads the store the host composed and the module's handler over the pane's session store otherwise, a written exception to §6's no-façade rule for the storybook and test hosts that compose no stores. The Devbook holds no aggregate, so no signal retires (the annotation and subject-state `Changed` events still have their panels) and no spec is added; its read tools project into their payloads already. The published tool list is byte-identical. §13's rules are theories over the Devbook too. | Plan `backlog-solution-refactor`, entry `wave3-devbook` (proposals R13, R14, R15, R16 and R21; R11, R22 and R25 find nothing to change). |
| 2026-12-22 | §6 to §8 carried out for the Brain: `Backlog.Modules.Brain.Abstractions` is `Backlog.Modules.Brain.Contracts`, `Backlog.Modules.Brain.Adapters` and its tests are folded into the module and its test project, in `FileSystem/`, `Storage/` and `Mcp/`, and `Repository.FoldedModules`, `FoldedModulesWithoutADomain` and `ContractsModules` list it. The module had no handlers: each write the pane, the Inbox's To Brain and a harvested Talk note make is now a use case published in its Contracts — `WriteNote`, the inbox moves, the shelf's four writes, `AddMeeting`, `AddPerson`, `CreateConventions`, the two pickups, `RepointNoteTasks` and the journal's two — with its `<UseCase>Handler` at the module's root, and `capture_note` and `list_brain_reviews` are the `CaptureNote` and `ListBrainReviews` use-case files, each `Tool` sending its own handler through the pipeline, registered by `AddBrainUseCases`; the screens send the handlers. Every Brain command runs in no unit of work, since a note is a file: sent alone it writes at once and answers as before; `WriteNote` sent from inside another command's unit of work — To Brain, the Talk-note harvest — plans the note now — refusing then what it can see, the folder it cannot make among them — and writes it once that commits, in order and tried again (`UnitOfWork.AfterCommitAsync`), a name taken since moving it to the next free one and a write that still fails being logged, and the other writes, whose answer is read, refuse there. The stores keep their write methods as the ports the handlers write through, written exceptions to "no façade"; the settings-like writes stay ports. The Brain holds no aggregate, so no signal retires (the folder and journal `Changed` events still have their screens) and no spec is added. The published tool list is byte-identical. §13's rules are theories over the Brain too. | Plan `backlog-solution-refactor`, entry `wave3-brain` (proposals R13, R14, R15, R16 and R25; R11 and R22 find nothing to change). |
| 2026-12-22 | §6 to §8 carried out for Sessions: `Backlog.Modules.Sessions.Abstractions` is `Backlog.Modules.Sessions.Contracts`, `Backlog.Modules.Sessions.Adapters` and its tests are folded into the module and its test project, in `Transcripts/`, `DeliveryRuns/`, `Subjects/`, `Storage/`, `FileSystem/`, `GitHub/`, `Sync/` and `Mcp/`, and `Repository.FoldedModules`, `FoldedModulesWithoutADomain` and `ContractsModules` list it. The module had no handlers: each of its 24 MCP tools is now one use-case file at its root, sixteen commands and eight queries, each `Tool` sending its own handler through the pipeline, registered by `AddSessionsModule`. Every command stays in no unit of work, since each port it writes through commits its own write. No use case is published: the callers beside the tools reach Sessions through the ports its Contracts keep — `IDeliverySurfaceLifecycle`, the `delivery.surface.lifecycle@1` capability; `IQuestionRelay`, which holds a session's waits in memory; `ISessionRequestStore`, which Work queues, moves, cancels and links requests through; and the session and question read ports Work and Insights read — written exceptions to "no façade". Sessions holds no aggregate, so no signal retires (`IDeliveryRunChangeSignal` still has its screens) and no spec is added; its queries project the records of the Contracts ports the pane reads too, written exceptions to the read port. The published tool list is byte-identical. §13's rules are theories over Sessions too. | Plan `backlog-solution-refactor`, entry `wave3-sessions` (proposals R13, R14, R15, R16 and R25; R11 and R22 find nothing to change). |
| 2026-12-22 | §6 to §8 carried out for Events, Notifications and the Calendar: their `.Abstractions` are `.Contracts`, their `.Adapters` projects and tests are folded into the modules and their test projects, and `Repository.FoldedModules` and `ContractsModules` list all three; the Calendar, which owns no data, is in `FoldedModulesWithoutADomain`. Each use case is one file. `IKnowledgeEvents`, `IKnowledgeEventReader`, `IEventAttachmentRequests` and the pane's façade are deleted: Events' 28 pane use cases, `SpotKnowledgeEvent` and `ListDecidedEvents` keep their `Command` or `Query` and `Response` in `Events.Contracts`, and `add_knowledge_event` is `AddKnowledgeEventForAgent` with its `Tool`. `INotifications`, `INotificationCentre` and `INotificationStatuses` are deleted: thirteen use cases are published in `Notifications.Contracts`, each write committed under `NotificationWriteGate`, and the nine tools are use-case files. The Calendar's `ICalendarTasks`, `ICalendarPlans` and `ICalendarEvents` split into read ports and change ports in the module, and its three writes are published commands. Queries read through `IKnowledgeEventReads`, `IEventSeriesReads`, `INotificationReads` and the Calendar's read ports. The events' and notifications' change signals retire: the aggregates raise `KnowledgeEventChanged`, `EventSeriesChanged` and `NotificationUpdated`, whose handlers raise the published notices once per command after the commit. §12: a command in no unit of work hands on its events when it fails or throws. Specs `IEventDatesSpec`, `IStartEventSeriesSpec` and `ISubjectCloseSpec`. The published tool list is byte-identical. §13's rules are theories over all three. | Plan `backlog-solution-refactor`, entry `wave3-events-notifications-calendar` (proposals R11, R13, R14, R15, R16, R22 and R25). |
| 2026-12-21 | §6 to §8 carried out for Repositories and Capture: both `.Abstractions` are `.Contracts`, both `.Adapters` projects and their tests are folded into the modules and their test projects, and `Repository.FoldedModules` and `ContractsModules` list both. Repositories' eight `Features/` slices are one file each at its root, built by the one `PullRequests` over its cache as before (ADR 0102 §10), its queries through `IPullRequestReads`; `RepositoryTools` is the `ListRepositories` use case over `IRepositoryReads`. Capture's `ICaptureRunner` façade is deleted: `RunCapture` keeps its `Command` and `Response` in `Capture.Contracts` and `RunCaptureHandler` sits in the module, registered in the pipeline, opening the run's change set as the runner did. Neither module holds an aggregate, so no signal retires and no spec is added; `IPullRequests` stays Repositories' published port, a written exception. The published tool list is byte-identical. §13's rules are theories over both. | Plan `backlog-solution-refactor`, entry `wave3-repositories-capture` (proposals R13, R14, R15, R16 and R25; R11 and R22 find nothing to change). |
| 2026-12-21 | §6 and §7 carried out for Sync, without the fold of §8 (§11): `Backlog.Modules.Sync.Abstractions` is `Backlog.Modules.Sync.Contracts`, its wire records unchanged, and `Repository.ContractsModules` lists Sync. Each of the module's 43 `Features/` slices is one file at its root holding its `Command` or `Query` and `Handler`, with a `Response` where the answer was the module's own; the helpers several use cases share are in `Services/`. No use case is published, since the cloud host alone sends them. Sync's queries read its stores as written exceptions to the read port, its aggregates take one data input or none, and it raises no change signal. `The_sync_module_references_no_infrastructure_project` holds the module off technology. The published tool list is byte-identical. | Plan `backlog-solution-refactor`, entry `wave3-sync` (proposals R14, R15, R16, R22 and R25; R13 does not apply to Sync). |
| 2026-12-21 | §6 to §8 carried out for the Inbox: `Backlog.Modules.Inbox.Abstractions` is `Backlog.Modules.Inbox.Contracts`, `Backlog.Modules.Inbox.Adapters` and its tests are folded into the module and its test project, and `Repository.FoldedModules` and `ContractsModules` list the Inbox. Each use case is one file at the module's root; the 35 other code sends keep their `Command` or `Query` and `Response` in `Inbox.Contracts`. `IInboxItems` and its façade are deleted, and the pane takes its handlers. `InboxTools` dissolves into `ListInboxItems`, `ReadInboxItem`, `ArchiveInboxItem` and `CaptureToInbox`. Queries read through `IInboxReads`. `IInboxChangeSignal` and `IInboxOutsideWrites` are retired: the item raises `InboxItemChanged`, whose handler raises the published `IInboxChangeNotice` after the commit. `EditNote` takes `IEditNoteSpec`. The published tool list is byte-identical. §13's rules are theories over the Inbox too. | Plan `backlog-solution-refactor`, entry `wave3-inbox` (proposals R11, R13, R14, R15, R16, R22 and R25). |
| 2026-12-21 | §6 to §8 carried out for Work's Plans and Goals: each use case is one file in its area, its tool nested in it; `IRoadmapPlanning`, `IGoals`, `IImpediments` and `IStandUp` are deleted, and the use cases other code sends keep their `Command` or `Query` and `Response` in `Work.Contracts`; each query reads through `IPlanReads`, `IGoalReads` or `IImpedimentReads`, and loads no aggregate. The plan raises `PlanChanged`, which replaces its change signal; its handlers and the goal's raise the published `IPlanChangeNotice` and `IGoalChangeNotice` and push to sync after the commit. §12: a nested command in a unit of work of its own drains its own events. The published tool list is byte-identical. §13's Work rules are theories over the three areas. | Plan `backlog-solution-refactor`, entry `wave3-work-plans-goals` (proposals R11, R14, R15, R16, R22 and R25). |
| 2026-12-21 | §6 piloted on Tasks: a query projects into its response. `ITaskReads` sits beside `ITaskRepository` and `SqliteTaskReads` beside the repository in `Tasks/Storage/`; the eleven Tasks query handlers take it and load no `TaskItem`, and the composing ones read it rather than another query's handler. `ListDisconnectedSources` and `ListDeletedLinkedSources` read a `Row` of their own. Each read answers what the aggregate answered, and `SqliteTaskReadsTests` holds it on the same rows. `Tasks/Features/README.md` is deleted. The published tool list is byte-identical. §13 gains the read-port rule. This is the read side every later module takes. | Plan `backlog-solution-refactor`, entry `pilot-tasks-queries-project` (proposals R25 and R7). |
| 2026-12-21 | §6 and §7 piloted on Tasks, with no façade and no shared DTO: `ITaskItems`, `TaskItems`, `SavedTaskDto`, `ImportPlanResultDto` and `TaskItemMapper` are deleted, and Work.UI's `SelfAttributedTaskItems` with them. The nineteen use cases other code sends keep their `Command` or `Query` and `Response` in `Work.Contracts` and their `XHandler` in the module; screens, tools and other modules inject the handlers. `TaskItemDto` is `TaskView`, the one read record several contexts share. Linked-task sync, delete and restore answer a nested `Response`. The published tool list is byte-identical. §13 gains the result-type and published-handler rules. This is the shape every later module takes. | Plan `backlog-solution-refactor`, entry `pilot-tasks-drop-facades` (proposals R15 and R16). |
| 2026-12-21 | §6 piloted on Tasks: each use case is one `public static class` in `Tasks/`, its `Features/` slice folders gone but for the README `pilot-tasks-queries-project` deletes, with `Command` or `Query` and `Handler` nested and their helpers in `Tasks/Services/`. `TrackerTools`, `WorkTools` and `EntrySessionTools` dissolve into thirteen agent-operation use cases, each a `Command` or `Query`, a `Response` where one tool alone answers it, a `Handler` and the `Tool` that only maps; the published tool list is byte-identical. §6 gains the rule for a tool and the folder pattern later modules follow; §13 gains `UseCaseFileTests`. | Plan `backlog-solution-refactor`, entry `pilot-tasks-use-case-files` (proposals R14 and R22). |
| 2026-12-21 | §7 piloted on Work: `Backlog.Modules.Work.Abstractions` is renamed `Backlog.Modules.Work.Contracts`, its project, folder and namespaces, with no type changed. `Repository.ContractsModules` lists the modules renamed, and the rules of §13 read `.Contracts` and the `.Abstractions` not yet renamed alike. Every later module's rename follows it. | Plan `backlog-solution-refactor`, entry `pilot-work-contracts` (proposal R15, the rename). |
| 2026-12-21 | §8 piloted on Work: `Backlog.Modules.Work.Adapters` and its tests folded into `Backlog.Modules.Work` and `Backlog.Modules.Work.UnitTests`. Storage sits in `Tasks/Storage/`, `Plans/Storage/` and `Goals/Storage/`, with the module's table registration in `Storage/`; tools in `<Area>/Mcp/`; the answer to `ITaskReplication` in `Sync/`. `Repository.FoldedModules` lists each folded module and its adapter folders, and the project rules of §13 skip a listed module while folder rules hold it. Status gains a row for what Work still differs in. | Plan `backlog-solution-refactor`, entry `pilot-fold-work-adapters` (proposal R13). |
| 2026-12-21 | Status: a §12 row for the goal's handlers, which save the new version of an immutable `Goal` over the version they loaded. | Plan `backlog-solution-refactor`, entry `r12-immutable-goal` (proposal R12). |
| 2026-12-21 | §12: the events step is built, inside the unit of work, with `AddEventHandlers` and the outbox of ADR 0086 §6. The goal is its pilot. §13 gains `EventsStepTests` and `OutboxTests`. | Plan `backlog-solution-refactor`, entry `r11-domain-events` (proposal R11). |
| 2026-12-21 | §12: the unit-of-work step is built. It runs each outermost command in one `SqliteUnitOfWork` and commits it unless the handler fails. Seven commands that call out or write files between their writes, or keep a write their failure answers, are marked `[OutsideUnitOfWork]`. §13 gains `UnitOfWorkStepTests`. | Plan `backlog-solution-refactor`, entry `r26-unit-of-work` (proposal R26). |
| 2026-12-21 | §12 built: `HandlerPipeline` and its `Decorate` helper wrap every handler that Capture, Inbox, Sync and Work's three areas register in tracing, validation and errors. `SetPlannedHoursCommand` is the first validatable command, and `ModuleHandlerRegistrationTests` checks each handler's pipeline (§13). | Plan `backlog-solution-refactor`, entry `r23-handler-pipeline` (proposals R23 and R24). |
| 2026-12-21 | §1: Factory is a supporting context with its own `domain/` chapters, and every folder under `src/Modules/` is named by exactly one context's `code`: Brain, Calendar, Capture, Dev PCs, Insights, Repositories and Sessions gained theirs, and Devbook's names its whole module. §13 gains the test that holds it. | Plan `backlog-solution-refactor`, entry `r9-contexts-name-modules` (proposal R9). |
| 2026-12-21 | §8: a change signal is raised by its module after the save, never by an adapter. `RootedSqliteTaskRepository`, `InboxTools`, the Brain's journal and Talk notes and `LocalDeliverySurfaceLifecycle` raise nothing now; Work's `SignalledTaskRepository`, the Inbox's `InboxOutsideWrites` and the Sessions module's `DeliveryRunWrites` do. §13 gains the test that holds it. | Plan `backlog-solution-refactor`, entry `r6-signals-in-module` (proposal R6). |
| 2026-12-20 | §7 piloted: `IChangeTaskStatusSpec` in Work's `.Abstractions`, implemented by `ChangeTaskStatusCommand` of the new `Tasks/Features/ChangeStatus` slice, whose handler calls `task.ChangeStatus(command, today)`. `ITaskItems.ChangeStatusAsync` reaches it, and the MCP `transition` tool uses it (ADR 0093 §5). `TaskItem.SetStatus` is renamed `OverrideStatus`, the person's free edit. | Plan step `r5-status-through-aggregate`. |
| 2026-12-20 | §6 carried out for registration: Goals registers every handler under each interface it implements and its façades take the interfaces; Plans' alias move, which the plan's alias store built itself, is registered too. `ModuleHandlerRegistrationTests` resolves every handler from its module's `Add*Module()` (§13), with Repositories' pull-request handlers as its exception. | Plan step `r3-handler-registration`. |
| 2026-12-20 | §5: a test's namespace is its project's name, then its folder. Work's Tasks and Plans tests moved to `Backlog.Modules.Work.UnitTests.Tasks` and `….Plans`, and `check-metadata.mjs` resolves every `tests` id (§13). | Plan step `r2-test-namespaces`; Goals already read so. |
| 2026-12-20 | §5 carried out: the seven `DomainModels/` folders are named `Domain/`, their namespaces end in `.Domain` and `.Domain.Rules`, and `No_folder_under_src_is_named_DomainModels` holds the name. | Plan step `r1-domain-folders`. |
| 2026-12-20 | §4: an alias a renamed MCP tool keeps may be left out of the tool list. The MCP tools `list_knowledge_contexts`, `list_knowledge_chapters` and `read_knowledge_chapter` are renamed `devbook_list_contexts`, `devbook_list_chapters` and `devbook_read_chapter`, and the `backlog-tools` and `backlog-herdr` plugins switched. Each old name still answers, under the same scope and grants, but `tools/list` leaves it out, unlike `get_roadmap`. Carried from main, where it amended ADR 0073 §10. | The tools serve the devbook, and their siblings already say so. An old name in the list would offer an agent the same tool twice. |
| 2026-12-20 | One record for the solution structure, merging ADRs 0067, 0073, 0074 and 0078. New: `Domain/` folders, one file per use case, `.Contracts`, no façades, a response per use case, the handler pipeline, and `.Adapters` folded into each module but Sync, which replaces 0074 §4. | Plan `backlog-solution-refactor`, after the inherited ADRs were imported again on 2026-12-20. |
| 2026-12-03 | One participant port per owning context carries the owner's decisions, and the wire payloads live in Sync's contracts (was ADR 0078). Copy-ordering rules stay in Sync. | Sync still called five owners' services directly. |
| 2026-12-03 | Goals merged into Work, reversing ADR 0073 §4 ([ADR 0097](0097-goals-and-impediments-replace-sprints.md)). | A goal is drawn and planned beside the work it holds. |
| 2026-12-02 | Infrastructure by technology accepted: every exception list in `InfrastructureKnowsNoContextTests` is empty (was ADR 0074). §9's table of workspace stores was recorded. | The last move of plan `infra-by-technology`. |
| 2026-12-02 | The task feed writes the plan under `work-plan`; desktop and phone still read `roadmap-plan`. | Every paired device runs a build that reads `work-plan`. |
| 2026-11-27 | Infrastructure named by technology and one `.Adapters` project per context proposed (was ADR 0074). | Infrastructure should not know the boundary. |
| 2026-11-26 | Eighteen contexts redrawn to thirteen: Work, Insights, Repositories and Goals; Technology Stack dissolved (was ADR 0073). Stored names renamed with a compatibility read: the table `roadmap_plan` to `work_plan`, the scopes `tasks:*` to `work:*`, the codes `progress.*` to `goals.*`, the tool `get_roadmap` to `get_planned_work`. | The boundary review of plan `boundary-redesign`. |
| 2026-11-25 | Module-owned UI libraries composed by the apps under `src/App/` (was ADR 0067). | The difference from inherited ADR 0010 (then 0009) had no local decision. |
