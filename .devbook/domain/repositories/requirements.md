# Requirements

```meta
type: requirements
related: [.devbook/domain/repositories/features.md, .devbook/architecture/adr/0102-the-repository-registry-accounts-credentials-archive-renames-and-pull-requests.md, .devbook/architecture/adr/0102-the-repository-registry-accounts-credentials-archive-renames-and-pull-requests.md]
```

> What this context's features guarantee, one chapter per feature. Each
> requirement is one SHALL sentence with the scenarios that prove it.

## Archiving a repository

```meta
type: requirements
related: [.devbook/domain/repositories/features.md#archiving-a-repository, .devbook/domain/repositories/domain.md#archived-repository, .devbook/architecture/adr/0102-the-repository-registry-accounts-credentials-archive-renames-and-pull-requests.md]
```

> The requirements of an [archived repository](domain.md#archived-repository):
> what stops reading it as active work, what keeps working, and what Unarchive
> brings back (local ADR 0102). The rules the registry itself holds are
> [its invariants](domain.invariants.md#repository-registry).

### Requirement: Archive and Unarchive are offered on the repository's row

```meta
type: requirement
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.SettingsRepositoryArchiveTests.Archiving_a_repository_keeps_its_row_marks_it_archived_and_offers_Unarchive, seam:dotnet:Backlog.Desktop.UI.UnitTests.SettingsRepositoryArchiveTests.The_last_active_repository_cannot_be_archived_and_says_one_must_stay_active]
```

The system SHALL offer Archive on the row of an active repository and Unarchive on the row of an archived one, in the repository list in Settings.

#### Scenario: Archiving a retired repository

Proved by: scenarios.md#the-repository-reads-archived

#### Scenario: The last active repository

- **Given** `backlog` is the only active repository
- **When** the person opens the row of `backlog`
- **Then** Archive is unavailable
- **And** the row says one repository must stay active

### Requirement: Archiving is suggested and never inferred

```meta
type: requirement
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.SettingsRepositoryArchiveTests.A_repository_GitHub_reports_archived_suggests_Archive_and_stays_active, seam:dotnet:Backlog.Desktop.UI.UnitTests.SettingsRepositoryArchiveTests.A_repository_GitHub_cannot_find_says_so_and_suggests_Archive, unit:dotnet:Backlog.Infrastructure.GitHub.UnitTests.GitHubRepositoryStateTests]
```

The system SHALL suggest Archive on a repository's row when GitHub reports the repository archived or cannot find it, and leave the repository active until the person chooses Archive.

#### Scenario: GitHub reports the repository archived

- **Given** `budgetbeheer` is active and GitHub reports it archived
- **When** the person opens the repository list
- **Then** the row of `budgetbeheer` suggests Archive
- **And** the repository is still active

#### Scenario: GitHub cannot find the repository

- **Given** `budgetbeheer` is active and every GitHub read of it answers not found
- **When** the person opens the repository list
- **Then** the row of `budgetbeheer` says GitHub cannot find it and suggests Archive

### Requirement: GitHub reads skip an archived repository

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Repositories.UnitTests.UI.PullRequests.PullRequestsPaneTests.An_archived_repository_is_not_read_and_names_no_failure, seam:dotnet:Backlog.Desktop.UI.UnitTests.WorkInProgressReaderTests.A_link_into_an_archived_repository_is_read_again_once_it_is_unarchived]
```

The system SHALL read nothing from GitHub for an archived repository in the Pull requests pane, the Goals view or the dashboard's activity, and report no failure for it there.

#### Scenario: The Pull requests pane refreshes

- **Given** `budgetbeheer` is archived and GitHub cannot find it
- **When** the person refreshes the Pull requests pane
- **Then** no line reads "Couldn't read innovadis-dev/Budgetbeheer"
- **And** the pull requests of the active repositories are listed

#### Scenario: The Goals view refreshes

- **Given** `budgetbeheer` is archived and GitHub cannot find it
- **And** a goal holds one of its pull requests
- **When** the Goals view refreshes
- **Then** it reads no pull requests of `budgetbeheer` and reports no failure for it

### Requirement: Pickers and the scope hide an archived repository

```meta
type: requirement
related: [.devbook/domain/work/features.task.md#search-filter-and-organize, .devbook/domain/work/features.task.md#board-view]
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.HomeRepositoryScopeTests.An_archived_repository_has_no_scope_chip_while_show_archived_is_off, seam:dotnet:Backlog.Desktop.UI.UnitTests.HomeRepositoryScopeTests.Turning_show_archived_on_offers_the_archived_repository_marked_and_remembers_it, seam:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.TasksArchivedRepositoryTests]
```

The system SHALL hide, while show archived is off, an archived repository from the scope, the Board's columns and every picker, and a task naming only archived repositories from the task list and Calendar.

#### Scenario: The repository scope

Proved by: scenarios.md#its-chip-leaves-the-scope

#### Scenario: Show archived is on

Proved by: scenarios.md#show-archived-offers-it-marked-archived

#### Scenario: The Board by repository

- **Given** an open task filed against `budgetbeheer`, which is archived
- **And** show archived is off
- **When** the person lays the Board out by repository
- **Then** no column is titled `budgetbeheer`
- **And** the task is in no other column

#### Scenario: The task list and the Calendar

- **Given** a dated task filed only against archived `budgetbeheer`
- **And** another also filed against `backlog`, with show archived off
- **When** the person opens the task list and the Calendar
- **Then** only the second is listed
- **And** show archived on brings the first back to both

### Requirement: Show archived is remembered on this device

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.ShowArchivedRepositoriesTests, seam:dotnet:Backlog.Desktop.UI.UnitTests.HomeRepositoryScopeTests.Show_archived_left_on_comes_back_on_with_a_fresh_shell]
```

The system SHALL remember whether show archived is on for this device, and not carry the choice to another device.

#### Scenario: A restart

- **Given** the person turned show archived on
- **When** the app is opened afresh on the same device
- **Then** show archived is still on

#### Scenario: A paired device

- **Given** the person turned show archived on, on one device
- **When** a paired device opens the app
- **Then** show archived there is as that device left it

### Requirement: A remembered scope drops an archived repository

```meta
type: requirement
related: [.devbook/domain/work/features.task.md#search-filter-and-organize]
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.HomeRepositoryScopeTests.A_remembered_scope_drops_a_repository_archived_since_while_show_archived_is_off, seam:dotnet:Backlog.Desktop.UI.UnitTests.HomeRepositoryScopeTests.A_remembered_scope_keeps_an_archived_repository_while_show_archived_is_on]
```

The system SHALL drop an archived repository from a remembered scope when the scope comes back while show archived is off.

#### Scenario: The repository was archived since

- **Given** the remembered scope is `backlog` and `budgetbeheer`
- **And** `budgetbeheer` has been archived since
- **When** the shell is opened afresh with show archived off
- **Then** `backlog` alone is pressed

#### Scenario: Show archived is on

- **Given** the remembered scope is `backlog` and `budgetbeheer`
- **And** `budgetbeheer` is archived
- **When** the shell is opened afresh with show archived on
- **Then** `backlog` and `budgetbeheer` are both pressed

### Requirement: An archived repository's linked tasks stop syncing

```meta
type: requirement
related: [.devbook/domain/work/features.task.md#linked-tasks, .devbook/domain/work/domain.md#connected-target, .devbook/architecture/adr/0096-entry-text-import-and-the-roadmap.md]
tests: [seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.LinkedTasks.LinkedTaskSyncWorkerTests.A_tick_skips_a_target_whose_repository_is_archived_until_it_is_unarchived, seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.LinkedTasks.SyncLinkedTasksTests.A_target_whose_repository_is_archived_is_paused_with_no_fetch_and_nothing_written]
```

The system SHALL not sync a [Connected Target](../work/domain.md#connected-target) while the repository it is filed under is archived, and leave the target's settings and its enabled state as they were.

#### Scenario: The sync interval passes

- **Given** an enabled Connected Target filed under `budgetbeheer`, which is archived
- **When** its sync interval passes
- **Then** no sync runs
- **And** its linked tasks stay as they were

#### Scenario: The target's settings

- **Given** an enabled Connected Target filed under `budgetbeheer`
- **When** the person archives `budgetbeheer`
- **Then** the target is still enabled in its settings
- **And** every other setting is unchanged

### Requirement: Archiving offers to move or drop the open tasks

```meta
type: requirement
related: [.devbook/domain/work/domain.task.md#task-status]
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.SettingsRepositoryArchiveTests.Archiving_asks_about_the_open_tasks_and_moving_them_files_them_under_the_other_repository, seam:dotnet:Backlog.Desktop.UI.UnitTests.SettingsRepositoryArchiveTests.The_open_tasks_can_only_move_to_another_active_repository, seam:dotnet:Backlog.Desktop.UI.UnitTests.SettingsRepositoryArchiveTests.Archiving_and_dropping_the_open_tasks_drops_them_and_archives, seam:dotnet:Backlog.Desktop.UI.UnitTests.SettingsRepositoryArchiveTests.Keeping_the_open_tasks_archives_and_the_archived_row_offers_the_choice_later, seam:dotnet:Backlog.Desktop.UI.UnitTests.SettingsRepositoryArchiveTests.A_refused_move_leaves_the_repository_active_and_says_why, seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.RefileRepositoryTasksTests]
```

The system SHALL offer, on archiving and afterwards from the archived row, to move a repository's open tasks to another active repository or drop them, and keep it active when that is refused.

#### Scenario: Moving the open tasks

- **Given** `budgetbeheer` has three open tasks and `backlog` is active
- **When** the person archives `budgetbeheer` and chooses to move its open tasks to `backlog`
- **Then** the three tasks are filed against `backlog`
- **And** `budgetbeheer` is archived

#### Scenario: Dropping the open tasks

- **Given** `budgetbeheer` has three open tasks
- **When** the person archives `budgetbeheer` and chooses to drop its open tasks
- **Then** each of the three takes the `archived` [Task Status](../work/domain.task.md#task-status)
- **And** each stays filed against `budgetbeheer`, none deleted

#### Scenario: Keeping the open tasks

- **Given** `budgetbeheer` has three open tasks
- **When** the person archives `budgetbeheer` and declines both
- **Then** the three tasks are unchanged
- **And** the archived row offers the same choice later

#### Scenario: Only an active repository takes them

- **Given** `budgetbeheer` has open tasks, `backlog` is active and `old` is archived
- **When** the person archives `budgetbeheer` and chooses where to move its open tasks
- **Then** `backlog` is offered and `old` is not

#### Scenario: The tasks cannot be refiled

- **Given** `budgetbeheer` has open tasks
- **And** the tasks cannot be refiled
- **When** the person archives `budgetbeheer` and chooses to move or drop its open tasks
- **Then** `budgetbeheer` stays active
- **And** the dialog says the tasks could not be refiled

### Requirement: The roadmap keeps an archived repository's past in view

```meta
type: requirement
related: [.devbook/domain/work/features.plan.md#reading-the-plan-by-repository]
tests: [unit:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapPlanViewArchivedTests.Finished_work_in_the_drawn_window_draws_the_archived_band_marked_archived, unit:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapPlanViewArchivedTests.Finished_work_before_the_drawn_window_draws_no_band_until_the_window_reaches_back_to_it, seam:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapBandArchivedTests.Finished_work_in_the_drawn_window, seam:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapBandArchivedTests.Finished_work_before_the_drawn_window]
```

The system SHALL draw an archived repository's band, greyed, tagged Archived, with only its finished work, while the drawn window, which the rest of the plan sets rather than the scroll, holds some of it.

#### Scenario: Finished work in the drawn window

- **Given** archived `budgetbeheer` finished work last month
- **And** the drawn window reaches back to last month, with show archived off
- **When** the person reads the roadmap
- **Then** a greyed band tagged Archived shows the finished work of `budgetbeheer`

#### Scenario: Finished work before the drawn window

- **Given** `budgetbeheer` is archived and all its finished work lies before the drawn window
- **When** the person reads the roadmap
- **Then** no band of `budgetbeheer` is drawn
- **And** once the plan widens the window back to that work, the band is drawn

### Requirement: The roadmap hides an archived repository's open work

```meta
type: requirement
related: [.devbook/domain/work/features.plan.md#reading-the-plan-by-repository]
tests: [unit:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapPlanViewArchivedTests.Open_work_of_an_archived_repository_is_drawn_in_no_band_and_not_under_no_repository, unit:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapPlanViewArchivedTests.Show_archived_draws_the_whole_band_with_its_open_work, seam:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapBandArchivedTests.Show_archived_on_draws_the_whole_band_greyed_and_tagged_archived]
```

The system SHALL hide the open work that names only an archived repository while show archived is off, and never draw it in the No repository band.

#### Scenario: Show archived is off

- **Given** open work names only `budgetbeheer`, which is archived
- **And** show archived is off
- **When** the person reads the roadmap
- **Then** the open work is drawn in no band
- **And** the No repository band does not hold it

#### Scenario: Show archived is on

- **Given** open work names only `budgetbeheer`, which is archived
- **When** the person turns show archived on
- **Then** the band of `budgetbeheer` is drawn whole, greyed and tagged Archived, with its open work in it

### Requirement: Finished work of an archived repository still counts

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.Work.UnitTests.Services.RoadmapCompletedWorkTests.Archiving_a_repository_leaves_the_work_counted_over_a_past_range_unchanged, seam:dotnet:Backlog.Modules.Work.UnitTests.Services.RoadmapCompletedWorkTests.Pace_after_archiving]
```

The system SHALL count the finished work of an archived repository toward history and pace, as it counted while the repository was active.

#### Scenario: Pace after archiving

- **Given** `budgetbeheer` finished work last month
- **When** the person archives `budgetbeheer`
- **Then** the history and the pace computed over last month are unchanged

### Requirement: An archived repository's devbook is read-only

```meta
type: requirement
related: [.devbook/domain/devbook/features.md#area-selection-and-scope, .devbook/domain/devbook/features.md#the-devbook-on-the-repositorys-latest-version, .devbook/architecture/adr/0089-devbook-knowledge-where-it-is-read-from-indexed-and-annotated.md]
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.Arc42DevbookPanelTests.An_archived_repositorys_chapter_reads_with_no_edit_and_no_remark, integration:dotnet:Backlog.Desktop.UI.UnitTests.Arc42DevbookPanelTests.Unarchiving_gives_the_chapter_its_edit_and_its_remarks_back, seam:dotnet:Backlog.Desktop.UI.UnitTests.DevbookUpdateServiceTests.An_archived_repositorys_clone_is_not_offered_an_update_until_it_is_unarchived, integration:dotnet:Backlog.Modules.Devbook.UnitTests.FileSystem.DevbookFolderSourceBranchTests.An_archived_repositorys_clone_reads_and_is_not_editable_until_it_is_unarchived]
```

The system SHALL open the devbook of an archived repository for reading only, with no edit, no remark and no offer to bring its clone up to date.

#### Scenario: A clone of an archived repository

Proved by: scenarios.md#its-devbook-reads-without-remarks

#### Scenario: Unarchived again

Proved by: scenarios.md#unarchived-its-devbook-takes-remarks-again

### Requirement: No devbook snapshot is fetched for an archived repository

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Devbook.UnitTests.FileSystem.DevbookFolderSourceBranchTests.Preparing_an_archived_repositorys_snapshot_fetches_nothing, integration:dotnet:Backlog.Modules.Devbook.UnitTests.FileSystem.DevbookFolderSourceBranchTests.An_archived_repositorys_snapshot_is_served_as_it_is_and_nothing_is_fetched, integration:dotnet:Backlog.Modules.Devbook.UnitTests.FileSystem.DevbookFolderSourceBranchTests.An_archived_repository_with_no_snapshot_says_it_is_archived_and_fetches_nothing]
```

The system SHALL fetch no devbook snapshot of an archived repository on its own.

#### Scenario: The app starts

- **Given** `budgetbeheer` is archived and has no local clone
- **When** the app starts and refreshes the devbook snapshots
- **Then** no snapshot of `budgetbeheer` is fetched
- **And** its last snapshot stays readable

### Requirement: Remarks are not written into an archived devbook

```meta
type: requirement
related: [.devbook/architecture/adr/0087-multi-device-sync-the-replica-its-documents-and-its-identity.md]
tests: [seam:dotnet:Backlog.Modules.Devbook.UnitTests.Mcp.ResolveAnnotationTests.A_note_on_an_archived_repository_is_refused, seam:dotnet:Backlog.Modules.Devbook.UnitTests.Mcp.DevbookToolsTests.Annotations_of_an_archived_repository_still_list_and_say_it_is_archived, seam:dotnet:Backlog.Modules.Devbook.UnitTests.Mcp.DecisionToolsTests.An_archived_repositorys_notes_are_listed_and_never_written, seam:dotnet:Backlog.Desktop.UI.UnitTests.DevbookRemarkControlsTests.An_archived_repository_binds_no_reply]
```

The system SHALL refuse to write, post or resolve a remark on an archived repository's devbook, whether the handle-remarks skill or the MCP `resolve_annotation`, `devbook_post_note` or `devbook_resolve_note` tool asks.

#### Scenario: A remark waits on an archived devbook

- **Given** `budgetbeheer` is archived and a remark on one of its chapters is unresolved
- **When** the person asks the skill to handle the remarks of `budgetbeheer`
- **Then** the skill writes nothing and says the repository is archived

#### Scenario: An agent resolves a remark over MCP

- **Given** `budgetbeheer` is archived and a remark on one of its chapters is unresolved
- **When** an agent calls `resolve_annotation` for that remark
- **Then** the call is refused with `repository.archived`
- **And** the remark stays unresolved
- **And** `list_annotations` still lists it, saying the repository is archived

#### Scenario: An agent posts a note over MCP

- **Given** `budgetbeheer` is archived with an open remark on a change proposal
- **When** an agent calls `devbook_post_note` or `devbook_resolve_note` on it
- **Then** each call is refused with `repository.archived`
- **And** the remark stays as it was
- **And** `devbook_list_notes` still lists it

### Requirement: The devbook import skips an archived repository

```meta
type: requirement
related: [.devbook/domain/repositories/features.md#archiving-a-repository]
tests: seam:dotnet:Backlog.Desktop.UI.UnitTests.DevbookImportWorkerTests.Archived_repositories_and_the_brain_are_never_read
```

The system SHALL not read an archived repository's devbook when it imports the registered repositories' devbooks, and add no remark or state for it.

#### Scenario: The app imports the devbooks

- **Given** `budgetbeheer` is archived
- **And** its default branch holds an open review note and a `planned` debt record
- **When** the app imports the devbooks of the registered repositories
- **Then** the devbook of `budgetbeheer` is not read
- **And** no remark or state is added for it

### Requirement: Subject state is not set on an archived devbook

```meta
type: requirement
related: [.devbook/domain/devbook/domain.md#subject-state, .devbook/architecture/adr/0089-devbook-knowledge-where-it-is-read-from-indexed-and-annotated.md, .devbook/architecture/adr/0102-the-repository-registry-accounts-credentials-archive-renames-and-pull-requests.md]
tests: [seam:dotnet:Backlog.Modules.Devbook.UnitTests.Mcp.DecisionToolsTests.An_archived_repository_is_read_and_never_written, seam:dotnet:Backlog.Modules.Devbook.UnitTests.Mcp.DecisionToolsTests.An_archived_outcome_is_answered_as_repository_archived, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookReadOnlyBranchTests.A_subject_state_on_an_archived_repository_is_refused_and_nothing_is_kept, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPanelsReadOnlyBranchTests.The_arc42_panel_shows_a_debt_records_state_read_only_on_an_archived_repository]
```

The system SHALL show the workflow state of an archived repository's decision and debt records without offering to change it, and the MCP state tools SHALL refuse to set, approve or accept its subjects.

#### Scenario: A debt record on an archived devbook

- **Given** `budgetbeheer` is archived
- **And** one of its debt records was `planned` before the archive
- **When** the person opens that record
- **Then** it shows `planned`
- **And** no state is offered to pick

#### Scenario: An agent sets a state over MCP

- **Given** `budgetbeheer` is archived
- **And** one of its debt records is `planned`
- **When** an agent calls `devbook_set_state` to set it to `resolved`
- **Then** the call is refused with `repository.archived`
- **And** the record stays `planned`
- **And** `devbook_get_state` still answers `planned`

### Requirement: Filing under an archived repository keeps it archived

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.ImportPlanTests.An_import_naming_an_archived_repository_files_under_it_leaves_it_archived_and_reports_it, seam:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.ImportPlanDialogRoadmapTests.An_import_filed_under_an_archived_repository_says_it_stays_archived]
```

The system SHALL file an imported or triaged item that names an archived repository under that repository, leave the repository archived, and say so in the import report.

#### Scenario: An import names the repository

- **Given** `budgetbeheer` is archived
- **When** the person imports a plan whose entries name `budgetbeheer`
- **Then** the entries are filed under `budgetbeheer`
- **And** it stays archived
- **And** the report says it is archived

### Requirement: Unarchive restores everything

```meta
type: requirement
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.SettingsRepositoryArchiveTests.Unarchiving_brings_the_repository_back_and_offers_Archive_again, seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.LinkedTasks.SyncLinkedTasksTests.Unarchiving_the_repository_resumes_the_sync, seam:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapBandArchivedTests.Unarchiving_the_repository_brings_its_band_back_as_an_active_one, integration:dotnet:Backlog.Desktop.UI.UnitTests.Arc42DevbookPanelTests.Unarchiving_gives_the_chapter_its_edit_and_its_remarks_back, seam:dotnet:Backlog.Desktop.UI.UnitTests.WorkInProgressReaderTests.A_link_into_an_archived_repository_is_read_again_once_it_is_unarchived]
```

The system SHALL return an unarchived repository to every place it held while active, with the settings, tasks and linked-task targets it had when it was archived.

#### Scenario: Unarchiving

- **Given** `budgetbeheer` was archived with an enabled Connected Target and a chip in the remembered scope
- **When** the person unarchives it
- **Then** its chip, Board column, pickers, GitHub reads and roadmap band come back
- **And** its Connected Target syncs again

### Requirement: Archived travels to a paired device

```meta
type: requirement
related: [.devbook/architecture/adr/0088-what-rides-the-task-feed.md]
tests: integration:dotnet:Backlog.Modules.Repositories.UnitTests.Sync.GitHubSettingsReplicationTests.An_archive_and_its_unarchive_on_one_device_reach_the_other
```

The system SHALL carry whether a repository is archived to every paired device with the repository registry.

#### Scenario: Archived on one device

- **Given** two paired devices both register `budgetbeheer`
- **When** the person archives `budgetbeheer` on the first
- **Then** after the next sync the second device reads `budgetbeheer` as archived

## Evidence source

```meta
type: requirements
related: [.devbook/domain/repositories/features.md#repository-devbook-folder-settings, .devbook/architecture/adr/0088-what-rides-the-task-feed.md]
```

> Where a repository's published evidence is read from: a branch and the folder
> inside it, set on the repository's card in Settings. That setting is the default
> branch's. A pull request's evidence is always read from its own branch,
> `evidence/<branch-slug>`, and a stage's screenshots from there too when the
> named branch does not hold them.

### Requirement: The evidence branch defaults to evidence/main

```meta
type: requirement
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.SettingsEvidenceSourceTests.A_repository_nobody_configured_shows_the_default_ref, integration:dotnet:Backlog.Modules.Devbook.UnitTests.FileSystem.DevbookFolderSourceBranchTests.The_evidence_ref_is_fetched_on_demand_and_names_its_commit]
```

The system SHALL read a repository's evidence from `evidence/main` until the person names another branch.

#### Scenario: A repository nobody configured

- **Given** `backlog` has no evidence source set
- **When** the person opens its card in Settings
- **Then** the evidence branch reads `evidence/main`
- **And** the viewers read the runs published there

### Requirement: The viewers read the named branch and folder

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Devbook.UnitTests.FileSystem.DevbookFolderSourceBranchTests.A_repository_that_names_an_evidence_ref_is_read_from_it, integration:dotnet:Backlog.Modules.Devbook.UnitTests.FileSystem.DevbookFolderSourceBranchTests.A_prefix_reads_only_the_runs_under_it, integration:dotnet:Backlog.Modules.Devbook.UnitTests.FileSystem.DevbookFolderSourceBranchTests.A_changed_source_is_read_at_the_next_ask, seam:dotnet:Backlog.Desktop.UI.UnitTests.SettingsEvidenceSourceTests.Leaving_the_fields_saves_the_ref_and_the_folder]
```

