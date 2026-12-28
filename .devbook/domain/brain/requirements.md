# Requirements

```meta
type: requirements
related: [.devbook/domain/brain/features.md]
```

> What the Brain's features guarantee, one chapter per feature. Each
> requirement is one SHALL sentence with the scenarios that prove it. They belong
> to the plan `+brain`: the roadmap item tagged `brain`, written with its
> [Plan Sigil](../work/domain.md#plan-sigil). That plan builds local
> [ADR 0092](../../architecture/adr/0092-the-brain-a-personal-devbook-and-its-own-context.md).

## Brain scope

```meta
type: requirements
related: [.devbook/domain/brain/features.md#brain-scope]
```

> The Brain chip in the header's repository scope (local ADR 0092 §9).

### Requirement: The Brain chip leads the scope

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.HomeRepositoryScopeTests.The_brain_chip_leads_the_scope_behind_a_divider_in_band_two, integration:dotnet:Backlog.Desktop.UI.UnitTests.HomeRepositoryScopeTests.With_no_repository_configured_the_scope_holds_the_brain_alone, seam:dotnet:Backlog.UI.Components.UnitTests.ScopeGlyphIconTests.The_brain_keeps_the_icon_contract, e2e:dotnet:Backlog.EndToEndTests.BrainTests.The_brain_chip_narrows_the_tasks_to_those_filed_against_no_repository]
```

The system SHALL render the Brain chip and its ↗ first in the repository scope, set off from the repository chips by a divider, in [band 2](../../design/color-scheme.md#the-brains-accent), with no control that removes them.

#### Scenario: Two repositories configured

- **Given** two repositories are configured
- **When** the desktop shell opens
- **Then** the scope shows the Brain chip, its ↗, a divider and the two repository chips in that order
- **And** the Brain chip offers no remove control

#### Scenario: No repository configured

- **Given** no repository is configured
- **When** the desktop shell opens
- **Then** the scope renders with the Brain chip and its ↗ alone

### Requirement: Brain alone narrows to the tasks with no repository

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.TasksRepositoryScopeTests.Brain_pressed, unit:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.TasksRepositoryScopeTests.A_repo_token_naming_nothing_configured_counts_as_no_repository, integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.TasksPaneBoardTests.Columns_by_priority_run_highest_first_and_by_repository_follow_the_configured_ones, seam:dotnet:Backlog.Modules.Sessions.UnitTests.SessionsPaneTests.The_brain_keeps_the_sessions_of_no_configured_repository, unit:dotnet:Backlog.Modules.Insights.UnitTests.TaskInsightsTests.The_brain_counts_the_tasks_that_name_no_repository, unit:dotnet:Backlog.Modules.Insights.UnitTests.SessionInsightsTests.The_brain_keeps_the_rows_of_no_configured_repository, unit:dotnet:Backlog.Modules.Insights.UnitTests.RepositoryFocusTests.The_brain_is_kept_in_its_place_and_covers_the_work_filed_nowhere, e2e:dotnet:Backlog.EndToEndTests.BrainTests.The_brain_chip_narrows_the_tasks_to_those_filed_against_no_repository]
```

The system SHALL show only the tasks filed against no repository in Tasks, Board, Calendar, Dashboard and Sessions while Brain is the only chip pressed.

#### Scenario: Tasks

- **Given** one task filed against no repository and one filed against `backlog`
- **When** the reader presses Brain on the Tasks view
- **Then** only the task with no repository is listed

### Requirement: Pull requests read the scope without the Brain

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Repositories.UnitTests.UI.PullRequests.PullRequestsPaneTests.The_brain_alone_lists_every_pull_request, integration:dotnet:Backlog.Modules.Repositories.UnitTests.UI.PullRequests.PullRequestsPaneTests.The_brain_beside_a_repository_lists_that_repositorys_pull_requests]
```

The system SHALL list every pull request while Brain is the only chip pressed, and the pressed repositories' pull requests while Brain is pressed beside them.

#### Scenario: The Brain alone lists every pull request

- **Given** pull requests in `backlog` and in `tools`
- **When** the reader presses Brain and opens Pull requests
- **Then** both pull requests are listed

#### Scenario: Brain beside a repository

- **Given** pull requests in `backlog` and in `tools`
- **When** the reader presses Brain, Ctrl-presses `backlog` and opens Pull requests
- **Then** only the pull request in `backlog` is listed

### Requirement: Ctrl adds Brain to the pressed repositories

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.HomeRepositoryScopeTests.The_brain_chip_presses_as_a_repository_chip_does, unit:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.TasksRepositoryScopeTests.The_brain_beside_a_repository_keeps_both_and_the_anchor_stays, unit:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.TasksRepositoryScopeTests.The_brain_pressed_alone_replaces_the_repositories, e2e:dotnet:Backlog.EndToEndTests.BrainTests.The_brain_chip_narrows_the_tasks_to_those_filed_against_no_repository]
```

The system SHALL add Brain to the chips already pressed on a Ctrl-press and press it alone on a plain press.

#### Scenario: Ctrl beside a repository

- **Given** `backlog` is pressed
- **When** the reader Ctrl-presses Brain
- **Then** the tasks of `backlog` and the tasks with no repository are listed
- **And** `backlog` stays the anchor

#### Scenario: Plain press

- **Given** `backlog` is pressed
- **When** the reader presses Brain without a modifier
- **Then** Brain is the only chip pressed

### Requirement: The scope comes back with Brain in its place

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.HomeRepositoryScopeTests.The_brain_is_remembered_in_its_place, integration:dotnet:Backlog.Desktop.UI.UnitTests.HomeRepositoryScopeTests.A_remembered_brain_comes_back_as_the_anchor, unit:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.TasksRepositoryScopeTests.A_remembered_brain_comes_back_in_its_place, integration:dotnet:Backlog.Desktop.UI.UnitTests.ShellNavigationStoreTests.The_brain_survives_a_restart_as_the_empty_value_in_its_place, e2e:dotnet:Backlog.EndToEndTests.BrainTests.The_scope_survives_a_restart_with_the_brain_as_its_anchor]
```

The system SHALL reopen a remembered scope with Brain in the position it was stored in, the anchor when it was first, and drop a remembered alias that is no longer configured.

#### Scenario: Brain was the anchor

- **Given** the reader pressed Brain before Ctrl-pressing `backlog`
- **When** the shell is opened afresh
- **Then** Brain and `backlog` are pressed with Brain as the anchor

#### Scenario: A repository was removed

- **Given** the remembered scope is Brain and a repository no longer configured
- **When** the shell is opened afresh
- **Then** Brain alone is pressed

### Requirement: The No repo chip is gone

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.MyDayScopeTests.The_scope_group_holds_every_scope_and_the_bar_holds_no_areas]
```

The system SHALL offer no *No repo* chip on the Tasks filter bar.

#### Scenario: The filter bar

- **Given** the Tasks view is on screen
- **When** the reader looks at the filter bar
- **Then** no chip reads *No repo*

### Requirement: The chip asks for a folder until one is set

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.HomeRepositoryScopeTests.Without_a_folder_the_chip_asks_to_be_set_up_and_still_scopes, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainFolderStateTests.With_no_folder_set_the_pane_asks_for_one_and_links_to_settings, e2e:dotnet:Backlog.EndToEndTests.BrainTests.First_use_asks_for_a_folder_and_create_conventions_scaffolds_it]
```

The system SHALL label the Brain chip **Set up your Brain** while no Brain folder is set, and still scope the tasks with it.

#### Scenario: First use

Proved by: scenarios.md#the-brain-asks-for-a-folder-on-first-use

## Brain folder setup

```meta
type: requirements
related: [.devbook/domain/brain/features.md#brain-folder-setup]
```

> Choosing the Brain folder and scaffolding its convention (local ADR 0092 §1 and §2).

### Requirement: The folder has no default

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Brain.UnitTests.FileSystem.BrainSettingsStoreTests.A_fresh_install_has_no_brain_folder_and_writes_no_file, integration:dotnet:Backlog.Desktop.UI.UnitTests.SettingsBrainFolderTests.A_fresh_install_shows_the_brain_card_with_an_empty_field]
```

The system SHALL leave the Brain folder unset until the person picks one.

#### Scenario: A fresh install

- **Given** the app has never had a Brain folder
- **When** the reader opens Settings › Storage
- **Then** the Brain card's folder field is empty

### Requirement: The path stays out of the folder

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Brain.UnitTests.FileSystem.BrainSettingsStoreTests.Picking_an_empty_folder_leaves_it_empty, integration:dotnet:Backlog.Desktop.UI.UnitTests.SettingsBrainFolderTests.Picking_a_folder_keeps_its_path_in_the_app_settings_and_the_folder_empty, e2e:dotnet:Backlog.EndToEndTests.BrainTests.First_use_asks_for_a_folder_and_create_conventions_scaffolds_it]
```

The system SHALL keep the Brain folder's path in the app's settings and write it into no file in the folder.

#### Scenario: Picking a folder

- **Given** an empty folder outside every repository
- **When** the reader picks it as the Brain folder
- **Then** the app's settings hold its path and the folder is still empty

### Requirement: Create conventions scaffolds without overwriting

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Brain.UnitTests.FileSystem.BrainFolderSetupTests.Create_conventions_scaffolds_an_empty_folder, integration:dotnet:Backlog.Modules.Brain.UnitTests.FileSystem.BrainFolderSetupTests.Create_conventions_never_overwrites_a_readme_already_there, integration:dotnet:Backlog.Desktop.UI.UnitTests.SettingsBrainFolderTests.Create_conventions_scaffolds_the_folder_and_then_goes_away, integration:dotnet:Backlog.Desktop.UI.UnitTests.SettingsBrainFolderTests.Create_conventions_leaves_the_persons_readme_unchanged, unit:dotnet:Backlog.Modules.Brain.UnitTests.FileSystem.BrainConventionTemplateTests.The_shipped_conventions_ignore_the_templates_folder, unit:dotnet:Backlog.Modules.Brain.UnitTests.FileSystem.BrainConventionTemplateTests.The_shipped_conventions_declare_five_collections_and_an_empty_lens, integration:dotnet:Backlog.Modules.Brain.UnitTests.FileSystem.BrainFolderSetupTests.Create_conventions_writes_each_note_template_with_its_meta_block, integration:dotnet:Backlog.Modules.Brain.UnitTests.FileSystem.BrainFolderSetupTests.Create_conventions_never_overwrites_a_note_template_already_there, e2e:dotnet:Backlog.EndToEndTests.BrainTests.First_use_asks_for_a_folder_and_create_conventions_scaffolds_it]
```

The system SHALL, on **Create conventions**, write `README.md` marked `index: root`, `CONVENTIONS.md` ignoring `_templates` and `archive/processed`, its area folders and the `meeting-note`, `book` and `journal` templates, leaving every file already there unchanged.

#### Scenario: An empty folder

Proved by: scenarios.md#create-conventions-scaffolds-the-folder

#### Scenario: A note template already there

- **Given** a Brain folder whose `_templates/meeting-note.md` the person wrote
- **When** the reader presses Create conventions
- **Then** `_templates/meeting-note.md` is unchanged and the other two templates are written

#### Scenario: A README already there

- **Given** a Brain folder whose `README.md` the person wrote
- **When** the reader presses Create conventions
- **Then** `CONVENTIONS.md` and the area folders are written and `README.md` is unchanged

### Requirement: The card says where the database is

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.SettingsBrainFolderTests.A_onedrive_folder_is_said_to_be_synced_without_a_warning, seam:dotnet:Backlog.UI.Components.UnitTests.BrainFolderCardTests.A_synced_folder_is_information_not_a_warning]
```

The system SHALL state on the Brain card whether the folder is synced, as information, and that the Brain's search database is built in the app's storage and never synced.

#### Scenario: A OneDrive folder

- **Given** the Brain folder sits under OneDrive
- **When** the reader opens Settings › Storage
- **Then** the card says the folder is synced without a warning
- **And** the card says the search database lives in the app's storage

### Requirement: A folder that cannot hold the Brain is refused

```meta
type: requirement
related: [.devbook/domain/brain/context.md#brain-folder]
tests: [integration:dotnet:Backlog.Modules.Brain.UnitTests.FileSystem.BrainSettingsStoreTests.A_folder_inside_a_repository_is_refused, integration:dotnet:Backlog.Modules.Brain.UnitTests.FileSystem.BrainSettingsStoreTests.A_folder_inside_a_linked_worktree_is_refused, integration:dotnet:Backlog.Modules.Brain.UnitTests.FileSystem.BrainSettingsStoreTests.A_relative_path_is_refused_in_words, integration:dotnet:Backlog.Modules.Brain.UnitTests.FileSystem.BrainSettingsStoreTests.A_file_is_not_a_folder, integration:dotnet:Backlog.Desktop.UI.UnitTests.SettingsBrainFolderTests.A_folder_inside_a_repository_is_refused_on_the_card]
```

The system SHALL refuse, in words on the Brain card, a Brain folder inside a repository's working tree, a relative path, or a file, and keep no folder for it.

#### Scenario: A folder inside a repository

- **Given** no Brain folder is set and `D:\repo` is a repository
- **When** the reader enters `D:\repo\notes` as the Brain folder
- **Then** the card says the folder must be outside every repository
- **And** no Brain folder is set

#### Scenario: A relative path

- **Given** no Brain folder is set
- **When** the reader enters `notes\brain` as the Brain folder
- **Then** the card asks for a full path
- **And** no Brain folder is set

## Brain mode of the Devbook pane

```meta
type: requirements
related: [.devbook/domain/brain/features.md#brain-mode-of-the-devbook-pane]
```

> What the Brain's own window shows (local ADR 0092 §1 and §8). "The pane" is the pane in that window.

### Requirement: The Brain opens in a window of its own

```meta
type: requirement
tests: [integration:dotnet:Backlog.HostComposition.UnitTests.WebHarnessHostTests.The_desktop_harness_renders_the_brain_at_its_own_and_its_older_address, integration:dotnet:Backlog.Desktop.UI.UnitTests.HomeWorkspaceSurfaceTests.The_brain_asked_of_this_window_opens_in_its_own_and_never_takes_the_screen]
```

The system SHALL show the Brain in a window titled *Brain* and never on the main window's screen when the Brain is asked for by its surface id `brain`.

#### Scenario: A link to the Brain

- **Given** the main window shows the Board
- **When** the person opens `backlog://window/brain`
- **Then** a window titled *Brain* shows the Brain
- **And** the main window still shows the Board

### Requirement: There is one Brain window

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.SingleSurfaceWindowsTests, integration:dotnet:Backlog.Desktop.UI.UnitTests.SurfaceWindowTests.What_the_head_asks_of_an_open_window_shows_in_it, integration:dotnet:Backlog.Desktop.UI.UnitTests.BrainSurfaceTests.The_same_note_asked_again_shows_again_after_the_reader_moved_on, integration:dotnet:Backlog.Desktop.UI.UnitTests.BrainSurfaceTests.Another_render_or_a_request_for_no_note_keeps_the_note_the_reader_is_on, integration:dotnet:Backlog.Desktop.UI.UnitTests.BrowserTabShellWindowsTests.The_brain_opens_in_its_one_named_tab, e2e:dotnet:Backlog.EndToEndTests.BrainTests.In_a_browser, integration:dotnet:Backlog.Desktop.UI.UnitTests.ShellWindowJumpsTests.A_brain_note_opens_in_the_one_brain_window]
```

The system SHALL bring the open Brain window forward when the Brain is asked for again, on the note asked for when one is named and unchanged otherwise.

#### Scenario: Asked for again without a note

- **Given** the Brain window shows `projects/plan.md`
- **When** the Brain is asked for without a note
- **Then** that window comes forward, still on `projects/plan.md`
- **And** no second Brain window opens

#### Scenario: Asked for again on a note

- **Given** the Brain window was opened on `projects/plan.md`
- **And** the reader moved on to `areas/health.md`
- **When** the Brain is asked for on `projects/plan.md`
- **Then** that window comes forward on `projects/plan.md`

#### Scenario: In a browser

- **Given** Backlog runs in a browser tab, which opened the Brain in a second tab
- **When** the first tab asks for the Brain again
- **Then** the browser shows the second tab and opens no third

### Requirement: The Brain button opens the Brain window

```meta
type: requirement
related: [.devbook/design/interaction-guidelines.md#shell-header]
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.HomeDevbookPaneTests.Pressed_while_the_Brain_window_is_open, integration:dotnet:Backlog.Desktop.UI.UnitTests.HomeDevbookPaneTests.The_devbook_and_brain_buttons_are_always_there_and_never_pressed, e2e:dotnet:Backlog.EndToEndTests.BrainTests.In_a_browser, integration:dotnet:Backlog.Desktop.UI.UnitTests.HomeDevbookPaneTests.The_Brain_chip_scopes_and_the_arrow_beside_it_opens_the_window]
```

The system SHALL offer the Brain button, the ↗ beside the main window's Brain chip, whatever is in scope, that opens the Brain window or brings the open one forward and leaves the main window as it was.

#### Scenario: Pressed while the Brain window is open

- **Given** the main window shows the Board
- **And** the Brain window is open
- **When** the person presses the Brain button
- **Then** the Brain window comes forward and no second one opens
- **And** the main window still shows the Board

#### Scenario: The Brain chip scopes and the arrow beside it opens the window

- **Given** the Board with one repository in scope
- **When** the person presses the ↗ beside the Brain chip
- **Then** the Brain window opens and the repository stays in scope
- **When** the person presses the Brain chip
- **Then** the scope becomes the Brain and no window opens

### Requirement: The Brain button's tooltip says whether its window is open

```meta
type: requirement
related: [.devbook/design/interaction-guidelines.md#workspace-panes]
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.HomeDevbookPaneTests.The_Brain_window_opens, integration:dotnet:Backlog.Desktop.UI.UnitTests.HomeDevbookPaneTests.The_Brain_window_closes, integration:dotnet:Backlog.Desktop.UI.UnitTests.SingleSurfaceWindowsTests.A_window_that_opens_turns_or_closes_is_announced_once, integration:dotnet:Backlog.Desktop.UI.UnitTests.BrowserTabShellWindowsTests.A_tab_that_opens_turns_or_goes_is_seen_by_the_others, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookWindowTests.A_window_no_head_names_says_what_it_shows_and_that_it_went, integration:dotnet:Backlog.HostComposition.UnitTests.WebHarnessHostTests.The_desktop_harness_renders_the_devbook_at_its_popped_out_window_route, e2e:dotnet:Backlog.EndToEndTests.BrainTests.A_Devbook_window_and_the_Brain_window_open_and_close]
```

The system SHALL name the Brain button, in its tooltip and to assistive technology, "Show the Brain window" while the window it would bring forward is open and "Open the Brain" otherwise, without a press or a reload.

#### Scenario: The Brain window opens

- **Given** the main window, with no Brain window open
- **When** a Brain window opens
- **Then** the button's tooltip reads "Show the Brain window"

#### Scenario: The Brain window closes

- **Given** the Brain window is open
- **When** the person closes it
- **Then** the button's tooltip reads "Open the Brain"

### Requirement: The Brain window carries no repository controls

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.SurfaceWindowTests.A_window_without_repository_controls_draws_its_title_alone, integration:dotnet:Backlog.Desktop.UI.UnitTests.BrainSurfaceRegistrationTests.The_brain_has_one_window_without_repository_controls, integration:dotnet:Backlog.Desktop.UI.UnitTests.BrainSurfaceTests.The_brain_shows_whatever_repository_the_window_is_scoped_to]
```

The system SHALL draw no repository chips and no **Show in main window** in the Brain window, and show the Brain there whatever repository is in scope.

#### Scenario: A repository in scope

- **Given** the main window is scoped to `backlog`
- **When** the Brain window opens
- **Then** it shows the Brain, under a header with its title alone

### Requirement: The Brain window opens on a named note

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.BrainSurfaceTests.A_chapter_opens_the_note_at_that_path]
```

The system SHALL open the Brain window on the note the `chapter` key names by its path from the Brain's root.

#### Scenario: A link naming a note

- **Given** the Brain holds `projects/plan.md`
- **When** the person opens `backlog://window/brain?chapter=projects/plan.md`
- **Then** the Brain window shows `projects/plan.md`

### Requirement: An older Brain link opens the Brain window

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.BacklogLinkActivationTests.An_older_brain_link_opens_the_brain_on_its_note, integration:dotnet:Backlog.Desktop.UI.UnitTests.ShellWindowReopenPlanTests.A_window_remembered_as_the_devbook_on_the_brain_reopens_as_the_brain_at_its_own_bounds, integration:dotnet:Backlog.Desktop.UI.UnitTests.ShellWindowReopenPlanTests.Of_two_remembered_brain_windows_the_first_reopens_and_the_second_is_dropped, integration:dotnet:Backlog.Desktop.UI.UnitTests.BrainSurfaceRegistrationTests.The_devbook_on_the_brain_reads_as_the_brain_and_on_a_repository_stays_the_devbook, integration:dotnet:Backlog.Desktop.UI.UnitTests.SurfaceWindowTests.An_address_with_an_older_name_shows_the_surface_that_reads_it, integration:dotnet:Backlog.Infrastructure.Mcp.UnitTests.WindowToolsTests.The_brain_opens_in_its_window_on_the_note_asked_for, integration:dotnet:Backlog.HostComposition.UnitTests.WebHarnessHostTests.The_desktop_harness_renders_the_brain_at_its_own_and_its_older_address]
```

The system SHALL read the surface `devbook` with `scope=brain` as the Brain, on the note it names, in a link, a window's address, a remembered window and an `open_window` call.

#### Scenario: A link written before the Brain had a window

- **Given** the Brain holds `projects/plan.md`
- **When** the person opens `backlog://window/devbook?scope=brain&chapter=projects/plan.md`
- **Then** the Brain window shows `projects/plan.md`

