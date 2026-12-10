# Requirements

```meta
type: requirements
related: [.devbook/domain/brain/features.md]
```

> What the Brain's features guarantee, one chapter per feature. Each
> requirement is one SHALL sentence with the scenarios that prove it. They belong
> to the plan `+brain`: the roadmap item tagged `brain`, written with its
> [Plan Sigil](../work/domain.md#plan-sigil). That plan builds local
> [ADR 0026](../../arc42/adr/0026-the-brain-is-a-personal-devbook-outside-any-repository.md)
> and local ADR 0027.

## Brain scope

```meta
type: requirements
related: [.devbook/domain/brain/features.md#brain-scope]
```

> The Brain chip in the header's repository scope (local ADR 0027).

### Requirement: The Brain chip leads the scope

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.HomeRepositoryScopeTests.The_brain_chip_leads_the_scope_behind_a_divider_in_band_two, unit:dotnet:Backlog.Desktop.UI.UnitTests.HomeRepositoryScopeTests.With_no_repository_configured_the_scope_holds_the_brain_alone, unit:dotnet:Backlog.UI.Components.UnitTests.ScopeGlyphIconTests.The_brain_keeps_the_icon_contract, e2e:dotnet:Backlog.EndToEndTests.BrainTests.The_brain_chip_narrows_the_tasks_to_those_filed_against_no_repository]
```

The system SHALL render the Brain chip first in the repository scope, behind a divider, in [band 2](../../design/color-scheme.md#the-brains-accent), with no control that removes it.

#### Scenario: Two repositories configured

- **Given** two repositories are configured
- **When** the desktop shell opens
- **Then** the scope shows the Brain chip, a divider, then the two repository chips, and the Brain chip offers no remove control

#### Scenario: No repository configured

- **Given** no repository is configured
- **When** the desktop shell opens
- **Then** the scope renders with the Brain chip alone

### Requirement: Brain alone narrows to the tasks with no repository

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.Work.UI.UnitTests.TasksRepositoryScopeTests.The_brain_alone_keeps_the_rows_no_repository_claims, unit:dotnet:Backlog.Modules.Work.UI.UnitTests.TasksRepositoryScopeTests.A_repo_token_naming_nothing_configured_counts_as_no_repository, unit:dotnet:Backlog.Modules.Work.UI.UnitTests.TasksPaneBoardTests.Columns_by_priority_run_highest_first_and_by_repository_follow_the_configured_ones, unit:dotnet:Backlog.Modules.Sessions.UnitTests.SessionsPaneTests.The_brain_keeps_the_sessions_of_no_configured_repository, unit:dotnet:Backlog.Modules.Insights.UnitTests.TaskInsightsTests.The_brain_counts_the_tasks_that_name_no_repository, unit:dotnet:Backlog.Modules.Insights.UnitTests.SessionInsightsTests.The_brain_keeps_the_rows_of_no_configured_repository, unit:dotnet:Backlog.Modules.Insights.UnitTests.RepositoryFocusTests.The_brain_is_kept_in_its_place_and_covers_the_work_filed_nowhere, e2e:dotnet:Backlog.EndToEndTests.BrainTests.The_brain_chip_narrows_the_tasks_to_those_filed_against_no_repository]
```

The system SHALL show only the tasks filed against no repository in Tasks, Board, Calendar, Dashboard and Sessions while Brain is the only chip pressed.

#### Scenario: Tasks

- **Given** one task filed against no repository and one filed against `backlog`
- **When** the reader presses Brain on the Tasks view
- **Then** only the task with no repository is listed

### Requirement: Pull requests read the scope without the Brain

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.PullRequestsPaneTests.The_brain_alone_lists_every_pull_request, unit:dotnet:Backlog.Desktop.UI.UnitTests.PullRequestsPaneTests.The_brain_beside_a_repository_lists_that_repositorys_pull_requests]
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
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.HomeRepositoryScopeTests.The_brain_chip_presses_as_a_repository_chip_does, unit:dotnet:Backlog.Modules.Work.UI.UnitTests.TasksRepositoryScopeTests.The_brain_beside_a_repository_keeps_both_and_the_anchor_stays, unit:dotnet:Backlog.Modules.Work.UI.UnitTests.TasksRepositoryScopeTests.The_brain_pressed_alone_replaces_the_repositories, e2e:dotnet:Backlog.EndToEndTests.BrainTests.The_brain_chip_narrows_the_tasks_to_those_filed_against_no_repository]
```

The system SHALL add Brain to the chips already pressed on a Ctrl-press and press it alone on a plain press.

#### Scenario: Ctrl beside a repository

- **Given** `backlog` is pressed
- **When** the reader Ctrl-presses Brain
- **Then** both chips are pressed, `backlog` stays the anchor, and the tasks of `backlog` and the tasks with no repository are listed

#### Scenario: Plain press

- **Given** `backlog` is pressed
- **When** the reader presses Brain without a modifier
- **Then** Brain is the only chip pressed

### Requirement: The scope comes back with Brain in its place

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.HomeRepositoryScopeTests.The_brain_is_remembered_in_its_place, unit:dotnet:Backlog.Desktop.UI.UnitTests.HomeRepositoryScopeTests.A_remembered_brain_comes_back_as_the_anchor, unit:dotnet:Backlog.Modules.Work.UI.UnitTests.TasksRepositoryScopeTests.A_remembered_brain_comes_back_in_its_place, unit:dotnet:Backlog.Desktop.UI.UnitTests.ShellNavigationStoreTests.The_brain_survives_a_restart_as_the_empty_value_in_its_place, e2e:dotnet:Backlog.EndToEndTests.BrainTests.The_scope_survives_a_restart_with_the_brain_as_its_anchor]
```

The system SHALL reopen a remembered scope with Brain in the position it was stored in, the anchor when it was first, and drop a remembered alias that is no longer configured.

#### Scenario: Brain was the anchor

- **Given** the reader pressed Brain and then Ctrl-pressed `backlog`
- **When** the shell is opened afresh
- **Then** Brain and `backlog` are pressed, and Brain is the anchor

#### Scenario: A repository was removed

- **Given** the remembered scope is Brain and a repository no longer configured
- **When** the shell is opened afresh
- **Then** Brain alone is pressed

### Requirement: The No repo chip is gone

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.Work.UI.UnitTests.MyDayScopeTests.The_scope_group_holds_every_scope_and_the_bar_holds_no_areas]
```

The system SHALL offer no *No repo* chip on the Tasks filter bar.

#### Scenario: The filter bar

- **Given** the Tasks view is on screen
- **When** the reader looks at the filter bar
- **Then** no chip reads *No repo*, and narrowing to the tasks with no repository is done with the Brain chip

### Requirement: The chip asks for a folder until one is set

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.HomeRepositoryScopeTests.Without_a_folder_the_chip_asks_to_be_set_up_and_still_scopes, unit:dotnet:Backlog.Desktop.UI.UnitTests.HomeRepositoryScopeTests.Without_a_folder_the_pane_on_the_brain_asks_for_one, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainFolderStateTests.With_no_folder_set_the_pane_asks_for_one_and_links_to_settings, e2e:dotnet:Backlog.EndToEndTests.BrainTests.First_use_asks_for_a_folder_and_create_conventions_scaffolds_it]
```

The system SHALL label the Brain chip **Set up your Brain** while no Brain folder is set, and still scope the tasks with it.

#### Scenario: First use

- **Given** no Brain folder is set
- **When** the reader presses the chip reading Set up your Brain
- **Then** only the tasks with no repository are listed, and the Devbook pane on the Brain asks for a folder

## Brain folder setup

```meta
type: requirements
related: [.devbook/domain/brain/features.md#brain-folder-setup]
```

> Choosing the Brain folder and scaffolding its convention (local ADR 0026).

### Requirement: The folder has no default

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainSettingsStoreTests.A_fresh_install_has_no_brain_folder_and_writes_no_file, unit:dotnet:Backlog.Desktop.UI.UnitTests.SettingsBrainFolderTests.A_fresh_install_shows_the_brain_card_with_an_empty_field]
```

The system SHALL leave the Brain folder unset until the person picks one.

#### Scenario: A fresh install

- **Given** the app has never had a Brain folder
- **When** the reader opens Settings › Storage
- **Then** the Brain card's folder field is empty

### Requirement: The path stays out of the folder

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainSettingsStoreTests.Picking_an_empty_folder_leaves_it_empty, unit:dotnet:Backlog.Desktop.UI.UnitTests.SettingsBrainFolderTests.Picking_a_folder_keeps_its_path_in_the_app_settings_and_the_folder_empty, e2e:dotnet:Backlog.EndToEndTests.BrainTests.First_use_asks_for_a_folder_and_create_conventions_scaffolds_it]
```

The system SHALL keep the Brain folder's path in the app's settings and write it into no file in the folder.

#### Scenario: Picking a folder

- **Given** an empty folder outside every repository
- **When** the reader picks it as the Brain folder
- **Then** the app's settings hold its path and the folder is still empty

### Requirement: Create conventions scaffolds without overwriting

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainFolderSetupTests.Create_conventions_scaffolds_an_empty_folder, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainFolderSetupTests.Create_conventions_never_overwrites_a_readme_already_there, unit:dotnet:Backlog.Desktop.UI.UnitTests.SettingsBrainFolderTests.Create_conventions_scaffolds_the_folder_and_then_goes_away, unit:dotnet:Backlog.Desktop.UI.UnitTests.SettingsBrainFolderTests.Create_conventions_leaves_the_persons_readme_unchanged, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainConventionTemplateTests.The_shipped_conventions_ignore_the_templates_folder, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainConventionTemplateTests.The_shipped_conventions_declare_four_collections_and_an_empty_lens, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainFolderSetupTests.Create_conventions_writes_each_note_template_with_its_meta_block, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainFolderSetupTests.Create_conventions_never_overwrites_a_note_template_already_there, e2e:dotnet:Backlog.EndToEndTests.BrainTests.First_use_asks_for_a_folder_and_create_conventions_scaffolds_it]
```

The system SHALL write `README.md` marked `index: root`, `CONVENTIONS.md` with an `## Ignore` section listing `_templates` and `archive/processed`, every area folder they declare, and the `meeting-note`, `book` and `journal` templates in `_templates/` on **Create conventions**, and leave every file already there unchanged.

#### Scenario: An empty folder

- **Given** an empty Brain folder
- **When** the reader presses Create conventions
- **Then** the folder holds `README.md` with `index: root`, `CONVENTIONS.md`, and the folders `_inbox`, `projects`, `areas`, `resources`, `someday` and `archive`
- **And** `CONVENTIONS.md` lists `_templates` and `archive/processed` under `## Ignore`, declares the Journal, People, Meetings, Books and Events collections, and has an empty `## Lens` table
- **And** `_templates/` holds `meeting-note.md`, `book.md` and `journal.md`, each with a `meta` block naming its `type` and that type's fields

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
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.SettingsBrainFolderTests.A_onedrive_folder_is_said_to_be_synced_without_a_warning, unit:dotnet:Backlog.UI.Components.UnitTests.BrainFolderCardTests.A_synced_folder_is_information_not_a_warning]
```

The system SHALL state on the Brain card whether the folder is synced, as information, and that the Brain's search database is built in the app's storage and never synced.

#### Scenario: A OneDrive folder

- **Given** the Brain folder sits under OneDrive
- **When** the reader opens Settings › Storage
- **Then** the card says the folder is synced, without a warning, and says the search database lives in the app's storage

### Requirement: A folder that cannot hold the Brain is refused

```meta
type: requirement
related: [.devbook/domain/brain/context.md#brain-folder]
tests: [unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainSettingsStoreTests.A_folder_inside_a_repository_is_refused, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainSettingsStoreTests.A_folder_inside_a_linked_worktree_is_refused, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainSettingsStoreTests.A_relative_path_is_refused_in_words, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainSettingsStoreTests.A_file_is_not_a_folder, unit:dotnet:Backlog.Desktop.UI.UnitTests.SettingsBrainFolderTests.A_folder_inside_a_repository_is_refused_on_the_card]
```

The system SHALL refuse, in words on the Brain card, a Brain folder inside a repository's working tree, a relative path, or a file, and keep no folder for it.

#### Scenario: A folder inside a repository

- **Given** no Brain folder is set and `D:\repo` is a repository
- **When** the reader enters `D:\repo\notes` as the Brain folder
- **Then** the card says the folder must be outside every repository, and no Brain folder is set

#### Scenario: A relative path

- **Given** no Brain folder is set
- **When** the reader enters `notes\brain` as the Brain folder
- **Then** the card asks for a full path, and no Brain folder is set

## Brain mode of the Devbook pane

```meta
type: requirements
related: [.devbook/domain/brain/features.md#brain-mode-of-the-devbook-pane]
```

> The Devbook pane while it shows the Brain (local ADRs 0026 and 0027).

### Requirement: The pane follows the anchor and defaults to the Brain

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.HomeRepositoryScopeTests.Without_a_remembered_scope_the_devbook_option_offers_the_brain, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainModeTests.Nothing_pressed_shows_the_brain_with_its_badge_path_and_declared_areas, unit:dotnet:Backlog.Desktop.UI.UnitTests.HomeRepositoryScopeTests.The_pane_follows_the_anchor_and_the_switch_opens_on_its_side, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainModeTests.A_repository_anchor_shows_that_repository_unchanged, e2e:dotnet:Backlog.EndToEndTests.BrainTests.The_pane_shows_the_declared_areas_and_the_journal_newest_first]
```

The system SHALL show the Brain in the Devbook pane when nothing is pressed or the scope's anchor is Brain, and the anchor repository's devbook otherwise.

#### Scenario: Nothing pressed

- **Given** no chip is pressed and a Brain folder is set
- **When** the reader opens the Devbook pane
- **Then** the pane shows the Brain with its Brain badge

#### Scenario: A repository anchor

- **Given** `backlog` is pressed
- **When** the reader opens the Devbook pane
- **Then** the pane shows the devbook of `backlog`

### Requirement: The areas are the declared ones, then the discovered ones

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainModeTests.Nothing_pressed_shows_the_brain_with_its_badge_path_and_declared_areas, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookMenuBrainTests.Declared_areas_are_the_roots_in_their_declared_order, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainModeTests.With_no_areas_declared_the_six_para_areas_then_the_collections_are_the_tabs, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookMenuBrainTests.No_declaration_gives_the_para_roots, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainModeTests.A_folder_holding_a_note_is_a_tab_after_the_declared_ones, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainFolderSourceTests.The_areas_are_the_declared_ones_then_the_folders_holding_a_note, e2e:dotnet:Backlog.EndToEndTests.BrainTests.The_pane_shows_the_declared_areas_and_the_journal_newest_first]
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
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainModeTests.Show_hidden_is_off_by_default_and_hides_the_hidden_folders, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookMenuBrainTests.Without_show_hidden_the_hidden_folders_and_dot_entries_are_not_listed, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.BrainConventionsTests.An_ignored_folder_is_never_an_area_even_when_declared, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainFolderSourceTests.The_areas_are_the_declared_ones_then_the_folders_holding_a_note, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.BrainDatabaseTests.An_ignored_folder_and_a_dot_folder_are_not_indexed]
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
tests: [unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.BrainConventionsTests.Without_an_ignore_section_the_templates_folder_is_hidden_not_an_area, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.BrainConventionsTests.No_ignore_section_ignores_the_templates_folder, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.BrainConventionsTests.A_written_ignore_section_replaces_the_default, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainMeetingStoreTests.Without_conventions_a_processed_original_is_still_hidden]
```

The system SHALL treat `_templates` and `archive/processed` as listed under `## Ignore` while the Brain has no `CONVENTIONS.md` or its `CONVENTIONS.md` has no `## Ignore` section, and ignore only what the section lists once the person writes one.

#### Scenario: No conventions file

- **Given** the Brain has no `CONVENTIONS.md`
- **And** `_templates/` holds the note `meeting-note.md`
- **When** the pane shows the Brain
- **Then** it shows no *Templates* tab, and with **Show hidden** on it shows *Templates* as a tab marked hidden

#### Scenario: An empty Ignore section

- **Given** `CONVENTIONS.md` has a `## Ignore` section the person wrote with nothing under it
- **And** `_templates/` holds the note `meeting-note.md`
- **When** the pane shows the Brain
- **Then** it shows a *Templates* tab

### Requirement: Show hidden brings hidden folders back

