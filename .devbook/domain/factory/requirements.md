# Requirements

```meta
type: requirements
related: [.devbook/domain/factory/features.md]
```

> What the Factory's features guarantee, one chapter per feature. Each requirement is
> one SHALL sentence with the scenarios that prove it, each named after its test.

## Factory map

```meta
type: requirements
related: [.devbook/domain/factory/features.md#factory-map]
```

> What the person sees when the Factory tab opens on a repository, and what opens it.

### Requirement: The Factory is the Devbook's last tab

```meta
type: requirement
related: [.devbook/architecture/adr/0094-agent-sessions-requests-dispatch-questions-loops-and-limits.md#23-the-factory-tab-is-one-page-per-repository]
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookSuppliedTabTests.Factory_is_the_last_tab_while_its_flag_is_on, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookSuppliedTabTests.Switching_the_flag_off_removes_the_tab]
```

The system SHALL show Factory as the Devbook's last tab while the `factory` flag is on.

#### Scenario: Factory is the last tab while its flag is on

- **Given** a repository with every area and Quality offered
- **When** the Devbook opens on it
- **Then** Factory comes after Quality

#### Scenario: Switching the flag off removes the tab

- **Given** the Factory tab is open
- **When** the person switches the flag off
- **Then** the tab goes at once
- **And** the Devbook's first tab is selected

### Requirement: The Factory page has no header option of its own

```meta
type: requirement
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.TakeoverSurfaceRegistrationTests.Factory_is_no_surface_of_its_own]
```

The system SHALL offer no header option for the Factory page.

#### Scenario: Factory is no surface of its own

- **Given** the app has registered the surfaces its header offers
- **When** the header lists them
- **Then** Factory is not among them

### Requirement: The page follows the Devbook's repository

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookSuppliedTabTests.The_page_follows_the_panes_repository]
```

The system SHALL show the configuration of the repository the Devbook shows, also where a link's scope differs from the window's.

#### Scenario: The page follows the panes repository

- **Given** a window scoped to one repository
- **When** the Devbook opens on another repository's scope
- **Then** the Factory tab shows that other repository

### Requirement: The source picker does not move the page

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneSourceStatusTests.The_source_picker_leaves_the_factory_page_alone, seam:dotnet:Backlog.Modules.Factory.UnitTests.FactorySurfaceTests.The_page_says_the_source_picker_does_not_apply]
```

The system SHALL read the configuration from the clone, else the default branch, whatever the Devbook's source picker says, and say so on the page.

#### Scenario: The source picker leaves the factory page alone

- **Given** the Factory tab reads the clone
- **When** the reader picks the default branch as the Devbook's source
- **Then** the page still shows the clone's configuration

#### Scenario: The page says the source picker does not apply

- **Given** a repository that commits a factory configuration
- **When** the person opens its Factory tab
- **Then** a line beside the source says the picker does not change it

### Requirement: An older Factory link opens the tab

```meta
type: requirement
related: [.devbook/architecture/adr/0098-the-desktop-shell-stack-view-switch-and-windows.md#4-the-shells-choices-are-stored-as-surface-ids-and-older-names-still-read]
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.SurfaceWindowTests.The_older_factory_address_opens_the_tab, integration:dotnet:Backlog.Desktop.UI.UnitTests.SurfaceWindowTests.The_older_factory_address_without_a_repository_asks_for_one_and_then_shows_the_tab, integration:dotnet:Backlog.Desktop.UI.UnitTests.HomeDevbookPaneTests.The_older_factory_id_opens_a_devbook_window_on_the_tab_and_leaves_the_board, seam:dotnet:Backlog.Desktop.UI.UnitTests.BacklogLinkActivationTests.An_older_factory_link_opens_the_devbook_tab, seam:dotnet:Backlog.Infrastructure.Mcp.UnitTests.WindowToolsTests.The_older_factory_id_answers_the_devbook_link]
```

The system SHALL, while the `factory` flag is on, open a new Devbook window on the Factory tab wherever the older id `factory` is followed, and ask for a repository first when none is named.

#### Scenario: The older factory address opens the tab

- **Given** the `factory` flag is on
- **When** a window opens on `/window/factory` with a repository as scope
- **Then** it shows the Devbook on that repository's Factory tab

#### Scenario: The older factory address without a repository asks for one and then shows the tab

- **Given** the `factory` flag is on
- **And** a window opened on `/window/factory` with no scope
- **When** the person picks a repository in it
- **Then** it shows that repository's Factory tab

#### Scenario: An older factory link opens the devbook tab

- **Given** the `factory` flag is on
- **When** the person follows `backlog://window/factory`
- **Then** a new Devbook window opens for the Factory tab

#### Scenario: The older factory id opens a devbook window on the tab and leaves the board

- **Given** the main window shows the Board
- **When** a jump there names the older id
- **Then** a new Devbook window opens for the Factory tab
- **And** the Board still shows

#### Scenario: The older factory id answers the devbook link

