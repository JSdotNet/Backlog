# Work

```meta
type: dependencies
related: [.devbook/architecture/05-building-block-view.md, .devbook/architecture/08-crosscutting-concepts.md#storage-and-sync, .devbook/architecture/adr/0102-the-repository-registry-accounts-credentials-archive-renames-and-pull-requests.md, .devbook/architecture/adr/0101-events-its-own-context-and-its-map.md, .devbook/architecture/adr/0099-the-calendar-reads-layers-on-its-own-grid.md, .devbook/architecture/adr/0099-the-calendar-reads-layers-on-its-own-grid.md, .devbook/architecture/adr/0085-solution-structure-modules-use-case-files-and-contracts.md#1-the-bounded-contexts, .devbook/architecture/adr/0097-goals-and-impediments-replace-sprints.md, .devbook/architecture/adr/0097-goals-and-impediments-replace-sprints.md, .devbook/domain/calendar/context.md]
```

> Dependencies this bounded context has on other bounded contexts or
> modules, and known dependents. Note the DDD relationship pattern,
> integration mechanism, and published contract for each relationship.

## Outbound dependencies

Work is the customer in every Customer/Supplier row. The task, the plan, the goal and
the impediment reach each other inside the context, so no row names any of them; the
[Notes](#notes) say how they meet.

| Depends on (context/module) | DDD pattern | Integration mechanism | Contract | Why |
|---|---|---|---|---|
| GitHub (external) | ACL (Work = supplier) | REST API, through an adapter | `.devbook/domain/work/domain.md#projection` | One GitHub issue per target repository, its status synced both ways. |
| Copilot CLI (external) | ACL (Work = supplier) | Command execution | `.devbook/domain/work/domain.md#projection` | One CLI task per target repository. |
| [Brain](../brain/domain.md#knowledge-note) | Partnership | Id-based cross-link and read-side embedding | `.devbook/domain/brain/domain.md#cross-linking` | Knowledge Note content to embed or link by id. |
| [Repositories](../repositories/domain.md#repository-registry) | Customer/Supplier (Work = customer) | Registry lookup on the read path; registration command | `.devbook/domain/repositories/domain.md#repository`, `.devbook/domain/repositories/features.md#repository-registration` | Resolving a task's `repo_ids` and a plan's Repository Scope aliases to registered repositories. |
| [Repositories](../repositories/domain.md#pull-request-status), for pull request state | Customer/Supplier | Own port, answered by an adapter ([ADR 0102 §11](../../architecture/adr/0102-the-repository-registry-accounts-credentials-archive-renames-and-pull-requests.md#11-every-reader-goes-through-a-port-of-its-own)) | `.devbook/domain/repositories/domain.md#pull-request-status`, `.devbook/domain/repositories/domain.md#readiness-verdict`, `.devbook/domain/repositories/domain.md#merge-command` | A linked pull request's state and verdict, and the merge commands. |
| [Sessions](../sessions/domain.session-log.md#session-state) | Customer/Supplier | Own ports, answered by infrastructure adapters | `.devbook/domain/sessions/domain.session-log.md#session-state`, `.devbook/domain/sessions/domain.session-log.md#activity-window`; for actual hours, [human turns](../sessions/domain.md#human-turn) and runs (`AgentActivityRun`) | A linked session's state and activity window, and its human turns and runs. |
| [Repositories](../repositories/domain.md#repository-registry), for a goal's pull requests | Customer/Supplier | Registry lookup by alias | `.devbook/domain/repositories/domain.md#repository-alias`, `.devbook/domain/repositories/domain.md#archived-repository` | The repository a pull request a goal or impediment names belongs to. |
| [Repositories](../repositories/features.md#pull-request-status), for a goal's pull request state | Customer/Supplier | In-process read through an adapter | `.devbook/domain/repositories/domain.md#pull-request-status` | A goal's pull request's [status](features.goals.md#pull-request-status). |
| [Sessions](../sessions/domain.session-log.md#agent-session), for a goal's sessions | Customer/Supplier | In-process read by session identity | `.devbook/domain/sessions/domain.session-log.md#session-identity`, `.devbook/domain/sessions/domain.session-log.md#session-state`, `.devbook/domain/sessions/domain.session-log.md#working-location` | An attached session's state ([local ADR 0097](../../architecture/adr/0097-goals-and-impediments-replace-sprints.md)). **Not built.** |
| [Devbook](../devbook/domain.md#shared-value-objects) | Customer/Supplier (Work = customer) | Read-side gather | `.devbook/domain/devbook/domain.md#shared-value-objects` | Chapters resolvable by reference or tag, with their registered effort. |
| [Sync](../sync/context.md) | OHS + Published Language (Sync = supplier) | Replica push and pull ([Storage and Sync](../../architecture/08-crosscutting-concepts.md#storage-and-sync)) | `.devbook/domain/sync/domain.md#change-precedence`; local ADR 0087 | Carrying a task, the plan and the pace to the person's other devices. |

- **Brain:** Queries can span both contexts.
- **Repositories, for the registry:** Importing a plan that names an
  unregistered repository triggers registration rather than failing. Work conforms
  to the registry's identity and never becomes a second authority for what a
  repository is.
- **Repositories, for pull request state:** A task row's badge, its merge
  offer and a prompt entry's move to Done read the state and verdict. The row merges
  and switches auto-merge through the same port (local
  [ADR 0102 §11](../../architecture/adr/0102-the-repository-registry-accounts-credentials-archive-renames-and-pull-requests.md#11-every-reader-goes-through-a-port-of-its-own)).
  The port is shaped like `ILinkedSessionStates`. The adapter is
  `LinkedPullRequestStates`, under `Backlog.Modules.Work/FileSystem/`.
  - Work keeps its own small record: the state, the verdict's label and tone, and
    for a merge the base and default branch.
  - That a pull request merged is Repositories' fact, read through the port's `Kept` from the first frame.
  - Which of a task's entries a merge has finished stays with Work, in `IPullRequestFinishMemory`.
  - A host that composes no Repositories answers nothing, and the badge
    draws as it did before.
- **Sessions, the work badge:** The badge highlights a stalled session as the state that needs the
  person ("Quiet 30 min"), draws a running one neutral, and mutes a finished one.
  - A finished session also says whether the Claude desktop app still holds it:
    Open in muted ink ("finished, still open") or Archived in quiet ink
    ("finished, archived"). Work reads this from the desktop app's records as
    `LinkedSession(State, Archived)`, and a session with no desktop record draws as
    before.
  - Work keeps only the session id. It reads state and archived fact on every load and never stores them. A session the record no longer holds draws with no state.
- **Sessions, dating a task:**
  - The adapter reads `IAgentSessionSource` since a horizon, on the read path, only when a gathered
    task needs it.
  - [Roadmap Item Gathering](domain.md#roadmap-item-gathering) dates a gathered
    task that recorded no start, or finished without a tick, from its linked AI
    sessions: the earliest start and the latest last activity.
  - It joins by the session ids the task carries and never writes a date back.
- **Sessions, actual hours (ADR 0096):**
  - A port in `Backlog.Modules.Work.Contracts` serves them, answered by an
    `Infrastructure.FileSystem` adapter over Sessions' agent-activity source and
    its cache, shaped like `RoadmapItemRollupService`.
  - Human turns and runs come from this machine and from the replicated records of
    the paired ones. A session without human turns adds nothing.
  - The axis draws the [working stretches](domain.md#working-stretch) and counts
    the [actual hours](domain.md#actual-hours) of begun days from them.
  - A failed read leaves the begun [column heads](domain.md#column-head) blank,
    never the plan
    ([requirement](requirements.plan.md#requirement-a-begun-head-shows-no-hours-when-actual-hours-cannot-be-read)).
- **Repositories, for a goal's pull requests:** No goal narrows to the header's
  repository scope. An archived repository's pull requests are not read. A goal asks
  for nothing but a pull request's repository and number, through Repositories'
  contract (local
  [ADR 0102 §11](../../architecture/adr/0102-the-repository-registry-accounts-credentials-archive-renames-and-pull-requests.md#11-every-reader-goes-through-a-port-of-its-own)),
  answered by `RepositoriesGoalPullRequests`.
  - The same read covers every pull request an open impediment holds back, attached
    to a goal or not, so its state decides whether the item is
    [settled](domain.md#settled).
  - Where no GitHub is configured, or GitHub does not answer, a pull request reads as
    unknown. A task is then [delivered](domain.md#delivered) by its status alone, and
    a held-back pull request, like one in an archived repository, is not settled.
  - The phone reads a held-back pull request's state as a desktop last read it, so
    it never asks GitHub.
- **Sessions, for a goal's sessions:** A goal reads a session's title, state, branch
  and resolved repository, to find the pull request on its branch and say whether it
  is doing. Its linked tasks are the tasks whose `session` Projection Refs name it. A
  session no record answers for reads as to do. With the Sessions area off, no
  session is read.
- **Devbook:** A plan resolves the chapters an item references directly
  (`knowledge_refs`) and those whose `roadmap` list names its tag. It reads their
  registered effort on the read path, and never writes a chapter or owns an effort value.
- **Sync:** The feed moves through the sync service. Work answers Sync's
  `ITaskReplication` in `Backlog.Modules.Work/Sync`, and `TaskReplicaMerge` in
  `Backlog.Modules.Work` decides whether a pulled copy replaces the local task. Sync
  stores the document without reading it. What a
  task is, and how a pulled copy merges into the local store, stay with Work
  ([Multi-device sync](features.task.md#multi-device-sync)).

## Inbound dependents (known)

| Consumer (context/module) | DDD pattern | Integration mechanism | Contract | What it relies on |
|---|---|---|---|---|
| [Inbox](../inbox/domain.md#inbox-item) | OHS + Published Language (Inbox = supplier) | In-process port and adapter ([Desktop App](../../architecture/05-building-block-view.md#desktop-app)) | `.devbook/domain/inbox/domain.md#itemtriaged` | Work creating a draft task from a triaged item. |
| [Brain](../brain/domain.md#knowledge-note) | Partnership | Id-based cross-link | `.devbook/domain/brain/domain.md#cross-linking` | Tasks to link to, and to spawn, by id. |
| [Insights](../insights/features.md#personal-productivity-dashboard) | OHS + Published Language (Work = supplier) | Published event; not emitted yet | `.devbook/domain/work/domain.md#statuschanged`, `.devbook/domain/work/domain.md#taskprojected`, `.devbook/domain/work/domain.md#taskcompleted`, `.devbook/domain/work/domain.md#occurrencespawned`, `.devbook/domain/work/domain.md#roadmapitemscheduled` | Work-state, projection and scheduling changes, to compare intent against delivery. |
| [Insights](../insights/domain.md#productivity-ledger) | OHS + Published Language (Work = supplier) | Published event | `.devbook/domain/work/domain.md#aiworklogged` | AI-assisted activity evidence linked to a task. |
| [Insights](../insights/features.md#hours-worked) | Shared Kernel (`WorkingHours` in `Backlog.SharedKernel`) | Shared kernel read | `.devbook/domain/work/context.md#working-week`, `.devbook/domain/work/domain.md#day-override`, `.devbook/domain/work/domain.md#working-stretch` | The working week, its day overrides and the working stretch rule. |
| [Sessions](../sessions/context.md) | Customer/Supplier (Work = supplier) | In-process call to a published capability | `.devbook/domain/work/features.task.md#filing-a-follow-up-after-an-entry`, `.devbook/domain/work/requirements.task.md#filing-a-follow-up-after-an-entry` | Work filing one `ready` prompt per notification id. |
| [Events](../events/context.md) | Customer/Supplier (Work = supplier) | Consumer's own port, answered by an adapter ([Desktop App](../../architecture/05-building-block-view.md#desktop-app)) | `.devbook/domain/events/domain.md#harvest-task-policy`; local [ADR 0101](../../architecture/adr/0101-events-its-own-context-and-its-map.md) §3 | Filing a task under a caller's id at most once, reading a task by id, and ticking one off. |
| [Calendar](../calendar/context.md) | Customer/Supplier (Work = supplier) | Consumer's own ports, answered by adapters ([ADR 0099 §2](../../architecture/adr/0099-the-calendar-reads-layers-on-its-own-grid.md#2-every-layer-is-a-port-the-calendar-owns)) | Work's published contracts; local [ADR 0099](../../architecture/adr/0099-the-calendar-reads-layers-on-its-own-grid.md) §2 | Tasks due in a window with their planned hours, the change notice, and writing a due date and hours; the plans, the shelf and the working week. |
| Desktop shell (composition root), for Repositories' pull requests pane and Sessions' detail panel | OHS + Published Language (Work = supplier) | In-process lookup port ([ADR 0102 §11](../../architecture/adr/0102-the-repository-registry-accounts-credentials-archive-renames-and-pull-requests.md#11-every-reader-goes-through-a-port-of-its-own)) | `.devbook/domain/work/domain.task.md#projection-ref` | The `session` or `pull-request` Projection Ref a task carries. |

- **Insights:** Not built for the events. State changes would feed the GitHub-sync
  comparison, and occurrence provenance lets it read a recurring task as one series.
  The scheduling event breaks if the window stops being inclusive at both ends, or if
  the previous window is dropped.
- **Insights, the working week:**
  - The Hours worked part applies the overrides to give each date its [office
    hours](../insights/domain.md#office-hours), and its [actual
    hours](domain.md#actual-hours) follow Work's [working
    stretch](domain.md#working-stretch).
  - This breaks if an override stops being only blocked or unblocked, or if the
    stretch rule changes on one side alone.
- **Sessions:** The prompt lands in the gated entry's plan and repository. One prompt
  per notification id means an answer handed over twice files one follow-up.
  **Built**: `ITaskFollowUps`, implemented by the `FileFollowUp` feature and called
  from the Personal Validation answer handler ([Sync and Notifications adapters](../../architecture/05-building-block-view.md#sync-and-notifications-adapters)).
- **Calendar:** Neither module references the other, and Work's UI registers nothing for
  the Calendar. No filter, open task or selection crosses: the Calendar reads the tasks
  under the window's repository scope alone. The due date is written through
  the `SetTaskDue` command (ADR 0099 §2). Pressing a task on the Calendar opens it in the
  Tasks view by the `tasks` surface id and its `entry` key (local ADR 0098 §5). No Work
  type holds an event id.
- **Desktop shell:** These find their task through the port
  (local [ADR 0102 §11](../../architecture/adr/0102-the-repository-registry-accounts-credentials-archive-renames-and-pull-requests.md#11-every-reader-goes-through-a-port-of-its-own)):
  - the pane's Mine view;
  - the task card on a pull request;
  - the task card on a session;
  - a task's side panel.

## Notes

- **The task and the plan meet inside Work** (local ADR 0085 §1). Their meeting
  points are services in `Backlog.Modules.Work` itself, under
  `Backlog.Modules.Work.Services`, composed by `AddWorkJoins`; they were adapters in
  `Backlog.Infrastructure.FileSystem` while the two sat in separate modules:
  - **Task link by id.** A Roadmap Item may name a task by one optional
    foreign id, held on the item. The plan never writes a task's status or priority,
    and a link made once keeps pointing at the same planned work: `roadmap_item_id`
    stays stable across a reschedule. The link may dangle: deleting a task must not
    corrupt a plan.
  - **Tag vocabulary.** The task's tag picker offers every roadmap tag
    (`IRoadmapTagSource`). A roadmap tag is a slug a task conforms to, not one it
    defines, which is why renaming a roadmap item's title must not change it. The
    picker reads the tags again whenever the plan changes, so it and the Goals view's
    attach search offer an item just planned without a reload. Its stability across a
    rename is also what the devbook chapters' `roadmap` lists rest on
    ([Roadmap Tag](domain.plan.md#roadmap-tag)).
  - **Gathering.** A plan gathers tasks by tag and by link and totals their
    registered `effort`; the task registers the effort and files the tag. The
    [shelf](features.plan.md#laying-out-a-plan-whose-tasks-arrived-first) reads the
    imported plans the backlog holds, the tasks grouped by their import plan, to
    offer the plans no item carries the tag of (`IImportedPlanSource`).
  - **Import.** The task's Import hands its `plan` entries and the plan tags the
    tasks carried to the plan's own import command (`IRoadmapPlanIntake`), once per
    Import run, after the task entries are written. The plan creates or updates one
    item per plan, [places it](features.plan.md#placing-a-plan-in-time), and changes the
    length of items an import placed whose tasks changed. An import never deletes an
    item.
  - **My Day.** A plan's date lives on its Roadmap Item and is read by the one
    [My Day](domain.md#my-day) rule a task's date is read by.
- **A goal and an impediment read the task and the plan inside Work** (local
  [ADR 0097 §1](../../architecture/adr/0097-goals-and-impediments-replace-sprints.md#1-work-owns-goals-and-impediments-sprints-are-retired)),
  and neither the task nor the plan names a goal or an impediment:
  - **Tasks.** A goal decides whether a task is [delivered](domain.md#delivered),
    planned or blocked from its status, readiness, due date, `effort:`, completion
    day, blocked mark and `pull-request` Projection Refs.
  - **Tasks, for an impediment.** An impediment reads the status of each task, and of
    every entry under a plan, it holds back to decide whether that item is
    [settled](domain.md#settled). A task no longer found is not settled. A goal and an
    impediment keep no copy and never write a task.
  - **The plan.** A goal counts a plan through
    [Roadmap Item Gathering](domain.md#roadmap-item-gathering), so a goal and the
    Roadmap never count a plan differently. The points tag scales the pace to a
    window, and an impediment's age counts working days. A goal relies on the tag
    never changing when a plan is renamed.
  - A task's blocked mark raises no impediment: the
    [Blocked Task Policy](domain.impediment.md#blocked-task-policy) is retired.
  - Goals and impediments travel to the person's other devices on the task feed, as
    [local ADR 0097 §8](../../architecture/adr/0097-goals-and-impediments-replace-sprints.md#8-goals-and-impediments-ride-the-task-feed)
    lays out ([Syncing goals and impediments](features.goals.md#syncing-goals-and-impediments)).
- *Priority* is split inside Work: **a task owns its status and execution
  priority; a plan owns planning priority and sequence.** Neither writes or
  derives the other's value
  ([the invariant](domain.plan.invariants.md#invariant-planning-priority-never-touches-the-task)).
- The plan [publishes and does not subscribe](features.plan.md#publishing-planned-intent-for-observation).
  Import is no exception: the plan does not react to a task being created. A person
  pressing Import is a person changing the plan, and a command writes the plan
  exactly as a drag on the timeline does.
- The tag is also how an imported plan and its item stay one thing without a
  link. The item holds the bare slug of the tag, and the plan's tasks carry it with the
  [Plan Sigil](domain.md#plan-sigil), which only the adapters on the two edges
  lift.
- Keep `repo_ids` and repository aliases as **opaque strings** so Work does not
  couple to Repositories' internals. Only the Projection policy resolves `repo_ids`
  for GitHub/CLI, and only
  [Repository Scope Resolution](domain.md#repository-scope-resolution) resolves the
  aliases, on the read path, so an unreachable registry degrades the reading of a
  plan, never the plan.
- Import triggers registration, when a plan names a repository the registry lacks, through Repositories' own capability. Work, the customer, therefore
  gains no authority over what a registered repository holds.
- There is no dependency on a repository's [environments](../repositories/domain.md#environment):
  a plan reads the registry for its scope alone, and shows no launch link.
- GitHub issue sync runs both ways. Mismatch detection, such as the backlog saying
  done while the issue is open, is owned jointly with Insights, which does not show it yet.
- Treat the `ItemTriaged` payload as Inbox's stable published language.
- Task-to-task dependencies add no cross-context relationship. `depends_on` holds
  Task ids only, and readiness is derived on the task rather than published. A plan's
  dependencies are a separate graph over planned work, not the same edge seen twice.
- `OccurrenceSpawned` links a completed occurrence to its successor as provenance,
  not ownership: each occurrence is a separate task and a series is not one work item.
- Pull requests run both ways through two different parts (local ADR 0102). Work reads a pull request's state through its own port, and an adapter translates Repositories' contract into it. The desktop shell asks Work's lookup which task a pull request belongs to, never Repositories. Neither module references the other, so the two form no cycle.
- The working week is Work's own: it is set on the Working week settings page, travels
  as the `workingWeek` key in the synced `planning-pace` document, and is held in the
  shared kernel as `WorkingHours`, which Insights reads. The pace file's key wins,
  then the device's `working-hours.json`, then the default week.

## Mechanisms and contracts

What the block depends on:

| Dependency | Mechanism |
| --- | --- |
| Shared kernel, UI Components | Project references |
| `Infrastructure.Copilot`, `Infrastructure.GitHub` | Project references from the module UI |
| Repositories | `IGoalPullRequestReader`, answered by the adapter in `Backlog.Modules.Work/Goals/Extensions/` |

What depends on the block:

| Dependent | Mechanism |
| --- | --- |
| Shell, `Backlog.Desktop.UI` | Offers the panes and the views |
| `Backlog.Desktop.Composition` | Registers the module and its adapters |
| `Infrastructure.Sqlite` | Stores tasks and plans |
| Work's own `FileSystem/`, `Sync/` and `SpecManager/` | Implement Work's ports over files, the replica and Spec Manager |
| Devbook, Sessions, Brain, Calendar, Events, Factory, Inbox, Insights and Notifications | Send the use cases of Work's Contracts, or read its ports |