```meta
type: requirement
related: [.devbook/domain/brain/features.md#brain-mode-of-the-devbook-pane]
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainModeTests.Show_hidden_is_off_by_default_and_hides_the_hidden_folders, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainModeTests.Show_hidden_adds_the_hidden_folders_as_tabs_after_the_rest_marked_hidden, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainModeTests.Show_hidden_lists_an_area_s_dot_entries_in_the_menu_and_hides_them_again, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainModeTests.A_pane_follows_the_device_s_show_hidden_choice, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookMenuBrainTests.Without_show_hidden_the_hidden_folders_and_dot_entries_are_not_listed, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookMenuBrainTests.Show_hidden_lists_the_hidden_folders_last_and_every_dot_entry, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainShowHiddenTests.Show_hidden_is_off_until_turned_on_and_survives_a_restart, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainShowHiddenTests.The_port_announces_only_a_change_of_its_own_choice, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.BrainConventionsTests.A_brain_s_hidden_folders_are_read_from_disk, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.BrainDatabaseTests.An_ignored_folder_and_a_dot_folder_are_not_indexed]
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
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainModeTests.The_journal_tab_lists_and_opens_the_newest_entry_first, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookMenuBrainTests.The_journal_sorts_newest_first_at_every_level_and_other_areas_by_name, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookMenuBrainTests.An_area_conventions_marks_as_dated_sorts_newest_first, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookMenuBrainTests.A_dated_area_is_the_journal_or_one_its_holds_line_calls_dated, e2e:dotnet:Backlog.EndToEndTests.BrainTests.The_pane_shows_the_declared_areas_and_the_journal_newest_first]
```

The system SHALL list the notes of a dated area (the `journal` folder, or an area whose `Holds` line says *dated*) newest first by name, at every level, and every other area by name.

#### Scenario: The journal

- **Given** a journal holding `2026-09-30.md`, `2026-10-01.md` and `2026-10-13.md`
- **When** the reader opens the Journal tab
- **Then** the menu lists `2026-10-13.md` first and the pane opens it

### Requirement: The switch leaves the task filter alone

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.HomeRepositoryScopeTests.The_switch_flips_the_pane_and_leaves_the_scope_and_the_rows_alone, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainSwitchTests.Pressing_the_repository_side_asks_the_shell_for_the_repository, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainSwitchTests.On_the_repository_side_the_switch_stays_and_the_brain_chrome_goes]
```

The system SHALL flip the pane between the Brain and the repository with the `Brain | <repo>` switch without changing which tasks are listed.

#### Scenario: Brain and a repository pressed

- **Given** Brain and `backlog` are pressed and the pane shows the Brain
- **When** the reader picks `backlog` on the pane's switch
- **Then** the pane shows the devbook of `backlog` and the task list is unchanged

### Requirement: The Brain carries no repository chrome

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainModeTests.The_repository_only_chrome_is_absent_and_its_services_are_not_asked, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainModeTests.On_the_repository_the_same_harness_draws_the_repository_only_chrome]
```

The system SHALL leave branch updates, sync verdicts and scenario marks out of the pane while it shows the Brain.

#### Scenario: The same devbook content, Brain against repository

- **Given** a devbook with a scenarios file holding a journey, and sync verdicts for its chapters
- **When** the pane shows it for a repository, and then shows the Brain
- **Then** the repository view draws the update action, the verdict badges and the scenario mark, and the Brain view draws none of them

### Requirement: Open in VS Code opens the whole Brain

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainModeTests.The_open_in_vs_code_button_opens_the_whole_brain_folder, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookFolderOpenServiceTests.Opens_the_brain_root_folder]
```

The system SHALL open the Brain's root folder in VS Code from the tree heading's *Open Brain in VS Code* button, whichever tab is on screen.

#### Scenario: A tab below the root

- **Given** the pane shows the Brain with the `work` tab open
- **When** the reader presses *Open Brain in VS Code*
- **Then** VS Code opens the Brain's root folder, not `work`

### Requirement: The header toggle names what the pane shows

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.HomeRepositoryScopeTests.With_nothing_pressed_the_devbook_option_names_the_brain, unit:dotnet:Backlog.Desktop.UI.UnitTests.HomeRepositoryScopeTests.With_the_brain_as_the_anchor_the_devbook_option_names_the_brain, unit:dotnet:Backlog.Desktop.UI.UnitTests.HomeRepositoryScopeTests.With_a_repository_as_the_anchor_the_devbook_option_names_the_devbook, unit:dotnet:Backlog.Desktop.UI.UnitTests.HomeRepositoryScopeTests.In_a_mixed_scope_the_devbook_option_follows_the_switch]
```

The system SHALL label the header's Devbook toggle *Brain* while the pane shows the Brain, or would on opening, and *Devbook* otherwise.

#### Scenario: Nothing pressed, pane closed

- **Given** no chip is pressed and the Devbook pane is closed
- **When** the reader looks at the header
- **Then** the toggle reads *Brain* and its tooltip reads *Open the Brain*

#### Scenario: A repository anchor

- **Given** `backlog` is pressed
- **When** the reader looks at the header
- **Then** the toggle reads *Devbook*

#### Scenario: The switch flips the toggle

- **Given** Brain and `backlog` are pressed and the pane shows the Brain
- **When** the reader picks `backlog` on the pane's switch
- **Then** the toggle reads *Devbook*, and picking Brain again makes it read *Brain*

### Requirement: A Brain note is always editable

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainNoteEditTests.Editing_a_note_writes_the_file_in_the_brain_folder, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainNoteEditTests.A_brain_moved_to_another_folder_reads_and_writes_the_note_there]
```

The system SHALL let the reader edit any Brain note in the pane and save it to its file in the Brain folder.

#### Scenario: Editing a note

- **Given** the pane shows a note in the Brain's `projects` area
- **When** the reader changes its body
- **Then** the note's file in the folder holds the new body

### Requirement: A note's meta block is its Properties panel

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainPropertiesTests.The_top_meta_block_is_a_properties_panel_in_the_blocks_order, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainPropertiesTests.The_block_is_left_out_of_the_rendered_body, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainPropertiesTests.A_note_without_a_meta_block_draws_no_panel, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainPropertiesTests.The_editor_still_edits_the_raw_block, unit:dotnet:Backlog.SharedKernel.UnitTests.MetadataPropertiesTests.Every_field_comes_back_in_the_order_the_block_writes_it]
```

The system SHALL draw the `meta` block under a Brain note's title as a Properties panel of key and value rows in the block's order, leave the block out of the rendered body, and show the raw block in the editor.

#### Scenario: A filed meeting note

- **Given** a Brain note whose block writes `type`, `date`, `customer` and `attendees`
- **When** the pane shows the note
- **Then** the Properties panel lists those four keys with their values in that order, the body does not show the block, and Edit shows the block as written

### Requirement: A remark on a Brain note is the Brain's

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainRemarkTests.A_remark_left_on_a_note_is_stored_under_the_brain_alias_by_the_notes_path, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainRemarkTests.A_remark_resolved_elsewhere_is_drawn_resolved_without_reopening_the_note, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainRemarkTests.A_repository_remark_on_the_same_path_is_not_the_notes, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.Mcp.BrainScopeToolsTests.Listing_brain_remarks_answers_the_written_live_ones_on_the_brain]
```

The system SHALL let the reader leave a remark on a block of a Brain note and store it under the Brain's scope by the note's path from the Brain's root.

#### Scenario: A remark the agent can answer

- **Given** the pane shows the Brain note `projects/plan.md`
- **When** the reader leaves the remark *Which week?* on its second block
- **Then** the agent lists that remark for `projects/plan.md` on `#brain`, and resolving it there shows it resolved in the pane

### Requirement: A conflict copy warns and changes nothing

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainConflictTests.A_conflict_copy_is_named_beside_its_original_and_neither_file_changes, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainConflictTests.No_pair_draws_no_warning, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainFolderSourceTests.Listing_conflict_copies_changes_neither_file]
```

The system SHALL warn in the pane when the Brain folder holds a conflict copy `<name>-<MACHINE>.md` beside `<name>.md`, and change neither file.

#### Scenario: OneDrive kept both

- **Given** the Brain folder holds `plan.md` and `plan-LAPTOP.md`
- **When** the pane shows the Brain
- **Then** a warning names both files and both are unchanged

### Requirement: Nothing derived lands in the folder

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.BrainDatabaseTests.Nothing_derived_lands_in_the_brain_folder, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.BrainDatabaseTests.The_brain_s_database_is_keyed_by_its_folder_and_found_from_the_folder, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainFolderWatchTests.A_rebuilt_brain_database_tells_open_panels]
```

The system SHALL build the Brain's database in the app's storage under the folder's absolute path and write no database file or sidecar into the Brain folder.

#### Scenario: After a build

- **Given** a Brain folder holding notes
- **When** the app has built the Brain's database
- **Then** the folder holds no SQLite file and no sidecar, and the database is in the app's storage

### Requirement: Setup lists the Brain's note templates

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainSetupReaderTests.The_shipped_templates_are_listed_by_name_with_the_collection_that_uses_them, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainSetupReaderTests.Yaml_front_matter_names_the_type_and_a_file_without_a_heading_is_named_by_its_file, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainSetupTests.The_shipped_templates_are_listed_first_with_their_collection_and_file_and_no_tab_is_theirs, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainSetupTests.Picking_a_template_opens_it_in_the_pane_and_changes_no_file]
```

The system SHALL list first in the Brain setup popover each note template in the Brain's templates folder, by the name its file gives, what creates notes from it and its file name, and open the template in the editor when the reader picks it.

#### Scenario: The shipped templates

- **Given** `_templates/` holds `meeting-note.md`, `book.md` and `journal.md`
- **When** the reader presses **Setup** on the pane's tab row
- **Then** the popover lists the three templates first, each with its name, the collection that creates notes from it and its file name, and the pane shows no *Templates* tab

#### Scenario: Picking a template

- **Given** the Brain setup popover lists `meeting-note.md`
- **When** the reader picks it
- **Then** the editor opens `_templates/meeting-note.md` and no file in the Brain changes

### Requirement: Setup offers Create conventions when the Brain has none

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainSetupReaderTests.Create_conventions_writes_the_convention_and_the_next_read_sees_it, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainSetupTests.With_no_conventions_the_entry_offers_create_conventions_which_writes_them_and_refreshes, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainSetupTests.With_conventions_picking_the_entry_opens_conventions_in_the_pane]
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
related: [.devbook/domain/brain/features.md#life-lens, .devbook/arc42/adr/0076-the-brain-gains-a-life-lens-collections-a-journal-and-books.md]
```

> The All / Work / Personal lens over the Brain mode of the Devbook pane (local
> ADR 0076 §1), and the life a lens folder gives its notes (§2).

### Requirement: The lens names its three choices in words

```meta
type: requirement
related: [.devbook/domain/brain/features.md#life-lens]
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainLifeLensTests.The_lens_is_three_worded_radios_and_all_is_chosen_by_default]
```

The system SHALL show, right of the tab strip while the pane shows the Brain, one choice of *All*, *Work* and *Personal*, each labelled in words, with *All* chosen until the reader picks another.

#### Scenario: The lens is three worded radios and All is chosen by default

- **Given** the reader has never picked a lens on this device
- **When** the pane shows the Brain
- **Then** the lens reads *All*, *Work*, *Personal*, and *All* is chosen

### Requirement: Work and Personal narrow every tab and the Brain's search

```meta
type: requirement
related: [.devbook/domain/brain/features.md#life-lens]
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainLifeLensTests.Work_lists_only_the_work_notes_in_every_tab_and_all_brings_the_rest_back, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainLifeLensTests.A_lens_moved_elsewhere_reloads_the_tree_and_a_note_with_no_life_is_under_all_only, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookMenuBrainTests.A_note_filter_keeps_the_tabs_and_lists_only_the_notes_it_lets_through, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookUnifiedSearchTests.The_brain_filter_narrows_the_brain_group_only, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookUnifiedSearchTests.The_brain_filter_narrows_the_meaning_hits_too]
```

The system SHALL, while *Work* or *Personal* is chosen, list in every Brain tab and in the Brain's search results only the notes of that [life](domain.md#life), and list a note with no life under *All* only.

#### Scenario: Work

- **Given** `projects/launch.md` names `life: work`, `areas/personal/garden.md` sits in a `personal` folder, and `projects/plan.md` has neither
- **When** the reader picks *Work*
- **Then** Projects lists *Launch* alone and Areas lists nothing

#### Scenario: Search under a lens

- **Given** *Personal* is chosen and the Brain's notes `work/standup.md` and `personal/standup.md` both say *standup*
- **When** the reader searches for *standup*
- **Then** the Brain's group lists `personal/standup.md` alone, and every repository's group is unchanged

### Requirement: The lens is kept per device

```meta
type: requirement
related: [.devbook/domain/brain/features.md#life-lens]
tests: [unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainLifeLensChoiceTests.The_lens_is_all_until_chosen_and_survives_a_restart, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainLifeLensChoiceTests.All_writes_no_key, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainLifeLensChoiceTests.Changed_fires_only_when_the_lens_moves]
```

The system SHALL remember the chosen lens on this device, in the app's own settings, and write nothing into the Brain folder for it.

#### Scenario: A restart

- **Given** the reader picked *Personal*
- **When** the app starts again
- **Then** the pane shows the Brain under *Personal*, and the Brain folder holds no file the lens wrote

### Requirement: A lens folder gives its notes its life

```meta
type: requirement
related: [.devbook/domain/brain/features.md#life-lens, .devbook/domain/brain/domain.md#lens-folder]
tests: [unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainLifeTests.A_lens_folder_gives_its_notes_its_life_whatever_its_name, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainLifeTests.A_lens_folder_by_another_name_is_built_and_read_back_with_its_life, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.DevbookBuilderParityTests.The_app_matches_the_node_writer_on_a_brain]
```

The system SHALL give every note in a folder `CONVENTIONS.md` lists under `## Lens` that folder's life, whatever the folder is called and in any case, unless the note's own `life` field names one, and SHALL record that life in the Brain's database the same way from either builder.

#### Scenario: A Dutch work folder

- **Given** a `CONVENTIONS.md` listing `| Werk | work |` under `## Lens`, and notes `Werk/projects/launch.md` and `Werk/home.md`, the second naming `life: personal`
- **When** the reader picks *Work*
- **Then** `Werk/projects/launch.md` shows and `Werk/home.md` does not

## Repo links and backlinks

```meta
type: requirements
related: [.devbook/domain/brain/features.md#repo-links-and-backlinks]
```

> A Brain note's links into repository devbooks and the
> backlinks a repository chapter shows its owner (local ADR 0027).

### Requirement: A repo link opens the repository chapter

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.HomeRepositoryScopeTests.Following_a_repo_link_opens_the_repository_chapter_and_keeps_the_scope, unit:dotnet:Backlog.Desktop.UI.UnitTests.HomeRepositoryScopeTests.Following_a_repo_link_to_the_anchor_from_the_switch_leaves_the_brain, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainLinkTests.Following_a_gold_chip_asks_for_the_repository_chapter, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainLinkTests.A_configured_alias_with_its_section_resolves, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.BrainBacklinkTests.A_repo_link_reads_as_alias_path_and_slug, e2e:dotnet:Backlog.EndToEndTests.BrainTests.A_repo_link_opens_the_repository_chapter_and_the_brain_chip_brings_the_brain_back]
```

The system SHALL open the named repository's devbook at the named chapter when the reader follows a `repo:<alias>/<devbook path>#slug` link whose alias is configured.

#### Scenario: A configured alias

- **Given** a Brain note linking `repo:backlog/.devbook/arc42/adr/0026-the-brain-is-a-personal-devbook-outside-any-repository.md`
- **When** the reader follows the gold chip
- **Then** the Devbook pane shows that chapter of `backlog`

### Requirement: The Brain chip brings the Brain back after a repo link

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.HomeRepositoryScopeTests.Leaving_the_brain_scope_after_a_repo_link_brings_the_brain_back, unit:dotnet:Backlog.Desktop.UI.UnitTests.HomeRepositoryScopeTests.Pressing_the_brain_chip_after_a_repo_link_from_an_empty_scope_brings_the_brain_back, unit:dotnet:Backlog.Desktop.UI.UnitTests.HomeRepositoryScopeTests.A_repo_link_left_behind_by_the_scope_does_not_come_back_with_the_brain, e2e:dotnet:Backlog.EndToEndTests.BrainTests.A_repo_link_opens_the_repository_chapter_and_the_brain_chip_brings_the_brain_back]
```

The system SHALL show the Brain in the Devbook pane again when the reader presses its chip after a repo link, and forget that link once the scope leaves the one it was followed under.

#### Scenario: Back from the repository chapter

- **Given** Brain is pressed and the reader followed a note's repo link into `backlog`
- **When** the reader presses the Brain chip
- **Then** the pane shows the Brain again

#### Scenario: Nothing was pressed

- **Given** no chip is pressed and the reader followed a note's repo link into `backlog`
- **When** the reader presses the Brain chip
- **Then** the pane shows the Brain

#### Scenario: The scope moved on

- **Given** the reader followed a repo link under Brain and then pressed another repository
- **When** the reader presses the Brain chip again
- **Then** the pane shows the Brain, not the repository the link opened

### Requirement: An unknown alias is not an error

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainLinkTests.An_alias_this_machine_has_not_got_is_unresolved_and_says_so, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainLinkTests.A_note_draws_its_repo_links_as_chips_gold_when_resolved_and_dashed_when_not]
```