- **Given** the `factory` flag is on
- **When** an agent calls `open_window` for `factory`
- **Then** the answered link names the Devbook with `tab=factory`

### Requirement: An older Factory link on the Brain opens the Brain

```meta
type: requirement
related: [.devbook/architecture/adr/0098-the-desktop-shell-stack-view-switch-and-windows.md#4-the-shells-choices-are-stored-as-surface-ids-and-older-names-still-read]
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.SurfaceWindowTests.An_older_factory_link_on_the_Brain_opens_the_Brain, seam:dotnet:Backlog.Infrastructure.Mcp.UnitTests.WindowToolsTests.An_older_factory_link_on_the_Brain_opens_the_Brain]
```

The system SHALL open the Brain, without a Factory tab, for an older Factory link where the Devbook would show the Brain.

#### Scenario: An older factory link on the Brain opens the Brain

- **Given** the `factory` flag is on
- **When** an older Factory link opens with the Brain as scope
- **Then** the Brain shows without a Factory tab

### Requirement: A last screen left on the Factory page opens the last main view

```meta
type: requirement
related: [.devbook/architecture/adr/0098-the-desktop-shell-stack-view-switch-and-windows.md#4-the-shells-choices-are-stored-as-surface-ids-and-older-names-still-read, .devbook/domain/work/requirements.task.md#requirement-a-remembered-devbook-screen-opens-the-last-main-view]
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.HomeWorkspaceSurfaceTests.The_Devbook_was_on_screen_last, integration:dotnet:Backlog.Desktop.UI.UnitTests.HomeWorkspaceSurfaceTests.Back_from_registering_the_ghosts_alias_scopes_the_shell_to_it_and_the_atlas_follows]
```

The system SHALL open the main window on its last main view where it was left on the older Factory page, and return the Atlas opened over that page there too.

#### Scenario: The Devbook was on screen last

- **Given** the shell was last left on the older Factory page, over the Board
- **When** the app starts
- **Then** the Board shows

### Requirement: A window left on the Factory page reopens on the tab

```meta
type: requirement
related: [.devbook/architecture/adr/0098-the-desktop-shell-stack-view-switch-and-windows.md#4-the-shells-choices-are-stored-as-surface-ids-and-older-names-still-read, .devbook/architecture/adr/0098-the-desktop-shell-stack-view-switch-and-windows.md#7-each-window-keeps-its-own-view-state-and-a-window-reopens-only-when-remembered]
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.ShellWindowReopenPlanTests.A_window_remembered_as_factory_reopens_on_the_tab]
```

The system SHALL reopen a remembered window left on the older Factory page as a Devbook window on the Factory tab, while the `factory` flag is on.

#### Scenario: A window remembered as factory reopens on the tab

- **Given** a remembered window that showed the older Factory page
- **When** the app starts
- **Then** the window reopens on the Factory tab at its own bounds

### Requirement: With the flag off an older Factory link opens nothing

```meta
type: requirement
related: [.devbook/architecture/adr/0098-the-desktop-shell-stack-view-switch-and-windows.md#4-the-shells-choices-are-stored-as-surface-ids-and-older-names-still-read]
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.SurfaceWindowTests.The_older_factory_address_is_not_available_while_its_flag_is_off, seam:dotnet:Backlog.Desktop.UI.UnitTests.ShellWindowReopenPlanTests.A_window_remembered_as_factory_is_dropped_while_its_flag_is_off]
```

The system SHALL treat `factory` as an id no surface offers while the `factory` flag is off.

#### Scenario: The older factory address is not available while its flag is off

- **Given** the `factory` flag is off
- **When** a window opens on `/window/factory`
- **Then** it says the surface is not available

#### Scenario: A window remembered as factory is dropped while its flag is off

- **Given** a remembered window that showed the older Factory page
- **When** the app starts with the flag off
- **Then** the window does not reopen

### Requirement: The older Factory id is not stored again

```meta
type: requirement
related: [.devbook/architecture/adr/0098-the-desktop-shell-stack-view-switch-and-windows.md#7-each-window-keeps-its-own-view-state-and-a-window-reopens-only-when-remembered]
tests: [integration:dotnet:Backlog.Infrastructure.FileSystem.UnitTests.ShellWindowStoreTests.Older_factory_entries_are_dropped_and_the_window_is_kept, integration:dotnet:Backlog.Infrastructure.FileSystem.UnitTests.ShellWindowStoreTests.A_factory_window_is_given_no_bounds_and_no_pin_again]
```

The system SHALL store no window bounds or kept-on-top mark under the older id `factory`.

#### Scenario: Older factory entries are dropped and the window is kept

- **Given** stored bounds, a kept-on-top mark and a remembered window, all under `factory`
- **When** the window state is read
- **Then** only the remembered window is kept, with its own bounds

#### Scenario: A factory window is given no bounds and no pin again

- **Given** window state without a `factory` entry
- **When** bounds and a kept-on-top mark are set for `factory`
- **Then** neither is written

