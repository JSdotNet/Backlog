# Backlog

[![Release All](https://github.com/JSdotNet/Backlog/actions/workflows/release-all.yml/badge.svg)](https://github.com/JSdotNet/Backlog/actions/workflows/release-all.yml)
[Latest release](https://github.com/JSdotNet/Backlog/releases/latest)

A personal work management system built for AI-driven development. Capture work items, prompts, and knowledge across projects, organize them through an inbox-first workflow, and access them where the work happens: desktop, IDE, and phone.

## Current state

Backlog is a local-first, AI-first work management product: desktop, mobile, and IDE
channels plus a thin cloud sync service. It runs fully standalone on a single desktop and
optionally connects to that sync service for multi-device sync.

The desktop app is released as a signed MSIX and the Android app as a signed APK — see
[Installing the desktop app](#installing-the-desktop-app) and
[Installing the Android app](#installing-the-android-app). Each of the thirteen bounded
contexts below has a module under `src/Modules/`, and so does the Calendar composition.
The [project table](#solution-structure) lists every project on `main`.

## Why

AI-driven development generates a different kind of work artifact: prompts, sessions, decisions, and context that traditional task trackers weren't designed for. Without a structured system, these slip through chat history, scattered notes, and one-off files. This project treats AI work artifacts as first-class items — versioned, searchable, linked to projects and work items, and available wherever you work.

## What it does

### Capture

Get ideas and work items in quickly from any context — mobile speech shortcuts, web clipper, email, IDE, or manual entry. The goal is zero friction between thought and storage.

### Inbox and triage

All captured items land in a shared inbox. Triage classifies, enriches, and routes each item to the right destination: active backlog, project knowledge, or archive. Nothing is lost; everything is intentional.

### Work: tasks and the plan

Refine and prioritize tasks linked to projects and GitHub repositories, and sequence the forward plan across them against your capacity. Items can carry AI context — the prompt that created them, the session they belong to, decisions made along the way.

### Prompt library

Prompts are stored, versioned, and linked to the project and work item they belong to. One-click copy delivers a prompt directly to your active tooling. Usage is tracked so high-value prompts surface again when they are relevant.

### Devbook

Project knowledge, cross-project notes, and reference material are organized in a PARA-aligned structure. AI sessions and decisions are stored alongside the work they informed.

### Goals and insights

Goals keep what your work is attached to and the impediments holding it back, read over an iteration as a stand-up. Insights turns what you and your agents did — the work, the sessions, the pull requests and the spend — into personal insight on the dashboard, and owns no work of its own.

### Repositories, machines and sessions

The system also tracks repository health, pull requests and each repository's named environments, development machine compliance, and what the AI coding agents did on each machine, so planning and execution stay connected to operational reality. A repository's technologies and their ratings live in its devbook `tech/` folder.

## Domains and channels

Bounded contexts ([local ADR 0073](.devbook/arc42/adr/0073-the-bounded-contexts-are-redrawn.md), [local ADR 0075](.devbook/arc42/adr/0075-goals-merge-into-work-and-the-roadmap-draws-them.md)):
- Core: Capture, Inbox, Work, Devbook, Brain
- Supporting: Sessions, Insights, Repositories, Dev PC Management, Events
- Generic: Sync, Notifications

Compositions, which read the contexts and own no state:
- Desktop shell
- Calendar

Access channels:
- Desktop client
- IDE extensions (VS Code, Visual Studio)
- Phone app
- MCP server — where agents enter; each tool group passes a call to one context

See the bounded contexts in the C4 workspace, [`.devbook/arc42/workspace.dsl`](.devbook/arc42/workspace.dsl), with their published languages
and strategic rules in [chapter 8](.devbook/arc42/08-crosscutting-concepts.md#published-languages), for functional boundaries and
[`.devbook/arc42/`](.devbook/arc42/) for technical design.

## Solution structure

`src/` holds shipping code only. It is laid out as a modular monolith:
`src/Core/` for the shared kernel and the shared UI component library,
`src/Modules/<Context>/` for one vertically sliced module per bounded context,
`src/Infrastructure/` for cross-cutting adapters that no single module owns,
`src/App/` for the channel front ends, `src/Aspire/` for orchestration, and
`src/Libraries/` for self-contained libraries that incubate here before they move
to their own repository, each with its own solution, build props and tests.

A module folder is named after what the module owns, and its projects carry that
name — so the sync service is `src/Modules/Sync/Backlog.Modules.Sync.Api`, not a
folder named after where it happens to be deployed. A module that is exposed over
HTTP owns its own `.Api` project, which is a host: nothing else in the solution
references it. A module with a desktop face owns a `.UI` project beside its other
projects — `src/Modules/Inbox/Backlog.Modules.Inbox.UI` and its siblings — so a
context's screens ship with the context instead of inside the shell.

`Sync` is the Sync bounded context in
[`.devbook/arc42/workspace.dsl`](.devbook/arc42/workspace.dsl), described in
[`.devbook/domain/sync/context.md`](.devbook/domain/sync/context.md). It owns the devices,
their pairing and the owner-scoped replicas, and carries between devices the documents
other contexts sync: tasks, session records, devbook annotations, and Inbox captures with
their attachments. It never reads what those documents say; their meaning stays with
the context that wrote them.

Development-time hosts live under `src/Harness/` so runnable project hosts stay below
`src/`, and automated test projects live in `tests/`.

| Project | Channel / role |
|---|---|
| `src/Aspire/Backlog.Aspire.AppHost` | .NET Aspire app model that composes all channels |
| `src/Aspire/Backlog.Aspire.ServiceDefaults` | Shared OpenTelemetry, resilience, and service discovery defaults |
| `src/Core/Backlog.SharedKernel` | Shared kernel — the small set of types every module may depend on; it passes `JSdotNet.Results`' `Result`, `Result<T>` and `Error` on to every module, through `JSdotNet.Domain` |
| `src/Libraries/JSdotNet.Domain/src/JSdotNet.Results` | `JSdotNet.Results` (local ADR 0079) — `Result`, `Result<T>`, `Ok`, `Failure` and `Error`, with no dependency; `JSdotNet.Domain` builds on it |
| `src/Libraries/JSdotNet.Domain/src/JSdotNet.Results.Analyzers` | The Roslyn rules the `JSdotNet.Results` package carries: `JSRES001` a cast of a result's `Value` and `JSRES002` a `switch` statement over a result (both errors); on in every project that takes the `JSdotNet.Results` using |
| `src/Libraries/JSdotNet.Domain/src/JSdotNet.Domain` | `JSdotNet.Domain` (local ADR 0079) — the entity and aggregate root bases, and the named `Guard<T>` and `Effect` rules; self-contained, meant to move to app-defaults |
| `src/Libraries/JSdotNet.Domain/src/JSdotNet.Domain.Generators` | The source generator `JSdotNet.Domain` ships — writes a `RuleCatalog` (id, declaring type, member) into every assembly that declares rules |
| `src/Libraries/JSdotNet.Domain/src/JSdotNet.Domain.Testing` | The knockout proof kit (local ADR 0079 §4) — `[ProofFact]` runs a test with its rule on and knocked out and reports a verdict; `RuleCoverageGate` fails a rule without a proof |
| `src/Libraries/JSdotNet.Domain/src/JSdotNet.Validation` | The validation bridge (local ADR 0079) — `[Rule<TAdapter>]`, `RuleValidationAttribute` and `AsyncRuleValidationAttribute` surface a guard on a form through `Microsoft.Extensions.Validation`, keyed by the rule id; `error.ToValidationResult` and `result.ToValidationProblem` map a rule's `Error` |
| `src/Libraries/JSdotNet.Domain/src/JSdotNet.Validation.Blazor` | `ValidationMessageStore.Add(EditContext, Error)` — a save's rule `Error` as the message of the form field whose `[Rule]` names it |
| `src/Libraries/JSdotNet.Domain/src/JSdotNet.Domain.Analyzers` | The Roslyn rules the `JSdotNet.Domain` package carries: `JSDOM001` rule ids (error), `JSDOM002` void state changes and `JSDOM003` non-argument throws in entities (warnings by default, errors under `src/` through `.editorconfig`); on in every project that takes the `JSdotNet.Results` using |
| `src/Libraries/JSdotNet.Domain/tests/JSdotNet.Domain.Analyzers.UnitTests` | Unit tests for the `JSdotNet.Domain` analyzers, over sources compiled in memory |
| `src/Libraries/JSdotNet.Domain/tests/JSdotNet.Results.UnitTests` | Unit tests for `JSdotNet.Results` — results, failures and errors |
| `src/Libraries/JSdotNet.Domain/tests/JSdotNet.Results.Analyzers.UnitTests` | Unit tests for the `JSRES` rules |
| `src/Libraries/JSdotNet.Domain/tests/JSdotNet.Domain.UnitTests` | Unit tests for `JSdotNet.Domain` — entities, aggregate roots and rules |
| `src/Libraries/JSdotNet.Domain/tests/JSdotNet.Domain.Generators.UnitTests` | Unit tests for the `RuleCatalog` generator — what it lists and what it reports |
| `src/Libraries/JSdotNet.Domain/tests/JSdotNet.Domain.Testing.UnitTests` | Proves the proof kit on a sample aggregate — one test per verdict, the knockout and the coverage gate |
| `src/Libraries/JSdotNet.Domain/tests/JSdotNet.Validation.UnitTests` | Unit tests for the validation bridge on a sample form — the attributes through an `EditContext`, the error mappings, and a boundary `[ProofFact]` |
| `src/Libraries/JSdotNet.Domain/tests/JSdotNet.Domain.ArchitectureTests` | Keeps the `JSdotNet.Domain` folder movable — no `Backlog.*` project, undeclared package or path outside the folder |
| `src/Core/Backlog.UI.Components` | Shared Razor control library — no domain in it, rendered on its own in the storybook |
| `src/Modules/Inbox/Backlog.Modules.Inbox` | Inbox module — the Inbox Item, List and Group aggregates, the `IInboxItemRepository` and `IInboxOrganizerRepository` ports, and vertical-slice features (intake, capture, triage, route to backlog, organiser) |
| `src/Modules/Inbox/Backlog.Modules.Inbox.Abstractions` | The Inbox module's published surface — DTOs, `IInboxItems`, and the `IInboxIntake`, `IInboxCaptureOutbox`, `IInboxBacklogTarget` and `IInboxRecordingTranscriber` ports |
| `src/Modules/Inbox/Backlog.Modules.Inbox.Adapters` | The Inbox's adapters (local ADR 0074) — the SQLite store behind `IInboxItemRepository` and `IInboxOrganizerRepository` (its `inbox_*` tables in `backlog.db`, and how the change journal restores an item); the routing rules file under `FileSystem/` (`InboxRoutingRulesStore`) |
| `src/Modules/Inbox/Backlog.Modules.Inbox.UI` | Inbox's desktop face — the pane, its side menu of lists and groups, and the per-kind detail view |
| `src/Modules/Capture/Backlog.Modules.Capture` | Capture module — the capture run over the monitored sources, the `ICaptureSourceAdapter` and `ICaptureDelivery` ports, and the deterministic capture ids that keep a rerun from capturing twice |
| `src/Modules/Capture/Backlog.Modules.Capture.Abstractions` | The Capture module's published surface — the source settings, the run result and run log DTOs, `ICaptureRunner`, `ICaptureRunLog` and `ICaptureSourceSettings` |
| `src/Modules/Capture/Backlog.Modules.Capture.Adapters` | Capture's adapters (local ADR 0074 §2) — the YouTube channel, website, event page and import-file sources behind `ICaptureSourceAdapter` over `Backlog.Infrastructure.Web`, the named client's resilience pipeline, the delivery into the Inbox over `IInboxIntake`, and the Events-flag source availability; the capture-sources settings, run log and target ledger files under `FileSystem/` |
| `src/Modules/Capture/Backlog.Modules.Capture.UI` | Capture's desktop face — the sources panel behind the Inbox's Capture button |
| `src/Modules/Devbook/Backlog.Modules.Devbook` | Devbook's language and rules — the chapter format, its parser and write guard, the sync reading, and when a remark raises an alert and when it ends ([ADR 0074](.devbook/arc42/adr/0074-infrastructure-is-organised-by-technology-never-by-context.md) §3) |
| `src/Modules/Devbook/Backlog.Modules.Devbook.Abstractions` | Devbook's published surface — `IDevbookFolderSource`, the configured-folder format, and the location a folder resolves to |
| `src/Modules/Devbook/Backlog.Modules.Devbook.Adapters` | Devbook's adapters, a folder per technology — `Sqlite/`: the generated devbook database, built by the app one per repository path into its own storage, whose every read degrades to the Markdown ([ADR 0004](.devbook/arc42/adr/0004-knowledge-index-is-a-generated-local-database.md), [ADR 0015](.devbook/arc42/adr/0015-devbook-database-lives-in-app-storage-and-the-app-builds-it.md)); `Roslyn/`: the C4 Code level's reader; `FileSystem/`: chapter readers and writers, instruction sources, fingerprints and scenarios, the folder source, branch snapshot cache and the remarks, subject-state, import-ledger, sync-direction and view-preference stores; `Remarks/`: the remark join to Notifications |
| `src/Modules/Devbook/Backlog.Modules.Devbook.Contracts.Database` | What Devbook publishes of the generated devbook database to another context — the read-only `DevbookDatabase` and its rows, the schema, the location registry, and `IDevbookDatabaseRefresher`, the watch and rebuild the Brain asks |
| `src/Modules/Devbook/Backlog.Modules.Devbook.Contracts.UI` | What the Devbook pane publishes to a mode from another context — the mode extension point, the atlas and Lobes, the scope, and the chapter content, editor and parser |
| `src/Modules/Devbook/Backlog.Modules.Devbook.UI` | Devbook's desktop face — the Devbook menu and the arc42, domain, design, technology, and instruction panels |
| `src/Modules/Brain/Backlog.Modules.Brain` | The Brain's rules (local ADR 0074 §3) — the pickup that makes a note into a task or a plan and links it back, and the Inbox's To Brain routing |
| `src/Modules/Brain/Backlog.Modules.Brain.Abstractions` | The Brain's published surface (local ADR 0040) — `IBrainFolderSource`, `BrainConventions`, the Brain folder setting, Show hidden, the note writer, and the backlink and task-link ports |
| `src/Modules/Brain/Backlog.Modules.Brain.Adapters` | The Brain's adapters (local ADRs 0040 and 0074) — its settings file, folder source, note writer and folder watch, the corpus profile the devbook builder reads the Brain under, the backlink, task-link and roadmap note readers over the Brain's database, Events' note reads and Show hidden, registered through `AddBrainAdapters`, which `AddBrainModule` calls |
| `src/Modules/Brain/Backlog.Modules.Brain.UI` | The Brain's desktop face on the Devbook pane (local ADR 0040) — the note panel, Capture, Show hidden, the From your Brain box and the Brain atlas, handed to the pane through its mode extension point; `AddBrainModule` registers it with the Brain's adapters |
| `src/Modules/Work/Backlog.Modules.Work` | Work module — the Task (`TaskItem`, sub-items, lifecycle rules, `ITaskRepository`), the Plan (items, sequencing, `IRoadmapPlanRepository`), and the Goal and Impediment (`IGoalRepository`, `IImpedimentRepository`, the stand-up and the iteration, under `Goals/`) aggregates, their vertical-slice features, and the services where they meet |
| `src/Modules/Work/Backlog.Modules.Work.Abstractions` | The Work module's published surface — the task, plan, goal, impediment and stand-up DTOs, the entry text format, `ITaskItems`, `IRoadmapPlanning`, `IGoals`, `IImpediments`, `IStandUp`, the `IGoalPullRequestReader` port, and `RoadmapFeatures` and `GoalsFeatures` |
| `src/Modules/Work/Backlog.Modules.Work.UI` | Work's desktop face — the Tasks pane, its state and the GitHub and Copilot CLI projections under `Tasks/`, the Roadmap band above the panes and its editor under `Roadmap/`, and the Goals view, the attach-to-goal control and the weekly review under `Goals/` |
| `src/Modules/Work/Backlog.Modules.Work.Adapters` | The Work module's adapters (local ADR 0074 §2) — the SQLite stores behind `ITaskRepository` and `IRoadmapPlanRepository`, the `tasks` and `work_plan` tables in `backlog.db`, how the change journal reads and restores a task and the plan, and the task store's answer to Notifications' startup probe; under `FileSystem/` the workspace task store, the pace, My Day and connected-targets settings files and the pull-request finish memory, registered by `AddWorkWorkspaceStores`; under `Goals/` (local ADR 0075 §3) the SQLite stores behind `IGoalRepository` and `IImpedimentRepository` in the `work_goal` and `work_impediment` tables, the goals' pull request reader over Repositories' contract, the iteration settings store and the goal and impediment MCP tools |
| `src/Modules/Repositories/Backlog.Modules.Repositories` | Repositories module (local ADR 0042) — the one pull-request cache every reader shares, the open, merged and by-number reads and the merge, auto-merge, update-branch, mark-ready and re-run commands as feature slices behind `IPullRequests` |
| `src/Modules/Repositories/Backlog.Modules.Repositories.Abstractions` | The Repositories module's published surface (local ADR 0042) — the pull request status every reader draws, its one verdict, stacks and merge offer as pure rules, the `IPullRequests` contract, the `IPullRequestSource`, `IRegisteredRepositories` and `ISettledPullRequestStore` ports, and `RepositoriesFeatures` |
| `src/Modules/Repositories/Backlog.Modules.Repositories.Adapters` | The Repositories module's adapters (local ADR 0074) — the GitHub pull-request source and its status mapping, the registered repositories and the named environments, registered through `AddRepositoriesAdapters`; under `FileSystem/` the settled pull-request store (`AddRepositoriesWorkspaceStores`) and the console runner behind `IEnvironmentCommandRunner` |
| `src/Modules/Notifications/Backlog.Modules.Notifications` | Notifications module — the Notification aggregate and its reply rules, the owner's and the viewer's ports, answer delivery and replay, the startup subject probes, and the `INotificationRepository` port |
| `src/Modules/Notifications/Backlog.Modules.Notifications.Abstractions` | The Notifications module's published surface — `INotifications`, `INotificationReplies`, `INotificationAnswerHandler`, `INotificationSubjectProbe`, the draft and answer records, and `NotificationsFeatures` |
| `src/Modules/Notifications/Backlog.Modules.Notifications.UI` | Notifications' screens — empty until the notification centre lands |
| `src/Modules/Notifications/Backlog.Modules.Notifications.Adapters` | The Notifications module's adapters (local ADR 0074 §2) — the SQLite store behind `INotificationRepository`, the `notifications` table in `backlog.db` |
| `src/Modules/Events/Backlog.Modules.Events` | Events module (local ADR 0050) — the Knowledge Event and Event Series aggregates, the value objects a knowledge event owns, and the `IKnowledgeEventRepository` and `IEventSeriesRepository` ports |
| `src/Modules/Events/Backlog.Modules.Events.Abstractions` | The Events module's published surface — `EventsFeatures`, `EventsErrors`, and the state, ticket, date-source, task-purpose and note-link vocabulary |
| `src/Modules/Events/Backlog.Modules.Events.UI` | Events' screens — empty until the Events pane lands |
| `src/Modules/Events/Backlog.Modules.Events.Adapters` | The Events module's adapters (local ADR 0074 §2) — the SQLite stores behind `IKnowledgeEventRepository` and `IEventSeriesRepository`, the `events_knowledge_events` and `events_series` tables in `backlog.db`, and how the change journal restores a knowledge event |
| `src/Modules/Factory/Backlog.Modules.Factory` | Factory module (local ADR 0081) — the factory contract's checker (`FactoryChecker`, every refusal by code, over devbook's embedded `factory.schema.json` and delivery's blocks), the default lanes a repository without the file follows, `FactoryConfigurations`, which reads each repository's `.devbook/factory.json`, proposes an edit that passes as a pull request and keeps a refused edit as a draft on this device, and its ports `IFactoryConfigurationFiles`, `IFactoryProposals` and `IFactoryLocalStore` |
| `src/Modules/Factory/Backlog.Modules.Factory.Abstractions` | The Factory module's published surface — `IFactoryConfigurations` and the `FactoryConfigurationRead` it answers (the file, its source and commit, the draft, the pending pull request, the export), `FactoryRefusal` and its codes, and `FactoryConfigurationIds` |
| `src/Modules/Factory/Backlog.Modules.Factory.Adapters` | The Factory module's adapters — the readers of `.devbook/factory.json` from the clone and from GitHub's default branch, the pull-request proposals through Repository Management, this device's draft and pending state under `factory-configurations/state` in the storage folder, and its half of the exchange that replicates the autonomy record (`IFactoryConfigurationReplication`) |
| `src/Modules/Factory/Backlog.Modules.Factory.UI` | The Factory tab (local ADR 0081 §2) — the Factory map of the selected repository as a takeover `ShellSurface` behind the `factory` flag: the shared start, Which lane?, the lanes with their steps and gates, the panel, the Grid and the validity chip, every edit proposed as a pull request through `IFactoryConfigurations`, or kept as a draft |
| `src/Modules/Calendar/Backlog.Modules.Calendar` | Calendar module (local ADR 0055) — it owns no data; `AddCalendarModule()` and the Plans and Events layers' read policies, `CalendarPlansLayer` and `CalendarEventsLayer` |
| `src/Modules/Calendar/Backlog.Modules.Calendar.Adapters` | The Calendar's adapters (local ADR 0074 §2) — `FileSystem/` answers its layer ports over Work's and Events' published surfaces: `TasksCalendarTasks`, `RoadmapCalendarPlans`, `RoadmapCalendarCapacity`, `EventsCalendarEvents`; `AddCalendarAdapters()` |
| `src/Modules/Calendar/Backlog.Modules.Calendar.Abstractions` | The Calendar's published surface — the layer ports it owns (`ICalendarPlans`, `ICalendarCapacity`, `ICalendarEvents`, `ICalendarPlansLayer`, `ICalendarEventsLayer`) and the shapes they answer in |
| `src/Modules/Calendar/Backlog.Modules.Calendar.UI` | The Calendar view (`CalendarSurface`), which hosts the Tasks part and hands it the Plans layer, the Events layer, the hours worked a day and its range, and its view choices — range, Show plans and Show events (`ICalendarViewPreferences`) |
| `src/Modules/Sessions/Backlog.Modules.Sessions` | Sessions module (local ADR 0074 §3) — the context's rules: the Personal Validation question and its answers, the question relay and its escalation, the session alerts, and the capacity reading |
| `src/Modules/Sessions/Backlog.Modules.Sessions.Abstractions` | Sessions' published surface — the session record, its states and groupings, and the `IAgentSessionSource` port |
| `src/Modules/Sessions/Backlog.Modules.Sessions.UI` | Sessions' desktop face — the full-screen session list over the readers `Backlog.Modules.Sessions.Adapters` provides |
| `src/Modules/Sessions/Backlog.Modules.Sessions.Adapters` | The Sessions module's adapters (local ADR 0074 §2) — the Claude and Copilot session readers and activity folds over the tool models, the delivery-run stores and their telemetry, the subject probes, and the composites the hosts register; under `FileSystem/` the transcript caches, this machine's session records and the presence settings read from the workspace settings file, registered by `AddSessionsWorkspaceStores` |
| `src/Modules/DevPc/Backlog.Modules.DevPc` | Dev PC Management's rules — the catalog seed, the command lines and refresh ordering, what an "Update all" runs and the last-run record it keeps, and a row's status wording |
| `src/Modules/DevPc/Backlog.Modules.DevPc.Adapters` | Dev PC Management's adapters — the one `IDevToolService` both hosts compose: the desktop app runs the Copilot, Claude, dotnet and winget CLIs through it, and the web harness uses its catalog-only configuration, which reads the catalog JSON and starts no process; the tools view preferences under `FileSystem/` |
| `src/Modules/DevPc/Backlog.Modules.DevPc.Abstractions` | Dev PC Management's published surface — `DevPcFeatures` and the types its screens exchange |
| `src/Modules/DevPc/Backlog.Modules.DevPc.UI` | Dev PC Management's desktop face — the tools surface |
| `src/Modules/Insights/Backlog.Modules.Insights` | Insights module — the derivations behind Insights: productivity scoring, weekly bucketing, churn rates, month-to-date spend, and the session cache in front of the providers |
| `src/Modules/Insights/Backlog.Modules.Insights.Abstractions` | The Insights module's published surface — the scope, the insight DTOs, `IProductivityInsights` and `ICostInsights`, and the four ports its adapters answer |
| `src/Modules/Insights/Backlog.Modules.Insights.Adapters` | The Insights module's adapters (local ADR 0074) — the GitHub and Claude sources behind its ports, registered through `AddInsightsAdapters`; the spend budget settings and usage read log files under `FileSystem/`, the log registered by `AddInsightsWorkspaceStores` |
| `src/Modules/Insights/Backlog.Modules.Insights.UI` | The Insights face — the full-screen surface and its seven independent parts |
| `src/Infrastructure/Backlog.Infrastructure.Sqlite` | SQLite, the technology (local ADR 0074 §1) — the one `backlog.db` every context's tables share, the open and the per-owner schema stamp ([ADR 0006](.devbook/arc42/adr/0006-additive-schema-bootstrapping-is-the-local-migration-mechanism.md)), the bootstrap runner over every owner's registered setup, and the change journal and its restore. It references no module: each context's tables and repositories live in its own `.Adapters/Sqlite`. See [ADR 0003](.devbook/arc42/adr/0003-sqlite-is-the-canonical-local-task-store.md) |
| `src/Infrastructure/Backlog.Infrastructure.FileSystem` | Cross-cutting file-system technology — the JSON on local disk that no context owns: the workspace settings, window, navigation, device identity, MCP grant and feature-flag files, all per-device and deliberately unsynced; the GitHub clients' caches; the editors, backup, checkpoints and logging; and the file-store primitives each context's `.Adapters/FileSystem` writes with. It references no module (local ADR 0074 §1) |
| `src/Infrastructure/Backlog.Infrastructure.Claude` | Cross-cutting adapter — Claude usage and spend from the Anthropic organization APIs, and the Claude transcript readers that return Claude's own model |
| `src/Infrastructure/Backlog.Infrastructure.Copilot` | Cross-cutting adapter — starting the GitHub Copilot CLI from a Backlog workflow, and reading a Copilot session's event stream |
| `src/Modules/Events/Backlog.Modules.Events.Adapters/AzureMaps` | Events adapter — the Azure Maps geocoder an event's address is sent to on save, the Events map's tile source, and the sealed map key (local ADR 0061) |
| `src/Infrastructure/Backlog.Infrastructure.GitHub` | Cross-cutting adapter — GitHub issue projection, pull request and issue activity with review detail, Copilot seats, and AI-credit billing |
| `src/Infrastructure/Backlog.Infrastructure.Web` | Technology project — fetching a page or feed through the named `capture-feeds` HTTP client, and reading what it says: Atom and RSS entries, a page's title, links and dates, its schema.org events, and a YouTube channel page's feed. Each reader returns its own model and knows no context (local ADR 0074) |
| `src/Infrastructure/Backlog.Infrastructure.Mcp` | Cross-cutting adapter — the read-only MCP tools the desktop app and its harness publish, with no transport under them. See [ADR 0012](.devbook/arc42/adr/0012-backlog-is-an-mcp-server-inside-the-desktop-app.md) |
| `src/Modules/Sync/Backlog.Modules.Sync.Adapters` | Cross-cutting adapter — the client side of sync: device pairing and credentials, and the task, session and annotation sync workers with their local sync state |
| `src/Modules/Sync/Backlog.Modules.Sync.Api.Adapters` | Sync's adapters on the service — the Cosmos DB replica stores behind the Sync module's ports: tasks, session records, annotations, devices, pairing codes, connector credentials and assertion replays. See [ADR 0005](.devbook/arc42/adr/0005-azure-hosted-task-replica-for-multi-device-sync.md) |
| `src/Infrastructure/Backlog.Infrastructure.Cosmos` | Cosmos DB, the technology — the account's client and registration, the database and container names, the readiness gate, the container handle and the document JSON contract; no context |
| `src/Modules/Sync/Backlog.Modules.Sync.Api.Adapters/BlobStorage` | Sync adapter — the sync service's attachment store, one private blob container behind `IAttachmentStore`. See [ADR 0014](.devbook/arc42/adr/0014-attachments-travel-through-a-blob-store-beside-the-replica.md) |
| `src/Modules/Sync/Backlog.Modules.Sync.Api.Adapters/WebPubSub` | Sync adapter — the sync service's realtime nudge to the desktops, an Azure Web PubSub hub behind `INotificationNudgeChannel` that mints each desktop's client URL and publishes "pull now". See [ADR 0039](.devbook/arc42/adr/0039-notifications-are-an-owned-document-kind-and-push-only-nudges.md) |
| `src/Modules/Sync/Backlog.Modules.Sync.Api.Adapters/NotificationHubs` | Sync adapter — the sync service's Android push to the phones, an Azure Notification Hubs hub behind `INotificationPushChannel` that keeps each phone's FCM v1 installation and sends the data-only message FCM relays. See [ADR 0039](.devbook/arc42/adr/0039-notifications-are-an-owned-document-kind-and-push-only-nudges.md) |
| `src/Modules/Work/Backlog.Modules.Work.Adapters/SpecManager` | Work adapter — the spec-manager connector for linked tasks: OAuth sign-in with PKCE on a loopback redirect, the refresh token kept under DPAPI, a thin REST client with its own resilience pipeline, and the mapping of a product's backlog items onto `SourceItem`. See [ADR 0020](.devbook/arc42/adr/0020-external-items-arrive-as-linked-tasks.md) |
| `src/App/Backlog.Desktop.UI` | Desktop shell — layout, routes, settings, and the composition that decides which context panes are on screen |
| `src/App/Backlog.Desktop.Composition` | What both desktop heads compose — every module, adapter and settings page behind one `AddDesktopComposition` call, with `DesktopCompositionOptions` for what the MAUI head and the web harness do differently |
| `src/App/Backlog.Desktop` | Desktop channel — .NET MAUI Blazor Hybrid (Windows) |
| `src/App/Backlog.Mobile.UI` | Shared Razor components for the mobile channel |
| `src/App/Backlog.Mobile` | Mobile channel — .NET MAUI Blazor Hybrid (Android) |
| `src/App/Backlog.Ide.VsCode` | IDE channel — VS Code extension (TypeScript) |
| `src/Modules/Sync/Backlog.Modules.Sync` | Sync module — device pairing, the push and pull features for each replica, the replica, device, pairing-code and attachment-store ports, and in-memory adapters for them |
| `src/Modules/Sync/Backlog.Modules.Sync.Abstractions` | The Sync module's published surface — the wire contracts, routes, claims and error codes the client and the service share |
| `src/Modules/Sync/Backlog.Modules.Sync.Api` | Sync module's API — thin ASP.NET Core sync service, deployed to Azure |
| `src/Modules/Sync/Backlog.Modules.Sync.UI` | Sync module's desktop face — the Devices page on the settings screen: registering and pairing this device, the sync service address, and the task and session sync loops |
| `src/Harness/Backlog.Desktop.WebHarness` | **Test harness, not shipped** — Blazor Server host of `Backlog.Desktop.UI` for Aspire/Playwright |
| `src/Harness/Backlog.Mobile.WebHarness` | **Test harness, not shipped** — Blazor Server host of `Backlog.Mobile.UI` at phone width |
| `src/Harness/Backlog.UI.Storybook` | **Test harness, not shipped** — the shared control library rendered on its own, with each page's governing `.devbook/design` rule beside it |
| `tests/Backlog.SharedKernel.UnitTests` | Unit tests for the shared kernel — the shared paths, the JSON file store, the Markdown preview, the surface catalog and the wire tokens |
| `tests/Backlog.Aspire.EndToEndTests` | Closed-box tests that start the AppHost through `Aspire.Hosting.Testing` and observe it from outside — the worktree label on its containers; skipped unless `BACKLOG_E2E=1` |
| `tests/Backlog.Aspire.ServiceDefaults.UnitTests` | Unit tests for the service defaults — how a clone, a worktree and a detached head are told apart |
| `tests/Backlog.HostComposition.UnitTests` | Unit tests for how the hosts compose — the MCP server, the MCP and telemetry endpoint gates, and the web harness host |
| `tests/Backlog.Modules.Inbox.UnitTests` | Unit tests for the Inbox module — the item and organizer aggregates, capture and intake, attachments, triage, and routing to the backlog |
| `tests/Backlog.Modules.Inbox.Adapters.UnitTests` | Unit tests for the Inbox's adapters — the SQLite inbox store, the transcription records, the routing rules and backlog, brain and event targets, the MCP tools, and note and capture replication |
| `tests/Backlog.Modules.Capture.Adapters.UnitTests` | Unit tests for Capture's adapters — the YouTube, website, event page and import-file adapters, their registration, and delivery into the Inbox |
| `tests/Backlog.Modules.Capture.UnitTests` | Unit tests for the Capture module — the capture run, the capture ids, and the source kinds |
| `tests/Backlog.Modules.Sync.UnitTests` | Unit tests for the Sync module — device pairing, the attachment store handler, and change precedence in the in-memory replicas |
| `tests/Backlog.Modules.Sync.Api.UnitTests` | Unit tests for the sync service's endpoints — tasks, sessions, annotations, attachments, captures, device pairing, and authentication |
| `tests/Backlog.Modules.Insights.UnitTests` | Unit tests for the Insights module's derivations — scoring, bucketing, churn rates, spend aggregation, and the cache |
| `tests/Backlog.Modules.Insights.Adapters.UnitTests` | Unit tests for the Insights adapters — the GitHub activity, baseline, drift-issue and Copilot spend sources, the Claude spend source, and their registration |
| `tests/Backlog.Modules.Work.UnitTests` | Unit tests for the Work module — the task domain, plan items, sequencing, the scheduling rules, where the task and the plan meet, and under `Goals/` one per goal and impediment invariant, the forecast, the stand-up reading and the replicated documents |
| `tests/Backlog.Modules.Repositories.UnitTests` | Unit tests for the Repositories module — the one verdict per pull request, its stacks, its merge offer, the label filter and the `pull-requests` key, and the `IPullRequests` cache, archived repositories, commands and settled facts |
| `tests/Backlog.Modules.Repositories.Adapters.UnitTests` | Unit tests for the Repositories adapters — the GitHub pull-request source and status mapping, and the environments file store |
| `tests/Backlog.Modules.Notifications.UnitTests` | Unit tests for the Notifications module — one or more per notification and reply invariant, answer delivery and replay, and the startup subject probes |
| `tests/Backlog.Modules.Events.UnitTests` | Unit tests for the Events module — one or more per knowledge event, value object and event series invariant, the restore from storage, and `AddEventsModule` |
| `tests/Backlog.Modules.Factory.UnitTests` | Unit tests for the Factory module — the checker against devbook's conformance vectors (`tests/Fixtures/factory-conformance/`), the configuration use case: the committed `.devbook/factory.json` read from the clone or the default branch, the built-in order without one, an edit that passes the checker proposed as a pull request and one it refuses kept as a draft on this device, and the export of a stored configuration into the file; the sequencer against devbook's walk vectors (`tests/Fixtures/factory-walks/`), its lane walk and the gates it holds; the autonomy policy, levels and replicas; the ship flow, merge queue and pauses; and the Factory tab: the map's edits held to the checker and its screens in bUnit |
| `tests/Backlog.Modules.Calendar.Adapters.UnitTests` | Unit tests for the Calendar adapters — each layer's join over its source's published surface and `AddCalendarAdapters` |
| `tests/Backlog.Modules.Calendar.UnitTests` | Unit tests for the Calendar module — when the Plans and Events layers read, what a failed read leaves, the shelf start, and `AddCalendarModule` |
| `tests/Backlog.Modules.DevPc.UnitTests` | Unit tests for the Dev PC Management module — the tools pane and its tabs, overview, run states and rail layout, the tool output parsers, the catalog and command specs, and MCP endpoint expansion |
| `tests/Backlog.Modules.Sessions.Adapters.UnitTests` | Unit tests for the Sessions adapters — the session and activity sources, delivery-run reading, the delivery surface lifecycle, and the validation question through it |
| `tests/Backlog.Modules.Sessions.UnitTests` | Unit tests for the Sessions module — the question relay, the session alerts, the capacity reading, the grouping, views and environments, delivery-run merging, the Sessions pane and its run stages, the economics page, and the two settings pages |
| `tests/Backlog.Infrastructure.Sqlite.UnitTests` | Unit tests for the shared SQLite file — the open and its stamp, the bootstrap order, the change journal and its restore over every context's journalled kinds, and the MCP audit log |
| `tests/Backlog.Modules.Work.Adapters.UnitTests` | Unit tests for the Work adapters — the SQLite task and roadmap plan stores, stale and pinned writes, and the task subject probe; under `Goals/` the SQLite goal and impediment stores, the goals' pull request reader, the iteration settings files and the goal and impediment tools |
| `tests/Backlog.Modules.Notifications.Adapters.UnitTests` | Unit tests for the Notifications adapters — the SQLite notification store |
| `tests/Backlog.Modules.Events.Adapters.UnitTests` | Unit tests for the Events adapters — the SQLite knowledge event and event series stores and the knowledge event replica |
| `tests/Backlog.Modules.Factory.Adapters.UnitTests` | Unit tests for the Factory adapters — the file store and its replication precedence, and the factory configuration exchange's mapping |
| `tests/Backlog.Modules.Brain.Adapters.UnitTests` | Unit tests for the Brain adapters — the corpus profile the devbook builder reads the Brain under, the Brain's place in the corpus registry (including that a Brain database built before the profile still counts as current), the readers over the Brain's database, and the Brain review MCP tool. Older adapter suites stayed in the FileSystem and Devbook test projects |
| `tests/Backlog.Modules.Brain.UnitTests` | Unit tests for the Brain module's rules — the pickup that makes a note into backlog work and links it back, and the Inbox's To Brain routing, both over the real folder source and writers |
| `tests/Backlog.Modules.Devbook.UnitTests` | Unit tests for the Devbook module — the chapter parser, the sync reading and its import, and the remark alert rules |
| `tests/Backlog.Modules.Devbook.Adapters.UnitTests` | Unit tests for the Devbook adapters — every rung of the devbook database's degradation ladder, the scope projection, the builder's parity with the Node writer, and the cross-language schema contract, whose fixtures are built from the writer's own DDL text so the two languages cannot drift apart silently |
| `tests/Backlog.Modules.DevPc.Adapters.UnitTests` | Unit tests for the tools adapter and the catalog it reads — the command lines, the catalog merge, the Claude desktop config, the version comparison and the plugin cache |
| `tests/Backlog.Infrastructure.FileSystem.UnitTests` | Unit tests for the knowledge graph and the roadmap item rollup. The same adapter's workspace-settings and feature-flag tests sit in `Backlog.Desktop.UI.UnitTests`, where the collection fixture they serialize on lives |
| `tests/Backlog.Infrastructure.GitHub.UnitTests` | Unit tests for the GitHub adapter — issue projection, activity, and billing |
| `tests/Backlog.Infrastructure.Claude.UnitTests` | Unit tests for the Claude usage adapter and the transcript readers |
| `tests/Backlog.Modules.Events.Adapters.UnitTests/AzureMaps` | Unit tests for the Azure Maps adapter — the geocoder against a fake HTTP handler, the sealed key store, the tile source and the registration's pipeline |
| `tests/Backlog.Infrastructure.Copilot.UnitTests` | Unit tests for the Copilot CLI launcher — what it starts, and that it releases the process handle |
| `tests/Backlog.Infrastructure.Web.UnitTests` | Unit tests for the web readers — the fetcher, the feed reader, the page HTML, dates and URLs, and the schema.org events |
| `tests/Backlog.Infrastructure.Mcp.UnitTests` | Unit tests for the MCP channel — the access, grant and window tools, argument preparation, scope enforcement, and the composed catalog every host gates on (names, keys, scopes, attributes and schemas). Each context's tool tests live in its adapters' test project, under `Mcp/` |
| `tests/Backlog.Modules.Sync.Adapters.UnitTests` | Unit tests for the sync client — device pairing and credentials, the task, session and annotation sync workers, and replica merging |
| `tests/Backlog.Modules.Sync.Api.Adapters.UnitTests` | Unit tests for the sync service's Cosmos DB stores — the replica documents, the task replica, the store faults, and their registration |
| `tests/Backlog.Infrastructure.Cosmos.UnitTests` | Unit tests for the Cosmos DB technology project — the account gate and the batch writer |
| `tests/Backlog.Modules.Sync.Api.Adapters.UnitTests/BlobStorage` | Unit tests for the attachment store — the blob adapter against a fake container, and its registration |
| `tests/Backlog.Modules.Work.Adapters.UnitTests/SpecManager` | Unit tests for the spec-manager connector — every mapping row against recorded responses, the fetch and its status cache, who-am-I, the OAuth sign-in and token refresh against a stub server, and the DPAPI token store |
| `tests/Backlog.UI.Components.UnitTests` | Unit tests for the shared control library, rendered without an application behind it |
| `tests/Backlog.Desktop.UI.UnitTests` | Unit tests for the desktop UI services, the context panes, and GitHub integration |
| `tests/Backlog.Mobile.UI.UnitTests` | Unit tests for the mobile channel's components |
| `tests/Backlog.EndToEndTests` | Playwright end-to-end tests against the running AppHost's harnesses; skipped unless `BACKLOG_E2E=1` — see [End-to-end tests](#end-to-end-tests) |
| `tests/Backlog.ArchitectureTests` | Executable structure rules — module boundaries, desktop context boundaries, design-token and storybook coverage, and "harness is never shipped" |

### The desktop channel's bounded contexts

The desktop client is several bounded contexts, and each one is its own project
rather than a folder inside the shell. The split follows
the bounded contexts of [`.devbook/arc42/workspace.dsl`](.devbook/arc42/workspace.dsl) rather than layers:

| Project | Bounded context / role |
|---|---|
| `src/Modules/Inbox/Backlog.Modules.Inbox.UI` | Inbox — what has been captured but not decided on. Reaches Work only through a port its own module publishes |
| `src/Modules/Work/Backlog.Modules.Work.UI` | Work — the Tasks pane and its GitHub and Copilot CLI projections, the Roadmap view: the forward plan, as a band above the panes, and the Goals view: goals, impediments and the stand-up over an iteration |
| `src/Modules/Devbook/Backlog.Modules.Devbook.UI` | Devbook — arc42, domain, design, technology, and instruction knowledge, scoped by a repository alias |
| `src/Modules/Brain/Backlog.Modules.Brain.UI` | Brain — the person's own notes, drawn on the Devbook pane through the mode extension point Devbook publishes; references Devbook, never the reverse |
| `src/Modules/Insights/Backlog.Modules.Insights.UI` | Insights — productivity and cost insight over what the other systems already hold. Reads only; writes nothing back |
| `src/Modules/DevPc/Backlog.Modules.DevPc.UI` | Dev PC Management — the tools surface: plugins, repository tools, and MCP servers |
| `src/Modules/Sessions/Backlog.Modules.Sessions.UI` | Sessions — what the coding agents have been doing on this PC. Reads the profile; writes nothing |
| `src/App/Backlog.Desktop.UI` | Not a context — app chrome, routes, settings, and the composition root. The one place allowed to see all of them at once |

Making each context a project turns most of the boundary into a reference graph:
the Inbox, Work and Devbook each reference only their own module's
Abstractions, Insights references its own Abstractions plus the two adapters
it reads providers through and no sibling context at all, and no context
references another. Where two contexts have to meet — the Inbox routing an item
into the backlog — the join is a port in the supplier's Abstractions
(`IInboxBacklogTarget`) answered by the declaring context's own adapter in
`Backlog.Modules.Inbox.Adapters`, over the supplier's published surface only, never a
project reference between the modules (local ADR 0074 §2).
`DesktopDomainBoundaryTests` covers what the graph alone cannot.

There used to be a `Backlog.Desktop.Workspace` project underneath the contexts
holding where the backlog lives, which repositories are configured and which
features are on. Being readable by everyone made it the place two contexts could
meet without either publishing anything: Devbook read the backlog root and
the task screens read the knowledge-folder resolver, which is not the
Partnership [chapter 8's strategic rules](.devbook/arc42/08-crosscutting-concepts.md#strategic-rules) describe. Those four types are now module
ports — `ITaskStore` in Work's Abstractions,
`IDevbookFolderSource` in Devbook's, `IAppFeatureSettings` in the shared
kernel — with the adapters that answer them in each context's
`.Adapters/FileSystem` and `.Adapters/Sqlite` (local ADR 0074 §2), and
`IAppFeatureSettings` in `Backlog.Infrastructure.FileSystem`. Where an answer needs more than one context's
settings the adapter holds that join, because an adapter is allowed to see both and
a screen is not.
`ModuleBoundaryTests.A_module_ui_asks_only_its_own_modules_published_surface`
is what keeps it that way.

The client is a client: it dispatches use cases and holds DTOs. Deciding what a
task is belongs to `Backlog.Modules.Work`, which the UI reaches only
through its Abstractions project — see
[ADR 0002](.devbook/arc42/adr/0002-backlog-module-owns-the-entry-text-language.md).
Anything the contexts genuinely share — the status, priority and repository
selectors, the GitHub connection — lives in the shared component library, in the
shared kernel, or in a cross-cutting adapter, never in whichever context happened
to need it first.

The shell's `_Imports.razor` deliberately imports none of the contexts: each
module UI project carries its own, so a component can only reach into another
context by saying so in writing.

The Devbook project keeps its original root namespace — `Backlog.Desktop.UI.Devbook`
— set explicitly in its `.csproj` and deliberately not matching the project name.
The Razor generator emits a component's `@using` directives *inside* the
component's namespace and without a `global::` prefix, so a namespace carrying a
second `Backlog` segment can shadow the repository root: under
`Backlog.Modules.Work.UI`, a bare `@using Backlog.UI.Components.Markdown` would bind to
`Backlog.Modules.Work` and fail with CS0234. The modules whose code was never in
the shell to begin with (`Insights`, `DevPc`, `Sessions`) use their own
`Backlog.Modules.<Context>.UI` namespaces, because there was no original namespace
for them to keep. Inbox moved to `Backlog.Modules.Inbox.UI`, and Work's screens to
`Backlog.Modules.Work.UI.Tasks` and `.Roadmap` when the task and plan screens merged into
Work (local ADR 0073 §1); both write every `Backlog` import as
`@using global::Backlog.…`, which is what makes the matching namespace safe.
Devbook follows (issue #756).

Everything under `src/Harness/` is a development-time host. It ships nothing to a
user; it exists so the shared Razor components can be started by the Aspire
AppHost and driven by Playwright, which the MAUI heads cannot be. That intent is
enforced rather than documented: `src/Harness/Directory.Build.props` marks every
harness project non-packable and non-publishable, and
`tests/Backlog.ArchitectureTests` fails the build if a shipping `src/` project ever
references one. See [`src/Harness/README.md`](src/Harness/README.md).

## Build and test

```powershell
dotnet build Backlog.slnx
dotnet test Backlog.slnx
```

Build the solution rather than a project: only the solution build builds the mobile head,
so a green test run can sit on a red build. Read the error and warning counts, not only the
exit code.

Do not trust `dotnet test`'s exit code either. In this repository it can report
"Zero tests ran" without running anything. Read what it printed — the list of test
assemblies and the total — and check the assembly count matches the test projects under
`tests/`. When it does not, run each built test executable instead, from its own project
folder, since some tests resolve files relative to the working directory:

```powershell
Get-ChildItem tests -Directory | ForEach-Object {
    $exe = Join-Path $_.FullName "bin\Debug\net11.0\$($_.Name).exe"
    if (Test-Path $exe) { Push-Location $_.FullName; & $exe; Pop-Location }
}
```

Pick each executable by its project's name, as above, never with `*.exe`: the sync service
and the harnesses are copied into some test output folders, and starting one of those
starts a server that never exits. Filter a run with `-class <Full.Name>` or `-method`.
[End-to-end tests](#end-to-end-tests) need a running AppHost and are skipped otherwise.

## Running locally

```powershell
aspire start --isolated --non-interactive --apphost src/Aspire/Backlog.Aspire.AppHost/Backlog.Aspire.AppHost.csproj
```

Run it from the repository root; it needs the .NET SDK, the Aspire CLI, and a running
container runtime. `--isolated` gives the run its own ports and user-secrets state, so pass
it every time. `aspire start` starts the AppHost in the background and exits `0` even when
the AppHost failed to come up, so judge its health from the dashboard, not the exit code.
Stop it with `aspire stop --apphost` and the same path.

The AppHost starts the sync service and the three web test
harnesses. The remaining resources need something
Aspire cannot provide on its own — a desktop window, an Android emulator, a CLI,
or a VS Code extension host — so they are registered with **explicit start** and
launched on demand from the dashboard:

| Resource | Starts | Needs |
|---|---|---|
| `sync`, `desktop-web-harness`, `mobile-web-harness`, `ui-storybook` | automatically | — |
| `desktop` | on demand | Windows desktop session |
| `mobile-android` | on demand | running Android emulator or attached device; its **Set run target** command chooses the target framework and the `adb` serial |
| `mobile-maui-android-emulator` | on demand | Android emulator, started for you; reaches `sync` through `mobile-tunnel`, so start the tunnel first — the head waits for the tunnel's endpoint before it comes up |
| `mobile-tunnel` | on demand | `devtunnel` CLI and a signed-in account; publishes `sync`'s HTTP endpoint so the emulator can reach it off its own loopback |
| `ide-vscode-build` | on demand | `npm install` in `src/App/Backlog.Ide.VsCode` |
| `ide-vscode-host` | on demand | `code` on PATH |

`mobile-maui` itself is not in the table because it is not something you start. It
is the parent `Aspire.Hosting.Maui` registration, a container whose build is
deferred until one of its platform children runs; `mobile-maui-android-emulator`
is that child, and the one with the start button.

`desktop-web-harness` carries a **Reset local data** command that deletes the task
database and the workspace settings. Every git worktree of this repository shares
one per-user `Backlog.Debug` workspace, so it resets every session on the machine,
not only this one.

Each channel with a MAUI head also has a browser harness sharing the same Razor
components, so the UI can be developed and tested without a device:
`Backlog.Desktop.UI` → `Backlog.Desktop.WebHarness` for desktop, and `Backlog.Mobile.UI` → `Backlog.Mobile.WebHarness`
(rendered at phone width) for mobile.

All ports are dynamic (`port 0` in every `launchSettings.json`), so several git
worktrees of this repository can run their own AppHost side by side, each started with
`--isolated` so each gets its own ports and user-secrets state. Read the
actual dashboard and resource URLs from the `aspire start` output, or with
`aspire describe`.

## End-to-end tests

`tests/Backlog.EndToEndTests` drives the AppHost's harnesses with Playwright. Its setup starts
an isolated AppHost with `aspire start`, reads each harness's URL from `aspire describe`, fails
the run on any Error log of any resource, and stops the AppHost again. It takes resources away
and back through the Aspire CLI and reads the dashboard's telemetry for evidence. Its tests
skip unless `BACKLOG_E2E=1`. With Docker running and this worktree's AppHost stopped:

```powershell
$env:BACKLOG_E2E = '1'
dotnet test --project tests\Backlog.EndToEndTests
```

`tests/Backlog.Aspire.EndToEndTests` starts the AppHost through `Aspire.Hosting.Testing` instead,
behind the same `BACKLOG_E2E=1`, and reads what it started from outside — the Docker CLI — never
the AppHost's own types; it removes the persistent containers it started.

[`tests/Backlog.EndToEndTests/README.md`](tests/Backlog.EndToEndTests/README.md) covers:

- what each test covers;
- the one-time browser install;
- where the screenshots and logs go;
- what a run changes in the harnesses and the shared workspace.

## Deploying everything at once

**Deploy All** runs the sync infrastructure and the release — both
apps and the sync service, under one number — in a single GitHub Actions run, choosing
which components take part and how far to take them.
It owns no deployment logic — each component is the workflow below, called as a reusable
workflow — so a component behaves the same whether it runs on its own or from there.

See [`docs/deployment/all.md`](docs/deployment/all.md).

## Deploying the sync service

The cloud sync tier is described in `infra/sync/` and `azure.yaml`, and is
provisioned and deployed with the **Azure Developer CLI** through the **Deploy
Sync** GitHub Actions workflow. That one runs on a GitHub-hosted runner and
authenticates with an **OIDC federated credential**, so no publish profile or
service principal secret is stored in the repository.

See [`docs/deployment/sync.md`](docs/deployment/sync.md) for the deployment
target, the four manual prerequisites, and how to run it locally. Nothing is
provisioned in Azure yet — the resource group, the federated credential and the
budget alert are created by hand once, and the doc says how.

**Local development needs no Azure account.** The Aspire AppHost starts the
Cosmos DB emulator as a container, declaring the same database and the same two
containers the deployed account has, so the sync path builds and runs offline.
Docker must be running; the emulator image is large and its first cold start
takes a couple of minutes, after which the container is reused.

## Installing the desktop app

The Windows desktop app is distributed as a signed **MSIX** sideloaded from
GitHub Releases, with an App Installer (`.appinstaller`) that keeps it updated —
there is no Microsoft Store listing.

1. Open the [latest release](https://github.com/JSdotNet/Backlog/releases/latest)
   and download `Backlog.Desktop.cer` and `Backlog.Desktop.appinstaller`.
2. Because the package is **self-signed**, trust the public signing certificate
   on the machine first, then open the `.appinstaller` to install. In an elevated
   PowerShell session from the download folder, run:

   ```powershell
   Import-Certificate -FilePath .\Backlog.Desktop.cer -CertStoreLocation Cert:\LocalMachine\TrustedPeople
   ```

3. Updates are checked automatically on launch (and in the background). You can
   also check on demand by clicking the version in the app header, which reports
   the outcome and offers "Install update" when a newer build is available.

Debug builds run **unpackaged** (so Aspire and the WebView2 debugging attach keep
working); the in-app updater reports "unsupported" there, which is expected.

## Installing the Android app

The Android app is distributed as a signed **APK** sideloaded from GitHub
Releases — there is no Google Play listing. An APK (not an `.aab`) is published
precisely so it can be installed straight onto a phone.

1. On the phone, open the
   [latest release](https://github.com/JSdotNet/Backlog/releases/latest) and
   download the `Backlog.Mobile_<version>.apk` asset.
2. Open the downloaded file. Android will ask for permission to install from
   this source the first time — allow your browser or file manager under
   **Settings → Apps → Special app access → Install unknown apps**.
3. Install, then launch **Backlog** from the app drawer.

Because the package is **self-signed**, later releases only install over an
existing copy while they keep the same signing key. If Android reports "App not
installed" after a key rotation, uninstall the old copy first.

Every release — the nightly off `main`, a pushed `v*` tag, or a manual run of
**Release All** — carries both the desktop MSIX and the Android APK under one
`v*` tag, numbered one past the highest release so far, and deploys the sync
service under the same number (its `GET /` reports it as `release`; the
service's `version` is the compatibility number apps check, which releases
leave alone). Nightlies published before
the two channels were aligned are under `mobile-v*` tags; the in-app update reads
both and offers the highest version.

### Sideloading a local build

For development, `build/Install-AndroidApp.ps1` builds a signed APK and installs
it over USB or onto a running emulator:

```powershell
./build/Install-AndroidApp.ps1
```

It creates a throwaway developer keystore under the main checkout's
`build/.local/` (gitignored) on first run, shared by every worktree so their
builds update each other. That is a local identity only, never the release one,
so an APK it signs cannot update a release-signed install: the script then offers
to uninstall it first, which erases the app's data on the device (`-Reinstall`
agrees without asking). A build with a lower versionCode than the installed one
is installed as a downgrade. Enable **Developer options → USB debugging** on the
phone and accept the authorization prompt first. Use `-Device <serial>` when more
than one device is attached and `-SkipInstall` to produce the APK without
installing it.

The script needs the `maui-android` workload, a JDK, and the Android SDK
platform-tools; it locates the Visual Studio installations of the latter two
automatically, so they do not need to be on `PATH`.


## Language and conventions

Term definitions and naming conventions are in each context's `naming.md` under
[`.devbook/domain/`](.devbook/domain/), one folder per bounded context of [`.devbook/arc42/workspace.dsl`](.devbook/arc42/workspace.dsl).