The system SHALL render a repo link whose alias is not configured on this machine as a dashed chip reading *not on this machine*.

#### Scenario: Another machine's repository

- **Given** a Brain note linking `repo:client-app/.devbook/domain/context-map.md`, and no repository `client-app` here
- **When** the pane shows the note
- **Then** the link is a dashed chip reading not on this machine, and no error is shown

### Requirement: Backlinks reach only the owner and write nothing

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.BrainBacklinkTests.A_repository_chapter_lists_every_brain_note_linking_to_it_once, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.BrainBacklinkTests.Reading_backlinks_writes_nothing_into_the_brain, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.BrainBacklinkTests.The_reader_asks_the_brain_s_own_database, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainLinkTests.A_repository_chapter_shows_the_brain_notes_linking_to_it_to_its_owner, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainLinkTests.A_chapter_nothing_links_to_draws_no_box_and_the_brain_draws_none_either]
```

The system SHALL list under a repository chapter the owner's Brain notes that link to it, marked *Only you see this*, and write nothing into the repository.

#### Scenario: A linked chapter

- **Given** two Brain notes link to a chapter of `backlog`
- **When** the reader opens that chapter
- **Then** a From your Brain box lists both notes with Only you see this, and the repository's working tree is unchanged

### Requirement: A backlink opens the note in the Brain

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainLinkTests.A_from_your_brain_item_is_a_link_that_opens_the_note_on_the_brain_side, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainLinkTests.A_host_that_cannot_switch_the_pane_lists_the_notes_as_text]
```

The system SHALL open a note listed in a From your Brain box on the Brain side of the pane when the reader follows it, and leave the header's scope and the task filter unchanged.

#### Scenario: Scope: backlog

- **Given** the scope is `backlog` alone and a chapter's From your Brain box lists `projects/plan.md`
- **When** the reader follows that note
- **Then** the pane shows the note on the Brain, and the scope is still `backlog`

## Bi-directional linking

```meta
type: requirements
related: [.devbook/domain/brain/features.md#bi-directional-linking]
```

> Linking Brain notes and tasks both ways through a note's
> `tasks` field (local ADR 0026 §3, ADR 0027 §6).

### Requirement: A task link is the task's id

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.BrainTaskLinkTests.A_task_id_is_a_guid_in_one_spelling, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.BrainTaskLinkTests.A_note_names_its_tasks_in_its_order_each_once_and_keeps_what_is_no_id, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.BrainTaskLinkTests.The_reader_asks_the_brain_s_own_database, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.BrainTaskLinkTests.A_brain_with_no_database_or_no_brain_links_no_task]
```

The system SHALL read each value of a Brain note's `tasks` field from the Brain's database as a task's stored id, a GUID compared case-insensitively and with or without braces.

#### Scenario: Two spellings of one task

- **Given** a Brain note whose `tasks` field holds a task's id in upper case and, in a later chapter, in lower case
- **When** the app reads the note's task links
- **Then** the note names that task once

### Requirement: A note lists the tasks it names

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainTaskLinkTests.A_note_lists_its_tasks_known_ones_followable_and_unknown_ones_dashed, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainTaskLinkTests.A_note_naming_no_task_draws_no_tasks_section, unit:dotnet:Backlog.UI.Components.UnitTests.BrainTaskLinkComponentTests.A_known_task_is_a_gold_chip_that_opens_it, unit:dotnet:Backlog.UI.Components.UnitTests.BrainTaskLinkComponentTests.An_unknown_task_is_a_dashed_chip_saying_so_with_nothing_to_press]
```

The system SHALL show in a Brain note's Properties panel a `tasks` row with one chip per task its `tasks` field names, opening a task this backlog holds and reading *not in this backlog* otherwise.

#### Scenario: A known and an unknown task

- **Given** a Brain note naming one task this backlog holds and one it does not
- **When** the pane shows the note
- **Then** the `tasks` row shows the first by its title as a chip that opens it, and the second as a dashed chip reading not in this backlog, and no error is shown

### Requirement: A task row counts the notes naming it, for the owner only

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.BrainTaskLinkTests.A_task_lists_the_notes_naming_it_in_title_order_each_once, unit:dotnet:Backlog.Modules.Work.UI.UnitTests.TasksPaneBrainNotesTests.A_row_named_by_brain_notes_carries_a_teal_badge_counting_them, unit:dotnet:Backlog.Modules.Work.UI.UnitTests.TasksPaneBrainNotesTests.With_no_brain_wired_no_row_carries_a_badge, unit:dotnet:Backlog.Modules.Work.UI.UnitTests.TasksPaneBrainNotesTests.Pressing_a_one_note_badge_opens_that_note, unit:dotnet:Backlog.UI.Components.UnitTests.BrainTaskLinkComponentTests.A_badge_with_no_note_draws_nothing, unit:dotnet:Backlog.UI.Components.UnitTests.BrainTaskLinkComponentTests.A_badge_with_several_notes_lists_them_and_opens_the_one_pressed]
```

The system SHALL draw on a task row a teal ◆ n note badge counting the notes in the owner's own Brain that name the task, opening the note on the Devbook pane's Brain side.

#### Scenario: Two notes name a task

- **Given** two of the owner's Brain notes name one task in their `tasks` field
- **When** the task list shows that task in a repository scope or the Brain scope
- **Then** its row carries ◆ 2 notes marked only you see this, and pressing it lists both notes to open

### Requirement: Create task links the task from its note

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.Brain.UnitTests.BrainPickupTests.Create_task_files_a_draft_in_the_brain_scope_pointing_at_the_note_and_lists_it, unit:dotnet:Backlog.Modules.Brain.UnitTests.BrainPickupTests.Create_task_from_a_selected_line_takes_the_line_as_its_title, unit:dotnet:Backlog.Modules.Brain.UnitTests.BrainPickupTests.Create_task_on_a_note_naming_repositories_files_one_task_in_each, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainPickupTests.Create_task_takes_the_selected_line_and_says_the_note_lists_it, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainPickupTests.Create_task_with_nothing_selected_asks_for_the_note_itself]
```

The system SHALL make, from a Brain note's **Create task**, a draft task titled by the selected line or the note's title, filed in the Brain scope or in each repository the note's `repos` names, carrying `#brain:<path>` in its Devbook references, and SHALL append its id to the note's `tasks`.

#### Scenario: A task from a selected line

- **Given** a Brain note with no `repos` and a line `- [ ] Buy boxes` selected in it
- **When** the reader presses Create task
- **Then** a draft task titled Buy boxes is filed in the Brain scope, it references the note, and the note's `tasks` lists its id

### Requirement: Plan this project names the plan in its note

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.Brain.UnitTests.BrainPickupTests.Plan_this_project_drafts_from_the_note_and_its_links_imports_under_a_plan_entry_and_names_the_tag, unit:dotnet:Backlog.Modules.Brain.UnitTests.BrainPickupTests.A_plan_naming_a_repository_the_note_does_not_is_refused_before_import, unit:dotnet:Backlog.Modules.Brain.UnitTests.BrainPickupTests.A_note_naming_a_repository_the_workspace_does_not_have_makes_nothing, unit:dotnet:Backlog.Modules.Brain.UnitTests.BrainPickupTests.Plan_this_project_is_refused_on_a_note_outside_projects, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainPickupTests.Plan_this_project_is_offered_on_a_project_note_and_asks_for_it, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainPickupTests.A_note_outside_projects_offers_no_plan]
```

The system SHALL offer **Plan this project** on a note under the Brain's projects area only, draft the plan from the note and the Brain notes its `related` names, import it under a `plan` entry whose Knowledge Ref is the note, and append the plan's Roadmap Tag to the note's `roadmap`.

#### Scenario: A project note becomes a plan

- **Given** a note under `projects/` relating one resource note, and a configured plan drafter
- **When** the reader presses Plan this project
- **Then** the drafter is asked with both notes, the plan's roadmap item references the project note, and the note's `roadmap` names the plan's tag

### Requirement: The open note shows the link a pickup wrote

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainPickupTests.Create_task_lists_the_new_task_on_the_open_note_at_once, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainPickupTests.Plan_this_project_reads_the_note_it_named_the_plan_in_again, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainPickupTests.A_link_the_note_refused_lists_no_task_the_note_does_not_name]
```

The system SHALL read the open note again once Create task or Plan this project has linked it, listing in its Properties panel every task its `tasks` field names, before the Brain database is rebuilt.

#### Scenario: The new task's chip without reopening the note

- **Given** a project note open in the Brain pane, its `tasks` field empty
- **When** the reader presses Create task and the pane says the note lists the task
- **Then** the note's `tasks` row shows the new task's chip without the note being opened again

### Requirement: A refused link keeps the work

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.Brain.UnitTests.BrainPickupTests.A_note_whose_meta_block_does_not_parse_keeps_the_task_and_says_the_link_was_not_written, unit:dotnet:Backlog.Modules.Brain.UnitTests.BrainPickupTests.A_refused_roadmap_link_keeps_the_plan_and_says_so, unit:dotnet:Backlog.Modules.Brain.UnitTests.BrainPickupTests.Without_a_brain_or_a_backlog_both_actions_are_unavailable_with_a_reason, unit:dotnet:Backlog.Modules.Brain.UnitTests.BrainPickupTests.Without_a_drafter_only_plan_is_unavailable, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainPickupTests.A_link_the_note_refused_is_said_as_a_warning_and_the_work_stays, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainPickupTests.Each_action_that_cannot_run_stays_disabled_with_its_reason]
```

The system SHALL keep a task or plan made from a note whose top `meta` block it cannot parse, and say the link was not written and why; and SHALL show each pickup disabled with its reason while no Brain folder, or for a plan no drafter, is set.

#### Scenario: A note with a broken meta block

- **Given** a Brain note whose `tasks` list is not closed on its line
- **When** the reader presses Create task
- **Then** the task is in the backlog, the note is unchanged, and the pane says the link was not written into the note

### Requirement: A pickup on an unknown repository makes nothing

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.Brain.UnitTests.BrainPickupTests.A_note_naming_a_repository_the_workspace_does_not_have_makes_nothing, unit:dotnet:Backlog.Modules.Brain.UnitTests.BrainPickupTests.A_plan_naming_a_repository_the_note_does_not_is_refused_before_import]
```

The system SHALL make no task or plan from a note whose `repos` names a repository this workspace does not have, and SHALL refuse whole a drafted plan naming a repository the note's `repos` does not.

#### Scenario: A note naming a repository the workspace does not have makes nothing

- **Given** a project note whose `repos` names a repository this workspace does not have
- **When** the reader presses Create task
- **Then** no task is made
- **And** the pane says why

#### Scenario: A plan naming a repository the note does not is refused before import

- **Given** a project note whose `repos` names one repository
- **And** a drafted plan that names another
- **When** the reader presses Plan this project
- **Then** nothing is imported

## Atlas edges

```meta
type: requirements
related: [.devbook/domain/brain/features.md#atlas-edges]
```

> Drawing repo links in the Brain's atlas.

### Requirement: A resolved repo link is an edge to the repository chapter

```meta
type: requirement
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
- **Then** the pane shows that repository's devbook at the chapter and the atlas closes

### Requirement: An unresolved repo link is drawn dashed

```meta
type: requirement
```

The system SHALL draw a repo link this machine cannot resolve as a dashed edge.

#### Scenario: Another machine's repository

- **Given** a Brain note linking an alias not configured here
- **When** the reader opens the Brain's atlas
- **Then** the edge is dashed, its node is a hollow ring, and the node's chip reads *not on this machine*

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
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.HomeWorkspaceSurfaceTests.With_the_lobes_flag_on_the_headers_atlas_takes_the_screen_and_its_option_returns_to_the_view, unit:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.The_atlas_offers_no_scope_switch_and_draws_the_shells_scope, unit:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.An_empty_shell_scope_draws_the_brain_and_every_registered_devbook_and_no_ghost, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookLobesTests.Each_scope_counts_its_regions_its_items_and_the_notes_linking_in, unit:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.The_foot_shows_the_hint_with_the_zoom_level_and_the_marker_turns_with_the_camera, unit:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.The_stylesheet_spaces_the_headline_from_the_title_as_the_design_does]
```

The system SHALL open one full-window atlas from the shell header that draws the Brain and the devbook of every registered repository as brains the reader rotates by dragging and zooms by scrolling.

#### Scenario: Opening from the header

- **Given** a Brain index, two registered repositories with devbooks, and nothing pressed in the header's repository scope
- **When** the reader opens the atlas from the shell header
- **Then** the atlas fills the window in the All layout, with the Brain and both devbooks drawn

#### Scenario: Rotating and zooming

- **Given** the atlas is open
- **When** the reader drags across it and then scrolls
- **Then** the drag rotates the brains and the scroll changes the zoom the atlas reports

#### Scenario: The headline

- **Given** the atlas is open in All
- **When** the reader reads its header
- **Then** the dash before the headline stands apart from the title, as in "ATLAS — Brain + 2 devbooks"

### Requirement: The map fills the atlas and its controls float over it

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.The_stylesheet_floats_every_part_over_a_full_bleed_map, unit:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.The_parts_are_siblings_of_the_atlas_in_the_order_the_eye_meets_them, unit:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.The_stylesheet_stacks_a_narrow_window_in_one_column_with_the_panel_in_a_sheet, unit:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.The_panels_disclosure_names_the_panel_and_the_card_and_opens_the_sheet]
```

The system SHALL draw the map across the whole atlas in a window wider than 60rem, with the title, the left panel, the scope card, the top-right controls, the chips, the list of marks and the foot floating over it, and SHALL stack them in one column in a window 60rem wide or narrower, with the panel and the scope card folded behind one disclosure, the map in view and nothing overlapping.

#### Scenario: A wide window

- **Given** the atlas at 1440 × 900
- **When** the reader opens it
- **Then** the map fills the atlas, and the panel, the card, the controls, the chips, the list and the foot float over it

#### Scenario: Dragging on a control

- **Given** the atlas is open in a wide window
- **When** the reader drags or scrolls on the left panel, a chip or the list
- **Then** the camera does not move

#### Scenario: A phone

- **Given** the atlas at 390 × 844
- **When** the reader opens it
- **Then** the chips keep one sideways-scrolling row, the panel and the card sit behind one disclosure, the map is in view with its list under it, and nothing overlaps

### Requirement: The atlas draws the header's repository scope

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.The_atlas_offers_no_scope_switch_and_draws_the_shells_scope, unit:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.A_new_shell_scope_hands_the_renderer_a_new_layout_which_resets_the_camera, unit:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.Several_in_view_draw_all_with_only_those_scopes, unit:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.An_empty_shell_scope_draws_the_brain_and_every_registered_devbook_and_no_ghost, unit:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.The_shells_one_member_opens_its_scope_and_one_with_no_devbook_says_so, unit:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.A_shell_scope_change_lays_out_live_and_keeps_region_hides_labels_pause_and_tech, unit:dotnet:Backlog.Desktop.UI.UnitTests.HomeWorkspaceSurfaceTests.A_header_chip_press_lays_the_open_atlas_out_again, unit:dotnet:Backlog.Desktop.UI.UnitTests.HomeWorkspaceSurfaceTests.Opening_the_atlas_keeps_a_plural_scope_and_ctrl_on_a_chip_adds_to_it_while_it_has_the_screen, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookLobesAtlasTests.InView_keeps_the_scopes_their_nodes_and_the_edges_between_them]
```

The system SHALL draw the members of the shell header's repository scope, one member as that scope alone, several or none pressed as All with only those scopes (the Brain in the middle when in view, each devbook a smaller brain around it), re-laying out while open when the scope changes, and say in words when nothing in scope has a devbook.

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
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookLobesTests.An_unregistered_alias_is_a_ghost_scope_holding_only_the_named_chapters_in_the_links_words, unit:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.Ghosts_is_a_toggle_that_draws_every_ghost_in_all_and_is_absent_without_one, unit:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.A_ghost_row_steps_into_the_ghost_and_back_ghosts_off_or_a_shell_change_leaves_it, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookLobesAtlasTests.In_all_each_tag_carries_its_count_and_a_ghosts_says_it_is_not_registered, unit:dotnet:Backlog.UI.Components.UnitTests.LobesAnatomyScriptTests.A_ghost_scope_makes_no_dust_and_its_outline_is_stroked_dashed_in_the_ghost_ink, unit:dotnet:Backlog.UI.Components.UnitTests.LobesAnatomyScriptTests.At_any_angle_the_outline_hugs_the_turned_shell]
```

The system SHALL draw a repository alias the Brain links to that is not registered on this machine as a dashed ghost devbook holding only the chapters the notes name, in the link's own words, drawn in All while the Ghosts toggle (offered while a ghost exists) is on, and its panel row steps into it alone.

#### Scenario: Another machine's repository

- **Given** Brain notes linking three chapters of an alias not registered here
- **When** the reader turns on Ghosts and presses the alias's row
- **Then** its brain alone is a dashed outline holding those three chapters, each named as its link wrote it

#### Scenario: Its tag in All

- **Given** a ghost devbook, a registered devbook, and Ghosts on
- **When** the reader opens the atlas in All
- **Then** the registered devbook's tag gives its name and its count, and the ghost's reads its alias and "· not registered"

### Requirement: A chapter of a devbook not indexed yet says the index is missing

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookLobesTests.A_chapter_of_a_devbook_not_indexed_yet_says_so_rather_than_that_it_is_no_chapter, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookLobesTests.A_chapter_an_indexed_devbook_does_not_hold_is_still_no_chapter_in_its_devbook, unit:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.A_chapter_of_a_devbook_not_indexed_yet_says_so_on_its_chip_as_the_card_does]
```