### Requirement: The map names where the configuration was read

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Factory.UnitTests.FactorySurfaceTests.The_committed_file_is_drawn_with_where_and_at_what_commit_it_was_read, seam:dotnet:Backlog.Modules.Factory.UnitTests.FactorySurfaceTests.A_file_read_from_the_default_branch_says_so]
```

The system SHALL draw a repository's committed factory configuration with its source, the clone or the default branch, and the commit it was read at.

#### Scenario: The committed file is drawn with where and at what commit it was read

- **Given** a repository whose clone commits a factory configuration
- **When** the person opens its Factory tab
- **Then** the map draws it with the clone and the commit named in the header

#### Scenario: A file read from the default branch says so

- **Given** a repository with no clone on this machine
- **When** its file is read from the default branch on GitHub
- **Then** the header says the default branch

### Requirement: A repository without the file draws the built-in order

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Factory.UnitTests.FactoryConfigurationsTests.A_repository_that_commits_no_file_draws_the_built_in_order]
```

The system SHALL draw the built-in order for a repository that commits no factory configuration.

#### Scenario: A repository that commits no file draws the built-in order

- **Given** a repository whose clone holds no factory configuration
- **When** the configuration is read
- **Then** the read answers the built-in order with no source

### Requirement: An unreadable source is said

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Factory.UnitTests.FactorySurfaceTests.A_file_neither_source_could_read_is_said_and_draws_nothing]
```

The system SHALL say that the configuration could not be read, and draw no lanes, when neither the clone nor GitHub answers.

#### Scenario: A file neither source could read is said and draws nothing

- **Given** a repository whose clone and default branch both fail to read
- **When** the person opens its Factory tab
- **Then** the tab says the file could not be read with no map drawn

### Requirement: Show for target marks the gates that do not apply

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Factory.UnitTests.FactoryMapPanelsTests.Show_for_target_marks_a_default_branch_gate_skipped_on_a_sub_branch]
```

The system SHALL mark Skipped every gate whose condition does not match the target branch the person types.

#### Scenario: Show for target marks a default branch gate skipped on a sub branch

- **Given** a gate limited to the default branch
- **When** the person types a branch other than the default in Show for target
- **Then** that gate reads Skipped

### Requirement: The figures read against their limits

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Factory.UnitTests.FactoryMapPanelsTests.The_four_figures_read_against_their_limits_and_an_unread_one_is_unknown, seam:dotnet:Backlog.Desktop.UI.UnitTests.ShellFactoryReadsTests.A_run_nobody_closed_is_no_agent_working]
related: [.devbook/domain/sessions/domain.md#capacity-reading, .devbook/domain/sessions/domain.md#run-attachment]
```

The system SHALL show today's tokens, the sessions working on a run under way, the blocked runs in a row and the open pull requests against their limits, and a figure it cannot read as unknown.

#### Scenario: The four figures read against their limits and an unread one is unknown

- **Given** a repository whose open pull requests cannot be counted
- **When** the map shows its figures
- **Then** that figure reads unknown beside the three it read

#### Scenario: A run nobody closed is no agent working

- **Given** a working session's run and three runs left in progress by sessions no longer working
- **When** the map shows its figures
- **Then** one agent is working

### Requirement: The settings panel stays as the person left it

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Factory.UnitTests.FactoryPanelCollapseTests.Collapsing_hides_the_panel_gives_the_map_the_width_and_is_remembered]
```

The system SHALL remember on this device whether the person collapsed the settings panel.

#### Scenario: Collapsing hides the panel gives the map the width and is remembered

- **Given** the settings panel is open
- **When** the person collapses it
- **Then** the map takes the full width with the choice kept for the next visit

## Editing the configuration

```meta
type: requirements
related: [.devbook/domain/factory/features.md#editing-the-configuration, .devbook/domain/factory/domain.md#pending-pull-request, .devbook/domain/factory/domain.md#draft]
```

> What happens to an edit: proposed, committed onto the pending pull request, or kept
> as a draft. An edit no save has written yet is no draft: it stays with its window.

### Requirement: A passing edit is proposed as a pull request

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Factory.UnitTests.FactoryConfigurationsTests.A_passing_edit_opens_a_pull_request_from_its_own_branch]
```

The system SHALL propose an edit the checker passes as a pull request from a new branch, while no pull request is pending for the repository.

#### Scenario: A passing edit opens a pull request from its own branch

- **Given** a repository with no pending pull request
- **When** the person saves an edit that passes the checker
- **Then** a pull request opens from a new factory branch

### Requirement: A later edit goes onto the pending pull request

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Factory.UnitTests.FactoryConfigurationsTests.A_later_passing_edit_is_committed_onto_the_pending_pull_requests_branch]
```

The system SHALL commit a passing edit onto the pending pull request's branch instead of opening another.

#### Scenario: A later passing edit is committed onto the pending pull requests branch