#### Scenario: Two remembered windows

- **Given** two windows are remembered as the Devbook on the Brain
- **When** Backlog starts
- **Then** one Brain window opens, where the first stood
- **And** the second is no longer remembered

#### Scenario: A repository link

- **When** the person opens `backlog://window/devbook?scope=JSdotNet/Backlog&chapter=.devbook/architecture/README.md`
- **Then** a Devbook window opens on that repository

### Requirement: The Brain window asks for a folder on first use

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.BrainSurfaceTests.With_no_folder_set_the_brain_asks_for_one]
```

The system SHALL show the Brain's set-up screen in the Brain window while no Brain folder is set.

#### Scenario: No folder set

- **Given** no Brain folder is set
- **When** the Brain window opens
- **Then** it asks the person to set up the Brain's folder

### Requirement: Setting up the Brain leaves its window open

```meta
type: requirement
related: [.devbook/architecture/adr/0098-the-desktop-shell-stack-view-switch-and-windows.md#5-a-jump-goes-through-the-navigator-of-its-window]
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookWindowTests.The_Brain_set_up_from_its_window, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookWindowTests.A_repository_registered_from_the_Atlas, e2e:dotnet:Backlog.EndToEndTests.BrainTests.The_Brain_set_up_in_a_browser, integration:dotnet:Backlog.Desktop.UI.UnitTests.ShellWindowJumpsTests.Settings_followed_from_a_window_opens_in_the_main_window_and_brings_it_forward, integration:dotnet:Backlog.Desktop.UI.UnitTests.ShellWindowJumpsTests.In_a_browser_tab_the_main_window_opens_settings_and_the_pressed_tab_says_so, integration:dotnet:Backlog.Desktop.UI.UnitTests.ShellWindowJumpsTests.A_main_window_that_has_drawn_nothing_yet_is_shown_first_and_then_opens_settings]
```

The system SHALL open Settings in the main window when the person follows a link to it in the Brain or the Atlas window, and show in that window, without a reload, what they set there.

#### Scenario: The Brain set up from its window

- **Given** the Brain window asks for a folder
- **When** the person presses **Set up your Brain**
- **Then** the main window comes forward on the Brain card in Settings
- **When** they set a folder there
- **Then** the Brain window shows its areas

#### Scenario: The Brain set up in a browser

- **Given** the Brain and the main window each open in a browser tab
- **When** the person presses **Set up your Brain** in the Brain's tab
- **Then** the main window's tab shows the Brain card
- **And** the Brain's tab says so

#### Scenario: A repository registered from the Atlas

- **Given** the Atlas window shows the card of an unregistered repository
- **When** the person presses **Register repository**
- **Then** the main window comes forward on Settings › Repositories
- **And** the Atlas window still shows that card

### Requirement: The areas are the declared ones, then the discovered ones

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainModeTests.Nothing_pressed_shows_the_brain_with_its_badge_path_and_declared_areas, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookMenuBrainTests.Declared_areas_are_the_roots_in_their_declared_order, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainModeTests.With_no_areas_declared_the_six_para_areas_then_the_collections_are_the_tabs, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookMenuBrainTests.No_declaration_gives_the_para_roots, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainModeTests.A_folder_holding_a_note_is_a_tab_after_the_declared_ones, integration:dotnet:Backlog.Modules.Brain.UnitTests.FileSystem.BrainFolderSourceTests.The_areas_are_the_declared_ones_then_the_folders_holding_a_note, e2e:dotnet:Backlog.EndToEndTests.BrainTests.The_pane_shows_the_declared_areas_and_the_journal_newest_first]
```

The system SHALL show one tab per declared area in its order, or per PARA area when `CONVENTIONS.md` declares none, then one tab per other top folder holding a Markdown note, by folder name.

#### Scenario: Declared areas

- **Given** a `CONVENTIONS.md` declaring the areas *Work* (`work`) and *Home life* (`home`)
- **And** no other top folder holds a note
- **When** the pane shows the Brain
- **Then** it shows the tabs *Work* and *Home life* and no other

#### Scenario: No declaration

- **Given** a `CONVENTIONS.md` declaring no areas
- **And** no other top folder holds a note
- **When** the pane shows the Brain
- **Then** it shows the tabs of the PARA set

#### Scenario: A folder holding a note

- **Given** a `CONVENTIONS.md` declaring the area *Inbox* (`_inbox`)
- **And** `Meetings/` holds a note
- **When** the pane shows the Brain
- **Then** it shows the tabs *Inbox* and *Meetings*, in that order

#### Scenario: A folder holding no note

- **Given** a `CONVENTIONS.md` declaring the area *Inbox* (`_inbox`)
- **And** `Demo/` holds no Markdown file
- **When** the pane shows the Brain
- **Then** it shows the tab *Inbox* and no *Demo* tab

### Requirement: An ignored folder has no tab

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainModeTests.Show_hidden_is_off_by_default_and_hides_the_hidden_folders, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookMenuBrainTests.Without_show_hidden_the_hidden_folders_and_dot_entries_are_not_listed, unit:dotnet:Backlog.Modules.Devbook.UnitTests.BrainConventionsTests.An_ignored_folder_is_never_an_area_even_when_declared, integration:dotnet:Backlog.Modules.Brain.UnitTests.FileSystem.BrainFolderSourceTests.The_areas_are_the_declared_ones_then_the_folders_holding_a_note, unit:dotnet:Backlog.Modules.Devbook.UnitTests.BrainDatabaseTests.An_ignored_folder_and_a_dot_folder_are_not_indexed]
```

The system SHALL show no tab for a folder `CONVENTIONS.md` lists under `## Ignore`, even when it holds a note or `## Areas` declares it.

#### Scenario: An ignored folder holding a note

- **Given** `Product/` holds a note
- **And** `CONVENTIONS.md` lists `Product` under `## Ignore`
- **When** the pane shows the Brain
- **Then** it shows no *Product* tab

#### Scenario: Ignored and declared

- **Given** `CONVENTIONS.md` declares the area *Templates* (`_templates`)
- **And** it lists `_templates` under `## Ignore`
- **When** the pane shows the Brain
- **Then** it shows no *Templates* tab

### Requirement: Without an Ignore section the templates folder is ignored

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.Devbook.UnitTests.BrainConventionsTests.Without_an_ignore_section_the_templates_folder_is_hidden_not_an_area, unit:dotnet:Backlog.Modules.Devbook.UnitTests.BrainConventionsTests.No_ignore_section_ignores_the_templates_folder, unit:dotnet:Backlog.Modules.Devbook.UnitTests.BrainConventionsTests.A_written_ignore_section_replaces_the_default, integration:dotnet:Backlog.Modules.Brain.UnitTests.FileSystem.BrainMeetingStoreTests.Without_conventions_a_processed_original_is_still_hidden]
```

The system SHALL treat `_templates` and `archive/processed` as listed under `## Ignore` while the Brain has no `CONVENTIONS.md` or its `CONVENTIONS.md` has no `## Ignore` section, and ignore only what the section lists once the person writes one.

#### Scenario: No conventions file

- **Given** the Brain has no `CONVENTIONS.md`
- **And** `_templates/` holds the note `meeting-note.md`
- **When** the pane shows the Brain
- **Then** it shows no *Templates* tab

#### Scenario: An empty Ignore section

- **Given** `CONVENTIONS.md` has a `## Ignore` section the person wrote with nothing under it
- **And** `_templates/` holds the note `meeting-note.md`
- **When** the pane shows the Brain
- **Then** it shows a *Templates* tab

### Requirement: Show hidden brings hidden folders back

```meta
type: requirement
related: [.devbook/domain/brain/features.md#brain-mode-of-the-devbook-pane]
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainModeTests.Show_hidden_is_off_by_default_and_hides_the_hidden_folders, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainModeTests.Show_hidden_adds_the_hidden_folders_as_tabs_after_the_rest_marked_hidden, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainModeTests.Show_hidden_lists_an_area_s_dot_entries_in_the_menu_and_hides_them_again, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainModeTests.A_pane_follows_the_device_s_show_hidden_choice, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookMenuBrainTests.Without_show_hidden_the_hidden_folders_and_dot_entries_are_not_listed, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookMenuBrainTests.Show_hidden_lists_the_hidden_folders_last_and_every_dot_entry, integration:dotnet:Backlog.Modules.Brain.UnitTests.FileSystem.BrainShowHiddenTests.Show_hidden_is_off_until_turned_on_and_survives_a_restart, integration:dotnet:Backlog.Modules.Brain.UnitTests.FileSystem.BrainShowHiddenTests.The_port_announces_only_a_change_of_its_own_choice, unit:dotnet:Backlog.Modules.Devbook.UnitTests.BrainConventionsTests.A_brain_s_hidden_folders_are_read_from_disk, unit:dotnet:Backlog.Modules.Devbook.UnitTests.BrainDatabaseTests.An_ignored_folder_and_a_dot_folder_are_not_indexed]
```

The system SHALL, while **Show hidden** is on, show a tab marked hidden per ignored folder and dot-folder after the others, list dot-entries in an area's menu, and leave search and the Brain database unchanged.

#### Scenario: Hidden folders shown

- **Given** `CONVENTIONS.md` declares the area *Inbox* (`_inbox`) and lists `_templates` under `## Ignore`
- **And** the Brain holds a `.obsidian/` folder
- **When** the reader turns **Show hidden** on
- **Then** the pane shows the tabs *Inbox*, *Obsidian* and *Templates*, in that order, the last two marked hidden

#### Scenario: Off by default

- **Given** the reader has never turned **Show hidden** on on this device
- **When** the pane shows the Brain
- **Then** it shows no tab for an ignored folder or a dot-folder

#### Scenario: Search stays the same

- **Given** `_templates/` holds the note `meeting.md` and `CONVENTIONS.md` lists `_templates` under `## Ignore`
- **And** **Show hidden** is on
- **When** the reader searches the Brain for words in `meeting.md`
- **Then** the results do not list `_templates/meeting.md`

### Requirement: A dated area lists newest first

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainModeTests.The_journal_tab_lists_and_opens_the_newest_entry_first, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookMenuBrainTests.The_journal_sorts_newest_first_at_every_level_and_other_areas_by_name, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookMenuBrainTests.An_area_conventions_marks_as_dated_sorts_newest_first, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookMenuBrainTests.A_dated_area_is_the_journal_or_one_its_holds_line_calls_dated, e2e:dotnet:Backlog.EndToEndTests.BrainTests.The_pane_shows_the_declared_areas_and_the_journal_newest_first]
```

The system SHALL list the notes of a dated area (the `journal` folder, or an area whose `Holds` line says *dated*) newest first by name, at every level, and every other area by name.

#### Scenario: The journal

- **Given** a journal holding `2026-09-30.md`, `2026-10-01.md` and `2026-10-13.md`
- **When** the reader opens the Journal tab
- **Then** the menu lists `2026-10-13.md` first and the pane opens it

### Requirement: The switch leaves the task filter alone

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookWindowTests.Another_repository_picked_in_a_Devbook_window]
```

The system SHALL leave the main window's repository scope and task list unchanged when the reader switches a Devbook window to another repository.

#### Scenario: Another repository picked in a Devbook window

- **Given** Brain is pressed in the main window
- **And** a Devbook window shows `factory`
- **When** the reader picks `backlog` on the Devbook window's chips
- **Then** the Devbook window shows the devbook of `backlog`
- **And** the main window still lists the tasks of no repository

### Requirement: The Brain carries no repository chrome

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainModeTests.The_repository_only_chrome_is_absent_and_its_services_are_not_asked, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainModeTests.On_the_repository_the_same_harness_draws_the_repository_only_chrome]
```

The system SHALL leave branch updates, sync verdicts and scenario marks out of the pane while it shows the Brain.

#### Scenario: The same devbook content, Brain against repository

- **Given** a devbook with a scenario journey and chapter sync verdicts
- **When** the pane shows it as the Brain
- **Then** it draws no update action, verdict badge or scenario mark
- **And** the same devbook shown for a repository draws all three

### Requirement: Open in VS Code opens the whole Brain

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainModeTests.The_open_in_vs_code_button_opens_the_whole_brain_folder, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookFolderOpenServiceTests.Opens_the_brain_root_folder]
```

The system SHALL open the Brain's root folder in VS Code from the tree heading's *Open Brain in VS Code* button, whichever tab is on screen.

#### Scenario: A tab below the root

- **Given** the pane shows the Brain with the `work` tab open
- **When** the reader presses *Open Brain in VS Code*
- **Then** VS Code opens the Brain's root folder, not `work`

### Requirement: A Brain note is always editable

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainNoteEditTests.Editing_a_note_writes_the_file_in_the_brain_folder, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainNoteEditTests.A_brain_moved_to_another_folder_reads_and_writes_the_note_there]
```

The system SHALL let the reader edit any Brain note in the pane and save it to its file in the Brain folder.

#### Scenario: Editing a note

- **Given** the pane shows a note in the Brain's `projects` area
- **When** the reader changes its body
- **Then** the note's file in the folder holds the new body

### Requirement: A note's meta block is its Properties panel

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainPropertiesTests.The_top_meta_block_is_a_properties_panel_in_the_blocks_order, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainPropertiesTests.The_block_is_left_out_of_the_rendered_body, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainPropertiesTests.A_note_without_a_meta_block_draws_no_panel, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainPropertiesTests.The_editor_still_edits_the_raw_block, unit:dotnet:Backlog.SharedKernel.UnitTests.MetadataPropertiesTests.Every_field_comes_back_in_the_order_the_block_writes_it]
```

The system SHALL draw a Brain note's `meta` block as a Properties panel of key and value rows in the block's order, leave it out of the rendered body, and show it raw in the editor.

#### Scenario: A filed meeting note

- **Given** a Brain note whose block writes `type`, `date`, `customer` and `attendees`
- **When** the pane shows the note
- **Then** the Properties panel lists those four keys in that order
- **And** the body does not show the block
- **And** Edit shows the block as written

### Requirement: A remark on a Brain note is the Brain's

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainRemarkTests.A_remark_left_on_a_note_is_stored_under_the_brain_alias_by_the_notes_path, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainRemarkTests.A_remark_resolved_elsewhere_is_drawn_resolved_without_reopening_the_note, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainRemarkTests.A_repository_remark_on_the_same_path_is_not_the_notes, integration:dotnet:Backlog.Modules.Devbook.UnitTests.Mcp.BrainScopeToolsTests.Listing_brain_remarks_answers_the_written_live_ones_on_the_brain]
```

The system SHALL let the reader leave a remark on a block of a Brain note and store it under the Brain's scope by the note's path from the Brain's root.

#### Scenario: A remark the agent can answer

- **Given** the pane shows the Brain note `projects/plan.md`
- **When** the reader leaves the remark *Which week?* on its second block
- **Then** the agent lists that remark for `projects/plan.md` on `#brain`
- **And** resolving it there shows it resolved in the pane

### Requirement: A conflict copy warns and changes nothing

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainConflictTests.A_conflict_copy_is_named_beside_its_original_and_neither_file_changes, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainConflictTests.No_pair_draws_no_warning, integration:dotnet:Backlog.Modules.Brain.UnitTests.FileSystem.BrainFolderSourceTests.Listing_conflict_copies_changes_neither_file]
```

The system SHALL warn in the pane when the Brain folder holds a conflict copy `<name>-<MACHINE>.md` beside `<name>.md`, and change neither file.

#### Scenario: OneDrive kept both

- **Given** the Brain folder holds `plan.md` and `plan-LAPTOP.md`
- **When** the pane shows the Brain
- **Then** a warning names both files and both are unchanged

### Requirement: Nothing derived lands in the folder

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.Devbook.UnitTests.BrainDatabaseTests.Nothing_derived_lands_in_the_brain_folder, unit:dotnet:Backlog.Modules.Devbook.UnitTests.BrainDatabaseTests.The_brain_s_database_is_keyed_by_its_folder_and_found_from_the_folder, integration:dotnet:Backlog.Modules.Brain.UnitTests.FileSystem.BrainFolderWatchTests.A_rebuilt_brain_database_tells_open_panels]
```

The system SHALL build the Brain's database in the app's storage under the folder's absolute path and write no database file or sidecar into the Brain folder.

#### Scenario: After a build

- **Given** a Brain folder holding notes
- **When** the app has built the Brain's database
- **Then** the folder holds no SQLite file and no sidecar
- **And** the database is in the app's storage

### Requirement: Setup lists the Brain's note templates

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Brain.UnitTests.FileSystem.BrainSetupReaderTests.The_shipped_templates_are_listed_by_name_with_the_collection_that_uses_them, integration:dotnet:Backlog.Modules.Brain.UnitTests.FileSystem.BrainSetupReaderTests.Yaml_front_matter_names_the_type_and_a_file_without_a_heading_is_named_by_its_file, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainSetupTests.The_shipped_templates_are_listed_first_with_their_collection_and_file_and_no_tab_is_theirs, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainSetupTests.Picking_a_template_opens_it_in_the_pane_and_changes_no_file]
```

The system SHALL list each note template in the Brain's templates folder first in the Brain setup popover, with its name, what creates notes from it and its file name, and open a picked template in the editor.

#### Scenario: The shipped templates

- **Given** `_templates/` holds `meeting-note.md`, `book.md` and `journal.md`
- **When** the reader presses **Setup** on the pane's tab row
- **Then** the popover lists the three templates first with their names, collections and file names
- **And** the pane shows no *Templates* tab

#### Scenario: Picking a template

- **Given** the Brain setup popover lists `meeting-note.md`
- **When** the reader picks it
- **Then** the editor opens `_templates/meeting-note.md` and no file in the Brain changes

### Requirement: Setup offers Create conventions when the Brain has none

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Brain.UnitTests.FileSystem.BrainSetupReaderTests.Create_conventions_writes_the_convention_and_the_next_read_sees_it, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainSetupTests.With_no_conventions_the_entry_offers_create_conventions_which_writes_them_and_refreshes, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainSetupTests.With_conventions_picking_the_entry_opens_conventions_in_the_pane]
```

The system SHALL offer **Create conventions** on the Brain setup popover's Conventions entry while the Brain folder holds no `CONVENTIONS.md`, and open `CONVENTIONS.md` in the editor from that entry otherwise.

#### Scenario: No conventions file

- **Given** the Brain folder holds no `CONVENTIONS.md`
- **When** the reader opens the Brain setup popover
- **Then** the Conventions entry offers Create conventions

#### Scenario: A conventions file

- **Given** the Brain folder holds `CONVENTIONS.md`
- **When** the reader picks Conventions on the Brain setup popover
- **Then** the editor opens `CONVENTIONS.md`

## Life lens

```meta
type: requirements
related: [.devbook/domain/brain/features.md#life-lens, .devbook/architecture/adr/0092-the-brain-a-personal-devbook-and-its-own-context.md]
```

> The All / Work / Personal lens over the Brain window,
> and the life a lens folder gives its notes.

### Requirement: The lens names its three choices in words

```meta
type: requirement
related: [.devbook/domain/brain/features.md#life-lens]
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainLifeLensTests.The_lens_is_three_worded_radios_and_all_is_chosen_by_default]
```

The system SHALL show, right of the tab strip while the pane shows the Brain, one choice of *All*, *Work* and *Personal*, each labelled in words, with *All* chosen until the reader picks another.

#### Scenario: The lens is three worded radios and All is chosen by default

- **Given** the reader has never picked a lens on this device
- **When** the pane shows the Brain
- **Then** the lens reads *All*, *Work* and *Personal*
- **And** *All* is chosen

### Requirement: Work and Personal narrow every tab and the Brain's search

```meta
type: requirement
related: [.devbook/domain/brain/features.md#life-lens]
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainLifeLensTests.Work_lists_only_the_work_notes_in_every_tab_and_all_brings_the_rest_back, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainLifeLensTests.A_lens_moved_elsewhere_reloads_the_tree_and_a_note_with_no_life_is_under_all_only, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookMenuBrainTests.A_note_filter_keeps_the_tabs_and_lists_only_the_notes_it_lets_through, seam:dotnet:Backlog.Desktop.UI.UnitTests.DevbookUnifiedSearchTests.The_brain_filter_narrows_the_brain_group_only]
```

The system SHALL, while *Work* or *Personal* is chosen, list in every Brain tab and in the Brain's search results only the notes of that [life](domain.md#life), and list a note with no life under *All* only.

#### Scenario: Work