The system SHALL give a chapter the notes name in a registered devbook whose index is not built yet a chip that reads *its devbook is not indexed yet — see its scope card*, and keep *not a chapter in its devbook* for a chapter an indexed devbook does not hold.

#### Scenario: A devbook not indexed yet

- **Given** a Brain note linking a chapter of a registered repository whose devbook index has not been built
- **When** the reader selects that chapter in the atlas
- **Then** it is drawn dashed, its chip reads *its devbook is not indexed yet — see its scope card*, and the scope's card says "Not indexed yet"

#### Scenario: A chapter an indexed devbook does not hold

- **Given** a Brain note linking a path that a registered, indexed devbook has no chapter for
- **When** the reader selects that chapter in the atlas
- **Then** it is drawn dashed and its chip reads *not a chapter in its devbook*

### Requirement: A Brain note's region comes from its PARA area

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookLobesTests.A_brain_note_is_placed_by_its_para_area, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookLobesTests.The_para_field_wins_over_the_folder, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookLobesTests.An_area_declared_beyond_para_is_parietal, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookLobesTests.Archive_is_the_dust_and_no_region, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookLobesTests.The_brain_stem_holds_conventions_and_the_area_roots_and_occipital_the_repository_hubs, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookLobesTests.The_para_attribute_wins_over_the_folder_for_a_note_and_its_chapters, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookLobesTests.A_para_area_in_a_folder_of_another_name_keeps_its_region]
```

The system SHALL place each Brain note in a region by its PARA area: Projects in Frontal; Areas, Resources and any area `CONVENTIONS.md` declares beyond PARA in Parietal; People in Temporal; the linked repository chapters in Occipital; Journal and the inbox in Cerebellum; area roots and `CONVENTIONS.md` in the Brain stem; and Archive as the faint outer dust.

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
tests: [unit:dotnet:Backlog.UI.Components.UnitTests.LobesAnatomyScriptTests, unit:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.Technology_starts_hidden_in_a_devbooks_scope_with_its_count_still_in_the_panel, unit:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.The_reader_shows_technology_with_its_chip_its_row_or_all, unit:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.Technology_starts_hidden_in_all_and_the_tech_toggle_beside_labels_reads_not_pressed, unit:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.The_tech_toggle_shows_technology_in_all_and_leaves_each_scopes_own_chip_unchanged, unit:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.The_tech_toggle_is_alls_alone, unit:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.A_ghost_devbooks_named_technology_starts_hidden_in_its_scope_and_in_all_and_shows_with_its_chip_or_tech, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookLobesAtlasTests.The_index_in_all_leaves_out_the_regions_hidden_in_all, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookLobesAtlasTests.The_tech_regions_are_each_devbooks_parietal_ghosts_included_and_not_the_brains]
```

The system SHALL place each devbook chapter in a region by its folder: `arc42` in Frontal, `tech` in Parietal, `domain` in Temporal, `design` in Occipital, `ai` in Cerebellum, and each folder's convention root and the reading-order roots in the Brain stem, and SHALL start a devbook's Parietal region hidden in its scope until the reader turns it on with its chip, its panel row or All, and SHALL start every devbook's `tech/` chapters hidden in the All scope until the reader turns on that scope's Tech toggle, which leaves each devbook scope's own Parietal chip unchanged.

#### Scenario: Technology starts hidden

- **Given** a devbook with chapters under `tech/`
- **When** the reader opens that devbook's scope
- **Then** no `tech/` chapter is drawn on the map or listed beside it, its Parietal chip and panel row read not pressed, and the panel still gives Parietal its count

#### Scenario: The reader shows technology

- **Given** a devbook's scope with Parietal hidden
- **When** the reader presses the Parietal chip, its panel row, or All
- **Then** the devbook's `tech/` chapters are drawn in Parietal and listed beside the map

#### Scenario: Technology starts hidden in All

- **Given** registered devbooks with chapters under `tech/`
- **When** the reader opens the All scope
- **Then** no devbook's `tech/` chapter is drawn on the map or listed beside it, and the Tech toggle after Labels and Pause reads not pressed

#### Scenario: The reader shows technology in All

- **Given** the All scope with technology hidden
- **When** the reader presses the Tech toggle
- **Then** every devbook's `tech/` chapters are drawn in its Parietal region and listed beside the map, and each devbook scope's own Parietal chip is unchanged

#### Scenario: A decision record

- **Given** a devbook with a decision record under `arc42/adr/`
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

### Requirement: Brain and devbook marks keep their colours and bundles show the links

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookLobesAtlasTests.A_brain_mark_wears_the_brains_tone_in_the_index_and_a_devbook_mark_stays_gold, unit:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.The_component_stylesheet_paints_a_brain_mark_in_the_brains_accent]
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
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.In_all_the_panel_lists_the_scopes_in_view_with_their_counts_and_a_row_asks_the_shell_for_it, unit:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.In_a_scope_the_panel_lists_its_six_regions_with_what_each_holds_and_its_count, unit:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.In_a_scope_the_top_right_has_labels_all_none_and_one_chip_per_region, unit:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.In_all_there_are_no_chips_and_no_all_or_none, unit:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.All_and_none_act_on_the_current_scope_only, unit:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.Labels_is_a_toggle_that_reports_its_state, unit:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.None_in_a_scope_hides_its_archive_dust_and_its_rows_and_all_brings_them_back, unit:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.The_show_all_tool_is_named_all_regions_and_starts_with_its_word, unit:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.Technology_starts_hidden_in_all_and_the_tech_toggle_beside_labels_reads_not_pressed, unit:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.Without_a_host_to_ask_alls_rows_are_a_plain_legend_and_its_card_offers_nothing]
```

The system SHALL list the scopes in view with their counts in the left panel in All, a row asking the header's scope for that scope alone, and the six regions with what each holds and its count in a single scope; offer Labels and Pause at the top right, with All, None and one chip per region in a single scope and none of them in All; apply the chips, Labels, All and None to the current scope only; hide a scope's Archive dust with its regions on None and show it again on All; and name the top right's All "All regions".

#### Scenario: None in one scope

- **Given** the atlas in the Brain scope with every region shown, and a devbook's regions all shown
- **When** the reader presses None and then presses that devbook's header chip
- **Then** the Brain's regions are hidden and the devbook's regions are all still shown

#### Scenario: The panel follows the scope

- **Given** the atlas in All
- **When** the reader presses the header's Brain chip alone
- **Then** the left panel, headed Anatomical regions, lists the six regions in place of the scopes, and the chips at the top right are the six regions'

#### Scenario: A row opens a scope

- **Given** the atlas in All
- **When** the reader presses a devbook's row in the left panel
- **Then** the header's scope becomes that devbook alone and the atlas shows its scope

#### Scenario: None hides the Archive

- **Given** the atlas in the Brain scope with a note in the Archive
- **When** the reader presses None, then All
- **Then** None leaves no mark on the map and no row in the list, the archived note among them, and All brings the note back

#### Scenario: No chips in All

- **Given** the atlas in All
- **When** the reader looks at the top right
- **Then** there is no chip and no All or None

### Requirement: The scope card offers one action for its scope

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.The_scope_card_says_when_the_scope_was_last_indexed_and_offers_its_action, unit:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.The_card_raises_the_hosts_callback_and_the_atlas_draws_no_close_of_its_own, unit:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.The_stylesheet_scrolls_only_the_panels_rows_so_the_scope_card_stays_in_view, unit:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.Step_into_the_brain_asks_the_shell_for_the_brain, unit:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.A_ghost_row_steps_into_the_ghost_and_back_ghosts_off_or_a_shell_change_leaves_it]
```

The system SHALL show a scope card naming the scope with its counts, when its index was last built, and its action: Open in the pane for the Brain, Open devbook for a devbook, Register repository with Back to all scopes for a ghost devbook, and Step into the Brain for All, which asks the header's scope for the Brain.

#### Scenario: A devbook

- **Given** the atlas in a registered devbook's scope
- **When** the reader presses Open devbook on its card
- **Then** the pane shows that repository's devbook and the atlas closes

#### Scenario: A ghost devbook

- **Given** the atlas in a ghost devbook's scope
- **When** the reader reads its card
- **Then** the card offers Register repository and Back to all scopes

#### Scenario: When it was indexed

- **Given** the Brain's index was built four minutes ago
- **When** the reader opens the Brain scope
- **Then** its card says "Indexed 4 minutes ago"

#### Scenario: A short window

- **Given** the atlas at 1440 by 900 in the scope of a devbook not indexed yet, whose card explains why
- **When** the reader reads its card
- **Then** the card and its action are in view without scrolling the panel; the rows above it scroll instead

### Requirement: Without a Brain index the atlas offers to build one

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.With_no_brain_index_the_empty_state_offers_to_build_it_and_a_way_back_instead_of_a_map, unit:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.Build_the_index_now_builds_it_and_the_map_takes_the_empty_states_place, unit:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.A_build_that_fails_or_finds_nothing_says_why_and_keeps_the_offer, unit:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.A_host_that_cannot_build_the_index_offers_only_the_way_back, unit:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.While_the_index_builds_the_button_is_busy_says_so_and_a_second_press_starts_no_second_build, unit:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.An_atlas_opened_on_a_scope_over_the_empty_state_opens_there_once_the_index_is_built, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookLobesTests.The_lobes_source_builds_the_brains_index_through_the_refresher, unit:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.The_empty_states_header_names_the_brain_beside_the_title]
```

The system SHALL, with no Brain index yet, name the Brain beside the atlas's title, say it is not indexed and offer Build the index now and Back to notes instead of an empty map.

#### Scenario: A Brain never indexed

- **Given** a Brain folder whose index has not been built
- **When** the reader opens the atlas
- **Then** its header reads "Atlas" with the Brain's badge beside it, it says the Brain is not indexed yet and offers Build the index now and Back to notes, and draws no map

#### Scenario: Building it

- **Given** the atlas shows that the Brain is not indexed yet
- **When** the reader presses Build the index now
- **Then** the index is built and the map takes the empty state's place

### Requirement: The foot shows the zoom and the orientation

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.The_foot_shows_the_hint_with_the_zoom_level_and_the_marker_turns_with_the_camera]
```

The system SHALL show under the map the drag and scroll hint with the zoom level, and an orientation marker that turns with the camera.

#### Scenario: The foot shows the hint with the zoom level and the marker turns with the camera

- **Given** the atlas at its default view
- **When** the reader scrolls to zoom in to 150%
- **Then** the hint ends with 150% and the orientation marker has turned with the camera

### Requirement: The keyboard browses the list without opening details

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.The_keyboard_arrows_through_the_list_without_opening_the_sheet_and_enter_opens_it, unit:dotnet:Backlog.UI.Components.UnitTests.GraphAtlasIndexTests.The_arrows_and_the_ends_move_the_active_row_and_leave_the_selection, unit:dotnet:Backlog.UI.Components.UnitTests.GraphAtlasIndexTests.Enter_or_space_selects_the_row_the_keyboard_is_on, unit:dotnet:Backlog.UI.Components.UnitTests.GraphAtlasIndexTests.Components_js_refuses_the_index_keys_default_at_the_keydown_and_lets_them_bubble, unit:dotnet:Backlog.UI.Components.UnitTests.GraphAtlasTests.Arrowing_the_index_spotlights_the_row_on_the_picture_and_enter_selects_it, unit:dotnet:Backlog.UI.Components.UnitTests.GraphAtlasTests.Clearing_the_selection_leaves_the_tab_stop_on_the_row_and_clears_the_spotlight]
```

The system SHALL keep the marks list one tab stop: arrows, Home and End move focus and spotlight between rows without opening details, Enter or Space opens them, and Escape closes them, refocusing the row.

#### Scenario: Arrowing down the list

- **Given** the atlas in the Brain scope with no mark selected
- **When** the reader tabs into the list beside the map and presses the down arrow
- **Then** the focus and the map's spotlight move from the first mark to the second, and no details are open

#### Scenario: Opening and closing a mark's details

- **Given** the reader has arrowed to a mark in the list
- **When** the reader presses Enter, then Escape
- **Then** Enter opens that mark's details, and Escape closes them with the focus back on its row

### Requirement: Every atlas control is a full-size button

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.Every_control_of_the_atlas_is_a_real_button, unit:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.Every_control_of_the_empty_state_is_a_real_button, unit:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.The_stylesheet_gives_every_atlas_control_a_44px_target_and_a_focus_ring]
```

The system SHALL make every control of the atlas a real button at least 44 px square with a visible focus ring, and every toggle report `aria-pressed`.

#### Scenario: A region chip

- **Given** the atlas in the Brain scope
- **When** the reader tabs to a region chip
- **Then** the chip shows a focus ring, is at least 44 px square, and reports whether it is pressed

### Requirement: Selecting a mark opens its details and follows it into the Devbook

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.A_brain_note_offers_to_open_in_the_pane, unit:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.A_resolved_chapter_opens_its_devbook_and_a_dashed_one_says_why_it_cannot, unit:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.A_devbook_chapter_no_note_links_to_still_opens_in_its_devbook, unit:dotnet:Backlog.Desktop.UI.UnitTests.HomeWorkspaceSurfaceTests.A_chapter_followed_out_of_the_atlas_opens_the_devbook_in_its_place, unit:dotnet:Backlog.Desktop.UI.UnitTests.HomeWorkspaceSurfaceTests.A_heading_chapter_followed_out_of_the_atlas_opens_the_devbook_at_that_heading, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneChapterNavigationTests.A_request_with_an_anchor_into_an_arc42_chapter_brings_the_heading_into_view, unit:dotnet:Backlog.UI.Components.UnitTests.BacklogRevealHeadingScriptTests]
```

The system SHALL open a mark's details when the reader selects it on the map or in the list beside it, and following a Brain note, a gold chip or a devbook's own chapter out of them SHALL give the Devbook the screen in the atlas's place, at the heading the chapter names when it is a heading inside a file.

#### Scenario: Selecting a mark

- **Given** the atlas is open in the All scope
- **When** the reader selects a devbook chapter's mark in the list beside the map
- **Then** its details open, offering to open the chapter in its devbook

#### Scenario: A dashed chip

- **Given** a chapter a note links to in a repository not registered here
- **When** the reader selects its mark
- **Then** its details show the dashed chip with the reason it cannot be followed, and nothing to press

#### Scenario: A chapter that is a heading inside a file

- **Given** the atlas shows *Quality Goals*, a heading in `.devbook/arc42/01-introduction-and-goals.md`
- **When** the reader selects its mark and opens it
- **Then** the atlas closes, the Devbook opens that file, and the reading is scrolled to *Quality Goals*, whether the chapter was the devbook's own or a note's gold chip

### Requirement: The pane's Atlas button follows the flag

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneAtlasTests.With_the_lobes_flag_on_the_atlas_button_opens_the_lobes_atlas_at_the_repository, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneAtlasTests.With_the_lobes_flag_off_the_atlas_button_opens_todays_atlas, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneAtlasTests.On_the_brain_the_atlas_button_opens_the_lobes_atlas_at_the_brain, unit:dotnet:Backlog.Desktop.UI.UnitTests.HomeWorkspaceSurfaceTests.The_devbooks_atlas_button_opens_the_atlas_on_the_shells_scope_and_the_way_back_returns_to_the_devbook]
```

The system SHALL open the Lobes atlas on the header's repository scope from the Devbook pane's Atlas button while `atlas-lobes` is on, and today's atlas otherwise, leaving the Technology section to its own views.

#### Scenario: On a repository

- **Given** `atlas-lobes` is on, the header's scope is `backlog` alone, and the pane shows `backlog`
- **When** the reader presses Atlas
- **Then** the Lobes atlas opens in the `backlog` scope

#### Scenario: Flag off

- **Given** `atlas-lobes` is off and the pane shows the Brain
- **When** the reader presses Atlas
- **Then** today's atlas of the Brain opens

#### Scenario: The Technology section