The system SHALL read a repository's journey runs and trace table only from the evidence branch it names, under the folder it names when it names one, from the next read after the setting changes.

#### Scenario: A folder inside the branch

- **Given** `backlog`'s evidence branch holds runs under `main/` and under `release/`
- **When** the person sets the evidence folder to `main`
- **Then** the Devbook viewer reads only the runs under `main/`

### Requirement: An empty evidence branch turns the source off

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Devbook.UnitTests.FileSystem.DevbookFolderSourceBranchTests.An_empty_evidence_ref_turns_the_source_off, integration:dotnet:Backlog.Modules.Devbook.UnitTests.FileSystem.DevbookFolderSourceBranchTests.An_evidence_source_turned_off_reads_no_branch_evidence, seam:dotnet:Backlog.Desktop.UI.UnitTests.SettingsEvidenceSourceTests.Emptying_the_ref_turns_the_source_off_and_the_default_typed_out_is_no_choice, unit:dotnet:Backlog.Infrastructure.GitHub.UnitTests.EvidenceSourceSettingsTests.An_empty_ref_is_kept_as_empty_and_turns_the_source_off]
```

The system SHALL read no published evidence for a repository whose evidence branch is empty, a feature branch's included, and SHALL not ask GitHub for it.

#### Scenario: Turning the source off

- **Given** `backlog` reads its runs from `evidence/main`
- **When** the person empties its evidence branch
- **Then** the Devbook viewer reads only the runs committed beside the chapters
- **And** no evidence fetch is made

### Requirement: A branch or folder git would not take is refused

```meta
type: requirement
related: [.devbook/domain/repositories/domain.invariants.md#invariant-an-evidence-source-git-would-not-take-is-never-saved]
tests: seam:dotnet:Backlog.Desktop.UI.UnitTests.SettingsEvidenceSourceTests.A_ref_git_would_not_take_is_refused_under_the_field_and_nothing_saved
```

The system SHALL refuse an evidence branch with a space, a leading dash or a `..`, and a folder that climbs out of the branch, say why under the field, and save neither.

#### Scenario: A branch with a space

- **Given** `backlog` reads its runs from `evidence/main`
- **When** the person types `evidence main` and leaves the field
- **Then** the field says it is not a branch name git would take
- **And** `evidence/main` is still read

### Requirement: The evidence source travels to a paired device

```meta
type: requirement
related: [.devbook/architecture/adr/0088-what-rides-the-task-feed.md, .devbook/domain/repositories/domain.invariants.md#invariant-every-other-registry-edit-keeps-the-evidence-source]
tests: integration:dotnet:Backlog.Infrastructure.GitHub.UnitTests.EvidenceSourceSettingsTests.The_source_travels_to_a_paired_device_in_the_registry_document
```

The system SHALL carry a repository's evidence source to every paired device with the repository registry.

#### Scenario: Set on one device

- **Given** two paired devices both register `backlog`
- **When** the person turns `backlog`'s evidence source off on the first
- **Then** after the next sync the second device reads no published evidence for `backlog`

### Requirement: A pull request with published evidence wears the evidence chip

```meta
type: requirement
related: [.devbook/domain/repositories/features.md#the-detail-panel-of-a-pull-request]
tests: [seam:dotnet:Backlog.Modules.Repositories.UnitTests.UI.PullRequests.PullRequestsPaneTests.A_branch_with_published_evidence_wears_the_chip_and_its_detail_draws_the_frames, seam:dotnet:Backlog.Modules.Repositories.UnitTests.UI.PullRequests.PullRequestsPaneTests.Without_a_manifest_reader_no_row_wears_the_chip, unit:dotnet:Backlog.Modules.Sessions.UnitTests.DeliveryRunEvidenceFramesTests.A_branch_s_evidence_is_read_from_its_own_evidence_ref_from_the_index_alone, unit:dotnet:Backlog.Modules.Sessions.UnitTests.DeliveryRunEvidenceFramesTests.A_branch_with_no_published_manifest_has_no_evidence, unit:dotnet:Backlog.Modules.Sessions.UnitTests.DeliveryRunEvidenceFramesTests.A_branch_s_frames_come_from_its_latest_run_failures_first, unit:dotnet:Backlog.Modules.Sessions.UnitTests.DeliveryRunEvidenceFramesTests.A_manifest_naming_another_branch_is_not_this_branch_s, unit:dotnet:Backlog.Modules.Sessions.UnitTests.DeliveryRunEvidenceFramesTests.A_branch_s_frames_stop_at_six_and_skip_what_lies_outside_the_evidence, integration:dotnet:Backlog.Modules.Devbook.UnitTests.FileSystem.DevbookFolderSourceBranchTests.A_branch_evidence_ref_is_read_whole_beside_the_configured_one, integration:dotnet:Backlog.Modules.Devbook.UnitTests.FileSystem.DevbookFolderSourceBranchTests.The_configured_and_a_branch_evidence_ref_are_cached_apart, integration:dotnet:Backlog.Modules.Devbook.UnitTests.FileSystem.DevbookFolderSourceBranchTests.A_branch_evidence_ref_that_lands_announces_nothing, integration:dotnet:Backlog.Modules.Devbook.UnitTests.FileSystem.DevbookFolderSourceBranchTests.An_archived_repository_s_branch_evidence_is_served_as_it_is]
```

The system SHALL show an Evidence chip on a pull request's row only when its branch's own `evidence/<branch-slug>` holds a published manifest, and draw that branch's latest frames in its detail, failures first, at most six.

#### Scenario: A branch that published a run

- **Given** `backlog` holds the branch `evidence/claude-guest-checkout`
- **And** its `3f9c2e1/manifest.json` lists a failed frame and a passed one
- **When** the pull request from `claude/guest-checkout` is listed and picked
- **Then** its row wears the Evidence chip
- **And** its detail shows the failed frame first

#### Scenario: A branch that published nothing

- **Given** `backlog` holds no branch `evidence/claude-other`
- **When** the pull request from `claude/other` is listed
- **Then** its row wears no Evidence chip
- **And** its detail shows no evidence

### Requirement: A branch's evidence is found by either slug

```meta
type: requirement
related: [.devbook/domain/repositories/features.md#the-detail-panel-of-a-pull-request]
tests: [unit:dotnet:Backlog.Modules.Sessions.UnitTests.DeliveryRunEvidenceFramesTests.A_branch_s_evidence_ref_is_found_by_either_slug, unit:dotnet:Backlog.Modules.Sessions.UnitTests.DeliveryRunEvidenceFramesTests.A_branch_s_evidence_refs_are_its_slugs_canonical_first, seam:dotnet:Backlog.Modules.Sessions.UnitTests.DeliveryRunEvidenceFramesTests.A_branch_with_an_underscore]
```

The system SHALL read a branch's evidence under its slug, lower-cased with each run outside `a-z0-9` one dash, and, where that differs other than in case, also under the branch with only its slashes as dashes.

#### Scenario: A branch with an underscore

- **Given** `backlog` holds `evidence/claude-guest_checkout` and no `evidence/claude-guest-checkout`
- **When** the pull request from `claude/guest_checkout` is listed
- **Then** its row wears the Evidence chip

### Requirement: A feature branch's evidence is never read from the Settings source

```meta
type: requirement
related: [.devbook/domain/repositories/features.md#the-detail-panel-of-a-pull-request]
tests: [unit:dotnet:Backlog.Modules.Sessions.UnitTests.DeliveryRunEvidenceFramesTests.A_branch_folder_on_the_configured_evidence_ref_is_no_branch_s_evidence, integration:dotnet:Backlog.Modules.Devbook.UnitTests.FileSystem.DevbookFolderSourceBranchTests.The_configured_evidence_ref_is_no_branch_s]
```

The system SHALL never read a pull request branch's evidence from the evidence branch and folder set in Settings.

#### Scenario: A branch folder on the configured evidence branch

- **Given** `backlog`'s `evidence/main` holds `branches/claude-guest-checkout/abc1234/manifest.json`
- **And** no branch `evidence/claude-guest-checkout` exists
- **When** the pull request from `claude/guest-checkout` is listed
- **Then** it has no published evidence

### Requirement: A missing evidence branch is asked for at most once per ten minutes

```meta
type: requirement
related: [.devbook/domain/repositories/features.md#the-detail-panel-of-a-pull-request]
tests: integration:dotnet:Backlog.Modules.Devbook.UnitTests.FileSystem.DevbookFolderSourceBranchTests.A_missing_branch_evidence_ref_is_asked_for_once_per_interval
```

The system SHALL ask GitHub for each spelling of a pull request branch's evidence branch at most once per ten minutes while it does not exist.

#### Scenario: Listed again within ten minutes

- **Given** `backlog` holds no branch `evidence/claude-other`
- **When** the pull request from `claude/other` is listed three times within ten minutes
- **Then** GitHub was asked for `evidence/claude-other` once

## Pull request status

```meta
type: requirements
related: [.devbook/domain/repositories/features.md#pull-request-status, .devbook/domain/work/requirements.goals.md#pull-request-status]
```

> The checks and approvals marks of the [pull request status](domain.md#pull-request-status)
> this context publishes. They moved here from Goals with the status itself (local
> [ADR 0102](../../architecture/adr/0102-the-repository-registry-accounts-credentials-archive-renames-and-pull-requests.md#9-repositories-owns-pull-request-state-and-publishes-one-contract)).
> What Work promises about a goal's rows is in
> [its requirements](../work/requirements.goals.md#pull-request-status).

### Requirement: A pull request row shows its checks as passed over total

```meta
type: requirement
tests: [unit:dotnet:Backlog.UI.Components.UnitTests.PullRequestStatusModelTests.Every_check_passed_reads_passed_and_14_of_14, unit:dotnet:Backlog.UI.Components.UnitTests.PullRequestStatusModelTests.Checks_still_running_read_running_and_9_of_14, unit:dotnet:Backlog.UI.Components.UnitTests.PullRequestStatusModelTests.One_failed_check_reads_failing_even_while_others_run, unit:dotnet:Backlog.UI.Components.UnitTests.PullRequestStatusModelTests.One_failure_among_twelve_passed_reads_1_of_13_failing, unit:dotnet:Backlog.UI.Components.UnitTests.PullRequestStatusTests.A_running_or_failing_check_draws_its_own_glyph, seam:dotnet:Backlog.Modules.Repositories.UnitTests.UI.PullRequests.PullRequestsPaneTests.The_row_carries_the_status_line_and_the_review_is_said_in_the_detail]
```

The system SHALL show on every open pull request row an icon and its checks as `passed/total`, in a running variant while a check runs and a failing variant once one fails.

#### Scenario: Every check passed

- **Given** #1341 has 14 checks, all passed
- **When** its row is drawn
- **Then** it shows the passed icon and `14/14`

#### Scenario: Checks still running

- **Given** #1358 has 14 checks, 9 passed and 5 running
- **When** its row is drawn
- **Then** it shows the running icon and `9/14`

#### Scenario: A failing check

- **Given** #1344 has 14 checks, 2 passed, one failed and 11 still running
- **When** its row is drawn
- **Then** it shows the failing icon and `2/14`
- **And** a screen reader hears "1 of 14 checks failing", the failed count over the total

### Requirement: A pull request row shows approvals over required

```meta
type: requirement
tests: [unit:dotnet:Backlog.UI.Components.UnitTests.PullRequestStatusModelTests.One_of_two_approvals_is_short, unit:dotnet:Backlog.UI.Components.UnitTests.PullRequestStatusModelTests.No_required_total_shows_the_received_count_alone, unit:dotnet:Backlog.Infrastructure.GitHub.UnitTests.GitHubClientRequiredApprovalCountTests.A_ruleset_pull_request_rule_gives_its_count, unit:dotnet:Backlog.Infrastructure.GitHub.UnitTests.GitHubClientRequiredApprovalCountTests.The_larger_of_the_protection_rule_and_every_ruleset_rule_is_required, unit:dotnet:Backlog.Infrastructure.GitHub.UnitTests.GitHubClientRequiredApprovalCountTests.A_base_branch_with_no_rule_has_no_required_total, seam:dotnet:Backlog.Modules.Repositories.UnitTests.UI.PullRequests.PullRequestsPaneTests.The_row_reads_its_base_branchs_required_approvals_into_a_verdict]
```

The system SHALL show an icon and `approvals/required` on every open pull request row, with required the larger of the base branch's protection rule and rulesets' pull request rules, and none where no rule asks.

#### Scenario: One of two approvals

- **Given** #1341 has one approval and its base branch `main` requires two
- **When** its row is drawn
- **Then** it shows the approvals icon and `1/2`

#### Scenario: A ruleset asks for the approval

- **Given** #1350's base branch has no protection rule and a ruleset whose pull request rule requires one approval
- **When** its row is drawn
- **Then** required is 1

#### Scenario: No rule asks for an approval

- **Given** #1358's base branch `main` has a ruleset that requires status checks and no review
- **When** its status is read
- **Then** it has no required total
- **And** its approvals still count the ones received

### Requirement: Checks and approvals are named for screen readers only

```meta
type: requirement
tests: [unit:dotnet:Backlog.UI.Components.UnitTests.PullRequestStatusTests.The_visible_text_holds_counts_and_a_screen_reader_hears_the_words, seam:dotnet:Backlog.Mobile.UI.UnitTests.GoalScreenTests.The_items_sit_under_plan_tasks_and_pull_requests]
```

The system SHALL name the checks and approvals marks with the words "checks" and "approvals" in their accessible labels and not in their visible text.

#### Scenario: Read by a screen reader

- **Given** #1341's row shows `14/14` and `1/2`
- **When** a screen reader reads the row
- **Then** it hears "14 of 14 checks passed" and "1 of 2 approvals"
- **And** the visible text holds neither word

### Requirement: A pull request asking for your review says so

```meta
type: requirement
tests: [unit:dotnet:Backlog.Infrastructure.GitHub.UnitTests.GitHubClientPullRequestFactsTests.A_pending_request_naming_the_viewer_is_a_request_for_their_review, seam:dotnet:Backlog.Modules.Work.UnitTests.Goals.FileSystem.RepositoriesGoalPullRequestsTests.The_repository_is_archived, unit:dotnet:Backlog.UI.Components.UnitTests.PullRequestStatusModelTests.Your_review_shows_on_an_open_or_draft_pull_request_that_asks_for_it, unit:dotnet:Backlog.UI.Components.UnitTests.PullRequestStatusTests.A_pull_request_asking_for_your_review_ends_on_your_review_after_the_approvals, seam:dotnet:Backlog.Modules.Repositories.UnitTests.UI.PullRequests.PullRequestsPaneTests.The_viewer_is_asked, seam:dotnet:Backlog.Modules.Repositories.UnitTests.UI.PullRequests.PullRequestsPaneTests.Only_a_team_or_another_person_is_asked, seam:dotnet:Backlog.Modules.Repositories.UnitTests.UI.PullRequests.PullRequestsPaneTests.The_pull_request_has_merged]
```

The system SHALL end an open or draft pull request's marks with "your review" only when a pending review request names the viewer directly, not a team, and its repository is not archived.

#### Scenario: The viewer is asked

- **Given** #1363 is open and a pending review request names the viewer
- **When** its row is drawn
- **Then** it ends on "your review" after the approvals mark
- **And** a screen reader hears "your review is requested"

#### Scenario: Only a team or another person is asked

- **Given** #1350 is open and its pending review requests name a team and another person
- **When** its row is drawn
- **Then** it shows no "your review"

#### Scenario: The pull request has merged

- **Given** #1355 merged while its review request named the viewer
- **When** its row is drawn
- **Then** it reads "merged" and shows no "your review"

#### Scenario: The repository is archived

- **Given** an open pull request asking for the viewer's review sits in an archived repository
- **When** its status is read
- **Then** it asks for no review

### Requirement: Checks that have not run draw no checks mark

```meta
type: requirement
tests: seam:dotnet:Backlog.Modules.Repositories.UnitTests.UI.PullRequests.PullRequestsPaneTests.No_check_has_run_yet
```

The system SHALL draw no checks mark on an open pull request row while no check has run on its head commit.

#### Scenario: No check has run yet

- **Given** #1370 is open and no check has run on its head commit
- **When** its row is drawn
- **Then** it shows the approvals mark and no checks mark

### Requirement: A merged pull request reads merged instead of its marks

```meta
type: requirement
tests: seam:dotnet:Backlog.Modules.Repositories.UnitTests.UI.PullRequests.PullRequestsPaneTests.A_merged_pull_request
```

The system SHALL show "merged" in place of the checks and approvals marks on a merged pull request's row.

#### Scenario: A merged pull request

- **Given** #1355 merged with 14 of 14 checks passed
- **When** its row is drawn
- **Then** it reads "merged" and shows neither mark

### Requirement: Unreadable branch rules leave the approvals received

```meta
type: requirement
tests: seam:dotnet:Backlog.Modules.Repositories.UnitTests.UI.PullRequests.PullRequestsPaneTests.Rules_hidden_from_the_reader
```

The system SHALL show only the approvals received, neither short nor met, on a pull request row whose base branch's rules GitHub will not show.

#### Scenario: Rules hidden from the reader

- **Given** #1372 has one approval
- **And** GitHub will not show the reader the rules of its base branch `release`
- **When** its row is drawn
- **Then** the approvals mark reads `1` with no required total

### Requirement: A linked pull request outside the open list shows its recorded state

```meta
type: requirement
tests: seam:dotnet:Backlog.Desktop.UI.UnitTests.LinkedWorkSectionTests.A_linked_pull_request_that_merged
```

The system SHALL show a task's linked pull request that the open list does not hold by the state the task list recorded, without checks or approvals marks.

#### Scenario: A linked pull request that merged

- **Given** a task links #1301, which merged and is not in the open list
- **When** the task's side panel is drawn
- **Then** the card for #1301 shows its recorded state and no marks

## Pull request readiness

```meta
type: requirements
related: [.devbook/domain/repositories/features.md#pull-request-readiness, .devbook/domain/repositories/domain.md#readiness-verdict, .devbook/domain/repositories/domain.md#stack-parent]
```

> What the pull requests pane promises: its rows, filters and lanes, the
> [readiness verdict](domain.md#readiness-verdict) each row gives, its detail
> panel, and Re-run failed.

### Requirement: A row shows what the pull request is and what it waits on

```meta
type: requirement
tests: seam:dotnet:Backlog.Modules.Repositories.UnitTests.UI.PullRequests.PullRequestsPaneTests.A_pull_request_behind_its_base
```

The system SHALL show on each pane row the repository's identity edge, the number, the verdict chip, the title, the head branch, how long ago it was updated, and its status marks.

#### Scenario: A pull request behind its base

- **Given** #1341 in `backlog` is Behind and was updated two hours ago
- **When** the pane lists it
- **Then** its row shows `backlog`'s edge, 1341, the Behind chip, its title, its head branch, "2 hours ago" and its marks

### Requirement: Mine narrows to the reader's own pull requests

```meta
type: requirement
tests: seam:dotnet:Backlog.Modules.Repositories.UnitTests.UI.PullRequests.PullRequestsPaneTests.Choosing_Mine
```

The system SHALL list under Mine only the reader's own pull requests and those related to one of the reader's tasks.

#### Scenario: Choosing Mine

- **Given** #1341 is the reader's, #1350 is linked to the reader's task and #1358 is neither
- **When** the reader chooses Mine
- **Then** the list shows #1341 and #1350 only

### Requirement: A label filter lets through only its labels

```meta
type: requirement
tests: seam:dotnet:Backlog.Modules.Repositories.UnitTests.UI.PullRequests.PullRequestsPaneTests.A_repository_filtering_on_a_label
```

The system SHALL list only the pull requests carrying one of a repository's filter labels when that repository sets a label filter in Settings.

#### Scenario: A repository filtering on a label

- **Given** `backlog` filters on the label `ready`
- **And** #1341 carries `ready` while #1350 carries no label
- **When** the pane lists `backlog`
- **Then** it shows #1341 and not #1350

### Requirement: A pinned pull request stays in view

```meta
type: requirement
tests: seam:dotnet:Backlog.Modules.Repositories.UnitTests.UI.PullRequests.PullRequestsPaneTests.A_pinned_pull_request_merges
```

The system SHALL keep a pinned pull request in a Pinned group at the top of the list, past every filter and lane, until it is unpinned, even after it merges or closes.

#### Scenario: A pinned pull request merges

- **Given** #1341 is pinned and has merged
- **When** the reader presses the Needs you tile
- **Then** #1341 still shows in the Pinned group

### Requirement: A pin is read outside the registry and the scope

```meta
type: requirement
related: [.devbook/domain/repositories/requirements.md#requirement-github-reads-skip-an-archived-repository]
tests: [seam:dotnet:Backlog.Modules.Repositories.UnitTests.UI.PullRequests.PullRequestsPaneTests.A_pin_in_a_repository_no_longer_registered, seam:dotnet:Backlog.Modules.Repositories.UnitTests.UI.PullRequests.PullRequestsPaneTests.A_pin_outside_the_scope, seam:dotnet:Backlog.Modules.Repositories.UnitTests.UI.PullRequests.PullRequestsPaneTests.A_pin_in_an_archived_repository]
```

The system SHALL read a pinned pull request by its repository's `owner/name` even when that repository is unregistered or out of scope, unless the repository is [archived](domain.md#archived-repository).

#### Scenario: A pin in a repository no longer registered

- **Given** #7 in `octo/retired` is pinned
- **And** `octo/retired` is no longer registered
- **When** the pane is drawn
- **Then** #7 shows in the Pinned group

#### Scenario: A pin outside the scope

- **Given** #2 in `backlog` is pinned and has merged
- **And** the scope is `almanac`
- **When** the pane is drawn
- **Then** #2 shows in the Pinned group

#### Scenario: A pin in an archived repository

- **Given** #7 in `budgetbeheer` is pinned and `budgetbeheer` is archived
- **When** the pane is first drawn
- **Then** #7 is not read from GitHub
- **And** no line says `budgetbeheer` could not be read

### Requirement: A stacked pull request names the one it waits on

```meta
type: requirement
tests: seam:dotnet:Backlog.Modules.Repositories.UnitTests.UI.PullRequests.PullRequestsPaneTests.A_pinned_stack
```

The system SHALL indent a stacked pull request and name its [stack parent](domain.md#stack-parent), in the Pinned group as in the list.

#### Scenario: A pinned stack

- **Given** #1350 is stacked on #1341 and both are pinned
- **When** the pane is drawn
- **Then** #1350 is indented in the Pinned group and names #1341

### Requirement: Lane counts match the list

```meta
type: requirement
tests: seam:dotnet:Backlog.Modules.Repositories.UnitTests.UI.PullRequests.PullRequestsPaneTests.Mine_and_Needs_you
```

The system SHALL count each lane tile over the rows the other filters leave, so a pressed tile lists every pull request it counted.

#### Scenario: Mine and Needs you

- **Given** Mine is chosen and two of the reader's pull requests have conflicts
- **When** the reader presses Needs you
- **Then** the tile reads 2 and the list shows those two besides any pinned one

### Requirement: One lane is pressed at a time

```meta
type: requirement
tests: seam:dotnet:Backlog.Modules.Repositories.UnitTests.UI.PullRequests.PullRequestsPaneTests.Pressing_a_tile_twice
```

The system SHALL narrow the list to the lane last pressed, and widen it to every lane when that tile is pressed again.

#### Scenario: Pressing a tile twice

- **Given** Needs you is pressed
- **When** the reader presses Waiting twice
- **Then** the list shows every lane's pull requests

### Requirement: Recently merged has no lane tiles

```meta
type: requirement
tests: seam:dotnet:Backlog.Modules.Repositories.UnitTests.UI.PullRequests.PullRequestsPaneTests.Opening_Recently_merged
```

The system SHALL show no lane tiles in the Recently merged view, because a merged pull request is in no lane.

#### Scenario: Opening Recently merged

- **Given** #1355 merged yesterday
- **When** the reader opens Recently merged
- **Then** #1355 is listed and no lane tile shows

### Requirement: A failed check or a change request decides at once

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Repositories.UnitTests.UI.PullRequests.PullRequestsPaneTests.One_failure_among_running_checks, seam:dotnet:Backlog.Modules.Repositories.UnitTests.UI.PullRequests.PullRequestsPaneTests.Changes_requested_where_no_review_is_required]
```

The system SHALL give Failing checks while other checks still run, and Changes requested even where the repository asks for no review.

#### Scenario: One failure among running checks

- **Given** #1344 has one failed check and 11 still running
- **When** its verdict is given
- **Then** it is Failing checks

#### Scenario: Changes requested where no review is required

- **Given** `backlog` requires no review
- **And** a reviewer requested changes on #1350
- **When** its verdict is given
- **Then** it is Changes requested

### Requirement: Ready waits on GitHub's mergeable answer

```meta
type: requirement
tests: seam:dotnet:Backlog.Modules.Repositories.UnitTests.UI.PullRequests.PullRequestsPaneTests.Not_yet_mergeable
```

The system SHALL offer Merge when ready instead of Merge on a Ready pull request that GitHub still reports not mergeable.

#### Scenario: Not yet mergeable

- **Given** #1341 is Ready and GitHub reports it not mergeable
- **When** the reader picks it
- **Then** its banner offers Merge when ready and not Merge

### Requirement: Behind a base that does not require it is still Ready

```meta
type: requirement
tests: seam:dotnet:Backlog.Modules.Repositories.UnitTests.UI.PullRequests.PullRequestsPaneTests.Three_commits_behind
```

The system SHALL give Ready to a pull request behind a base that does not require an up-to-date branch, with a reason naming how many commits behind it is.

#### Scenario: Three commits behind

- **Given** `backlog` does not require an up-to-date branch
- **And** #1341 is 3 commits behind with everything else met
- **When** its verdict is given
- **Then** it is Ready with a reason naming 3 commits that the base does not require

### Requirement: The first row shown is picked by default

```meta
type: requirement
tests: seam:dotnet:Backlog.Modules.Repositories.UnitTests.UI.PullRequests.PullRequestsPaneTests.A_lane_hides_the_pick
```

The system SHALL show in the detail panel the first row the list shows until the reader picks another, and return to it when the filters hide the pick.

#### Scenario: A lane hides the pick

- **Given** the reader picked #1350
- **When** a pressed lane hides #1350
- **Then** the panel shows the first row the list still shows

### Requirement: An auto-merge GitHub holds can be cancelled

```meta
type: requirement
tests: seam:dotnet:Backlog.Modules.Repositories.UnitTests.UI.PullRequests.PullRequestsPaneTests.A_draft_with_an_auto_merge
```

The system SHALL offer in the banner to cancel an auto-merge GitHub holds for the pull request, beside the acts of its verdict.

#### Scenario: A draft with an auto-merge

- **Given** GitHub holds an auto-merge for #1341, whose verdict is Draft
- **When** the reader picks it
- **Then** the banner offers Ready for review and Cancel auto-merge

### Requirement: The mergeable line names conflicts without counting files

```meta
type: requirement
tests: seam:dotnet:Backlog.Modules.Repositories.UnitTests.UI.PullRequests.PullRequestsPaneTests.Conflicts_in_three_files
```

The system SHALL say on the mergeable line only whether the pull request has conflicts, without a count of conflicted files.

#### Scenario: Conflicts in three files

- **Given** #1350 has conflicts in three files
- **When** the reader picks it
- **Then** the mergeable line says it has conflicts and gives no number of files

### Requirement: Checks are listed failures first

```meta
type: requirement
tests: seam:dotnet:Backlog.Modules.Repositories.UnitTests.UI.PullRequests.PullRequestsPaneTests.Fourteen_checks
```

The system SHALL list a pull request's checks in the detail panel with failures first, then the running ones, showing six and counting the rest.

#### Scenario: Fourteen checks

- **Given** #1344 has 14 checks, one failed and 11 running
- **When** the reader picks it
- **Then** the failed check leads six listed checks
- **And** the other eight are counted

### Requirement: A failure past the first fifty checks is found

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Repositories.UnitTests.UI.PullRequests.PullRequestsPaneTests.The_seventieth_check_failed, seam:dotnet:Backlog.Infrastructure.GitHub.UnitTests.GitHubClientHeadChecksTests.The_seventieth_check_failed]
```

The system SHALL read every check of the head commit when its counts report a failed check past the first fifty listed.

#### Scenario: The seventieth check failed

- **Given** #1380's head commit has 80 checks and its only failure is the 70th
- **When** the pane lists it
- **Then** its verdict is Failing checks and the failed check is listed first

### Requirement: A pull request from a fork has no behind count

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Repositories.UnitTests.UI.PullRequests.PullRequestsPaneTests.A_fork_s_pull_request, seam:dotnet:Backlog.Infrastructure.GitHub.UnitTests.GitHubClientHeadChecksTests.A_fork_s_pull_request]
```

The system SHALL show no count of commits behind its base for a pull request from a fork.

#### Scenario: A fork's pull request

- **Given** #1390 comes from a fork of `backlog`
- **When** the reader picks it
- **Then** its up to date line gives no count of commits behind

### Requirement: Re-run failed asks every failed workflow run once

```meta
type: requirement
related: [.devbook/domain/repositories/features.md#re-run-failed]
tests: seam:dotnet:Backlog.Modules.Repositories.UnitTests.UI.PullRequests.PullRequestsPaneTests.GitHub_refuses_one_run
```

The system SHALL ask each workflow run behind a failed check to re-run once, go on to the rest when GitHub refuses one, and say how many started again.

#### Scenario: GitHub refuses one run

- **Given** #1344's failed checks belong to three workflow runs
- **And** GitHub refuses to re-run one of them
- **When** the reader chooses Re-run failed
- **Then** the other two start again and a toast says how many did

## Following a repository rename

```meta
type: requirements
related: [.devbook/domain/repositories/features.md#following-a-repository-rename, .devbook/domain/repositories/domain.md#rename-record, .devbook/architecture/adr/0102-the-repository-registry-accounts-credentials-archive-renames-and-pull-requests.md]
```

> What a rename and a merge promise. Which alias a rename takes is
> [an invariant of the registry](domain.invariants.md#invariant-a-rename-relabels-only-an-alias-that-is-still-its-old-name).

### Requirement: A rename re-points what was filed against the old name

```meta
type: requirement
tests: seam:dotnet:Backlog.Desktop.UI.UnitTests.SettingsRepositoryRenameTests.Renaming_a_repository
```

The system SHALL re-point every entry and inbox item naming a renamed repository's old owner and name to the new one, and keep the repository's settings under the new name.

#### Scenario: Renaming a repository

- **Given** `me/old` has a clone directory and two entries filed against it
- **When** the person renames it to `me/new` on its row
- **Then** both entries name `me/new`
- **And** the clone directory is kept

### Requirement: A name changed in the list is a removal beside a new repository

```meta
type: requirement
tests: seam:dotnet:Backlog.Desktop.UI.UnitTests.SettingsRepositoryRenameTests.Editing_the_name_in_the_list
```

The system SHALL read an owner or name changed in the repository list as a removed repository beside a new one, say so, and point at the rename.

#### Scenario: Editing the name in the list

- **Given** `me/old` is registered with an alias of its own
- **When** the person changes its name to `me/new` in the list
- **Then** the list says this removes `me/old` and adds `me/new`
- **And** it points at the rename

### Requirement: An inbox item's routing record stays as written

```meta
type: requirement
tests: seam:dotnet:Backlog.Modules.Inbox.UnitTests.InboxRenameRepositoryTests.A_routed_item
```

The system SHALL leave an inbox item's record of where it was routed as written when the repository it names is renamed.

#### Scenario: A routed item

- **Given** an inbox item was routed to `me/old`
- **When** `me/old` is renamed to `me/new`
- **Then** the item names `me/new`
- **And** its routing record still names `me/old`

### Requirement: The list reports what a rename did

```meta
type: requirement
tests: seam:dotnet:Backlog.Desktop.UI.UnitTests.SettingsRepositoryRenameTests.Folding_a_placeholder
```

The system SHALL say on the kept repository's card whether a rename renamed or merged, and how many entries and inbox items followed.

#### Scenario: Folding a placeholder

- **Given** a placeholder `me/app` holds three entries and `org/app` is registered
- **When** the person renames `me/app` to `org/app`
- **Then** the card of `org/app` says it merged
- **And** it says three entries followed

### Requirement: A rename to no new coordinate is refused

```meta
type: requirement
tests: seam:dotnet:Backlog.Desktop.UI.UnitTests.SettingsRepositoryRenameTests.A_name_without_an_owner
```

The system SHALL refuse a rename whose new name is not an owner and name, or is the name the repository already has.

#### Scenario: A name without an owner

- **Given** `me/old` is registered
- **When** the person renames it to `old`
- **Then** the rename is refused
- **And** `me/old` keeps its name

## Repository identity colour

```meta
type: requirements
related: [.devbook/domain/repositories/features.md#repository-identity-colour, .devbook/design/color-scheme.md#band-identity-tokens]
```

> Where a repository's identity colour shows, and how it is placed when nobody
> chose one.

### Requirement: A repository wears its colour everywhere it shows

```meta
type: requirement
tests: seam:dotnet:Backlog.Desktop.UI.UnitTests.LinkedWorkSectionTests.A_task_and_its_session
```

The system SHALL draw a repository's identity colour on the repository filter, its plans, the tasks filed against it and their agent sessions, and its sessions' rows in the Sessions area.

#### Scenario: A task and its session

- **Given** `backlog` has the second identity colour
- **When** a task filed against `backlog` and its session are shown
- **Then** both wear the second identity colour

### Requirement: A colour nobody chose is placed automatically

```meta
type: requirement
tests: seam:dotnet:Backlog.Desktop.UI.UnitTests.SettingsRepositoryColourTests.Stepping_over_a_given_colour
```

The system SHALL give a repository with no chosen colour an identity colour by its position in the registry, stepping over colours other repositories were given and wrapping past the end of the set.

#### Scenario: Stepping over a given colour

- **Given** `app` was given the first identity colour
- **And** `web`, first in the registry, has no chosen colour
- **When** the colours are placed
- **Then** `web` takes the second identity colour

### Requirement: Giving a colour back restores the automatic one

```meta
type: requirement
tests: seam:dotnet:Backlog.Desktop.UI.UnitTests.SettingsRepositoryColourTests.Giving_the_choice_back
```

The system SHALL return a repository whose chosen colour is given back to its automatic placement rather than leaving it without a colour.

#### Scenario: Giving the choice back

- **Given** `web` was given the third identity colour
- **When** the person gives the choice back
- **Then** `web` takes its automatic colour again

## Repository devbook folder settings

```meta
type: requirements
related: [.devbook/domain/repositories/features.md#repository-devbook-folder-settings, .devbook/domain/devbook/requirements.md#repository-devbook-areas]
```

> Which devbook folders a repository is read with. The review folders' rules are
> [Devbook's](../devbook/requirements.md#repository-devbook-areas); the evidence
> source has [its own chapter](#evidence-source).

### Requirement: An unreadable devbook folder says why

```meta
type: requirement
tests: seam:dotnet:Backlog.Desktop.UI.UnitTests.SettingsDevbookFolderStatusTests.A_location_the_clone_lacks
```

The system SHALL say, for a devbook folder it cannot read, whether the folder is switched off or its location is missing from the clone or branch it reads.

#### Scenario: A location the clone lacks

- **Given** `backlog`'s domain folder points at `docs/domain`, which its clone lacks
- **When** the person opens its card
- **Then** the folder's line says its location is missing