- **Given** `projects/launch.md` names `life: work`
- **And** `areas/personal/garden.md` sits in a `personal` folder
- **And** `projects/plan.md` names no life
- **When** the reader picks *Work*
- **Then** Projects lists *Launch* alone and Areas lists nothing

#### Scenario: Search under a lens

- **Given** *Personal* is chosen and the Brain's notes `work/standup.md` and `personal/standup.md` both say *standup*
- **When** the reader searches for *standup*
- **Then** the Brain's group lists `personal/standup.md` alone
- **And** every repository's group is unchanged

### Requirement: The lens is kept per device

```meta
type: requirement
related: [.devbook/domain/brain/features.md#life-lens]
tests: [integration:dotnet:Backlog.Modules.Brain.UnitTests.FileSystem.BrainLifeLensChoiceTests.The_lens_is_all_until_chosen_and_survives_a_restart, integration:dotnet:Backlog.Modules.Brain.UnitTests.FileSystem.BrainLifeLensChoiceTests.All_writes_no_key, integration:dotnet:Backlog.Modules.Brain.UnitTests.FileSystem.BrainLifeLensChoiceTests.Changed_fires_only_when_the_lens_moves]
```

The system SHALL remember the chosen lens on this device, in the app's own settings, and write nothing into the Brain folder for it.

#### Scenario: A restart

- **Given** the reader picked *Personal*
- **When** the app starts again
- **Then** the pane shows the Brain under *Personal*
- **And** the Brain folder holds no file the lens wrote

## Repo links and backlinks

```meta
type: requirements
related: [.devbook/domain/brain/features.md#repo-links-and-backlinks]
```

> A Brain note's links into repository devbooks (local ADR 0092 §10).

### Requirement: A repo link opens the repository chapter

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainLinkTests.Following_a_gold_chip_asks_for_the_repository_chapter, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainLinkTests.A_configured_alias_with_its_section_resolves, integration:dotnet:Backlog.Modules.Devbook.UnitTests.BrainRepoLinkTests.A_repo_link_reads_as_alias_path_and_slug, integration:dotnet:Backlog.Desktop.UI.UnitTests.ShellWindowJumpsTests.A_repository_chapter_opens_one_more_devbook_window_every_time, integration:dotnet:Backlog.Desktop.UI.UnitTests.HomeRepositoryScopeTests.A_repository_chapter_found_on_the_Brain, e2e:dotnet:Backlog.EndToEndTests.BrainTests.A_repo_link_opens_the_repository_chapter_and_the_brain_stays_on_its_note]
```

The system SHALL open the named chapter in a new Devbook window when the reader follows a `repo:<alias>/<devbook path>#slug` link whose alias is configured.

#### Scenario: A configured alias

Proved by: scenarios.md#a-repo-link-opens-the-repository-chapter

### Requirement: The Brain window stays on its note after a repo link

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookWindowTests.The_Brain_window_keeps_its_note_when_a_link_is_followed_out_of_it, integration:dotnet:Backlog.Desktop.UI.UnitTests.HomeDevbookPaneTests.Pressed_while_the_Brain_window_is_open, e2e:dotnet:Backlog.EndToEndTests.BrainTests.A_repo_link_opens_the_repository_chapter_and_the_brain_stays_on_its_note]
```

The system SHALL keep the Brain window on its note when the reader follows a repo link, and bring that window forward when the reader presses the header's Brain button.

#### Scenario: Back from the repository chapter

Proved by: scenarios.md#the-brain-window-stays-on-its-note

### Requirement: An unknown alias is not an error

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainLinkTests.An_alias_this_machine_has_not_got_is_unresolved_and_says_so, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainLinkTests.A_note_draws_its_repo_links_as_chips_gold_when_resolved_and_dashed_when_not]
```

The system SHALL render a repo link whose alias is not configured on this machine as a dashed chip reading *not on this machine*.

#### Scenario: Another machine's repository

- **Given** a Brain note linking `repo:client-app/.devbook/domain/context-map.md`
- **And** no repository `client-app` is configured here
- **When** the pane shows the note
- **Then** the link is a dashed chip reading not on this machine
- **And** no error is shown

### Requirement: Backlinks reach only the owner and write nothing

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainLinkTests.A_linked_chapter]
```

The system SHALL read which Brain notes link to a repository chapter from the owner's own Brain database only, list them nowhere in the Devbook, and write nothing into the repository.

#### Scenario: A linked chapter

- **Given** two Brain notes link to a chapter of `backlog`
- **When** the reader opens that chapter in a Devbook window
- **Then** the window lists neither note
- **And** the repository's working tree is unchanged

## Bi-directional linking

```meta
type: requirements
related: [.devbook/domain/brain/features.md#bi-directional-linking]
```

> Linking Brain notes and tasks both ways through a note's
> `tasks` field (local ADR 0092 §3 and §11).

### Requirement: A task link is the task's id

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Devbook.UnitTests.BrainTaskLinkTests.A_task_id_is_a_guid_in_one_spelling, integration:dotnet:Backlog.Modules.Devbook.UnitTests.BrainTaskLinkTests.A_note_names_its_tasks_in_its_order_each_once_and_keeps_what_is_no_id, integration:dotnet:Backlog.Modules.Devbook.UnitTests.BrainTaskLinkTests.The_reader_asks_the_brain_s_own_database, integration:dotnet:Backlog.Modules.Devbook.UnitTests.BrainTaskLinkTests.A_brain_with_no_database_or_no_brain_links_no_task]
```

The system SHALL read each value of a Brain note's `tasks` field from the Brain's database as a task's stored id, a GUID compared case-insensitively and with or without braces.

#### Scenario: Two spellings of one task

- **Given** a Brain note whose `tasks` field holds a task's id in upper case and, in a later chapter, in lower case
- **When** the app reads the note's task links
- **Then** the note names that task once

### Requirement: A note lists the tasks it names

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainTaskLinkTests.A_note_lists_its_tasks_known_ones_followable_and_unknown_ones_dashed, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainTaskLinkTests.A_note_naming_no_task_draws_no_tasks_section, seam:dotnet:Backlog.UI.Components.UnitTests.BrainTaskLinkComponentTests.A_known_task_is_a_gold_chip_that_opens_it, seam:dotnet:Backlog.UI.Components.UnitTests.BrainTaskLinkComponentTests.An_unknown_task_is_a_dashed_chip_saying_so_with_nothing_to_press, integration:dotnet:Backlog.Desktop.UI.UnitTests.ShellWindowJumpsTests.A_task_followed_from_the_brain_shows_in_the_main_window_and_brings_it_forward, integration:dotnet:Backlog.Desktop.UI.UnitTests.ShellWindowJumpsTests.A_main_window_that_has_drawn_nothing_yet_is_shown_first_and_then_shows_the_task, integration:dotnet:Backlog.Desktop.UI.UnitTests.ShellWindowJumpsTests.A_main_window_on_settings_goes_back_to_the_shell_and_shows_the_task, integration:dotnet:Backlog.Desktop.UI.UnitTests.ShellWindowJumpsTests.In_a_browser_tab_the_main_window_shows_the_task_and_the_brain_tab_says_so, e2e:dotnet:Backlog.EndToEndTests.BrainTests.A_task_followed_from_the_brain_shows_in_the_main_window_and_the_brain_tab_says_so]
```

The system SHALL show in a Brain note's Properties panel a `tasks` row with one chip per task its `tasks` field names, opening it in the main window, or reading *not in this backlog* when the window's list lacks it.

#### Scenario: A known and an unknown task

- **Given** a Brain note naming a task this backlog holds and one it lacks
- **When** the pane shows the note
- **Then** the first shows as a chip that opens it
- **And** the second is a dashed chip reading not in this backlog

#### Scenario: A task followed from the Brain window

- **Given** the Brain window shows a note naming a task
- **And** the main window is hidden in the notification area
- **When** the person presses the task's chip
- **Then** the main window comes forward with that task open
- **And** the Brain window stays on its note

#### Scenario: A task followed in a browser

- **Given** the Brain and the main window each open in a browser tab
- **When** the person presses a task's chip in the Brain's tab
- **Then** the main window's tab opens that task
- **And** the Brain's tab says so

### Requirement: A task row counts the notes naming it, for the owner only

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Devbook.UnitTests.BrainTaskLinkTests.A_task_lists_the_notes_naming_it_in_title_order_each_once, integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.TasksPaneBrainNotesTests.A_row_named_by_brain_notes_carries_a_teal_badge_counting_them, integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.TasksPaneBrainNotesTests.With_no_brain_wired_no_row_carries_a_badge, integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.TasksPaneBrainNotesTests.Pressing_a_one_note_badge_opens_that_note, seam:dotnet:Backlog.UI.Components.UnitTests.BrainTaskLinkComponentTests.A_badge_with_no_note_draws_nothing, seam:dotnet:Backlog.UI.Components.UnitTests.BrainTaskLinkComponentTests.A_badge_with_several_notes_lists_them_and_opens_the_one_pressed]
```

The system SHALL draw on a task row a teal ◆ n note badge counting the notes in the owner's own Brain that name the task, opening the note in the Brain window.

#### Scenario: Two notes name a task

- **Given** two of the owner's notes name one task
- **When** the task list shows that task
- **Then** its row carries ◆ 2 notes marked only you see this
- **And** pressing it lists both notes to open

### Requirement: Create task links the task from its note

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Brain.UnitTests.BrainPickupTests.Create_task_files_a_draft_in_the_brain_scope_pointing_at_the_note_and_lists_it, integration:dotnet:Backlog.Modules.Brain.UnitTests.BrainPickupTests.Create_task_from_a_selected_line_takes_the_line_as_its_title, integration:dotnet:Backlog.Modules.Brain.UnitTests.BrainPickupTests.Create_task_on_a_note_naming_repositories_files_one_task_in_each, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainPickupTests.Create_task_takes_the_selected_line_and_says_the_note_lists_it, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainPickupTests.Create_task_with_nothing_selected_asks_for_the_note_itself]
```

The system SHALL make, from a Brain note's **Create task**, a draft task titled by the selected line or the note's title, filed in the Brain scope or the note's `repos`, referencing the note and listed in its `tasks`.

#### Scenario: A task from a selected line

- **Given** a Brain note with no `repos` and a line `- [ ] Buy boxes` selected in it
- **When** the reader presses Create task
- **Then** a draft task titled Buy boxes is filed in the Brain scope
- **And** the note's `tasks` lists its id

### Requirement: The open note shows the link a pickup wrote

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainPickupTests.Create_task_lists_the_new_task_on_the_open_note_at_once, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainPickupTests.A_link_the_note_refused_lists_no_task_the_note_does_not_name]
```

The system SHALL read the open note again once Create task has linked it, listing in its Properties panel every task its `tasks` field names, before the Brain database is rebuilt.

#### Scenario: The new task's chip without reopening the note

- **Given** a project note open in the Brain pane, its `tasks` field empty
- **When** the reader presses Create task and the pane says the note lists the task
- **Then** the note's `tasks` row shows the new task's chip without the note being opened again

### Requirement: A refused link keeps the work

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Brain.UnitTests.BrainPickupTests.A_note_whose_meta_block_does_not_parse_keeps_the_task_and_says_the_link_was_not_written, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainPickupTests.A_link_the_note_refused_is_said_as_a_warning_and_the_work_stays]
```

The system SHALL keep a task made from a note whose top `meta` block it cannot parse, and say the link was not written and why.

#### Scenario: A note with a broken meta block

- **Given** a Brain note whose `tasks` list is not closed on its line
- **When** the reader presses Create task
- **Then** the task is in the backlog
- **And** the note is unchanged
- **And** the pane says the link was not written into the note

### Requirement: A pickup that cannot run is disabled with its reason

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainPickupTests.Each_action_that_cannot_run_stays_disabled_with_its_reason]
```

The system SHALL show Create task disabled with its reason while no Brain folder is set.

#### Scenario: No Brain folder

- **Given** no Brain folder is set
- **When** the pane offers Create task
- **Then** Create task is disabled with its reason

### Requirement: A pickup on an unknown repository makes nothing

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Brain.UnitTests.BrainPickupTests.A_note_naming_a_repository_the_workspace_does_not_have_makes_nothing]
```

The system SHALL make no task from a note whose `repos` names a repository this workspace does not have.

#### Scenario: A note naming a repository the workspace does not have makes nothing

- **Given** a project note whose `repos` names a repository this workspace does not have
- **When** the reader presses Create task
- **Then** no task is made
- **And** the pane says why

## Atlas edges

```meta
type: requirements
related: [.devbook/domain/brain/features.md#atlas-edges]
```

> Drawing repo links in the Brain's atlas.

### Requirement: A resolved repo link is an edge to the repository chapter

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookBrainAtlasTests.One_link, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookBrainAtlasTests.Two_spellings_of_one_chapter, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookBrainAtlasTests.Following_the_chapter]
```

The system SHALL draw each resolved repo link in the Brain's atlas as an edge to a node for the repository chapter, labelled with the repository alias.

#### Scenario: One link

- **Given** a Brain note with a resolved repo link into `backlog`
- **When** the reader opens the Brain's atlas
- **Then** an edge labelled `backlog` runs from the note to a node for that chapter, in a group named `backlog`

#### Scenario: Two spellings of one chapter

- **Given** two Brain notes linking one chapter as `repo:backlog/.devbook/arc42/x.md` and `repo:Backlog/.arc42/x.md`
- **When** the reader opens the Brain's atlas
- **Then** one node stands for the chapter, with an edge from each note

#### Scenario: Following the chapter

- **Given** the Brain's atlas with a resolved repository node selected
- **When** the reader presses its chip
- **Then** a new Devbook window shows that repository's devbook at the chapter
- **And** the atlas stays open

### Requirement: An unresolved repo link is drawn dashed

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookBrainAtlasTests.Another_machine_s_repository]
```

The system SHALL draw a repo link this machine cannot resolve as a dashed edge.

#### Scenario: Another machine's repository

- **Given** a Brain note linking an alias not configured here
- **When** the reader opens the Brain's atlas
- **Then** the edge is dashed
- **And** its node is a hollow ring whose chip reads *not on this machine*

## Lobes atlas

```meta
type: requirements
related: [.devbook/domain/brain/features.md#lobes-atlas, .devbook/domain/brain/context.md#lobes-atlas]
```

> The one atlas that draws the Brain and every devbook as
> brains. All of them hold while `atlas-lobes` is on.

### Requirement: One atlas maps the Brain and every registered devbook

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.HomeWorkspaceSurfaceTests.With_the_lobes_flag_on_the_headers_atlas_takes_the_screen_and_its_option_returns_to_the_view, seam:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.The_atlas_offers_no_scope_switch_and_draws_the_shells_scope, seam:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.An_empty_shell_scope_draws_the_brain_and_every_registered_devbook_and_no_ghost, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookLobesTests.Each_scope_counts_its_regions_its_items_and_the_notes_linking_in, seam:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.The_foot_shows_the_hint_with_the_zoom_level_and_the_marker_turns_with_the_camera, seam:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.The_stylesheet_spaces_the_headline_from_the_title_as_the_design_does]
```

The system SHALL open one full-window atlas from the shell header that draws the Brain and the devbook of every registered repository as brains the reader rotates by dragging and zooms by scrolling.

#### Scenario: Opening from the header

- **Given** a Brain index and two registered repositories with devbooks
- **And** nothing is pressed in the header's repository scope
- **When** the reader opens the atlas from the shell header
- **Then** the atlas fills the window in All with the Brain and both devbooks

#### Scenario: Rotating and zooming

- **Given** the atlas is open
- **When** the reader drags across it before scrolling
- **Then** the drag rotates the brains and the scroll changes the zoom the atlas reports

#### Scenario: The headline

- **Given** the atlas is open in All
- **When** the reader reads its header
- **Then** the dash before the headline stands apart from the title, as in "ATLAS — Brain + 2 devbooks"

### Requirement: The map fills the atlas and its controls float over it

```meta
type: requirement
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.The_stylesheet_floats_every_part_over_a_full_bleed_map, seam:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.The_parts_are_siblings_of_the_atlas_in_the_order_the_eye_meets_them]
```

The system SHALL draw the map across the whole atlas in a window wider than 60rem, with the title, panel, scope card, controls, chips, list of marks and foot floating over it.

#### Scenario: A wide window

- **Given** the atlas at 1440 × 900
- **When** the reader opens it
- **Then** the map fills the atlas
- **And** the panel, the card, the controls, the chips, the list and the foot float over it

#### Scenario: Dragging on a control

- **Given** the atlas is open in a wide window
- **When** the reader drags or scrolls on the left panel, a chip or the list
- **Then** the camera does not move

### Requirement: A narrow window stacks the atlas in one column

```meta
type: requirement
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.The_stylesheet_stacks_a_narrow_window_in_one_column_with_the_panel_in_a_sheet, seam:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.The_panels_disclosure_names_the_panel_and_the_card_and_opens_the_sheet]
```

The system SHALL stack the atlas in one column in a window 60rem wide or narrower, with the panel and the scope card behind one disclosure, the map in view and nothing overlapping.

#### Scenario: A phone

- **Given** the atlas at 390 × 844
- **When** the reader opens it
- **Then** the chips keep one sideways-scrolling row
- **And** the panel and the card sit behind one disclosure
- **And** the map is in view with its list under it
- **And** nothing overlaps

### Requirement: The atlas draws the header's repository scope

```meta
type: requirement
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.The_atlas_offers_no_scope_switch_and_draws_the_shells_scope, seam:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.A_new_shell_scope_hands_the_renderer_a_new_layout_which_resets_the_camera, seam:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.Several_in_view_draw_all_with_only_those_scopes, seam:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.An_empty_shell_scope_draws_the_brain_and_every_registered_devbook_and_no_ghost, seam:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.The_shells_one_member_opens_its_scope_and_one_with_no_devbook_says_so, seam:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.A_shell_scope_change_lays_out_live_and_keeps_region_hides_labels_pause_and_tech, integration:dotnet:Backlog.Desktop.UI.UnitTests.HomeWorkspaceSurfaceTests.A_header_chip_press_lays_the_open_atlas_out_again, integration:dotnet:Backlog.Desktop.UI.UnitTests.HomeWorkspaceSurfaceTests.Opening_the_atlas_keeps_a_plural_scope_and_ctrl_on_a_chip_adds_to_it_while_it_has_the_screen, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookLobesAtlasTests.InView_keeps_the_scopes_their_nodes_and_the_edges_between_them]
```

The system SHALL draw the header's repository scope, one member alone and several or none as All around the Brain, re-laying out when the scope changes and saying in words when nothing in scope has a devbook.

#### Scenario: All

- **Given** the Brain and backlog pressed in the header's repository scope, with two registered devbooks
- **When** the reader opens the atlas
- **Then** it draws All with only those two: the Brain in the middle and backlog's devbook as a smaller brain beside it

#### Scenario: One devbook

- **Given** the atlas is open in All
- **When** the reader presses backlog's header chip alone
- **Then** only that devbook is drawn, by region, without the atlas reopening

#### Scenario: Nothing to draw

- **Given** only a repository with no devbook pressed in the header's repository scope
- **When** the reader opens the atlas
- **Then** the atlas says none in scope has a devbook and draws no map

### Requirement: An unregistered alias is a ghost devbook

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookLobesTests.An_unregistered_alias_is_a_ghost_scope_holding_only_the_named_chapters_in_the_links_words, seam:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.Ghosts_is_a_toggle_that_draws_every_ghost_in_all_and_is_absent_without_one, seam:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.A_ghost_row_steps_into_the_ghost_and_back_ghosts_off_or_a_shell_change_leaves_it, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookLobesAtlasTests.In_all_each_tag_carries_its_count_and_a_ghosts_says_it_is_not_registered, unit:dotnet:Backlog.UI.Components.UnitTests.LobesAnatomyScriptTests.A_ghost_scope_makes_no_dust_and_its_outline_is_stroked_dashed_in_the_ghost_ink, unit:dotnet:Backlog.UI.Components.UnitTests.LobesAnatomyScriptTests.At_any_angle_the_outline_hugs_the_turned_shell]
```

The system SHALL draw an alias the Brain links to that is not registered here as a dashed ghost devbook holding only the named chapters in the link's own words, shown in All while the Ghosts toggle is on.

#### Scenario: Another machine's repository

- **Given** Brain notes linking three chapters of an alias not registered here
- **When** the reader turns on Ghosts and presses the alias's row
- **Then** its brain alone is a dashed outline holding those three chapters, each named as its link wrote it

#### Scenario: Its tag in All

- **Given** a ghost devbook and a registered devbook with Ghosts on
- **When** the reader opens the atlas in All
- **Then** the registered devbook's tag gives its name and its count
- **And** the ghost's tag reads its alias and "· not registered"

### Requirement: A chapter of a devbook not indexed yet says the index is missing

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookLobesTests.A_chapter_of_a_devbook_not_indexed_yet_says_so_rather_than_that_it_is_no_chapter, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookLobesTests.A_chapter_an_indexed_devbook_does_not_hold_is_still_no_chapter_in_its_devbook, seam:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.A_chapter_of_a_devbook_not_indexed_yet_says_so_on_its_chip_as_the_card_does]
```