- **Given** `atlas-lobes` is on
- **When** the reader opens the Technology section
- **Then** it shows its own views, and no atlas draws the stack

### Requirement: A drag turns the brains like a globe in the hand

```meta
type: requirement
tests: [unit:dotnet:Backlog.UI.Components.UnitTests.LobesCameraScriptTests.A_fling_slows_and_comes_to_rest_within_a_second_and_a_half, unit:dotnet:Backlog.UI.Components.UnitTests.LobesCameraScriptTests.One_long_frame_moves_the_camera_as_far_as_two_short_ones]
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
tests: [unit:dotnet:Backlog.UI.Components.UnitTests.LobesCameraScriptTests.A_zoom_keeps_the_point_under_the_cursor_where_it_is, unit:dotnet:Backlog.UI.Components.UnitTests.LobesCameraScriptTests.The_pan_is_held_at_the_centre_until_zoomed_in_and_never_past_the_edge, unit:dotnet:Backlog.UI.Components.UnitTests.LobesCameraScriptTests.An_easing_closes_on_its_target_and_then_stops_there]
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
tests: [unit:dotnet:Backlog.UI.Components.UnitTests.LobesCameraScriptTests.The_scope_curve_starts_at_rest_ends_at_rest_and_never_turns_back, unit:dotnet:Backlog.UI.Components.UnitTests.LobesCameraScriptTests.Easing_home_takes_the_short_way_round_however_far_the_idle_turn_wound]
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
```

The system SHALL keep the camera's view and its motion when the reader shows or hides a region or turns Labels on or off.

#### Scenario: A toggle mid-turn

- **Given** the brains are turning
- **When** the reader hides a region or turns Labels off
- **Then** the brains keep turning from where they were, with no jump

### Requirement: The brains turn on their own only while nobody uses them

```meta
type: requirement
tests: [unit:dotnet:Backlog.UI.Components.UnitTests.LobesCameraScriptTests.The_idle_turn_waits_its_delay_then_ramps_in_over_transition_slow, unit:dotnet:Backlog.UI.Components.UnitTests.LobesCameraScriptTests.The_idle_turn_is_slow_enough_to_take_about_a_hundred_seconds_a_turn, unit:dotnet:Backlog.UI.Components.UnitTests.LobesCameraScriptTests.Resuming_after_a_pause_waits_the_delay_from_the_resume_then_eases_in, unit:dotnet:Backlog.UI.Components.UnitTests.LobesCameraScriptTests.Any_other_hand_over_keeps_the_last_input_it_remembers, unit:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.Pause_is_a_toggle_that_holds_the_idle_turn, unit:dotnet:Backlog.Desktop.UI.UnitTests.LobesAtlasTakeoverTests.Pausing_changes_nothing_but_the_idle_turn, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookLobesAtlasTests.The_idle_turn_is_on_unless_paused_and_passes_through]
```

The system SHALL turn the brains slowly on their own only after four seconds without input, stop the turn at once when the reader presses, scrolls or rests the pointer on a mark, and offer a Pause toggle that holds the turn while the atlas is open until the reader presses it again.

#### Scenario: Left alone

- **Given** the atlas is open with the brains at rest
- **When** the reader leaves the map untouched for four seconds
- **Then** the brains start turning slowly, about one turn in a hundred seconds

#### Scenario: Coming back

- **Given** the brains are turning on their own
- **When** the reader presses or scrolls on the map, or rests the pointer on a mark
- **Then** the turn stops at once, and starts again only after four more seconds without input

#### Scenario: Pausing

- **Given** the brains are turning on their own
- **When** the reader presses Pause
- **Then** the brains stop, Pause reads pressed, and they stay still until Pause is pressed again

#### Scenario: Resuming

- **Given** the reader has paused the brains
- **When** the reader presses Pause again
- **Then** the brains wait four seconds without input, then ease into the turn

### Requirement: Reduced motion holds the atlas still

```meta
type: requirement
```

The system SHALL, under reduced motion, turn the brains only while a drag lasts, land a scroll and a new layout at once, and never turn the brains on their own.

#### Scenario: Reduced motion

- **Given** reduced motion is on
- **When** the reader drags quickly and lets go, then scrolls, then changes the header's scope
- **Then** the drag turns the brains only until the release, and the zoom and the default view arrive at once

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
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainCaptureTests.Capture_writes_a_note_into_inbox_and_opens_it, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainNoteWriterTests.A_capture_lands_in_inbox_under_the_para_default, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainNoteWriterTests.A_capture_lands_in_the_area_the_conventions_name_the_inbox, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainNoteWriterTests.A_taken_name_gets_the_next_free_one_and_nothing_is_overwritten, e2e:dotnet:Backlog.EndToEndTests.BrainTests.Capture_writes_a_note_into_the_inbox_area_and_typed_structure_stays_text]
```

The system SHALL write a capture's title and body as a new note with a `meta` block in the Brain's inbox area.

#### Scenario: The PARA default

- **Given** a Brain under the PARA default
- **When** the reader captures the title "Ideas for the sync" with a body
- **Then** a new note in `_inbox` carries that title, that body and a `meta` block

### Requirement: Typed text never becomes structure

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.BrainNoteTextTests, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainCaptureTests.Typed_structure_is_written_as_text, unit:dotnet:Backlog.Modules.Brain.UnitTests.InboxBrainTargetTests.A_typed_fence_in_an_inbox_note_stays_text, e2e:dotnet:Backlog.EndToEndTests.BrainTests.Capture_writes_a_note_into_the_inbox_area_and_typed_structure_stays_text]
```

The system SHALL write a capture's text so that no heading, fence or `meta` block typed into it becomes the note's structure.

#### Scenario: A typed fence

- **Given** a capture body holding a line of three backticks followed by `meta`
- **When** the reader captures it
- **Then** the note has one `meta` block, its own, and the typed line reads back as text

### Requirement: To Brain writes a note and nothing on the feed

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.Brain.UnitTests.InboxBrainTargetTests.An_inbox_note_becomes_a_brain_note_with_its_title_and_body, unit:dotnet:Backlog.Modules.Inbox.UnitTests.RouteToBrainTests.An_inbox_note_keeps_its_title_and_body_and_stays_on_the_phone]
```

The system SHALL write an Inbox item routed **To Brain** as a note in the Brain's inbox area, keeping its title and body, and put no `note` document for it on the task feed.

#### Scenario: An Inbox note

- **Given** an Inbox note titled "Standup"
- **When** the reader routes it To Brain
- **Then** the Brain's inbox area holds a note titled "Standup" with the same body, and the item is routed

### Requirement: A target outside the Brain's areas writes nothing

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainNoteWriterTests.A_target_that_is_not_an_area_writes_nothing]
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
tests: [unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainNoteWriterTests.A_taken_name_gets_the_next_free_one_and_nothing_is_overwritten]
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
tests: [unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.Mcp.BrainScopeToolsTests.Reading_a_brain_note_answers_its_text, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.Mcp.BrainScopeToolsTests.The_brain_scope_lists_the_brain_as_its_one_context, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.Mcp.BrainScopeToolsTests.Listing_brain_remarks_answers_the_written_live_ones_on_the_brain, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.Mcp.BrainScopeToolsTests.A_brain_remark_is_resolved_under_the_brain_scope, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.Mcp.BrainScopeToolsTests.A_blank_repository_is_still_required_rather_than_read_as_the_brain]
```

The system SHALL answer the tools that list knowledge contexts, read a chapter, and list and resolve remarks for the Brain's reserved scope as they do for a repository alias.

#### Scenario: Reading a Brain note

- **Given** a Brain note in `projects`
- **When** an assistant reads it through the read-chapter tool with the Brain scope `#brain` and the path `projects/plan.md`
- **Then** the tool answers with the note's text

### Requirement: The capture tool writes into the inbox area

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.Mcp.BrainScopeToolsTests.A_capture_lands_in_the_inbox_area_and_reads_back_as_written, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.Mcp.BrainScopeToolsTests.A_second_capture_under_the_same_title_never_overwrites_the_first]
```

The system SHALL write a note sent to the capture tool into the Brain's inbox area through the writer the pane's Capture uses.

#### Scenario: An assistant captures

- **Given** a Brain folder is set
- **When** an assistant calls the capture tool with a title and a body
- **Then** a new note with that title and body is in the Brain's inbox area


### Requirement: An empty repository is not the Brain

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.Mcp.BrainScopeToolsTests.A_blank_repository_is_still_required_rather_than_read_as_the_brain]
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
tests: [unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.Mcp.BrainScopeToolsTests.A_path_rooted_somewhere_else_is_refused, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.Mcp.BrainScopeToolsTests.A_note_reached_through_a_link_is_refused]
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
tests: [unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.Mcp.BrainScopeToolsTests.A_brain_remark_asked_under_a_repository_is_refused, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.Mcp.BrainScopeToolsTests.A_repository_remark_asked_under_the_brain_is_refused]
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
related: [.devbook/domain/brain/features.md#para-organization, .devbook/domain/brain/domain.md#para-category, .devbook/domain/brain/domain.md#knowledge-note, .devbook/arc42/adr/0054-clarify-outcomes-follow-gtd-and-each-item-has-one-home.md]
```

> Local ADR 0054 decides these. Only the first is built. The tab order follows plan `brain-lens-journal-books` (local ADR 0076): `someday` moved after `resources`, and People and the journal became collections.

### Requirement: The PARA default holds someday after resources

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.BrainNoteDestinationsTests.The_para_default_set_has_six_areas_with_someday_after_resources, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.BrainNoteDestinationsTests.A_brain_declaring_its_own_areas_gets_no_someday, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainModeTests.With_no_areas_declared_the_six_para_areas_then_the_collections_are_the_tabs]
```

The system SHALL show, for a Brain whose `CONVENTIONS.md` declares no areas, the areas `_inbox`, `projects`, `areas`, `resources`, `someday` and `archive` in that order, then the default collections, and SHALL add no `someday` area to a Brain that declares its own.

#### Scenario: No declaration

- **Given** a `CONVENTIONS.md` declaring no areas
- **And** no other top folder holds a note
- **When** the pane shows the Brain
- **Then** it shows the tabs `_inbox`, `projects`, `areas`, `resources`, `someday` and `archive`, in that order
- **And** after a divider, the collections Journal, People, Meetings, Books and Events

#### Scenario: Declared areas

- **Given** a `CONVENTIONS.md` declaring the areas *Work* (`work`) and *Home life* (`home`)
- **And** no other top folder holds a note
- **When** the pane shows the Brain
- **Then** it shows the tabs *Work* and *Home life* and no *Someday* tab

### Requirement: The app never writes a review date

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainNoteLinkWriterTests.A_link_written_beside_a_review_date_never_touches_it]
```

The system SHALL read a note's optional `review` date and SHALL never add, change or remove it, through capture, To Brain or the link writer.

#### Scenario: A link written beside a review date never touches it

- **Given** a note whose top `meta` block says `review: 2026-12-01`
- **When** the app appends a task id to the note's `tasks` field
- **Then** the block still says `review: 2026-12-01`, byte for byte

### Requirement: A note's review date comes due

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainReviewDateReaderTests.The_notes_whose_review_date_has_come_arrive_oldest_first, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainReviewDateReaderTests.An_unreadable_date_is_a_warning_and_the_rest_still_answer, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainReviewDateReaderTests.A_later_day_brings_the_future_review_in_and_a_headings_review_never, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.Mcp.BrainReviewToolTests.It_answers_the_due_notes_and_the_warnings_for_today]
```

The system SHALL keep the `review` value of a note's top `meta` block in the Brain's database as written, and SHALL answer the notes whose date is on or before a given day, oldest first, to the app and through `list_brain_reviews`. A value that is not a `YYYY-MM-DD` date SHALL be a warning beside that answer, never an error.

#### Scenario: A review date that has come

- **Given** a note whose top `meta` block says `review: 2026-11-01`
- **When** the app asks for the notes due on 2026-11-11
- **Then** the note is in the answer, with its date

#### Scenario: A review value that is no date

- **Given** a note whose top `meta` block says `review: next week`
- **When** the app asks for the notes due on any day
- **Then** the note is listed as a warning and left out of the due notes
- **And** the build and the other notes' answer go on as before


## Tabs, lens folders and collections

```meta
type: requirements
related: [.devbook/domain/brain/features.md#para-organization, .devbook/domain/brain/features.md#life-lens, .devbook/domain/brain/features.md#collections, .devbook/arc42/adr/0076-the-brain-gains-a-life-lens-collections-a-journal-and-books.md]
```

### Requirement: One area folder is one tab

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.BrainConventionsTests.An_underscored_folder_is_the_declared_area_it_reads_as, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.BrainConventionsTests.A_folder_on_disk_in_another_case_is_one_tab, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.BrainConventionsTests.Two_folders_that_read_the_same_keep_distinct_tab_names]
```

The system SHALL show one tab for a declared area whose folder is on disk in another case or with a `_` or `-` at either end, listing that folder.

#### Scenario: An underscored archive

- **Given** a Brain with no `CONVENTIONS.md` and an `_archive` folder holding a note
- **When** the pane shows the Brain
- **Then** it shows one Archive tab, listing `_archive`

### Requirement: A lens folder is no tab

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.BrainConventionsTests.A_lens_folder_is_no_tab_and_merges_into_the_areas_it_names, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookMenuBrainTests.A_lens_folder_lists_inside_the_areas_it_names_and_an_ignored_path_nowhere, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.BrainConventionsTests.Without_an_areas_tab_a_lens_folder_keeps_a_tab_of_its_own]
```

The system SHALL show no tab for a folder `CONVENTIONS.md` lists under `## Lens`, SHALL list its first-level folder named like an area's folder in that area's tab, and SHALL list the rest of it under the Areas tab in a group named after the lens folder.

#### Scenario: A Work lens folder

- **Given** a `CONVENTIONS.md` listing `Work` under `## Lens`, and notes in `Work/projects/` and `Work/customers/`
- **When** the pane shows the Brain
- **Then** there is no Work tab
- **And** the Projects tab lists `Work/projects` in a row named Work
- **And** the Areas tab lists `Work/customers` in a group named Work

### Requirement: A lens folder's note keeps its folder as its para

```meta
type: requirement
related: [.devbook/domain/brain/domain.md#para-category, .devbook/domain/brain/features.md#life-lens]
tests: [unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainCorpusProfileTests.A_lens_folders_merged_note_keeps_its_top_folder_as_its_para]
```

The system SHALL record as a lens folder's note's `para` the lens folder it lives in, including a note the pane merges into an area's tab, unless the note's own `para` field names another area.

#### Scenario: A note merged into Projects

- **Given** a `CONVENTIONS.md` listing `Work` under `## Lens`, and a note `Work/projects/launch.md` with no `para` field
- **When** the Brain's database is built
- **Then** the note's `para` is `Work`, while the pane lists it under the Projects tab

### Requirement: A collection lists its notes by type

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainCollectionTabsTests.A_collection_lists_every_note_of_its_type_wherever_it_is_filed, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainCollectionTabsTests.The_collections_follow_the_areas_after_a_divider, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainCollectionTabsTests.A_folder_named_after_a_collection_is_its_folder_and_its_notes_are_not_listed_again, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.BrainConventionsTests.A_folder_named_after_a_collection_is_the_collection_s_not_an_area]
```

The system SHALL show, after a divider following the area tabs, one tab per collection `CONVENTIONS.md` declares, or the default five for a Brain on the PARA set, listing every note whose `meta` block names the collection's `type` and every note in the top folder named after it, and SHALL leave a note with only YAML front matter out.

#### Scenario: Books filed in two places

- **Given** a `book` note in `resources/books/` and another in `Work/resources/`, and a note whose only `type` is in `---` front matter
- **When** the reader opens the Books tab
- **Then** it lists the two `book` notes and not the front-matter one

### Requirement: A deeper ignored folder is in no tab

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.BrainConventionsTests.A_deeper_ignored_folder_is_a_path_not_an_area_folder, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookMenuBrainTests.A_lens_folder_lists_inside_the_areas_it_names_and_an_ignored_path_nowhere]
```

The system SHALL list no note under a folder path `CONVENTIONS.md` lists under `## Ignore`, such as `archive/processed`, in any tab until Show hidden is on.

#### Scenario: Processed originals

- **Given** `archive/processed` listed under `## Ignore`, and notes in `archive/` and `archive/processed/`
- **When** the reader opens the Archive tab
- **Then** it lists the note in `archive/` and not those in `archive/processed/`


## Journal

```meta
type: requirements
related: [.devbook/domain/brain/features.md#journal, .devbook/domain/brain/domain.md#journal-day, .devbook/arc42/adr/0076-the-brain-gains-a-life-lens-collections-a-journal-and-books.md]
```

> The journal on the desktop (local ADR 0076 §7). The phone's journal note kind
> reaches a day through the same appender once it lands.

### Requirement: The Journal tab opens on today with its days

