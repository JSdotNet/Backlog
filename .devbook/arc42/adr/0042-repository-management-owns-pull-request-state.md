# ADR 0042: Repository Management owns pull-request state, and every reader goes through its one contract

```meta
date: 2026-12-21
related: [".devbook/domain/repositories/context.md", ".devbook/domain/repositories/features.md#pull-request-readiness", ".devbook/domain/repositories/features.md#one-verdict-per-pull-request", ".devbook/domain/repositories/features.md#github-integration", ".devbook/domain/repositories/requirements.md#archiving-a-repository", ".devbook/arc42/05-building-block-view.md", ".devbook/domain/sessions/context.md", ".devbook/domain/work/dependencies.md", ".devbook/domain/work/features.goals.md#pull-request-status", ".devbook/arc42/adr/0020-external-items-arrive-as-linked-tasks.md", ".devbook/arc42/adr/0022-the-shell-shows-one-main-view-picked-by-a-view-switch.md", ".devbook/arc42/adr/0028-progress-is-its-own-boundary-and-tasks-knows-no-sprints.md", ".devbook/arc42/adr/0029-an-archived-repository-stays-in-the-registry.md", ".devbook/arc42/adr/0031-github-calls-resolve-their-account-per-repository-and-never-store-a-gh-token.md", ".devbook/arc42/adr/0035-goals-and-impediments-replace-sprints.md", ".devbook/arc42/adr/0037-a-session-attaches-to-a-goal-as-its-own-item.md", ".devbook/arc42/adr/guidelines/0009-feature-slices-module-structure.md", ".devbook/arc42/08-crosscutting-concepts.md#feature-enablement", ".devbook/arc42/12-glossary.md#terms", ".devbook/arc42/05-building-block-view.md#desktop-app", ".devbook/arc42/tdr/0004-the-side-panel-reads-sessions-outside-ilinkedsessionstates.md"]
```

Repository Management owns the state of every pull request Backlog reads. It owns
each pull request's status, its readiness verdict, the stack it sits in, the
commands that act on it, and the one cache that keeps what GitHub said. It publishes
one contract for all of that. Tasks, Progress, the session list, the pull requests
pane and the shell read pull requests only through that contract, and Tasks
publishes the reverse lookup from a session or a pull request to its task.

## Status

```meta
```

Accepted, 2026-11-02, at the code gate of PR #1617, which merged that day. Proposed
2026-10-29 by the flow-spec run `run-mvsplf7t-pr55za` that drafted it. Built in PR
#1617: §1 to §9, in five slices, as the History records.

A **local** decision, numbered in the local sequence. Every bare ADR number below
means the local one. It adds a boundary and supersedes nothing. It amends one edge
of ADR 0035 §7: Progress reads pull-request status through this contract, not from
GitHub directly (§4).

## Context

```meta
```

Code paths below are as they stand at commit `ada521c6a`.

**No module owns pull-request state.** The pull requests pane and its rules live in
the desktop shell, under `src/App/Backlog.Desktop.UI/PullRequests/`:
`PullRequestVerdict`, `PullRequestStacks`, `PullRequestMerge`,
`PullRequestTaskMatcher`, `SessionPullRequestStatuses`, `PullRequestStatusLines`,
`PullRequestSubjects`, `PullRequestLabelFilter` and `PullRequestsPane.razor`. They
sit straight on `GitHubIntegration`. The verdict precedence, the stacks and the
merge commands are domain behaviour, yet no bounded context holds them. The pane's
flag, `pull-requests`, is declared on `SessionFeatures`
(`Backlog.Modules.Sessions.Abstractions/SessionFeatures.cs:45`).

**One pull request is read five ways.**