The system SHALL mark a named chapter of a registered devbook whose index is not built yet *its devbook is not indexed yet — see its scope card*, keeping *not a chapter in its devbook* for an indexed devbook.

#### Scenario: A devbook not indexed yet

- **Given** a Brain note linking a chapter of a registered devbook not indexed yet
- **When** the reader selects that chapter
- **Then** its chip reads *its devbook is not indexed yet — see its scope card*
- **And** the scope's card says "Not indexed yet"

#### Scenario: A chapter an indexed devbook does not hold

- **Given** a Brain note linking a path that a registered, indexed devbook has no chapter for
- **When** the reader selects that chapter in the atlas
- **Then** it is drawn dashed and its chip reads *not a chapter in its devbook*

### Requirement: A Brain note's region comes from its PARA area

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookLobesTests.A_brain_note_is_placed_by_its_para_area, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookLobesTests.The_para_field_wins_over_the_folder, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookLobesTests.An_area_declared_beyond_para_is_parietal, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookLobesTests.Archive_is_the_dust_and_no_region, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookLobesTests.The_brain_stem_holds_conventions_and_the_area_roots_and_occipital_the_repository_hubs, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookLobesTests.The_para_attribute_wins_over_the_folder_for_a_note_and_its_chapters, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookLobesTests.A_para_area_in_a_folder_of_another_name_keeps_its_region]
```

The system SHALL place a Brain note by PARA area: Projects in Frontal, Areas, Resources and declared areas in Parietal, People in Temporal, linked chapters in Occipital, Journal and inbox in Cerebellum, roots in Brain stem, Archive as outer dust.

#### Scenario: A project note

- **Given** a note in the Projects area
- **When** the reader opens the Brain scope
- **Then** the note is drawn in Frontal

#### Scenario: The para field wins

- **Given** a note in the Resources folder whose `para` field names Projects
- **When** the reader opens the Brain scope
- **Then** the note is drawn in Frontal, not Parietal

#### Scenario: A declared area beyond PARA

- **Given** a `CONVENTIONS.md` that declares an area `recipes`
- **When** the reader opens the Brain scope
- **Then** the notes in `recipes` are drawn in Parietal

#### Scenario: Archive

- **Given** a note in the Archive area
- **When** the reader opens the Brain scope
- **Then** the note is drawn in the outer dust and in no region

### Requirement: A devbook chapter's region comes from its folder

```meta
type: requirement
tests: [unit:dotnet:Backlog.UI.Components.UnitTests.LobesAnatomyScriptTests, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookLobesTests.A_devbook_chapter_is_placed_by_its_folder, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookLobesTests.A_convention_root_is_in_the_stem_not_its_folders_region, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookLobesTests.The_folder_mapping_covers_every_devbook_folder_in_either_layout]
```

The system SHALL place each devbook chapter by its folder: `architecture` in Frontal, `tech` in Parietal, `domain` in Temporal, `design` in Occipital, `ai` in Cerebellum, and convention and reading-order roots in the Brain stem.

#### Scenario: A decision record

- **Given** a devbook with a decision record under `architecture/adr/`
- **When** the reader opens that devbook's scope
- **Then** the record is drawn in Frontal

#### Scenario: A convention root

- **Given** a devbook whose `domain/` folder has a convention root
- **When** the reader opens that devbook's scope
- **Then** the root is drawn in the Brain stem, not Temporal

#### Scenario: Many roots

- **Given** a devbook with twenty-two convention and reading-order roots
- **When** the reader opens that devbook's scope at the default view
- **Then** its Brain stem draws the twenty-two as one cluster under the brain, inside the map

### Requirement: A devbook scope starts with technology hidden

```meta
type: requirement
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.Technology_starts_hidden_in_a_devbooks_scope_with_its_count_still_in_the_panel, seam:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.The_reader_shows_technology_with_its_chip_its_row_or_all, seam:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.A_ghost_devbooks_named_technology_starts_hidden_in_its_scope_and_in_all_and_shows_with_its_chip_or_tech]
```

The system SHALL start a devbook scope's Parietal region hidden until the reader turns it on with its chip, its panel row or All.

#### Scenario: Technology starts hidden

- **Given** a devbook with chapters under `tech/`
- **When** the reader opens that devbook's scope
- **Then** no `tech/` chapter is drawn on the map or listed beside it
- **And** its Parietal chip and panel row read not pressed

#### Scenario: The reader shows technology

- **Given** a devbook's scope with Parietal hidden
- **When** the reader presses the Parietal chip, its panel row or All
- **Then** the devbook's `tech/` chapters are drawn in Parietal and listed beside the map

### Requirement: The All scope starts with technology hidden

```meta
type: requirement
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.Technology_starts_hidden_in_all_and_the_tech_toggle_beside_labels_reads_not_pressed, seam:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.The_tech_toggle_shows_technology_in_all_and_leaves_each_scopes_own_chip_unchanged, seam:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.The_tech_toggle_is_alls_alone, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookLobesAtlasTests.The_index_in_all_leaves_out_the_regions_hidden_in_all, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookLobesAtlasTests.The_tech_regions_are_each_devbooks_parietal_ghosts_included_and_not_the_brains]
```

The system SHALL start every devbook's `tech/` chapters hidden in the All scope until the reader presses its Tech toggle, leaving each devbook scope's own Parietal chip unchanged.

#### Scenario: Technology starts hidden in All

- **Given** registered devbooks with chapters under `tech/`
- **When** the reader opens the All scope
- **Then** no devbook's `tech/` chapter is drawn or listed
- **And** the Tech toggle after Labels and Pause reads not pressed

#### Scenario: The reader shows technology in All

- **Given** the All scope with technology hidden
- **When** the reader presses the Tech toggle
- **Then** every devbook's `tech/` chapters are drawn in its Parietal region and listed
- **And** each devbook scope's own Parietal chip is unchanged

### Requirement: Brain and devbook marks keep their colours and bundles show the links

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookLobesAtlasTests.A_brain_mark_wears_the_brains_tone_in_the_index_and_a_devbook_mark_stays_gold, seam:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.The_component_stylesheet_paints_a_brain_mark_in_the_brains_accent]
```

The system SHALL draw Brain marks in `color-band-2` and devbook marks in gold, with a bundle from each Brain repository hub to the chapters the notes link, solid when the link resolves and dashed otherwise.

#### Scenario: Bundles in All

- **Given** Brain notes linking chapters of a registered devbook
- **When** the reader opens the All scope
- **Then** solid bundles run from the Brain's hub for that repository to those chapters

#### Scenario: The Brain hub in a devbook's scope

- **Given** Brain notes linking chapters of a registered devbook
- **When** the reader opens that devbook's scope
- **Then** a Brain hub floats beside the devbook with bundles to those same chapters

#### Scenario: An unresolved link

- **Given** a Brain note linking an alias not registered here
- **When** the reader opens the All scope
- **Then** the bundle from the Brain's hub for that alias is dashed

#### Scenario: The list beside the map

- **Given** the atlas in All
- **When** the reader reads the list beside the map
- **Then** each Brain note's mark is in `color-band-2` and each devbook chapter's is gold, as on the map

### Requirement: The panel and its controls act on the current scope

```meta
type: requirement
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.In_all_the_panel_lists_the_scopes_in_view_with_their_counts_and_a_row_asks_the_shell_for_it, seam:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.In_a_scope_the_panel_lists_its_six_regions_with_what_each_holds_and_its_count, seam:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.In_a_scope_the_top_right_has_labels_all_none_and_one_chip_per_region, seam:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.In_all_there_are_no_chips_and_no_all_or_none, seam:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.All_and_none_act_on_the_current_scope_only, seam:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.Labels_is_a_toggle_that_reports_its_state, seam:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.None_in_a_scope_hides_its_archive_dust_and_its_rows_and_all_brings_them_back, seam:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.The_show_all_tool_is_named_all_regions_and_starts_with_its_word, seam:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.Technology_starts_hidden_in_all_and_the_tech_toggle_beside_labels_reads_not_pressed, seam:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.Without_a_host_to_ask_alls_rows_are_a_plain_legend_and_its_card_offers_nothing]
```

The system SHALL list the scopes in the left panel in All and the six regions in a single scope, offering region chips, All and None only in a single scope, each acting on the current scope alone.

#### Scenario: None in one scope

- **Given** the atlas in the Brain scope with every region shown
- **And** a devbook's regions are all shown
- **When** the reader presses None before pressing that devbook's header chip
- **Then** the Brain's regions are hidden and the devbook's regions are all still shown

#### Scenario: The panel follows the scope

- **Given** the atlas in All
- **When** the reader presses the header's Brain chip alone
- **Then** the left panel, headed Anatomical regions, lists the six regions in place of the scopes
- **And** the chips at the top right are the six regions'

#### Scenario: A row opens a scope

- **Given** the atlas in All
- **When** the reader presses a devbook's row in the left panel
- **Then** the header's scope becomes that devbook alone and the atlas shows its scope

#### Scenario: None hides the Archive

- **Given** the atlas in the Brain scope with a note in the Archive
- **When** the reader presses None
- **Then** no mark is left on the map or row in the list, the archived note's included
- **And** pressing All brings the archived note back

#### Scenario: No chips in All

- **Given** the atlas in All
- **When** the reader looks at the top right
- **Then** there is no chip and no All or None

### Requirement: The scope card offers one action for its scope

```meta
type: requirement
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.The_scope_card_says_when_the_scope_was_last_indexed_and_offers_its_action, seam:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.The_card_raises_the_hosts_callback_and_the_atlas_draws_no_close_of_its_own, seam:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.The_stylesheet_scrolls_only_the_panels_rows_so_the_scope_card_stays_in_view, seam:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.Step_into_the_brain_asks_the_shell_for_the_brain, seam:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.A_ghost_row_steps_into_the_ghost_and_back_ghosts_off_or_a_shell_change_leaves_it, integration:dotnet:Backlog.Desktop.UI.UnitTests.HomeWorkspaceSurfaceTests.The_atlas_scope_card_opens_the_devbook_or_says_why_it_cannot]
```

The system SHALL show a scope card naming the scope, its counts, when its index was built and its one action: Open in the pane, Open devbook, Register repository or Step into the Brain.

#### Scenario: A devbook

- **Given** the atlas in a registered devbook's scope
- **When** the reader presses Open devbook on its card
- **Then** a new Devbook window shows that repository's devbook
- **And** the atlas stays open

#### Scenario: A ghost devbook

- **Given** the atlas in a ghost devbook's scope
- **When** the reader reads its card
- **Then** the card offers Register repository and Back to all scopes

#### Scenario: When it was indexed

- **Given** the Brain's index was built four minutes ago
- **When** the reader opens the Brain scope
- **Then** its card says "Indexed 4 minutes ago"

#### Scenario: A short window

- **Given** the atlas at 1440 by 900 on an unindexed devbook's scope
- **When** the reader reads its card
- **Then** the card and its action are in view without scrolling the panel
- **And** the rows above the card scroll instead

### Requirement: Without a Brain index the atlas offers to build one

```meta
type: requirement
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.With_no_brain_index_the_empty_state_offers_to_build_it_and_a_way_back_instead_of_a_map, seam:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.Build_the_index_now_builds_it_and_the_map_takes_the_empty_states_place, seam:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.A_build_that_fails_or_finds_nothing_says_why_and_keeps_the_offer, seam:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.A_host_that_cannot_build_the_index_offers_only_the_way_back, seam:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.While_the_index_builds_the_button_is_busy_says_so_and_a_second_press_starts_no_second_build, seam:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.An_atlas_opened_on_a_scope_over_the_empty_state_opens_there_once_the_index_is_built, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookLobesTests.The_lobes_source_builds_the_brains_index_through_the_refresher, seam:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.The_empty_states_header_names_the_brain_beside_the_title]
```

The system SHALL, with no Brain index yet, name the Brain beside the atlas's title, say it is not indexed and offer Build the index now and Back to notes instead of an empty map.

#### Scenario: A Brain never indexed

- **Given** a Brain folder whose index has not been built
- **When** the reader opens the atlas
- **Then** its header reads "Atlas" with the Brain's badge beside it
- **And** it offers Build the index now and Back to notes
- **And** it draws no map

#### Scenario: Building it

- **Given** the atlas shows that the Brain is not indexed yet
- **When** the reader presses Build the index now
- **Then** the index is built and the map takes the empty state's place

### Requirement: The foot shows the zoom and the orientation

```meta
type: requirement
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.The_foot_shows_the_hint_with_the_zoom_level_and_the_marker_turns_with_the_camera]
```

The system SHALL show under the map the drag and scroll hint with the zoom level, and an orientation marker that turns with the camera.

#### Scenario: The foot shows the hint with the zoom level and the marker turns with the camera

- **Given** the atlas at its default view
- **When** the reader scrolls to zoom in to 150%
- **Then** the hint ends with 150% and the orientation marker has turned with the camera

### Requirement: The keyboard browses the list without opening details

```meta
type: requirement
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.The_keyboard_arrows_through_the_list_without_opening_the_sheet_and_enter_opens_it, seam:dotnet:Backlog.UI.Components.UnitTests.GraphAtlasIndexTests.The_arrows_and_the_ends_move_the_active_row_and_leave_the_selection, seam:dotnet:Backlog.UI.Components.UnitTests.GraphAtlasIndexTests.Enter_or_space_selects_the_row_the_keyboard_is_on, seam:dotnet:Backlog.UI.Components.UnitTests.GraphAtlasIndexTests.Components_js_refuses_the_index_keys_default_at_the_keydown_and_lets_them_bubble, seam:dotnet:Backlog.UI.Components.UnitTests.GraphAtlasTests.Arrowing_the_index_spotlights_the_row_on_the_picture_and_enter_selects_it, seam:dotnet:Backlog.UI.Components.UnitTests.GraphAtlasTests.Clearing_the_selection_leaves_the_tab_stop_on_the_row_and_clears_the_spotlight]
```

The system SHALL keep the marks list one tab stop: arrows, Home and End move focus and spotlight between rows without opening details, Enter or Space opens them, and Escape closes them, refocusing the row.

#### Scenario: Arrowing down the list

- **Given** the atlas in the Brain scope with no mark selected
- **When** the reader presses the down arrow in the list
- **Then** the focus and the map's spotlight move from the first mark to the second
- **And** no details are open

#### Scenario: Opening and closing a mark's details

- **Given** the reader has arrowed to a mark in the list
- **When** the reader presses Enter
- **Then** that mark's details open
- **And** Escape closes them with the focus back on its row

### Requirement: Every atlas control is a full-size button

```meta
type: requirement
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.Every_control_of_the_atlas_is_a_real_button, seam:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.Every_control_of_the_empty_state_is_a_real_button, seam:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.The_stylesheet_gives_every_atlas_control_a_44px_target_and_a_focus_ring]
```

The system SHALL make every control of the atlas a real button at least 44 px square with a visible focus ring, and every toggle report `aria-pressed`.

#### Scenario: A region chip

- **Given** the atlas in the Brain scope
- **When** the reader tabs to a region chip
- **Then** the chip is at least 44 px square with a focus ring
- **And** it reports whether it is pressed

### Requirement: Selecting a mark opens its details and follows it into the Devbook

```meta
type: requirement
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.A_brain_note_offers_to_open_in_the_pane, seam:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.A_resolved_chapter_opens_its_devbook_and_a_dashed_one_says_why_it_cannot, seam:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.A_devbook_chapter_no_note_links_to_still_opens_in_its_devbook, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneChapterNavigationTests.A_request_with_an_anchor_into_an_arc42_chapter_brings_the_heading_into_view, unit:dotnet:Backlog.UI.Components.UnitTests.BacklogRevealHeadingScriptTests]
```

The system SHALL open a mark's details when the reader selects it, and open from them a note in the Brain window and a chapter or gold chip in a new Devbook window, at its heading.

#### Scenario: Selecting a mark

- **Given** the atlas is open in the All scope
- **When** the reader selects a devbook chapter's mark in the list beside the map
- **Then** its details open, offering to open the chapter in its devbook

#### Scenario: A dashed chip

- **Given** a chapter a note links to in a repository not registered here
- **When** the reader selects its mark
- **Then** its details show the dashed chip with the reason it cannot be followed
- **And** they offer nothing to press

#### Scenario: A chapter that is a heading inside a file

- **Given** the atlas shows *Quality Goals*, a heading in `.devbook/architecture/01-introduction-and-goals.md`
- **When** the reader selects its mark and opens it
- **Then** a new Devbook window opens that file scrolled to *Quality Goals*
- **And** the atlas stays open