```meta
type: requirement
related: [.devbook/domain/brain/features.md#journal]
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainJournalTests.The_journal_tab_opens_on_today_with_its_days_list_instead_of_the_tree, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainJournalTests.The_days_list_newest_first_with_their_entry_counts]
```

The system SHALL show, on the Brain's Journal tab, today's day and its file `journal/YYYY/MM/YYYY-MM-DD.md`, and in place of the chapter tree a list of every day with a file, newest first, each with its entry count, today first even before its first entry.

#### Scenario: A morning with an older day

- **Given** a journal with a file for 27 November holding two entries, and none yet for today, 30 November
- **When** the reader opens the Journal tab
- **Then** it shows Monday 30 November and `journal/2026/11/2026-11-30.md`
- **And** the days list reads today with 0, then Friday 27 with 2

### Requirement: An open Journal turns the day at midnight

```meta
type: requirement
related: [.devbook/domain/brain/features.md#journal]
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainJournalTests.An_open_journal_on_today_turns_the_day_at_midnight, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainJournalTests.A_past_day_picked_by_hand_stays_past_midnight_and_the_list_names_the_new_today]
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
tests: [unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainInboxTests.Journal_retried_after_a_failed_stamp_adds_the_entry_once, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainInboxTests.Journal_starts_todays_day_appends_the_note_and_moves_the_original]
```

The system SHALL, when the clarify queue's Journal outcome is retried after its entry was appended and setting the note aside failed, find the entry in today's file and set the note aside without appending it again. A retry on a later day finds no entry in that day's file and appends one there.

#### Scenario: The stamp failed, then the retry

- **Given** the Journal outcome appended *Gutter* to today's file and could not write the stamped note into `archive/processed/`
- **When** the reader presses Journal again on the note still in the inbox
- **Then** today's file holds the *Gutter* entry once, and the note is stamped and moved

### Requirement: An entry is a timed line, tagged with the lens

```meta
type: requirement
related: [.devbook/domain/brain/features.md#journal, .devbook/domain/brain/features.md#life-lens]
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainJournalTests.Enter_appends_a_timed_line_tagged_with_the_lens_and_the_task_toggle_makes_it_a_task, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainJournalTests.A_line_is_written_with_its_time_task_mark_and_lens_tag_on_one_line, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainJournalTests.The_first_entry_creates_the_day_from_the_brain_s_own_template, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainJournalTests.Without_a_template_of_its_own_the_shipped_one_is_used_and_later_entries_append, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainJournalTests.A_line_parses_into_its_time_words_life_task_and_source]
```

The system SHALL append, on Enter in the entry box, `- HH:MM <text>` to today's file, ending `#work` or `#personal` while the lens shows that life, with `[ ]` after the time while **→ task** is on, and SHALL create the day's file from the Brain's `_templates/journal.md`, else the shipped template, on its first entry.

#### Scenario: A task under the Work lens

- **Given** the lens on *Work* and no file for today
- **When** the reader types *Ask Amsterdam*, turns on **→ task** and presses Enter at 09:12
- **Then** today's file is created from the template and ends `- 09:12 [ ] Ask Amsterdam #work`
- **And** the entry shows 09:12, its words, *desktop*, *Work* and *→ task*

### Requirement: A phone photo lands beside the day's file, linked once

```meta
type: requirement
related: [.devbook/domain/brain/features.md#journal, .devbook/domain/inbox/features.md#journal-on-the-phone]
tests: [unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainJournalPhoneLinesTests.A_photo_sent_with_a_line_is_copied_beside_the_day_and_ends_its_line, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainJournalPhoneLinesTests.A_photo_reaches_the_day_once_however_often_the_note_is_handed_over, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainJournalPhoneLinesTests.A_different_photo_in_the_same_minute_gets_its_own_name, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainJournalPhoneLinesTests.A_file_that_is_no_photo_or_not_here_leaves_the_line_words_only, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainJournalTests.A_photo_link_ends_the_line_and_is_read_off_before_the_tags, unit:dotnet:Backlog.Modules.Inbox.UnitTests.JournalNoteTests.A_photo_is_fetched_before_the_journal_is_handed_over_and_goes_with_it, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainJournalTests.A_phone_line_with_a_photo_reads_phone_photo_and_shows_its_words_only]
```

The system SHALL, when it appends a phone line whose journal item holds a photo attached under that line's time, copy the photo into the month's `journal/YYYY/MM/att/` folder as `YYYY-MM-DD-HHmm.<ext>`, `-2`, `-3` for another photo of that minute, and end the line with `![](att/<name>)` after its tags. It SHALL link a photo once a day however often the item is pulled, and SHALL NOT rewrite a line already appended. The entry SHALL read *phone, photo*.

#### Scenario: A lunch walk with a photo

- **Given** today's journal item holds `- 12:30 Lunch walk #work` and a photo attached as `12-30 IMG_0042.jpg`
- **When** the desktop pulls the item, and then pulls it again
- **Then** `journal/2026/11/att/2026-11-30-1230.jpg` holds the photo
- **And** the day's file holds one line `- 12:30 Lunch walk #work #phone ![](att/2026-11-30-1230.jpg)`
- **And** the entry shows 12:30, *Lunch walk* and *phone, photo*

### Requirement: Ctrl+J jots from anywhere

```meta
type: requirement
related: [.devbook/domain/brain/features.md#journal]
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainJournalTests.Ctrl_j_opens_a_box_that_appends_to_today_without_leaving_the_screen]
```

The system SHALL open, on Ctrl+J anywhere in the app, a box whose entry is appended to today's journal file as the entry box appends it, and SHALL close the box and leave the screen behind it as it was.

#### Scenario: Ctrl+J opens a box that appends to today without leaving the screen

- **Given** the reader is in the Inbox
- **When** they press Ctrl+J, type *Cat flap stuck*, turn on **→ task** and press Enter
- **Then** today's file ends `- 09:12 [ ] Cat flap stuck` and the Inbox is still on screen

### Requirement: A task line is sent to the Inbox once

```meta
type: requirement
related: [.devbook/domain/brain/features.md#journal, .devbook/arc42/adr/0054-clarify-outcomes-follow-gtd-and-each-item-has-one-home.md]
tests: [unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainJournalTests.A_task_line_is_sent_once_and_only_its_mark_changes, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainJournalTests.A_capture_that_fails_leaves_its_line_open_and_later_days_wait, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainJournalTests.A_day_after_the_one_asked_for_is_not_sent, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainJournalTests.The_end_of_day_sends_once_after_the_set_time, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainJournalTests.The_send_time_is_18_00_until_set_and_kept_per_device, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainJournalTests.Send_to_inbox_now_sends_the_task_lines_and_marks_them_sent]
```

The system SHALL, at the time **Send journal tasks to Inbox at** holds on the device, 18:00 by default, and on **Send to Inbox now**, make one Inbox capture of each `[ ]` line of today and earlier days, whose notes name the day's file and the line, and SHALL then mark that line `[>]` and change nothing else in the file. A line whose capture failed SHALL stay `[ ]`.

#### Scenario: Two tasks at the end of the day

- **Given** today's file holds a plain line, two `[ ]` lines and one `[>]` line
- **When** the reader presses **Send to Inbox now**, and presses it again
- **Then** the Inbox gains two captures, each naming `journal/2026/11/2026-11-30.md` and its line
- **And** the two lines read `[>]`, every other byte of the file is as it was, and the second press sends nothing

## Books shelf

```meta
type: requirements
related: [.devbook/domain/brain/features.md#books, .devbook/domain/brain/domain.md#book, .devbook/arc42/adr/0076-the-brain-gains-a-life-lens-collections-a-journal-and-books.md]
```

### Requirement: The Books tab is the shelf

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.BrainBookShelfPaneTests.The_books_tab_opens_on_up_next_and_read_is_the_table_in_series_order, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainBookShelfTests.The_shelf_lists_every_book_note_in_shelf_order_and_nothing_else, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.BrainBooksTests.The_shelf_sorts_by_series_then_index_with_standalone_books_last, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.BrainBooksTests.A_book_is_its_heading_its_five_fields_and_its_body]
```

The system SHALL show the Books tab as a shelf with no chapter tree: Up next, Read and Wishlist with their counts, Up next selected when the tab opens, and on Read and Wishlist a table of title with the note's first line, series and index, author and, on Read, the rating as stars, sorted by series then `series-index` with standalone books last.

#### Scenario: A shelf of read books

- **Given** five read books, two of them in one series, and one standalone book on the wishlist
- **When** the reader opens the Books tab
- **Then** Up next is selected and shows 1, Read 5 and Wishlist 1
- **And** on Read, the table lists the series books by index, the standalone book last

### Requirement: New in your series holds the books past the last one read

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.BrainBooksTests.New_in_your_series_holds_the_numbered_books_past_the_last_one_read, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.BrainBooksTests.A_decimal_index_counts_as_a_number, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.BrainBooksTests.One_book_read_says_its_one_index, unit:dotnet:Backlog.Desktop.UI.UnitTests.BrainBookShelfPaneTests.Up_next_holds_the_new_book_the_gap_and_what_is_not_started_once_each, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.BrainBooksTests.An_index_that_is_not_plain_digits_is_not_a_number, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.BrainBooksTests.A_series_is_one_series_whatever_its_case_or_spacing]
```

The system SHALL list under Up next's New in your series each wishlist book whose numeric `series-index` is past the highest numeric `series-index` read in its series, saying *You read #a–b · last YYYY-MM* with the lowest and highest index read and the latest month read in that series, and SHALL NOT list a book whose index is not a number.

#### Scenario: Book 4 is out

- **Given** books 1 to 3 of a series read, the last in 2026-09, and books 4 and *4.5 novella* on the wishlist
- **When** the reader opens Up next
- **Then** New in your series lists book 4 with *You read #1–3 · last 2026-09*
- **And** it does not list *4.5 novella*

### Requirement: Continue a series shows a book once

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.BrainBooksTests.Continue_a_series_shows_the_gap_and_never_a_book_new_already_shows, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.BrainBooksTests.A_series_read_only_under_words_continues_with_its_first_wishlist_book, unit:dotnet:Backlog.Desktop.UI.UnitTests.BrainBookShelfPaneTests.Up_next_holds_the_new_book_the_gap_and_what_is_not_started_once_each]
```

The system SHALL list under Up next's Continue a series, for each series with a read book, its lowest-indexed wishlist book that New in your series does not already show, and SHALL show a book in one Up next section at most.

#### Scenario: A gap in a series

- **Given** books 1, 2 and 5 of a series read, and books 3, 4 and 6 on the wishlist
- **When** the reader opens Up next
- **Then** New in your series lists book 6
- **And** Continue a series lists book 3 alone, and book 6 is not listed there again

### Requirement: Not started yet holds what no read book leads to

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.BrainBooksTests.Not_started_yet_holds_unread_series_and_standalone_wishlist_books, unit:dotnet:Backlog.Desktop.UI.UnitTests.BrainBookShelfPaneTests.The_not_started_chips_pick_series_standalone_and_authors_i_read, unit:dotnet:Backlog.Desktop.UI.UnitTests.BrainBookShelfPaneTests.A_not_started_chip_with_nothing_under_it_keeps_the_chips_and_lets_go_on_another_list]
```

The system SHALL list under Up next's Not started yet, as a grid of covers, the wishlist books in a series with nothing read and the standalone wishlist books, with the chips All, Series, Standalone and By authors I read, which keeps the books by an author with at least one read book.

#### Scenario: By authors I read

- **Given** a wishlist book in an unread series by an author with a read book, a standalone wishlist book by an author with none, and a wishlist book in a series with a read book
- **When** the reader opens Up next and picks By authors I read
- **Then** Not started yet shows the first book alone
- **And** under All it shows the first two, never the third

### Requirement: Up next is worked out from status and series alone

```meta
type: requirement
related: [.devbook/domain/brain/features.md#life-lens, .devbook/domain/brain/features.md#books]
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.BrainBookShelfPaneTests.The_lens_and_the_search_narrow_every_up_next_section_and_its_count, unit:dotnet:Backlog.Desktop.UI.UnitTests.BrainBookShelfPaneTests.The_tab_counts_follow_the_lens_and_the_search_and_never_a_chip, unit:dotnet:Backlog.Desktop.UI.UnitTests.BrainBookShelfPaneTests.A_not_started_chip_stays_under_a_lens_that_leaves_the_section_a_book, unit:dotnet:Backlog.Desktop.UI.UnitTests.BrainBookShelfPaneTests.A_not_started_chip_lets_go_when_the_lens_leaves_the_section_no_book, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.BrainBooksTests.Continue_a_series_shows_the_gap_and_never_a_book_new_already_shows]
```

The system SHALL work out Up next's sections from `status`, `series` and `series-index` alone, and SHALL narrow every section and its count, and Up next's count, by the life lens and the search.

#### Scenario: A search on Up next

- **Given** New in your series holds a book by Le Guin and one by Banks, and Not started yet one by Banks
- **When** the reader searches *Banks*
- **Then** each section lists only its Banks book, and Up next shows 2

### Requirement: Read and Wishlist show covers or a table

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.BrainBookShelfPaneTests.Read_shows_covers_in_the_table_order_and_toggles_to_the_table]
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
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.BrainBookShelfPaneTests.A_book_without_a_cover_it_can_show_draws_a_jacket_coloured_by_its_title, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.BrainBooksTests.A_cover_is_an_http_url_or_a_path_relative_to_the_note, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.BrainBooksTests.A_book_without_a_cover_field_or_with_an_empty_one_has_none, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.BrainBooksTests.A_title_always_gets_the_same_cover_tone, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainBookShelfTests.A_cover_beside_the_note_is_read_as_a_data_uri, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainBookShelfTests.An_http_cover_is_handed_on_unchanged, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainBookShelfTests.A_cover_outside_the_brain_missing_too_large_or_not_an_image_is_refused, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainBookShelfTests.A_cover_behind_a_link_is_not_followed, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainBookShelfTests.A_cover_path_the_file_system_cannot_take_is_refused_not_thrown, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainBookShelfTests.A_cover_is_read_again_only_when_its_file_changed, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.BrainBooksTests.A_cover_with_a_control_character_is_none]
```

The system SHALL draw a book's `cover` when it is an image path relative to the note that stays inside the Brain, or an http(s) URL, that can be shown, and otherwise a placeholder of its title and author on a colour derived from the title alone, the same title always giving the same colour.

#### Scenario: Two placeholders of one title

- **Given** a book with no `cover`, a second book of the same title with `cover: ../../../outside.jpg` leaving the Brain, and a third whose `cover` file is missing
- **When** the reader opens Wishlist in Covers
- **Then** each draws its title and author as a placeholder
- **And** the two books of the same title share one colour

### Requirement: The selected book shows its cover and series progress

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.BrainBookShelfPaneTests.The_selected_book_shows_its_cover_and_series_progress, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.BrainBooksTests.Series_progress_counts_every_book_note_in_the_series]
```

The system SHALL show, beside the list, the selected book's cover or its placeholder and, for a book in a series, *read N of M*, where N counts the read books and M every book note of that series.

#### Scenario: Halfway through a series

- **Given** a series with two read books and two on the wishlist
- **When** the reader selects one of its wishlist books
- **Then** the side shows its cover and *read 2 of 4*

### Requirement: Mark as read on Up next stays on Up next

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.BrainBookShelfPaneTests.Mark_as_read_on_up_next_stays_on_up_next_and_the_book_leaves_it]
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
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.BrainBookShelfPaneTests.The_lens_narrows_the_lists_their_counts_and_the_chips_and_follows_the_lens, unit:dotnet:Backlog.Desktop.UI.UnitTests.BrainBookShelfPaneTests.The_lens_and_the_search_narrow_every_up_next_section_and_its_count]
```

The system SHALL, while *Work* or *Personal* is chosen, count and list on the shelf, in every list and Up next section, only the books of that [life](domain.md#life), offer Author and Series chips from those books alone, let go of a chip the lens leaves no book under, and follow the lens when it moves.

#### Scenario: Work

- **Given** a read and a wishlist book under `resources/books/work/` and two read books under `resources/books/personal/`
- **When** the reader picks *Work*
- **Then** Read shows 1 and Wishlist 1, and the Author chips name only the work books' authors

### Requirement: Author narrows the series chips

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.BrainBookShelfPaneTests.An_author_narrows_the_series_chips_and_standalone_and_search_filter]
```

The system SHALL filter the shelf by a search over title, author and series, by an Author chip and by a Series chip or Standalone, and SHALL narrow the Series chips to the picked author's series.

#### Scenario: An author narrows the series chips, and Standalone and search filter

- **Given** books by two authors, each with their own series
- **When** the reader picks one author
- **Then** the Series chips list only that author's series, then Standalone