| # | Reader | Through | Serves |
| --- | --- | --- | --- |
| 1 | `PullRequestVerdict` | the pane's own list read | the pane and the session cards |
| 2 | `WorkInProgressReader` | `GitHubIntegration.ReadLinkedPullRequestsAsync`, one `GitHubLinkedPullRequestCache` | a task's side panel |
| 3 | `GitHubGoalPullRequests` | `GitHubIntegration.ReadLinkedPullRequestStatusesAsync`, a second `GitHubLinkedPullRequestCache` | Progress, as `IGoalPullRequestReader` |
| 4 | `TasksDesktopState` | `ListLinkedPullRequestsAsync` (~4754), `ReadPullRequestStatusAsync` (deleted on 2026-11-19, when only tests used it) and `ReadPullRequestAsync` (~5158–5191) | the task row's badge, the merge offer and the prompt entry's auto-Done |
| 5 | `IPullRequestStateMemory` | `Infrastructure.FileSystem/Workspace/PullRequestStateMemory.cs` | Tasks' merged and closed outcomes across a restart |

Each reading maps GitHub's answer on its own. The task row maps its own badge
(`TasksPane.razor` ~1849–1910). `PullRequestMergeOffer.cs` (`PullRequestMergeAct`)
repeats the shell's `PullRequestMerge`. So the same pull request can read Ready in the
pane and something else on its task.

**Tasks reads GitHub directly.** `Backlog.Modules.Tasks.UI.csproj:48` references
`Backlog.Infrastructure.GitHub`. `TasksDesktopState` merges and switches auto-merge
through it (~5237–5243). The boundary tests allow it: a module screen may take an
adapter (`ModuleBoundaryTests.A_module_ui_may_take_an_adapter_but_never_another_modules_implementation`).

**The shell resolves task links from Tasks' screen state.** `Home.razor`
(~1811–1938) builds `PullRequestTaskMatcher` from `TasksDesktopState.Rows`, and
`WorkInProgressReader.From` reads the same rows. The shell reaches into another
module's screen state rather than asking its published surface.

## Decision

```meta
```

```mermaid
flowchart LR
    GitHub["GitHub adapter<br/>Infrastructure.GitHub"]
    Repo["Repository Management<br/>status, verdict, stacks,<br/>commands, one cache"]
    Tasks["Tasks<br/>ILinkedPullRequestStates"]
    Progress["Progress<br/>IGoalPullRequestReader"]
    Shell["Desktop shell<br/>pull requests pane, session card,<br/>side panel"]

    GitHub -->|"pull requests, checks, reviews"| Repo
    Repo -->|"status and verdict, through an adapter"| Tasks
    Repo -->|"status, through an adapter"| Progress
    Repo -->|"status, verdict, commands"| Shell
    Tasks -->|"task by session, task by pull request"| Shell
```

Tasks and Progress never reference Repository Management's surface themselves: an
adapter under `src/Infrastructure/` answers each module's own port, as `ModuleBoundaryTests.A_module_ui_asks_only_its_own_modules_published_surface`
requires.

| Edge | Built as |
| --- | --- |
| GitHub to Repository Management | `GitHubPullRequestSource` in `Backlog.Modules.Repositories.Adapters/GitHub/`, registered by `AddRepositoriesAdapters` |
| Repository Management to Tasks | `LinkedPullRequestStates` in `Backlog.Modules.Work.Adapters/FileSystem/`, answering `ILinkedPullRequestStates` |
| Repository Management to Work's goals | `RepositoriesGoalPullRequests` in `Backlog.Modules.Work.Adapters/Goals/FileSystem/`, answering `IGoalPullRequestReader` |
| Repository Management to the shell | `PullRequestsPane.razor` and `SessionPullRequestStatuses`, reading `IPullRequests` |
| Tasks to the shell | `ShellTaskReferences` and `WorkInProgressReader`, asking `ITaskLookup` |

### 1. Repository Management owns pull-request state

```meta
```

Repository Management becomes the owner of pull-request state. Its subject was the
inventory and health of the registered repositories. It widens to the readiness and
merge of their pull requests. The health it already lists, open pull requests and
their age per repository, stays a count over the same reads.

Three things make it the owner rather than a context of its own:

- A pull request belongs to a repository, and the context already reaches GitHub for
  each registered repository ([GitHub integration](../../domain/repositories/features.md#github-integration)),
  with the account that repository resolves to (ADR 0031).
- Whether a pull request is read at all is its call already: an archived repository's
  pull requests are not read (ADR 0029). This context becomes the one place that
  applies that rule to pull requests.
- The pane's features move here from Sessions, under
  [Pull request readiness](../../domain/repositories/features.md#pull-request-readiness).

The module is laid out by feature slices (guidelines ADR 0009), in two projects
under `src/Modules/RepositoryManagement/`:

- **`Backlog.Modules.RepositoryManagement.Abstractions`** is the published surface the
  other contexts' adapters read. `Services/` holds the ports `IPullRequests`,
  `IPullRequestSource`, `IRegisteredRepositories` and `ISettledPullRequestStore`.
  `DataTransferObjects/` holds the shapes. Four pure rules sit at its root:
  `PullRequestVerdict`, `PullRequestStacks`, `PullRequestMerges` and
  `PullRequestLabelFilter`.
- **`Backlog.Modules.RepositoryManagement`** is the implementation. `Features/` holds
  one slice per query and command: `ListOpenPullRequests`, `ListMergedPullRequests`,
  `ReadPullRequests`, `Merge`, `SetAutoMerge`, `UpdateBranch`, `MarkReady` and
  `RerunFailed`. `Services/PullRequests.cs` answers `IPullRequests` over
  `Services/PullRequestCache.cs`. `AddRepositoryManagementModule`
  (`Extensions/RepositoryManagementModuleRegistration.cs`) registers it, and
  `DesktopCompositionRegistration` composes it.

The module has no `.UI` project; §6 says where its screens stayed.

### 2. One published contract for status and verdict

```meta
```

The contract publishes one status shape per pull request and one verdict over it.

| The status carries | Meaning |
| --- | --- |
| State | open, draft, merged or closed, and the merge day |
| Checks | passed, total, running and failed |
| Approvals | approvals given, and approvals required by the base branch's rules |
| Mergeable | whether GitHub reports conflicts |
| Behind by | commits the base has that the branch does not, where GitHub can tell |
| Auto-merge | whether GitHub holds an auto-merge request |
| Stack parent | the open pull request this one is stacked on, if any |
| Review requested | whether a pending review request names the viewer directly, never a team; false in an archived repository |

The checks and approvals marks move here from Progress. ADR 0035 §7 defined them, and
they are now this context's published status shape. Progress's rows show the status
Repository Management publishes.

**One verdict function.** The contract offers one function from a status to its
[readiness verdict](../../domain/repositories/features.md#one-verdict-per-pull-request),
with its lane, tone and acts. The pane, the session card and the task row all call it.
The precedence lives in that feature, not in this record.

### 3. One set of commands and one cache

```meta
```

**Commands.** The contract offers the acts a verdict names: merge, auto-merge on,
auto-merge off, update branch, mark ready for review and re-run failed. Each command
reads its repository again once it returns, so every reader sees the new state. No
other code sends these to GitHub.

**One cache**, `PullRequestCache`, replaces the two linked-pull-request caches the side
panel and Progress each kept, and Tasks' memory of merged and closed outcomes. It
keeps the freshness rules those already followed:

- A merged pull request cannot change again. It is read once and kept, and it is
  remembered across a restart in app storage, as a
  [settled-fact cache](../12-glossary.md#terms).
- A number GitHub answers without is not asked about again.
- Any other answer is reused for one minute, `PullRequestReadOptions.FreshFor`.
  A read still out within that minute is waited on rather than sent twice.
- A closed pull request is asked about again, because GitHub can reopen it.
- A refused read is kept nowhere, so the next read asks again.

Only the end state is remembered across a restart. Checks, reviews and the
auto-merge request are never persisted, because a stale one would offer a merge that
GitHub no longer allows. Which of a task's entries a merge has already finished is
Tasks' own fact. It stays with Tasks and does not move into this cache.

**Where the remembered facts live.** The cache hands each merged pull request to
`ISettledPullRequestStore`. `SettledPullRequestStore` answers it in the app storage
folder `settled-pull-requests` (`Backlog.Infrastructure.FileSystem/Workspace/`). A
pull request read back from there carries its state, merge day, branches, closing
issues and labels, and no checks or approvals. Its `StatusRead` is false, so no reader
takes those empty fields for GitHub's word. Tasks' own fact is
`IPullRequestFinishMemory` in `Backlog.Modules.Tasks.Abstractions`, stored by
`PullRequestFinishMemory` in the same adapter folder.

### 4. Tasks reads pull requests through its own port

```meta
```

Tasks gains a port in `Backlog.Modules.Tasks.Abstractions`, `ILinkedPullRequestStates`,
shaped like `ILinkedSessionStates`. Tasks keeps its own small record of what it
needs: the state, the verdict's label and tone, and for a merge the base and default
branch. The same port carries the merge and auto-merge commands the task row offers.
An adapter under `src/Modules/Work/Backlog.Modules.Work.Adapters/FileSystem/`,
beside `LinkedSessionStates.cs`, translates from Repository Management's contract.

The row's badge, the merge offer and the prompt entry's auto-Done read through this
port. The row's own merge act and badge mapping retired: the merge offer is the
port's `LinkedPullRequestMerge`, and the badge wears the verdict's label and tone. A host that
composes no Repository Management answers nothing, and a badge with no state draws
as it did before it had one.

### 5. Progress's reader goes through the contract

```meta
```

Progress keeps `IGoalPullRequestReader`. Its adapter,
`Backlog.Modules.Work.Adapters/Goals/FileSystem/RepositoriesGoalPullRequests.cs`, calls no
`GitHubIntegration` member and reads Repository Management's contract instead. That amends
ADR 0035 §7's edge from GitHub to Progress: GitHub now reaches Progress through this
context. The goal rows, the stand-up and the `stand-up-context` document of ADR 0035
§8 read the same status they read today.

### 6. The pull requests pane and the session card read the contract

```meta
```

The pane becomes Repository Management's screen, and it reads only the contract. Four
of its rules moved into `Backlog.Modules.RepositoryManagement.Abstractions` as pure
rules: the verdict, the stacks, the merge choice and the label filter. The commands
are `IPullRequests` members. The rest stayed in the shell, under
`src/App/Backlog.Desktop.UI/PullRequests/`, and reads the contract: the markup of
`PullRequestsPane.razor`, the status lines (`PullRequestStatusLines`) and the subjects
(`PullRequestSubjects`). Repository Management has no screen project of its own. The
pane keeps its place in the shell's work in progress group (ADR 0022).

The session list's pull request card asks the contract for its verdict, through the
shell, which composes the card. `SessionPullRequestStatuses` stays in the shell and
builds the card from the verdict and the stacks. The task card and the session card inside a pull
request's detail panel are composed by the shell too. So no module screen references
another context's screen, and Sessions and Repository Management form no cycle.
Sessions still owns no work item and publishes no pull-request contract.

A task's side panel reads its linked pull requests through the same cache, so the
side panel and Progress share one read per pull request. Its reader,
`WorkInProgressReader`, takes `IPullRequests`.

### 7. The flag `pull-requests` moves owner and keeps its key

```meta
```

The flag that gates the pane moves from `SessionFeatures.PullRequests` to Repository
Management's own feature declarations. Its key stays `pull-requests`. A person's
choice is stored under that key in `features.json`, so renaming it would turn the
pane off for everyone who had it on
([Feature Enablement](../08-crosscutting-concepts.md#feature-enablement)). The flag's
chapter moves to `domain/repositories/context.md`.

### 8. No module screen reads pull-request state from the GitHub adapter

```meta
```

A module's `.UI` project reads pull-request state and runs pull-request commands only
through its own module's port. It never calls a pull-request member of
`Backlog.Infrastructure.GitHub`. This narrows the boundary rule that lets a screen
take an adapter.

`Backlog.Modules.Tasks.UI` keeps its reference to `Backlog.Infrastructure.GitHub` for
now, because it also reads issues and the GitHub settings through it (ADR 0020, ADR
0031). Only its pull-request calls move.

### 9. Tasks publishes a lookup from a session or a pull request to its task

```meta
```

This is the reverse edge of the same boundary. Tasks publishes `ITaskLookup` in
`Backlog.Modules.Tasks.Abstractions`. It answers the task a session id names, the task
a pull request names, and every pull request the tasks link. `TaskLookup` in
`Backlog.Modules.Tasks` answers it over the candidates `ITaskLookupCandidates` hands
it, which `TasksDesktopState` supplies from the window's task list. The matching moved
out of the shell into `PullRequestTaskMatching`, beside `TaskLookup`.

The shell asks the port in two places, and neither reads `TasksDesktopState.Rows`:

- `ShellTaskReferences.SessionTaskFor` and `PullRequestTaskFor` find the task of a
  session card or a pull request row. ADR 0043 moved them out of `Home.razor`.
- `WorkInProgressReader.From` lists the linked pull requests through
  `ITaskLookup.LinkedPullRequests`.

Opening or titling a task by its id still reads the Tasks rows, in
`ShellTaskReferences.OpenTaskAsync` and `ShellBrainTaskTitles`. That is no lookup from
a session or a pull request, so this section leaves it alone.

## Consequences

```meta
```

Positive:

- **One pull request reads the same everywhere.** The pane, the session card and the
  task row show one verdict from one status.
- **Fewer calls to GitHub.** One cache answers the side panel, Progress and Tasks,
  so a pull request is asked about once per minute, not once per reader.
- **The domain rules have a home.** The verdict precedence, the stacks and the merge
  commands sit in a module with tests of its own, not in the shell.
- **Archived repositories are skipped in one place** rather than by each reader.

Negative:

- **Repository Management's subject widens.** Its record now covers both the health
  of repositories and the readiness of their pull requests. If the two pull apart,
  the second becomes its own context, the first option under [Rejected](#rejected).
- **A new module and a code move.** Repository Management gained two projects under
  `src/Modules/RepositoryManagement/` (§1). Four rules moved into them from
  `src/App/Backlog.Desktop.UI/PullRequests/`, and the rest of that folder stayed in
  the shell (§6).
- **The building-block view gained a module.** The
  [Desktop App](../05-building-block-view.md#desktop-app) section of chapter 05 and
  `workspace.dsl` draw Repository Management and its edges.

Follow-up, not decided here:

- **The side panel reads sessions outside `ILinkedSessionStates`.** The shell's
  `WorkInProgressReader` reads `IAgentSessionSource` directly, while the task row's
  badge reads `ILinkedSessionStates`. The shell is the composition root, so the
  boundary tests allow it. It is still two readings of one session state.
  [TDR 0004](../tdr/0004-the-side-panel-reads-sessions-outside-ilinkedsessionstates.md)
  records it with the options for paying it, and none is chosen yet.

## Rejected

```meta
```

- **A new Pull Requests context.** Its own Supporting context, with its own folder
  under `domain/` and its own module. The verdict, the stacks and the merge commands
  are real behaviour with four consumers, and the name matches the pane and the flag.
  It lost because a pull request is a fact about a registered repository. Repository
  Management already reads GitHub per repository and decides which repositories are
  read. A separate context would have to ask the registry on every read. The
  repository owner chose Repository Management on 2026-10-29.
- **Leave it in Sessions.** It is the smallest documentation change. It contradicts
  the Sessions boundary: Sessions owns no work item and is a read model with no
  command, yet the pane merges and re-runs. Pull requests a person opened by hand,
  and Mine by task, have nothing to do with sessions. Sessions would also become
  upstream of Tasks for pull-request status.
- **Keep the shell as the owner, and share only the cache.** One cache in
  `Backlog.Infrastructure.GitHub` would end the double reads. The verdict would stay
  in the shell, Tasks would keep its own badge and merge act, and the two could still
  disagree.

Out of scope, and left as they are:

- **The pull-request activity history** that the Dashboard and Productivity read
  through `IActivitySource`, `ActivityListingCache` and `IPullRequestDetailCache`.
  The history of merged work asks a different question from readiness.
- **The herdr plugins' pull request readers.** The Reviews
  mode of `plugins/herdr-ide` lists the open pull requests, keeps that list in a file
  of its own, and posts the person's review. Its review session reads the review
  threads. The project manager of `plugins/backlog-herdr` gives each open pull request
  its own verdict per head commit. All three ask
  the `gh` CLI in herdr, outside the desktop app, and reference no module, so none
  reads what the contract publishes.
- **The references from `Backlog.Modules.Devbook.UI`, `Backlog.Modules.Inbox.UI` and
  `Backlog.Modules.Roadmap.UI` to `Backlog.Infrastructure.GitHub`.** None of them
  reads pull-request state.

## Verification

```meta
```

Built in PR #1617. Each behaviour below names the tests that check it.

1. **No module screen reads a pull request from the adapter.** No `.UI` project under
   `src/Modules/` calls a pull-request member of `Backlog.Infrastructure.GitHub`:
   listing, reading, reading the status, merging or switching auto-merge.
   `PullRequestStateBoundaryTests.No_module_screen_calls_a_pull_request_member_of_the_GitHub_adapter`
   states this tightened rule beside `ModuleBoundaryTests`.
2. **One verdict.** One status handed to the pane, the session card and the task row
   gives one verdict, with the same label and tone, in all three. All three call the
   shared `PullRequestVerdict.Of`.
   `SessionPullRequestStatusesTests.The_card_and_the_task_row_give_a_pull_request_one_verdict`
   compares the card with the task row. `PullRequestsPaneTests.The_row_wears_the_label_and_tone_of_the_modules_verdict`
   and `LinkedPullRequestStatesTests.A_pull_request_wears_the_label_and_tone_of_the_modules_verdict`
   hold the pane and the task row to that function.
3. **One cache.** A pull request the side panel read is not read again by Progress
   within the minute, and the GitHub transport sees one request for it.
   `PullRequestOneCacheTests.A_pull_request_the_side_panel_read_is_not_read_again_by_progress_within_the_minute`.
4. **Merged survives a restart, checks do not.** A merged pull request reads as merged
   after a restart with GitHub unreachable. No check, review or auto-merge state is
   written to app storage.
   `SettledFactTests.A_merged_pull_request_reads_merged_after_a_restart_with_github_out_of_reach`
   and `SettledPullRequestStoreTests.The_file_holds_no_check_review_auto_merge_mergeable_or_behind_state`.
5. **Tasks asks its own port.** The task row's badge and merge offer read through
   `ILinkedPullRequestStates`. A host without Repository Management answers nothing,
   and the badge draws as it did before. `TasksPullRequestContractTests`, and
   `LinkedPullRequestStatesTests.Without_the_contract_the_port_answers_nothing`.
6. **Progress asks the contract.** `IGoalPullRequestReader`'s adapter calls no
   `GitHubIntegration` member.
   `PullRequestStateBoundaryTests.Progress_reads_pull_requests_through_the_contract`.
7. **The key is kept.** The flag's key is `pull-requests`, and a stored choice under
   it still turns the pane on after the move.
   `RepositoryManagementFeaturesTests.The_pull_requests_key_keeps_the_value_it_was_stored_under`.
8. **The shell asks Tasks.** `ShellTaskReferences` and `WorkInProgressReader` find a
   task by session id and by pull request through `ITaskLookup`, and read no
   `TasksDesktopState.Rows`.
   `PullRequestStateBoundaryTests.The_shell_asks_Tasks_for_a_session_or_pull_requests_task`
   and `.The_side_panels_reader_lists_the_linked_pull_requests_through_Tasks`.
9. **Archived is skipped once.** The contract reads no pull request of an archived
   repository, whichever reader asks. The three tests of `ArchivedRepositoryTests`.
10. **A command refreshes every reader.** After a merge from the task row, the pane
    and Progress read the pull request as merged without a second GitHub call.
    `TasksPullRequestContractTests.A_merge_from_the_task_row_is_what_the_pane_and_progress_read_next`.

The test classes sit in `Backlog.ArchitectureTests`, `Backlog.Desktop.UI.UnitTests`,
`Backlog.Infrastructure.FileSystem.UnitTests` and
`Backlog.Modules.RepositoryManagement.UnitTests`.

## History

```meta
```

| Date | Change | Why |
| --- | --- | --- |
| 2026-12-21 | Out of scope names both herdr plugins: the Reviews mode is `herdr-ide`'s, the project manager `backlog-herdr`'s. The decision is unchanged. | The herdr plugin was split into the IDE and Backlog's skills. |
| 2026-12-19 | Out of scope gains the herdr plugin's pull request readers. The decision is unchanged. | Plan `herdr-menu-modes` added readers outside the desktop app. |
| 2026-12-03 | Note: the edge table names Work's goals as the reader. Elsewhere this record keeps its wording; read Progress as Work's goals. | Progress was renamed Goals (local ADR 0073), and Goals merged into Work (local ADR 0075). |
| 2026-12-03 | `RepositoriesGoalPullRequests` paths name `Work.Adapters/Goals/FileSystem/`. | Local ADRs 0074 and 0075 moved it. |
| 2026-11-19 | Context's reader 4 marks `TasksDesktopState.ReadPullRequestStatusAsync` as deleted. Only tests called it, and PR #1911 removed it. The decision is unchanged. | Plan `codebase-pruning` step 3 deleted the member, and step 17 brought this record level with the code. |
| 2026-11-03 | §2's table gains Review requested, which PR #1637 added to the status (`ViewerReviewRequested`, carried to Progress as `GoalPullRequestDto.ReviewRequested`) so a row can say "your review". | The status grew a field after acceptance, and §2 is the list the domain chapter points at. |
| 2026-11-02 | Accepted at the code gate of PR #1617, which merged that day. Status, Decision, §1, §3, §4, §5, §9, Consequences and Verification now describe the built code, and Verification names the tests behind each item. Two Consequences bullets are done and removed: the stale code comments, and chapter 05 and `workspace.dsl` gaining the module. The follow-up links TDR 0004. | The devbook still called the record proposed and not built after PR #1617 merged, and named the types the build retired. |
| 2026-11-02 | §3 notes that a merged pull request read back from the settled store, `settled-pull-requests`, carries no checks or approvals. `PullRequestStatus.Settled` sets none of them and marks `StatusRead` false; `SettledFactTests.A_merged_pull_request_reads_merged_after_a_restart_with_github_out_of_reach` asserts it. | §3 persists only the end state, and a reader has to know that a settled pull request's empty checks are not GitHub's word. |
| 2026-11-02 | §6 records the building run's call: the pane's markup, `PullRequestStatusLines`, `PullRequestSubjects` and `SessionPullRequestStatuses` stayed in the shell and read the contract. Only the verdict, the stacks, the merge choice and the label filter moved, into the Abstractions project. | §6 had left the markup to the building run, and the run kept every screen-side part in the shell. |
| 2026-10-30 | Reconciled with ADR 0043 in commit `82fcfe3b4`. The boundary test behind V8 reads `ShellTaskReferences`, where ADR 0043 moved `SessionTaskFor` and `PullRequestTaskFor` out of `Home.razor`, and the pane's flag is read from `RepositoryManagementFeatures`. §9 and V8 now name `ShellTaskReferences`. | The pop-out windows merge moved the shell's task lookups while this build was in flight. |
| 2026-10-30 | Built in five slices on the branch PR #1617 merged: the status and verdict (`3c2304e7d`); the cache and its commands (`72a041c03`); Progress and the side panel on the contract (`58f23944d`); Tasks through `ILinkedPullRequestStates` (`bb121bcf5`); the shell through `ITaskLookup` (`57708ee0e`). `GitHubGoalPullRequests` became `RepositoryManagementGoalPullRequests`, and `PullRequestTaskMatcher` became `PullRequestTaskMatching` in Tasks. `GitHubLinkedPullRequestCache`, `IPullRequestStateMemory` and `PullRequestMergeAct` retired. | §1 to §9 left the project and type names to the building run. |
| 2026-10-29 | Proposed: Repository Management owns pull-request state and publishes one contract; Tasks reads it through its own port, Progress through its reader, and Tasks publishes the lookup back. | One pull request was read five ways and could show two verdicts, and the shell held domain rules no context owned. |