- **Given** a repository with a pending pull request
- **When** the person saves another passing edit
- **Then** the edit is committed onto that pull request's branch

### Requirement: An edit the checker refuses stays a draft

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Factory.UnitTests.FactoryConfigurationsTests.An_invalid_edit_stays_a_draft_and_the_file_stays_what_runs_follow, seam:dotnet:Backlog.Modules.Factory.UnitTests.FactoryConfigurationsTests.An_edit_that_fails_the_checker_is_never_committed_and_never_reaches_github]
```

The system SHALL keep an edit that trips a refusal as a draft on this device, and never send it to GitHub.

#### Scenario: An invalid edit stays a draft and the file stays what runs follow

- **Given** a repository that commits a factory configuration
- **When** the person saves an edit that trips a refusal
- **Then** the edit is kept as a draft while runs follow the committed file

#### Scenario: An edit that fails the checker is never committed and never reaches github

- **Given** a repository with a pending pull request
- **When** the person saves an edit that trips a refusal
- **Then** nothing is committed onto that pull request

### Requirement: An edit no pull request can carry stays a draft

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Factory.UnitTests.FactoryConfigurationsTests.A_pull_request_github_refuses_keeps_the_edit_as_a_draft_in_its_words]
```

The system SHALL keep a passing edit as a draft, with GitHub's reason, when GitHub refuses its pull request.

#### Scenario: A pull request github refuses keeps the edit as a draft in its words

- **Given** GitHub refuses to open the pull request
- **When** the person saves a passing edit
- **Then** the edit is kept as a draft with GitHub's words

### Requirement: An edit the file already holds clears the draft

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Factory.UnitTests.FactoryConfigurationsTests.An_edit_the_file_already_holds_clears_the_draft_whatever_its_layout]
```

The system SHALL clear the draft, and propose nothing, when an edit equals what the repository already commits.

#### Scenario: An edit the file already holds clears the draft whatever its layout

- **Given** a repository with a draft kept on this device
- **When** the person saves the committed configuration laid out differently
- **Then** the draft is cleared with no pull request opened

### Requirement: A save outlives the page

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Factory.UnitTests.FactorySurfaceReturnTests.The_page_opened_during_a_save_shows_the_edit_being_saved, seam:dotnet:Backlog.Modules.Factory.UnitTests.FactorySurfaceReturnTests.The_page_opened_during_a_save_shows_its_pull_request_once_it_is_open, seam:dotnet:Backlog.Modules.Factory.UnitTests.FactorySurfaceReturnTests.An_edit_made_on_return_keeps_the_edit_still_being_saved, seam:dotnet:Backlog.Modules.Factory.UnitTests.FactorySurfaceReturnTests.An_edit_still_being_typed_when_the_page_was_left_is_shown_on_return]
```

The system SHALL finish saving an edit after the person leaves the Factory tab, and show that edit when they return to it in the same window.

#### Scenario: The page opened during a save shows the edit being saved

- **Given** the person left the tab during a save
- **When** they return before it ends
- **Then** the map shows the edit as being saved

#### Scenario: The page opened during a save shows its pull request once it is open

- **Given** the person returned to the tab during a save
- **When** the save ends
- **Then** the tab names the edit's pull request

#### Scenario: An edit made on return keeps the edit still being saved

- **Given** the person returned to the tab during a save
- **When** they edit another step
- **Then** both edits are proposed

#### Scenario: An edit still being typed when the page was left is shown on return

- **Given** an edit typed in a field that still has the focus
- **When** the person leaves the tab and returns
- **Then** the map shows the edit

### Requirement: An edit that could not be saved is kept with its reason

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Factory.UnitTests.FactorySurfaceReturnTests.A_save_that_fails_once_the_page_is_back_keeps_the_edit_and_says_so, seam:dotnet:Backlog.Modules.Factory.UnitTests.FactorySurfaceReturnTests.A_save_that_failed_while_the_page_was_away_keeps_the_edit_and_says_so, seam:dotnet:Backlog.Modules.Factory.UnitTests.FactorySurfaceReturnTests.An_edit_too_large_to_save_is_kept_on_return_and_said, seam:dotnet:Backlog.Modules.Factory.UnitTests.FactorySurfaceReturnTests.The_next_edit_after_a_failed_save_writes_the_failed_one_too]
```

The system SHALL keep an edit whose save failed on the map of its window, with the reason, until a later save writes it or the person discards it.

#### Scenario: A save that fails once the page is back keeps the edit and says so

- **Given** the person returned to the tab during a save
- **When** the save fails
- **Then** the edit stays on the map with the reason

#### Scenario: A save that failed while the page was away keeps the edit and says so

- **Given** a save that failed after the person left the tab
- **When** they return
- **Then** the edit is on the map with the reason

#### Scenario: An edit too large to save is kept on return and said

- **Given** an edit larger than a draft may hold, waiting to be saved
- **When** the person returns to the tab
- **Then** the edit is on the map with that reason

#### Scenario: The next edit after a failed save writes the failed one too

- **Given** an edit whose save failed
- **When** the person makes another edit
- **Then** both edits are proposed

### Requirement: A slow save says so

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Factory.UnitTests.FactorySurfaceReturnTests.A_left_save_that_takes_long_is_said_until_it_ends, seam:dotnet:Backlog.Modules.Factory.UnitTests.FactorySurfaceReturnTests.A_slow_save_on_the_open_page_says_so_until_it_ends]
```