### Requirement: Shelf changes land in the book's own file

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.BrainBookShelfPaneTests.A_star_writes_the_rating_into_the_book, unit:dotnet:Backlog.Desktop.UI.UnitTests.BrainBookShelfPaneTests.A_wishlist_book_has_no_stars_and_mark_as_read_moves_it_to_read, unit:dotnet:Backlog.Desktop.UI.UnitTests.BrainBookShelfPaneTests.The_note_is_saved_into_the_body_when_the_field_is_left, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainBookShelfTests.A_rating_and_a_note_are_written_into_the_book_and_nowhere_else, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainBookShelfTests.Mark_as_read_sets_the_status_and_this_month, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainBookShelfTests.A_wishlist_book_takes_no_rating_and_a_path_outside_the_brain_is_refused, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.BrainBooksTests.A_rating_changes_its_one_line_and_only_on_a_read_book, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.BrainBooksTests.Mark_as_read_sets_the_status_and_the_month_keeping_the_line_endings, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.BrainBooksTests.Reading_a_book_again_adds_the_month_to_a_list, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.BrainBooksTests.The_note_is_the_body_and_the_block_above_it_is_kept, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.BrainBooksTests.A_block_the_app_cannot_read_whole_is_not_written]
```

The system SHALL write a rating, given only on a read book, a note and Mark as read into the selected book's `meta` block or body and nowhere else, leaving every other line as it was, and Mark as read SHALL set `status: read` and add the current month to `read`.

#### Scenario: Mark as read

- **Given** a wishlist book with no `read` field
- **When** the reader selects it on Wishlist and presses Mark as read
- **Then** its file says `status: read` and `read:` the current month
- **And** it moves to Read, where it takes a rating

### Requirement: Add book writes from the template

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.BrainBookShelfPaneTests.Add_book_writes_a_new_note_under_resources_books, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainBookShelfTests.Add_book_writes_a_new_note_from_the_template_and_never_overwrites, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainBookShelfTests.Add_book_without_a_template_uses_the_shipped_fields, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.BrainBooksTests.A_new_book_comes_from_the_template_with_its_fields_set_and_no_guidance, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.BrainBooksTests.An_empty_cover_line_the_template_carries_is_kept]
```

The system SHALL write Add book's title, author, series, index and Read or Wishlist as a new note `resources/books/<slug>.md` from the Brain's `_templates/book.md`, keeping an empty `cover:` the template carries, or the shipped fields without one, and SHALL never overwrite a file.

#### Scenario: A slug already taken

- **Given** `resources/books/dune.md` exists
- **When** the reader adds a book titled Dune
- **Then** it is written to `resources/books/dune-2.md` and `dune.md` is unchanged

## Meetings view

```meta
type: requirements
related: [.devbook/domain/brain/features.md#meetings, .devbook/domain/brain/domain.md#meeting-note, .devbook/arc42/adr/0076-the-brain-gains-a-life-lens-collections-a-journal-and-books.md]
```

### Requirement: The Meetings tab opens on To process

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.BrainMeetingsPaneTests.The_meetings_tab_opens_on_to_process_with_the_inbox_notes_and_no_chapter_tree, unit:dotnet:Backlog.Desktop.UI.UnitTests.BrainMeetingsPaneTests.A_processed_original_shows_under_processed_only_with_show_hidden, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainMeetingStoreTests.Meetings_in_the_inbox_are_to_process_and_one_filed_elsewhere_is_processed, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainMeetingStoreTests.A_processed_original_under_an_ignored_folder_is_marked_hidden]
```

The system SHALL show the Meetings tab with no chapter tree, its To process, Processed and All chips each with a count, To process selected when it opens, To process holding the meeting notes in the inbox area and its subfolders and Processed those filed anywhere else.

#### Scenario: Two waiting, one filed

- **Given** meeting notes `_inbox/amsterdam/meeting 2026-12-01.md` and `_inbox/meeting 2026-12-03.md`, and one filed in `Work/projects/`
- **When** the reader opens the Meetings tab
- **Then** To process is selected and shows 2, Processed 1 and All 3
- **And** the list holds the two inbox notes, each with the state pill *To process*

#### Scenario: A processed original stays hidden

- **Given** a meeting filed into `areas/` whose original sits in `archive/processed/`, listed under `## Ignore`
- **When** the reader opens Processed, then turns Show hidden on
- **Then** Processed shows 1, then 2

### Requirement: A customer narrows the meetings

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.BrainMeetingsPaneTests.A_customer_is_one_whatever_its_case_or_spacing_and_narrows_the_list, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainMeetingsTests.A_customer_is_one_whatever_its_case_or_spacing]
```

The system SHALL list All customers, then each `customer` value, one whatever its case or spacing, with its count under the chip picked, then *No customer* for the notes without one, and SHALL narrow the list to the customer picked.

#### Scenario: Picking a customer

- **Given** under To process two meetings with `customer: Amsterdam`, one with `customer: amsterdam ` and one with no customer
- **When** the reader picks Amsterdam
- **Then** the Customer list read All customers 4, Amsterdam 3 and *No customer* 1
- **And** the list holds the three Amsterdam meetings alone

### Requirement: The strip counts the last 12 weeks

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.BrainMeetingsPaneTests.The_strip_counts_this_weeks_meetings_whatever_the_chip_and_marks_the_current_week, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainMeetingsTests.The_strip_is_twelve_weeks_from_monday_ending_with_the_current_week]
```

The system SHALL show one bar for each of the last 12 weeks, Monday to Sunday, ending with the current week, which is marked, each as tall as the number of meetings of the customer picked that fall in it against the busiest week, whatever the chip, and labelled *Meetings per week over the last 12 weeks* followed by each week's count for a screen reader.

#### Scenario: A busy week

- **Given** three meetings dated in the current week, one of them processed, and one dated 13 weeks ago
- **When** the reader opens the Meetings tab on To process
- **Then** the strip's last bar is marked as the current week and counts 3
- **And** no bar counts the meeting of 13 weeks ago

### Requirement: The list is grouped by month, newest first

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.BrainMeetingsPaneTests.The_list_is_grouped_by_month_newest_first_and_a_row_reads_day_title_customer_and_attendees, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainMeetingsTests.The_list_groups_by_month_newest_first_with_no_date_last, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainMeetingsTests.A_note_that_is_no_meeting_or_has_no_readable_date_reads_as_such]
```

The system SHALL group the list by the month of each note's `date`, newest first, with a note lacking a readable `date` last under *No date*, and SHALL show on each row the day and weekday, the title as the clarify queue titles a row, the customer, the number of attendees, an actions pill and the state pill, and *No meetings match* when no row is left.

#### Scenario: Two months

- **Given** a meeting `# Kick-off` dated 2026-12-01 for Amsterdam with three `attendees`, and one dated 2026-11-20
- **When** the reader opens All
- **Then** December comes before November
- **And** the first row reads 1, Tue, Kick-off, Amsterdam · 3

### Requirement: The actions pill prefers filed tasks

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.BrainMeetingsPaneTests.The_selected_meeting_shows_open_lines_until_tasks_replace_them_and_the_pill_follows, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainMeetingsTests.Filed_tasks_replace_the_open_lines_in_the_pill_and_the_action_lines]
```

The system SHALL show on a row *N filed* when the note's `tasks` lists N tasks, else *N open* when it holds N action lines as the clarify queue finds them, else no actions pill.

#### Scenario: Before and after Create n tasks

- **Given** a meeting to process with two open `- [ ]` items and an empty `tasks`
- **When** the reader makes both into tasks in the clarify queue and returns to Meetings
- **Then** the row read *2 open* before and reads *2 filed* after

### Requirement: The selected meeting shows its attendees and action lines

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.BrainMeetingsPaneTests.The_selected_meeting_shows_open_lines_until_tasks_replace_them_and_the_pill_follows, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainMeetingsTests.A_meeting_note_reads_its_fields_its_open_lines_and_its_ticked_items, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainMeetingsTests.Initials_are_the_first_and_last_word]
```

The system SHALL show, beside the list, the selected meeting's title, long date and customer, each of its `attendees` by initials and name, and under **Action lines · N** each task its `tasks` lists tagged *task* when it lists any, else its action lines tagged *open*, then each ticked item tagged *done*, N counting the rows shown, and its file path.

#### Scenario: Open lines before any task

- **Given** a meeting with `attendees: [Anna de Vries, Bo Li]`, two open `- [ ]` items, one `- [x]` item and an empty `tasks`
- **When** the reader selects it
- **Then** the side shows AV Anna de Vries and BL Bo Li
- **And** **Action lines · 3** lists two lines tagged *open* and one *done*

#### Scenario: Tasks replace the open lines

- **Given** the same meeting once both open items were made into tasks, so `tasks` lists two
- **When** the reader selects it
- **Then** **Action lines · 3** lists two rows tagged *task* and one *done*, and no row tagged *open*

### Requirement: Process meeting opens the clarify queue and writes nothing

```meta
type: requirement
related: [.devbook/domain/brain/features.md#clarify-queue]
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.BrainMeetingsPaneTests.Process_meeting_opens_the_note_in_the_clarify_queue_and_changes_no_file, unit:dotnet:Backlog.Desktop.UI.UnitTests.BrainMeetingsPaneTests.A_processed_meeting_offers_no_process_meeting, unit:dotnet:Backlog.Desktop.UI.UnitTests.BrainMeetingsPaneTests.Process_meeting_again_re_picks_the_note_after_the_reader_picked_another_in_the_queue]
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
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.BrainMeetingsPaneTests.The_life_lens_narrows_the_chips_the_customers_and_the_strip]
```

The system SHALL, while *Work* or *Personal* is chosen, list and count in every chip, the Customer list and the strip only the meetings of that [life](domain.md#life).

#### Scenario: Personal

- **Given** two work meetings and one `life: personal` meeting, all to process
- **When** the reader picks *Personal*
- **Then** To process shows 1, and the Customer list and the strip count that meeting alone

### Requirement: New meeting writes into the inbox area from the template

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.BrainMeetingsPaneTests.New_meeting_writes_the_next_free_name_from_the_template_and_lists_it_under_to_process, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainMeetingStoreTests.New_meeting_takes_the_next_free_name_beside_the_one_that_day_and_overwrites_nothing, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainMeetingStoreTests.New_meeting_writes_from_the_brains_own_template_and_into_the_inbox_without_a_customer, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainMeetingsTests.New_meeting_fills_the_template_and_falls_back_to_the_shipped_one]
```

The system SHALL write New meeting's title, date, customer and life as a new note `meeting YYYY-MM-DD.md` in a subfolder of the inbox area named after the customer's slug, or in the inbox area itself without a customer, from the Brain's `_templates/meeting-note.md`, else the shipped template, SHALL take the next free name `meeting YYYY-MM-DD-2.md` when the name is taken, and SHALL never overwrite a file.

#### Scenario: A second meeting the same day

- **Given** `_inbox/amsterdam/meeting 2026-12-08.md` exists
- **When** the reader adds a meeting *Follow-up* for Amsterdam dated today, 8 December 2026
- **Then** it is written to `_inbox/amsterdam/meeting 2026-12-08-2.md`, headed `# Follow-up` with `customer: Amsterdam`
- **And** the first file is unchanged, and the new meeting lists under To process

## People view

```meta
type: requirements
related: [.devbook/domain/brain/features.md#people, .devbook/domain/brain/domain.md#person-note, .devbook/arc42/adr/0076-the-brain-gains-a-life-lens-collections-a-journal-and-books.md]
```

### Requirement: The People tab opens on the first card

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.BrainPeoplePaneTests.The_people_tab_opens_on_the_first_card_with_a_card_for_each_person_note_alone, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainPeopleStoreTests.Only_person_notes_are_people_wherever_they_are_filed]
```

The system SHALL show the People tab with no chapter tree, headed **People** with **Add person**, a card for each note of `type: person` and for no other name, and the first card selected when it opens.

#### Scenario: Only person notes make cards

- **Given** person notes for Anna de Vries in `people/` and Bo Li in `Work/projects/`, and a meeting note whose `attendees` also name Carl Smit
- **When** the reader opens the People tab
- **Then** it shows two cards, Anna de Vries and Bo Li, and none for Carl Smit
- **And** the first card is selected

### Requirement: The search matches name, organisation or role

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.BrainPeoplePaneTests.The_search_matches_name_organisation_or_role_and_says_when_nobody_does, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainPeopleTests.The_search_matches_name_organisation_or_role_whatever_its_case]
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
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.BrainPeoplePaneTests.The_cards_are_grouped_by_organisation_alphabetically_with_no_organisation_last, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainPeopleTests.The_groups_are_one_organisation_whatever_its_case_or_spacing_in_alphabetical_order_with_none_last]
```

The system SHALL group the cards by `organisation`, one organisation whatever its case or spacing, the groups in alphabetical order each with its count and *No organisation* last, and the cards within a group by name.

#### Scenario: Two organisations and none

- **Given** Bo Li and Anna de Vries with `organisation: Gemeente Amsterdam`, Carl Smit with `organisation: ACME`, and Dirk Jansen with no organisation
- **When** the reader opens the People tab
- **Then** the groups read ACME 1, Gemeente Amsterdam 2 and *No organisation* 1, in that order
- **And** Gemeente Amsterdam lists Anna de Vries before Bo Li

### Requirement: A card shows the person and when they were last met

```meta
type: requirement
related: [.devbook/domain/brain/domain.md#life]
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.BrainPeoplePaneTests.A_card_shows_initials_role_life_and_when_the_person_was_last_met, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainPeopleTests.A_person_note_reads_its_name_role_organisation_and_life, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainPeopleTests.Met_lists_the_meetings_naming_the_person_whatever_the_spelling_newest_first_and_undated_last]
```

The system SHALL show on each card the person's initials, their name as the clarify queue titles a row, their `role`, a *Work* or *Personal* pill from their life or none without one, and *met d MMM* from the newest meeting note whose `attendees` name them, or nothing when none does.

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
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.BrainPeoplePaneTests.Met_lists_the_meetings_naming_the_person_whatever_the_spelling_newest_first_and_opens_one, unit:dotnet:Backlog.Desktop.UI.UnitTests.BrainPeoplePaneTests.A_met_row_opens_on_the_tab_that_lists_the_note_else_outside_every_tab, unit:dotnet:Backlog.Desktop.UI.UnitTests.BrainNoteTabsTests.A_note_opens_on_the_tab_that_lists_its_path_most_closely, unit:dotnet:Backlog.Desktop.UI.UnitTests.BrainNoteTabsTests.A_note_only_a_tab_drawn_whole_lists_or_none_does_has_no_tab, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainPeopleTests.Met_lists_the_meetings_naming_the_person_whatever_the_spelling_newest_first_and_undated_last]
```

The system SHALL list under **Met · N**, for the selected person, every meeting note whose `attendees` hold the person's name whatever its case or spacing, newest first by `date` with a note lacking a readable `date` last, each by its title and long date and opening that meeting note in the pane.

#### Scenario: A name spelled differently

- **Given** Anna de Vries, and meetings dated 2026-12-03 with `attendees: [anna  de vries]` and 2026-11-20 with `attendees: [Anna de Vries]`
- **When** the reader selects her card
- **Then** **Met · 2** lists the meeting of 3 December 2026 before that of 20 November 2026

#### Scenario: Opening a meeting

- **Given** Anna de Vries selected, with a meeting *Kick-off* under Met
- **When** the reader picks *Kick-off*
- **Then** the pane opens that meeting note

### Requirement: Mentioned in lists the notes that link to the person

```meta
type: requirement
related: [.devbook/domain/brain/features.md#atlas-edges]
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.BrainPeoplePaneTests.Mentioned_in_lists_the_notes_linking_to_the_person_then_the_path, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainPeopleStoreTests.Mentioned_in_is_every_other_note_linking_to_the_person_in_the_database, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainPeopleStoreTests.Without_a_database_nobody_is_mentioned, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainPeopleTests.Mentioned_in_lists_each_other_note_once_by_title]
```

The system SHALL list under **Mentioned in · N**, for the selected person, the Brain notes that link to the person note, read from the Brain's database as the atlas reads links, each opening that note in the pane, and then show the person note's file path.

#### Scenario: A project note names her

- **Given** `projects/portal.md` links to `people/anna-de-vries.md`, and no other note does
- **When** the reader selects Anna de Vries
- **Then** **Mentioned in · 1** lists the portal note, followed by the path `people/anna-de-vries.md`

### Requirement: The life lens narrows the people

```meta
type: requirement
related: [.devbook/domain/brain/features.md#life-lens]
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.BrainPeoplePaneTests.The_life_lens_narrows_the_cards_their_counts_and_met]
```

The system SHALL, while *Work* or *Personal* is chosen, show and count only the people of that [life](domain.md#life), and take each card's *met* date, Met and Mentioned in from the notes of that life alone.

#### Scenario: Personal

- **Given** Anna de Vries with `life: work`, Eva Bakker with `life: personal`, and Eva named in one work and one personal meeting
- **When** the reader picks *Personal*
- **Then** only Eva's card shows, under a group counting 1
- **And** her **Met · 1** lists the personal meeting alone

### Requirement: Add person writes into the people area from the template

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.BrainPeoplePaneTests.Add_person_writes_the_next_free_name_into_the_people_area_and_selects_it, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainPeopleStoreTests.Add_person_takes_the_next_free_name_in_the_people_area_and_overwrites_nothing, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainPeopleStoreTests.Without_a_people_area_add_person_writes_into_the_inbox, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainPeopleStoreTests.Add_person_writes_from_the_brains_own_template, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainPeopleTests.Add_person_fills_the_template_and_falls_back_to_the_shipped_fields, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainPeopleTests.The_people_area_is_the_one_named_people_or_a_people_folder_else_the_inbox]
```