### Requirement: The Brain's Atlas button follows the flag

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneAtlasTests.On_the_brain_the_atlas_button_asks_the_shell_for_the_atlas, integration:dotnet:Backlog.Desktop.UI.UnitTests.ShellWindowJumpsTests.The_brains_atlas_opens_in_one_window_on_the_brain, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookWindowTests.The_Brain_window_keeps_its_note_when_a_link_is_followed_out_of_it, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookWindowTests.Flag_off, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookWindowTests.An_atlas_window_opened_from_the_Brain_reports_the_Brain, integration:dotnet:Backlog.Desktop.UI.UnitTests.ShellWindowReopenPlanTests.Remembered_on_the_Brain, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookWindowTests.Atlas_already_open_on_another_scope, integration:dotnet:Backlog.Desktop.UI.UnitTests.BrowserTabShellWindowsTests.Any_tab_of_a_surface_is_found_by_its_name]
```

The system SHALL open the one Atlas window on the Brain from the Brain window's Atlas button, or bring the open one forward on the Brain, with the Lobes atlas while `atlas-lobes` is on and today's atlas otherwise.

#### Scenario: Flag on

- **Given** `atlas-lobes` is on and no Atlas window is open
- **When** the reader presses Atlas in the Brain window
- **Then** the Lobes atlas opens on the Brain in a window of its own
- **And** the Brain window stays on its note

#### Scenario: Atlas already open

- **Given** the Atlas window is open behind the Brain window
- **When** the reader presses Atlas in the Brain window
- **Then** that Atlas window comes forward
- **And** no second one opens

#### Scenario: Atlas already open on another scope

- **Given** `atlas-lobes` is on and the open Atlas window is scoped to `docs`
- **When** the reader presses Atlas in the Brain window
- **Then** that Atlas window comes forward, scoped to the Brain

#### Scenario: Flag off

- **Given** `atlas-lobes` is off
- **When** the reader presses Atlas in the Brain window
- **Then** today's atlas of the Brain opens in a window of its own
- **And** the Brain window stays on its note

#### Scenario: Remembered on the Brain

- **Given** an Atlas window opened from the Brain window and remembered
- **When** the app starts again
- **Then** that Atlas window reopens on the Brain

### Requirement: A drag turns the brains like a globe in the hand

```meta
type: requirement
tests: [unit:dotnet:Backlog.UI.Components.UnitTests.LobesCameraScriptTests.A_fling_slows_and_comes_to_rest_within_a_second_and_a_half, unit:dotnet:Backlog.UI.Components.UnitTests.LobesCameraScriptTests.One_long_frame_moves_the_camera_as_far_as_two_short_ones, integration:dotnet:Backlog.UI.Components.UnitTests.LobesRendererScriptTests.Dragging_across, integration:dotnet:Backlog.UI.Components.UnitTests.LobesRendererScriptTests.A_fling_slows_and_comes_to_rest_within_a_second_and_a_half, integration:dotnet:Backlog.UI.Components.UnitTests.LobesRendererScriptTests.A_click_is_no_fling, integration:dotnet:Backlog.UI.Components.UnitTests.LobesRendererScriptTests.Catching_a_spin]
```

The system SHALL turn the near face of a brain with the pointer on both axes while the reader drags, and carry a brisk drag on after release until it comes to rest.

#### Scenario: Dragging across

- **Given** the brains are at rest
- **When** the reader drags to the right across the map
- **Then** the near face of the brains moves to the right with the pointer

#### Scenario: A fling slows and comes to rest within a second and a half

- **Given** the atlas is open
- **When** the reader drags quickly across it and lets go while moving
- **Then** the brains keep turning the same way and come to rest within about a second and a half

#### Scenario: A click is no fling

- **Given** the brains are at rest
- **When** the reader presses and releases on a mark without moving the pointer
- **Then** the camera stays where it was and the mark's details open

#### Scenario: Catching a spin

- **Given** the brains are still turning after a fling
- **When** the reader presses on a mark
- **Then** the brains stop where they are and no details open

### Requirement: A scroll zooms toward the pointer

```meta
type: requirement
tests: [unit:dotnet:Backlog.UI.Components.UnitTests.LobesCameraScriptTests.A_zoom_keeps_the_point_under_the_cursor_where_it_is, unit:dotnet:Backlog.UI.Components.UnitTests.LobesCameraScriptTests.The_pan_is_held_at_the_centre_until_zoomed_in_and_never_past_the_edge, unit:dotnet:Backlog.UI.Components.UnitTests.LobesCameraScriptTests.An_easing_closes_on_its_target_and_then_stops_there, integration:dotnet:Backlog.UI.Components.UnitTests.LobesRendererScriptTests.Zooming_at_the_pointer, integration:dotnet:Backlog.UI.Components.UnitTests.LobesRendererScriptTests.At_the_limit, seam:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.At_the_limit]
```

The system SHALL zoom toward the point under the pointer when the reader scrolls, easing to each step and staying between half and 2.4 times.

#### Scenario: Zooming at the pointer

- **Given** the atlas is open
- **When** the reader scrolls in with the pointer on a mark away from the centre
- **Then** the zoom eases to its new level and the mark stays under the pointer

#### Scenario: At the limit

- **Given** the atlas is zoomed in to 2.4 times
- **When** the reader scrolls in again
- **Then** the zoom stays at 2.4 times and the foot still reads 240%

### Requirement: A new layout eases the camera home

```meta
type: requirement
tests: [unit:dotnet:Backlog.UI.Components.UnitTests.LobesCameraScriptTests.The_scope_curve_starts_at_rest_ends_at_rest_and_never_turns_back, unit:dotnet:Backlog.UI.Components.UnitTests.LobesCameraScriptTests.Easing_home_takes_the_short_way_round_however_far_the_idle_turn_wound, seam:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.A_new_shell_scope_hands_the_renderer_a_new_layout_which_resets_the_camera]
```

The system SHALL ease the camera from the last view to the default view, the short way round, when the header's scope or the Ghosts toggle changes what the atlas draws.

#### Scenario: The scope curve starts at rest, ends at rest and never turns back

- **Given** the reader has turned the brains in All
- **When** the reader presses a devbook's header chip alone
- **Then** the camera turns through the views in between and settles on the default view within a second

#### Scenario: Easing home takes the short way round however far the idle turn wound

- **Given** the brains have turned on their own for several minutes
- **When** the reader changes the header's scope
- **Then** the camera turns less than half a turn on its way to the default view

### Requirement: A region or Labels toggle leaves the camera as it was

```meta
type: requirement
tests: [integration:dotnet:Backlog.UI.Components.UnitTests.LobesRendererScriptTests.A_toggle_mid_turn]
```

The system SHALL keep the camera's view and its motion when the reader shows or hides a region or turns Labels on or off.

#### Scenario: A toggle mid-turn

- **Given** the brains are turning
- **When** the reader hides a region or turns Labels off
- **Then** the brains keep turning from where they were, with no jump

### Requirement: The brains turn on their own only while nobody uses them

```meta
type: requirement
tests: [unit:dotnet:Backlog.UI.Components.UnitTests.LobesCameraScriptTests.The_idle_turn_waits_its_delay_then_ramps_in_over_transition_slow, unit:dotnet:Backlog.UI.Components.UnitTests.LobesCameraScriptTests.The_idle_turn_is_slow_enough_to_take_about_a_hundred_seconds_a_turn, unit:dotnet:Backlog.UI.Components.UnitTests.LobesCameraScriptTests.Resuming_after_a_pause_waits_the_delay_from_the_resume_then_eases_in, unit:dotnet:Backlog.UI.Components.UnitTests.LobesCameraScriptTests.Any_other_hand_over_keeps_the_last_input_it_remembers, seam:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.Pause_is_a_toggle_that_holds_the_idle_turn, seam:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.Pausing_changes_nothing_but_the_idle_turn, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookLobesAtlasTests.The_idle_turn_is_on_unless_paused_and_passes_through]
```

The system SHALL turn the brains slowly on their own only after four seconds without input, stop at once on any press, scroll or hover on a mark, and hold the turn while Pause is pressed.

#### Scenario: Left alone

- **Given** the atlas is open with the brains at rest
- **When** the reader leaves the map untouched for four seconds
- **Then** the brains start turning slowly, about one turn in a hundred seconds

#### Scenario: Coming back

- **Given** the brains are turning on their own
- **When** the reader presses on the map
- **Then** the turn stops at once
- **And** it starts again only after four more seconds without input

#### Scenario: Pausing

- **Given** the brains are turning on their own
- **When** the reader presses Pause
- **Then** the brains stop
- **And** Pause reads pressed until it is pressed again

#### Scenario: Resuming

- **Given** the reader has paused the brains
- **When** the reader presses Pause again
- **Then** the brains wait four seconds without input before easing into the turn

### Requirement: Reduced motion holds the atlas still

```meta
type: requirement
tests: [integration:dotnet:Backlog.UI.Components.UnitTests.LobesRendererScriptTests.Reduced_motion, integration:dotnet:Backlog.UI.Components.UnitTests.LobesRendererScriptTests.Waiting_under_reduced_motion]
```

The system SHALL, under reduced motion, turn the brains only while a drag lasts, land a scroll and a new layout at once, and never turn the brains on their own.

#### Scenario: Reduced motion

- **Given** reduced motion is on
- **When** the reader drags quickly and lets go
- **Then** the brains turn only until the release
- **And** a scroll or a new layout lands at once

#### Scenario: Waiting under reduced motion

- **Given** reduced motion is on and the atlas is open
- **When** the reader leaves the map untouched for longer than four seconds
- **Then** the brains do not move

## Capture into the Brain

```meta
type: requirements
related: [.devbook/domain/brain/features.md#capture-into-the-brain]
```

> Writing a new note into the Brain, from the pane and from
> Inbox triage.

### Requirement: Capture writes a note into the inbox area

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainCaptureTests.Capture_writes_a_note_into_inbox_and_opens_it, integration:dotnet:Backlog.Modules.Brain.UnitTests.FileSystem.BrainNoteWriterTests.A_capture_lands_in_inbox_under_the_para_default, integration:dotnet:Backlog.Modules.Brain.UnitTests.FileSystem.BrainNoteWriterTests.A_capture_lands_in_the_area_the_conventions_name_the_inbox, integration:dotnet:Backlog.Modules.Brain.UnitTests.FileSystem.BrainNoteWriterTests.A_taken_name_gets_the_next_free_one_and_nothing_is_overwritten, e2e:dotnet:Backlog.EndToEndTests.BrainTests.Capture_writes_a_note_into_the_inbox_area_and_typed_structure_stays_text]
```

The system SHALL write a capture's title and body as a new note with a `meta` block in the Brain's inbox area.

#### Scenario: The PARA default

- **Given** a Brain under the PARA default
- **When** the reader captures the title "Ideas for the sync" with a body
- **Then** a new note in `_inbox` carries that title, that body and a `meta` block

### Requirement: Typed text never becomes structure

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.Devbook.UnitTests.BrainNoteTextTests, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainCaptureTests.Typed_structure_is_written_as_text, integration:dotnet:Backlog.Modules.Brain.UnitTests.InboxBrainTargetTests.A_typed_fence_in_an_inbox_note_stays_text, e2e:dotnet:Backlog.EndToEndTests.BrainTests.Capture_writes_a_note_into_the_inbox_area_and_typed_structure_stays_text]
```

The system SHALL write a capture's text so that no heading, fence or `meta` block typed into it becomes the note's structure.

#### Scenario: A typed fence

- **Given** a capture body holding a line of three backticks followed by `meta`
- **When** the reader captures it
- **Then** the note has one `meta` block, its own
- **And** the typed line reads back as text

### Requirement: To Brain writes a note and nothing on the feed

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Brain.UnitTests.InboxBrainTargetTests.An_inbox_note_becomes_a_brain_note_with_its_title_and_body, seam:dotnet:Backlog.Modules.Inbox.UnitTests.RouteToBrainTests.An_inbox_note_keeps_its_title_and_body_and_stays_on_the_phone]
```

The system SHALL write an Inbox item routed **To Brain** as a note in the Brain's inbox area, keeping its title and body, and put no `note` document for it on the task feed.

#### Scenario: An Inbox note

- **Given** an Inbox note titled "Standup"
- **When** the reader routes it To Brain
- **Then** the Brain's inbox area holds a note titled "Standup" with the same body
- **And** the item is routed

### Requirement: A target outside the Brain's areas writes nothing

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Brain.UnitTests.FileSystem.BrainNoteWriterTests.A_target_that_is_not_an_area_writes_nothing]
```

The system SHALL write a note only into the Brain's inbox area, an area or a folder below one, and write nothing, saying why, for any other target.

#### Scenario: A target that is not an area writes nothing

- **Given** a Brain under the PARA default
- **When** a capture names a target outside the Brain's areas
- **Then** no file is written
- **And** the writer says the target is not one of the Brain's areas

### Requirement: Capture overwrites no note

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Brain.UnitTests.FileSystem.BrainNoteWriterTests.A_taken_name_gets_the_next_free_one_and_nothing_is_overwritten]
```

The system SHALL name a new note after its title and, when that name is taken in its folder, give it the next free name with `-2`, `-3` and on, leaving the note already there unchanged.

#### Scenario: A taken name gets the next free one and nothing is overwritten

- **Given** the inbox area holds `ideas-for-the-sync.md`
- **When** the reader captures the title "Ideas for the sync"
- **Then** the new note is `ideas-for-the-sync-2.md`
- **And** the first note is unchanged

## MCP Brain scope

```meta
type: requirements
related: [.devbook/domain/brain/features.md#mcp-brain-scope]
```

> The knowledge tools the app serves over MCP, on the Brain.

### Requirement: The knowledge tools take the Brain scope

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Devbook.UnitTests.Mcp.BrainScopeToolsTests.Reading_a_brain_note_answers_its_text, integration:dotnet:Backlog.Modules.Devbook.UnitTests.Mcp.BrainScopeToolsTests.The_brain_scope_lists_the_brain_as_its_one_context, integration:dotnet:Backlog.Modules.Devbook.UnitTests.Mcp.BrainScopeToolsTests.Listing_brain_remarks_answers_the_written_live_ones_on_the_brain, integration:dotnet:Backlog.Modules.Devbook.UnitTests.Mcp.BrainScopeToolsTests.A_brain_remark_is_resolved_under_the_brain_scope, integration:dotnet:Backlog.Modules.Devbook.UnitTests.Mcp.BrainScopeToolsTests.A_blank_repository_is_still_required_rather_than_read_as_the_brain]
```

The system SHALL answer the tools that list knowledge contexts, read a chapter, and list and resolve remarks for the Brain's reserved scope as they do for a repository alias.

#### Scenario: Reading a Brain note

- **Given** a Brain note in `projects`
- **When** an assistant reads it through the read-chapter tool with the Brain scope `#brain` and the path `projects/plan.md`
- **Then** the tool answers with the note's text

### Requirement: The capture tool writes into the inbox area

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Devbook.UnitTests.Mcp.BrainScopeToolsTests.A_capture_lands_in_the_inbox_area_and_reads_back_as_written, integration:dotnet:Backlog.Modules.Devbook.UnitTests.Mcp.BrainScopeToolsTests.A_second_capture_under_the_same_title_never_overwrites_the_first]
```

The system SHALL write a note sent to the capture tool into the Brain's inbox area through the writer the pane's Capture uses.

#### Scenario: An assistant captures

- **Given** a Brain folder is set
- **When** an assistant calls the capture tool with a title and a body
- **Then** a new note with that title and body is in the Brain's inbox area

### Requirement: An empty repository is not the Brain

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Devbook.UnitTests.Mcp.BrainScopeToolsTests.A_blank_repository_is_still_required_rather_than_read_as_the_brain]
```

The system SHALL refuse an empty repository argument on the knowledge tools as missing, naming both a repository's `owner/name` and `#brain`, and SHALL read no Brain note for it.

#### Scenario: A blank repository is still required rather than read as the brain

- **Given** a Brain folder is set
- **When** an assistant calls a knowledge tool with an empty repository
- **Then** the tool answers that the repository is missing, naming `owner/name` and `#brain`
- **And** no Brain note is read

### Requirement: A Brain note is read only by its path inside the Brain

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Devbook.UnitTests.Mcp.BrainScopeToolsTests.A_path_rooted_somewhere_else_is_refused, integration:dotnet:Backlog.Modules.Devbook.UnitTests.Mcp.BrainScopeToolsTests.A_note_reached_through_a_link_is_refused]
```

The system SHALL read a Brain note over MCP only by its path from the Brain's root, and refuse a path under a dot-folder, a path rooted elsewhere, or a note reached through a link out of the folder.

#### Scenario: A path rooted somewhere else is refused

- **Given** a Brain folder is set
- **When** an assistant reads an absolute path outside the Brain with the scope `#brain`
- **Then** the tool refuses the path

#### Scenario: A note reached through a link is refused

- **Given** a Brain folder holding a link to a folder outside it
- **When** an assistant reads a note through that link with the scope `#brain`
- **Then** the tool refuses the path

### Requirement: A remark is resolved only under its own scope

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Devbook.UnitTests.Mcp.BrainScopeToolsTests.A_brain_remark_asked_under_a_repository_is_refused, integration:dotnet:Backlog.Modules.Devbook.UnitTests.Mcp.BrainScopeToolsTests.A_repository_remark_asked_under_the_brain_is_refused]
```

The system SHALL resolve a remark over MCP only under the scope it was left in, the Brain or its repository, and refuse it under the other.

#### Scenario: A brain remark asked under a repository is refused

- **Given** a remark left on a Brain note
- **When** an assistant resolves it under a repository's `owner/name`
- **Then** the tool refuses it
- **And** the remark stays open

#### Scenario: A repository remark asked under the brain is refused

- **Given** a remark left on a repository chapter
- **When** an assistant resolves it under `#brain`
- **Then** the tool refuses it
- **And** the remark stays open

## PARA default gains someday

```meta
type: requirements
related: [.devbook/domain/brain/features.md#para-organization, .devbook/domain/brain/domain.md#para-category, .devbook/domain/brain/domain.md#knowledge-note, .devbook/architecture/adr/0100-inbox-capture-and-clarify.md]
```

> Local ADR 0100 decides these. Only the first is built. The tab order follows plan `brain-lens-journal-books`: `someday` moved after `resources`, and People and the journal became collections.

### Requirement: The PARA default holds someday after resources

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.Devbook.UnitTests.BrainNoteDestinationsTests.The_para_default_set_has_six_areas_with_someday_after_resources, unit:dotnet:Backlog.Modules.Devbook.UnitTests.BrainNoteDestinationsTests.A_brain_declaring_its_own_areas_gets_no_someday, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainModeTests.With_no_areas_declared_the_six_para_areas_then_the_collections_are_the_tabs]
```

The system SHALL show, for a Brain declaring no areas, `_inbox`, `projects`, `areas`, `resources`, `someday` and `archive` in that order, then the default collections, and add no `someday` to a Brain declaring its own.

#### Scenario: No declaration

- **Given** a `CONVENTIONS.md` declaring no areas
- **And** no other top folder holds a note
- **When** the pane shows the Brain
- **Then** it shows `_inbox`, `projects`, `areas`, `resources`, `someday` and `archive` in order
- **And** the collections follow after a divider

#### Scenario: Declared areas

- **Given** a `CONVENTIONS.md` declaring the areas *Work* (`work`) and *Home life* (`home`)
- **And** no other top folder holds a note
- **When** the pane shows the Brain
- **Then** it shows the tabs *Work* and *Home life* and no *Someday* tab

### Requirement: The app never writes a review date

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Brain.UnitTests.FileSystem.BrainNoteLinkWriterTests.A_link_written_beside_a_review_date_never_touches_it]
```

The system SHALL read a note's optional `review` date and SHALL never add, change or remove it, through capture, To Brain or the link writer.

#### Scenario: A link written beside a review date never touches it

- **Given** a note whose top `meta` block says `review: 2026-12-01`
- **When** the app appends a task id to the note's `tasks` field
- **Then** the block still says `review: 2026-12-01`, byte for byte

### Requirement: A note's review date comes due

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Brain.UnitTests.Storage.BrainReviewDateReaderTests.The_notes_whose_review_date_has_come_arrive_oldest_first, integration:dotnet:Backlog.Modules.Brain.UnitTests.Storage.BrainReviewDateReaderTests.A_later_day_brings_the_future_review_in_and_a_headings_review_never, integration:dotnet:Backlog.Modules.Brain.UnitTests.Mcp.BrainReviewToolTests.It_answers_the_due_notes_and_the_warnings_for_today]
```

The system SHALL answer, to the app and through `list_brain_reviews`, the notes whose top block's `review` date is on or before a given day, oldest first.

#### Scenario: A review date that has come

- **Given** a note whose top `meta` block says `review: 2026-11-01`
- **When** the app asks for the notes due on 2026-11-11
- **Then** the note is in the answer, with its date

### Requirement: A review value that is no date is a warning

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Brain.UnitTests.Storage.BrainReviewDateReaderTests.An_unreadable_date_is_a_warning_and_the_rest_still_answer, integration:dotnet:Backlog.Modules.Brain.UnitTests.Mcp.BrainReviewToolTests.It_answers_the_due_notes_and_the_warnings_for_today]
```

The system SHALL report a `review` value that is not a `YYYY-MM-DD` date as a warning beside the due notes, never as an error.

#### Scenario: A review value that is no date

- **Given** a note whose top `meta` block says `review: next week`
- **When** the app asks for the notes due on any day
- **Then** the note is a warning outside the due notes
- **And** the other notes still answer

## Tabs, lens folders and collections

```meta
type: requirements
related: [.devbook/domain/brain/features.md#para-organization, .devbook/domain/brain/features.md#life-lens, .devbook/domain/brain/features.md#collections, .devbook/architecture/adr/0092-the-brain-a-personal-devbook-and-its-own-context.md]
```

### Requirement: A lens folder is no tab

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.Devbook.UnitTests.BrainConventionsTests.A_lens_folder_is_no_tab_and_merges_into_the_areas_it_names, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookMenuBrainTests.A_lens_folder_lists_inside_the_areas_it_names_and_an_ignored_path_nowhere, unit:dotnet:Backlog.Modules.Devbook.UnitTests.BrainConventionsTests.Without_an_areas_tab_a_lens_folder_keeps_a_tab_of_its_own]
```

The system SHALL show no tab for a lens folder, listing its subfolder named like an area's folder in that area's tab and the rest under Areas in a group named after the lens folder.

#### Scenario: A Work lens folder

- **Given** a `CONVENTIONS.md` listing `Work` under `## Lens`
- **And** notes in `Work/projects/` and `Work/customers/`
- **When** the pane shows the Brain
- **Then** there is no Work tab
- **And** the Projects tab lists `Work/projects` as a Work row
- **And** the Areas tab lists `Work/customers` in a Work group

### Requirement: A collection lists its notes by type

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Brain.UnitTests.BrainCollectionTabsTests.A_collection_lists_every_note_of_its_type_wherever_it_is_filed, integration:dotnet:Backlog.Modules.Brain.UnitTests.BrainCollectionTabsTests.The_collections_follow_the_areas_after_a_divider, integration:dotnet:Backlog.Modules.Brain.UnitTests.BrainCollectionTabsTests.A_folder_named_after_a_collection_is_its_folder_and_its_notes_are_not_listed_again, unit:dotnet:Backlog.Modules.Devbook.UnitTests.BrainConventionsTests.A_folder_named_after_a_collection_is_the_collection_s_not_an_area]
```

The system SHALL show, after the area tabs, one tab per declared collection, or the default five, listing every note whose `meta` block names its `type` or that sits in its top folder, leaving front-matter-only notes out.

#### Scenario: Books filed in two places

- **Given** a `book` note in `resources/books/` and another in `Work/resources/`
- **And** a note whose only `type` is in `---` front matter
- **When** the reader opens the Books tab
- **Then** it lists the two `book` notes and not the front-matter one

### Requirement: A deeper ignored folder is in no tab

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.Devbook.UnitTests.BrainConventionsTests.A_deeper_ignored_folder_is_a_path_not_an_area_folder, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookMenuBrainTests.A_lens_folder_lists_inside_the_areas_it_names_and_an_ignored_path_nowhere]
```

The system SHALL list no note under a folder path `CONVENTIONS.md` lists under `## Ignore`, such as `archive/processed`, in any tab until Show hidden is on.

#### Scenario: Processed originals

- **Given** `archive/processed` listed under `## Ignore`
- **And** notes in `archive/` and `archive/processed/`
- **When** the reader opens the Archive tab
- **Then** it lists the note in `archive/` and not those in `archive/processed/`

## Journal

```meta
type: requirements
related: [.devbook/domain/brain/features.md#journal, .devbook/domain/brain/domain.md#journal-day, .devbook/architecture/adr/0092-the-brain-a-personal-devbook-and-its-own-context.md]
```

> The journal on the desktop (local ADR 0092 §15). The phone's journal note kind
> reaches a day through the same appender once it lands.

### Requirement: The Journal tab opens on today with its days

```meta
type: requirement
related: [.devbook/domain/brain/features.md#journal]
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainJournalTests.The_journal_tab_opens_on_today_with_its_days_list_instead_of_the_tree, integration:dotnet:Backlog.Modules.Brain.UnitTests.FileSystem.BrainJournalTests.The_days_list_newest_first_with_their_entry_counts]
```

The system SHALL show on the Journal tab today's day and file, and a list of every day with a file, newest first with its entry count, today first even before its first entry.

#### Scenario: A morning with an older day

- **Given** a journal with a file for 27 November holding two entries
- **And** none yet for today
- **When** the reader opens the Journal tab
- **Then** it shows Monday 30 November and `journal/2026/11/2026-11-30.md`
- **And** the days list reads today with 0 before Friday 27 with 2