The system SHALL say that a save takes longer than it should once it has run for five seconds, until the newest edit is saved or fails to save.

#### Scenario: A left save that takes long is said until it ends

- **Given** the person returned to the tab during a save
- **When** the save has run for five seconds
- **Then** the tab says it takes long until the edit is saved

#### Scenario: A slow save on the open page says so until it ends

- **Given** the person stayed on the tab during a save
- **When** the save has run for five seconds
- **Then** the tab says it takes long until the edit is saved

### Requirement: Discarding the draft keeps the pending pull request

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Factory.UnitTests.FactoryConfigurationsTests.Discarding_the_draft_keeps_the_pending_pull_request_and_the_export, seam:dotnet:Backlog.Modules.Factory.UnitTests.FactorySurfaceTests.Discard_draft_once_confirmed_removes_the_draft_its_problems_and_the_control]
```

The system SHALL remove the draft on the person's confirmed discard, and leave the pending pull request and the export as they are.

#### Scenario: Discarding the draft keeps the pending pull request and the export

- **Given** a repository with a draft and a pending pull request
- **When** the person discards the draft
- **Then** the pull request is still pending

#### Scenario: Discard draft once confirmed removes the draft its problems and the control

- **Given** a draft with its problems listed above the map
- **When** the person confirms Discard draft
- **Then** the draft with its problems and the control is gone

### Requirement: An edit that could not be saved can be discarded

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Factory.UnitTests.FactorySurfaceReturnTests.An_edit_that_failed_to_save_can_be_discarded_without_a_draft]
```

The system SHALL let the person discard, once confirmed, an edit that could not be saved, whether or not a draft is kept.

#### Scenario: An edit that failed to save can be discarded without a draft

- **Given** an edit whose save failed, with no draft kept
- **When** the person confirms Discard edit
- **Then** the map draws what the repository commits

### Requirement: Discarding the draft drops a waiting edit

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Factory.UnitTests.FactorySurfaceReturnTests.A_discarded_edit_that_was_waiting_is_not_shown_on_return]
```

The system SHALL drop, together with a discarded draft, an edit that still waits behind a running save.

#### Scenario: A discarded edit that was waiting is not shown on return

- **Given** a repository with a draft
- **And** an edit waiting behind a running save
- **When** the person confirms Discard draft and returns to the tab
- **Then** the map shows only the edit being saved

### Requirement: The stored configuration is exported once

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Factory.UnitTests.FactoryConfigurationsTests.An_export_is_recorded_once_and_a_second_answers_already_exported, seam:dotnet:Backlog.Modules.Factory.UnitTests.FactoryConfigurationsTests.An_export_where_the_file_already_exists_answers_file_exists_and_opens_nothing]
```

The system SHALL open the export's pull request once per repository, and open none where the repository already commits the file.

#### Scenario: An export is recorded once and a second answers already exported

- **Given** a repository whose stored configuration was exported
- **When** the person exports again
- **Then** the answer is already exported with no pull request opened

#### Scenario: An export where the file already exists answers file exists and opens nothing

- **Given** a repository that commits the file
- **When** an export is asked for
- **Then** the answer is file exists with no pull request opened

## Autonomy

```meta
type: requirements
related: [.devbook/domain/factory/features.md#autonomy, .devbook/domain/factory/domain.md#autonomy-record]
```

> What the person's level, policy and protected paths changes do. The rules the
> level itself keeps are invariants of the
> [autonomy record](domain.invariants.md#autonomy-record).

### Requirement: A raise asks Windows Hello every time

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Factory.UnitTests.FactoryAutonomyTests.Raising_asks_windows_hello_every_time_never_a_remembered_confirmation, seam:dotnet:Backlog.Modules.Factory.UnitTests.FactoryAutonomyTests.A_raise_windows_hello_did_not_confirm_writes_nothing]
```

The system SHALL ask Windows Hello on every raise, and write the new level only when the person confirms.

#### Scenario: Raising asks windows hello every time never a remembered confirmation

- **Given** the person confirmed a raise a moment ago
- **When** they raise again
- **Then** Windows Hello asks again

#### Scenario: A raise windows hello did not confirm writes nothing

- **Given** the person raises the level
- **When** they cancel Windows Hello
- **Then** the level stays where it was

### Requirement: A policy edit is proposed in the file

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Factory.UnitTests.FactoryAutonomyTests.A_policy_edit_is_proposed_in_the_file_and_never_written_to_the_record, seam:dotnet:Backlog.Modules.Factory.UnitTests.FactoryAutonomyTests.A_second_policy_edit_is_committed_onto_the_pending_pull_request]
```