The system SHALL write Add person's name, role, organisation and life as a new note `<slug>.md`, headed by the name, into the people area, or into the inbox area when the Brain has none, from the Brain's `_templates/person.md`, else the shipped fields `type: person`, `role`, `organisation` and `life`, SHALL take the next free name `<slug>-2.md` when the name is taken, and SHALL never overwrite a file.

#### Scenario: A name already taken

- **Given** the PARA set, and `people/anna-de-vries.md` exists
- **When** the reader adds Anna de Vries, Architect, Gemeente Amsterdam, under All
- **Then** it is written to `people/anna-de-vries-2.md`, headed `# Anna de Vries` with `life: work`
- **And** the first file is unchanged

#### Scenario: No people area

- **Given** `CONVENTIONS.md` declares the areas Inbox (`_inbox`) and Projects (`projects`) alone, and no `_templates/person.md`
- **When** the reader adds Bo Li under *Personal*
- **Then** it is written to `_inbox/bo-li.md` with `type: person` and `life: personal`

### Requirement: A hidden person or meeting stays out until Show hidden

```meta
type: requirement
related: [.devbook/domain/brain/features.md#collections]
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.BrainPeoplePaneTests.A_hidden_meeting_counts_under_met_only_with_show_hidden, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainPeopleStoreTests.A_person_under_an_ignored_folder_is_marked_hidden, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainPeopleStoreTests.A_hidden_person_or_meeting_outside_the_people_area_is_found_without_the_database, unit:dotnet:Backlog.Desktop.UI.UnitTests.BrainPeoplePaneTests.A_hidden_person_outside_the_people_area_comes_back_with_show_hidden]
```

The system SHALL leave a person note or a meeting note under a folder path `CONVENTIONS.md` lists under `## Ignore` out of the cards, the *met* dates and Met until Show hidden is on.

#### Scenario: A processed original

- **Given** `archive/processed` listed under `## Ignore`, a meeting naming Anna de Vries filed in `areas/`, and its original in `archive/processed/`
- **When** the reader selects Anna de Vries, then turns Show hidden on
- **Then** **Met** shows 1, then 2

### Requirement: Mentioned in leaves hidden notes out

```meta
type: requirement
related: [.devbook/domain/brain/features.md#people]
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
related: [.devbook/domain/brain/features.md#events, .devbook/domain/brain/domain.md#conference-note, .devbook/domain/brain/domain.md#conference-session, .devbook/arc42/adr/0076-the-brain-gains-a-life-lens-collections-a-journal-and-books.md]
```

### Requirement: The Events tab opens on the newest event

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.BrainEventsPaneTests.The_events_tab_opens_on_the_newest_event_listing_each_by_title_and_date_range, unit:dotnet:Backlog.Desktop.UI.UnitTests.BrainEventsPaneTests.A_brain_with_no_conference_or_session_says_no_events_yet, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainEventsTests.Events_list_newest_first_by_title_and_date_range_with_no_event_last, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainEventsTests.A_date_range_spells_out_one_day_a_month_months_and_years]
```

The system SHALL show the Events tab with no chapter tree and an Event picker listing each event as its title · date range, newest first, the newest selected when the tab opens, and *No events yet* when the Brain holds no conference note or session.

#### Scenario: Two conferences

- **Given** a conference note `# Techorama 2026` with `event: techorama-2026`, `start: 2026-10-26` and `end: 2026-10-28`, and one `# NDC Oslo 2026` from 2026-06-08 to 2026-06-12
- **When** the reader opens the Events tab
- **Then** the picker lists *Techorama 2026 · 26–28 Oct 2026* before *NDC Oslo 2026 · 8–12 Jun 2026*
- **And** Techorama 2026 is selected

#### Scenario: No conference yet

- **Given** a Brain with no `conference` or `conference-session` note
- **When** the reader opens the Events tab
- **Then** the view says *No events yet*

### Requirement: A session joins the event its slug names

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.BrainEventsPaneTests.A_session_joins_the_event_its_slug_names_and_a_slug_with_no_conference_note_is_an_event_of_its_own, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainEventsTests.A_conference_note_reads_its_slug_dates_and_location_else_its_file_name, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainEventsTests.Events_list_newest_first_by_title_and_date_range_with_no_event_last, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainEventsStoreTests.Sessions_and_conference_notes_are_read_wherever_they_are_filed, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainEventsStoreTests.A_conference_note_beside_its_sessions_is_found_without_the_database, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainEventsStoreTests.Without_the_database_only_the_session_folder_and_its_parent_are_read_for_conference_notes]
```

The system SHALL place each conference session under the event whose conference note carries the slug its `event` names, the file name standing in for a conference note without `event`, SHALL form an event named by the slug when no conference note carries it, dated by its first and last session, and SHALL list the sessions with no `event` under *No event*, last.

#### Scenario: A conference note without event

- **Given** `resources/techorama-2026/techorama-2026.md` of `type: conference` with no `event`, and a session with `event: techorama-2026`
- **When** the reader picks Techorama 2026
- **Then** the session lists under it

#### Scenario: Sessions with no conference note

- **Given** two sessions with `event: devdays-2025`, dated 2025-05-20 and 2025-05-21, and no conference note carrying that slug
- **When** the reader opens the Event picker
- **Then** it lists *devdays-2025 · 20–21 May 2025*

### Requirement: The header names the event and counts its sessions

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.BrainEventsPaneTests.The_header_names_the_event_where_and_when_and_counts_its_sessions_whatever_the_chip, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainEventsTests.The_header_reads_the_location_and_the_days_that_hold_a_session]
```

The system SHALL head the selected event with its conference note's title, else its slug, then its `location` · the days that hold a session, and the counts *N sessions*, *N with notes* and *N watch later*, whatever chip is picked.

#### Scenario: Two days attended

- **Given** Techorama 2026 with `location: Utrecht`, three sessions on 26 October and one on 27 October, two with notes and one with `status: watch-later`
- **When** the reader picks Watch later
- **Then** the header reads Techorama 2026, *Utrecht · 26, 27 Oct 2026*, and *4 sessions*, *2 with notes*, *1 watch later*

### Requirement: The chips narrow the sessions to notes or watch later

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.BrainEventsPaneTests.The_chips_count_and_narrow_the_slots_to_notes_or_watch_later, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainEventsTests.The_chips_count_notes_and_watch_later_and_the_pill_follows_them]
```

The system SHALL offer All, With notes and Watch later, each with its count, With notes holding the sessions whose `## Notes` section has a line with words and Watch later those with `status: watch-later`.

#### Scenario: A session with both

- **Given** session A with notes, session B with notes and `status: watch-later`, and session C with an empty `## Notes` section
- **When** the reader opens the event
- **Then** the chips read All 3, With notes 2 and Watch later 1
- **And** picking With notes lists A and B

### Requirement: The sessions are grouped by day and ordered by time

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.BrainEventsPaneTests.The_slots_are_grouped_by_day_ordered_by_time_with_no_time_and_no_date_last, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainEventsTests.The_days_list_in_date_order_by_time_with_no_time_and_no_date_last]
```

The system SHALL group the sessions by `date` under a long day heading in date order, list them by `time` within a day with a session lacking a readable time last in its day, list a session lacking a readable `date` last under *No date*, and say *No sessions match* when no session is left.

#### Scenario: A session without a time

- **Given** sessions on 2026-10-27 at 13:30, at 09:00 and without `time`, and one with no `date`
- **When** the reader opens the event
- **Then** *Tuesday 27 October 2026* lists the 09:00 session, the 13:30 session, then the one without a time
- **And** *No date* follows with the undated session

#### Scenario: Nothing to watch

- **Given** an event with no session marked `status: watch-later`
- **When** the reader picks Watch later
- **Then** the view says *No sessions match*

### Requirement: A slot shows its time, title, speaker and state

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.BrainEventsPaneTests.A_slot_shows_its_time_title_speaker_and_pill, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainEventsTests.The_chips_count_notes_and_watch_later_and_the_pill_follows_them]
```

The system SHALL show on each slot its time, its title as the clarify queue titles a row, its `speaker`, and a pill reading *Watch later* when its status is `watch-later`, else *Notes* when its `## Notes` section has a line with words, else *No notes*.

#### Scenario: Three slots

- **Given** `# Aspire in production` at 09:00 by Anna de Vries with notes, a session with notes and `status: watch-later`, and one with neither
- **When** the reader opens the event
- **Then** the first slot reads 09:00, Aspire in production, Anna de Vries, *Notes*
- **And** the other two carry *Watch later* and *No notes*

### Requirement: The selected session shows its photos, notes and links

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.BrainEventsPaneTests.The_selected_session_shows_its_photos_notes_and_links_and_the_first_slot_is_selected, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainEventsTests.A_session_reads_its_fields_notes_photos_and_links, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainEventsTests.A_session_with_nothing_taken_has_no_notes_photos_or_links_and_only_web_links_open, unit:dotnet:Backlog.Desktop.UI.UnitTests.BrainEventsPaneTests.A_chip_leaving_the_selected_session_out_selects_its_first_slot_which_all_keeps]
```

The system SHALL select the first slot when the tab opens or a chip leaves the selected one out, and SHALL show for the selected session its day · time · `room`, title, speaker, **Slide photos · N** with a thumbnail for each image in its `## Slide photos` section, its `## Notes` text as written or *No notes yet*, a Recording button for the first link in its `## Slides and links` list whose text starts with *Recording* and a Session page button for the link named *Session page*, each only when present, and its file path.

#### Scenario: A session with slides and links

- **Given** a session on 2026-10-26 at 09:00 in `room: Zaal 1`, with three slide images, notes, a link *Recording (YouTube)* and a link *Session page*
- **When** the reader selects it
- **Then** the side reads *Monday 26 October 2026 · 09:00 · Zaal 1* and shows **Slide photos · 3** with three thumbnails, its notes, Recording and Session page

#### Scenario: Nothing taken

- **Given** a session with an empty `## Notes` section, no slide image and no `## Slides and links` section
- **When** the reader selects it
- **Then** the side shows **Slide photos · 0**, *No notes yet*, and neither Recording nor Session page

### Requirement: Slide photos and links open outside the app

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.BrainEventsPaneTests.A_photo_leaving_the_brain_draws_its_alt_text_and_one_inside_opens_outside_the_app, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainEventsStoreTests.A_photo_inside_the_brain_reads_and_opens_and_one_leaving_it_does_not, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainEventsTests.A_photo_path_is_read_relative_to_the_session_and_never_leaves_the_brain, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainEventsTests.A_session_with_nothing_taken_has_no_notes_photos_or_links_and_only_web_links_open, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainEventsStoreTests.A_photo_under_an_ignored_top_folder_or_a_dot_folder_is_neither_read_nor_opened_and_an_svg_is_never_opened]
```

The system SHALL read a slide photo's path relative to its session note, draw a placeholder with its alt text for a path that leaves the Brain or names no image there, open a thumbnail's image outside the app when pressed, and open Recording and Session page outside the app only for an http(s) URL.

#### Scenario: A path leaving the Brain

- **Given** a session whose `## Slide photos` holds `![Slide 1](techorama-2026/slide-01.jpg)`, present beside the note, and `![Slide 2](../../../outside.jpg)`
- **When** the reader selects it
- **Then** **Slide photos · 2** shows the first image and a placeholder reading *Slide 2*
- **And** pressing the first thumbnail opens `slide-01.jpg` outside the app

### Requirement: The life lens narrows the events

```meta
type: requirement
related: [.devbook/domain/brain/features.md#life-lens]
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.BrainEventsPaneTests.The_life_lens_narrows_the_picker_and_counts_to_the_sessions_of_that_life]
```

The system SHALL, while *Work* or *Personal* is chosen, list in the picker only the events whose conference note or one of whose sessions is of that [life](domain.md#life), and show and count in the header, the chips and the slots only the sessions of that life.

#### Scenario: Personal

- **Given** Techorama 2026, `life: work`, with three `life: work` sessions, and a `life: personal` conference note with one `life: personal` session
- **When** the reader picks *Personal*
- **Then** the picker lists the personal conference alone, and its header reads *1 session*

### Requirement: A hidden session stays out until Show hidden

```meta
type: requirement
related: [.devbook/domain/brain/features.md#collections]
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.BrainEventsPaneTests.A_hidden_session_counts_only_with_show_hidden, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainEventsStoreTests.A_session_under_an_ignored_folder_is_marked_hidden, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainEventsStoreTests.A_conference_note_beside_its_sessions_is_found_without_the_database]
```

The system SHALL leave a conference session or conference note under a folder path `CONVENTIONS.md` lists under `## Ignore` out of the picker, the header, the chips and the slots until Show hidden is on.

#### Scenario: An archived session

- **Given** `archive/processed` listed under `## Ignore`, and Techorama 2026 with one session in `resources/techorama-2026/` and one in `archive/processed/`
- **When** the reader opens the event, then turns Show hidden on
- **Then** the header reads *1 session*, then *2 sessions*

### Requirement: The Events view writes nothing

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.BrainEventsPaneTests.Browsing_an_event_changes_no_file_in_the_brain, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainEventsStoreTests.Reading_and_opening_change_no_file]
```

The system SHALL change no file in the Brain through the Events view.

#### Scenario: Browsing an event

- **Given** an event with sessions
- **When** the reader picks chips, selects sessions and opens a thumbnail and a link
- **Then** no file in the Brain changed

## Filing an inbox note

```meta
type: requirements
related: [.devbook/domain/brain/features.md#filing-an-inbox-note, .devbook/arc42/adr/0076-the-brain-gains-a-life-lens-collections-a-journal-and-books.md, .devbook/arc42/adr/0052-the-app-may-write-links-into-a-brain-note-and-move-a-finished-project-note-to-the-archive.md]
```

### Requirement: File it copies the note home and sets the original aside

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainInboxTests.File_writes_the_copy_at_the_home_then_stamps_and_moves_the_original, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainInboxQueueTests.File_it_files_where_tend_brain_suggested_and_the_next_note_comes_up]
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
tests: [unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainInboxTests.A_taken_name_gets_the_next_free_one_at_both_ends]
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
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainInboxQueueTests.Change_picks_another_home_and_File_it_files_there]
```

The system SHALL file an inbox note only at the home its `suggested` field names or the home the reader picks with **Change…**, and compute none of its own.

#### Scenario: Change picks another home and File it files there

- **Given** an inbox note suggesting `areas/work`
- **When** the reader picks Resources with Change… and presses File it
- **Then** the copy is in `resources/`

## Clarify queue

```meta
type: requirements
related: [.devbook/domain/brain/features.md#clarify-queue, .devbook/arc42/adr/0054-clarify-outcomes-follow-gtd-and-each-item-has-one-home.md, .devbook/arc42/adr/0076-the-brain-gains-a-life-lens-collections-a-journal-and-books.md]
```

### Requirement: The inbox tab is the clarify queue

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainInboxQueueTests.The_inbox_tab_lists_notes_by_title_grouped_by_type_with_no_menu_beside_it, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainInboxQueueTests.The_inbox_tab_carries_its_to_clarify_count]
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
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainInboxQueueTests.Trash_sets_the_note_aside_in_the_processed_folder, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainInboxQueueTests.Someday_files_the_note_into_the_someday_area, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainInboxQueueTests.Task_sets_the_note_aside_then_makes_its_task_from_where_it_now_is]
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
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainInboxQueueTests.A_refused_move_is_said_and_the_note_stays, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainInboxTests.A_home_outside_the_areas_is_refused_and_nothing_moves]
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
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainInboxQueueTests.Create_tasks_takes_the_ticked_action_lines_in_the_notes_life, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainInboxQueueTests.Create_tasks_unticks_the_lines_it_made_so_a_second_press_makes_none]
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
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainInboxQueueTests.File_it_points_the_notes_tasks_at_the_filed_copy]
```

The system SHALL point the Brain reference of each task a note's `tasks` lists at the note's new path when an outcome moves it out of the inbox.

#### Scenario: File it points the notes tasks at the filed copy

- **Given** an inbox note whose `tasks` lists one task
- **When** the reader files it into `areas/work`
- **Then** the task's reference points at the filed copy
- **And** the queue says the task now points there