### Requirement: An open Journal turns the day at midnight

```meta
type: requirement
related: [.devbook/domain/brain/features.md#journal]
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainJournalTests.An_open_journal_on_today_turns_the_day_at_midnight, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainJournalTests.The_day_turns_at_midnight_even_when_midnight_passes_while_the_first_read_still_runs, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainJournalTests.A_past_day_picked_by_hand_stays_past_midnight_and_the_list_names_the_new_today]
```

The system SHALL, when the Journal tab is left open past midnight on today, show the new today with its entry box, and SHALL keep a past day the reader picked, naming the new today in the days list.

#### Scenario: Still up after midnight

- **Given** the Journal tab open on Monday 30 November
- **When** the clock passes midnight
- **Then** it shows Tuesday 1 December, `journal/2026/12/2026-12-01.md` and the entry box

### Requirement: A clarify Journal outcome adds its entry once

```meta
type: requirement
related: [.devbook/domain/brain/features.md#clarify-queue, .devbook/domain/brain/features.md#journal]
tests: [integration:dotnet:Backlog.Modules.Brain.UnitTests.FileSystem.BrainInboxTests.Journal_retried_after_a_failed_stamp_adds_the_entry_once, integration:dotnet:Backlog.Modules.Brain.UnitTests.FileSystem.BrainInboxTests.Journal_starts_todays_day_appends_the_note_and_moves_the_original]
```

The system SHALL, when a clarify Journal outcome is retried after its entry was appended but the note was not set aside, set the note aside without appending the entry to that day's file again.

#### Scenario: The stamp failed, then the retry

- **Given** the Journal outcome appended *Gutter* but could not set the note aside
- **When** the reader presses Journal again on the note still in the inbox
- **Then** today's file holds the *Gutter* entry once
- **And** the note is stamped and moved

### Requirement: An entry is a timed line, tagged with the lens

```meta
type: requirement
related: [.devbook/domain/brain/features.md#journal, .devbook/domain/brain/features.md#life-lens]
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainJournalTests.Enter_appends_a_timed_line_tagged_with_the_lens_and_the_task_toggle_makes_it_a_task, integration:dotnet:Backlog.Modules.Brain.UnitTests.FileSystem.BrainJournalTests.A_line_is_written_with_its_time_task_mark_and_lens_tag_on_one_line, integration:dotnet:Backlog.Modules.Brain.UnitTests.FileSystem.BrainJournalTests.The_first_entry_creates_the_day_from_the_brain_s_own_template, integration:dotnet:Backlog.Modules.Brain.UnitTests.FileSystem.BrainJournalTests.Without_a_template_of_its_own_the_shipped_one_is_used_and_later_entries_append, integration:dotnet:Backlog.Modules.Brain.UnitTests.FileSystem.BrainJournalTests.A_line_parses_into_its_time_words_life_task_and_source]
```

The system SHALL append `- HH:MM <text>` to today's file on Enter, tagged `#work` or `#personal` under that lens and `[ ]` while **→ task** is on, creating the file from the journal template first.

#### Scenario: A task under the Work lens

- **Given** the lens on *Work* and no file for today
- **When** the reader types *Ask Amsterdam*, turns on **→ task** and presses Enter at 09:12
- **Then** today's file is created and ends `- 09:12 [ ] Ask Amsterdam #work`
- **And** the entry shows 09:12, *Work* and *→ task*

### Requirement: A phone photo lands beside the day's file, linked once

```meta
type: requirement
related: [.devbook/domain/brain/features.md#journal, .devbook/domain/inbox/features.md#journal-on-the-phone]
tests: [integration:dotnet:Backlog.Modules.Brain.UnitTests.FileSystem.BrainJournalPhoneLinesTests.A_photo_sent_with_a_line_is_copied_beside_the_day_and_ends_its_line, integration:dotnet:Backlog.Modules.Brain.UnitTests.FileSystem.BrainJournalPhoneLinesTests.A_photo_reaches_the_day_once_however_often_the_note_is_handed_over, integration:dotnet:Backlog.Modules.Brain.UnitTests.FileSystem.BrainJournalPhoneLinesTests.A_different_photo_in_the_same_minute_gets_its_own_name, integration:dotnet:Backlog.Modules.Brain.UnitTests.FileSystem.BrainJournalPhoneLinesTests.A_file_that_is_no_photo_or_not_here_leaves_the_line_words_only, integration:dotnet:Backlog.Modules.Brain.UnitTests.FileSystem.BrainJournalTests.A_photo_link_ends_the_line_and_is_read_off_before_the_tags, seam:dotnet:Backlog.Modules.Inbox.UnitTests.JournalNoteTests.A_photo_is_fetched_before_the_journal_is_handed_over_and_goes_with_it, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainJournalTests.A_phone_line_with_a_photo_reads_phone_photo_and_shows_its_words_only]
```

The system SHALL copy a phone line's photo beside the day's file as `att/YYYY-MM-DD-HHmm.<ext>` and link it once at the line's end, however often the item is pulled.

#### Scenario: A lunch walk with a photo

- **Given** today's journal item holds `- 12:30 Lunch walk #work` and a photo attached as `12-30 IMG_0042.jpg`
- **When** the desktop pulls the item twice
- **Then** `journal/2026/11/att/2026-11-30-1230.jpg` holds the photo
- **And** the day's file holds one line `- 12:30 Lunch walk #work #phone ![](att/2026-11-30-1230.jpg)`

### Requirement: Ctrl+J jots from anywhere

```meta
type: requirement
related: [.devbook/domain/brain/features.md#journal]
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainJournalTests.Ctrl_j_opens_a_box_that_appends_to_today_without_leaving_the_screen]
```

The system SHALL open, on Ctrl+J anywhere in the app, a box whose entry is appended to today's journal file as the entry box appends it, and SHALL close the box and leave the screen behind it as it was.

#### Scenario: Ctrl+J opens a box that appends to today without leaving the screen

- **Given** the reader is in the Inbox
- **When** they press Ctrl+J, type *Cat flap stuck*, turn on **→ task** and press Enter
- **Then** today's file ends `- 09:12 [ ] Cat flap stuck` and the Inbox is still on screen

### Requirement: A task line is sent to the Inbox once

```meta
type: requirement
related: [.devbook/domain/brain/features.md#journal, .devbook/architecture/adr/0100-inbox-capture-and-clarify.md]
tests: [integration:dotnet:Backlog.Modules.Brain.UnitTests.FileSystem.BrainJournalTests.A_task_line_is_sent_once_and_only_its_mark_changes, integration:dotnet:Backlog.Modules.Brain.UnitTests.FileSystem.BrainJournalTests.A_capture_that_fails_leaves_its_line_open_and_later_days_wait, integration:dotnet:Backlog.Modules.Brain.UnitTests.FileSystem.BrainJournalTests.A_day_after_the_one_asked_for_is_not_sent, integration:dotnet:Backlog.Modules.Brain.UnitTests.FileSystem.BrainJournalTests.The_end_of_day_sends_once_after_the_set_time, integration:dotnet:Backlog.Modules.Brain.UnitTests.FileSystem.BrainJournalTests.The_send_time_is_18_00_until_set_and_kept_per_device, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainJournalTests.Send_to_inbox_now_sends_the_task_lines_and_marks_them_sent]
```

The system SHALL, at the device's send time (18:00 by default) or on **Send to Inbox now**, capture each `[ ]` line of today and earlier into the Inbox once, marking it `[>]` and changing nothing else.

#### Scenario: Two tasks at the end of the day

- **Given** today's file holds a plain line, two `[ ]` lines and one `[>]` line
- **When** the reader presses **Send to Inbox now** twice
- **Then** the Inbox gains two captures naming the day's file and line
- **And** the two lines read `[>]`
- **And** every other byte is unchanged

## Books shelf

```meta
type: requirements
related: [.devbook/domain/brain/features.md#books, .devbook/domain/brain/domain.md#book, .devbook/architecture/adr/0092-the-brain-a-personal-devbook-and-its-own-context.md]
```

### Requirement: The Books tab is the shelf

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.BrainBookShelfPaneTests.The_books_tab_opens_on_up_next_and_read_is_the_table_in_series_order, integration:dotnet:Backlog.Modules.Brain.UnitTests.FileSystem.BrainBookShelfTests.The_shelf_lists_every_book_note_in_shelf_order_and_nothing_else, unit:dotnet:Backlog.Modules.Devbook.UnitTests.BrainBooksTests.The_shelf_sorts_by_series_then_index_with_standalone_books_last, unit:dotnet:Backlog.Modules.Devbook.UnitTests.BrainBooksTests.A_book_is_its_heading_its_five_fields_and_its_body]
```

The system SHALL show the Books tab as a shelf of Up next, Read and Wishlist with their counts, opening on Up next, with a table on Read and Wishlist sorted by series and `series-index`, standalone books last.

#### Scenario: A shelf of read books

- **Given** five read books, two in one series
- **And** one standalone book on the wishlist
- **When** the reader opens the Books tab
- **Then** Up next is selected, showing 1, Read 5 and Wishlist 1
- **And** Read lists the series books by index, the standalone last

### Requirement: New in your series holds the books past the last one read

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.Devbook.UnitTests.BrainBooksTests.New_in_your_series_holds_the_numbered_books_past_the_last_one_read, unit:dotnet:Backlog.Modules.Devbook.UnitTests.BrainBooksTests.A_decimal_index_counts_as_a_number, unit:dotnet:Backlog.Modules.Devbook.UnitTests.BrainBooksTests.One_book_read_says_its_one_index, integration:dotnet:Backlog.Desktop.UI.UnitTests.BrainBookShelfPaneTests.Up_next_holds_the_new_book_the_gap_and_what_is_not_started_once_each, unit:dotnet:Backlog.Modules.Devbook.UnitTests.BrainBooksTests.An_index_that_is_not_plain_digits_is_not_a_number, unit:dotnet:Backlog.Modules.Devbook.UnitTests.BrainBooksTests.A_series_is_one_series_whatever_its_case_or_spacing]
```

The system SHALL list under New in your series each wishlist book whose numeric `series-index` is past the highest read in its series, saying *You read #a–b · last YYYY-MM*.

#### Scenario: Book 4 is out

- **Given** books 1 to 3 of a series read by 2026-09
- **And** books 4 and *4.5 novella* on the wishlist
- **When** the reader opens Up next
- **Then** New in your series lists book 4 with *You read #1–3 · last 2026-09*
- **And** it skips *4.5 novella*

### Requirement: Continue a series shows a book once

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.Devbook.UnitTests.BrainBooksTests.Continue_a_series_shows_the_gap_and_never_a_book_new_already_shows, unit:dotnet:Backlog.Modules.Devbook.UnitTests.BrainBooksTests.A_series_read_only_under_words_continues_with_its_first_wishlist_book, integration:dotnet:Backlog.Desktop.UI.UnitTests.BrainBookShelfPaneTests.Up_next_holds_the_new_book_the_gap_and_what_is_not_started_once_each]
```

The system SHALL list under Continue a series, per series with a read book, its lowest-indexed wishlist book that New in your series does not show, showing a book in one Up next section at most.

#### Scenario: A gap in a series

- **Given** books 1, 2 and 5 of a series read
- **And** books 3, 4 and 6 on the wishlist
- **When** the reader opens Up next
- **Then** New in your series lists book 6
- **And** Continue a series lists book 3 alone

### Requirement: Not started yet holds what no read book leads to

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.Devbook.UnitTests.BrainBooksTests.Not_started_yet_holds_unread_series_and_standalone_wishlist_books, integration:dotnet:Backlog.Desktop.UI.UnitTests.BrainBookShelfPaneTests.The_not_started_chips_pick_series_standalone_and_authors_i_read, integration:dotnet:Backlog.Desktop.UI.UnitTests.BrainBookShelfPaneTests.A_not_started_chip_with_nothing_under_it_keeps_the_chips_and_lets_go_on_another_list]
```

The system SHALL list under Not started yet, as covers, the wishlist books of series with nothing read and the standalone ones, with chips All, Series, Standalone and By authors I read.

#### Scenario: By authors I read

- **Given** a wishlist series book by a read author
- **And** a standalone wishlist book by an unread author
- **And** a wishlist book of a series already started
- **When** the reader picks By authors I read
- **Then** Not started yet shows the first book alone

### Requirement: Up next is worked out from status and series alone

```meta
type: requirement
related: [.devbook/domain/brain/features.md#life-lens, .devbook/domain/brain/features.md#books]
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.BrainBookShelfPaneTests.The_lens_and_the_search_narrow_every_up_next_section_and_its_count, integration:dotnet:Backlog.Desktop.UI.UnitTests.BrainBookShelfPaneTests.The_tab_counts_follow_the_lens_and_the_search_and_never_a_chip, integration:dotnet:Backlog.Desktop.UI.UnitTests.BrainBookShelfPaneTests.A_not_started_chip_stays_under_a_lens_that_leaves_the_section_a_book, integration:dotnet:Backlog.Desktop.UI.UnitTests.BrainBookShelfPaneTests.A_not_started_chip_lets_go_when_the_lens_leaves_the_section_no_book, unit:dotnet:Backlog.Modules.Devbook.UnitTests.BrainBooksTests.Continue_a_series_shows_the_gap_and_never_a_book_new_already_shows]
```

The system SHALL work out Up next's sections from `status`, `series` and `series-index` alone, and SHALL narrow every section and its count, and Up next's count, by the life lens and the search.

#### Scenario: A search on Up next

- **Given** New in your series holds a book by Le Guin and one by Banks
- **And** Not started yet holds one by Banks
- **When** the reader searches *Banks*
- **Then** each section lists only its Banks book
- **And** Up next shows 2

### Requirement: Read and Wishlist show covers or a table

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.BrainBookShelfPaneTests.Read_shows_covers_in_the_table_order_and_toggles_to_the_table]
```

The system SHALL offer Covers and Table on Read and on Wishlist, Table being the shelf's table, and both in the shelf's sort order.

#### Scenario: Read shows covers in the table order and toggles to the table

- **Given** Read in Table
- **When** the reader picks Covers
- **Then** the read books show as covers in the same order as the table rows

### Requirement: A book without a cover draws a placeholder

```meta
type: requirement
related: [.devbook/domain/brain/domain.md#book]
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.BrainBookShelfPaneTests.A_book_without_a_cover_it_can_show_draws_a_jacket_coloured_by_its_title, unit:dotnet:Backlog.Modules.Devbook.UnitTests.BrainBooksTests.A_cover_is_an_http_url_or_a_path_relative_to_the_note, unit:dotnet:Backlog.Modules.Devbook.UnitTests.BrainBooksTests.A_book_without_a_cover_field_or_with_an_empty_one_has_none, unit:dotnet:Backlog.Modules.Devbook.UnitTests.BrainBooksTests.A_title_always_gets_the_same_cover_tone, integration:dotnet:Backlog.Modules.Brain.UnitTests.FileSystem.BrainBookShelfTests.A_cover_beside_the_note_is_read_as_a_data_uri, integration:dotnet:Backlog.Modules.Brain.UnitTests.FileSystem.BrainBookShelfTests.An_http_cover_is_handed_on_unchanged, integration:dotnet:Backlog.Modules.Brain.UnitTests.FileSystem.BrainBookShelfTests.A_cover_outside_the_brain_missing_too_large_or_not_an_image_is_refused, integration:dotnet:Backlog.Modules.Brain.UnitTests.FileSystem.BrainBookShelfTests.A_cover_behind_a_link_is_not_followed, integration:dotnet:Backlog.Modules.Brain.UnitTests.FileSystem.BrainBookShelfTests.A_cover_path_the_file_system_cannot_take_is_refused_not_thrown, integration:dotnet:Backlog.Modules.Brain.UnitTests.FileSystem.BrainBookShelfTests.A_cover_is_read_again_only_when_its_file_changed, unit:dotnet:Backlog.Modules.Devbook.UnitTests.BrainBooksTests.A_cover_with_a_control_character_is_none, unit:dotnet:Backlog.Modules.Devbook.UnitTests.BrainBooksTests.Without_a_cover_field_the_first_cover_image_alone_on_a_body_line_is_the_cover, unit:dotnet:Backlog.Modules.Devbook.UnitTests.BrainBooksTests.Any_other_image_in_the_body_is_no_cover, unit:dotnet:Backlog.Modules.Devbook.UnitTests.BrainBooksTests.A_refused_cover_image_leaves_no_cover_and_no_later_image_is_tried, unit:dotnet:Backlog.Modules.Devbook.UnitTests.BrainBooksTests.A_cover_field_with_a_value_wins_over_the_body_image, integration:dotnet:Backlog.Modules.Brain.UnitTests.FileSystem.BrainBookShelfTests.A_cover_below_a_junction_is_not_followed, integration:dotnet:Backlog.Modules.Brain.UnitTests.FileSystem.BrainBookShelfTests.A_cover_below_a_folder_onedrive_marked_is_read, integration:dotnet:Backlog.Modules.Brain.UnitTests.FileSystem.BrainImageFilesTests.An_image_file_onedrive_marked_is_found]
```

The system SHALL draw a book's [cover](domain.md#book) when it is a showable image inside the Brain or an http(s) URL, and otherwise a placeholder of its title and author on a colour derived from the title alone.

#### Scenario: Two placeholders of one title

- **Given** a book with no cover
- **And** a second of the same title whose `cover` leaves the Brain
- **And** a third whose `cover` file is missing
- **When** the reader opens Wishlist in Covers
- **Then** each draws a placeholder
- **And** the same-title books share one colour

#### Scenario: The cover is an image in the note

- **Given** a book whose `cover` is empty
- **And** whose body has `![Cover](covers/dune.jpg)` alone on a line
- **When** the reader opens Wishlist in Covers
- **Then** the book draws that image

### Requirement: The selected book shows its cover and series progress

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.BrainBookShelfPaneTests.The_selected_book_shows_its_cover_and_series_progress, unit:dotnet:Backlog.Modules.Devbook.UnitTests.BrainBooksTests.Series_progress_counts_every_book_note_in_the_series]
```

The system SHALL show, beside the list, the selected book's cover or its placeholder and, for a book in a series, *read N of M*, where N counts the read books and M every book note of that series.

#### Scenario: Halfway through a series

- **Given** a series with two read books and two on the wishlist
- **When** the reader selects one of its wishlist books
- **Then** the side shows its cover and *read 2 of 4*

### Requirement: Mark as read on Up next stays on Up next

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.BrainBookShelfPaneTests.Mark_as_read_on_up_next_stays_on_up_next_and_the_book_leaves_it]
```

The system SHALL keep Up next selected after Mark as read on a book there, the book leaving Up next as it becomes read.

#### Scenario: Mark as read on Up next stays on Up next and the book leaves it

- **Given** book 3 of a series under Continue a series, books 1 and 2 read
- **When** the reader selects it and presses Mark as read
- **Then** Up next stays selected and book 3 is no longer on it
- **And** Read counts one more

### Requirement: The life lens narrows the shelf

```meta
type: requirement
related: [.devbook/domain/brain/features.md#life-lens, .devbook/domain/brain/features.md#books]
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.BrainBookShelfPaneTests.The_lens_narrows_the_lists_their_counts_and_the_chips_and_follows_the_lens, integration:dotnet:Backlog.Desktop.UI.UnitTests.BrainBookShelfPaneTests.The_lens_and_the_search_narrow_every_up_next_section_and_its_count]
```

The system SHALL, while *Work* or *Personal* is chosen, count and list on the shelf only the books of that [life](domain.md#life), offering Author and Series chips from those books alone and following the lens when it moves.

#### Scenario: Work

- **Given** a read and a wishlist book under `resources/books/work/` and two read books under `resources/books/personal/`
- **When** the reader picks *Work*
- **Then** Read shows 1 and Wishlist 1
- **And** the Author chips name only the work books' authors

### Requirement: Author narrows the series chips

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.BrainBookShelfPaneTests.An_author_narrows_the_series_chips_and_standalone_and_search_filter]
```

The system SHALL filter the shelf by a search over title, author and series, by an Author chip and by a Series chip or Standalone, and SHALL narrow the Series chips to the picked author's series.

#### Scenario: An author narrows the series chips, and Standalone and search filter

- **Given** books by two authors, each with their own series
- **When** the reader picks one author
- **Then** the Series chips list only that author's series before Standalone