The system SHALL propose an autonomy policy edit through the configuration's pull request, and leave the autonomy record unwritten.

#### Scenario: A policy edit is proposed in the file and never written to the record

- **Given** a repository with no pending pull request
- **When** the person saves a new merges-per-day limit
- **Then** a pull request proposes it with the record unchanged

#### Scenario: A second policy edit is committed onto the pending pull request

- **Given** a pending pull request from an earlier policy edit
- **When** the person saves another policy edit
- **Then** it is committed onto that pull request

### Requirement: A policy outside the contract proposes nothing

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Factory.UnitTests.FactoryAutonomyTests.A_policy_outside_the_contract_proposes_nothing_and_says_why]
```

The system SHALL propose nothing for a policy value the factory contract does not allow, and name each problem.

#### Scenario: A policy outside the contract proposes nothing and says why

- **Given** a policy edit with fewer than one agent at once
- **When** the person saves it
- **Then** nothing is proposed with the problem named

### Requirement: Protected paths stay in the record

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Factory.UnitTests.FactoryAutonomyTests.Protected_paths_save_in_the_record_beside_the_level_without_changing_it]
```

The system SHALL save the protected paths in the autonomy record on this device, without changing the level or the repository's file.

#### Scenario: Protected paths save in the record beside the level without changing it

- **Given** a repository at Assisted
- **When** the person saves two protected paths
- **Then** the record holds them at Assisted still

## Pause and resume

```meta
type: requirements
related: [.devbook/domain/factory/features.md#pause-and-resume, .devbook/domain/factory/domain.md#repository-pause]
```

> What a pause stops, what sets one, and who lifts it.

### Requirement: A paused repository starts no run

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Factory.UnitTests.Sequencing.FactorySequencingTests.A_repository_the_merge_queue_paused_starts_no_run_but_a_pinned_run_reattaches]
```

The system SHALL start no new run in a paused repository, and let a run already pinned there reattach.

#### Scenario: A repository the merge queue paused starts no run but a pinned run reattaches

- **Given** a repository the merge queue paused
- **When** a new run calls start_run
- **Then** the start is refused with sequencer.repository_paused

### Requirement: Failures in a row pause the repository

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Factory.UnitTests.Sequencing.FactorySequencingTests.At_factory_the_limits_failures_in_a_row_pause_the_repository_until_the_person_resumes_it, seam:dotnet:Backlog.Modules.Factory.UnitTests.Sequencing.FactorySequencingTests.Below_factory_failures_in_a_row_pause_nothing]
```

The system SHALL pause a repository once as many runs at an effective Factory or Dark as its limit end blocked in a row.

#### Scenario: At factory the limits failures in a row pause the repository until the person resumes it

- **Given** a repository at Factory with a limit of three failures
- **When** its third run in a row reports blocked
- **Then** the repository pauses until the person resumes it

#### Scenario: Below factory failures in a row pause nothing

- **Given** a repository at Assisted
- **When** three runs in a row report blocked
- **Then** the repository does not pause

### Requirement: Only the person resumes a failures pause

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Factory.UnitTests.Shipping.FactoryPausesTests.A_failures_pause_is_shown_by_alias_and_resumed_by_the_person, seam:dotnet:Backlog.Modules.Factory.UnitTests.Shipping.FactoryPausesTests.A_red_targets_pause_is_shown_but_not_resumed_by_the_person]
```

The system SHALL lift a pause for failures in a row on the person's Resume, and leave a red target's pause to lift once the target is green.

#### Scenario: A failures pause is shown by alias and resumed by the person

- **Given** a repository paused for failures in a row
- **When** the person presses Resume
- **Then** the pause lifts with its level unchanged

#### Scenario: A red targets pause is shown but not resumed by the person

- **Given** a repository paused for a red target
- **When** the person asks to resume
- **Then** the pause stays

## Sequencing delivery runs

```meta
type: requirements
related: [.devbook/domain/factory/features.md#sequencing-delivery-runs, .devbook/domain/factory/domain.md#sequencer, .devbook/domain/factory/domain.md#sequencer-run]
```

> What a delivery run gets from the sequencer tools.

### Requirement: get_configuration answers the committed file with the person's level

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Factory.UnitTests.Sequencing.FactorySequencingTests.Get_configuration_answers_the_committed_file_its_path_commit_and_the_persons_level, seam:dotnet:Backlog.Modules.Factory.UnitTests.Sequencing.FactorySequencingTests.Get_configuration_answers_none_where_the_commit_holds_no_file_or_cannot_be_read]
```

The system SHALL answer get_configuration with the repository's file at the commit asked for and the person's level merged in, or with none where that commit holds no readable file.

#### Scenario: Get configuration answers the committed file its path commit and the persons level

- **Given** a repository that commits a factory configuration
- **When** a run calls get_configuration
- **Then** it gets the file with its path, its commit and the person's level

#### Scenario: Get configuration answers none where the commit holds no file or cannot be read

- **Given** a commit that holds no factory configuration
- **When** a run calls get_configuration at that commit
- **Then** it gets none

### Requirement: A run follows what it pinned

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Factory.UnitTests.Sequencing.FactorySequencingTests.Start_pins_the_commit_and_the_text_the_file_holds_there, seam:dotnet:Backlog.Modules.Factory.UnitTests.Sequencing.FactorySequencingTests.A_resumed_run_reattaches_to_what_it_pinned]
```

The system SHALL walk a run by the configuration text, commit and level it pinned at start_run, whatever merges later.

#### Scenario: Start pins the commit and the text the file holds there

- **Given** a repository whose file changed after the run's commit
- **When** the run calls start_run at its commit
- **Then** the run pins the text that commit holds

#### Scenario: A resumed run reattaches to what it pinned

- **Given** a run pinned on an earlier commit
- **When** a resume session calls start_run again
- **Then** the run answers what it first pinned

### Requirement: A file the checker refuses starts no run

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Factory.UnitTests.Sequencing.FactorySequencingTests.A_committed_file_the_checker_refuses_is_refused_with_its_codes]
```

The system SHALL refuse get_configuration and start_run on a committed file that trips a refusal, naming each code.

#### Scenario: A committed file the checker refuses is refused with its codes

- **Given** a committed file whose start is not Update Base then Scope
- **When** a run calls get_configuration
- **Then** the call is refused naming shared-start

### Requirement: At Factory a run starts only below the open pull requests limit

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Factory.UnitTests.Sequencing.FactorySequencingTests.At_factory_start_run_refuses_at_the_open_pull_requests_limit_or_an_unread_count, seam:dotnet:Backlog.Modules.Factory.UnitTests.Sequencing.FactorySequencingTests.Below_factory_the_open_pull_requests_are_not_counted]
```

The system SHALL refuse start_run at an effective Factory or Dark while the repository's open pull requests reach its limit, or cannot be counted.

#### Scenario: At factory start run refuses at the open pull requests limit or an unread count

- **Given** a repository at Factory with five pull requests open against a limit of five
- **When** a new run calls start_run
- **Then** the start is refused with sequencer.open_pull_requests

#### Scenario: Below factory the open pull requests are not counted

- **Given** a repository at Assisted with many pull requests open
- **When** a new run calls start_run
- **Then** the run starts

### Requirement: The first answer at a gate wins

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Factory.UnitTests.Sequencing.FactorySequencingTests.Decide_gate_records_the_chat_answer_by_session_and_the_first_answer_wins, seam:dotnet:Backlog.Modules.Factory.UnitTests.Sequencing.FactorySequencingTests.At_factory_the_persons_answer_still_wins_over_the_stand_in]
```

The system SHALL keep the first answer a gate gets, from chat, from a paired device or from the stand-in, and record who gave it.

#### Scenario: Decide gate records the chat answer by session and the first answer wins

- **Given** a run at Personal Validation
- **When** the person answers in chat before anyone else
- **Then** the gate holds that answer by session

#### Scenario: At factory the persons answer still wins over the stand in

- **Given** a run at Factory whose stand-in has not answered
- **When** the person answers
- **Then** the gate holds the person's answer

### Requirement: A fact gate parks the run at its timeout

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Factory.UnitTests.Sequencing.FactoryGatesTests.At_its_timeout_a_fact_gate_parks_the_run_and_asks_the_person_once, seam:dotnet:Backlog.Modules.Factory.UnitTests.Sequencing.FactoryGatesTests.A_parked_run_whose_fact_cleared_is_resumed_by_one_queued_session]
```

The system SHALL park a run whose fact gate times out, ask the person once whether to continue, and queue one session to resume it once the fact clears.

#### Scenario: At its timeout a fact gate parks the run and asks the person once

- **Given** a run held at a dependencies gate
- **When** its timeout passes with the dependency open
- **Then** the run parks with one question to the person

#### Scenario: A parked run whose fact cleared is resumed by one queued session

- **Given** a run parked at a dependencies gate
- **When** the dependency clears
- **Then** one session request is queued to resume it

### Requirement: A project manager decides only queued work

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Factory.UnitTests.Sequencing.ProjectManagerGatesTests.The_project_manager_decides_a_gate_of_queued_work_as_delegated, seam:dotnet:Backlog.Modules.Factory.UnitTests.Sequencing.ProjectManagerGatesTests.The_project_managers_decision_on_a_fixers_gate_is_refused_and_the_gate_stays_the_persons]
```

The system SHALL take a project manager's decision only on a gate of work the person queued, recorded as delegated.

#### Scenario: The project manager decides a gate of queued work as delegated

- **Given** a run started from an entry the person queued
- **When** the project manager approves its Personal Validation
- **Then** the gate holds a delegated answer by stand-in

#### Scenario: The project managers decision on a fixers gate is refused and the gate stays the persons