### Requirement: Shelf changes land in the book's own file

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.BrainBookShelfPaneTests.A_star_writes_the_rating_into_the_book, integration:dotnet:Backlog.Desktop.UI.UnitTests.BrainBookShelfPaneTests.A_wishlist_book_has_no_stars_and_mark_as_read_moves_it_to_read, integration:dotnet:Backlog.Desktop.UI.UnitTests.BrainBookShelfPaneTests.The_note_is_saved_into_the_body_when_the_field_is_left, integration:dotnet:Backlog.Desktop.UI.UnitTests.BrainBookShelfPaneTests.A_saved_note_stays_in_the_box_when_the_shelf_redraws_before_it_is_read_again, integration:dotnet:Backlog.Desktop.UI.UnitTests.BrainBookShelfPaneTests.Leaving_the_note_after_a_save_writes_nothing_more, integration:dotnet:Backlog.Desktop.UI.UnitTests.BrainBookShelfPaneTests.A_note_changed_on_disk_shows_in_an_untouched_box_and_leaving_it_writes_nothing, integration:dotnet:Backlog.Desktop.UI.UnitTests.BrainBookShelfPaneTests.Restoring_the_old_note_while_a_save_is_pending_writes_it_last, integration:dotnet:Backlog.Desktop.UI.UnitTests.BrainBookShelfPaneTests.Coming_back_to_a_saved_book_before_the_shelf_is_read_again_shows_the_saved_note, integration:dotnet:Backlog.Modules.Brain.UnitTests.FileSystem.BrainBookShelfTests.A_rating_and_a_note_are_written_into_the_book_and_nowhere_else, integration:dotnet:Backlog.Modules.Brain.UnitTests.FileSystem.BrainBookShelfTests.Mark_as_read_sets_the_status_and_this_month, integration:dotnet:Backlog.Modules.Brain.UnitTests.FileSystem.BrainBookShelfTests.A_wishlist_book_takes_no_rating_and_a_path_outside_the_brain_is_refused, unit:dotnet:Backlog.Modules.Devbook.UnitTests.BrainBooksTests.A_rating_changes_its_one_line_and_only_on_a_read_book, unit:dotnet:Backlog.Modules.Devbook.UnitTests.BrainBooksTests.Mark_as_read_sets_the_status_and_the_month_keeping_the_line_endings, unit:dotnet:Backlog.Modules.Devbook.UnitTests.BrainBooksTests.Reading_a_book_again_adds_the_month_to_a_list, unit:dotnet:Backlog.Modules.Devbook.UnitTests.BrainBooksTests.The_note_is_the_body_and_the_block_above_it_is_kept, unit:dotnet:Backlog.Modules.Devbook.UnitTests.BrainBooksTests.A_block_the_app_cannot_read_whole_is_not_written]
```

The system SHALL write a rating, a note or Mark as read into the selected book's `meta` block or body alone, Mark as read setting `status: read` and adding the current month to `read`.

#### Scenario: Mark as read

- **Given** a wishlist book with no `read` field
- **When** the reader selects it on Wishlist and presses Mark as read
- **Then** its file says `status: read` and `read:` the current month
- **And** it moves to Read, where it takes a rating

#### Scenario: Leaving a saved note unchanged

- **Given** a book whose note was just saved from the Note box
- **When** the reader goes back into the box and leaves it without typing
- **Then** the box shows the saved note and the file is not written again

### Requirement: Add book writes from the template

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.BrainBookShelfPaneTests.Add_book_writes_a_new_note_under_resources_books, integration:dotnet:Backlog.Modules.Brain.UnitTests.FileSystem.BrainBookShelfTests.Add_book_writes_a_new_note_from_the_template_and_never_overwrites, integration:dotnet:Backlog.Modules.Brain.UnitTests.FileSystem.BrainBookShelfTests.Add_book_without_a_template_uses_the_shipped_fields, unit:dotnet:Backlog.Modules.Devbook.UnitTests.BrainBooksTests.A_new_book_comes_from_the_template_with_its_fields_set_and_no_guidance, unit:dotnet:Backlog.Modules.Devbook.UnitTests.BrainBooksTests.An_empty_cover_line_the_template_carries_is_kept]
```

The system SHALL write Add book's title, author, series, index and shelf as `resources/books/<slug>.md` from the book template, keeping an empty `cover:` it carries, and never overwrite a file.

#### Scenario: A slug already taken

- **Given** `resources/books/dune.md` exists
- **When** the reader adds a book titled Dune
- **Then** it is written to `resources/books/dune-2.md` and `dune.md` is unchanged

## Meetings view

```meta
type: requirements
related: [.devbook/domain/brain/features.md#meetings, .devbook/domain/brain/domain.md#meeting-note, .devbook/architecture/adr/0092-the-brain-a-personal-devbook-and-its-own-context.md]
```

### Requirement: The Meetings tab opens on To process

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.BrainMeetingsPaneTests.The_meetings_tab_opens_on_to_process_with_the_inbox_notes_and_no_chapter_tree, integration:dotnet:Backlog.Desktop.UI.UnitTests.BrainMeetingsPaneTests.A_processed_original_shows_under_processed_only_with_show_hidden, integration:dotnet:Backlog.Modules.Brain.UnitTests.FileSystem.BrainMeetingStoreTests.Meetings_in_the_inbox_are_to_process_and_one_filed_elsewhere_is_processed, integration:dotnet:Backlog.Modules.Brain.UnitTests.FileSystem.BrainMeetingStoreTests.A_processed_original_under_an_ignored_folder_is_marked_hidden]
```

The system SHALL open the Meetings tab on To process, beside Processed and All chips with counts, To process holding the meeting notes under the inbox area and Processed those filed elsewhere.

#### Scenario: Two waiting, one filed

- **Given** meeting notes `_inbox/amsterdam/meeting 2026-12-01.md` and `_inbox/meeting 2026-12-03.md`
- **And** one meeting filed in `Work/projects/`
- **When** the reader opens the Meetings tab
- **Then** To process is selected and shows 2, Processed 1 and All 3
- **And** the list holds the two inbox notes marked *To process*

#### Scenario: A processed original stays hidden

- **Given** a meeting filed into `areas/` whose original sits in `archive/processed/`, listed under `## Ignore`
- **When** the reader opens Processed
- **Then** Processed shows 1
- **And** it shows 2 once Show hidden is on

### Requirement: A customer narrows the meetings

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.BrainMeetingsPaneTests.A_customer_is_one_whatever_its_case_or_spacing_and_narrows_the_list, unit:dotnet:Backlog.Modules.Brain.UnitTests.BrainMeetingsTests.A_customer_is_one_whatever_its_case_or_spacing]
```

The system SHALL list All customers, then each `customer` value, one whatever its case or spacing, with its count under the chip picked, then *No customer* for the notes without one, and SHALL narrow the list to the customer picked.

#### Scenario: Picking a customer

- **Given** under To process two meetings with `customer: Amsterdam`, one with `customer: amsterdam ` and one with no customer
- **When** the reader picks Amsterdam
- **Then** the Customer list reads All customers 4, Amsterdam 3, *No customer* 1
- **And** the list holds the three Amsterdam meetings alone

### Requirement: The strip counts the last 12 weeks

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.BrainMeetingsPaneTests.The_strip_counts_this_weeks_meetings_whatever_the_chip_and_marks_the_current_week, unit:dotnet:Backlog.Modules.Brain.UnitTests.BrainMeetingsTests.The_strip_is_twelve_weeks_from_monday_ending_with_the_current_week]
```

The system SHALL show one bar per week for the last 12 weeks, the current week marked, each as tall as its meetings of the picked customer against the busiest week, labelled for a screen reader.

#### Scenario: A busy week

- **Given** three meetings dated in the current week, one of them processed
- **And** one meeting dated 13 weeks ago
- **When** the Meetings tab opens on To process
- **Then** the last bar, marked current, counts 3
- **And** no bar counts the meeting of 13 weeks ago

### Requirement: The list is grouped by month, newest first

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.BrainMeetingsPaneTests.The_list_is_grouped_by_month_newest_first_and_a_row_reads_day_title_customer_and_attendees, unit:dotnet:Backlog.Modules.Brain.UnitTests.BrainMeetingsTests.The_list_groups_by_month_newest_first_with_no_date_last, unit:dotnet:Backlog.Modules.Brain.UnitTests.BrainMeetingsTests.A_note_that_is_no_meeting_or_has_no_readable_date_reads_as_such]
```

The system SHALL group the list by the month of each note's `date`, newest first and *No date* last, each row showing day, weekday, title, customer, attendee count, actions pill and state pill.

#### Scenario: Two months

- **Given** a meeting `# Kick-off` dated 2026-12-01 for Amsterdam with three `attendees`
- **And** one dated 2026-11-20
- **When** the reader opens All
- **Then** December comes before November
- **And** the first row reads 1, Tue, Kick-off, Amsterdam · 3

### Requirement: The actions pill prefers filed tasks

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.BrainMeetingsPaneTests.The_selected_meeting_shows_open_lines_until_tasks_replace_them_and_the_pill_follows, unit:dotnet:Backlog.Modules.Brain.UnitTests.BrainMeetingsTests.Filed_tasks_replace_the_open_lines_in_the_pill_and_the_action_lines]
```

The system SHALL show on a row *N filed* when the note's `tasks` lists N tasks, else *N open* when it holds N action lines as the clarify queue finds them, else no actions pill.

#### Scenario: Before and after Create n tasks

- **Given** a meeting to process with two open `- [ ]` items and an empty `tasks`
- **When** the reader makes both into tasks in the clarify queue and returns to Meetings
- **Then** the row read *2 open* before and reads *2 filed* after

### Requirement: The selected meeting shows its attendees and action lines

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.BrainMeetingsPaneTests.The_selected_meeting_shows_open_lines_until_tasks_replace_them_and_the_pill_follows, unit:dotnet:Backlog.Modules.Brain.UnitTests.BrainMeetingsTests.A_meeting_note_reads_its_fields_its_open_lines_and_its_ticked_items, unit:dotnet:Backlog.Modules.Brain.UnitTests.BrainMeetingsTests.Initials_are_the_first_and_last_word]
```

The system SHALL show beside the list the selected meeting's title, long date, customer, attendees by initials and name, and its file path, listing under **Action lines · N** its filed tasks, else its open lines, then its ticked items.

#### Scenario: Open lines before any task

- **Given** a meeting with two open `- [ ]` items, one `- [x]` item and an empty `tasks`
- **When** the reader selects it
- **Then** **Action lines · 3** lists two lines tagged *open* and one *done*
- **And** the side lists its attendees by initials and name

#### Scenario: Tasks replace the open lines

- **Given** the same meeting with both open items made into tasks listed in `tasks`
- **When** the reader selects it
- **Then** **Action lines · 3** lists two rows tagged *task* and one *done*
- **And** no row is tagged *open*

### Requirement: Process meeting opens the clarify queue and writes nothing

```meta
type: requirement
related: [.devbook/domain/brain/features.md#clarify-queue]
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.BrainMeetingsPaneTests.Process_meeting_opens_the_note_in_the_clarify_queue_and_changes_no_file, integration:dotnet:Backlog.Desktop.UI.UnitTests.BrainMeetingsPaneTests.A_processed_meeting_offers_no_process_meeting, integration:dotnet:Backlog.Desktop.UI.UnitTests.BrainMeetingsPaneTests.Process_meeting_again_re_picks_the_note_after_the_reader_picked_another_in_the_queue]
```

The system SHALL offer Process meeting on a selected meeting to process alone, and SHALL open that note in the inbox tab's clarify queue without changing any file.

#### Scenario: Processing from Meetings

- **Given** `_inbox/amsterdam/meeting 2026-12-01.md` selected under To process
- **When** the reader presses Process meeting
- **Then** the inbox tab shows the clarify queue with that note picked
- **And** no file in the Brain changed

### Requirement: The life lens narrows the meetings

```meta
type: requirement
related: [.devbook/domain/brain/features.md#life-lens]
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.BrainMeetingsPaneTests.The_life_lens_narrows_the_chips_the_customers_and_the_strip]
```

The system SHALL, while *Work* or *Personal* is chosen, list and count in every chip, the Customer list and the strip only the meetings of that [life](domain.md#life).

#### Scenario: Personal

- **Given** two work meetings and one `life: personal` meeting, all to process
- **When** the reader picks *Personal*
- **Then** To process shows 1
- **And** the Customer list and the strip count that meeting alone

### Requirement: New meeting writes into the inbox area from the template

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.BrainMeetingsPaneTests.New_meeting_writes_the_next_free_name_from_the_template_and_lists_it_under_to_process, integration:dotnet:Backlog.Modules.Brain.UnitTests.FileSystem.BrainMeetingStoreTests.New_meeting_takes_the_next_free_name_beside_the_one_that_day_and_overwrites_nothing, integration:dotnet:Backlog.Modules.Brain.UnitTests.FileSystem.BrainMeetingStoreTests.New_meeting_writes_from_the_brains_own_template_and_into_the_inbox_without_a_customer, unit:dotnet:Backlog.Modules.Brain.UnitTests.BrainMeetingsTests.New_meeting_fills_the_template_and_falls_back_to_the_shipped_one]
```

The system SHALL write New meeting as `meeting YYYY-MM-DD.md` from the meeting template into the inbox area's subfolder for its customer, or the inbox area itself, taking the next free name and never overwriting a file.

#### Scenario: A second meeting the same day

- **Given** `_inbox/amsterdam/meeting 2026-12-08.md` exists
- **When** the reader adds a meeting *Follow-up* for Amsterdam dated today, 8 December 2026
- **Then** it is written to `_inbox/amsterdam/meeting 2026-12-08-2.md`, headed `# Follow-up` with `customer: Amsterdam`
- **And** the first file is unchanged
- **And** the new meeting lists under To process

## People view

```meta
type: requirements
related: [.devbook/domain/brain/features.md#people, .devbook/domain/brain/domain.md#person-note, .devbook/architecture/adr/0092-the-brain-a-personal-devbook-and-its-own-context.md]
```

### Requirement: The People tab opens on the first card

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.BrainPeoplePaneTests.The_people_tab_opens_on_the_first_card_with_a_card_for_each_person_note_alone, integration:dotnet:Backlog.Modules.Brain.UnitTests.Storage.BrainPeopleStoreTests.Only_person_notes_are_people_wherever_they_are_filed]
```

The system SHALL show the People tab with no chapter tree, headed **People** with **Add person**, a card for each note of `type: person` and for no other name, and the first card selected when it opens.

#### Scenario: Only person notes make cards

- **Given** person notes for Anna de Vries and Bo Li in two folders
- **And** a meeting note whose `attendees` also name Carl Smit
- **When** the reader opens the People tab
- **Then** it shows the two cards
- **And** the first card is selected

### Requirement: The search matches name, organisation or role

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.BrainPeoplePaneTests.The_search_matches_name_organisation_or_role_and_says_when_nobody_does, unit:dotnet:Backlog.Modules.Brain.UnitTests.BrainPeopleTests.The_search_matches_name_organisation_or_role_whatever_its_case]
```

The system SHALL narrow the cards to the people whose name, organisation or role holds the text typed in Search, whatever its case.

#### Scenario: Searching a role

- **Given** Anna de Vries with `role: Architect` and Bo Li with `role: Product owner`
- **When** the reader types *architect*
- **Then** only Anna de Vries's card is shown

#### Scenario: Nobody matches

- **Given** the same two people
- **When** the reader types *zz*
- **Then** the view shows no card and says *No people match*

### Requirement: The cards are grouped by organisation

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.BrainPeoplePaneTests.The_cards_are_grouped_by_organisation_alphabetically_with_no_organisation_last, unit:dotnet:Backlog.Modules.Brain.UnitTests.BrainPeopleTests.The_groups_are_one_organisation_whatever_its_case_or_spacing_in_alphabetical_order_with_none_last]
```

The system SHALL group the cards by `organisation`, one organisation whatever its case or spacing, the groups in alphabetical order each with its count and *No organisation* last, and the cards within a group by name.

#### Scenario: Two organisations and none

- **Given** Anna de Vries and Bo Li at Gemeente Amsterdam
- **And** Carl Smit at ACME
- **And** Dirk Jansen with no organisation
- **When** the People tab opens
- **Then** the groups read ACME 1, Gemeente Amsterdam 2, *No organisation* 1
- **And** Gemeente Amsterdam lists Anna before Bo

### Requirement: A card shows the person and when they were last met

```meta
type: requirement
related: [.devbook/domain/brain/domain.md#life]
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.BrainPeoplePaneTests.A_card_shows_initials_role_life_and_when_the_person_was_last_met, unit:dotnet:Backlog.Modules.Brain.UnitTests.BrainPeopleTests.A_person_note_reads_its_name_role_organisation_and_life, unit:dotnet:Backlog.Modules.Brain.UnitTests.BrainPeopleTests.Met_lists_the_meetings_naming_the_person_whatever_the_spelling_newest_first_and_undated_last]
```

The system SHALL show on each card the person's initials, name, `role`, a *Work* or *Personal* pill from their life, and *met d MMM* from the newest meeting naming them in `attendees`.

#### Scenario: Met twice

- **Given** a person note `# Anna de Vries` with `role: Architect` and `life: work`, named in meetings dated 2026-11-20 and 2026-12-03
- **When** the reader opens the People tab
- **Then** her card reads AV, Anna de Vries, Architect, *Work* and *met 3 Dec*

#### Scenario: Never met

- **Given** a person note `# Dirk Jansen` with no `life`, named in no meeting's `attendees`
- **When** the reader opens the People tab
- **Then** his card shows no life pill and no *met* date

### Requirement: Met lists the meetings that name the person

```meta
type: requirement
related: [.devbook/domain/brain/domain.md#meeting-note]
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.BrainPeoplePaneTests.Met_lists_the_meetings_naming_the_person_whatever_the_spelling_newest_first_and_opens_one, integration:dotnet:Backlog.Desktop.UI.UnitTests.BrainPeoplePaneTests.A_met_row_opens_on_the_tab_that_lists_the_note_else_outside_every_tab, unit:dotnet:Backlog.Desktop.UI.UnitTests.BrainNoteTabsTests.A_note_opens_on_the_tab_that_lists_its_path_most_closely, unit:dotnet:Backlog.Desktop.UI.UnitTests.BrainNoteTabsTests.A_note_only_a_tab_drawn_whole_lists_or_none_does_has_no_tab, unit:dotnet:Backlog.Modules.Brain.UnitTests.BrainPeopleTests.Met_lists_the_meetings_naming_the_person_whatever_the_spelling_newest_first_and_undated_last]
```

The system SHALL list under **Met · N** every meeting whose `attendees` name the selected person in any case or spacing, newest first and undated last, each opening its note in the pane.

#### Scenario: A name spelled differently

- **Given** meetings dated 2026-12-03 with `attendees: [anna  de vries]` and 2026-11-20 with `attendees: [Anna de Vries]`
- **When** the reader selects Anna de Vries's card
- **Then** **Met · 2** lists the meeting of 3 December 2026 before that of 20 November 2026

#### Scenario: Opening a meeting

- **Given** Anna de Vries selected, with a meeting *Kick-off* under Met
- **When** the reader picks *Kick-off*
- **Then** the pane opens that meeting note

### Requirement: Mentioned in lists the notes that link to the person

```meta
type: requirement
related: [.devbook/domain/brain/features.md#atlas-edges]
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.BrainPeoplePaneTests.Mentioned_in_lists_the_notes_linking_to_the_person_then_the_path, integration:dotnet:Backlog.Modules.Brain.UnitTests.Storage.BrainPeopleStoreTests.Mentioned_in_is_every_other_note_linking_to_the_person_in_the_database, integration:dotnet:Backlog.Modules.Brain.UnitTests.Storage.BrainPeopleStoreTests.Without_a_database_nobody_is_mentioned, unit:dotnet:Backlog.Modules.Brain.UnitTests.BrainPeopleTests.Mentioned_in_lists_each_other_note_once_by_title]
```

The system SHALL list under **Mentioned in · N** the Brain notes linking to the selected person's note, as the atlas reads links, each opening in the pane, then the person note's path.

#### Scenario: A project note names her

- **Given** `projects/portal.md` alone links to `people/anna-de-vries.md`
- **When** the reader selects Anna de Vries
- **Then** **Mentioned in · 1** lists the portal note, followed by the path `people/anna-de-vries.md`

### Requirement: The life lens narrows the people

```meta
type: requirement
related: [.devbook/domain/brain/features.md#life-lens]
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.BrainPeoplePaneTests.The_life_lens_narrows_the_cards_their_counts_and_met]
```

The system SHALL, while *Work* or *Personal* is chosen, show and count only the people of that [life](domain.md#life), and take each card's *met* date, Met and Mentioned in from the notes of that life alone.

#### Scenario: Personal

- **Given** Anna de Vries with `life: work` and Eva Bakker with `life: personal`
- **And** Eva named in one work and one personal meeting
- **When** the reader picks *Personal*
- **Then** only Eva's card shows
- **And** her **Met · 1** lists the personal meeting alone

### Requirement: Add person writes into the people area from the template

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.BrainPeoplePaneTests.Add_person_writes_the_next_free_name_into_the_people_area_and_selects_it, integration:dotnet:Backlog.Modules.Brain.UnitTests.Storage.BrainPeopleStoreTests.Add_person_takes_the_next_free_name_in_the_people_area_and_overwrites_nothing, integration:dotnet:Backlog.Modules.Brain.UnitTests.Storage.BrainPeopleStoreTests.Without_a_people_area_add_person_writes_into_the_inbox, integration:dotnet:Backlog.Modules.Brain.UnitTests.Storage.BrainPeopleStoreTests.Add_person_writes_from_the_brains_own_template, unit:dotnet:Backlog.Modules.Brain.UnitTests.BrainPeopleTests.Add_person_fills_the_template_and_falls_back_to_the_shipped_fields, unit:dotnet:Backlog.Modules.Brain.UnitTests.BrainPeopleTests.The_people_area_is_the_one_named_people_or_a_people_folder_else_the_inbox]
```

The system SHALL write Add person as `<slug>.md` headed by the name from the person template into the people area, or the inbox area when there is none, taking the next free name and never overwriting a file.

#### Scenario: A name already taken

- **Given** the PARA set with `people/anna-de-vries.md`
- **When** the reader adds Anna de Vries, Architect, Gemeente Amsterdam, under All
- **Then** it is written to `people/anna-de-vries-2.md`, headed `# Anna de Vries` with `life: work`
- **And** the first file is unchanged