- **Given** a fixer's run nobody queued
- **When** the project manager decides its gate
- **Then** the decision is refused with sequencer.not_queued_work

### Requirement: wait_gate holds one call for a bounded time

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Factory.UnitTests.Sequencing.FactoryGatesTests.Wait_gate_holds_one_call_until_the_person_answers_or_its_limit_runs_out]
```

The system SHALL hold a wait_gate call until the gate has an answer or 50 seconds pass, then answer pending.

#### Scenario: Wait gate holds one call until the person answers or its limit runs out

- **Given** a run at an approval gate nobody answered
- **When** the run calls wait_gate
- **Then** the call answers pending once its limit runs out

## Shipping to merged

```meta
type: requirements
related: [.devbook/domain/factory/features.md#shipping-to-merged, .devbook/domain/factory/domain.md#ship-flow, .devbook/domain/factory/domain.md#merge-queue]
```

> What the ship flow queues and when the merge queue merges or reverts.

### Requirement: A failing check queues one fix session

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Factory.UnitTests.Shipping.ShipFlowTests.Failing_checks_queue_one_fix_pr_checks_request_naming_the_pull_request_and_head]
```

The system SHALL queue one fix-pr-checks session request, naming the pull request and its head, when a watched pull request's checks fail.

#### Scenario: Failing checks queue one fix pr checks request naming the pull request and head

- **Given** a watched pull request at Dark
- **When** a required check fails
- **Then** one fix-pr-checks request names the pull request and its head

### Requirement: A branch behind comes before failing checks

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Factory.UnitTests.Shipping.ShipFlowTests.A_branch_behind_or_in_conflict_comes_before_failing_checks]
```

The system SHALL queue the branch update first when a watched pull request is both behind its base and failing checks.

#### Scenario: A branch behind or in conflict comes before failing checks

- **Given** a watched pull request behind its base with a failing check
- **When** the ship flow looks
- **Then** it queues update-pr-branch

### Requirement: A spent limit stops the flow and asks the person

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Factory.UnitTests.Shipping.ShipFlowTests.The_fourth_failure_on_checks_stops_the_flow_and_asks_the_person, seam:dotnet:Backlog.Modules.Factory.UnitTests.Shipping.ShipFlowTests.Seven_days_after_the_watch_began_the_flow_stops_and_asks_the_person]
```

The system SHALL stop the ship flow and ask the person once an event's rounds or the watch's days are spent.

#### Scenario: The fourth failure on checks stops the flow and asks the person

- **Given** a watch that spent its three rounds on checks
- **When** the checks fail a fourth time
- **Then** the flow stops with a notice to the person

#### Scenario: Seven days after the watch began the flow stops and asks the person

- **Given** a watch that began seven days ago
- **When** the ship flow looks
- **Then** the flow stops with a notice to the person

### Requirement: At Factory any event comes to the person

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Factory.UnitTests.Shipping.ShipFlowTests.At_factory_with_auto_merge_an_event_stops_the_watch_and_asks_the_person]
```

The system SHALL stop the watch and ask the person on any ship event at Factory, queuing no session.

#### Scenario: At factory with auto merge an event stops the watch and asks the person

- **Given** a watched pull request at Factory with auto-merge on
- **When** a required check fails
- **Then** the watch stops with a notice to the person

### Requirement: A red target reverts the newest merge and pauses

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Factory.UnitTests.Shipping.MergeQueueTests.A_target_that_turns_red_within_two_hours_reverts_the_merge_and_pauses_the_repository, seam:dotnet:Backlog.Modules.Factory.UnitTests.Shipping.MergeQueueTests.A_red_target_reverts_only_the_newest_merge_into_it]
```

The system SHALL revert the newest merge into a target that turns red within two hours, and pause the repository until the target is green.

#### Scenario: A target that turns red within two hours reverts the merge and pauses the repository

- **Given** a merge the queue made an hour ago
- **When** the target's checks turn red
- **Then** a revert pull request opens with the repository paused

#### Scenario: A red target reverts only the newest merge into it

- **Given** two merges into one target
- **When** the target turns red
- **Then** only the newer merge is reverted

### Requirement: A spot check asks the person about a share of merges

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Factory.UnitTests.Shipping.MergeQueueTests.A_merge_in_the_spot_check_share_asks_the_person_and_Revert_reverts_it_without_a_pause, seam:dotnet:Backlog.Modules.Factory.UnitTests.Shipping.MergeQueueTests.Looks_right_lets_the_merge_stand]
```

The system SHALL ask the person Looks right or Revert about each merge in the spot-check share, and revert a merge they answer Revert.

#### Scenario: A merge in the spot check share asks the person and Revert reverts it without a pause

- **Given** a merge that fell in the spot-check share
- **When** the person answers Revert
- **Then** the merge is reverted with no pause

#### Scenario: Looks right lets the merge stand

- **Given** a merge that fell in the spot-check share
- **When** the person answers Looks right
- **Then** the merge stands