#### Scenario: No people area

- **Given** `CONVENTIONS.md` declares the areas Inbox (`_inbox`) and Projects (`projects`) alone
- **And** the Brain has no `_templates/person.md`
- **When** the reader adds Bo Li under *Personal*
- **Then** it is written to `_inbox/bo-li.md` with `type: person` and `life: personal`

### Requirement: A hidden person or meeting stays out until Show hidden

```meta
type: requirement
related: [.devbook/domain/brain/features.md#collections]
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.BrainPeoplePaneTests.A_hidden_meeting_counts_under_met_only_with_show_hidden, integration:dotnet:Backlog.Modules.Brain.UnitTests.Storage.BrainPeopleStoreTests.A_person_under_an_ignored_folder_is_marked_hidden, integration:dotnet:Backlog.Modules.Brain.UnitTests.Storage.BrainPeopleStoreTests.A_hidden_person_or_meeting_outside_the_people_area_is_found_without_the_database, integration:dotnet:Backlog.Desktop.UI.UnitTests.BrainPeoplePaneTests.A_hidden_person_outside_the_people_area_comes_back_with_show_hidden]
```

The system SHALL leave a person note or a meeting note under a folder path `CONVENTIONS.md` lists under `## Ignore` out of the cards, the *met* dates and Met until Show hidden is on.

#### Scenario: A processed original

- **Given** `archive/processed` listed under `## Ignore`
- **And** a meeting naming Anna de Vries filed in `areas/` with its original in `archive/processed/`
- **When** the reader selects Anna de Vries
- **Then** **Met** shows 1
- **And** it shows 2 once Show hidden is on

### Requirement: Mentioned in leaves hidden notes out

```meta
type: requirement
related: [.devbook/domain/brain/features.md#people]
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.BrainPeoplePaneTests.A_processed_original_links_to_her]
```

The system SHALL leave out of **Mentioned in** every note under a folder path `CONVENTIONS.md` lists under `## Ignore`, whether Show hidden is on or off.

#### Scenario: A processed original links to her

- **Given** `archive/processed` listed under `## Ignore`
- **And** a note in `archive/processed/` linking to Anna de Vries's person note
- **When** the reader turns Show hidden on and selects Anna de Vries
- **Then** **Mentioned in** does not list that note

## Events view

```meta
type: requirements
related: [.devbook/domain/brain/features.md#events, .devbook/domain/brain/domain.md#conference-note, .devbook/domain/brain/domain.md#conference-session, .devbook/architecture/adr/0092-the-brain-a-personal-devbook-and-its-own-context.md]
```

### Requirement: The Events tab opens on the newest event

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.BrainEventsPaneTests.The_events_tab_opens_on_the_newest_event_listing_each_by_title_and_date_range, integration:dotnet:Backlog.Desktop.UI.UnitTests.BrainEventsPaneTests.A_brain_with_no_conference_or_session_says_no_events_yet, unit:dotnet:Backlog.Modules.Brain.UnitTests.BrainEventsTests.Events_list_newest_first_by_title_and_date_range_with_no_event_last, unit:dotnet:Backlog.Modules.Brain.UnitTests.BrainEventsTests.A_date_range_spells_out_one_day_a_month_months_and_years]
```

The system SHALL show the Events tab with an Event picker listing each event as title · date range, newest first and selected, or *No events yet* when the Brain holds none.

#### Scenario: Two conferences

- **Given** `# Techorama 2026` with `event: techorama-2026` from 2026-10-26 to 2026-10-28
- **And** one `# NDC Oslo 2026` from 2026-06-08 to 2026-06-12
- **When** the reader opens the Events tab
- **Then** the picker lists *Techorama 2026 · 26–28 Oct 2026* first
- **And** Techorama 2026 is selected

#### Scenario: No conference yet

- **Given** a Brain with no `conference` or `conference-session` note
- **When** the reader opens the Events tab
- **Then** the view says *No events yet*

### Requirement: A session joins the event its slug names

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.BrainEventsPaneTests.A_session_joins_the_event_its_slug_names_and_a_slug_with_no_conference_note_is_an_event_of_its_own, unit:dotnet:Backlog.Modules.Brain.UnitTests.BrainEventsTests.A_conference_note_reads_its_slug_dates_and_location_else_its_file_name, unit:dotnet:Backlog.Modules.Brain.UnitTests.BrainEventsTests.Events_list_newest_first_by_title_and_date_range_with_no_event_last, integration:dotnet:Backlog.Modules.Brain.UnitTests.FileSystem.BrainEventsStoreTests.Sessions_and_conference_notes_are_read_wherever_they_are_filed, integration:dotnet:Backlog.Modules.Brain.UnitTests.FileSystem.BrainEventsStoreTests.A_conference_note_beside_its_sessions_is_found_without_the_database, integration:dotnet:Backlog.Modules.Brain.UnitTests.FileSystem.BrainEventsStoreTests.Without_the_database_only_the_session_folder_and_its_parent_are_read_for_conference_notes]
```

The system SHALL place each session under the event whose conference note, or file name, carries its `event` slug, else under an event named by the slug, and a session with no `event` under *No event*.

#### Scenario: A conference note without event

- **Given** `resources/techorama-2026/techorama-2026.md` of `type: conference` with no `event`
- **And** a session with `event: techorama-2026`
- **When** the reader picks Techorama 2026
- **Then** the session lists under it

#### Scenario: Sessions with no conference note

- **Given** two sessions with `event: devdays-2025`, dated 2025-05-20 and 2025-05-21
- **And** no conference note carries that slug
- **When** the reader opens the Event picker
- **Then** it lists *devdays-2025 · 20–21 May 2025*

### Requirement: The header names the event and counts its sessions

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.BrainEventsPaneTests.The_header_names_the_event_where_and_when_and_counts_its_sessions_whatever_the_chip, unit:dotnet:Backlog.Modules.Brain.UnitTests.BrainEventsTests.The_header_reads_the_location_and_the_days_that_hold_a_session]
```

The system SHALL head the selected event with its conference note's title, else its slug, then its `location` · the days that hold a session, and the counts *N sessions*, *N with notes* and *N watch later*, whatever chip is picked.

#### Scenario: Two days attended

- **Given** four Techorama sessions in Utrecht on 26 and 27 October
- **And** two with notes and one watch later
- **When** the reader picks Watch later
- **Then** the header reads *Utrecht · 26, 27 Oct 2026*
- **And** it counts *4 sessions*, *2 with notes*, *1 watch later*

### Requirement: The chips narrow the sessions to notes or watch later

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.BrainEventsPaneTests.The_chips_count_and_narrow_the_slots_to_notes_or_watch_later, unit:dotnet:Backlog.Modules.Brain.UnitTests.BrainEventsTests.The_chips_count_notes_and_watch_later_and_the_pill_follows_them]
```

The system SHALL offer All, With notes and Watch later, each with its count, With notes holding the sessions whose `## Notes` section has a line with words and Watch later those with `status: watch-later`.

#### Scenario: A session with both

- **Given** sessions A and B with notes, B also with `status: watch-later`
- **And** session C with an empty `## Notes` section
- **When** the reader opens the event
- **Then** the chips read All 3, With notes 2, Watch later 1
- **And** With notes lists A and B

### Requirement: The sessions are grouped by day and ordered by time

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.BrainEventsPaneTests.The_slots_are_grouped_by_day_ordered_by_time_with_no_time_and_no_date_last, unit:dotnet:Backlog.Modules.Brain.UnitTests.BrainEventsTests.The_days_list_in_date_order_by_time_with_no_time_and_no_date_last]
```

The system SHALL group the sessions under a long day heading in date order, by `time` within a day, untimed last in their day and undated last under *No date*.

#### Scenario: A session without a time

- **Given** sessions on 2026-10-27 at 13:30, at 09:00 and without `time`
- **And** one session with no `date`
- **When** the reader opens the event
- **Then** *Tuesday 27 October 2026* lists 09:00, 13:30 and the untimed session
- **And** *No date* follows with the undated session

#### Scenario: Nothing to watch

- **Given** an event with no session marked `status: watch-later`
- **When** the reader picks Watch later
- **Then** the view says *No sessions match*

### Requirement: A slot shows its time, title, speaker and state

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.BrainEventsPaneTests.A_slot_shows_its_time_title_speaker_and_pill, unit:dotnet:Backlog.Modules.Brain.UnitTests.BrainEventsTests.The_chips_count_notes_and_watch_later_and_the_pill_follows_them]
```

The system SHALL show on each slot its time, title and `speaker`, and a pill reading *Watch later*, *Notes* or *No notes* by its status and its `## Notes` section.

#### Scenario: Three slots

- **Given** `# Aspire in production` at 09:00 by Anna de Vries with notes
- **And** a watch-later session with notes
- **When** the event opens
- **Then** the first slot reads 09:00, Aspire in production, Anna de Vries
- **And** the second slot's pill reads *Watch later*

### Requirement: The selected session shows its photos, notes and links

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.BrainEventsPaneTests.The_selected_session_shows_its_photos_notes_and_links_and_the_first_slot_is_selected, unit:dotnet:Backlog.Modules.Brain.UnitTests.BrainEventsTests.A_session_reads_its_fields_notes_photos_and_links, unit:dotnet:Backlog.Modules.Brain.UnitTests.BrainEventsTests.A_session_with_nothing_taken_has_no_notes_photos_or_links_and_only_web_links_open, integration:dotnet:Backlog.Desktop.UI.UnitTests.BrainEventsPaneTests.A_chip_leaving_the_selected_session_out_selects_its_first_slot_which_all_keeps]
```

The system SHALL show for the selected session, the first slot by default, its day · time · `room`, title, speaker, slide photos, notes or *No notes yet*, Recording and Session page buttons when present, and its file path.

#### Scenario: A session with slides and links

- **Given** a session on 2026-10-26 at 09:00 in Zaal 1
- **And** three slide images and links *Recording (YouTube)* and *Session page*
- **When** the reader selects it
- **Then** the side reads *Monday 26 October 2026 · 09:00 · Zaal 1*
- **And** it shows three thumbnails and both buttons

#### Scenario: Nothing taken

- **Given** a session with an empty `## Notes` section, no slide image and no `## Slides and links` section
- **When** the reader selects it
- **Then** the side shows **Slide photos · 0** and *No notes yet*
- **And** it shows neither Recording nor Session page

### Requirement: Slide photos and links open outside the app

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.BrainEventsPaneTests.A_photo_leaving_the_brain_draws_its_alt_text_and_one_inside_opens_outside_the_app, integration:dotnet:Backlog.Modules.Brain.UnitTests.FileSystem.BrainEventsStoreTests.A_photo_inside_the_brain_reads_and_opens_and_one_leaving_it_does_not, unit:dotnet:Backlog.Modules.Brain.UnitTests.BrainEventsTests.A_photo_path_is_read_relative_to_the_session_and_never_leaves_the_brain, unit:dotnet:Backlog.Modules.Brain.UnitTests.BrainEventsTests.A_session_with_nothing_taken_has_no_notes_photos_or_links_and_only_web_links_open, integration:dotnet:Backlog.Modules.Brain.UnitTests.FileSystem.BrainEventsStoreTests.A_photo_under_an_ignored_top_folder_or_a_dot_folder_is_neither_read_nor_opened_and_an_svg_is_never_opened]
```

The system SHALL open a slide photo, read relative to its note, and Recording and Session page outside the app, drawing a placeholder for a photo outside the Brain and opening only http(s) links.

#### Scenario: A path leaving the Brain

- **Given** a session whose `## Slide photos` holds `![Slide 1](techorama-2026/slide-01.jpg)`, present beside the note
- **And** it holds `![Slide 2](../../../outside.jpg)`
- **When** the reader selects it
- **Then** **Slide photos · 2** shows the first image and a *Slide 2* placeholder
- **And** the first thumbnail opens `slide-01.jpg` outside the app

### Requirement: The life lens narrows the events

```meta
type: requirement
related: [.devbook/domain/brain/features.md#life-lens]
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.BrainEventsPaneTests.The_life_lens_narrows_the_picker_and_counts_to_the_sessions_of_that_life]
```

The system SHALL, while *Work* or *Personal* is chosen, list only the events with a conference note or session of that [life](domain.md#life), and show and count only that life's sessions.

#### Scenario: Personal

- **Given** Techorama 2026, `life: work`, with three `life: work` sessions
- **And** a `life: personal` conference note with one `life: personal` session
- **When** the reader picks *Personal*
- **Then** the picker lists the personal conference alone
- **And** its header reads *1 session*

### Requirement: A hidden session stays out until Show hidden

```meta
type: requirement
related: [.devbook/domain/brain/features.md#collections]
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.BrainEventsPaneTests.A_hidden_session_counts_only_with_show_hidden, integration:dotnet:Backlog.Modules.Brain.UnitTests.FileSystem.BrainEventsStoreTests.A_session_under_an_ignored_folder_is_marked_hidden, integration:dotnet:Backlog.Modules.Brain.UnitTests.FileSystem.BrainEventsStoreTests.A_conference_note_beside_its_sessions_is_found_without_the_database]
```

The system SHALL leave a conference session or conference note under a folder path `CONVENTIONS.md` lists under `## Ignore` out of the picker, the header, the chips and the slots until Show hidden is on.

#### Scenario: An archived session

- **Given** `archive/processed` listed under `## Ignore`
- **And** Techorama 2026 with one session in `resources/techorama-2026/` and one in `archive/processed/`
- **When** the reader opens the event
- **Then** the header reads *1 session*
- **And** it reads *2 sessions* once Show hidden is on

### Requirement: The Events view writes nothing

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.BrainEventsPaneTests.Browsing_an_event_changes_no_file_in_the_brain, integration:dotnet:Backlog.Modules.Brain.UnitTests.FileSystem.BrainEventsStoreTests.Reading_and_opening_change_no_file]
```

The system SHALL change no file in the Brain through the Events view.

#### Scenario: Browsing an event

- **Given** an event with sessions
- **When** the reader picks chips, selects sessions and opens a thumbnail and a link
- **Then** no file in the Brain changed

## Filing an inbox note

```meta
type: requirements
related: [.devbook/domain/brain/features.md#filing-an-inbox-note, .devbook/architecture/adr/0092-the-brain-a-personal-devbook-and-its-own-context.md]
```

### Requirement: File it copies the note home and sets the original aside

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Brain.UnitTests.FileSystem.BrainInboxTests.File_writes_the_copy_at_the_home_then_stamps_and_moves_the_original, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainInboxQueueTests.File_it_files_where_tend_brain_suggested_and_the_next_note_comes_up]
```

The system SHALL, on **File it**, write a copy of the inbox note at its home, keeping the person's words and naming the original as its source, then stamp the original `filed:` with the day and move it into `archive/processed/`.

#### Scenario: File writes the copy at the home then stamps and moves the original

- **Given** an inbox note whose home is `areas/home/`
- **When** the reader files it
- **Then** `areas/home/` holds a copy naming the original as its source
- **And** the original, stamped with the day, is in `archive/processed/`

#### Scenario: File it files where tend-brain suggested and the next note comes up

- **Given** two notes in the inbox, the first suggesting `areas/work`
- **When** the reader presses File it on the first
- **Then** its copy is in `areas/work`
- **And** the queue shows the second note

### Requirement: Filing overwrites no note

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Brain.UnitTests.FileSystem.BrainInboxTests.A_taken_name_gets_the_next_free_one_at_both_ends]
```

The system SHALL give a filed copy, and a processed original, the next free name in its folder when its own is taken, leaving the file already there unchanged.

#### Scenario: A taken name gets the next free one at both ends

- **Given** `areas/home/gutter.md` and `archive/processed/gutter.md` already exist
- **When** the reader files `_inbox/gutter.md` into `areas/home`
- **Then** the copy is `areas/home/gutter-2.md` and the original `archive/processed/gutter-2.md`
- **And** `areas/home/gutter.md` is unchanged

### Requirement: The app suggests no home of its own

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainInboxQueueTests.Change_picks_another_home_and_File_it_files_there]
```

The system SHALL file an inbox note only at the home its `suggested` field names or the home the reader picks with **Change…**, and compute none of its own.

#### Scenario: Change picks another home and File it files there

- **Given** an inbox note suggesting `areas/work`
- **When** the reader picks Resources with Change… and presses File it
- **Then** the copy is in `resources/`

## Clarify queue

```meta
type: requirements
related: [.devbook/domain/brain/features.md#clarify-queue, .devbook/architecture/adr/0100-inbox-capture-and-clarify.md, .devbook/architecture/adr/0092-the-brain-a-personal-devbook-and-its-own-context.md]
```

### Requirement: The inbox tab is the clarify queue

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainInboxQueueTests.The_inbox_tab_lists_notes_by_title_grouped_by_type_with_no_menu_beside_it, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainInboxQueueTests.The_inbox_tab_carries_its_to_clarify_count]
```

The system SHALL show the Brain's inbox tab as a queue of every note in the inbox area and its subfolders, grouped by `type`, with no menu beside it and the count to clarify after its name.

#### Scenario: The inbox tab lists notes by title grouped by type with no menu beside it

- **Given** a meeting note and a capture in the inbox area
- **When** the reader opens the inbox tab
- **Then** the queue lists both by title under their kinds
- **And** no chapter menu shows beside it

#### Scenario: The inbox tab carries its to clarify count

- **Given** two notes in the inbox area
- **When** the reader trashes one from the queue
- **Then** the tab's count reads 1

### Requirement: Each outcome sends the note to its one home

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainInboxQueueTests.Trash_sets_the_note_aside_in_the_processed_folder, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainInboxQueueTests.Someday_files_the_note_into_the_someday_area, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainInboxQueueTests.Task_sets_the_note_aside_then_makes_its_task_from_where_it_now_is]
```

The system SHALL move the picked inbox note out of the inbox for each outcome: Reference, Someday and Project file it into that area, and Task, Journal and Trash stamp it and set it aside in `archive/processed/`.

#### Scenario: Trash sets the note aside in the processed folder

- **Given** a note picked in the queue
- **When** the reader presses Trash
- **Then** the note, stamped `filed:`, is in `archive/processed/`

#### Scenario: Someday files the note into the someday area

- **Given** a note picked in the queue
- **When** the reader presses Someday
- **Then** the note's copy is in `someday/`

#### Scenario: Task sets the note aside then makes its task from where it now is

- **Given** a note picked in the queue
- **When** the reader presses Task
- **Then** the note is in `archive/processed/`
- **And** its task is made from that path

### Requirement: A refused outcome leaves the note where it was

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainInboxQueueTests.A_refused_move_is_said_and_the_note_stays, integration:dotnet:Backlog.Modules.Brain.UnitTests.FileSystem.BrainInboxTests.A_home_outside_the_areas_is_refused_and_nothing_moves]
```

The system SHALL leave an inbox note unchanged in the inbox when its outcome is refused, and say why.

#### Scenario: A refused move is said and the note stays

- **Given** an inbox note suggesting a home outside the Brain
- **When** the reader presses File it
- **Then** the queue says the home is not a folder of the Brain's areas
- **And** the note is still in the inbox

#### Scenario: A home outside the areas is refused and nothing moves

- **Given** an inbox note
- **When** it is filed to a home that climbs out of the Brain
- **Then** the note is unchanged
- **And** nothing is written to `archive/processed/`

### Requirement: Create n tasks makes each ticked action line a task once

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainInboxQueueTests.Create_tasks_takes_the_ticked_action_lines_in_the_notes_life, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainInboxQueueTests.Create_tasks_unticks_the_lines_it_made_so_a_second_press_makes_none]
```

The system SHALL make, on **Create n tasks**, one draft task in the note's life from each ticked action line, list them in the note's `tasks`, and untick those lines so a second press makes none.

#### Scenario: Create tasks takes the ticked action lines in the notes life

- **Given** a work meeting note with three action lines, two ticked
- **When** the reader presses Create 2 tasks
- **Then** two draft tasks tagged work are made from those lines

#### Scenario: Create tasks unticks the lines it made so a second press makes none

- **Given** the reader made tasks from the ticked lines
- **When** the reader looks at the button again
- **Then** Create n tasks is disabled

### Requirement: The tasks follow the note out of the inbox

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainInboxQueueTests.File_it_points_the_notes_tasks_at_the_filed_copy]
```

The system SHALL point the Brain reference of each task a note's `tasks` lists at the note's new path when an outcome moves it out of the inbox.

#### Scenario: File it points the notes tasks at the filed copy

- **Given** an inbox note whose `tasks` lists one task
- **When** the reader files it into `areas/work`
- **Then** the task's reference points at the filed copy
- **And** the queue says the task now points there
