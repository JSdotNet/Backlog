# Requirements

```meta
type: requirements
related: [.devbook/domain/devbook/features.md]
```

> What each feature guarantees: one SHALL sentence per requirement, with its
> scenarios. A review note is an `annotation` fence. A [Sync Verdict](domain.md#sync-verdict)
> is the sweep's last word on a chapter. The Brain's are in [its own file](../brain/requirements.md).

## Unified search

```meta
type: requirements
related: [.devbook/domain/devbook/features.md#unified-search, .devbook/domain/devbook/features.md#from-the-brain, .devbook/domain/brain/requirements.md#requirement-work-and-personal-narrow-every-tab-and-the-brains-search]
```

### Requirement: Results are grouped by source, Brain first

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneUnifiedSearchTests.Everywhere]
```

The system SHALL ask the Brain and every configured repository's devbook in a search from the Brain window, and group the results by devbook, the Brain's group first.

#### Scenario: Everywhere

- **Given** a word that occurs in a Brain note and in a chapter of `backlog`
- **When** the reader searches for it from the Brain window
- **Then** the Brain's group comes first and the `backlog` group after it

### Requirement: A scope chip narrows to one source

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneUnifiedSearchTests.Brain_only, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneUnifiedSearchTests.A_repository_chip_lists_only_that_repository]
```

The system SHALL search only the devbook whose chip the reader chose, the Brain or one repository, in a search from the Brain window.

#### Scenario: Brain only

- **Given** a word that occurs in a Brain note and in a chapter of `backlog`
- **When** the reader chooses the Brain chip and searches for it
- **Then** only the Brain note is listed

#### Scenario: A repository chip lists only that repository

- **Given** a word that occurs in a Brain note and in a chapter of `backlog`
- **When** the reader chooses the `backlog` chip and searches for it
- **Then** only the `backlog` group is listed

### Requirement: A result opens in its own devbook

```meta
type: requirement
related: [.devbook/architecture/adr/0098-the-desktop-shell-stack-view-switch-and-windows.md]
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneUnifiedSearchTests.A_brain_result_opens_the_note_on_the_brain, integration:dotnet:Backlog.Desktop.UI.UnitTests.HomeRepositoryScopeTests.A_repository_chapter_found_on_the_Brain]
```

The system SHALL open a result found from the Brain window in that same window when it is a note, and in a new Devbook window on its repository when it is a chapter.

#### Scenario: A Brain result opens the note on the Brain

- **Given** a search from the Brain window that lists a note
- **When** the reader opens that result
- **Then** the search closes
- **And** the Brain window shows the note

#### Scenario: A repository chapter found on the Brain

- **Given** a search from the Brain window that lists a chapter of `backlog`
- **When** the reader opens that result
- **Then** a new Devbook window opens on that chapter of `backlog`
- **And** the first window still shows the Brain

### Requirement: A source with no database is named

```meta
type: requirement
related: [.devbook/architecture/adr/0089-devbook-knowledge-where-it-is-read-from-indexed-and-annotated.md]
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneUnifiedSearchTests.A_repository_with_no_index, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneUnifiedSearchTests.A_brain_with_no_database_is_named_as_not_searchable, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneUnifiedSearchTests.A_repository_search_names_no_other_devbook_as_not_searchable, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneSearchTests.With_no_database_search_says_so_and_names_the_command]
```

The system SHALL name every devbook a search covers but cannot search yet, with the reason, rather than leave it out or show an empty list.

#### Scenario: A repository with no index

- **Given** a configured repository whose devbook database has not been built
- **When** the reader searches from the Brain window for a word a Brain note holds
- **Then** that repository is named as not searchable yet, with the reason, after the Brain's group

#### Scenario: A Brain with no database is named as not searchable

- **Given** a Brain whose database has not been built
- **When** the reader searches from the Brain window for a word a chapter of `backlog` holds
- **Then** the Brain is named as not searchable yet
- **And** the `backlog` group is listed

#### Scenario: A repository search names no other devbook as not searchable

- **Given** neither the Brain's database nor that of `backlog` has been built
- **When** the reader opens the search in a Devbook window on `backlog`
- **Then** only `backlog` is named as not searchable yet
- **And** no result list is shown

### Requirement: A search stays in the repository on screen

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneUnifiedSearchTests.A_word_the_Brain_holds_too, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneUnifiedSearchTests.A_missing_repository_searches_nothing, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneSearchTests.A_result_shows_the_chapter_address_it_came_from, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneSearchTests.Opening_a_result_closes_the_search, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneSearchTests.A_hit_in_a_history_file]
```

The system SHALL search only the devbook of the repository the Devbook window shows, name each result by its chapter address, and open a result, a history file as its decision record, in that same window.

#### Scenario: A word the Brain holds too

- **Given** a word that occurs in a Brain note and in a chapter of `backlog`
- **And** a Devbook window on `backlog`
- **When** the reader searches for it there
- **Then** only the chapter of `backlog` is listed, by its address

#### Scenario: Opening a result

- **Given** a search in a Devbook window that lists a chapter
- **When** the reader opens that result
- **Then** the search closes
- **And** the same window shows the chapter

#### Scenario: A hit in a history file

- **Given** a search lists a decision record's history file
- **When** the reader opens that result
- **Then** the pane shows the decision record

## Repository devbook areas

```meta
type: requirements
related: [.devbook/domain/devbook/features.md#repository-devbook-areas, .devbook/domain/devbook/features.md#review-folders, .devbook/architecture/adr/0089-devbook-knowledge-where-it-is-read-from-indexed-and-annotated.md, .devbook/domain/repositories/requirements.md#archiving-a-repository]
```

> What a Devbook window, its areas, a [review folder](domain.md#review-folder) and a tab another context supplies promise. An archived
> repository's review folders follow [its devbook's rules](../repositories/requirements.md#archiving-a-repository).

### Requirement: The Devbook button opens a new window every time

```meta
type: requirement
related: [.devbook/design/interaction-guidelines.md#shell-header]
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.HomeDevbookPaneTests.Pressed_twice_with_a_repository_in_scope, integration:dotnet:Backlog.Desktop.UI.UnitTests.HomeDevbookPaneTests.The_devbook_and_brain_buttons_are_always_there_and_never_pressed, e2e:dotnet:Backlog.EndToEndTests.BrainTests.A_Devbook_window_and_the_Brain_window_open_and_close]
```

The system SHALL offer a **Devbook** button in the main window's header, whatever is in scope, that opens one more Devbook window with no repository chosen at every press and leaves the main window as it was.

#### Scenario: Pressed twice with a repository in scope

- **Given** the main window shows the Board, scoped to `backlog`
- **When** the person presses **Devbook** twice
- **Then** two Devbook windows open, neither with a repository chosen
- **And** the main window still shows the Board, scoped to `backlog`

### Requirement: A Devbook window asks for a repository

```meta
type: requirement
related: [.devbook/architecture/adr/0098-the-desktop-shell-stack-view-switch-and-windows.md]
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookWindowTests.A_window_opened_on_no_repository, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookWindowTests.A_chapter_named_without_its_repository, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookWindowTests.No_repository_to_pick]
```

The system SHALL ask for a repository in a Devbook window that was opened without one, show no devbook until the reader picks one, and then open the chapter the window was opened for.

#### Scenario: A window opened on no repository

- **Given** the main window is scoped to `docs`
- **When** the reader opens a Devbook window that names no repository
- **Then** the window asks for a repository
- **And** it shows no devbook and no pressed chip

#### Scenario: A chapter named without its repository

- **Given** a Devbook window opened on a chapter, with no repository named
- **When** the reader picks `docs`
- **Then** the window shows that chapter in the devbook of `docs`

#### Scenario: No repository to pick

- **Given** no repository is configured
- **When** the reader opens a Devbook window
- **Then** the window says that none is configured

### Requirement: A Devbook window shows one repository

```meta
type: requirement
related: [.devbook/domain/repositories/requirements.md#requirement-pickers-and-the-scope-hide-an-archived-repository, .devbook/design/interaction-guidelines.md#shell-header]
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookWindowTests.A_repository_named_by_the_address, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookWindowTests.Another_repository_pressed, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookWindowTests.The_pressed_repository_pressed_again, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookWindowTests.The_chips_are_the_shown_repositories_in_their_order_without_the_Brain, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookWindowTests.A_named_record_stays_open_under_another_alias_of_the_same_clone, integration:dotnet:Backlog.Desktop.UI.UnitTests.Arc42SurfaceTests.A_named_record_stays_open_under_another_alias_of_the_same_clone, integration:dotnet:Backlog.Desktop.UI.UnitTests.Arc42SurfaceTests.A_chapter_being_edited_is_saved_and_let_go_under_another_alias]
```

The system SHALL show one repository's devbook in a Devbook window once one is named or picked, and close the open chapter when another is picked, unless both share a clone and it is an architecture chapter not being edited.

#### Scenario: A repository named by the address

- **Given** a link to a chapter in `JSdotNet/Docs`
- **When** the reader opens it in a Devbook window
- **Then** the window shows that chapter
- **And** only the chip of `docs` is pressed

#### Scenario: Another repository pressed

- **Given** a Devbook window on a chapter of `docs`
- **When** the reader presses the chip of `backlog`
- **Then** the window shows the devbook of `backlog`
- **And** the chapter of `docs` is no longer asked for

#### Scenario: A named record stays open under another alias of the same clone

- **Given** `docs` and `mirror`, which read one clone directory
- **And** a Devbook window on a decision record of `docs`
- **When** the reader presses the chip of `mirror`
- **Then** that record stays open

#### Scenario: A chapter being edited is saved and let go under another alias

- **Given** `docs` and `mirror`, which read one clone directory
- **And** an architecture chapter of `docs` being edited in a Devbook window
- **When** the reader presses the chip of `mirror`
- **Then** the edit is saved
- **And** the chapter is no longer open

#### Scenario: The pressed repository pressed again

- **Given** a Devbook window on a chapter of `docs`
- **When** the reader presses the chip of `docs`
- **Then** nothing changes

#### Scenario: The chips are the shown repositories in their order without the Brain

- **Given** the repositories `web`, `backlog` and `docs`, with `backlog` archived and hidden
- **When** the reader opens a Devbook window
- **Then** its chips are `web` and `docs`

### Requirement: An open Devbook window's chips follow the registry

```meta
type: requirement
related: [.devbook/domain/repositories/requirements.md#requirement-pickers-and-the-scope-hide-an-archived-repository]
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookWindowTests.A_repository_added_archived_or_removed_changes_the_chips_of_an_open_window, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookWindowTests.A_relabelled_repository_stays_the_one_the_window_shows, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookWindowTests.A_relabelled_repository_keeps_its_open_architecture_chapter]
```

The system SHALL change the chips of an open Devbook window when a repository is added, renamed, archived or removed, and keep showing a renamed repository, with its open architecture chapter unless that chapter is being edited.

#### Scenario: A repository added archived or removed changes the chips of an open window

- **Given** an open Devbook window with the chips `web`, `backlog` and `docs`
- **When** the person adds `api`, archives `web` and removes `docs`
- **Then** the window's chips are `backlog` and `api`

#### Scenario: A relabelled repository stays the one the window shows

- **Given** a Devbook window on `docs`
- **When** the person renames `docs` to `handbook`
- **Then** the window still shows that repository
- **And** the chip of `handbook` is pressed

#### Scenario: A relabelled repository keeps its open architecture chapter

- **Given** a Devbook window on an architecture chapter of `docs`
- **When** the person renames `docs` to `handbook`
- **Then** that chapter is still open

### Requirement: A Devbook window says when its repository is not configured

```meta
type: requirement
related: [.devbook/architecture/adr/0098-the-desktop-shell-stack-view-switch-and-windows.md, .devbook/domain/devbook/requirements.md#requirement-a-repository-with-nothing-to-browse-says-so, .devbook/domain/repositories/requirements.md#requirement-pickers-and-the-scope-hide-an-archived-repository]
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookWindowTests.A_mistyped_repository_in_a_link, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookWindowTests.The_repository_is_added_while_the_window_is_open, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookWindowTests.An_archived_repository_named_by_a_link, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookWindowTests.A_repository_added_while_the_window_is_open_is_the_windows_scope_too, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookWindowTests.The_repository_on_screen_removed_is_said_as_not_configured, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookWindowTests.A_repository_on_screen_gives_way_to_an_unreadable_registry_and_comes_back_with_it, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookWindowTests.A_repository_named_while_the_registry_cannot_be_read_is_not_said_as_not_configured]
```

The system SHALL say in a Devbook window that no repository by the name it was opened with is configured, and offer the shown repositories instead.

#### Scenario: A mistyped repository in a link

- **Given** the repositories `web`, `backlog` and `docs`
- **When** the reader opens a Devbook window from a link that names `JSdotNet/Dosc`
- **Then** the window says "No repository called JSdotNet/Dosc is configured."
- **And** it offers its chips with none pressed, and shows no devbook

#### Scenario: The repository is added while the window is open

- **Given** a Devbook window that says `JSdotNet/Api` is not configured
- **When** the person adds that repository
- **Then** the window shows its devbook, with its chip pressed

#### Scenario: An archived repository named by a link

- **Given** `backlog` is archived and hidden
- **When** the reader opens a Devbook window from a link that names it
- **Then** the window shows the devbook of `backlog`
- **And** no chip is pressed

### Requirement: A jump to a repository that is not configured is refused

```meta
type: requirement
related: [.devbook/domain/devbook/requirements.md#requirement-a-repository-with-nothing-to-browse-says-so]
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.ShellWindowJumpsTests.What_is_not_available_says_so_and_opens_no_window, integration:dotnet:Backlog.Desktop.UI.UnitTests.HomeRepositoryScopeTests.An_entrys_reference_to_a_repository_not_registered_here_says_so_and_opens_no_window]
```

The system SHALL open no window for a jump to the Devbook of a repository that is not configured, and say that none by that name is.

#### Scenario: A task's reference to a repository not configured here

- **Given** a task that names a chapter in `elsewhere`, which is not configured
- **When** the person follows that reference
- **Then** no window opens
- **And** the window it was followed in says "No repository called elsewhere is configured, so this reference cannot be opened."

### Requirement: A Devbook window reads no tasks

```meta
type: requirement
related: [.devbook/architecture/adr/0098-the-desktop-shell-stack-view-switch-and-windows.md]
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookWindowTests.A_task_written_while_the_window_is_open, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookWindowTests.A_window_that_showed_the_work_before]
```

The system SHALL neither read the task list for a Devbook window nor show a task beside a chapter in it.

#### Scenario: A task written while the window is open

- **Given** an open Devbook window
- **When** a task is written in another window
- **Then** the Devbook window reads no task

#### Scenario: A window that showed the work before

- **Given** a window that lists a task naming a feature of `docs`
- **When** that window turns to the feature in the Devbook
- **Then** the feature shows no task

### Requirement: Settings followed from a Devbook window opens in the main window

```meta
type: requirement
related: [.devbook/architecture/adr/0098-the-desktop-shell-stack-view-switch-and-windows.md#5-a-jump-goes-through-the-navigator-of-its-window]
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookWindowTests.Repository_settings_from_a_Devbook_window, integration:dotnet:Backlog.Desktop.UI.UnitTests.SurfaceWindowTests.Settings_followed_in_a_window_opens_in_the_main_window_and_leaves_this_one, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookWindowTests.A_link_followed_on_the_loopback_page_is_loaded_unless_it_is_settings, integration:dotnet:Backlog.HostComposition.UnitTests.SurfaceWindowPagesTests.A_link_to_settings_opens_in_the_main_window_and_leaves_the_page]
```

The system SHALL open Settings in the main window, and leave the Devbook window as it was, when the reader follows a link to it there.

#### Scenario: Repository settings from a Devbook window

- **Given** a Devbook window whose tab offers **Open repository settings**
- **When** the reader follows it
- **Then** the main window comes forward on Settings
- **And** the Devbook window still shows that tab

### Requirement: The architecture area is read under either folder name

```meta
type: requirement
related: [.devbook/architecture/adr/0089-devbook-knowledge-where-it-is-read-from-indexed-and-annotated.md#2-the-folders-follow-the-devbook-convention-and-names-give-the-order]
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookLayoutTests.With_both_folders_architecture_is_read, integration:dotnet:Backlog.Modules.Devbook.UnitTests.FileSystem.DevbookAnnotationStoreTests.A_remark_outlives_the_rename, integration:dotnet:Backlog.Modules.Devbook.UnitTests.FileSystem.DevbookSubjectStateStoreTests.A_record_s_state_outlives_the_rename, integration:dotnet:Backlog.Modules.Devbook.UnitTests.DevbookReferenceResolverTests.A_task_reference_outlives_the_rename, integration:dotnet:Backlog.Modules.Devbook.UnitTests.Mcp.DevbookToolsTests.A_chapter_asked_for_by_the_other_name]
```

The system SHALL read the architecture area from `.devbook/architecture`, or without it from its earlier name there, `arc42`, keep one key for both, and show the path the repository has.

#### Scenario: With both folders architecture is read

- **Given** a repository whose `.devbook/` holds both `architecture` and `arc42`
- **When** the reader opens the architecture area
- **Then** it lists the chapters of `.devbook/architecture` alone

#### Scenario: A remark outlives the rename

- **Given** a remark on `.devbook/arc42/adr/0001-decision.md`
- **When** the repository renames the folder to `.devbook/architecture`
- **Then** the remark shows on `.devbook/architecture/adr/0001-decision.md`

#### Scenario: A record's state outlives the rename

- **Given** the debt record `.devbook/arc42/tdr/0001-almanac.md` is `planned`
- **When** the repository renames the folder to `.devbook/architecture`
- **Then** the record still reads `planned`

#### Scenario: A task reference outlives the rename

- **Given** a task that references `.devbook/arc42/05-building-blocks.md#level-1`
- **When** the repository renames the folder to `.devbook/architecture`
- **Then** the reference opens that chapter
- **And** it shows the path under `.devbook/architecture`

#### Scenario: A chapter asked for by the other name

- **Given** a repository whose folder is `.devbook/architecture`
- **When** an agent reads `.devbook/arc42/05-building-blocks.md`
- **Then** the answer is the chapter with its path under `.devbook/architecture`

### Requirement: A review folder is a path inside the repository

```meta
type: requirement
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.SettingsReviewFolderTests.A_path_typed_the_Windows_way, seam:dotnet:Backlog.Desktop.UI.UnitTests.SettingsReviewFolderTests.A_path_that_leaves_the_repository, seam:dotnet:Backlog.Desktop.UI.UnitTests.SettingsReviewFolderTests.A_folder_inside_the_devbook, seam:dotnet:Backlog.Desktop.UI.UnitTests.SettingsReviewFolderTests.The_same_folder_twice]
```

The system SHALL save a review folder only as a forward-slash path inside the repository, refusing one that is absolute, climbs out, is empty, lies in a devbook or backlog folder, has an unread segment, or is already listed.

#### Scenario: A path typed the Windows way

- **Given** the repository `app-defaults` with no review folder
- **When** the person adds `defaults\guides\`
- **Then** the review folder is saved as `defaults/guides`

#### Scenario: A path that leaves the repository

- **Given** the repository `app-defaults`
- **When** the person adds `../other-repo/docs`
- **Then** the folder is refused with its reason
- **And** nothing is saved

#### Scenario: A folder inside the devbook

- **Given** the repository `app-defaults`
- **When** the person adds `.devbook/architecture`
- **Then** the folder is refused, because it is already part of the devbook

#### Scenario: The same folder twice

- **Given** `app-defaults` lists the review folder `defaults`
- **When** the person adds `Defaults`
- **Then** the folder is refused as already listed

### Requirement: One file keeps one key, the section's first

```meta
type: requirement
related: [.devbook/architecture/adr/0087-multi-device-sync-the-replica-its-documents-and-its-identity.md]
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.ReviewFolderDevbookTests.A_section_points_into_the_review_folder, integration:dotnet:Backlog.Desktop.UI.UnitTests.ReviewFolderDevbookTests.A_record_s_state_from_either_tab, integration:dotnet:Backlog.Desktop.UI.UnitTests.ReviewFolderDevbookTests.No_section_reads_the_file]
```

The system SHALL keep a review folder file's remarks under the name a devbook section gives that file, or else its repository path, and a record's state under its repository path, so both tabs read the same.

#### Scenario: A section points into the review folder

- **Given** `app-defaults` lists the review folder `defaults`
- **And** its architecture section points at `defaults/arc42`
- **When** the reader leaves a remark on `defaults/arc42/adr/0001-tokens.md` in the review folder's tab
- **Then** the same remark shows on that record in the architecture area

#### Scenario: A record's state from either tab

- **Given** `app-defaults` lists the review folder `defaults`
- **And** its architecture section points at `defaults/arc42`
- **When** the reader sets the state of the debt record `defaults/arc42/tdr/0001-tokens.md` in the review folder's tab
- **Then** the architecture area shows the same state on that record

#### Scenario: No section reads the file

- **Given** `app-defaults` lists the review folder `defaults`
- **And** no section points into it
- **When** the reader leaves a remark on `defaults/guides/setup.md`
- **Then** the remark is kept for `defaults/guides/setup.md`
- **And** it shows there on every device

### Requirement: A review folder is read-only

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.ReviewFolderDevbookTests.A_clone_with_editing_on]
```

The system SHALL offer no edit on a review folder's file, even when the repository has a local clone and [Devbook editing](context.md#devbook-editing) is on.

#### Scenario: A clone with editing on

- **Given** `app-defaults` has a local clone and lists the review folder `defaults`
- **And** Devbook editing is on
- **When** the reader opens `defaults/guides/setup.md` in the review folder's tab
- **Then** the file reads with no Edit offered

### Requirement: A link between a review folder's pages opens in it

```meta
type: requirement
related: [.devbook/design/content-editing.md#references-in-a-devbook-chapter]
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.ReviewFolderDevbookTests.A_link_to_another_page_of_the_folder, integration:dotnet:Backlog.Desktop.UI.UnitTests.ReviewFolderDevbookTests.A_link_to_a_heading, integration:dotnet:Backlog.Desktop.UI.UnitTests.ReviewFolderDevbookTests.A_link_into_the_devbook, integration:dotnet:Backlog.Desktop.UI.UnitTests.ReviewFolderDevbookTests.A_link_that_leaves_both]
```

The system SHALL open a review folder page's relative link at its heading, in the folder's tab for another of its pages or the area's tab for a chapter, and show any other as plain words.

#### Scenario: A link to another page of the folder

- **Given** the reader has `defaults/tech/web.md` open in the `defaults` tab
- **When** the reader follows its link `../arc42/adr/0009-frontend.md`
- **Then** `defaults/arc42/adr/0009-frontend.md` opens in the `defaults` tab

#### Scenario: A link to a heading

- **Given** the reader has `defaults/tech/backend.md` open in the `defaults` tab
- **When** the reader follows its link `web.md#blazor`
- **Then** `defaults/tech/web.md` opens at its *Blazor* heading

#### Scenario: A link into the devbook

- **Given** the reader has `defaults/tech/web.md` open in the `defaults` tab
- **When** the reader follows its link to a chapter under `.devbook/`
- **Then** the chapter opens in its area's tab

#### Scenario: A link that leaves both

- **Given** `defaults/tech/web.md` links to `../../README.md`
- **When** the reader opens it in the `defaults` tab
- **Then** the link shows as its words, with nothing to follow

### Requirement: Only a record in adr or tdr carries a state

```meta
type: requirement
related: [.devbook/architecture/adr/0089-devbook-knowledge-where-it-is-read-from-indexed-and-annotated.md, .devbook/domain/devbook/domain.md#devbook-subject]
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.ReviewFolderDevbookTests.A_decision_record_in_a_review_folder, integration:dotnet:Backlog.Desktop.UI.UnitTests.ReviewFolderDevbookTests.Any_other_file, integration:dotnet:Backlog.Desktop.UI.UnitTests.ReviewFolderDevbookTests.A_history_file]
```

While [Devbook status](context.md#devbook-status) is on, the system SHALL show a decision record's state on a Markdown file directly in a review folder's `adr/` folder, offer a debt record's state directly in `tdr/`, and show no state elsewhere.

#### Scenario: A decision record in a review folder

- **Given** Devbook status is on
- **And** `app-defaults` lists the review folder `defaults`
- **When** the reader opens `defaults/arc42/adr/0001-tokens.md` in the review folder's tab
- **Then** the record's decision state is shown and cannot be set there

#### Scenario: Any other file

- **Given** Devbook status is on
- **And** `app-defaults` lists the review folder `defaults`
- **When** the reader opens `defaults/guides/setup.md`
- **Then** remarks are offered
- **And** no state is shown or offered

#### Scenario: A history file

- **Given** Devbook status is on
- **And** `app-defaults` lists the review folder `defaults`
- **When** the reader opens `defaults/arc42/adr/history/0001-tokens.md`
- **Then** no state is shown or offered

### Requirement: Review folders follow the repository to every device

```meta
type: requirement
related: [.devbook/architecture/adr/0088-what-rides-the-task-feed.md]
tests: [seam:dotnet:Backlog.Infrastructure.GitHub.UnitTests.ReviewFolderSettingsTests.A_device_with_no_clone, seam:dotnet:Backlog.Desktop.UI.UnitTests.ReviewFolderDevbookTests.A_device_with_no_clone]
```

The system SHALL carry a repository's review folders to every device the person's backlog syncs to, as part of the repository's registry entry.

#### Scenario: A device with no clone

- **Given** the person adds the review folder `defaults` to `app-defaults` on one device
- **When** a second device with no clone of `app-defaults` syncs
- **Then** the second device shows the `defaults` tab, read from the repository's branch

### Requirement: A repository with nothing to browse says so

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.ReviewFolderDevbookTests.Nothing_switched_on, integration:dotnet:Backlog.Desktop.UI.UnitTests.ReviewFolderDevbookTests.Only_a_review_folder, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookSuppliedTabTests.Only_a_supplied_tab]
```

The system SHALL say there is nothing to browse for a repository with no area switched on, no review folder listed and no tab another context supplies, and show each listed review folder's tab even when no area is on.

#### Scenario: Nothing switched on

- **Given** a repository with every area switched off and no review folder
- **When** the reader opens its devbook
- **Then** the pane says there is nothing to browse and shows no tab strip

#### Scenario: Only a review folder

- **Given** a repository with every area switched off and the review folder `defaults` listed
- **When** the reader opens its devbook
- **Then** the `defaults` tab is shown

#### Scenario: Only a supplied tab

- **Given** a repository with no devbook folder
- **And** a context supplies a tab for it
- **When** the reader opens its devbook
- **Then** the supplied tab is shown alone

### Requirement: A repository with only a supplied tab opens in a Devbook window

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.ShellWindowJumpsTests.A_repository_with_only_a_supplied_tab_opens, integration:dotnet:Backlog.Desktop.UI.UnitTests.ShellWindowJumpsTests.A_chapter_of_a_repository_with_only_a_supplied_tab_is_refused]
```

The system SHALL open a Devbook window on a repository with nothing of its own to browse while another context supplies it a tab, and refuse a chapter asked for there.

#### Scenario: A repository with only a supplied tab opens

- **Given** a repository with no devbook folder
- **And** a context supplies a tab for it
- **When** a jump asks for its Devbook
- **Then** a Devbook window opens on that repository

#### Scenario: A chapter of a repository with only a supplied tab is refused

- **Given** a repository with no devbook folder
- **And** a context supplies a tab for it
- **When** a jump asks for a chapter of it
- **Then** no window opens

### Requirement: The Brain shows no supplied tab

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookSuppliedTabTests.The_Brain_shows_no_supplied_tab]
```

The system SHALL show no tab another context supplies in the Brain window.

#### Scenario: The Brain shows no supplied tab

- **Given** a context supplies a tab for repositories
- **When** the Brain window opens
- **Then** its tabs are the Brain's own

### Requirement: A supplied tab draws whole

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookSuppliedTabTests.A_supplied_tab_draws_whole]
```

The system SHALL draw a supplied tab with no chapter menu.

#### Scenario: A supplied tab draws whole

- **Given** an area open with its chapter menu
- **When** the reader opens the supplied tab
- **Then** the menu is gone
- **And** search is still offered

### Requirement: A link opens a supplied tab by its id

```meta
type: requirement
related: [.devbook/architecture/adr/0098-the-desktop-shell-stack-view-switch-and-windows.md#9-a-windows-route-is-windowsurfaceid-with-the-keys-its-surface-registered]
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.SurfaceWindowTests.A_tab_opens_in_the_scope_given, integration:dotnet:Backlog.Desktop.UI.UnitTests.SurfaceWindowTests.A_tab_nothing_supplies_is_ignored, integration:dotnet:Backlog.Desktop.UI.UnitTests.SurfaceWindowTests.The_older_factory_address_without_a_repository_asks_for_one_and_then_shows_the_tab, seam:dotnet:Backlog.Infrastructure.Mcp.UnitTests.WindowToolsTests.A_tab_travels_with_an_optional_scope]
```

The system SHALL open the supplied or Quality tab a `tab` key names, in the scope given or the repository picked, and open the Devbook as without the key when that tab is not offered there.

#### Scenario: A tab opens in the scope given

- **Given** a supplied tab of a repository
- **When** a link names the tab with that repository as scope
- **Then** a new Devbook window opens on the tab, on that repository

#### Scenario: A tab nothing supplies is ignored

- **Given** no context supplies a tab `nowhere`
- **When** a link names it
- **Then** the Devbook opens as it would without the key

#### Scenario: A tab travels with an optional scope

- **Given** a tab another context supplies
- **When** an agent calls `open_window` with that tab
- **Then** the opened window and its link name it, with the scope where one was given

### Requirement: A request for a tab is followed once

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookSurfaceQueryTests.A_tab_request_is_followed_once, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookSurfaceQueryTests.A_tab_asked_for_from_the_Brain_opens_and_leaves_the_Brains_own_tab]
```

The system SHALL follow each request for a tab or a chapter once, and leave the tab the reader picks afterwards.

#### Scenario: A tab request is followed once

- **Given** a link opened a supplied tab
- **And** the reader picked another
- **When** the Devbook is drawn again
- **Then** the reader's tab stays

#### Scenario: A tab asked for from the Brain opens and leaves the Brains own tab

- **Given** the Brain is open on its Home tab
- **When** a link names a supplied tab of a repository
- **Then** that tab opens
- **And** the Brain still opens on Home

### Requirement: A chapter wins over a tab in an address

```meta
type: requirement
related: [.devbook/architecture/adr/0098-the-desktop-shell-stack-view-switch-and-windows.md#9-a-windows-route-is-windowsurfaceid-with-the-keys-its-surface-registered]
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookSurfaceQueryTests.A_chapter_asked_with_a_tab_wins, integration:dotnet:Backlog.Desktop.UI.UnitTests.SurfaceWindowTests.A_scope_press_in_a_window_opened_on_a_chapter_and_a_tab_opens_no_tab]
```

The system SHALL open the chapter, and ignore the tab, for an address that names both.

#### Scenario: A chapter asked with a tab wins

- **Given** an address naming a chapter and a supplied tab
- **When** it opens
- **Then** the chapter shows

#### Scenario: A scope press in a window opened on a chapter and a tab opens no tab

- **Given** a window opened on such an address
- **When** the reader picks another repository in its header
- **Then** the supplied tab does not open

### Requirement: Asking for a chapter and a tab together is refused

```meta
type: requirement
related: [.devbook/architecture/adr/0098-the-desktop-shell-stack-view-switch-and-windows.md#10-the-surfaces-are-served-as-web-pages-opened-by-open_window-and-backlog]
tests: [seam:dotnet:Backlog.Infrastructure.Mcp.UnitTests.WindowToolsTests.A_chapter_with_a_tab_is_refused]
```

The system SHALL refuse an `open_window` call that names both a chapter and a tab, as `window.tab_with_chapter`.

#### Scenario: A chapter with a tab is refused

- **Given** an agent wants to show the Devbook
- **When** it calls `open_window` with a chapter and a tab
- **Then** the call is refused with no window opened

### Requirement: A window remembers what it last showed

```meta
type: requirement
related: [.devbook/architecture/adr/0098-the-desktop-shell-stack-view-switch-and-windows.md#7-each-window-keeps-its-own-view-state-and-a-window-reopens-only-when-remembered]
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.SurfaceWindowTests.A_tab_the_reader_left_is_not_what_the_window_shows, integration:dotnet:Backlog.Desktop.UI.UnitTests.SurfaceWindowTests.A_tab_the_reader_picked_is_what_the_window_shows, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookWindowTests.A_chapter_read_after_the_one_the_window_opened_on, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookWindowTests.A_Brain_note_read_after_the_one_the_window_opened_on, integration:dotnet:Backlog.Desktop.UI.UnitTests.SurfaceWindowTests.A_scope_press_keeps_the_tab, integration:dotnet:Backlog.Desktop.UI.UnitTests.SurfaceWindowTests.A_tab_picked_by_hand_stays_when_another_repository_is_picked, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookWindowTests.The_Quality_tab_is_remembered, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookWindowTests.A_page_of_a_review_folder_is_remembered, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookWindowTests.A_repository_that_cannot_be_read_leaves_the_remembered_chapter, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookWindowTests.A_remembered_chapter_opens_once_its_repository_can_be_read, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookWindowTests.All_documents_of_a_folder_is_remembered, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookWindowTests.A_hidden_Brain_file_is_not_remembered]
```

The system SHALL remember for a popped-out Devbook or Brain window the page or tab it last showed, not the one it was opened with, except a hidden Brain file and a collection note its area's tab omits.

#### Scenario: A chapter read after the one the window opened on

- **Given** a Devbook window opened on one chapter
- **When** the reader opens another
- **Then** the remembered window reopens on the other chapter

#### Scenario: A Brain note read after the one the window opened on

- **Given** the Brain window opened on one note
- **When** the reader opens another
- **Then** the remembered window reopens on the other note

#### Scenario: A tab the reader left is not what the window shows

- **Given** a window opened on a supplied tab
- **When** the reader picks another tab
- **Then** the remembered window does not name the supplied tab

#### Scenario: A tab the reader picked is what the window shows

- **Given** a window opened on the Devbook with neither a chapter nor a tab
- **When** the reader picks a supplied tab
- **Then** the window is remembered on it

#### Scenario: The Quality tab is remembered

- **Given** a window opened on a chapter
- **When** the reader opens the Quality tab
- **Then** the remembered window reopens on the Quality tab

#### Scenario: A page of a review folder is remembered

- **Given** a repository with a review folder
- **When** the reader opens a page of that folder
- **Then** the remembered window reopens on that page

#### Scenario: All documents of a folder is remembered

- **Given** a window on the Design tab
- **When** the reader opens All documents
- **Then** the remembered window reopens on All documents

#### Scenario: A hidden Brain file is not remembered

- **Given** the Brain window opened on one note
- **When** the reader opens a template from Brain setup
- **Then** the remembered window names no note

#### Scenario: A repository that cannot be read leaves the remembered chapter

- **Given** a window remembered on a chapter
- **When** it reopens while the repository cannot be read
- **Then** the window stays remembered on that chapter

#### Scenario: A remembered chapter opens once its repository can be read

- **Given** a window reopened while its repository could not be read
- **When** the repository can be read again
- **Then** the remembered chapter shows

#### Scenario: A scope press keeps the tab

- **Given** a window open on a supplied tab
- **When** the reader picks another repository in its header
- **Then** the tab stays open on that repository

### Requirement: A review folder is not searched

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneUnifiedSearchTests.A_word_only_a_review_folder_holds]
```

The system SHALL leave a review folder's files out of every devbook search.

#### Scenario: A word only a review folder holds

- **Given** the review folder `defaults` holds the only file that mentions *retention*
- **When** the reader searches the repository for *retention*
- **Then** no result comes from `defaults`

## Rendered devbook documents

```meta
type: requirements
related: [.devbook/domain/devbook/features.md#rendered-devbook-documents]
```

### Requirement: Decision state is shown beside the status

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPanelsViewerSwitchesTests.Status_is_not_shown_while_devbook_status_is_off, seam:dotnet:Backlog.UI.Components.UnitTests.MetadataStatusHiddenTests.Findings_about_the_status_and_its_sign_off_go_with_it]
```

While [Devbook status](context.md#devbook-status) is on, the system SHALL show a domain chapter's decision and review state as one line beside its status, saying who decided and when, and never as fields among the chapter's metadata.

#### Scenario: An accepted chapter

- **Given** Devbook status is on
- **And** a domain chapter approved by `jobsc` and accepted by `ann`
- **When** the reader opens it
- **Then** the bar beside its status names who decided each and when
- **And** no approval or acceptance field is listed with its metadata

#### Scenario: Status switched off

- **Given** Devbook status is off
- **And** the same accepted domain chapter
- **When** the reader opens it in the domain panel
- **Then** neither its status nor the decision line is drawn
- **And** the approval and acceptance fields are still not listed with its metadata

### Requirement: A record's state is shown from the app's store

```meta
type: requirement
related: [.devbook/domain/devbook/domain.md#subject-state, .devbook/architecture/adr/0089-devbook-knowledge-where-it-is-read-from-indexed-and-annotated.md]
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.Arc42DevbookPanelTests.A_decision_records_state_is_drawn_read_only_from_the_store, integration:dotnet:Backlog.Desktop.UI.UnitTests.Arc42DevbookPanelTests.A_state_that_arrives_while_the_record_is_open_is_drawn, integration:dotnet:Backlog.Desktop.UI.UnitTests.Arc42DevbookPanelTests.With_the_status_display_off_no_record_state_is_drawn, integration:dotnet:Backlog.Desktop.UI.UnitTests.Arc42DevbookPanelTests.The_authored_status_reads_as_a_badge_and_nothing_writes_it, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPanelsReadOnlyBranchTests.The_arc42_panel_sets_a_debt_records_state_on_a_branch_and_writes_no_file, seam:dotnet:Backlog.UI.Components.UnitTests.MetadataSubjectStateTests.The_line_states_the_kind_who_and_when, seam:dotnet:Backlog.UI.Components.UnitTests.MetadataSubjectStateTests.A_subject_with_options_is_offered_where_the_status_cannot_be_edited, seam:dotnet:Backlog.UI.Components.UnitTests.MetadataSubjectStateTests.A_subject_with_no_options_is_shown_and_not_offered, seam:dotnet:Backlog.UI.Components.UnitTests.MetadataSubjectStateTests.With_the_status_hidden_the_subject_state_is_not_drawn]
```

While [Devbook status](context.md#devbook-status) is on, the system SHALL show a decision or debt record's state from the app's own store beside the record's name, saying who set it and when.

#### Scenario: A debt record on a branch

- **Given** Devbook status is on
- **And** a debt record under `architecture/tdr/` read from a branch snapshot
- **When** the reader picks `planned` as its state
- **Then** the record shows `planned` and *debt state set by You* on that day
- **And** no file of the snapshot changes

#### Scenario: A decision record

- **Given** Devbook status is on
- **And** an assistant set a decision record to `proposed`
- **And** a later pull request set it to `decided`
- **When** the reader opens it
- **Then** it shows `decided` with who set it and when
- **And** it offers no state to pick

#### Scenario: Status switched off

- **Given** Devbook status is off
- **And** a debt record whose state is `planned`
- **When** the reader opens it
- **Then** no state is drawn beside its name
- **And** the store still keeps `planned`

### Requirement: A decision record opens as its parts

```meta
type: requirement
related: [.devbook/domain/devbook/requirements.md#requirement-records-and-chapters-show-where-they-land-in-the-model, .devbook/domain/devbook/requirements.md#requirement-only-a-record-in-adr-or-tdr-carries-a-state]
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.Arc42DevbookPanelTests.A_decision_record_opens_as_its_parts, integration:dotnet:Backlog.Desktop.UI.UnitTests.Arc42DevbookPanelTests.A_chapter_that_is_no_decision_record_reads_as_before, integration:dotnet:Backlog.Desktop.UI.UnitTests.Arc42DevbookPanelTests.A_debt_record_reads_as_before, unit:dotnet:Backlog.Desktop.UI.UnitTests.DecisionRecordPartsTests.A_record_in_the_new_shape_reads_as_its_parts, unit:dotnet:Backlog.Desktop.UI.UnitTests.DecisionRecordPartsTests.A_legacy_record_reads_its_decision_as_the_choice_and_its_context_as_why, unit:dotnet:Backlog.Desktop.UI.UnitTests.DecisionRecordPartsTests.Why_wins_over_context_and_the_context_stays_reachable, unit:dotnet:Backlog.Desktop.UI.UnitTests.DecisionRecordPartsTests.An_alternatives_section_fills_rejected_when_there_is_none, unit:dotnet:Backlog.Desktop.UI.UnitTests.DecisionRecordPartsTests.An_open_proposal_is_read_with_its_candidate, unit:dotnet:Backlog.Desktop.UI.UnitTests.DecisionRecordPartsTests.Every_other_section_stays_reachable_in_order, unit:dotnet:Backlog.Desktop.UI.UnitTests.DecisionRecordPartsTests.A_guideline_and_a_legacy_layout_record_read_as_parts, integration:dotnet:Backlog.Desktop.UI.UnitTests.Arc42DevbookPanelTests.A_record_with_a_history_file, integration:dotnet:Backlog.Desktop.UI.UnitTests.Arc42DevbookPanelTests.A_record_without_a_history_file, integration:dotnet:Backlog.Desktop.UI.UnitTests.Arc42DevbookPanelTests.A_link_in_a_history_file_s_row, integration:dotnet:Backlog.Desktop.UI.UnitTests.Arc42DevbookPanelTests.Rejected_counts_its_alternatives, integration:dotnet:Backlog.Desktop.UI.UnitTests.Arc42DevbookPanelTests.A_table_in_a_part_is_drawn_in_its_place]
```

The system SHALL open a decision record in an `adr/` folder as its parts: the standing choice as the headline, Why, Rejected folded, Consequences, History newest first, an open proposal as a banner, and every other section folded.

#### Scenario: A decision record opens as its parts

- **Given** a decision record with an open proposal and three History rows
- **When** the reader opens it
- **Then** its standing choice reads as the headline
- **And** the proposal's candidate shows in a banner
- **And** History lists the newest row first
- **And** Rejected is folded

#### Scenario: A legacy record reads its decision as the choice and its context as why

- **Given** a decision record with only the legacy sections Status, Context, Decision
- **When** the reader opens it
- **Then** its Decision section reads as the headline
- **And** its Context reads as Why
- **And** its Status fills no part

#### Scenario: Why wins over context and the context stays reachable

- **Given** a decision record with both a Why and a Context section
- **When** the reader opens it
- **Then** Why holds the Why section
- **And** the Context section is folded among the other sections

#### Scenario: An alternatives section fills rejected when there is none

- **Given** a decision record with an "Alternatives considered" section and no Rejected section
- **When** the reader opens it
- **Then** Rejected holds the alternatives

#### Scenario: Rejected counts its alternatives

- **Given** a decision record whose Rejected section is a table with three rows under its header
- **When** the reader opens it
- **Then** the fold reads "Rejected (3)"

#### Scenario: A table in a part is drawn in its place

- **Given** a Why section with a table between two paragraphs
- **When** the reader opens the record
- **Then** the table shows between them, as a table
- **And** its rows have nothing to tick

#### Scenario: An open proposal is read with its candidate

- **Given** a decision record with an open Proposed section
- **When** the reader opens it
- **Then** the banner names the proposal's candidate choice
- **And** the standing choice stays the headline

#### Scenario: Every other section stays reachable in order

- **Given** a decision record with two sections no part claims
- **When** the reader opens it
- **Then** both show folded after the parts, in file order

#### Scenario: A guideline and a legacy layout record read as parts

- **Given** a record under `architecture/adr/guidelines/`
- **When** the reader opens it
- **Then** it opens as its parts

#### Scenario: A record with a history file

- **Given** a decision record with its own History section and a file under `architecture/adr/history/`
- **When** the reader opens the record
- **Then** History lists the file's rows, newest first
- **And** the section's rows are not shown

#### Scenario: A link in a history file's row

- **Given** a row of a history file links a chapter relative to that file
- **When** the reader follows the link from the record
- **Then** that chapter opens

#### Scenario: A record without a history file

- **Given** a decision record with its own History section and no history file
- **When** the reader opens it
- **Then** History lists the section's rows

#### Scenario: A chapter that is no decision record reads as before

- **Given** the building block view chapter
- **When** the reader opens it
- **Then** it reads as its Markdown
- **And** no Markdown toggle is offered

#### Scenario: A debt record reads as before

- **Given** a debt record under `architecture/tdr/`
- **When** the reader opens it
- **Then** it reads as before, not as parts
- **And** no Markdown toggle is offered

### Requirement: A consequence shows the debt it links

```meta
type: requirement
related: [.devbook/domain/devbook/domain.md#subject-state, .devbook/architecture/adr/0089-devbook-knowledge-where-it-is-read-from-indexed-and-annotated.md, .devbook/domain/devbook/requirements.md#requirement-a-records-state-is-shown-from-the-apps-store]
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.Arc42DevbookPanelTests.A_decision_record_opens_as_its_parts, unit:dotnet:Backlog.Desktop.UI.UnitTests.DecisionDebtBadgeTests.A_linked_debt_shows_its_severity_and_its_file_lifecycle, unit:dotnet:Backlog.Desktop.UI.UnitTests.DecisionDebtBadgeTests.The_stored_state_wins_over_the_file, unit:dotnet:Backlog.Desktop.UI.UnitTests.DecisionDebtBadgeTests.With_status_switched_off_no_state_is_drawn, unit:dotnet:Backlog.Desktop.UI.UnitTests.DecisionDebtBadgeTests.A_link_that_resolves_to_no_debt_record_has_no_badge, unit:dotnet:Backlog.Desktop.UI.UnitTests.DecisionRecordPartsTests.A_consequence_resolves_its_debt_link_to_a_repository_path, integration:dotnet:Backlog.Desktop.UI.UnitTests.Arc42DevbookPanelTests.A_debt_link_in_a_table_has_no_badge]
```

The system SHALL mark each bullet or paragraph under a decision record's Consequences that links a debt record with that debt's severity and, while [Devbook status](context.md#devbook-status) is on, its state from the app's store or else from the file.

#### Scenario: A linked debt shows its severity and its file lifecycle

- **Given** Devbook status is on
- **And** a consequence links a debt record of `high` severity whose file says `identified`
- **And** the store holds no state for that debt record
- **When** the reader opens the decision record
- **Then** the consequence shows *High* and *Identified*

#### Scenario: The stored state wins over the file

- **Given** Devbook status is on
- **And** the store holds `in-progress` for a linked debt record whose file says `identified`
- **When** the reader opens the decision record
- **Then** the consequence shows *In progress*

#### Scenario: With status switched off no state is drawn

- **Given** Devbook status is off
- **And** the store holds `resolved` for a linked debt record
- **When** the reader opens the decision record
- **Then** the consequence shows the debt's severity
- **And** no state is drawn

#### Scenario: A link that resolves to no debt record has no badge

- **Given** a consequence links a debt record that does not exist
- **When** the reader opens the decision record
- **Then** the consequence shows its link with no severity and no state

#### Scenario: A debt link in a table has no badge

- **Given** a Consequences table with a row that links a debt record
- **When** the reader opens the decision record
- **Then** the row shows its link with no severity and no state

### Requirement: The Markdown toggle holds for the panel session

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.Arc42DevbookPanelTests.The_raw_toggle_shows_the_markdown_and_holds_across_records]
```

The system SHALL offer a decision record's Markdown behind a Markdown toggle, and keep the reader's choice for every decision record the panel opens until the panel closes.

#### Scenario: The raw toggle shows the markdown and holds across records

- **Given** a decision record open as its parts
- **When** the reader presses Markdown
- **And** opens another decision record
- **Then** the second record reads as its Markdown, every section in file order
- **And** pressing Markdown again opens it as its parts

### Requirement: A decision record's remarks show in its parts

```meta
type: requirement
related: [.devbook/domain/devbook/domain.md#remark, .devbook/domain/devbook/requirements.md#remarks-on-a-chapter]
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.Arc42DevbookPanelTests.A_remark_on_a_decision_record_shows_in_its_parts, integration:dotnet:Backlog.Desktop.UI.UnitTests.Arc42DevbookPanelTests.A_remark_added_from_the_parts_view_keeps_its_passages_digest, unit:dotnet:Backlog.UI.Components.UnitTests.MarkdownRemarkedPassagesTests.A_remark_follows_its_passage_by_digest_after_an_edit_above_it, unit:dotnet:Backlog.UI.Components.UnitTests.MarkdownRemarkedPassagesTests.A_remark_whose_passage_is_gone_stays_an_orphan]
```

The system SHALL show each remark on a decision record in a Remarks part of its parts, beside the passage it was left on, and store a remark added there against that passage of the file.

#### Scenario: A remark on a decision record shows in its parts

- **Given** a decision record with the remark "Is this still true?"
- **When** the reader opens it
- **Then** the remark shows in its Remarks part
- **And** the reader can resolve it there

#### Scenario: A remark added from the parts view keeps its passage's digest

- **Given** a decision record with a remark on its first paragraph
- **When** the reader adds a second remark on that passage in the Remarks part
- **Then** the store keeps it against the same passage of the file, as the Markdown view would

#### Scenario: A remark follows its passage by digest after an edit above it

- **Given** a remark on a decision record's second paragraph
- **When** a paragraph is added above it
- **Then** the Remarks part shows the remark beside the same passage

#### Scenario: A remark whose passage is gone stays an orphan

- **Given** a remark whose passage was deleted from the decision record
- **When** the reader opens the record
- **Then** the Remarks part still shows the remark, as one whose passage changed

### Requirement: A remark starts from any passage a record's parts draw

```meta
type: requirement
related: [.devbook/domain/devbook/domain.md#remark, .devbook/domain/repositories/requirements.md#requirement-remarks-are-not-written-into-an-archived-devbook]
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.Arc42DevbookPanelTests.The_first_remark_on_a_record, integration:dotnet:Backlog.Desktop.UI.UnitTests.Arc42DevbookPanelTests.Words_selected_in_a_constraint, integration:dotnet:Backlog.Desktop.UI.UnitTests.Arc42DevbookPanelTests.Two_passages_with_the_same_text, integration:dotnet:Backlog.Desktop.UI.UnitTests.Arc42DevbookPanelTests.A_passage_that_cannot_be_placed_in_the_file, integration:dotnet:Backlog.Desktop.UI.UnitTests.Arc42DevbookPanelTests.An_archived_repository_s_record, integration:dotnet:Backlog.Desktop.UI.UnitTests.Arc42DevbookPanelTests.Each_block_a_record_s_parts_draw_has_one_comment_button, integration:dotnet:Backlog.Desktop.UI.UnitTests.Arc42DevbookPanelTests.Each_passage_is_stored_under_its_own_place_in_the_file, integration:dotnet:Backlog.Desktop.UI.UnitTests.Arc42DevbookPanelTests.A_row_from_a_history_file]
```

While its repository is not archived, the system SHALL offer a new remark on each passage a decision record's parts draw from the record's own file, and store it against that passage of the file.

#### Scenario: The first remark on a record

- **Given** a decision record with no remark
- **When** the reader presses the comment button on its headline
- **Then** the Remarks part opens a draft beside that passage
- **And** the store keeps it against the passage the Markdown view would

#### Scenario: Each block a record's parts draw has one comment button

- **Given** a decision record with no remark
- **When** the reader opens it
- **Then** each block its parts draw offers one comment button

#### Scenario: Each passage is stored under its own place in the file

- **Given** a decision record with no remark
- **When** the reader starts a remark on a passage
- **Then** the store keeps it under that passage's place in the file

#### Scenario: Words selected in a constraint

- **Given** the reader selected words in one Why constraint
- **When** they start a remark from the selection
- **Then** the draft shows those words as its quote
- **And** the constraint stays unticked

#### Scenario: Two passages with the same text

- **Given** a decision record that holds the same paragraph twice
- **When** the reader starts a remark on the second
- **Then** the store keeps it against the second

#### Scenario: A passage that cannot be placed in the file

- **Given** a passage whose place in the file is unknown
- **When** the reader opens the record
- **Then** that passage offers no remark

#### Scenario: A row from a history file

- **Given** a decision record whose History lists its history file's rows
- **When** the reader opens it
- **Then** those rows offer no remark

#### Scenario: An archived repository's record

- **Given** a decision record of an archived repository
- **When** the reader opens it
- **Then** its parts offer no new remark
- **And** its remarks still show

### Requirement: Another tool's state is carried as written

```meta
type: requirement
tests: [unit:dotnet:Backlog.UI.Components.UnitTests.MetadataReaderContractTests.An_extension_keeps_its_authors_casing_and_its_value_verbatim, unit:dotnet:Backlog.UI.Components.UnitTests.DevbookMetadataFindingsTests.Extension_keys_are_never_validated, seam:dotnet:Backlog.UI.Components.UnitTests.MetadataViewContractTests.A_plugin_s_own_key]
```

The system SHALL show every `ext.` key of a chapter's metadata with its key and value exactly as written, and report no finding about it.

#### Scenario: A plugin's own key

- **Given** a chapter whose metadata holds `ext.archify.layer: core`
- **When** the reader opens it
- **Then** the chapter lists `ext.archify.layer` with the value `core`, marked as another tool's
- **And** no finding is reported about it

### Requirement: The default branch's states are imported once

```meta
type: requirement
related: [.devbook/domain/devbook/domain.md#subject-state, .devbook/domain/devbook/domain.invariants.md#invariant-an-import-never-overwrites-a-state-the-store-holds]
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.DevbookImportWorkerTests.A_repository_is_imported_from_its_default_branch_and_marked, seam:dotnet:Backlog.Desktop.UI.UnitTests.DevbookImportWorkerTests.A_second_run_reads_nothing_writes_nothing_and_raises_no_changed, seam:dotnet:Backlog.Desktop.UI.UnitTests.DevbookImportWorkerTests.An_import_run_again_never_overwrites_what_the_stores_hold, seam:dotnet:Backlog.Desktop.UI.UnitTests.DevbookImportWorkerTests.When_the_default_branch_cannot_be_read_nothing_is_written_or_marked_and_the_next_run_retries, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookMarkdownImportTests.A_debt_record_imports_its_status, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookMarkdownImportTests.A_proposed_decision_record_is_planned_for_its_pull_request, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookMarkdownImportTests.An_accepted_proposal_keeps_its_authored_approval_and_acceptance]
```

The system SHALL import once the state each decision record, debt record and proposal has in a registered repository's default branch, and never over a state its store holds.

#### Scenario: A debt record planned in its file

- **Given** the default branch of `budgetbeheer` holds a debt record stating `planned`
- **And** the app's store holds no state for it
- **When** the app imports that devbook
- **Then** the store holds `planned`
- **And** it is set by `devbook import` when the file was added

#### Scenario: An accepted proposal

- **Given** the default branch holds a proposal stating `accepted`
- **And** its approval and acceptance are written by `jobsc`
- **When** the app imports the devbook
- **Then** the store holds the proposal `accepted`
- **And** it keeps `jobsc`'s approval and acceptance as the file states them

#### Scenario: A state moved on since

- **Given** the debt record was imported as `planned`
- **And** a person has since set it to `in-progress`
- **When** the import runs again on another device
- **Then** the record stays `in-progress`

#### Scenario: The default branch cannot be read

- **Given** the default branch of `budgetbeheer` cannot be read
- **When** the app imports its devbook
- **Then** nothing is written
- **And** the repository is not marked as imported
- **And** the next run tries again

### Requirement: Planning fields are not drawn

```meta
type: requirement
related: [.devbook/domain/devbook/domain.md#effort, .devbook/domain/devbook/domain.md#roadmap-contribution]
tests: [seam:dotnet:Backlog.UI.Components.UnitTests.MetadataViewTests.Issue_effort_roadmap_and_change_draw_no_row, seam:dotnet:Backlog.UI.Components.UnitTests.MetadataViewTests.A_block_stating_only_planning_fields_has_no_rows_to_draw, unit:dotnet:Backlog.UI.Components.UnitTests.MetadataReaderContractTests.Effort_roadmap_and_issue_are_still_parsed_for_the_readers_that_need_them]
```

The chapter view SHALL draw nothing for a chapter's `issue`, `effort`, `roadmap` or `change` field, while the app still reads the first three.

#### Scenario: A chapter that names its issue

- **Given** a chapter whose `meta` block states `issue: JSdotNet/Backlog#42`, `effort: 5`, `roadmap: [sync-service]` and `change: add-remark-kind`
- **When** the reader opens it
- **Then** no issue badge and no effort, roadmap or change row is drawn
- **And** its other fields are listed as before

### Requirement: A journey's run is read from the evidence branch first

```meta
type: requirement
related: [.devbook/domain/repositories/requirements.md#evidence-source]
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookScenarioStoreTests.A_run_on_the_evidence_ref_is_read_before_the_chapter_s_own, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookScenarioStoreTests.Without_the_evidence_ref_the_chapter_s_own_run_is_read, integration:dotnet:Backlog.Modules.Devbook.UnitTests.DevbookReferenceResolverTests.A_run_published_on_the_evidence_ref_is_read_before_the_chapter_s_own, integration:dotnet:Backlog.Modules.Devbook.UnitTests.DevbookReferenceResolverTests.Without_a_published_run_for_the_journey_the_chapter_s_own_run_answers, unit:dotnet:Backlog.Modules.Devbook.UnitTests.FileSystem.DevbookFolderSourceBranchTests.The_evidence_ref_is_fetched_on_demand_and_names_its_commit, unit:dotnet:Backlog.Modules.Devbook.UnitTests.FileSystem.DevbookFolderSourceBranchTests.A_repository_without_the_evidence_ref_has_no_evidence, unit:dotnet:Backlog.Modules.Devbook.UnitTests.FileSystem.DevbookFolderSourceBranchTests.Evidence_files_are_fetched_only_inside_the_evidence_and_only_when_missing, unit:dotnet:Backlog.Modules.Devbook.UnitTests.FileSystem.DevbookEvidenceTests.A_run_published_at_its_repository_path_is_the_journey_s]
```

The system SHALL read a journey's run and screenshots from the run the evidence branch publishes for it, falling back to the run beside the scenarios file when that branch holds none or does not exist.

#### Scenario: A run published on the evidence branch

Proved by: scenarios.md#the-scenarios-page-shows-the-published-run

#### Scenario: No run published for the journey

- **Given** `backlog`'s evidence branch holds runs of other journeys only
- **When** the reader opens `work/scenarios.md`
- **Then** the `guest-checkout` journey shows the run committed beside the scenarios file

#### Scenario: A repository without an evidence branch

- **Given** a repository whose evidence branch does not exist
- **When** the reader opens a scenarios file
- **Then** each journey shows the run committed beside the file
- **And** the pane is not reloaded for evidence

### Requirement: A screenshot from the evidence branch names its commit

```meta
type: requirement
tests: integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookScenarioStoreTests.A_run_on_the_evidence_ref_is_read_before_the_chapter_s_own
```

The system SHALL end the source line of a `scenario:` or `shot:` image on the evidence branch's short commit when the run it shows came from that branch.

#### Scenario: A shot from a published run

Proved by: scenarios.md#a-screenshot-names-the-evidence-commit-it-came-from

### Requirement: A written reading order is ignored

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookMenuReadingOrderTests.A_file_that_lists_an_order]
```

The system SHALL order an area's documents by the convention alone, each folder's introducing document first, then numbered chapters by number, the usual chapters in place and the rest by name, ignoring any order a file writes down.

#### Scenario: A file that lists an order

- **Given** a folder holding `02-b.md`, `01-a.md` and a file listing `02-b.md` before `01-a.md`
- **When** the reader opens the area
- **Then** `01-a.md` is listed before `02-b.md`

### Requirement: Proposals are decided in the Proposals tab

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookProposalDecisionTests.A_change_edited_after_approval]
```

The system SHALL list each change proposal in the Instructions area's Proposals tab with its state and who decided it and when, offer Approve and Accept, and show a decision at a fingerprint the change has since left as lapsed.

#### Scenario: A change edited after approval

- **Given** a proposal approved at one fingerprint
- **When** its change is edited and the reader opens the Proposals tab
- **Then** its approval reads as lapsed

### Requirement: A click demo shows with its page

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DomainViewDemoTests.A_page_s_own_demo]
```

The system SHALL show a bounded context's click demo with the page it pairs with, by its file name or a chapter's `demo` field, in a frame isolated from the app, with a chip for each place the chapter names.

#### Scenario: A page's own demo

- **Given** a context holding `features.md` and `features.demo.html`
- **When** the reader opens `features.md`
- **Then** the demo is offered on that page and on no other
- **And** while the `behaviour-view` switch is on, that page is the Behaviour row standing for it

### Requirement: A scenarios file's dot shows its worst journey

```meta
type: requirement
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.DevbookMenuTreeViewTests.One_journey_never_run]
```

The system SHALL mark a scenarios file in the menu with one dot reading the first of never run, stale and failed that any of its journeys is, and passed only when every journey passed.

#### Scenario: One journey never run

- **Given** a scenarios file whose journeys passed, failed and never ran
- **When** the menu is drawn
- **Then** its dot reads never run

### Requirement: A run that proved another signature is stale

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DomainViewFilePageTests.A_journey_edited_since_its_run]
```

The system SHALL show a journey's run as stale when the signature it proved differs from the journey as read now, or when the run proves no signature.

#### Scenario: A journey edited since its run

- **Given** a journey whose run passed
- **When** a part of the journey is reworded
- **Then** its run shows as stale

### Requirement: A reference to a part opens the journey there

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.HomeRepositoryScopeTests.A_part_from_a_task_s_checklist]
```

The system SHALL open a journey at the part a reference names, marked and scrolled into view, and keep the mark until the reader picks another chapter.

#### Scenario: A part from a task's checklist

- **Given** a task's acceptance checklist names a journey's third part
- **When** the reader presses it
- **Then** the journey opens with its third part marked and in view

### Requirement: A screenshot that cannot be drawn says why

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookScenarioImageSourcesTests.An_unknown_label]
```

The system SHALL show, in place of a `scenario:` or `shot:` image it cannot draw, that the scenarios file is missing, that the label is unknown with the file's labels listed, or that the run never captured it.

#### Scenario: An unknown label

- **Given** a chapter shows `scenario:work/scenarios.md#nope` and the file has the labels `board` and `card`
- **When** the chapter is drawn
- **Then** the image says `nope` is unknown and lists `board` and `card`

## Remarks on a chapter

```meta
type: requirements
related: [.devbook/domain/devbook/features.md#remarks-on-a-chapter]
```

### Requirement: A remark follows its passage

```meta
type: requirement
related: [.devbook/domain/devbook/domain.md#remark]
tests: [seam:dotnet:Backlog.UI.Components.UnitTests.MarkdownCommentAnchorTests.A_remark_follows_its_paragraph_when_the_chapter_grows_above_it, seam:dotnet:Backlog.UI.Components.UnitTests.MarkdownCommentAnchorTests.A_remark_follows_its_paragraph_when_the_chapter_shrinks_above_it, seam:dotnet:Backlog.UI.Components.UnitTests.MarkdownCommentAnchorTests.A_remark_survives_its_paragraph_being_rewrapped, seam:dotnet:Backlog.UI.Components.UnitTests.MarkdownCommentAnchorTests.A_repeated_passage_takes_the_copy_nearest_the_remembered_index, seam:dotnet:Backlog.UI.Components.UnitTests.MarkdownCommentAnchorTests.A_remark_without_a_digest_is_anchored_by_index_exactly_as_before]
```

The read view SHALL show a remark beside the passage it was left on after the chapter has changed above that passage.

#### Scenario: Paragraphs are added above the remarked passage

- **Given** a remark on the second paragraph of a chapter
- **When** two paragraphs are added above it and the reader opens the chapter again
- **Then** the remark shows beside the same passage, now the fourth paragraph

### Requirement: A remark whose passage has gone is never dropped

```meta
type: requirement
related: [.devbook/domain/devbook/domain.md#remark]
tests: [seam:dotnet:Backlog.UI.Components.UnitTests.MarkdownCommentAnchorTests.A_remark_whose_paragraph_was_deleted_shows_at_the_end, seam:dotnet:Backlog.UI.Components.UnitTests.MarkdownCommentAnchorTests.A_remark_whose_paragraph_changed_wording_shows_at_the_end, seam:dotnet:Backlog.UI.Components.UnitTests.MarkdownCommentTests.An_orphan_group_says_the_passage_changed_and_names_itself_by_it, seam:dotnet:Backlog.UI.Components.UnitTests.MarkdownCommentTests.An_orphan_group_tells_the_reader_what_they_can_do_with_a_remark, seam:dotnet:Backlog.UI.Components.UnitTests.MarkdownCommentMarginOrphanTests.An_orphan_stands_in_the_margin_level_with_the_block_it_last_named, seam:dotnet:Backlog.UI.Components.UnitTests.MarkdownCommentMarginOrphanTests.A_margin_orphan_carries_its_own_label_and_hint_and_is_described_by_both, seam:dotnet:Backlog.UI.Components.UnitTests.MarkdownCommentMarginOrphanTests.In_the_margin_nothing_is_left_for_the_group_at_the_end, seam:dotnet:Backlog.UI.Components.UnitTests.MarkdownCommentMarginOrphanTests.A_blocks_counter_counts_the_orphans_placed_beside_it_in_the_margin]
```

The read view SHALL keep a remark whose passage was deleted or reworded, labelled "Passage changed" at the chapter's end or beside its last block in the margin, and never move its stored anchor.

#### Scenario: The remarked paragraph is deleted, remarks inline

- **Given** a remark on a paragraph of a chapter read with remarks inline
- **When** that paragraph is deleted and the reader opens the chapter again
- **Then** the remark shows at the end of the chapter, under "Passage changed"

#### Scenario: The remarked paragraph is reworded, remarks in the margin

- **Given** a remark on the second paragraph, read with remarks in the margin
- **When** that paragraph is reworded
- **Then** the remark shows in the margin level with the second paragraph
- **And** it is marked "Passage changed" and approximate
- **And** the second paragraph's count includes it

### Requirement: Remarks in the margin never push the chapter apart

```meta
type: requirement
related: [.devbook/domain/devbook/domain.md#remark]
tests: [seam:dotnet:Backlog.UI.Components.UnitTests.MarkdownMarginNotesInteropTests.A_margin_view_is_handed_to_the_script_by_the_id_it_wears, seam:dotnet:Backlog.UI.Components.UnitTests.MarkdownMarginNotesInteropTests.Without_the_script_the_margin_still_renders_and_is_not_asked_again, seam:dotnet:Backlog.UI.Components.UnitTests.MarkdownCommentMarginOrphanTests.A_row_with_nothing_beside_it_draws_no_stack_to_take_the_pointer]
```

With remarks in the margin, the read view SHALL keep each block as tall as its own text, running extra remarks on down the margin without overlap and growing only the chapter's end.

#### Scenario: A paragraph with more remarks than it has lines

- **Given** a one-line paragraph with three remarks
- **And** two paragraphs with none after it
- **When** the chapter opens with remarks in the margin
- **Then** the next paragraph follows the first with no gap
- **And** the three remarks run on beside the paragraphs after it

### Requirement: Margin remarks stack under their block on a narrow window

```meta
type: requirement
related: [.devbook/domain/devbook/features.md#remarks-on-a-chapter, .devbook/domain/devbook/domain.md#remark]
tests: [e2e:dotnet:Backlog.EndToEndTests.DevbookRemarkNarrowTests.A_narrow_window]
```

Below the narrow breakpoint, the read view SHALL stack each block's margin remarks under that block.

#### Scenario: A narrow window

- **Given** a paragraph with two remarks read with remarks in the margin
- **When** the window is narrower than the breakpoint
- **Then** the two remarks stack under the paragraph

### Requirement: Open review notes are imported once as remarks

```meta
type: requirement
related: [.devbook/domain/devbook/domain.md#review-note, .devbook/domain/devbook/domain.invariants.md#invariant-an-import-never-overwrites-a-remark-the-store-holds]
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookMarkdownImportTests.An_open_fence_becomes_a_remark_anchored_to_the_block_above_it, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookMarkdownImportTests.A_question_keeps_its_kind_and_its_replies_fold_into_the_body, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookMarkdownImportTests.An_unknown_kind_reads_as_a_comment_and_a_resolved_fence_imports_nothing, seam:dotnet:Backlog.Desktop.UI.UnitTests.DevbookImportWorkerTests.A_repository_is_imported_from_its_default_branch_and_marked, seam:dotnet:Backlog.Desktop.UI.UnitTests.DevbookImportWorkerTests.A_second_run_reads_nothing_writes_nothing_and_raises_no_changed, unit:dotnet:Backlog.Modules.Devbook.UnitTests.RemarkNotificationStoreTests.An_imported_open_remark_is_written_and_raises_no_alert]
```

The system SHALL import each open review note on a registered repository's default branch once, as a remark of the same kind beside the passage the note follows, and SHALL import no resolved note.

#### Scenario: An open question with a reply

- **Given** `budgetbeheer`'s default branch holds an open `question` note by `jobsc` with one reply
- **When** the app imports that devbook
- **Then** a question remark by `jobsc` shows beside the note's paragraph
- **And** the reply shows below its body
- **And** no alert is raised

#### Scenario: A resolved note

- **Given** the default branch holds a resolved review note
- **When** the app imports the devbook
- **Then** no remark is added for it

#### Scenario: The next start

- **Given** the devbook of `budgetbeheer` has been imported on this device
- **When** the app starts again
- **Then** its default branch is not read again
- **And** no remark is added

### Requirement: A named branch's remarks show only on that branch

```meta
type: requirement
related: [.devbook/domain/devbook/domain.md#remark]
tests: [integration:dotnet:Backlog.Modules.Devbook.UnitTests.FileSystem.DevbookAnnotationStoreTests.List_answers_only_the_remarks_for_the_branch_asked, integration:dotnet:Backlog.Modules.Devbook.UnitTests.FileSystem.DevbookAnnotationStoreTests.A_remark_keeps_its_kind_and_branch_across_a_new_store, unit:dotnet:Backlog.Desktop.UI.UnitTests.SessionDevbookAnnotationStoreTests.A_remark_keeps_its_kind_and_is_listed_only_on_its_own_branch]
```

The read view SHALL show a remark left on a named branch only while that branch is read, and one left on the default branch only while that branch or the clone is read.

#### Scenario: Reading a feature branch

- **Given** a chapter with one remark left on the default branch and one left on `feature/remark-kinds`
- **When** the reader opens the chapter from `feature/remark-kinds`
- **Then** only the remark left on `feature/remark-kinds` shows
- **And** a new remark is kept under that branch

### Requirement: The menu marks a page that has remarks, open apart from resolved

```meta
type: requirement
related: [.devbook/domain/devbook/domain.md#remark, .devbook/design/interaction-guidelines.md#devbook-status-marks]
tests: [unit:dotnet:Backlog.Modules.Devbook.UnitTests.DevbookRemarkTallyTests.Open_and_resolved_remarks_are_counted_apart, unit:dotnet:Backlog.Modules.Devbook.UnitTests.DevbookRemarkTallyTests.A_draft_and_a_tombstone_count_as_neither, unit:dotnet:Backlog.Modules.Devbook.UnitTests.DevbookRemarkTallyTests.No_remarks_is_none, unit:dotnet:Backlog.Modules.Devbook.UnitTests.DevbookRemarkTallyTests.Two_tallies_add_up, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookMenuRemarksTests.A_section_row_is_asked_about_under_its_areas_folder, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookMenuRemarksTests.A_domain_unit_row_is_asked_about_its_file, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookMenuRemarksTests.A_review_folder_row_is_asked_about_under_the_review_folder, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookMenuRemarksTests.An_instructions_row_is_asked_about_as_it_is, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookMenuRemarksTests.A_brain_row_a_message_and_a_folder_that_is_no_page_are_asked_about_nothing, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookMenuRemarksTests.A_folder_whose_row_opens_its_own_page_is_asked_about_that_page, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookMenuRemarksTests.A_page_shows_its_open_and_resolved_remarks, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookMenuRemarksTests.Only_the_branch_being_read_counts, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookMenuRemarksTests.A_remark_left_through_the_relocated_folder_marks_the_row, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookMenuRemarksTests.A_review_folder_file_a_section_also_reads_shows_the_sections_remark, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookMenuRemarksTests.A_folder_with_an_open_remark_beneath_it_shows_the_summed_open_count, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookMenuRemarksTests.A_folder_with_only_resolved_remarks_beneath_it_shows_them_resolved, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookMenuRemarksTests.A_folder_with_nothing_beneath_it_shows_nothing, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookMenuRemarksTests.A_file_two_rows_open_counts_once_in_the_folder_above, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookMenuRemarksTests.A_brain_tree_is_never_marked, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookMenuRemarksTests.Paths_are_tallied_by_the_spelling_they_were_asked_in_and_unmarked_ones_are_left_out, seam:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneRemarkMarkTests.Pages_with_open_and_with_resolved_remarks_are_marked_apart_and_a_page_without_is_not, seam:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneRemarkMarkTests.A_folder_carries_the_mark_of_the_pages_beneath_it, seam:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneRemarkMarkTests.A_remark_left_after_the_menu_is_drawn_marks_its_page_and_resolving_it_quietens_the_mark, seam:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneRemarkMarkTests.A_parent_render_with_unchanged_parameters_does_not_read_the_store, seam:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneRemarkMarkTests.A_named_branch_shows_only_that_branchs_remarks, unit:dotnet:Backlog.Desktop.UI.UnitTests.Arc42SurfaceNavigationRemarkTests.A_chapter_with_open_remarks_carries_the_count_and_one_with_resolved_remarks_the_ring, unit:dotnet:Backlog.Desktop.UI.UnitTests.Arc42SurfaceNavigationRemarkTests.A_chapter_holding_a_list_carries_the_remarks_folded_under_it, unit:dotnet:Backlog.Desktop.UI.UnitTests.Arc42SurfaceNavigationRemarkTests.A_record_line_carries_its_own_remarks, unit:dotnet:Backlog.Desktop.UI.UnitTests.Arc42SurfaceNavigationRemarkTests.A_fold_standing_in_for_a_missing_chapter_says_its_lists_remarks]
```

The Devbook menu and the arc42 navigation SHALL mark each non-Brain row whose pages hold remarks on the branch read: the summed open count while any is open, else a resolved mark, kept current as remarks change.

#### Scenario: Open, resolved and none

- **Given** `05-building-block-view.md` has two open remarks and one resolved
- **And** `08-crosscutting-concepts.md` has one resolved remark
- **And** `09-architecture-decisions.md` has none
- **When** the reader opens the Devbook menu
- **Then** Building blocks shows "2"
- **And** Cross-cutting concepts shows the resolved mark
- **And** Architecture decisions shows no mark

#### Scenario: A folder rolls up

- **Given** one page in a folder has one open remark
- **And** another page in it has two open remarks
- **And** a third page in it has only resolved remarks
- **When** the folder is collapsed in the Devbook menu
- **Then** the folder row shows "3"

#### Scenario: Resolving the last open remark

- **Given** a page whose only open remark is shown as "1" in the Devbook menu
- **When** the reader resolves that remark
- **Then** the page row shows the resolved mark with no count
- **And** the menu was not reopened

### Requirement: The open count in the menu goes to the first open remark

```meta
type: requirement
related: [.devbook/domain/devbook/domain.md#remark, .devbook/design/interaction-guidelines.md#devbook-status-marks]
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookMenuRemarksTests.The_first_open_remarks_are_the_first_pages_in_menu_order_past_resolved_ones, seam:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneRemarkMarkTests.Pressing_a_pages_count_opens_it_as_written_at_its_open_remarks, seam:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneRemarkMarkTests.Pressing_a_folders_count_opens_the_first_page_beneath_it_with_an_open_remark, seam:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneRemarkMarkTests.Pressing_the_count_again_goes_to_the_remark_again, seam:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneRemarkMarkTests.Pressing_the_count_leaves_a_comparison_the_page_is_read_in, seam:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneRemarkMarkTests.A_page_with_only_resolved_remarks_has_no_count_to_press, unit:dotnet:Backlog.UI.Components.UnitTests.BacklogRevealHeadingScriptTests.The_first_drawn_of_the_named_remarks_is_scrolled_to_and_focused]
```

When the reader presses an open count in the Devbook menu of an area that shows remarks, the system SHALL open the first page at or beneath that row with an open remark, at its first one.

#### Scenario: A page's count

- **Given** a domain page with a resolved remark and, further down, an open one
- **When** the reader presses the page's count in the Devbook menu
- **Then** the page opens as written, scrolled to the open remark

#### Scenario: A folder's count

- **Given** a collapsed folder whose second page has the only open remark
- **When** the reader presses the folder's count
- **Then** the folder expands and its second page opens at that remark

### Requirement: A remark keeps the passage the reader selected

```meta
type: requirement
related: [.devbook/domain/devbook/domain.md#remark]
tests: [e2e:dotnet:Backlog.EndToEndTests.DevbookRemarkTests, unit:dotnet:Backlog.Modules.Devbook.UnitTests.DevbookAnnotationQuoteTests.A_selection_is_kept_as_one_trimmed_line, unit:dotnet:Backlog.Modules.Devbook.UnitTests.DevbookAnnotationQuoteTests.A_longer_selection_is_cut_to_the_limit_and_says_so, unit:dotnet:Backlog.Modules.Devbook.UnitTests.FileSystem.DevbookAnnotationStoreTests.A_remark_keeps_the_passage_selected_across_a_new_store_an_edit_and_a_resolve, unit:dotnet:Backlog.Modules.Devbook.UnitTests.FileSystem.DevbookAnnotationStoreTests.A_remark_with_no_words_selected_has_no_quote, unit:dotnet:Backlog.UI.Components.UnitTests.MarkdownCommentTests.The_selection_button_hands_the_selected_words_over_as_the_quote, unit:dotnet:Backlog.UI.Components.UnitTests.MarkdownCommentTests.The_corner_button_keeps_the_words_selected_in_its_block, unit:dotnet:Backlog.UI.Components.UnitTests.MarkdownCommentTests.A_remark_with_a_quote_shows_it_above_its_body_with_the_whole_on_the_title, unit:dotnet:Backlog.UI.Components.UnitTests.MarkdownCommentTests.A_remark_without_a_quote_draws_no_quote, unit:dotnet:Backlog.UI.Components.UnitTests.MarkdownCommentTests.An_orphan_in_the_end_group_keeps_its_quote, unit:dotnet:Backlog.UI.Components.UnitTests.MarkdownCommentMarginOrphanTests.A_margin_remark_and_a_margin_approximate_both_show_their_quote]
```

When a reader starts a remark with words selected in its block, the system SHALL keep up to 300 characters of them as the remark's quote and show it above the remark's body, also after the passage changes.

#### Scenario: Words selected in the block

- **Given** a reader selected "cannot hold a GitHub token safely" in the second paragraph
- **When** they press the selection's comment button and keep a remark
- **Then** the remark shows that quote above its body

#### Scenario: Nothing selected

- **Given** no text is selected in the chapter
- **When** the reader presses a paragraph's comment button and keeps a remark
- **Then** the remark shows its body with no quote above it

#### Scenario: The quoted passage is reworded

- **Given** a remark that quotes words from the second paragraph
- **When** that paragraph is reworded and the reader opens the chapter again
- **Then** the remark shows under "Passage changed" with its quote above its body

### Requirement: A tool's slug reads as a name

```meta
type: requirement
related: [.devbook/domain/devbook/domain.md#remark]
tests: [unit:dotnet:Backlog.UI.Components.UnitTests.MarkdownCommentAuthorTests.A_slug_reads_as_a_name, unit:dotnet:Backlog.UI.Components.UnitTests.MarkdownCommentAuthorTests.Anything_that_is_not_a_slug_stays_as_written, unit:dotnet:Backlog.UI.Components.UnitTests.MarkdownCommentAuthorTests.Only_a_slug_is_said_to_be_one, seam:dotnet:Backlog.UI.Components.UnitTests.MarkdownCommentTests.A_slug_author_reads_as_a_name_and_keeps_the_slug_on_its_title, seam:dotnet:Backlog.UI.Components.UnitTests.MarkdownCommentTests.A_plain_author_reads_as_written_with_no_title]
```

The read view SHALL show a remark's or reply's author as a name when it is a tool's slug, words without spaces joined by `/`, keeping the slug as the tooltip, and every other author exactly as written.

#### Scenario: A remark a tool left

- **Given** a remark by `claude/chapter-review`
- **When** the reader opens the chapter
- **Then** its author reads "Claude · chapter review"
- **And** the tooltip says `claude/chapter-review`

#### Scenario: A remark left on a machine

- **Given** a remark by `DEV-LAPTOP`
- **When** the reader opens the chapter
- **Then** its author reads "DEV-LAPTOP"
- **And** it has no tooltip

### Requirement: A remark's body is inline Markdown only

```meta
type: requirement
related: [.devbook/domain/devbook/domain.md#remark, .devbook/design/content-editing.md#inline-constructs, .devbook/design/content-editing.md#references-in-a-devbook-chapter]
tests: [seam:dotnet:Backlog.UI.Components.UnitTests.MarkdownCommentTests.A_remark_body_renders_its_inline_markdown, seam:dotnet:Backlog.UI.Components.UnitTests.MarkdownCommentTests.A_plain_body_reads_exactly_as_it_was_written, seam:dotnet:Backlog.UI.Components.UnitTests.MarkdownCommentTests.Markup_in_a_remark_body_stays_text, seam:dotnet:Backlog.UI.Components.UnitTests.MarkdownCommentTests.A_tag_in_a_remark_reads_as_typed, seam:dotnet:Backlog.UI.Components.UnitTests.MarkdownCommentTests.An_image_in_a_remark_shows_as_its_alt_text, seam:dotnet:Backlog.UI.Components.UnitTests.MarkdownCommentTests.A_link_in_a_remark_on_a_chapter_goes_where_the_chapters_own_link_goes, seam:dotnet:Backlog.UI.Components.UnitTests.MarkdownCommentThreadTests.A_reply_body_is_inline_markdown_with_its_lines_kept, seam:dotnet:Backlog.UI.Components.UnitTests.MarkdownCommentTests.A_remark_that_looks_like_a_list]
```

The read view SHALL draw a remark's or reply's body as inline Markdown with its line breaks kept, its links resolved as the chapter's own, an image as its alt text, and HTML, a list marker or `#word` as typed.

#### Scenario: A link in a remark

- **Given** a chapter that links to `domain.md`
- **And** a remark on it with the same link
- **When** the reader follows the link in the remark
- **Then** the chapter's own link's destination opens

#### Scenario: An image in a remark

- **Given** a remark that reads "Look: ![the diagram](https://example.test/d.png)"
- **When** the reader opens the chapter
- **Then** the remark reads "Look: the diagram"
- **And** no picture is drawn

#### Scenario: A remark that looks like a list

- **Given** a remark of two lines that each start with `-`
- **When** the reader opens the chapter
- **Then** it reads as those two lines, as typed

### Requirement: The person replies to a remark

```meta
type: requirement
related: [.devbook/domain/devbook/domain.md#remark, .devbook/design/interaction-guidelines.md#margin-remarks, .devbook/domain/repositories/requirements.md#requirement-remarks-are-not-written-into-an-archived-devbook]
tests: [seam:dotnet:Backlog.UI.Components.UnitTests.MarkdownCommentReplyTests.The_person_replies_to_an_open_remark, seam:dotnet:Backlog.UI.Components.UnitTests.MarkdownCommentReplyTests.The_person_replies_under_a_reply_from_an_agent_on_a_resolved_orphaned_remark, seam:dotnet:Backlog.UI.Components.UnitTests.MarkdownCommentReplyTests.Escape_or_an_empty_reply_raises_nothing, seam:dotnet:Backlog.UI.Components.UnitTests.MarkdownCommentReplyTests.Focus_leaving_the_reply_box_posts_nothing_and_keeps_the_draft, seam:dotnet:Backlog.UI.Components.UnitTests.MarkdownCommentReplyTests.Reply_is_offered_only_when_the_host_listens_and_never_on_a_draft, seam:dotnet:Backlog.UI.Components.UnitTests.FileViewFrontmatterTests.A_reply_below_the_frontmatter_reaches_the_host_with_the_remarks_id, seam:dotnet:Backlog.Desktop.UI.UnitTests.DevbookAnnotationCommentsTests.A_reply_posted_from_the_view_reads_back_as_the_last_reply_by_you, seam:dotnet:Backlog.Desktop.UI.UnitTests.DevbookAnnotationCommentsTests.A_reply_to_an_id_the_view_did_not_make_writes_nothing, integration:dotnet:Backlog.Desktop.UI.UnitTests.Arc42DevbookPanelTests.A_reply_shows_as_the_last_reply_by_you_and_the_remark_stays_resolved, integration:dotnet:Backlog.Desktop.UI.UnitTests.Arc42DevbookPanelTests.A_reply_from_a_decision_records_parts_is_stored_under_its_remark, integration:dotnet:Backlog.Desktop.UI.UnitTests.ReviewFolderDevbookTests.A_reply_on_a_review_folders_file_shows_as_the_last_reply_by_you, integration:dotnet:Backlog.Modules.Devbook.UnitTests.FileSystem.DevbookRemarkRepliesTests.A_reply_is_the_last_of_the_remarks_replies_by_its_author_at_a_utc_instant, integration:dotnet:Backlog.Modules.Devbook.UnitTests.FileSystem.DevbookRemarkRepliesTests.A_reply_keeps_the_earlier_replies_in_order_and_the_remark_as_it_was, integration:dotnet:Backlog.Modules.Devbook.UnitTests.FileSystem.DevbookRemarkRepliesTests.A_reply_with_nothing_said_writes_nothing, integration:dotnet:Backlog.Modules.Devbook.UnitTests.FileSystem.DevbookRemarkRepliesTests.A_reply_to_a_remark_the_store_does_not_hold_live_writes_nothing]
```

The read view SHALL offer Reply on every written remark, resolved or orphaned, and show the person's posted reply last among its replies, by "You", leaving the remark otherwise unchanged.

#### Scenario: The person replies to an open remark

- **Given** an open remark on a paragraph
- **When** the person presses its Reply
- **And** types "Agreed." and presses Enter
- **Then** "Agreed." shows as the remark's last reply, by "You"
- **And** the remark's own text is unchanged

#### Scenario: The person replies under a reply from an agent on a resolved orphaned remark

- **Given** a resolved remark whose paragraph was deleted
- **And** an agent's reply under it
- **When** the person replies "Still true."
- **Then** the reply shows under the agent's reply, by "You"
- **And** the remark stays resolved under "Passage changed"

#### Scenario: Escape or an empty reply raises nothing

- **Given** a remark with its reply box open
- **When** the person presses Escape or presses Enter on an empty box
- **Then** the box closes
- **And** no reply is posted
- **And** the remark is not deleted

#### Scenario: Focus leaving the reply box posts nothing and keeps the draft

- **Given** a remark's reply box holding "Half a thought"
- **When** the person clicks elsewhere in the chapter
- **Then** nothing is posted
- **And** the box stays open, holding "Half a thought"

## Review notes in a chapter

```meta
type: requirements
related: [.devbook/domain/devbook/features.md#review-notes-in-a-chapter]
```

### Requirement: A review note never travels as the chapter's content

```meta
type: requirement
related: [.devbook/domain/devbook/domain.md#review-note]
tests: [seam:dotnet:Backlog.Modules.Devbook.UnitTests.Mcp.DevbookToolsTests.An_ordinary_read_leaves_out_only_the_meta_and_annotation_fences, seam:dotnet:Backlog.Modules.Devbook.UnitTests.Mcp.PrivateFenceTests.An_annotation_fence_quoting_a_code_sample_is_cut_whole]
```

The system SHALL leave a chapter's review notes out of everything it hands on as the chapter's content: an assistant's ordinary read, the text it searches, and an excerpt.

#### Scenario: An assistant reads a chapter with an open question

- **Given** a chapter holding an open review note beside one of its paragraphs
- **When** an assistant reads the chapter without asking for its review state
- **Then** the answer holds the chapter's prose, diagrams and code listings
- **And** it holds no review note

## Sync verdicts beside a chapter

```meta
type: requirements
related: [.devbook/domain/devbook/features.md#sync-verdicts-beside-a-chapter]
```

### Requirement: A sweep replaces only the verdicts of the chapters it checked

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Sessions.UnitTests.DevbookSyncVerdictStoreTests.A_later_run_replaces_the_chapters_it_names_and_leaves_the_rest]
```

The system SHALL show beside a chapter the verdict of the latest sweep that checked it, and keep every other chapter's verdict when a sweep checks only some.

#### Scenario: A later sweep checks one of two chapters

- **Given** one sweep found `run-start` code-ahead and `run-finish` in conflict
- **When** a later sweep finds `run-start` aligned and says nothing about `run-finish`
- **Then** `run-start` shows aligned and `run-finish` still shows in conflict

### Requirement: A verdict keeps the sweep's word

```meta
type: requirement
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.DevbookSyncVerdictBadgeTests.A_word_outside_the_sweeps_vocabulary_keeps_its_spelling_and_wears_the_unknown_tone]
```

The system SHALL show a verdict in the sweep's own word, and show a word outside the sweep's vocabulary as written, flagged as unknown.

#### Scenario: A word the app does not know

- **Given** a sweep recorded the verdict `drifting` for a chapter
- **When** the reader opens the chapter
- **Then** its badge reads `drifting` in the unknown tone, not the tone of a known verdict

### Requirement: A rule chapter shows how far its proof reached

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookProofMarkTests.Each_traced_heading_carries_its_mark_beside_the_sync_verdict_badge, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookProofMarkTests.The_failing_flag_is_the_tooltip_and_leads_it, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookProofMarkTests.Each_traced_heading_carries_its_trace_flags_beside_the_mark_a_blocking_one_first, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookProofMarkTests.Requirement_invariant_and_quality_rows_of_the_document_are_marked]
```

The system SHALL show beside a requirement's, an invariant's or a quality scenario's heading the highest rung its proof reached in the trace table, and beside it each flag the trace raised, a blocking flag first.

#### Scenario: A requirement whose tests passed

Proved by: scenarios.md#a-requirement-shows-how-far-its-proof-reached

#### Scenario: A requirement whose test failed

- **Given** the trace flags a requirement's test `failed` and `name drift`
- **When** the reader opens the chapter
- **Then** its mark stops at `ran` in the fault tone
- **And** `failed` leads the flags beside it and its tooltip

### Requirement: A rule chapter folds its proof under it

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookProofFoldTests.A_traced_requirement_folds_its_tests_results_journey_and_verdict_under_it, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookProofFoldTests.The_fold_is_closed_until_the_reader_opens_it, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookProofFoldTests.A_quality_scenario_shows_its_value_against_its_budget, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookProofFoldTests.Only_a_rule_chapter_carries_a_fold, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookProofMarkTests.The_store_reads_the_manifest_beside_the_chosen_table]
```

The system SHALL fold under a rule chapter's heading a Proof holding its linked tests and results, its journey parts with run and screenshot, its proof verdict, and a quality scenario's value against its budget.

#### Scenario: A requirement proved through a journey

- **Given** `evidence/main` traces a requirement as passed and PROVEN through a journey part
- **When** the reader opens its Proof fold
- **Then** it reads "Proof from evidence/main"
- **And** it lists the test's result, the part's screenshot and PROVEN

#### Scenario: A quality scenario over its budget

- **Given** the manifest holds a failed `perf` item for a quality scenario measuring 412 ms against a 300 ms budget
- **When** the reader opens its Proof fold
- **Then** it reads 412 ms against a budget of 300 ms, failed

### Requirement: Without a trace the fold keeps the links and hides the ladder

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookProofFoldTests.Without_a_trace_the_run_committed_beside_scenarios_is_the_source_and_ran_passed_proven_are_hidden, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookProofFoldTests.Without_a_trace_or_a_run_the_fold_shows_the_links_and_the_checks_flags, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookProofFoldTests.A_trace_with_no_row_for_the_chapter_says_so_rather_than_that_there_is_no_trace, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookProofFoldTests.A_journey_the_catalog_does_not_hold_yet_raises_no_run_flag, seam:dotnet:Backlog.Desktop.UI.UnitTests.DevbookProofFoldTests.Without_a_trace_the_source_names_the_configured_ref_or_says_the_source_is_off]
```

The system SHALL, when no trace row speaks for a rule chapter, show in its Proof fold the chapter's links and own flags, the journey run committed beside `scenarios.md`, and no ran, passed or proven.

#### Scenario: The run committed beside scenarios.md

- **Given** an untraced requirement whose journey has a run committed beside `scenarios.md`
- **When** the reader opens its Proof fold
- **Then** it reads "Proof from the run committed beside scenarios.md"
- **And** it shows no proof mark and no result

#### Scenario: Nothing run yet

- **Given** an untraced, unrun requirement that links no test
- **And** the repository's evidence source is on
- **When** the reader opens its Proof fold
- **Then** it reads "No trace yet" and carries the flag `no test linked`

#### Scenario: The evidence source is off

- **Given** a repository whose evidence source is turned off
- **When** the reader opens an unrun requirement's Proof fold
- **Then** it reads "The evidence source is turned off"

### Requirement: No trace table, no mark

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookProofMarkTests.Without_a_trace_table_no_mark_is_drawn, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookProofMarkTests.A_repository_without_evidence_or_without_a_table_has_none]
```

The system SHALL show no proof mark beside any chapter of a repository whose evidence source holds no trace table.

#### Scenario: A repository that publishes no trace

- **Given** a repository whose evidence branch holds no `trace.json`
- **When** the reader opens a requirement that a sweep found aligned
- **Then** the heading shows the sync verdict badge and no proof mark

### Requirement: A verdict leads to where it is argued

```meta
type: requirement
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.DevbookSyncVerdictBadgeTests.A_conflict_with_an_issue]
```

The system SHALL open, from a chapter's verdict badge, the pull request or drift issue the sweep opened for that verdict.

#### Scenario: A conflict with an issue

- **Given** a chapter whose verdict is `conflict` and whose sweep opened a drift issue
- **When** the reader presses the badge
- **Then** the drift issue opens

## The Quality tab

```meta
type: requirements
related: [.devbook/domain/devbook/features.md#the-quality-tab]
```

### Requirement: Quality counts per boundary the claims that block the next level

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookQualityViewTests.The_menu_lists_Architecture_first_then_each_context_with_its_blocking_count, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBranchOverviewTests.The_Quality_tab_follows_the_folders_when_Domain_is_visible, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBranchOverviewTests.The_Quality_tab_is_absent_when_Domain_is_turned_off, unit:dotnet:Backlog.Modules.Devbook.UnitTests.DevbookQualityBoundaryTests.Architecture_comes_first_then_the_contexts_in_the_order_given, unit:dotnet:Backlog.Modules.Devbook.UnitTests.DevbookQualityBoundaryTests.A_claim_blocks_the_next_level_when_a_flag_blocks_from_it_or_below, unit:dotnet:Backlog.Modules.Devbook.UnitTests.DevbookQualityBoundaryTests.The_next_level_is_one_above_the_testing_level_and_never_above_guarded]
```

The system SHALL list on a repository's Quality tab Architecture first, then each bounded context, each with how many of its claims carry a flag that blocks the repository's next testing level.

#### Scenario: A context with two blocked claims

- **Given** a repository at testing level 1 whose `orders` context holds one requirement with no test and one linked only at unit
- **When** the reader opens the Quality tab
- **Then** it lists Architecture first and `orders` second
- **And** `orders` counts 2

#### Scenario: A repository with Domain turned off

- **Given** a repository whose Domain devbook folder is turned off and whose Architecture folder is on
- **When** the reader opens its Devbook
- **Then** no Quality tab is shown

### Requirement: A boundary opens on its summary

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookQualityViewTests.A_boundary_opens_on_its_blocking_count_kinds_by_level_shape_and_ladder, unit:dotnet:Backlog.Modules.Devbook.UnitTests.DevbookQualityKindLevelsTests.A_requirement_counts_at_its_highest_linked_level_and_unit_alone_is_below_its_level, unit:dotnet:Backlog.Modules.Devbook.UnitTests.DevbookQualityShapeTests.An_ice_cream_cone_wins_over_an_hourglass_and_repeat_proof, unit:dotnet:Backlog.Modules.Devbook.UnitTests.DevbookQualityLadderTests.Each_level_above_the_current_lists_the_flags_that_block_it_with_their_counts, integration:dotnet:Backlog.UI.Components.UnitTests.MetricBreakdownBarTests.A_marked_part_is_hatched_or_in_the_fault_tone_on_the_bar_and_its_swatch]
```

The system SHALL open a boundary on its blocking count, a bar per kind of claim by highest linked level with below-level parts hatched and untested ones in the fault tone, its shape, and the testing-level ladder.

#### Scenario: What blocks Traceable

- **Given** a level-1 boundary with one requirement linking no test, one linked only at unit
- **When** the reader opens it
- **Then** its bar hatches unit and shows "no test" in the fault tone
- **And** its ladder marks L2 Traceable next, blocked by both

### Requirement: A boundary lists its claims by what blocks them first

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookQualityViewTests.Claims_are_grouped_by_their_first_blocking_flag_each_row_with_its_parts_and_level_tagged_flags, unit:dotnet:Backlog.Modules.Devbook.UnitTests.DevbookQualityBoundaryTests.Claims_are_grouped_under_their_first_blocking_flag_in_blocks_from_order, unit:dotnet:Backlog.Modules.Devbook.UnitTests.DevbookQualityBoundaryTests.The_group_of_claims_nothing_blocks_names_no_flag_and_comes_last]
```

The system SHALL list a boundary's claims under the first flag that blocks each, one row a claim with its kind, title, level chips, proof mark and flags tagged with the level they block from.

#### Scenario: A requirement linked only at unit

- **Given** a requirement linked only at unit, flagged `wrong level` and `no run`
- **When** the reader opens its boundary
- **Then** its row stands under `wrong level`
- **And** it carries a `unit` chip and the flags `L2 · wrong level` and `L3 · no run`

### Requirement: A claim's proof is read on its chapter

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookQualityViewTests.A_claims_title_and_proof_link_open_its_chapter, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookQualityViewTests.A_claim_opened_from_Quality_opens_its_Proof_fold_and_every_other_stays_folded, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookQualityViewTests.A_fold_stays_folded_when_no_claim_was_opened, integration:dotnet:Backlog.Desktop.UI.UnitTests.DomainViewBehaviourPageTests.Opening_a_claim_from_Quality_with_the_behaviour_view_on]
```

The system SHALL open, from a claim's title or its "Proof on the chapter →" link, the claim's chapter with that chapter's Proof fold open, and give a claim no page of its own on the Quality tab.

#### Scenario: Opening a claim from Quality

- **Given** the Quality tab lists the requirement "Invoice follows payment"
- **When** the reader presses "Proof on the chapter →" on its row
- **Then** its requirements file opens as written at that heading
- **And** that requirement's Proof fold is open and every other is folded

#### Scenario: Opening a claim from Quality with the behaviour view on

- **Given** the behaviour view is on
- **When** the reader presses a claim's "Proof on the chapter →"
- **Then** its file opens as written
- **And** its Proof fold opens
- **And** Unit view | As written is drawn
- **When** the reader picks Unit view
- **Then** the Behaviour page opens

### Requirement: Without a trace Quality keeps the claims and their check flags

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookQualityViewTests.Without_a_trace_the_claims_keep_their_links_and_check_flags_and_hide_ran_passed_proven, unit:dotnet:Backlog.Modules.Devbook.UnitTests.DevbookQualityBoundaryTests.Without_a_trace_the_check_flags_alone_count_and_group, unit:dotnet:Backlog.Modules.Devbook.UnitTests.DevbookQualityLevelsTests.A_claim_with_no_link_and_no_journey_has_no_test_linked, unit:dotnet:Backlog.Modules.Devbook.UnitTests.DevbookQualityLevelsTests.A_quality_scenario_is_held_to_no_level_so_the_check_flags_none_of_its_links, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookQualityStoreTests.Without_a_trace_the_source_line_follows_the_repository_s_evidence_setting]
```

The system SHALL, when the repository's evidence branch holds no trace or its evidence source is off, list each claim with its linked levels and the flags the check raises on its chapter, and show no ran, passed or proven.

#### Scenario: A repository that publishes no trace

- **Given** a repository reading `evidence/release`, which holds no `trace.json`
- **When** the reader opens a context on the Quality tab
- **Then** it reads "No trace on evidence/release"
- **And** each row shows its linked levels and check flags
- **And** no row shows a proof mark

#### Scenario: A repository whose evidence source is off

- **Given** a repository whose evidence source is turned off
- **When** the reader opens a context on the Quality tab
- **Then** it reads "The evidence source is turned off"

## Choosing where the devbook is read from

```meta
type: requirements
related: [.devbook/domain/devbook/features.md#choosing-where-the-devbook-is-read-from]
```

> The source field is the local clone or a branch, read from GitHub (local ADR 0089 §3).

### Requirement: Typing narrows the sources

```meta
type: requirement
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.DevbookSourceSelectionTests.A_query_keeps_the_suggestions_containing_it_whatever_the_case, seam:dotnet:Backlog.Desktop.UI.UnitTests.DevbookSourceSelectionTests.A_blank_query_is_no_filter, seam:dotnet:Backlog.Desktop.UI.UnitTests.DevbookSourceSelectionTests.The_load_entry_survives_any_query_until_the_branches_are_in, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneSourceStatusTests.Typing_narrows_the_list_to_the_branches_that_match, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneSourceStatusTests.A_click_in_the_untouched_field_lists_every_source]
```

The system SHALL suggest, in the source field, the sources whose names contain the typed text in any case, and every source while the field is blank or untouched.

#### Scenario: Narrowing to a branch

- **Given** the branches of `backlog` are loaded, among them `claude/devbook-branch-search` and `main`
- **When** the reader types `BRANCH-search` into the source field
- **Then** `claude/devbook-branch-search` is suggested and `main` is not

### Requirement: Branches load once per session, in the background

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBranchOverviewTests.Opening_the_pane_loads_once_and_the_picker_and_tabs_ask_nothing_more, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBranchOverviewTests.The_list_says_the_branches_are_loading_while_the_first_load_runs, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBranchOverviewTests.While_a_refresh_runs_the_field_keeps_naming_the_source_read, seam:dotnet:Backlog.Desktop.UI.UnitTests.DevbookBranchOverviewTests.The_first_load_lists_compares_every_branch_and_checks_the_clone, seam:dotnet:Backlog.Desktop.UI.UnitTests.DevbookBranchOverviewTests.A_second_load_answers_from_the_first_and_asks_nothing, seam:dotnet:Backlog.Desktop.UI.UnitTests.DevbookBranchOverviewTests.Loads_asked_for_at_once_share_one, seam:dotnet:Backlog.Desktop.UI.UnitTests.DevbookBranchOverviewTests.One_caller_giving_up_does_not_cancel_the_shared_load, seam:dotnet:Backlog.Desktop.UI.UnitTests.DevbookBranchOverviewTests.A_refresh_loads_again, seam:dotnet:Backlog.Desktop.UI.UnitTests.DevbookBranchOverviewTests.A_load_that_runs_out_of_time_stops_the_comparisons_it_started, seam:dotnet:Backlog.Desktop.UI.UnitTests.DevbookSourceSelectionTests.The_load_entry_becomes_a_refresh_once_the_overview_is_in, seam:dotnet:Backlog.Desktop.UI.UnitTests.DevbookSourceSelectionTests.No_load_entry_is_offered_while_the_overview_loads, seam:dotnet:Backlog.Desktop.UI.UnitTests.DevbookSourceSelectionTests.Loading_branches_refreshes_the_overview, seam:dotnet:Backlog.Desktop.UI.UnitTests.DevbookSourceSelectionTests.While_the_overview_loads_the_suggestions_say_so_and_the_entry_names_nothing, seam:dotnet:Backlog.Desktop.UI.UnitTests.DevbookSourceSelectionTests.Loading_the_branches_does_not_change_what_is_current, integration:dotnet:Backlog.Desktop.UI.UnitTests.SettingsDevbookFolderStatusTests.After_a_refresh_the_source_select_is_rebuilt_on_the_source_read, unit:dotnet:Backlog.Infrastructure.GitHub.UnitTests.GitHubBranchCatalogTests.Branches_past_the_first_page_are_listed, unit:dotnet:Backlog.Infrastructure.GitHub.UnitTests.GitHubBranchCatalogTests.Listing_stops_at_the_ceiling, unit:dotnet:Backlog.Infrastructure.GitHub.UnitTests.GitHubBranchCatalogTests.Branch_heads_are_paged_to_the_same_ceiling]
```

The system SHALL load a repository's branches and the clone's currency once per app session, in the background, when the Devbook pane first opens on it, reusing that load until the reader refreshes.

#### Scenario: Reopening the picker asks nothing again

- **Given** the pane opened on `backlog` and its branches have loaded
- **When** the reader switches section tabs and opens the source field again
- **Then** GitHub is not asked for the branches again
- **And** the field suggests what the first load found

#### Scenario: A repository with many branches

- **Given** `backlog` has 1200 branches on GitHub and the pane reads its clone
- **When** the pane opens on `backlog`
- **Then** the first 1000 branches are compared and the pane still reads the clone

#### Scenario: The first load is still running

- **Given** the pane has just opened on `backlog` and its branches have not loaded yet
- **When** the reader opens the source field
- **Then** the list shows "Loading branches…"
- **And** picking it changes nothing

### Requirement: Only branches that change the devbook are suggested

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBranchOverviewTests.Only_branches_changing_the_devbook_are_offered, seam:dotnet:Backlog.Desktop.UI.UnitTests.DevbookSourceSelectionTests.Once_the_overview_is_in_only_branches_changing_the_devbook_are_listed, seam:dotnet:Backlog.Desktop.UI.UnitTests.DevbookSourceSelectionTests.The_configured_branch_is_listed_even_when_it_changes_no_devbook, seam:dotnet:Backlog.Desktop.UI.UnitTests.DevbookSourceSelectionTests.A_listed_branch_left_out_by_the_filter_still_means_itself, seam:dotnet:Backlog.Desktop.UI.UnitTests.DevbookBranchOverviewTests.A_branch_changes_the_sections_its_files_are_under_in_tab_order, seam:dotnet:Backlog.Desktop.UI.UnitTests.DevbookBranchOverviewTests.A_legacy_root_folder_counts_as_its_section, seam:dotnet:Backlog.Desktop.UI.UnitTests.DevbookBranchOverviewTests.A_folder_pointed_elsewhere_counts_as_its_section, seam:dotnet:Backlog.Desktop.UI.UnitTests.DevbookBranchOverviewTests.Code_and_instruction_files_change_no_section, seam:dotnet:Backlog.Desktop.UI.UnitTests.DevbookBranchOverviewTests.A_file_renamed_out_of_a_section_changed_it, seam:dotnet:Backlog.Desktop.UI.UnitTests.DevbookBranchOverviewTests.A_cut_short_file_list_with_no_devbook_file_may_change_it]
```

The system SHALL suggest, besides the configured branch, only branches whose diff against the default branch touches or may touch a devbook area other than the instructions, while still switching to any listed branch typed by name.

#### Scenario: A code-only branch

- **Given** `fix/build` changes only files under `src/` and `claude/branch-picker` changes `.devbook/domain/`
- **When** the reader opens the source field
- **Then** `claude/branch-picker` is suggested and `fix/build` is not
- **And** typing `fix/build` and pressing Enter switches to it

### Requirement: Each branch says what it changes and how far it is from the default branch

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBranchOverviewTests.A_branch_row_shows_a_glyph_for_each_section_it_changes_and_its_counts, seam:dotnet:Backlog.Desktop.UI.UnitTests.DevbookSourceSelectionTests.A_branch_row_carries_its_sections_and_counts, seam:dotnet:Backlog.Desktop.UI.UnitTests.DevbookSourceSelectionTests.Nothing_loaded_means_no_row, seam:dotnet:Backlog.Desktop.UI.UnitTests.DevbookBranchOverviewTests.Ahead_and_behind_come_from_the_comparison]
```

The system SHALL show on each suggested branch the glyph of every devbook area it changes in tab order, named for assistive technology, and its commits ahead of and behind the default branch once read.

#### Scenario: A branch changing two areas

- **Given** `claude/branch-picker` changes `.devbook/architecture/` and `.devbook/domain/`, is 3 commits ahead of `main` and 1 behind
- **When** the reader opens the source field
- **Then** its row shows the Architecture and Domain glyphs and `↑3 ↓1`, read out as "Changes Architecture", "Changes Domain", "3 ahead, 1 behind"

### Requirement: The clone says how far it is from its upstream

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBranchOverviewTests.The_clone_row_shows_its_counts_against_its_upstream, seam:dotnet:Backlog.Desktop.UI.UnitTests.DevbookSourceSelectionTests.The_clone_row_carries_its_counts_against_its_upstream, seam:dotnet:Backlog.Desktop.UI.UnitTests.DevbookSourceSelectionTests.A_clone_git_could_not_place_has_no_counts, seam:dotnet:Backlog.Desktop.UI.UnitTests.DevbookSourceSelectionTests.A_clone_with_no_upstream_has_no_counts, seam:dotnet:Backlog.Desktop.UI.UnitTests.DevbookBranchOverviewTests.A_repository_with_no_clone_is_not_checked_for_one, seam:dotnet:Backlog.Desktop.UI.UnitTests.DevbookBranchOverviewTests.Recording_the_clone_replaces_its_answer_and_keeps_the_branches, seam:dotnet:Backlog.Desktop.UI.UnitTests.DevbookBranchOverviewTests.A_clone_recorded_during_a_load_is_not_overwritten_by_that_loads_older_look, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBranchOverviewTests.Pulling_moves_the_clone_row_and_lists_no_branches_again]
```

The system SHALL show on the local clone's row its commits ahead of and behind its upstream, following its newest check or pull, and no counts when it tracks nothing or git cannot place it.

#### Scenario: A clone with no upstream

- **Given** the clone of `backlog` is on a branch that tracks nothing
- **When** the reader opens the source field
- **Then** the local clone row shows its name and no counts

### Requirement: A failed branch load leaves the known sources offered

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBranchOverviewTests.A_refused_load_says_why_and_the_picker_keeps_working, seam:dotnet:Backlog.Desktop.UI.UnitTests.DevbookSourceSelectionTests.A_refused_overview_keeps_the_default_the_clone_and_the_configured_branch, seam:dotnet:Backlog.Desktop.UI.UnitTests.DevbookBranchOverviewTests.A_listing_that_fails_comes_back_as_a_message, seam:dotnet:Backlog.Desktop.UI.UnitTests.DevbookBranchOverviewTests.A_comparison_that_fails_leaves_that_branch_out_and_nothing_else, seam:dotnet:Backlog.Desktop.UI.UnitTests.DevbookBranchOverviewTests.A_failed_load_is_not_retried_by_loading_again, seam:dotnet:Backlog.Desktop.UI.UnitTests.DevbookBranchOverviewTests.A_clone_check_that_fails_leaves_the_clone_unknown, seam:dotnet:Backlog.Desktop.UI.UnitTests.DevbookSourceSelectionTests.A_configured_branch_is_listed_even_when_nothing_was_loaded]
```

The system SHALL, when the branch listing is refused, say why beside the source field, keep offering the default branch, the clone and the configured branch, and not ask again until the reader refreshes.

#### Scenario: Opening the pane offline

- **Given** the machine is offline
- **When** the pane first opens on `backlog`
- **Then** the field says why the branches could not be read
- **And** it still offers `main`, the clone and the configured branch
- **And** reopening the pane does not ask GitHub again

### Requirement: A refused refresh keeps the branches last listed

```meta
type: requirement
related: [.devbook/domain/devbook/features.md#choosing-where-the-devbook-is-read-from]
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.DevbookSourceSelectionTests.A_refused_refresh_keeps_the_list_in, seam:dotnet:Backlog.Desktop.UI.UnitTests.DevbookBranchOverviewTests.A_refused_refresh_keeps_the_branches_the_last_load_listed]
```

The system SHALL keep suggesting the branches the last good load listed when a refresh of them is refused.

#### Scenario: A refused refresh keeps the list in

- **Given** the branches of `backlog` loaded earlier this session
- **When** the reader refreshes them while offline
- **Then** the field still suggests the branches the earlier load listed

### Requirement: The version control is offered only for the clone

```meta
type: requirement
related: [.devbook/domain/devbook/features.md#the-devbook-on-the-repositorys-latest-version]
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBranchOverviewTests.A_branch_shows_no_version_control, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBranchOverviewTests.A_clone_found_behind_warns_a_pull_is_needed_and_offers_it_without_a_check_first, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBranchOverviewTests.A_clone_found_behind_with_local_changes_warns_with_gits_reason, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBranchOverviewTests.A_clone_found_not_behind_says_nothing_on_opening, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBranchOverviewTests.The_warning_shows_before_the_branch_comparisons_land, seam:dotnet:Backlog.Desktop.UI.UnitTests.DevbookUpdateServiceTests.A_behind_clone_wears_the_warning_modifier_whether_or_not_a_pull_would_work, seam:dotnet:Backlog.Desktop.UI.UnitTests.DevbookBranchOverviewTests.The_clones_answer_is_handed_out_before_the_comparisons_land, seam:dotnet:Backlog.Desktop.UI.UnitTests.DevbookUpdateServiceTests.Only_a_scope_reading_its_clone_has_a_clone_to_update, seam:dotnet:Backlog.Desktop.UI.UnitTests.DevbookUpdateServiceTests.The_overviews_look_at_the_clone_is_the_state_a_check_would_give, seam:dotnet:Backlog.Desktop.UI.UnitTests.DevbookUpdateServiceTests.Nothing_loaded_seeds_nothing, seam:dotnet:Backlog.Desktop.UI.UnitTests.DevbookUpdateServiceTests.A_pull_leaves_the_overview_holding_the_clone_it_left]
```

The system SHALL show the version control only while the pane reads the local clone, warn as soon as the clone's check finds it behind, and pull only when the reader presses "Pull latest".

#### Scenario: A clone found behind on opening

- **Given** the clone of `backlog` is 2 commits behind its upstream
- **When** the pane opens on `backlog`
- **Then** a warning says the clone needs a pull
- **And** the version control offers "Pull latest" without "Check now" first
- **And** nothing is pulled

#### Scenario: A clone found behind with local changes on opening

- **Given** the clone of `backlog` is behind its upstream
- **And** it holds uncommitted edits
- **When** the pane opens on `backlog`
- **Then** a warning says a pull is needed
- **And** the reason to commit or discard the edits follows
- **And** "Pull latest" is not offered

#### Scenario: Reading a branch

- **Given** the pane reads the branch `main` of `backlog`
- **When** the reader looks under the area strip
- **Then** no version control is shown

### Requirement: A refresh reads the source again

```meta
type: requirement
related: [.devbook/domain/devbook/features.md#reading-the-devbook-again]
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneRefreshTests.Refreshing_lists_the_renamed_and_new_chapters_a_stale_index_hid, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneRefreshTests.Refreshing_from_any_tab_fetches_the_branch_and_rebuilds_its_index, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneRefreshTests.The_open_chapter_stays_open_when_it_still_exists, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneRefreshTests.A_refused_fetch_is_reported_and_keeps_what_is_on_screen, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneRefreshTests.A_fetch_refused_after_the_window_closed_is_still_reported, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneRefreshTests.A_press_while_a_refresh_runs_starts_no_second_one, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneRefreshTests.A_file_refused_after_the_fetch_is_reported_and_the_new_listing_is_read, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneRefreshTests.A_build_that_fails_is_reported_and_the_files_are_still_read_again, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneRefreshTests.What_a_refresh_said_goes_when_the_source_moves_elsewhere, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneRefreshTests.Refreshing_a_clone_indexes_it_again_and_fetches_nothing]
```

The system SHALL, when the reader refreshes, fetch the branch in view, prepare its chapters again and show them with the open chapter kept, and on a refused fetch say why and leave the screen as it is.

#### Scenario: Chapters renamed and added on the branch

- **Given** the pane lists the chapters of an earlier `main`
- **And** `main` has since renamed one chapter and added another
- **When** the reader refreshes
- **Then** the pane lists the renamed and the added chapter
- **And** the old name is gone

#### Scenario: Refreshing offline

- **Given** the machine is offline
- **When** the reader refreshes
- **Then** the pane says why the branch could not be read
- **And** the chapters on screen stay

#### Scenario: Refreshing a clone

- **Given** the pane reads the local clone
- **When** the reader refreshes
- **Then** the pane shows the clone's files as they stand
- **And** nothing is fetched or pulled

### Requirement: A typed branch is checked before it is refused

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneSourceStatusTests.Typing_a_branch_before_the_list_is_loaded_fetches_it_and_switches, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneSourceStatusTests.Typing_a_branch_the_list_lacks_asks_github_and_switches, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneSourceStatusTests.Typing_an_unknown_branch_says_so_and_leaves_the_source_alone, seam:dotnet:Backlog.Desktop.UI.UnitTests.DevbookSourceSelectionTests.A_branch_typed_in_another_case_means_the_branch_as_it_is_spelled, unit:dotnet:Backlog.Infrastructure.GitHub.UnitTests.GitHubBranchCatalogTests.A_branch_that_is_gone_resolves_to_null_rather_than_throwing]
```

The system SHALL ask GitHub for a branch the reader names that the loaded list lacks, switch to it when GitHub has it, and otherwise say there is no such branch and keep the source.

#### Scenario: A branch newer than the list

- **Given** the branch list of `backlog` was loaded before `feature/x` was pushed
- **When** the reader types `feature/x` and presses Enter
- **Then** the pane reads `feature/x`

#### Scenario: A branch GitHub does not have

- **Given** `backlog` has no branch `nope`
- **When** the reader types `nope` and presses Enter
- **Then** the pane says no branch named "nope" is in the repository and keeps reading the source it read

### Requirement: Leaving the field mid-search switches nothing

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneSourceStatusTests.Leaving_the_field_mid_search_fetches_nothing_and_switches_nothing, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneSourceStatusTests.Leaving_an_emptied_field_switches_nothing, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneSourceStatusTests.Entering_an_emptied_field_switches_nothing_and_fetches_nothing, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneSourceStatusTests.Leaving_the_field_on_a_named_source_switches_to_it, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneSourceStatusTests.Committing_the_source_already_read_says_nothing]
```

The system SHALL switch the source when the field is left only if its text names a source, and fetch nothing and switch nothing when it holds partial search text or nothing.

#### Scenario: Clicking away from a search

- **Given** the pane reads the clone of `backlog`
- **When** the reader types `devb` into the source field and clicks elsewhere
- **Then** nothing is fetched and the pane still reads the clone

### Requirement: Switching says what is read

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneSourceStatusTests.The_source_field_says_what_it_reads_in_its_tooltip, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneSourceStatusTests.Switching_to_a_branch_puts_the_snapshot_sentence_in_the_source_tooltip, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneSourceStatusTests.Switching_back_to_the_clone_puts_the_clone_sentence_in_the_source_tooltip, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneSourceStatusTests.A_refusal_on_a_branch_puts_the_branch_back_and_says_why_under_the_strip, seam:dotnet:Backlog.Desktop.UI.UnitTests.DevbookSourceSelectionTests.A_repository_reading_a_branch_says_so_and_says_it_is_read_only]
```

The system SHALL say in the source field's tooltip whether the pane reads the local clone, which can be edited, or a read-only branch snapshot.

#### Scenario: Switching to a branch

- **Given** the pane reads the clone of `backlog`
- **When** the reader switches the source to `main`
- **Then** the source field's tooltip says `main` is read as a read-only snapshot
- **And** the chapters cannot be edited

## Reviewing what a branch changed

```meta
type: requirements
related: [.devbook/domain/devbook/features.md#reviewing-what-a-branch-changed]
```

### Requirement: Only a branch can be reviewed

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBranchReviewTests.The_toggle_is_offered_for_a_branch_and_not_for_the_local_clone, seam:dotnet:Backlog.Desktop.UI.UnitTests.DevbookBranchReviewTests.A_branch_source_can_be_reviewed_and_the_local_clone_cannot, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBranchReviewTests.Switching_to_the_local_clone_closes_the_review, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBranchReviewTests.Moving_to_another_repository_closes_the_review, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBranchReviewTests.Closing_the_review_goes_back_to_the_chapters]
```

The system SHALL offer **Review changes** only while the pane reads a branch, and close the review when the source becomes the local clone or the pane moves to another repository.

#### Scenario: Back to the clone

- **Given** a review of the branch `feature/x` is open
- **When** the reader switches the source to the local clone
- **Then** the review closes
- **And** the chapters are shown
- **And** Review changes is not offered

### Requirement: The review lists the branch's own commits

```meta
type: requirement
tests: [unit:dotnet:Backlog.Infrastructure.GitHub.UnitTests.GitHubBranchComparisonTests.A_comparison_asks_for_the_three_dot_compare_of_the_two_refs, unit:dotnet:Backlog.Infrastructure.GitHub.UnitTests.GitHubBranchComparisonTests.A_comparison_carries_the_merge_base_and_how_far_apart_the_two_are, seam:dotnet:Backlog.Desktop.UI.UnitTests.DevbookBranchReviewTests.The_branch_is_compared_with_the_default_branch_by_their_heads, seam:dotnet:Backlog.Desktop.UI.UnitTests.DevbookBranchReviewTests.Commits_are_listed_newest_first_with_short_sha_subject_and_age, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBranchReviewTests.Opening_the_review_shows_the_branch_its_chapters_and_the_first_comparison]
```

The system SHALL list, in a branch review, the commits the branch holds that the default branch lacks, newest first with short SHA, subject and age, beside an entry for all the branch's changes against the default branch.

#### Scenario: Opening a review

- **Given** the pane reads `feature/x`, two commits ahead of `main`
- **When** the reader presses Review changes
- **Then** the review lists All changes vs main and the two commits, newest first

### Requirement: A commit is compared with its first parent, the branch with its merge base

```meta
type: requirement
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.DevbookBranchReviewTests.A_commit_is_compared_with_its_parent, unit:dotnet:Backlog.Infrastructure.GitHub.UnitTests.GitHubBranchComparisonTests.A_commit_is_read_against_its_first_parent, seam:dotnet:Backlog.Desktop.UI.UnitTests.DevbookBranchReviewTests.A_root_commit_adds_every_chapter_and_lists_no_parent_tree, seam:dotnet:Backlog.Desktop.UI.UnitTests.DevbookBranchReviewTests.Each_chapter_counts_what_moved_between_the_merge_base_and_the_branch, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBranchReviewTests.Choosing_a_commit_lists_the_chapters_that_commit_changed]
```

The system SHALL compare a chosen commit with its first parent, and the whole branch with its merge base on the default branch.

#### Scenario: Choosing a commit

- **Given** a review of `feature/x` is open
- **When** the reader chooses a commit that edited `domain/devbook/features.md`
- **Then** the chapters listed are the ones that commit changed against its first parent

### Requirement: Changed chapters are listed and other files counted

```meta
type: requirement
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.DevbookBranchReviewTests.The_whole_branch_lists_its_devbook_chapters_and_counts_the_rest, seam:dotnet:Backlog.Desktop.UI.UnitTests.DevbookBranchReviewTests.A_folder_pointed_elsewhere_is_where_its_chapters_are_looked_for, seam:dotnet:Backlog.Desktop.UI.UnitTests.DevbookBranchReviewTests.A_chapter_renamed_out_of_the_devbook_reads_as_removed]
```

The system SHALL list the devbook chapters a chosen change touched and count every other file it touched as "+N other files not shown".

#### Scenario: Code beside a chapter

- **Given** a commit changed one devbook chapter and three source files
- **When** the reader chooses it
- **Then** one chapter is listed and the review reads +3 other files not shown

### Requirement: A chapter is compared section by section

```meta
type: requirement
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.DevbookBranchReviewTests.A_chosen_chapter_is_compared_section_by_section, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBranchReviewTests.Choosing_a_chapter_compares_it, seam:dotnet:Backlog.Desktop.UI.UnitTests.DevbookBranchReviewTests.A_chapter_the_scope_does_not_hold_is_an_error]
```

The system SHALL show a chosen chapter's before and after compared section by section.

#### Scenario: Choosing a chapter

- **Given** a commit edited one section of `features.md`
- **When** the reader chooses `features.md` in the review
- **Then** the comparison shows that section changed and the others unchanged

### Requirement: A renamed heading is one changed section

```meta
type: requirement
related: [.devbook/architecture/05-building-block-view.md#content-editing]
tests: [seam:dotnet:Backlog.UI.Components.UnitTests.MarkdownCompareViewTests.A_renamed_heading_shows_both_texts_and_only_one_of_them_is_a_heading, unit:dotnet:Backlog.UI.Components.UnitTests.MarkdownCompareTests.A_renamed_heading_is_one_changed_section_and_its_body_stays_unchanged, unit:dotnet:Backlog.UI.Components.UnitTests.MarkdownCompareTests.A_renamed_heading_with_a_rewritten_body_is_still_one_changed_section, unit:dotnet:Backlog.UI.Components.UnitTests.MarkdownCompareTests.An_unrelated_heading_with_an_unrelated_body_is_a_removal_and_an_addition, unit:dotnet:Backlog.UI.Components.UnitTests.MarkdownCompareTests.A_heading_that_changed_level_is_a_removal_and_an_addition, unit:dotnet:Backlog.UI.Components.UnitTests.MarkdownCompareTests.A_rename_under_one_parent_does_not_match_a_heading_under_another, unit:dotnet:Backlog.UI.Components.UnitTests.MarkdownCompareTests.Two_empty_headings_in_the_same_slot_read_as_a_rename]
```

The comparison SHALL show an unmatched heading and the one in its place under the same parent as one changed section, when they share a level and their texts or own bodies are at least half alike.

#### Scenario: A heading is renamed

- **Given** a commit that renames `## Setup` to `## Installation`
- **When** the reader compares the chapter
- **Then** one section shows as changed, with both headings
- **And** its untouched paragraphs show as unchanged

#### Scenario: A section makes way for an unrelated one

- **Given** a commit that replaces a section with an unrelated one
- **When** the reader compares the chapter
- **Then** the old section shows as removed
- **And** the new one shows as added

#### Scenario: Two empty sections in the same place

- **Given** a commit that replaces an empty section with an unrelated empty one
- **When** the reader compares the chapter
- **Then** it reads as one renamed section

#### Scenario: A heading changes level

- **Given** a commit that turns `## Setup` into `### Setup`
- **When** the reader compares the chapter
- **Then** it shows as a removed section
- **And** as an added one

### Requirement: A partial or refused answer is said

```meta
type: requirement
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.DevbookBranchReviewTests.A_truncated_commit_list_says_how_many_are_shown, seam:dotnet:Backlog.Desktop.UI.UnitTests.DevbookBranchReviewTests.A_full_file_list_says_chapters_may_be_missing, seam:dotnet:Backlog.Desktop.UI.UnitTests.DevbookBranchReviewTests.A_cut_short_earlier_tree_says_a_chapter_may_read_as_new, unit:dotnet:Backlog.Infrastructure.GitHub.UnitTests.GitHubBranchComparisonTests.A_comparison_with_more_commits_than_listed_says_it_is_truncated, unit:dotnet:Backlog.Infrastructure.GitHub.UnitTests.GitHubBranchComparisonTests.A_full_file_list_says_it_may_be_cut_short, seam:dotnet:Backlog.Desktop.UI.UnitTests.DevbookBranchReviewTests.A_branch_that_is_gone_is_said_rather_than_thrown, seam:dotnet:Backlog.Desktop.UI.UnitTests.DevbookBranchReviewTests.A_refused_comparison_is_said_rather_than_thrown, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBranchReviewTests.What_github_refused_is_said_in_place_of_the_review]
```

The system SHALL say in the review when GitHub listed only part of a change's commits or files, and show what GitHub refused in place of the review rather than failing.

#### Scenario: A long branch

- **Given** `feature/x` holds more commits than GitHub lists in one comparison
- **When** the reader opens its review
- **Then** the review says how many of the commits are shown

## C4 zoom navigation

```meta
type: requirements
related: [.devbook/domain/devbook/features.md#c4-zoom-navigation]
```

> No switch gates these (local ADR 0090 §1). Each has its cases written
> inline until a journey proves it.

### Requirement: The architecture panel is always the architecture surface

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.C4DevbookPanelTests.The_pane_is_one_surface_rather_than_tabs, integration:dotnet:Backlog.Desktop.UI.UnitTests.C4DevbookPanelTests.The_surface_opens_on_the_context_view_and_its_hint_is_dismissed_per_user, integration:dotnet:Backlog.Desktop.UI.UnitTests.Arc42SurfaceTests.The_surface_opens_on_the_model_with_the_header_the_bar_and_the_left_navigation, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneChapterNavigationTests.The_architecture_section_has_no_menu_of_the_pane_and_opens_the_chapter_in_the_surface, seam:dotnet:Backlog.UI.Components.UnitTests.C4ZoomExplorerTests.It_opens_on_the_system_context_view_with_the_hint_naming_the_ways_to_move, seam:dotnet:Backlog.UI.Components.UnitTests.C4ZoomExplorerTests.A_reader_who_dismissed_the_hint_sees_the_view_alone, integration:dotnet:Backlog.Desktop.UI.UnitTests.C4DevbookPanelTests.With_no_workspace_on_disk_the_surface_is_the_chapters_alone]
```

The system SHALL show the architecture panel as one surface, opening on the System context view when the repository has a C4 model and on its chapters alone when it has none.

#### Scenario: A model to draw

Proved by: scenarios.md#the-surface-opens-on-the-system-context

#### Scenario: No model to draw

- **Given** the repository has no C4 model
- **When** the reader opens the architecture panel
- **Then** the surface shows its chapters alone, with no picture

#### Scenario: First opening

- **Given** the reader has never opened the surface
- **When** they open it
- **Then** it shows the System context view and a hint naming zoom in, zoom out, jump and sideways

#### Scenario: The hint once dismissed

- **Given** the reader dismissed the hint
- **When** they open the surface again
- **Then** the System context view shows with no hint

### Requirement: The zoom bar names each level's element

```meta
type: requirement
tests: [unit:dotnet:Backlog.UI.Components.UnitTests.C4ZoomNavigationTests, seam:dotnet:Backlog.UI.Components.UnitTests.C4ZoomExplorerTests.The_bar_rings_the_current_step_and_greys_the_steps_waiting_on_a_selection, seam:dotnet:Backlog.UI.Components.UnitTests.C4ZoomExplorerTests.The_also_links_open_the_landscape_dynamic_and_deployment_views]
```

The system SHALL head the surface with a zoom bar of Context, Containers, Components and Code, each naming its level's element or greyed until one is selected, with Landscape, Dynamic and Deployment beside it under "Also".

#### Scenario: On the context view

- **Given** the surface shows the System context view of Prompt Backlog
- **When** nothing is selected
- **Then** the bar reads 1 Context Prompt Backlog, 2 Containers Prompt Backlog, 3 Components greyed "pick a container" and 4 Code greyed "pick a component"

#### Scenario: A container selected

Proved by: scenarios.md#a-selected-container-names-its-components-step

#### Scenario: The supplementary views

- **Given** the surface is open on any level
- **When** the reader looks beside the zoom bar
- **Then** Landscape, Dynamic and Deployment are offered under "Also" and none of them is a numbered step

### Requirement: Zooming moves one level and keeps the selection

```meta
type: requirement
tests: [seam:dotnet:Backlog.UI.Components.UnitTests.C4ZoomExplorerTests.Zooming_into_the_system_opens_its_containers, seam:dotnet:Backlog.UI.Components.UnitTests.C4ZoomExplorerTests.Selecting_a_container_fills_step_three_which_then_opens_its_components, seam:dotnet:Backlog.UI.Components.UnitTests.C4ZoomExplorerTests.Backspace_out_of_the_components_opens_the_containers_with_that_container_selected, seam:dotnet:Backlog.UI.Components.UnitTests.C4ZoomExplorerTests.An_earlier_step_zooms_out_with_the_element_zoomed_out_of_selected, seam:dotnet:Backlog.UI.Components.UnitTests.C4ZoomExplorerTests.Step_two_from_the_code_level_opens_the_containers_with_the_container_selected, seam:dotnet:Backlog.UI.Components.UnitTests.C4ZoomExplorerTests.Zooming_into_an_element_with_nothing_deeper_selects_it_and_opens_nothing, seam:dotnet:Backlog.UI.Components.UnitTests.C4ZoomExplorerTests.Only_cards_with_a_deeper_view_carry_a_zoom_in_chip]
```

The system SHALL zoom into a drillable element by double-click, its "Zoom in" chip or Enter, and out by an earlier bar step or Backspace, keeping the element zoomed out of selected.

#### Scenario: Zoom in by double-click

Proved by: scenarios.md#zooming-in-opens-the-containers

#### Scenario: Zoom in by keyboard

Proved by: scenarios.md#enter-opens-the-containers-components

#### Scenario: Zoom out keeps the selection

Proved by: scenarios.md#zooming-out-keeps-the-container-selected

#### Scenario: Zoom out from the bar

- **Given** the Code view of the Devbook component is open
- **When** the reader picks step 2 Containers in the zoom bar
- **Then** the Containers view opens with Desktop App selected

#### Scenario: Keys outside the diagram

- **Given** the surface is open and the find field has focus
- **When** the reader presses Backspace or Enter
- **Then** the field takes the key and the view does not change

#### Scenario: An element with no deeper view

- **Given** the Containers view shows Cloud Database, which has no components view
- **When** the reader double-clicks it
- **Then** it is selected
- **And** no view opens
- **And** it shows no Zoom in chip

### Requirement: A selected element opens its inspector

```meta
type: requirement
tests: [seam:dotnet:Backlog.UI.Components.UnitTests.C4ElementInspectorTests, unit:dotnet:Backlog.Desktop.UI.UnitTests.C4ElementInspectionTests, integration:dotnet:Backlog.Desktop.UI.UnitTests.C4DevbookPanelTests.The_surface_inspector_lists_the_records_and_opens_one_in_the_surface]
```

The system SHALL show for the selected element its kind, description and technology, the arc42 chapters, ADRs and TDRs that document or name it, each opening on the surface, and zoom-in only when a deeper view exists.

#### Scenario: A container with records

- **Given** the Containers view is open
- **When** the reader selects Desktop App
- **Then** the inspector reads Container, its description and .NET MAUI Blazor Hybrid
- **And** it lists the arc42 chapters, ADRs and TDRs that name it
- **And** it offers to open its components

#### Scenario: Debt on a component of the container

- **Given** one TDR names the Devbook component of Desktop App and none names Desktop App
- **When** the reader selects Desktop App on the Containers view
- **Then** the Technical debt section lists that TDR marked "On component Devbook"

#### Scenario: A chapter of another folder against the view

- **Given** the views map lists the domain's context map against the Containers view
- **When** the reader selects Desktop App
- **Then** "Documented in arc42" lists the arc42 chapters only

#### Scenario: An element with nothing deeper

- **Given** the Containers view is open
- **When** the reader selects Cloud Database
- **Then** the inspector shows its kind, description and technology and offers no zoom-in button

#### Scenario: An element no record names

- **Given** the Containers view is open and no ADR or TDR names Cloud Database
- **When** the reader selects Cloud Database
- **Then** the Decisions and Technical debt sections each say that nothing names it

#### Scenario: Opening a record

- **Given** Desktop App is selected and its inspector lists a proposed ADR
- **When** the reader picks that ADR
- **Then** the ADR opens on the surface beside the decision log, in place of the view

### Requirement: An overlay counts the records on each card

```meta
type: requirement
tests: [seam:dotnet:Backlog.UI.Components.UnitTests.C4RecordOverlayTests]
```

The system SHALL offer an overlay of None, Decisions and Debt that counts on each card the ADRs or open TDRs naming it, and while Debt is chosen shows unnamed open TDRs in a cross-cutting tray.

#### Scenario: Decisions

- **Given** the Containers view is open with the overlay at None
- **When** the reader chooses Decisions
- **Then** each card named by an ADR shows its count of ADRs
- **And** no card shows a TDR count

#### Scenario: Debt with a cross-cutting record

- **Given** one TDR names the Devbook component and two TDRs name no element
- **When** the reader chooses Debt on the Components view of Desktop App
- **Then** the Devbook card reads 1 TDR on the error surface and the cross-cutting tray lists the other two

#### Scenario: Records below the view

- **Given** one ADR names only the Shell component of Desktop App
- **When** the reader chooses Decisions on the Containers view
- **Then** no card counts that ADR
- **And** the line under the diagram says 1 ADR links only to elements below it

### Requirement: Code is drawn from the source on demand

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.C4DevbookCodeTests, seam:dotnet:Backlog.UI.Components.UnitTests.C4CodeViewTests, unit:dotnet:Backlog.UI.Components.UnitTests.C4CodeLensTests, seam:dotnet:Backlog.UI.Components.UnitTests.C4ZoomExplorerTests.Zooming_into_a_component_with_code_opens_its_code_level, seam:dotnet:Backlog.UI.Components.UnitTests.C4ZoomExplorerTests.Opening_the_code_level_again_reads_it_again, seam:dotnet:Backlog.UI.Components.UnitTests.C4ZoomExplorerTests.A_component_without_code_keeps_step_four_grey, seam:dotnet:Backlog.UI.Components.UnitTests.C4ZoomExplorerTests.Only_a_component_with_code_carries_a_zoom_in_chip]
```

The system SHALL draw a component's Code level when opened, from the source in the folders its building block's `code` names, never from an authored diagram, through a Domain, Application or Everything lens.

#### Scenario: A component with a code link

- **Given** `building-blocks/devbook.md` names `src/Modules/Devbook/Backlog.Modules.Devbook` in `code` for the Devbook component
- **When** the reader zooms into Devbook
- **Then** the Code view lists that project's types with their members, read from the source as it is now

#### Scenario: The lens it opens on

- **Given** a component with an aggregate root, an entity or a value object
- **And** another with none
- **When** the reader opens each Code level
- **Then** the first opens on the Domain lens at its first root's tab
- **And** the second opens on Application

#### Scenario: The source changed

- **Given** a public type was added to `Backlog.Modules.Devbook` since the last look
- **When** the reader opens Devbook's Code view again on the lens and tab holding it
- **Then** the new type is shown
- **And** a non-public or nested type shows under the All detail

#### Scenario: A component with no code link

- **Given** the Inbox component has no code link
- **When** the reader selects it
- **Then** step 4 stays greyed and Inbox shows no Zoom in chip

### Requirement: The Domain lens has a tab per aggregate root

```meta
type: requirement
related: [.devbook/architecture/adr/0090-devbook-views-c4-zoom-and-the-domain-view.md#3-the-code-level-is-syntax-trees-only]
tests: [unit:dotnet:Backlog.UI.Components.UnitTests.C4CodeLensTests.The_domain_lens_has_a_tab_per_root_then_shared_then_unowned, unit:dotnet:Backlog.UI.Components.UnitTests.C4CodeLensTests.A_root_tab_draws_what_the_root_holds_and_stubs_other_roots_and_shared_types, unit:dotnet:Backlog.UI.Components.UnitTests.C4CodeLensTests.Roots_that_share_a_name_are_titled_with_their_namespace, seam:dotnet:Backlog.UI.Components.UnitTests.C4CodeViewTests.The_domain_lens_has_a_tab_per_root_then_shared_then_unowned, seam:dotnet:Backlog.UI.Components.UnitTests.C4CodeViewTests.Another_root_is_a_stub_drawn_by_name]
```

The Domain lens SHALL give each aggregate root a tab that draws what the root holds through fields, properties and positional parameters, directly or through what it holds, and another root or a shared type by name alone.

#### Scenario: A root that holds another root

- **Given** the root `Order` holds `OrderLine`
- **And** it holds the root `Customer`
- **When** the reader opens Order's tab
- **Then** `OrderLine` is drawn in full
- **And** `Customer` is drawn by name alone

#### Scenario: Two roots with one name

- **Given** two roots named `Order` in different namespaces
- **When** the reader opens the Domain lens
- **Then** each tab's title carries its namespace

### Requirement: What no single root owns is Shared or Unowned

```meta
type: requirement
related: [.devbook/architecture/adr/0090-devbook-views-c4-zoom-and-the-domain-view.md#3-the-code-level-is-syntax-trees-only]
tests: [unit:dotnet:Backlog.UI.Components.UnitTests.C4CodeLensTests.The_domain_lens_has_a_tab_per_root_then_shared_then_unowned, unit:dotnet:Backlog.UI.Components.UnitTests.C4CodeLensTests.A_root_tab_draws_what_the_root_holds_and_stubs_other_roots_and_shared_types, unit:dotnet:Backlog.UI.Components.UnitTests.C4CodeLensTests.A_domain_without_shared_or_unowned_types_has_neither_tab, seam:dotnet:Backlog.UI.Components.UnitTests.C4CodeViewTests.The_domain_lens_has_a_tab_per_root_then_shared_then_unowned]
```

The Domain lens SHALL draw types that two or more roots hold on a Shared tab, and entities and value objects no root holds, with what only they hold, on an Unowned tab, omitting an empty tab.

#### Scenario: A value object two roots hold

- **Given** the roots `Order` and `Customer` both hold `Money`
- **When** the reader opens the Domain lens
- **Then** `Money` is drawn in full on Shared

#### Scenario: A value object no root holds

- **Given** no root holds the value object `Coupon`
- **When** the reader opens the Domain lens
- **Then** `Coupon` is drawn on Unowned

### Requirement: The Application lens has a tab per namespace

```meta
type: requirement
related: [.devbook/architecture/adr/0090-devbook-views-c4-zoom-and-the-domain-view.md#3-the-code-level-is-syntax-trees-only]
tests: [unit:dotnet:Backlog.UI.Components.UnitTests.C4CodeLensTests.The_application_lens_has_a_tab_per_namespace, unit:dotnet:Backlog.UI.Components.UnitTests.C4CodeLensTests.A_namespace_that_is_the_shared_one_is_titled_by_its_last_segment, seam:dotnet:Backlog.UI.Components.UnitTests.C4CodeViewTests.The_application_lens_has_a_tab_per_namespace]
```

The Application lens SHALL draw the types the Domain lens leaves out in one tab per namespace, titled without the part every namespace shown shares but always with its last segment.

#### Scenario: Two namespaces

- **Given** a component with types in `Shop.Application` and `Shop.Infrastructure`
- **When** the reader opens the Application lens
- **Then** the tabs are Application and Infrastructure

#### Scenario: A namespace inside another

- **Given** a component with types in `Shop.Orders` and `Shop.Orders.Placing`
- **When** the reader opens the Application lens
- **Then** the tabs are Orders and Orders.Placing

### Requirement: A lens draws only inheriting and holding as arrows

```meta
type: requirement
related: [.devbook/architecture/adr/0090-devbook-views-c4-zoom-and-the-domain-view.md#3-the-code-level-is-syntax-trees-only]
tests: [unit:dotnet:Backlog.UI.Components.UnitTests.C4CodeLensTests.Only_holds_and_inherits_are_arrows_and_none_ends_on_an_enum, unit:dotnet:Backlog.UI.Components.UnitTests.C4CodeLensTests.A_use_not_drawn_is_counted_on_the_badge_with_the_names_it_stands_for, unit:dotnet:Backlog.UI.Components.UnitTests.C4CodeLensTests.A_use_across_namespaces_is_counted_on_the_badge, unit:dotnet:Backlog.UI.Components.UnitTests.C4CodeLensTests.A_badge_counts_only_the_types_the_detail_draws, unit:dotnet:Backlog.UI.Components.UnitTests.C4CodeLensTests.Everything_at_the_all_detail_is_every_type_and_every_use, seam:dotnet:Backlog.UI.Components.UnitTests.C4CodeViewTests.A_badge_counts_the_uses_not_drawn_and_names_them, seam:dotnet:Backlog.UI.Components.UnitTests.C4CodeViewTests.Everything_is_opt_in_and_draws_every_use]
```

In the Domain and Application lenses, a type drawn in full SHALL have arrows only to the non-enum types on its tab that it inherits from or holds, and a badge that counts and names the others it uses.

#### Scenario: A held enum

- **Given** `Order` holds the enum `Status`
- **When** the reader opens Order's tab
- **Then** no arrow runs to `Status`
- **And** the badge on `Order` counts it

#### Scenario: A type used in a method

- **Given** a method of `Order` takes `Clock`
- **When** the reader opens Order's tab
- **Then** the badge on `Order` names `Clock` in its tooltip

#### Scenario: Everything

- **Given** a component with types that use each other
- **When** the reader opens the Everything lens
- **Then** every use is an arrow

### Requirement: The supplementary views move in their own way

```meta
type: requirement
tests: [seam:dotnet:Backlog.UI.Components.UnitTests.C4DynamicPlaybackTests, seam:dotnet:Backlog.UI.Components.UnitTests.C4ZoomDeploymentTests, seam:dotnet:Backlog.UI.Components.UnitTests.C4GroupBandExplorerTests.The_zoom_tab_draws_the_groups_as_bands]
```

The system SHALL play a dynamic view one step at a time, switch a deployment view between environments, show a selected deployment node's details and containers, and draw the landscape's groups as bands.

#### Scenario: Stepping a dynamic view

- **Given** the dynamic view "Capture → issue" shows step 3 of 5
- **When** the reader steps forward
- **Then** step 4 is drawn as the current step and the other steps are drawn as not current

#### Scenario: Another environment

- **Given** the Local machine deployment view is open
- **When** the reader opens the dashed Azure door
- **Then** the deployment view switches to the Azure environment

#### Scenario: A deployment node

- **Given** the Local machine deployment view is open
- **When** the reader selects the MSIX package node
- **Then** the inspector shows its description and MSIX
- **And** it lists Desktop App as the container it runs
- **And** Show in containers selects Desktop App on the Containers view

#### Scenario: Landscape groups

- **Given** the DSL groups its external systems as Capture sources, Work tracking and Operations
- **When** the reader opens Landscape
- **Then** each group is drawn as a band holding its systems

### Requirement: Records and chapters show where they land in the model

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.Arc42SurfaceTests.Decisions_opens_the_decisions_chapter_beside_the_decision_log_and_a_record_shows_where_it_lands, integration:dotnet:Backlog.Desktop.UI.UnitTests.Arc42SurfaceTests.A_chapter_opens_inside_the_surface_with_its_list_and_its_links_and_Back_returns_to_the_model, integration:dotnet:Backlog.Desktop.UI.UnitTests.Arc42SurfaceTests.An_embedded_view_opens_in_the_picture_and_says_the_C4_model, integration:dotnet:Backlog.Desktop.UI.UnitTests.Arc42DevbookPanelTests.A_decision_record_marks_what_it_decides_and_touches, integration:dotnet:Backlog.Desktop.UI.UnitTests.Arc42DevbookPanelTests.A_decision_record_shows_its_decision_chain, integration:dotnet:Backlog.Desktop.UI.UnitTests.C4ChapterViewsTests.A_fence_that_disagrees_with_the_model_lists_what_each_has_alone]
```

The system SHALL show beside an ADR or TDR on the surface where it lands on the container view and its decision chain, and draw each view an arc42 chapter documents, flagging where its fence and the model disagree.

#### Scenario: A decision record

- **Given** ADR 0087 names Cloud Service and Cloud Database
- **When** the reader opens ADR 0087 on the surface
- **Then** a container view beside it marks the elements it decides and touches
- **And** its chain shows what it builds on and what builds on it

#### Scenario: A chapter that embeds its view

- **Given** chapter 05 embeds the Containers view as `![…](c4:container-view)`
- **When** the reader opens chapter 05 on the surface
- **Then** the Containers view is drawn where the embed sits
- **And** nothing is flagged

#### Scenario: A chapter and the model disagree

- **Given** a chapter section mapped to the Containers view
- **And** its C4 mermaid fence holds Attachments, which the model lacks
- **When** the reader opens it on the surface
- **Then** the Containers view is drawn under it
- **And** it flags Attachments as missing from the model

### Requirement: The decision log filters by status

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.Arc42SurfaceTests.A_record_with_no_status]
```

The system SHALL head the decision log with an All, Accepted and Proposed filter, each with its count, Accepted keeping the decisions in force and every record that states no status.

#### Scenario: A record with no status

- **Given** three decisions, one proposed, one accepted and one stating no status
- **When** the reader picks Accepted
- **Then** two decisions are listed
- **And** the filter reads Accepted 2

## Technology view

```meta
type: requirements
related: [.devbook/domain/devbook/features.md#technology-view]
```

> The agreed design is the artifact <https://claude.ai/artifact/D5xzbYTojBsrWQwaN89QBK>.

### Requirement: Five views replace the Atlas and Layers tabs

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.TechnologyDevbookPanelTests.Opening_the_Technology_area]
```

The system SHALL show the Technology area as five views, Overview, Dependencies, Complexity, Clusters and Type lenses, switched from one tab bar, with no Atlas or Layers tab.

#### Scenario: Opening the Technology area

- **Given** a repository whose devbook has a technology folder
- **When** the reader opens the Technology area
- **Then** one tab bar offers Overview, Dependencies, Complexity, Clusters and Type lenses
- **And** neither an Atlas nor a Layers tab is offered

### Requirement: The selection is shared across the views

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.TechnologyViewTests.From_Overview_to_Dependencies, integration:dotnet:Backlog.Desktop.UI.UnitTests.TechnologyViewTests.From_Clusters_back_to_Overview]
```

The system SHALL keep the technology selected in one Technology view selected when the reader switches to another.

#### Scenario: From Overview to Dependencies

- **Given** ASP.NET Core is selected in Overview
- **When** the reader switches to Dependencies
- **Then** Dependencies shows ASP.NET Core in focus

#### Scenario: From Clusters back to Overview

- **Given** the reader picked Playwright in Clusters
- **When** the reader switches to Overview
- **Then** the inspector shows Playwright

### Requirement: Used by counts the direct users

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.TechnologyViewTests.A_technology_three_others_sit_on, integration:dotnet:Backlog.Desktop.UI.UnitTests.TechnologyViewTests.A_leaf]
```

The system SHALL show as a technology's Used by the number of technologies whose `depends-on` names it.

#### Scenario: A technology three others sit on

- **Given** Razor Components, Blazor Server and ASP.NET Core are the only technologies whose `depends-on` names C# Language
- **When** the reader selects C# Language
- **Then** Used by reads 3

#### Scenario: A leaf

- **Given** no technology's `depends-on` names Playwright
- **When** the reader selects Playwright
- **Then** Used by reads 0 and the inspector says nothing depends on it

### Requirement: Breaks if it changes counts the users transitively

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.TechnologyViewTests.A_user_reached_two_ways]
```

The system SHALL show as a technology's Breaks if it changes the number of technologies that reach it through `depends-on` at any distance, each counted once.

#### Scenario: A user reached two ways

- **Given** Blazor Server depends on Razor Components and on ASP.NET Core
- **And** Razor Components depends on ASP.NET Core
- **And** nothing else depends on any of them
- **When** the reader selects ASP.NET Core
- **Then** Breaks if it changes reads 2

### Requirement: Rests on counts the depends-on transitively

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.TechnologyViewTests.A_framework_three_deep, integration:dotnet:Backlog.Desktop.UI.UnitTests.TechnologyViewTests.A_foundation]
```

The system SHALL show as a technology's Rests on the number of technologies it reaches through `depends-on` at any distance, each counted once.

#### Scenario: A framework three deep

- **Given** Razor Components depends on ASP.NET Core and C# Language
- **And** ASP.NET Core depends on .NET Runtime and C# Language
- **And** C# Language depends on .NET Runtime
- **When** the reader selects Razor Components
- **Then** Rests on reads 3

#### Scenario: A foundation

- **Given** .NET Runtime declares no `depends-on`
- **When** the reader selects .NET Runtime
- **Then** Rests on reads 0 and the inspector says it sits on nothing

### Requirement: Depth is the longest chain to a foundation

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.TechnologyViewTests.The_longest_of_two_paths]
```

The system SHALL show as a technology's Depth the number of hops in the longest `depends-on` chain from it to a technology with no `depends-on`.

#### Scenario: The longest of two paths

- **Given** ASP.NET Core depends on .NET Runtime directly and through C# Language
- **When** the reader selects ASP.NET Core
- **Then** Depth reads 2

### Requirement: Complexity is rests on plus depth, banded

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.TechnologyViewTests.Low, integration:dotnet:Backlog.Desktop.UI.UnitTests.TechnologyViewTests.Medium_at_the_lower_edge, integration:dotnet:Backlog.Desktop.UI.UnitTests.TechnologyViewTests.High_at_the_lower_edge]
```

The system SHALL show as a technology's Complexity its Rests on plus its Depth, banded Low below 6, Medium from 6 to 9 and High from 10.

#### Scenario: Low

- **Given** ASP.NET Core rests on 2 technologies at a depth of 2
- **When** the reader selects ASP.NET Core
- **Then** Complexity reads 4, Low

#### Scenario: Medium at the lower edge

- **Given** Razor Components rests on 3 technologies at a depth of 3
- **When** the reader selects Razor Components
- **Then** Complexity reads 6, Medium

#### Scenario: High at the lower edge

- **Given** a technology rests on 6 technologies at a depth of 4
- **When** the reader selects it
- **Then** Complexity reads 10, High

### Requirement: Colour follows the type family

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.TechnologyViewTests.Two_types_of_one_family, integration:dotnet:Backlog.Desktop.UI.UnitTests.TechnologyViewTests.Two_families]
```

The system SHALL colour each technology in the Technology views by its type's family: framework; platform; runtime; language and package; library, tool and plugin; skill; agent, service and format; protocol.

#### Scenario: Two types of one family

- **Given** a technology of type `tool` and one of type `plugin`
- **When** the reader opens Clusters
- **Then** both are drawn in the colour of the library, tool and plugin family

#### Scenario: Two families

- **Given** a technology of type `skill` and one of type `agent`
- **When** the reader opens Clusters
- **Then** they are drawn in two different colours

### Requirement: A technology not yet adopted is drawn hollow

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.TechnologyViewTests.A_candidate_beside_an_adopted_choice]
```

The system SHALL draw a technology whose status is not `adopted` hollow in every Technology view that draws it, and an `adopted` one filled.

#### Scenario: A candidate beside an adopted choice

- **Given** Background Workers is `candidate` and .NET Runtime is `adopted`
- **When** the reader opens Clusters
- **Then** Background Workers is drawn hollow and .NET Runtime filled

### Requirement: The inspector opens on status, sits on and used by

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.TechnologyInspectorTests.A_package, integration:dotnet:Backlog.Desktop.UI.UnitTests.TechnologyInspectorTests.A_type_with_no_section_of_its_own]
```

The system SHALL open the inspector of every selected technology, whatever its type, on its status, what it sits on and what uses it, with the section its type chooses below them.

#### Scenario: A package

- **Given** the reader selects a technology of type `package`
- **When** the inspector opens
- **Then** it shows status, sits on and used by first
- **And** the package section follows below them

#### Scenario: A type with no section of its own

- **Given** the reader selects a technology of type `protocol`
- **When** the inspector opens
- **Then** it shows status, sits on and used by

### Requirement: A lens shows only what the chapter and the graph record

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.TechnologyViewTests.A_package_with_a_version, integration:dotnet:Backlog.Desktop.UI.UnitTests.TechnologyViewTests.A_package_with_no_version, integration:dotnet:Backlog.Desktop.UI.UnitTests.TechnologyViewTests.Alternatives]
```

The system SHALL fill a type lens only from the technology chapter's metadata and the graph, and leave out each fact the chapter does not record.

#### Scenario: A package with a version

- **Given** a package chapter declares `version: "2.2.0"`
- **When** the reader opens its lens
- **Then** the lens shows version 2.2.0

#### Scenario: A package with no version

- **Given** a package chapter declares no `version`
- **When** the reader opens its lens
- **Then** the lens shows no version line, neither empty nor a placeholder

#### Scenario: Alternatives

- **Given** the GitHub CLI chapter declares `alternatives: ["Octokit.NET", "raw REST calls"]`
- **When** the reader opens its lens
- **Then** the lens names Octokit.NET and raw REST calls as the alternatives

### Requirement: Status is changed from the inspector

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.TechnologyViewTests.Adopting_a_trial, integration:dotnet:Backlog.Desktop.UI.UnitTests.TechnologyViewTests.A_source_that_cannot_be_written]
```

The system SHALL let the reader change a technology's status from the inspector and write the new status into that technology's chapter in its layer file, as the chapter's `rating`.

#### Scenario: Adopting a trial

- **Given** Azure Cosmos DB is `trial` in `.devbook/tech/cloud.md`
- **When** the reader sets its status to `adopted` in the inspector
- **Then** the Azure Cosmos DB chapter in `cloud.md` reads `rating: adopted`
- **And** the views draw it filled

#### Scenario: A source that cannot be written

- **Given** the pane reads a branch snapshot
- **When** the reader opens the inspector
- **Then** the status is shown and cannot be changed

### Requirement: Every drawn technology is a button

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.TechnologyClustersViewTests.A_dot_on_All_layers_is_a_button_that_selects_its_technology_and_opens_its_layer]
```

The system SHALL draw each technology on the Clusters map and the Complexity scatter as a button that selects it.

#### Scenario: Pressing a point

- **Given** the reader opens Complexity
- **When** the reader presses the point for .NET Runtime
- **Then** .NET Runtime is selected

#### Scenario: Tabbing to a technology

- **Given** the reader opens a layer in Clusters
- **When** the reader tabs to one of its technologies and presses Enter
- **Then** that technology is selected

#### Scenario: A dot on All layers

- **Given** the reader opens Clusters on All layers
- **When** the reader moves to bUnit's dot in the Testing cluster and presses Enter
- **Then** bUnit is selected

### Requirement: Every pointer view has a list companion

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.TechnologyViewTests.Selecting_from_the_companion, integration:dotnet:Backlog.Desktop.UI.UnitTests.TechnologyViewTests.Selecting_from_the_picture]
```

The system SHALL pair each Technology view a pointer operates with a list or table on screen that selects the same technologies and shares its selection.

#### Scenario: Selecting from the companion

- **Given** the reader opens Complexity
- **When** the reader picks .NET Runtime from its list with the keyboard
- **Then** the point for .NET Runtime is shown selected

#### Scenario: Selecting from the picture

- **Given** the reader opens Clusters
- **When** the reader presses SQLite on the map
- **Then** SQLite is the selected row of the companion list

### Requirement: A technology naming itself is not its own user

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.TechnologyViewTests.A_self_reference]
```

The system SHALL leave a technology out of its own Used by, Breaks if it changes and Rests on when its `depends-on` names itself.

#### Scenario: A self-reference

- **Given** Playwright's `depends-on` names Playwright and .NET Runtime
- **And** .NET Runtime declares no `depends-on`
- **And** no other technology names Playwright
- **When** the reader selects Playwright
- **Then** Used by reads 0 and Rests on reads 1

### Requirement: The members of a cycle share one depth

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.TechnologyViewTests.Two_technologies_naming_each_other]
```

The system SHALL give every member of a `depends-on` cycle the depth of the longest chain leaving it, count no hop between members, and end every walk at a technology it already visited.

#### Scenario: Two technologies naming each other

- **Given** Razor Components depends on Blazor Server
- **And** Blazor Server depends on Razor Components and .NET Runtime
- **And** .NET Runtime depends on nothing
- **When** the reader selects each
- **Then** each reads Depth 1 and Rests on 2
- **And** the area stays responsive

### Requirement: A technology from another folder is measured, not counted

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.TechnologyViewTests.A_depends_on_into_another_folder]
```

The system SHALL count another devbook folder's chapter that a technology's `depends-on` names in the measures, and leave it out of the folder's per-type, per-family and per-status counts, the Complexity scatter and the Clusters map.

#### Scenario: A depends-on into another folder

- **Given** Blazor Server's `depends-on` names .NET Runtime and an `architecture/` chapter
- **And** .NET Runtime declares no `depends-on`
- **When** the reader selects Blazor Server
- **Then** Rests on reads 2
- **And** the Overview's counts leave the chapter out
- **And** neither the scatter nor Clusters draws it

### Requirement: The Complexity quadrants split at 3.5 and 4.5

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.TechnologyViewTests.Each_side_of_each_split, integration:dotnet:Backlog.Desktop.UI.UnitTests.TechnologyViewTests.Each_side_of_the_rests_on_split_below_the_used_by_split, integration:dotnet:Backlog.Desktop.UI.UnitTests.TechnologyViewTests.The_quadrant_lines, integration:dotnet:Backlog.Desktop.UI.UnitTests.TechnologyViewTests.An_empty_quadrant]
```

The system SHALL place a technology on the Complexity scatter in Hubs, Foundations, Deep leaves or Leaves by whether its used by reaches 4 and its rests on reaches 5, naming each quadrant with its line.

#### Scenario: Each side of each split

- **Given** .NET Runtime is used by 4 and rests on 0
- **And** Blazor Server is used by 4 and rests on 5
- **When** the reader opens Complexity
- **Then** .NET Runtime is in Foundations
- **And** Blazor Server is in Hubs

#### Scenario: Each side of the rests-on split below the used-by split

- **Given** Razor Components is used by 3 and rests on 5
- **And** Playwright is used by 3 and rests on 4
- **When** the reader opens Complexity
- **Then** Razor Components is in Deep leaves
- **And** Playwright is in Leaves

#### Scenario: The quadrant lines

- **Given** every quadrant holds a technology
- **When** the reader opens Complexity
- **Then** Foundations reads "Load-bearing. Upgrade on purpose, never in passing." and Leaves reads "Cheap to change or replace."

#### Scenario: An empty quadrant

- **Given** no technology is used by 4 or more and rests on 5 or more
- **When** the reader opens Complexity
- **Then** the Hubs line ends "None today."

### Requirement: The used-by axis is square-root scaled

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.TechnologyViewTests.Half_way_across]
```

The system SHALL place a technology across the Complexity scatter at the square root of its used by over that of the axis's end, which is the largest used by and never less than 4.

#### Scenario: Half way across

- **Given** the most-used technology is used by 4
- **When** the reader opens Complexity
- **Then** a technology used by 1 is drawn half way across the plot

### Requirement: Technologies at one place are one point

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.TechnologyViewTests.Pressing_a_merged_point_twice]
```

The system SHALL draw the technologies with the same used by and rests on as one point labelled with every name, and select the next of them each time the point is pressed again.

#### Scenario: Pressing a merged point twice

- **Given** Playwright and SQLite, in reading order, each used by 0 and resting on 1
- **When** the reader opens Complexity
- **Then** one point reads "Playwright · SQLite"
- **When** it is pressed
- **Then** Playwright is selected
- **When** it is pressed again
- **Then** SQLite is selected

### Requirement: Dependencies shows a technology at its nearest hop

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.TechnologyViewTests.Reached_at_one_and_two_hops, integration:dotnet:Backlog.Desktop.UI.UnitTests.TechnologyViewTests.Via]
```

The system SHALL show each technology the Dependencies view reaches once at its nearest hop, marked with every further hop and, from 2 hops, the technology one hop nearer it is reached through.

#### Scenario: Reached at one and two hops

- **Given** ASP.NET Core depends on .NET Runtime directly and through C# Language
- **When** the reader selects ASP.NET Core in Dependencies
- **Then** .NET Runtime shows once, in the 1 hop column, marked "also 2 hops"

#### Scenario: Via

- **Given** Razor Components depends only on ASP.NET Core
- **And** ASP.NET Core depends on .NET Runtime
- **When** the reader selects Razor Components in Dependencies
- **Then** .NET Runtime shows at 2 hops marked "via ASP.NET Core"

### Requirement: Dependencies groups by hop or by layer

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.TechnologyViewTests.Grouping_by_layer]
```

The system SHALL let the reader group the Dependencies cards by hop or by layer.

#### Scenario: Grouping by layer

- **Given** the reader selects ASP.NET Core in Dependencies
- **When** the reader sets Group by to Layer
- **Then** the cards stand in one column per layer
- **And** each card names its hop

### Requirement: At most ten paths to a foundation

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.TechnologyViewTests.More_paths_than_the_list_holds]
```

The system SHALL list at most 10 paths from the selected technology down to a foundation, say when more exist, and show the longest path running through it.

#### Scenario: More paths than the list holds

- **Given** more than 10 paths lead down from Blazor Server to a foundation
- **When** the reader selects Blazor Server in Dependencies
- **Then** 10 paths are listed with a note that more lead down
- **And** the longest path through Blazor Server is shown below them

### Requirement: Clusters opens on the selection's layer

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.TechnologyClustersViewTests.Arriving_with_a_selection]
```

The system SHALL open Clusters on the selected technology's layer, with that technology in focus, and on All layers when nothing is selected.

#### Scenario: Arriving with a selection

- **Given** SQLite is selected in Overview
- **When** the reader switches to Clusters
- **Then** SQLite's layer is open with SQLite in focus
- **And** the breadcrumb reads All layers, the layer and SQLite

### Requirement: The Clusters trail keeps the last six

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.TechnologyViewTests.A_seventh_step, integration:dotnet:Backlog.Desktop.UI.UnitTests.TechnologyViewTests.Back]
```

The system SHALL keep the last 6 technologies the reader followed in Clusters as a trail, and step back along it with Back.

#### Scenario: A seventh step

- **Given** the reader has followed six technologies in Clusters
- **When** the reader follows a seventh
- **Then** the trail shows the last six, without the first

#### Scenario: Back

- **Given** the trail ends with Razor Components followed by ASP.NET Core
- **When** the reader presses Back
- **Then** Razor Components is in focus and ends the trail

### Requirement: An open layer groups its technologies by type family

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.TechnologyClustersViewTests.An_open_layer_groups_its_pills_by_family_under_a_heading]
```

The system SHALL draw an open layer's technologies in Clusters as one group per type family, each under a heading naming its family, in family order.

#### Scenario: Two families in one layer

- **Given** the Shared layer holds the runtime .NET Runtime and the framework Razor Components
- **When** the reader opens the Shared layer in Clusters
- **Then** a Framework heading over Razor Components comes first
- **And** a Runtime heading over .NET Runtime follows it

### Requirement: Each cluster on All layers is one tab stop

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.TechnologyClustersViewTests.Each_cluster_is_one_tab_stop_its_button_first_and_the_browser_roves_it, unit:dotnet:Backlog.UI.Components.UnitTests.RovingButtonsScriptTests.A_roving_group_answers_the_arrows_home_and_end_unmodified_on_its_own_buttons, unit:dotnet:Backlog.UI.Components.UnitTests.RovingButtonsScriptTests.A_roving_group_moves_its_one_stop_and_the_focus_wrapping_and_skipping_disabled]
```

The system SHALL make each cluster on the All layers map one tab stop, its open-layer button then its dots, across which the arrow keys, Home and End move it and wrap at either end.

#### Scenario: Tabbing into a cluster

- **Given** the reader opens Clusters on All layers
- **And** the Desktop cluster holds Blazor and Playwright
- **When** the reader tabs to the Desktop cluster
- **Then** its open-layer button has the focus
- **And** the next Tab leaves the cluster without stopping on Blazor or Playwright

#### Scenario: Moving across the dots

- **Given** the Desktop cluster's open-layer button has the focus
- **When** the reader presses the right arrow
- **Then** Blazor has the focus
- **When** the reader presses End
- **Then** Playwright has it
- **When** the right arrow is pressed again
- **Then** the open-layer button has it

### Requirement: A dot on All layers opens its layer on its technology

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.TechnologyClustersViewTests.A_dot_on_All_layers_is_a_button_that_selects_its_technology_and_opens_its_layer]
```

The system SHALL open a dot's layer on its technology when the reader presses the dot on All layers, and move the focus to that technology in the breadcrumb.

#### Scenario: Pressing bUnit's dot

- **Given** the reader opens Clusters on All layers
- **When** the reader presses bUnit's dot in the Testing cluster
- **Then** the Testing layer is open with bUnit in focus
- **And** the focus is on bUnit in the breadcrumb

### Requirement: A cluster keeps one tab stop across a re-read

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.TechnologyClustersViewTests.A_dot_keeps_its_own_button_when_a_reread_takes_away_a_technology_before_it, unit:dotnet:Backlog.UI.Components.UnitTests.RovingButtonsScriptTests.A_roving_group_left_without_one_stop_gets_one_back]
```

The system SHALL keep exactly one tab stop in each cluster on All layers when a re-read of the folder changes the cluster's technologies.

#### Scenario: A technology before the stop is taken away

- **Given** the reader has moved the Desktop cluster's stop to Playwright
- **When** a re-read takes Blazor away
- **Then** the stop stays on Playwright

#### Scenario: The technology holding the stop is taken away

- **Given** the reader has moved the Desktop cluster's stop to Playwright
- **When** a re-read takes Playwright away
- **Then** the cluster's open-layer button is its one tab stop

### Requirement: Type lenses shows one card per type in use

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.TechnologyViewTests.The_most_used_technology_of_a_type, integration:dotnet:Backlog.Desktop.UI.UnitTests.TechnologyViewTests.The_selected_technology_s_own_card, seam:dotnet:Backlog.Desktop.UI.UnitTests.TechnologyLensTests.The_lens_table]
```

The Type lenses board SHALL show one card per type in use, with its lens for the selected technology when of that type, else its most-used technology, and a Lens per type table below.

#### Scenario: The most-used technology of a type

- **Given** no framework is selected
- **And** ASP.NET Core is the framework the most others use
- **When** the reader opens Type lenses
- **Then** the framework card shows ASP.NET Core's lens

#### Scenario: The selected technology's own card

- **Given** Razor Components, a framework, is selected
- **When** the reader opens Type lenses
- **Then** the framework card shows Razor Components' lens

#### Scenario: The lens table

- **Given** the reader opens Type lenses
- **When** the board is drawn
- **Then** a Lens per type table names, for each lens, the types it serves, what it shows and what it reads

### Requirement: The measures need no devbook database

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.TechnologyViewTests.No_database_yet]
```

The system SHALL compute every Technology view measure from the layer files' own metadata, so a repository whose devbook database is not built shows the same numbers.

#### Scenario: No database yet

- **Given** a repository whose devbook database has not been built
- **When** the reader opens the Technology area
- **Then** each technology shows the measures its `depends-on` gives

### Requirement: The most complex and the widest stand beside the scatter

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.TechnologyViewTests.A_stack_of_twenty]
```

The system SHALL list beside the Complexity scatter the six technologies that rest on the most as Most complex, and the five used by the most as Widest blast radius.

#### Scenario: A stack of twenty

- **Given** a stack of twenty technologies
- **When** the reader opens Complexity
- **Then** Most complex lists six and Widest blast radius lists five

## Domain view by unit

```meta
type: requirements
related: [.devbook/domain/devbook/features.md#domain-view-by-unit, .devbook/architecture/adr/0090-devbook-views-c4-zoom-and-the-domain-view.md]
```

> The requirements of the Domain area read by unit (local ADR 0090 §4), the only
> Domain view since the [New domain view](context.md#new-domain-view) switch was retired: the
> Context map, a context's page with its neighbours and its Overview, Domain,
> Features, Requirements, Model and the Glossary.

### Requirement: The menu lists the files in reading order

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookMenuDomainUnitsTests.Lists_an_unsplit_context_as_its_kinds, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookMenuDomainUnitsTests.Lists_a_split_context_by_kind_in_reading_order]
```

The system SHALL list a bounded context's files in the devbook reading order, one row per file, each row titled by its kind.

#### Scenario: An unsplit context

- **Given** a context holding `context.md`, `domain.md`, `features.md`, `requirements.md` and `model.md`
- **When** the reader opens the context in the Domain view
- **Then** the menu lists the context, Domain, Features, Requirements and Model rows in that order
- **And** the Glossary is in the Domain page's chapter bar

### Requirement: A split file is a child of its kind's row

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookMenuDomainUnitsTests.Nests_each_split_file_under_its_kind_labelled_by_its_name_without_a_database, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookMenuDomainUnitsTests.Labels_a_split_row_by_its_heading_from_the_database, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookMenuDomainUnitsTests.A_further_dot_nests_one_level_deeper, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookMenuDomainUnitsTests.A_kind_with_no_base_file_is_a_row_that_only_opens_its_children]
```

The system SHALL list a file named `<kind>.<name>.md` under its kind's row, titled by the file's own heading, and nest each further dot one level deeper.

#### Scenario: A split domain

- **Given** a context holding `domain.md` and `domain.order.md`, whose heading is *Order*
- **When** the reader opens the context in the Domain view
- **Then** the Domain row holds a child row titled *Order*

#### Scenario: Two dots

- **Given** a context holding `domain.order.md` and `domain.order.line.md`, whose heading is *Order line*
- **When** the reader opens the context in the Domain view
- **Then** *Order line* is a child of the *Order* row

### Requirement: A kind's row reads its heading and counts its pages

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookMenuDomainUnitsTests.A_kind_row_counts_the_rows_under_it, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookMenuDomainUnitsTests.A_kind_row_is_labelled_by_its_base_file_s_heading_from_the_database, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookMenuDomainUnitsTests.The_assets_folder_draws_no_row_but_another_folder_does, seam:dotnet:Backlog.Desktop.UI.UnitTests.DevbookMenuTreeViewTests.A_counted_row_shows_its_count_after_its_label]
```

The system SHALL title a kind's row by its base file's heading unless that heading only repeats the context's name, show beside it how many rows it holds, and draw no row for the context's `assets` folder.

#### Scenario: A split context in its own words

- **Given** a context whose `actors.md` is headed *Actoren* and which holds twenty `features.<name>.md` files and an `assets` folder
- **When** the reader opens the context
- **Then** the menu has an *Actoren* row and a Features row showing 20
- **And** it has no *Assets* row

#### Scenario: A legacy flow file

- **Given** a context holding `flow.md` headed *Flows*
- **And** it holds `flow.geld-eruit.md`
- **When** the reader opens the context in the Domain view
- **Then** each is a row of its own labelled by its file name with no count
- **And** neither nests under the other

### Requirement: The rules are the Always true tab

```meta
type: requirement
tests: [seam:dotnet:Backlog.UI.Components.UnitTests.DomainUnitPageTests.An_aggregate_opens_on_about_with_always_true_beside_it, unit:dotnet:Backlog.UI.Components.UnitTests.DomainRulesTests.A_domain_file_s_rules_are_its_invariants_file_beside_it, unit:dotnet:Backlog.UI.Components.UnitTests.DomainRulesTests.A_split_page_reads_every_rule_of_its_own_invariants_file, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookMenuDomainUnitsTests.Draws_no_row_for_invariants_dependencies_demo_or_underscore_files]
```

The system SHALL show `domain.<name>.invariants.md` as the Always true tab of the `domain.<name>.md` page and give it no row of its own.

#### Scenario: An aggregate with its rules

- **Given** a context holding `domain.order.md` and `domain.order.invariants.md`
- **When** the reader opens *Order*
- **Then** the page offers the About and Always true tabs
- **And** Always true shows the rules
- **And** the menu has no row for the invariants file

### Requirement: A rule is its claim and its proof

```meta
type: requirement
tests: [unit:dotnet:Backlog.UI.Components.UnitTests.DomainRulesTests.Each_rule_is_its_claim_marked_by_its_proof, unit:dotnet:Backlog.UI.Components.UnitTests.DomainRulesTests.Rules_group_by_the_concept_their_enforced_at_names_falling_back_to_the_aggregate, unit:dotnet:Backlog.UI.Components.UnitTests.DomainRulesTests.Rules_under_a_group_heading_read_as_that_group_and_link_what_it_is_about, seam:dotnet:Backlog.UI.Components.UnitTests.DomainAlwaysTrueTests.The_aggregate_s_always_true_tab_lists_its_rules_by_concept_with_their_marks, seam:dotnet:Backlog.UI.Components.UnitTests.DomainAlwaysTrueTests.A_written_group_is_a_card_headed_by_its_words_with_what_it_is_about_beside_it, seam:dotnet:Backlog.UI.Components.UnitTests.DomainAlwaysTrueTests.The_tab_counts_the_rules_and_each_mark, seam:dotnet:Backlog.UI.Components.UnitTests.DomainAlwaysTrueTests.An_open_rule_says_nobody_has_settled_it, seam:dotnet:Backlog.UI.Components.UnitTests.DomainAlwaysTrueTests.Where_each_rule_is_enforced_shows_only_when_asked, seam:dotnet:Backlog.UI.Components.UnitTests.DomainAlwaysTrueTests.A_shared_grouping_s_rules_show_on_the_base_page]
```

The system SHALL show each rule on Always true as its heading marked ✓ when tested, ○ when not or ? when open, counted, grouped by the card its chapter writes or else its enforced concept, its detail hidden until asked.

#### Scenario: Rules in the groups the chapter writes

- **Given** an *Order* invariants chapter with a `### How an order moves` group of two rules
- **When** the reader opens Always true
- **Then** both rules sit in one card headed *How an order moves*

#### Scenario: A group links what it is about

- **Given** that group's `related` names *Order* and the order lifecycle
- **When** the reader opens Always true
- **Then** *Order lifecycle* is linked beside the card
- **And** *Order* is not linked

#### Scenario: The tab counts the rules and each mark

- **Given** an *Order* group of two rules, one `open`
- **When** the reader opens Always true
- **Then** the tab reads *Always true · 2*
- **And** the bar counts one rule proved and one open
- **And** the open rule says it is not built until someone decides

#### Scenario: Rules by concept

- **Given** an *Order* aggregate owning *Order Line*
- **And** a rule enforced at `Place()` and one at `OrderLine.SetQuantity()`
- **When** the reader opens Always true
- **Then** the first rule is under *Order* and the second under *Order Line*
- **And** neither shows where it is enforced

#### Scenario: Where each is enforced

- **Given** Always true open on *Order*
- **When** the reader presses *Show where each is enforced*
- **Then** each rule shows its first sentence and its `Enforced at:` line
- **And** pressing it again hides them

#### Scenario: Shared rules on the base page

- **Given** a `domain.md` with a `## Shared Value Objects` grouping holding *Money*
- **And** an invariants chapter about *Money*
- **When** the reader opens the Domain row
- **Then** the chapter bar offers *Shared Value Objects*
- **And** it shows *Money*'s rules

### Requirement: A demo is an option of its page's view switch

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DomainViewDemoTests.The_Features_page_shows_a_Demo_button_that_shows_its_demo_with_the_places_its_chapters_name, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookMenuDomainUnitsTests.Draws_no_row_for_invariants_dependencies_demo_or_underscore_files]
```

The system SHALL offer a `*.demo.html` file as a Demo option of the view switch on the page it belongs to and give it no row of its own.

#### Scenario: A page with a demo

- **Given** a context holding `features.md` and `features.demo.html`
- **When** the reader opens Features
- **Then** the page offers a Demo option
- **And** the menu has no row for the demo

### Requirement: A chosen demo takes the page's place

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DomainViewDemoTests.The_Features_page_shows_a_Demo_button_that_shows_its_demo_with_the_places_its_chapters_name, integration:dotnet:Backlog.Desktop.UI.UnitTests.DomainViewDemoTests.A_page_owning_several_demos_shows_a_button_for_each_named_by_its_file, seam:dotnet:Backlog.UI.Components.UnitTests.DemoViewTests.Fill_marks_the_view_to_take_its_containers_height_and_is_off_by_default]
```

The system SHALL show a chosen demo in place of the page body, filling the page's height, one demo at a time.

#### Scenario: Choosing a page's demo

- **Given** a context holding `features.md` and `features.demo.html`
- **When** the reader chooses Demo on Features
- **Then** the demo replaces the page body and fills the page's height
- **And** Demo is the one pressed option of the view switch

#### Scenario: A page with several demos

- **Given** a page that two demos pair with
- **And** the reader has chosen the first demo
- **When** the reader chooses the second demo
- **Then** only the second demo shows

### Requirement: Another row falls back from a demo

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DomainViewDemoTests.Moving_to_another_row_while_a_demo_shows_falls_back_to_the_reading_under_it]
```

The system SHALL show the last view that was not a demo when the reader moves to another row while a demo shows.

#### Scenario: Moving on from a demo chosen over Unit view

- **Given** the reader chose Demo on Features from Unit view
- **When** the reader opens Requirements
- **Then** Requirements shows in Unit view and no demo shows

#### Scenario: Moving on from a demo chosen over As written

- **Given** the reader chose As written on Features
- **And** then chose Demo
- **When** the reader opens Requirements
- **Then** Requirements shows as written and no demo shows

### Requirement: A demo that cannot be read leaves the page

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DomainViewDemoTests.A_demo_read_that_throws_still_shows_the_page_without_a_demo_option]
```

The system SHALL show the page without a Demo option when its demo cannot be read.

#### Scenario: A demo read fails

- **Given** a context holding `features.md` and a `features.demo.html` that cannot be read
- **When** the reader opens Features
- **Then** the Features page shows
- **And** the view switch offers no Demo option

### Requirement: A shown demo opens in a window of its own

```meta
type: requirement
tests: [seam:dotnet:Backlog.UI.Components.UnitTests.DemoViewTests.A_host_that_cannot_open_a_window_is_offered_no_New_window_control, seam:dotnet:Backlog.UI.Components.UnitTests.DemoViewTests.New_window_hands_the_host_the_place_the_reader_picked, seam:dotnet:Backlog.UI.Components.UnitTests.DemoViewTests.New_window_on_a_demo_with_no_places_hands_the_host_no_place, seam:dotnet:Backlog.UI.Components.UnitTests.DemoViewTests.A_demo_opens_at_the_place_it_is_asked_to_when_that_place_is_one_of_its_own, seam:dotnet:Backlog.UI.Components.UnitTests.DemoViewTests.A_place_to_open_at_that_the_demo_does_not_name_opens_the_first_address, integration:dotnet:Backlog.Desktop.UI.UnitTests.DomainViewDemoTests.New_window_on_the_shown_demo_opens_it_at_the_place_picked, integration:dotnet:Backlog.Desktop.UI.UnitTests.DomainViewDemoTests.A_host_that_opens_no_windows_offers_no_New_window_on_the_demo, integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookDemoSurfaceTests, seam:dotnet:Backlog.Desktop.UI.UnitTests.ShellDevbookDemoWindowsTests]
```

The system SHALL open a shown demo, on New window, in one more window that shows that demo alone, at the place the reader last picked, and only where the host opens windows.

#### Scenario: A host that opens windows

- **Given** the reader chose Demo on Features
- **And** the host opens windows
- **Then** the demo offers New window beside Full screen

#### Scenario: A host that opens no windows

- **Given** the reader chose Demo on Features
- **And** the host opens no windows
- **Then** the demo offers no New window

#### Scenario: Each press opens another window

- **Given** a Features demo window is already open
- **When** the reader presses New window again
- **Then** one more `devbook-demo` window opens

#### Scenario: The window shows the demo alone

- **Given** the reader pressed New window on the Features demo
- **When** the window opens
- **Then** it shows that demo alone, filling the window, in the sandboxed frame
- **And** the places its chapters name are chips above it

#### Scenario: The window opens at the place picked

- **Given** the reader picked the place `checkout-declined` on the Features demo
- **When** the reader presses New window
- **Then** the window opens at `checkout-declined`

#### Scenario: A place the demo does not name

- **Given** a demo window opened at a place its demo does not name
- **Then** it shows the demo's first place

#### Scenario: Only a demo the page offers is shown

- **Given** a demo window whose repository, page or demo the devbook does not offer
- **Then** it shows the empty state **No demo to show**
- **And** it reads no file the page does not list

#### Scenario: The devbook folder changes

- **Given** a Features demo window is open
- **When** `features.demo.html` changes on disk
- **Then** the window shows the demo as it now reads

### Requirement: Dependencies are the neighbours atop the context's page

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DomainViewContextPageTests.Neighbours_reads_dependencies_md_into_listens_to_listen_to_and_hand_in_hand, integration:dotnet:Backlog.Desktop.UI.UnitTests.DomainViewContextPageTests.A_context_without_dependencies_md_reads_its_own_Dependencies_chapter, unit:dotnet:Backlog.UI.Components.UnitTests.DomainNeighboursTests, seam:dotnet:Backlog.UI.Components.UnitTests.DomainContextViewTests.The_board_groups_the_neighbours_and_dashes_an_external_system, seam:dotnet:Backlog.UI.Components.UnitTests.DomainContextViewTests.The_page_opens_with_its_title_and_tags_each_card, integration:dotnet:Backlog.Desktop.UI.UnitTests.DomainViewContextPageTests.The_middle_cards_summary_is_the_subdomain_type_the_host_element_and_the_status]
```

The system SHALL show a context's dependencies as the neighbours atop its page, suppliers on the left, those it supplies on the right and partners below, each relation worded by its table's short reason.

#### Scenario: Each neighbour stands where its information goes

- **Given** a context's `dependencies.md` marks Inbox *(Inbox = supplier)*
- **And** it marks Productivity *(Work = supplier)*
- **And** Roadmap Planning is both Customer/Supplier and Partnership
- **When** the context opens
- **Then** Inbox stands on the left, Productivity on the right
- **And** Roadmap Planning only under hand in hand

#### Scenario: A context with neighbours

- **Given** a context whose `dependencies.md` lists Tasks with the Why *Notes link to and embed tasks*
- **When** the reader opens the context
- **Then** Tasks is listed with *Notes link to and embed tasks*
- **And** the menu has no row for `dependencies.md`

#### Scenario: A context without its own dependencies file

- **Given** a context with no `dependencies.md` whose `context.md` holds a `## Dependencies` chapter
- **When** the reader opens the context
- **Then** its neighbours are read from that chapter

#### Scenario: A partner and an outside system

- **Given** a context whose `dependencies.md` lists Devbook as a Partnership and *GitHub (external)* as an outbound ACL
- **When** the context opens
- **Then** Devbook stands under hand in hand
- **And** GitHub is a dashed card on the left
- **And** neither card says *Partnership* or *ACL*

#### Scenario: The middle card's line

- **Given** a core context whose `context.md` states `deployment: module` and whose status is `draft`
- **When** the reader opens the context
- **Then** the middle card reads *Core · module · draft* under its name

### Requirement: A context is one page however it is reached

```meta
type: requirement
tests: [seam:dotnet:Backlog.UI.Components.UnitTests.DomainContextViewTests.The_page_opens_on_the_neighbours_with_the_Overview_below_and_no_tabs, seam:dotnet:Backlog.UI.Components.UnitTests.DomainContextViewTests.The_middle_card_draws_no_Overview_link_on_the_context_page, integration:dotnet:Backlog.Desktop.UI.UnitTests.DomainViewContextPageTests.A_dependencies_path_opens_the_same_one_page, integration:dotnet:Backlog.Desktop.UI.UnitTests.DomainViewContextMapPageTests.Picking_a_card_opens_that_contexts_one_page_as_the_menu_does]
```

The system SHALL show a bounded context as one tabless page opening on its neighbours with its Overview below, whether reached from a Context map card, a link to its `context.md` or `dependencies.md`, or its menu row.

#### Scenario: From the map and from the menu

- **Given** a domain folder whose context map names Tasks
- **When** the reader picks the Tasks card on the Context map
- **And** later the Tasks row in the menu
- **Then** both open the same tabless Tasks page, its neighbours first

#### Scenario: From a link to the dependencies

- **Given** a chapter that links to `tasks/dependencies.md`
- **When** the reader follows the link
- **Then** the Tasks page opens as its menu row opens it
- **And** the menu selects the Tasks row

### Requirement: Overview is the context's boundary

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DomainViewContextPageTests.A_context_row_opens_on_its_neighbours_with_the_boundary_counts_proof_and_flags_below, unit:dotnet:Backlog.UI.Components.UnitTests.DomainContextOverviewTests, seam:dotnet:Backlog.UI.Components.UnitTests.DomainContextViewTests.An_outside_answer_a_tile_a_gate_and_a_lens_each_follow_their_reference, seam:dotnet:Backlog.UI.Components.UnitTests.DomainContextViewTests.The_invariants_card_opens_its_units_Always_true_tab, seam:dotnet:Backlog.UI.Components.UnitTests.DomainContextViewTests.A_diagram_in_the_boundary_is_drawn_in_the_lifecycle_style, seam:dotnet:Backlog.UI.Components.UnitTests.DomainFlowFiguresTests.Every_diagram_in_the_repository_context_files_is_drawn_in_the_lifecycle_style, unit:dotnet:Backlog.UI.Components.UnitTests.DomainContextOverviewTests.A_context_raising_events_offers_Events_after_Model, unit:dotnet:Backlog.UI.Components.UnitTests.DomainContextOverviewTests.A_context_raising_no_event_offers_no_Events, integration:dotnet:Backlog.Desktop.UI.UnitTests.DomainViewContextPageTests.The_Events_lens_opens_Model_on_Events, seam:dotnet:Backlog.UI.Components.UnitTests.DomainContextViewTests.The_proof_cards_speak_of_promises_and_guarantees_linked_to_a_test, seam:dotnet:Backlog.UI.Components.UnitTests.DomainContextViewTests.The_host_badge_is_the_element_context_md_names_in_c4, unit:dotnet:Backlog.UI.Components.UnitTests.DomainContextOverviewTests.Any_linked_test_proves_a_requirement_or_an_invariant_whatever_its_level, unit:dotnet:Backlog.UI.Components.UnitTests.DomainContextOverviewTests.Model_names_its_aggregate_with_the_article_it_reads_with, unit:dotnet:Backlog.UI.Components.UnitTests.DomainContextOverviewTests.Model_asks_about_it_when_the_context_has_no_single_aggregate]
```

The system SHALL show below a context's neighbours an Overview of its subdomain, deployment and status, its lead, Inside and Outside cards, chapter counts, proof cards, switches and pages, drawing any diagram in the lifecycle style.

#### Scenario: A context's Overview

- **Given** a context whose `context.md` holds the feature flag `github-integration`
- **And** its `requirements.md` holds two requirements, one with `tests`
- **When** the context opens
- **Then** the Requirements card reads *2 promises* and *1 of 2 linked to a test*
- **And** `github-integration` is among its switches

#### Scenario: Proof at any level

- **Given** a context whose requirement names a unit test and whose invariant names an end-to-end test
- **When** the reader opens the context
- **Then** both cards count their chapter as linked to a test

#### Scenario: A deployment in the chapter's word

- **Given** a context whose `context.md` states `deployment: library`
- **When** the reader opens the context
- **Then** the Overview's deployment badge reads *Library*

#### Scenario: Model names the one aggregate

- **Given** a context whose only aggregate is *Inbox Item* and which raises a domain event
- **When** the reader opens the context
- **Then** Model asks *What is an inbox item made of?*
- **And** Events asks what it tells other contexts

### Requirement: The Outside card links each question to its answer

```meta
type: requirement
related: [.devbook/domain/devbook/features.md#domain-view-by-unit]
tests: [seam:dotnet:Backlog.UI.Components.UnitTests.DomainContextViewTests.An_outside_answer_a_tile_a_gate_and_a_lens_each_follow_their_reference, unit:dotnet:Backlog.UI.Components.UnitTests.DomainContextOverviewTests.An_outside_list_reads_one_question_per_item_and_an_item_nobody_answers_has_no_link]
```

The Overview's Outside card SHALL link each question it asks to the contexts its sentence says answer it.

#### Scenario: An outside question with its answer

- **Given** a context whose Outside card asks a question its sentence says Inbox answers
- **When** the reader presses that question
- **Then** the Inbox page opens

### Requirement: How settled is one bar of the stated statuses

```meta
type: requirement
related: [.devbook/domain/devbook/features.md#domain-view-by-unit]
tests: [seam:dotnet:Backlog.UI.Components.UnitTests.DomainContextViewTests.How_settled_is_one_bar_with_a_part_per_status, seam:dotnet:Backlog.UI.Components.UnitTests.DomainContextViewTests.How_settled_is_left_out_when_no_chapter_states_a_status]
```

The Overview SHALL show the context's chapters per stated rating or status as one bar, and leave the bar out when no chapter states one.

#### Scenario: How settled is left out when no chapter states a status

- **Given** a context none of whose chapters states a rating or a status
- **When** the reader opens the context
- **Then** the Overview shows no How settled bar

### Requirement: Underscore files stay hidden

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookMenuDomainUnitsTests.Draws_no_row_for_invariants_dependencies_demo_or_underscore_files]
```

The system SHALL list no file or folder whose name starts with `_`.

#### Scenario: Generated renders

- **Given** a context holding an `_archify` folder
- **When** the reader opens the context in the Domain view
- **Then** no row names `_archify` or a file inside it

### Requirement: Any other file opens as written

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DomainViewFilePageTests.Actors_opens_as_written_with_its_title_lead_chapters_and_related_links, integration:dotnet:Backlog.Desktop.UI.UnitTests.DomainViewFilePageTests.Skills_and_a_page_the_convention_does_not_name_open_as_written, integration:dotnet:Backlog.Desktop.UI.UnitTests.DomainViewFilePageTests.Following_a_related_link_opens_its_page, integration:dotnet:Backlog.Desktop.UI.UnitTests.DomainViewFilePageTests.No_selection_still_shows_the_placeholder, unit:dotnet:Backlog.Desktop.UI.UnitTests.DomainViewUnitTests.A_row_opens_the_page_for_its_file_kind, seam:dotnet:Backlog.UI.Components.UnitTests.DomainFilePageTests]
```

The system SHALL open a file the Domain view has no page for, such as `actors.md` or `skills.md`, as written: kind and status, title, lead, related links and each chapter under its heading.

#### Scenario: An actors file

- **Given** a context's `actors.md` titled *Who works with tasks* holds *Planner* and *Doer*
- **And** it names `domain.md` in `related`
- **When** the reader picks its row
- **Then** the page shows its title, lead, *Planner* and *Doer*
- **And** following its link to `domain.md` opens the Domain page

### Requirement: An unsplit domain picks its units in the page

```meta
type: requirement
tests: [seam:dotnet:Backlog.UI.Components.UnitTests.DomainUnitPageTests.An_unsplit_file_offers_its_units_in_a_chapter_bar_led_by_their_kind, seam:dotnet:Backlog.UI.Components.UnitTests.DomainUnitPageTests.A_split_file_opens_on_its_one_unit_without_a_bar, unit:dotnet:Backlog.UI.Components.UnitTests.DomainUnitsTests.The_chapter_bar_offers_aggregates_services_and_the_glossary_in_file_order]
```

The system SHALL offer an unsplit `domain.md`'s aggregates, domain services and Glossary as a chapter bar inside the Domain page.

#### Scenario: One domain file

- **Given** a context whose only domain file is `domain.md`, holding the aggregates *Knowledge Note* and *Remark* and the domain service *Cross-Linking*
- **When** the reader opens Domain
- **Then** the page's chapter bar offers *Knowledge Note*, *Remark*, *Cross-Linking* and Glossary
- **And** picking *Remark* shows that aggregate

### Requirement: Wording is the chapters' own

```meta
type: requirement
tests: [unit:dotnet:Backlog.UI.Components.UnitTests.DomainFeaturesTests.A_summary_is_the_features_first_sentence, seam:dotnet:Backlog.UI.Components.UnitTests.DomainUnitPageTests.About_is_a_summary_of_the_chapter_not_its_prose, unit:dotnet:Backlog.UI.Components.UnitTests.DomainUnitSummaryTests.A_summary_leaves_a_closing_list_of_fields_to_model]
```

The system SHALL title each row and page with the heading as written, and summarize a unit with its chapter's first sentence, read as far as the colon when it closes on a list of fields.

#### Scenario: A summary

- **Given** a feature titled *Knowledge capture* whose first sentence is *Store notes as markdown.*
- **When** the reader opens Features
- **Then** the feature is listed as *Knowledge capture* with the summary *Store notes as markdown.*

### Requirement: Technical detail is on Model only

```meta
type: requirement
tests: [seam:dotnet:Backlog.UI.Components.UnitTests.DomainUnitPageTests.About_reads_cards_values_and_events_in_words_and_no_field, seam:dotnet:Backlog.UI.Components.UnitTests.DomainUnitPageTests.A_service_page_is_its_summary_and_never_how_it_is_invoked, seam:dotnet:Backlog.UI.Components.UnitTests.DomainModelViewTests.Fields_groups_each_class_and_carries_the_notes_and_how_the_services_run]
```

The system SHALL show field types, invocation semantics and event payloads on the Model page only.

#### Scenario: An aggregate's About tab

- **Given** an aggregate whose `model.md` lists its fields with their types
- **When** the reader opens the aggregate's About tab
- **Then** the tab names no field type
- **And** the Model page's Fields tab does

#### Scenario: A domain service's page

- **Given** a domain service whose chapter says how it is invoked
- **When** the reader opens the service in the chapter bar
- **Then** the page shows its first sentence and what it is held to
- **And** it says nothing of how it is invoked

### Requirement: Model draws the aggregate's boundary

```meta
type: requirement
tests: [seam:dotnet:Backlog.UI.Components.UnitTests.DomainModelViewTests.The_page_opens_on_Diagram_with_Fields_and_Events_beside_it, seam:dotnet:Backlog.UI.Components.UnitTests.DomainModelViewTests.An_arranged_fence_draws_the_band_its_parts_references_and_services, seam:dotnet:Backlog.UI.Components.UnitTests.DomainModelViewTests.A_fence_that_does_not_parse_is_drawn_with_mermaid, unit:dotnet:Backlog.UI.Components.UnitTests.DomainModelArrangementTests.The_root_sits_in_its_band_with_its_composed_parts_and_their_multiplicity, integration:dotnet:Backlog.Desktop.UI.UnitTests.DomainViewModelPageTests.The_Model_row_opens_on_Diagram_with_the_aggregate_in_its_band, seam:dotnet:Backlog.UI.Components.UnitTests.DomainModelViewTests.Diagram_is_headed_by_the_root_and_draws_its_parts_as_a_tree_around_its_card, seam:dotnet:Backlog.UI.Components.UnitTests.DomainModelViewTests.All_fields_on_the_root_card_opens_Fields, unit:dotnet:Backlog.UI.Components.UnitTests.DomainModelArrangementTests.Each_type_the_root_names_by_id_sits_outside_the_band_once, unit:dotnet:Backlog.UI.Components.UnitTests.DomainModelArrangementTests.A_part_s_own_ids_are_the_part_s_detail_not_the_aggregate_s_references, unit:dotnet:Backlog.UI.Components.UnitTests.DomainModelArrangementTests.An_id_points_at_the_chapter_whose_alias_or_heading_names_it, unit:dotnet:Backlog.UI.Components.UnitTests.DomainModelArrangementTests.A_class_no_band_holds_is_drawn_outside_every_aggregate, seam:dotnet:Backlog.UI.Components.UnitTests.DomainModelViewTests.A_class_no_aggregate_holds_is_a_card_outside_every_band, unit:dotnet:Backlog.UI.Components.UnitTests.DomainModelArrangementTests.Every_model_in_this_repository_arranges, seam:dotnet:Backlog.UI.Components.UnitTests.DomainModelViewTests.A_service_card_on_Diagram_says_what_calls_it, unit:dotnet:Backlog.UI.Components.UnitTests.DomainChapterContractsTests.A_domain_service_is_captioned_by_the_first_sentence_of_how_it_runs]
```

The system SHALL open a Model row on a Diagram tab beside Fields and Events, drawing each aggregate root in its boundary with its parts, the types it names by id outside, and the domain services below.

#### Scenario: An aggregate with parts and references

- **Given** a `classDiagram` composing *SubItem* into the root *Task* as `"0..*"`
- **And** a dashed line from *Task* to *Task*
- **When** the reader opens Model
- **Then** Diagram is open with *SubItem* inside *Task*'s boundary marked `0..*`
- **And** the dashed reference sits outside it

#### Scenario: Each type named by id once

- **Given** a root *Task* whose `depends_on` ids and dashed line point at *Task*
- **And** whose `repo_ids` a *Repository* chapter's `aliases` hold
- **When** the reader opens Model
- **Then** *Task* and *Repository* sit outside the boundary once each

#### Scenario: A part's own ids are the part's detail

- **Given** a part *ProjectionRef* of *Task* with its own `repo_id`
- **When** the reader opens Model
- **Then** nothing outside the boundary stands for that `repo_id`

#### Scenario: A class no aggregate holds

- **Given** a `classDiagram` with the aggregate root *Device* and the uncomposed value object *OwnerScope*
- **And** *TaskChange* with no stereotype
- **When** the reader opens Model
- **Then** *OwnerScope* and *TaskChange* are cards outside every boundary
- **And** *TaskChange* is marked as another context's type

#### Scenario: A diagram the view cannot read

- **Given** a `model.md` whose `classDiagram` names no aggregate root
- **When** the reader opens Model
- **Then** Diagram draws the fence with mermaid

#### Scenario: What calls a service

- **Given** a `domain-service` chapter *Occurrence Spawning* whose prose says *Invocation semantics: called when a repeat is ticked. No mediator.*
- **When** the reader opens Model
- **Then** *Occurrence Spawning*'s card on Diagram is captioned *Called when a repeat is ticked*

### Requirement: Fields groups each class's attributes by kind

```meta
type: requirement
tests: [unit:dotnet:Backlog.UI.Components.UnitTests.DomainModelFieldsTests.Attributes_are_grouped_by_kind_in_the_tab_order, seam:dotnet:Backlog.UI.Components.UnitTests.DomainModelViewTests.Fields_groups_each_class_and_carries_the_notes_and_how_the_services_run, seam:dotnet:Backlog.UI.Components.UnitTests.DomainModelViewTests.Fields_reads_the_model_files_purpose_groups_with_meanings_and_rule_counts, unit:dotnet:Backlog.UI.Components.UnitTests.DomainFieldBoardTests.A_fields_chapter_reads_into_purpose_groups_with_their_question_meanings_and_rule_links, unit:dotnet:Backlog.UI.Components.UnitTests.DomainFieldBoardTests.The_rule_index_counts_the_invariants_under_each_heading, integration:dotnet:Backlog.Desktop.UI.UnitTests.DomainViewModelPageTests.Fields_and_Events_read_the_model_notes_and_the_contexts_domain_chapters, seam:dotnet:Backlog.UI.Components.UnitTests.DomainModelViewTests.How_a_service_runs_says_why_it_is_one_and_what_it_raises, unit:dotnet:Backlog.UI.Components.UnitTests.DomainChapterContractsTests.A_domain_service_says_why_it_is_one_from_its_because_sentence, unit:dotnet:Backlog.UI.Components.UnitTests.DomainChapterContractsTests.A_domain_service_is_looked_up_by_its_own_chapter_and_its_related, seam:dotnet:Backlog.UI.Components.UnitTests.DomainRulesInPlaceTests.A_service_relies_on_the_rules_about_what_it_names_grouped_as_always_true_groups_them, seam:dotnet:Backlog.UI.Components.UnitTests.DomainRulesInPlaceTests.How_a_service_runs_says_what_it_relies_on_and_opens_those_rules_in_place]
```

The system SHALL list on Model's Fields tab the root's fields in the purpose groups the model file writes, else grouped by type, beside what the root owns and a how-it-runs card per domain service.

#### Scenario: A task's purpose groups

- **Given** a `## Fields` group *Work state* asking *Where is the work?*
- **And** its `status` bullet links two invariants
- **When** the reader picks Fields on Model
- **Then** *Work state* asks *Where is the work?* with *status* reading *2 rules*

#### Scenario: A field no group names

- **Given** the root *Task* has `+Date due_on`, which no group names
- **When** the reader picks Fields on Model
- **Then** *due_on* stands under *Other fields* as a *date*

#### Scenario: A task's fields with no Fields chapter

- **Given** a root *Task* with `+Date due_on`, `+List~Id~ depends_on`, `+TaskStatus status` and `+String title`
- **And** no `## Fields` chapter
- **When** the reader picks Fields
- **Then** *due_on* is under Dates and times, *depends_on* under Ids pointing elsewhere
- **And** *status* under Vocabularies, *title* under Other values

#### Scenario: How a service runs

- **Given** *Occurrence Spawning*'s chapter says *Invocation semantics: called synchronously by the use case that completes the task.*
- **When** the reader picks Fields
- **Then** its card under *Domain services · how they run* reads *Called synchronously by the use case that completes the task.* under Invocation

#### Scenario: Why a service

- **Given** a `domain-service` chapter *Projection* that says *It is a service because it spans several downstream artifacts.*
- **When** the reader picks Fields on Model
- **Then** its card's Why a service reads *It spans several downstream artifacts.*

#### Scenario: What a service raises

- **Given** *Projection* raises the documented events *TaskProjected* and *TaskCompleted*
- **When** the reader picks Fields on Model
- **Then** its card's Raises reads *TaskProjected · TaskCompleted — documented, not emitted*

#### Scenario: What a service relies on

- **Given** *Projection*'s `related` names *Order Line*, which two *Order* rules are about
- **When** the reader picks Fields
- **Then** its card's Relies on reads *Order · Order Line (2)*
- **And** pressing it shows the two rules in place, each linking to its row on Always true

### Requirement: Fields lists each class when no root is drawn

```meta
type: requirement
related: [.devbook/domain/devbook/features.md#domain-view-by-unit]
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DomainViewModelPageTests.A_fence_with_no_aggregate_root]
```

When a model's fence names no aggregate root, the Fields tab SHALL list each class that holds state with its attributes grouped by kind.

#### Scenario: A fence with no aggregate root

- **Given** a `classDiagram` naming no aggregate root that holds *Device* with two attributes
- **When** the reader picks Fields on Model
- **Then** *Device* is listed with its attributes grouped by kind

### Requirement: Events reads each event as a contract

```meta
type: requirement
tests: [seam:dotnet:Backlog.UI.Components.UnitTests.DomainModelViewTests.Events_reads_each_event_as_a_contract, unit:dotnet:Backlog.UI.Components.UnitTests.DomainChapterContractsTests.A_domain_event_reads_as_a_contract, seam:dotnet:Backlog.UI.Components.UnitTests.DomainModelViewTests.Events_says_what_the_context_listens_to, unit:dotnet:Backlog.UI.Components.UnitTests.DomainEventIndexTests.A_context_listens_to_the_published_languages_another_context_supplies, unit:dotnet:Backlog.UI.Components.UnitTests.DomainEventIndexTests.An_event_reads_when_it_fires_who_consumes_it_and_its_payload_as_rows, integration:dotnet:Backlog.Desktop.UI.UnitTests.DomainViewModelPageTests.Fields_and_Events_read_the_model_notes_and_the_contexts_domain_chapters, unit:dotnet:Backlog.UI.Components.UnitTests.DomainEventIndexTests.An_event_fires_on_the_moves_a_lifecycle_raises_it_on, seam:dotnet:Backlog.UI.Components.UnitTests.DomainModelViewTests.Events_says_which_move_an_event_would_fire_on, seam:dotnet:Backlog.UI.Components.UnitTests.DomainModelViewTests.An_asked_event_opens_Events_on_its_contract, seam:dotnet:Backlog.UI.Components.UnitTests.DomainModelViewTests.Events_names_each_raiser_with_its_kind, unit:dotnet:Backlog.UI.Components.UnitTests.DomainChapterContractsTests.An_events_raisers_carry_the_kind_of_chapter_they_are, seam:dotnet:Backlog.UI.Components.UnitTests.DomainModelViewTests.A_move_an_event_fires_on_opens_its_lifecycle_on_the_Domain_page, integration:dotnet:Backlog.Desktop.UI.UnitTests.DomainViewModelPageTests.A_move_an_event_fires_on_opens_its_lifecycle_on_the_Domain_page, seam:dotnet:Backlog.UI.Components.UnitTests.DomainUnitPageTests.A_lifecycle_the_host_asks_for_takes_focus_on_About]
```

The system SHALL list on Model's Events tab each domain event of the context with what raises it, its consumers and whether it is emitted, the picked one's contract beneath, and what the context listens to.

#### Scenario: A documented event

- **Given** a `domain-event` chapter *StatusChanged* raised by the aggregate *Task*
- **And** its context says it publishes no domain events yet
- **When** the reader picks Events on Model
- **Then** *StatusChanged* is raised by *Task*
- **And** it shows its payload and consumers
- **And** it is marked *Documented*

#### Scenario: Who raises it, by kind

- **Given** a `domain-event` chapter *TaskProjected* raised by the domain service *Projection* and the aggregate *Task*
- **When** the reader opens Model, picks Events and picks *TaskProjected*
- **Then** the contract reads it is raised by *Projection service* and *Task aggregate*

#### Scenario: Following a move to its lifecycle

- **Given** a Tasks `domain.md` whose *Task* lifecycle raises *TaskProjected* on *Ready → In progress*
- **When** the reader picks *TaskProjected* on Events and presses *Ready → In progress* under *Would fire on*
- **Then** the Domain page opens on *Task*'s About with that lifecycle focused

#### Scenario: An emitted event

- **Given** *Task*'s chapter says it emits *TaskProjected*
- **And** no chapter says it is not emitted yet
- **And** *Task*'s lifecycle raises it on *Ready → In progress*
- **When** the reader picks *TaskProjected* on Events
- **Then** it is marked *Emitted*
- **And** that move stands under *Fires on*

#### Scenario: Opening Events

- **Given** a context with two domain events
- **When** the reader picks Events on Model
- **Then** the first event's contract shows beneath the index

#### Scenario: What the context listens to

- **Given** a row of the context's `dependencies.md` in which *Repositories* supplies a published language
- **When** the reader picks Events on Model
- **Then** *What ‹context› listens to* lists that row

### Requirement: The Features page opens on its title, lead and legend

```meta
type: requirement
tests: [seam:dotnet:Backlog.UI.Components.UnitTests.DomainFeatureBoardTests.The_page_title_names_the_context_and_the_lead_counts_its_features, seam:dotnet:Backlog.UI.Components.UnitTests.DomainFeatureBoardTests.Without_a_context_name_the_page_title_is_Features, integration:dotnet:Backlog.Desktop.UI.UnitTests.DomainViewFeaturesPageTests.The_Features_row_opens_the_board_in_columns_with_each_cards_proof, seam:dotnet:Backlog.UI.Components.UnitTests.DomainFeatureBoardTests.The_legend_names_a_flag_and_a_setting_apart]
```

The system SHALL open the Features page on a title naming its context, a lead counting its features, and a legend telling the flag and setting chips, the requirement tally and the Proposed mark apart.

#### Scenario: Opening the Features of Tasks

- **Given** a context *Tasks* whose `features.md` holds two features
- **When** the reader opens Features
- **Then** the page is titled *What Tasks lets a person do*
- **And** its lead begins *2 features and their sub-features*

#### Scenario: A context with no name

- **Given** a `features.md` whose context has no name
- **When** the reader opens Features
- **Then** the page is titled *Features*

### Requirement: Features stand in columns by what they build on

```meta
type: requirement
tests: [unit:dotnet:Backlog.UI.Components.UnitTests.DomainFeaturesTests.Features_stand_in_columns_by_what_they_build_on_in_the_context, unit:dotnet:Backlog.UI.Components.UnitTests.DomainFeaturesTests.A_deprecated_feature_goes_to_the_end_of_its_column_and_a_proposed_one_says_so, unit:dotnet:Backlog.UI.Components.UnitTests.DomainFeaturesTests.A_card_counts_its_sub_features_and_names_its_flag_or_setting, unit:dotnet:Backlog.UI.Components.UnitTests.DomainFeaturesTests.A_card_counts_its_requirements_and_how_many_are_proved_from_their_tests, unit:dotnet:Backlog.UI.Components.UnitTests.DomainFeaturesTests.A_split_file_reads_its_one_feature_with_the_depth_the_base_file_gives_it, seam:dotnet:Backlog.UI.Components.UnitTests.DomainFeatureBoardTests.Cards_stand_in_columns_with_their_counts_flag_and_proof, seam:dotnet:Backlog.UI.Components.UnitTests.DomainFeatureBoardTests.A_proposed_card_is_dashed_and_deprecated_features_gather_at_the_end_of_the_last_column, seam:dotnet:Backlog.UI.Components.UnitTests.DomainFeatureBoardTests.A_column_left_with_only_deprecated_features_is_not_drawn, seam:dotnet:Backlog.UI.Components.UnitTests.DomainFeatureBoardTests.A_flag_and_a_setting_chip_lead_with_their_kinds_glyph_and_name_it_to_a_listener, seam:dotnet:Backlog.UI.Components.UnitTests.FlagIconTests, seam:dotnet:Backlog.UI.Components.UnitTests.DomainFeatureBoardTests.A_card_shows_no_summary_and_no_tally_without_requirements, seam:dotnet:Backlog.UI.Components.UnitTests.DomainFeatureBoardTests.A_picked_proposed_card_carries_the_selected_class, integration:dotnet:Backlog.Desktop.UI.UnitTests.DomainViewFeaturesPageTests.The_Features_row_opens_the_board_in_columns_with_each_cards_proof, integration:dotnet:Backlog.Desktop.UI.UnitTests.DomainViewFeaturesPageTests.A_split_features_file_reads_its_one_feature_in_the_column_the_base_file_gives_it]
```

The system SHALL draw features in columns by how many of the context's features each builds on, each card with its title, sub-features, gate and requirement tally, proposed ones dashed and deprecated ones boxed last.

#### Scenario: Three levels

- **Given** *Checkout* depends on *Ordering* and *Quotes* on *Checkout*
- **And** the deprecated *Fax orders* depends on nothing
- **When** the reader opens Features
- **Then** *Ordering*, *Checkout* and *Quotes* fill the first three columns
- **And** *Fax orders* is struck through in the closing *Deprecated · 1* box

#### Scenario: A card's proof

- **Given** *Checkout*, behind the flag *New checkout*, has two sub-features
- **And** two requirements, one naming a test
- **When** the reader opens Features
- **Then** the card says 2 sub-features, *New checkout* and 2 req · 1 tested
- **And** a feature with no requirements shows no tally

### Requirement: Picking a feature shows its detail

```meta
type: requirement
tests: [unit:dotnet:Backlog.UI.Components.UnitTests.DomainFeaturesTests.The_detail_names_what_it_builds_on_and_the_model_chapters_its_related_names, seam:dotnet:Backlog.UI.Components.UnitTests.DomainFeatureBoardTests.Picking_a_card_opens_its_detail_and_reports_the_pick, seam:dotnet:Backlog.UI.Components.UnitTests.DomainFeatureBoardTests.Following_a_chapter_in_the_detail_hands_its_reference_to_the_host, seam:dotnet:Backlog.UI.Components.UnitTests.DomainFeatureBoardTests.The_gate_reads_its_link_then_its_kind_as_separate_words, seam:dotnet:Backlog.UI.Components.UnitTests.DomainFeatureBoardTests.The_promises_pane_counts_the_requirements_and_bars_how_many_a_test_proves, integration:dotnet:Backlog.Desktop.UI.UnitTests.DomainViewFeaturesPageTests.A_features_requirements_link_opens_Requirements_on_that_features_group, unit:dotnet:Backlog.UI.Components.UnitTests.DomainFeaturesTests.A_feature_names_the_decision_records_its_related_names_by_number, unit:dotnet:Backlog.UI.Components.UnitTests.DomainFeaturesTests.A_gate_reads_its_chapters_scope_and_default_from_context_md, unit:dotnet:Backlog.UI.Components.UnitTests.DomainFeaturesTests.A_gate_in_another_context_names_only_its_kind, seam:dotnet:Backlog.UI.Components.UnitTests.DomainFeatureBoardTests.The_detail_says_which_records_decided_it_and_follows_one, seam:dotnet:Backlog.UI.Components.UnitTests.DomainFeatureBoardTests.A_feature_naming_no_record_draws_no_decided_in_row, seam:dotnet:Backlog.UI.Components.UnitTests.DomainFeatureBoardTests.The_gate_line_reads_its_kind_scope_and_default]
```

The system SHALL show for the picked feature what it builds on, its gate, the model chapters and decision records its `related` names, its sub-features, and its requirement count with how many a test proves.

#### Scenario: Picking Checkout

- **Given** *Checkout*, behind the flag *New checkout*, depends on *Ordering*
- **And** its `related` names the aggregate *Order*
- **When** the reader picks *Checkout* on Features
- **Then** the detail names *Ordering* under Builds on and *Order* under Model it uses
- **And** Gated by reads *New checkout · flag*

#### Scenario: Picking a feature a decision settled

- **Given** *Checkout*, whose `related` names `.devbook/architecture/adr/0012-one-step-checkout.md`, behind the flag *New checkout* whose chapter states `default: off`
- **When** the reader picks it
- **Then** Gated by reads *New checkout · flag · default off*
- **And** Decided in reads *ADR 0012*

#### Scenario: A feature nothing gates

- **Given** *Ordering*, behind no flag and configured by no setting
- **When** the reader picks it on Features
- **Then** Gated by reads *Always on*

### Requirement: Requirements read per feature with their proof

```meta
type: requirement
tests: [seam:dotnet:Backlog.UI.Components.UnitTests.DomainRequirementsTests.A_requirements_file_reads_one_group_per_feature_with_its_tally, seam:dotnet:Backlog.UI.Components.UnitTests.DomainRequirementsTests.A_requirement_reads_its_shall_sentence_and_whether_a_test_proves_it, seam:dotnet:Backlog.UI.Components.UnitTests.DomainRequirementsTests.A_scenario_reads_as_given_when_then_rows_with_an_and_clause_split_into_bullets, seam:dotnet:Backlog.UI.Components.UnitTests.DomainRequirementsTests.An_and_row_joins_the_row_above_it, seam:dotnet:Backlog.UI.Components.UnitTests.DomainRequirementsTests.A_clause_is_not_split_inside_a_code_span_or_emphasis, seam:dotnet:Backlog.UI.Components.UnitTests.DomainRequirementsTests.A_split_requirements_file_reads_its_one_feature, seam:dotnet:Backlog.UI.Components.UnitTests.DomainRequirementsTests.Requirements_written_straight_under_the_title_are_one_group, seam:dotnet:Backlog.UI.Components.UnitTests.DomainFeatureBoardTests.Requirements_read_per_feature_with_the_shall_sentence_and_proof, seam:dotnet:Backlog.UI.Components.UnitTests.DomainFeatureBoardTests.A_scenario_reads_as_rows_with_an_and_clause_as_bullets, seam:dotnet:Backlog.UI.Components.UnitTests.DomainFeatureBoardTests.Picking_another_feature_shows_its_requirements, seam:dotnet:Backlog.UI.Components.UnitTests.DomainRequirementsTests.A_group_reads_the_gate_of_the_feature_it_names, seam:dotnet:Backlog.UI.Components.UnitTests.DomainRequirementsTests.A_group_naming_no_feature_or_an_ungated_one_shows_no_gate, integration:dotnet:Backlog.Desktop.UI.UnitTests.DomainViewFeaturesPageTests.The_requirements_header_names_the_features_flag]
```

The system SHALL show a requirements row per feature with its gate, each requirement's SHALL sentence and whether a test proves it, and each scenario as Given, When and Then rows split per clause.

#### Scenario: A proved requirement

- **Given** a requirement naming one test
- **And** its Then row joins *the payment is refused* and *the order stays paid* with a comma
- **When** the reader opens Requirements
- **Then** the requirement is marked Test linked
- **And** its Then row holds one bullet per clause

### Requirement: Requirements read as the design lays them out

```meta
type: requirement
tests: [seam:dotnet:Backlog.UI.Components.UnitTests.DomainFeatureBoardTests.The_page_opens_on_its_summary_and_sets_the_shall_word_apart, seam:dotnet:Backlog.UI.Components.UnitTests.DomainFeatureBoardTests.A_long_feature_opens_two_requirements_and_lists_the_rest_as_rows, seam:dotnet:Backlog.UI.Components.UnitTests.DomainRequirementsTests.A_shall_sentence_splits_around_its_first_shall_outside_code, seam:dotnet:Backlog.UI.Components.UnitTests.DomainRequirementsTests.The_page_opens_on_a_card_counting_the_rules_its_features_lean_on, seam:dotnet:Backlog.UI.Components.UnitTests.DomainRequirementsTests.No_rule_card_shows_when_no_feature_leans_on_one, seam:dotnet:Backlog.UI.Components.UnitTests.DomainRequirementsTests.The_rule_card_opens_the_domain_page_on_always_true]
```

The system SHALL open the Requirements page on a card counting the requirements and those a test proves, a card counting the rules its features lean on, the features by tested count, and a card per requirement.

#### Scenario: A feature with seven requirements

- **Given** a feature with seven requirements
- **When** the reader opens it on Requirements
- **Then** the first two read as cards, four more as rows reading Show
- **And** a last row reads *and 1 more in* it
- **And** pressing a row opens that requirement in place

#### Scenario: The rule card opens Always true

- **Given** a requirements file whose features lean on two of *Task*'s rules
- **When** the reader presses the *What is always true* card reading *2 rules · on Domain*
- **Then** the Domain page opens on *Task* with Always true picked

### Requirement: A feature's rules show under it

```meta
type: requirement
tests: [seam:dotnet:Backlog.UI.Components.UnitTests.DomainRequirementsTests.A_sentence_explaining_invariants_gives_way_to_the_units_always_true_link, seam:dotnet:Backlog.UI.Components.UnitTests.DomainRequirementsTests.A_group_with_no_invariants_explained_or_aggregate_named_links_no_unit, seam:dotnet:Backlog.UI.Components.UnitTests.DomainRequirementsTests.A_sentence_naming_rules_no_unit_here_holds_stays, seam:dotnet:Backlog.UI.Components.UnitTests.DomainFeatureBoardTests.The_rules_in_place_replace_the_invariants_sentence_and_link_each_to_its_row, seam:dotnet:Backlog.UI.Components.UnitTests.DomainFeatureBoardTests.An_aggregate_can_be_opened_on_always_true, integration:dotnet:Backlog.Desktop.UI.UnitTests.DomainViewFeaturesPageTests.Requirements_read_as_rows_and_a_rule_shown_in_place_opens_its_row_on_Always_true, seam:dotnet:Backlog.UI.Components.UnitTests.DomainRequirementsTests.A_term_an_aggregates_rules_are_about_links_that_aggregate_with_its_rule_count, seam:dotnet:Backlog.UI.Components.UnitTests.DomainRequirementsTests.A_chapter_inside_an_aggregate_links_that_aggregate, seam:dotnet:Backlog.UI.Components.UnitTests.DomainRequirementsTests.A_chapter_inside_an_aggregate_with_no_rules_links_nothing, seam:dotnet:Backlog.UI.Components.UnitTests.DomainRequirementsTests.What_is_always_true_lists_the_rules_in_place_and_counts_them, seam:dotnet:Backlog.UI.Components.UnitTests.DomainRequirementsTests.A_rule_shown_in_place_opens_on_where_it_is_enforced_and_links_to_its_row_on_always_true, seam:dotnet:Backlog.UI.Components.UnitTests.DomainRequirementsTests.A_file_outside_the_domain_its_rules_are_about_links_the_aggregate]
```

The system SHALL show under a requirements group's heading, in place of its invariants sentence, What is always true: the counted rules about what the group or its feature names, each opening where it is enforced.

#### Scenario: The rules a task keeps

- **Given** a requirements group saying *The rules a task keeps are its invariants*
- **When** the reader follows one of its rules to Always true
- **Then** the Domain page opens on *Task* with that rule's row marked
- **And** the group's sentence is not shown

#### Scenario: A feature naming a term the rules are about

- **Given** a feature whose `related` names the term *My Day*
- **And** a group of *Task*'s rules names it too
- **When** the reader opens it on Requirements
- **Then** What is always true counts that group's rules *· on Domain*
- **And** it lists each with its mark

### Requirement: A unit's rules show wherever they apply

```meta
type: requirement
tests: [seam:dotnet:Backlog.UI.Components.UnitTests.DomainRulesInPlaceTests.The_rules_about_a_concept_are_those_its_enforced_at_line_or_its_group_names, seam:dotnet:Backlog.UI.Components.UnitTests.DomainRulesInPlaceTests.The_rules_about_a_unit_are_every_rule_on_its_always_true, seam:dotnet:Backlog.UI.Components.UnitTests.DomainRulesInPlaceTests.Each_rule_knows_its_row_on_always_true, seam:dotnet:Backlog.UI.Components.UnitTests.DomainRulesInPlaceTests.A_list_draws_each_rule_as_always_true_does_and_shows_three_before_the_rest, seam:dotnet:Backlog.UI.Components.UnitTests.DomainRulesInPlaceTests.A_list_one_past_the_limit_shows_every_rule, seam:dotnet:Backlog.UI.Components.UnitTests.DomainRulesInPlaceTests.A_row_opens_on_where_the_rule_is_enforced_and_links_to_its_row, seam:dotnet:Backlog.UI.Components.UnitTests.DomainRulesInPlaceTests.Always_true_marks_the_rule_a_link_opened_it_on, seam:dotnet:Backlog.UI.Components.UnitTests.DomainRulesInPlaceTests.A_member_cards_rule_count_opens_its_rules_in_place_and_each_lands_on_always_true, seam:dotnet:Backlog.UI.Components.UnitTests.DomainRulesInPlaceTests.The_host_can_open_a_unit_on_a_rule, seam:dotnet:Backlog.UI.Components.UnitTests.DomainRulesInPlaceTests.A_domain_service_shows_what_is_always_true_of_the_units_it_touches, seam:dotnet:Backlog.UI.Components.UnitTests.DomainRulesInPlaceTests.A_glossary_rows_rule_count_opens_its_rules_in_place, seam:dotnet:Backlog.UI.Components.UnitTests.DomainRulesInPlaceTests.How_a_service_runs_says_what_it_relies_on_and_opens_those_rules_in_place, seam:dotnet:Backlog.UI.Components.UnitTests.DomainRulesInPlaceTests.A_fields_rule_count_opens_the_fields_rules_in_place_marked, seam:dotnet:Backlog.UI.Components.UnitTests.DomainRulesInPlaceTests.A_fields_rule_no_invariants_file_holds_reads_as_its_heading_unmarked, seam:dotnet:Backlog.UI.Components.UnitTests.DomainRulesInPlaceTests.A_requirements_link_to_one_rule_shows_that_rule_alone, seam:dotnet:Backlog.UI.Components.UnitTests.DomainRulesInPlaceTests.A_parts_rule_count_on_the_diagram_opens_its_rules_in_place, seam:dotnet:Backlog.UI.Components.UnitTests.DomainRulesInPlaceTests.A_features_detail_shows_what_is_always_true_of_what_it_uses]
```

The system SHALL show the rules about a thing on every page that draws it, each as its claim and mark linking to its Always true row, three shown before the rest, or all four when four.

#### Scenario: A field's rules on Model

- **Given** a `status` field linking two *Order* rules, one tested and one `open`
- **When** the reader opens Fields and presses *2 rules* on `status`
- **Then** the two rules show under the row marked ✓ and ?
- **And** pressing one shows where it is enforced

#### Scenario: A member's rules on About

- **Given** an *Order* aggregate owning *Order Line*
- **And** two rules enforced at `OrderLine`
- **When** the reader presses *2 rules* on the *Order Line* card and follows the first rule
- **Then** the rules show on the card
- **And** Always true opens with that rule's row marked

#### Scenario: A long list

- **Given** a thing five rules are about
- **When** the reader opens its rules
- **Then** three show
- **And** *2 more rules* shows the other two

### Requirement: The context map reads as a map and as a list

```meta
type: requirement
tests: [seam:dotnet:Backlog.UI.Components.UnitTests.ContextMapTests, integration:dotnet:Backlog.Desktop.UI.UnitTests.DomainViewContextMapPageTests, seam:dotnet:Backlog.UI.Components.UnitTests.ContextMapTests.A_folder_the_map_names_nowhere_is_still_a_context_with_no_line, integration:dotnet:Backlog.Desktop.UI.UnitTests.DomainViewContextMapPageTests.Every_context_folder_of_the_repositorys_own_devbook_is_listed, seam:dotnet:Backlog.UI.Components.UnitTests.ContextMapWorkspaceTests.A_context_whose_element_is_a_composition_is_listed_as_one_with_its_lines, seam:dotnet:Backlog.UI.Components.UnitTests.ContextMapTests.A_folder_the_fence_labels_a_composition_is_listed_as_one, seam:dotnet:Backlog.UI.Components.UnitTests.ContextMapTests.A_folder_the_list_of_parts_that_are_not_contexts_calls_a_composition_is_listed_as_one, seam:dotnet:Backlog.UI.Components.UnitTests.ContextMapTests.List_names_a_composition_last_and_counts_it_among_no_parts_and_Map_marks_its_card, seam:dotnet:Backlog.UI.Components.UnitTests.ContextMapTests.Only_a_bullet_calling_a_part_a_composition_and_a_labelled_node_make_one]
```

The system SHALL offer the context map as a Map tab drawing the contexts as cards joined by their relations and a List tab naming them by kind, every context folder included and no pattern name shown.

#### Scenario: A context folder the map names nowhere

- **Given** the context folders *capture*, *inbox* and *ledger*
- **And** a context map naming Capture and Inbox only
- **When** the reader opens Context map
- **Then** Map draws Ledger's card as supporting with no line
- **And** List names Ledger among the supporting contexts with no "Why"

#### Scenario: A context folder the map names as a composition

- **Given** a context map whose fence labels Calendar *composition, not a context*
- **When** the reader opens Context map
- **Then** Map marks Calendar's card a composition, not supporting
- **And** List names Calendar outside the core and supporting groups
- **And** Calendar's page states no subdomain type

#### Scenario: Contracts by their short names

- **Given** a published-languages row whose contract cell is `.devbook/domain/capture/domain.md#itemcaptured`
- **And** a fence edge labelled *ItemCaptured*
- **When** the reader opens List on Context map
- **Then** the row's contract reads `ItemCaptured` with no path
- **And** picking it opens that chapter

#### Scenario: A rule as a card

- **Given** a strategic rule *Only the owning context defines a published language. Consumers conform to that contract.*
- **When** the reader opens List
- **Then** a card is titled *Only the owning context defines a published language* and reads *Consumers conform to that contract.* beneath it

#### Scenario: Switching to the list

- **Given** a domain folder with three bounded contexts
- **When** the reader opens Context map and picks List
- **Then** the three contexts are listed in reading order

#### Scenario: Reading a line and zooming to a context

- **Given** a fence drawing `Inbox -->|OHS + Published Language| Tasks`
- **And** Inbox's row for Tasks says *A triaged item becomes a draft task*
- **When** the reader points at Inbox
- **Then** lines not touching Inbox fade
- **And** the Inbox–Tasks line reads that why, not *OHS*

#### Scenario: Picking a card on the map

- **Given** the Context map is open
- **When** the reader picks the Tasks card
- **Then** the Tasks page opens on its neighbours

#### Scenario: Parts of the product

- **Given** a context map with four bounded contexts and two relationships
- **When** the reader opens Context map
- **Then** Map's sentence begins *4 parts of the product and how they rely on each other*
- **And** List's begins *4 parts of the product and 2 relationships*

#### Scenario: Following a contract's owner

- **Given** a row naming Tasks owner of the documented *TaskCompleted*
- **And** one naming Sync owner of `SyncRoutes`
- **When** the reader presses the Tasks owner on List
- **Then** Model opens on Events at *TaskCompleted*
- **When** the reader presses the Sync owner
- **Then** the Sync page opens

### Requirement: A lifecycle draws as one row of states

```meta
type: requirement
tests: [seam:dotnet:Backlog.UI.Components.UnitTests.DomainFlowsTests.Moves_between_neighbours_run_straight_forward_on_top_and_back_underneath_and_the_restore_loop_runs_outermost_above, seam:dotnet:Backlog.UI.Components.UnitTests.DomainFlowsTests.A_way_back_over_a_state_runs_in_a_lane_below_the_row, seam:dotnet:Backlog.UI.Components.UnitTests.DomainFlowsTests.A_state_box_reads_its_alias_its_description_and_its_class, seam:dotnet:Backlog.UI.Components.UnitTests.DomainFlowsTests.An_event_in_a_label_is_a_chip_under_its_transition_dashed_until_it_is_emitted, seam:dotnet:Backlog.UI.Components.UnitTests.DomainFlowsTests.A_way_in_from_several_states_under_one_label_is_one_note_not_an_arc_each, seam:dotnet:Backlog.UI.Components.UnitTests.DomainFlowsTests.A_one_line_note_is_a_caption_under_its_state_and_a_start_into_the_first_state_is_not_drawn, seam:dotnet:Backlog.UI.Components.UnitTests.DomainFlowsTests.The_row_scales_to_its_column_rather_than_scrolling, seam:dotnet:Backlog.UI.Components.UnitTests.DomainFlowsTests.Marks_that_would_meet_under_the_row_take_separate_lines, seam:dotnet:Backlog.UI.Components.UnitTests.DomainFlowsTests.A_diagram_the_row_cannot_hold_is_left_to_mermaid, integration:dotnet:Backlog.Desktop.UI.UnitTests.DomainViewModelPageTests.An_event_chip_on_a_unit_opens_Model_on_that_events_contract]
```

The system SHALL draw each `stateDiagram-v2` a domain chapter opens with, unless it has composite states, a fork or a note block, as one row of states fitting its column, with a legend.

#### Scenario: A lifecycle with a restore

- **Given** a domain chapter whose `stateDiagram-v2` runs *Draft* to *Ready* to *Done* and back from *Done* to *Draft* as *Restored*
- **When** the reader opens the unit's About
- **Then** *Draft*, *Ready* and *Done* stand in one row
- **And** *Restored* loops round the outside above it

#### Scenario: An event in a label is a chip under its transition

- **Given** a lifecycle whose *Ready* to *In progress* label reads *started (TaskProjected, not yet emitted)*
- **When** the reader opens the unit's About
- **Then** the move reads *started* with a dashed *TaskProjected* chip under it
- **And** pressing the chip opens Model on Events at *TaskProjected*'s contract

#### Scenario: A way in from several states under one label is one note

- **Given** *Draft*, *Ready* and *In progress* each go to *Archived* under one label
- **When** the reader opens the unit's About
- **Then** one note says *Also into Archived: Draft, Ready and In progress* in place of three arcs

### Requirement: A unit draws the flows its chapter opens with

```meta
type: requirement
related: [.devbook/architecture/adr/0090-devbook-views-c4-zoom-and-the-domain-view.md]
tests: [seam:dotnet:Backlog.UI.Components.UnitTests.DomainUnitPageTests.About_draws_the_lifecycle_and_the_members_flows_the_chapter_opens_with, seam:dotnet:Backlog.UI.Components.UnitTests.DomainUnitPageTests.A_service_page_draws_the_process_its_chapter_opens_with, seam:dotnet:Backlog.UI.Components.UnitTests.DomainUnitPageTests.A_unit_that_draws_nothing_has_no_flow_section, seam:dotnet:Backlog.UI.Components.UnitTests.DomainFlowFiguresTests.A_chapter_opens_with_its_flows_titled_by_their_bold_line, seam:dotnet:Backlog.UI.Components.UnitTests.DomainFlowFiguresTests.A_flow_with_no_bold_line_is_titled_by_its_chapter, seam:dotnet:Backlog.UI.Components.UnitTests.DomainFlowFiguresTests.Every_diagram_in_the_repository_domain_files_is_drawn_in_the_lifecycle_style]
```

The system SHALL draw every state diagram, flowchart and sequence a unit's chapter holds below its card or summary in the lifecycle style, titled by its bold line or chapter heading, and no flow section when none.

#### Scenario: A lifecycle in its aggregate's chapter

- **Given** a `## Task` chapter opening with **Task lifecycle** and a `stateDiagram-v2`
- **And** its `### Readiness` opening with **Readiness derivation** and a `flowchart`
- **When** the reader opens Domain on Task
- **Then** About draws *Task lifecycle* as one row of states
- **And** *Readiness derivation · Readiness* as a flowchart

### Requirement: The Glossary lists terms and model chapters A to Z

```meta
type: requirement
tests: [seam:dotnet:Backlog.UI.Components.UnitTests.DomainGlossaryTests.Lists_every_term_and_model_chapter_of_the_context_a_to_z, seam:dotnet:Backlog.UI.Components.UnitTests.DomainGlossaryTests.Each_row_shows_its_kind_its_aliases_as_code_chips_and_its_first_sentence, seam:dotnet:Backlog.UI.Components.UnitTests.DomainGlossaryTests.A_deprecated_term_is_struck_through_and_says_so_in_words, seam:dotnet:Backlog.UI.Components.UnitTests.DomainGlossaryTests.A_proposed_term_carries_a_proposed_badge, seam:dotnet:Backlog.UI.Components.UnitTests.DomainGlossaryTests.The_filter_matches_a_heading_or_an_alias, seam:dotnet:Backlog.UI.Components.UnitTests.DomainGlossaryTests.The_glossary_opens_on_its_lead_and_a_labelled_find_box_hinting_at_aliases, seam:dotnet:Backlog.UI.Components.UnitTests.DomainGlossaryTests.The_show_pills_count_and_narrow_to_model_terms_or_borrowed, seam:dotnet:Backlog.UI.Components.UnitTests.DomainGlossaryTests.A_term_naming_its_own_heading_in_another_context_is_borrowed, seam:dotnet:Backlog.UI.Components.UnitTests.DomainGlossaryTests.A_long_list_shows_fifteen_and_the_rest_behind_more, seam:dotnet:Backlog.UI.Components.UnitTests.DomainGlossaryTests.Terms_that_name_each_other_are_easily_confused_as_one_card_and_a_one_way_pointer_is_not, seam:dotnet:Backlog.UI.Components.UnitTests.DomainGlossaryTests.Reached_from_the_domain_chapter_bar_it_lists_the_split_files_too, seam:dotnet:Backlog.UI.Components.UnitTests.DomainGlossaryTests.A_rows_first_sentence_keeps_its_links_and_follows_them_against_its_own_file, seam:dotnet:Backlog.UI.Components.UnitTests.DomainGlossaryTests.A_model_chapter_opens_the_model_on_fields_and_a_term_does_not, seam:dotnet:Backlog.UI.Components.UnitTests.DomainGlossaryTests.Each_row_opens_the_model_file_its_own_domain_file_pairs_with, seam:dotnet:Backlog.UI.Components.UnitTests.DomainGlossaryTests.With_no_model_file_or_nowhere_to_go_no_row_links_to_the_model, seam:dotnet:Backlog.UI.Components.UnitTests.DomainGlossaryTests.A_domain_file_pairs_with_its_named_model_file_else_model_md, seam:dotnet:Backlog.UI.Components.UnitTests.DomainGlossaryTests.Each_model_kind_names_the_tab_it_opens_on]
```

The system SHALL offer from the Domain page's chapter bar a Glossary listing the context's terms and model chapters A to Z with kind, aliases and first sentence, filterable, borrowed terms and easily confused ones marked.

#### Scenario: Filtering by an alias

- **Given** a term *Customer* with the alias `Client`
- **When** the reader types `client` into the Glossary's filter
- **Then** *Customer* is listed

#### Scenario: Two terms that name each other

- **Given** a term *Basket* whose `related` names *Draft Order*
- **And** *Draft Order*'s `related` names *Basket*
- **When** the reader opens the Glossary
- **Then** Easily confused sets *Basket* beside *Draft Order* in one card, each with its first sentence

#### Scenario: A borrowed word

- **Given** a term *Roadmap Tag* whose `related` names `.devbook/domain/work/domain.plan.md#roadmap-tag`
- **When** the reader presses Borrowed
- **Then** *Roadmap Tag* is listed reading *borrowed from roadmap*
- **And** following that opens the roadmap context's chapter

#### Scenario: A first sentence with a link

- **Given** *Customer*'s first sentence reads *Whoever places the order through `checkout`.*
- **And** *order* links to the *Order* chapter
- **When** the reader opens the Glossary
- **Then** *Customer*'s row reads *Whoever places the order through checkout.*
- **And** *order* opens the *Order* chapter with `checkout` as code

#### Scenario: Opening the model from a row

- **Given** `domain.md`, `domain.invoice.md`, `model.md` and `model.invoice.md`
- **When** the reader presses *Open the model* on *Invoice*
- **Then** `model.invoice.md` opens on Fields
- **When** they press it on the event *OrderPlaced*
- **Then** `model.md` opens on Events at *OrderPlaced*'s contract
- **And** a term's row has no such link

### Requirement: A card carries the remarks of its chapter

```meta
type: requirement
related: [.devbook/domain/devbook/domain.md#remark, .devbook/domain/devbook/requirements.md#remarks-on-a-chapter, .devbook/domain/repositories/requirements.md#requirement-remarks-are-not-written-into-an-archived-devbook]
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DomainViewCardRemarksTests.Leaving_a_remark_on_a_card, integration:dotnet:Backlog.Desktop.UI.UnitTests.DomainViewCardRemarksTests.A_remark_left_in_as_written_on_the_heading, integration:dotnet:Backlog.Desktop.UI.UnitTests.DomainViewCardRemarksTests.A_remark_on_a_paragraph_inside_the_chapter, integration:dotnet:Backlog.Desktop.UI.UnitTests.DomainViewCardRemarksTests.Replying_to_and_resolving_a_remark_from_the_card, integration:dotnet:Backlog.Desktop.UI.UnitTests.DomainViewCardRemarksTests.Editing_and_deleting_a_remark_from_the_card, integration:dotnet:Backlog.Desktop.UI.UnitTests.DomainViewCardRemarksTests.A_remark_left_on_a_named_branch, integration:dotnet:Backlog.Desktop.UI.UnitTests.DomainViewCardRemarksTests.An_archived_repository, integration:dotnet:Backlog.Desktop.UI.UnitTests.DomainViewCardRemarksTests.Starting_a_remark_on_the_words_selected_in_a_card, seam:dotnet:Backlog.UI.Components.UnitTests.DomainCardRemarksTests.The_icon_keeps_the_words_selected_in_its_card]
```

The system SHALL show on each card drawn from a chapter the remarks on all its blocks and their open count, to leave, read, reply to, edit, resolve and delete, storing new ones on its heading or the selected passage.

#### Scenario: Leaving a remark on a card

Proved by: scenarios.md#the-card-counts-the-remark-left-on-it

#### Scenario: A remark left on a card shows in As written

Proved by: scenarios.md#as-written-shows-the-remark-beside-the-chapters-heading

#### Scenario: Resolving a card's only remark

Proved by: scenarios.md#resolving-it-from-the-card-leaves-the-resolved-ring

#### Scenario: A remark left in As written on the heading

- **Given** a remark left in As written on Capture's heading
- **When** the reader opens Features in Unit view
- **Then** Capture's card shows that remark

#### Scenario: A remark on a paragraph inside the chapter

- **Given** an open remark on the second paragraph of *Capture*
- **When** the reader opens Features
- **Then** Capture's card counts 1 and shows the remark

#### Scenario: Replying to and resolving a remark from the card

- **Given** Capture's card shows two open remarks
- **When** the reader replies "Agreed." to one and resolves it there
- **Then** the reply shows under it, by "You"
- **And** the card's remark count reads 1

#### Scenario: Editing and deleting a remark from the card

- **Given** Capture's card shows the reader's remarks "Is this right?" and "Drop this"
- **When** the reader edits the first to "Right?" and deletes the second
- **Then** As written shows "Right?" beside Capture's heading
- **And** "Drop this" shows on neither

#### Scenario: Starting a remark on the words selected in a card

- **Given** the reader selected "then Enter" in the second paragraph Capture's card shows
- **When** they press the comment button beside the selection and keep a remark
- **Then** the card shows the remark with that quote
- **And** As written shows it beside the second paragraph

#### Scenario: A remark left on a named branch

- **Given** Capture's chapter has one remark left on the default branch and one on `feature/remark-kinds`
- **When** the reader opens Features from `feature/remark-kinds`
- **Then** Capture's card shows only the remark left on `feature/remark-kinds`
- **And** a remark left on the card is kept under that branch

#### Scenario: An archived repository

- **Given** `budgetbeheer` is archived and its chapter *Capture* has an open remark
- **When** the reader opens Features
- **Then** Capture's card shows the remark and its count
- **And** offers no way to leave, reply to, edit, resolve or delete a remark

### Requirement: An enum row reads the words before its values

```meta
type: requirement
tests: [unit:dotnet:Backlog.UI.Components.UnitTests.DomainUnitSummaryTests.An_enums_label_is_the_words_before_its_values, seam:dotnet:Backlog.UI.Components.UnitTests.DomainUnitPageTests.An_enum_row_leads_with_its_label_and_links_the_lifecycle_that_draws_it]
```

The system SHALL lead an enum row on About with the words its chapter puts before its values' colon, ending on a link to the lifecycle whose states are its values, and no label when those words cannot serve.

#### Scenario: Task's enums

- **Given** a *Task Status* chapter reading *Lifecycle state: `draft`, `ready`, `in_progress`, `done`*
- **And** a *Weekday* whose values follow no colon
- **When** Task's About opens
- **Then** *Task Status* reads *Lifecycle state* and ends on *How it moves →*
- **And** *Weekday* has no label and no link

### Requirement: About links to how the aggregate moves and is built

```meta
type: requirement
tests: [seam:dotnet:Backlog.UI.Components.UnitTests.DomainUnitPageTests.About_links_to_how_the_aggregate_moves_and_how_it_is_built, integration:dotnet:Backlog.Desktop.UI.UnitTests.DomainViewDomainPageTests.A_split_aggregate_links_to_its_own_model_split, integration:dotnet:Backlog.Desktop.UI.UnitTests.DomainViewDomainPageTests.When_no_name_matches_the_chapters_related_decides_before_model_md, integration:dotnet:Backlog.Desktop.UI.UnitTests.DomainViewDomainPageTests.A_related_entry_on_a_chapter_at_any_level_decides, integration:dotnet:Backlog.Desktop.UI.UnitTests.DomainViewDomainPageTests.The_splits_own_related_is_read_before_its_chapters, integration:dotnet:Backlog.Desktop.UI.UnitTests.DomainViewDomainPageTests.A_name_match_wins_over_related_and_related_naming_no_model_file_falls_back]
```

The system SHALL end an aggregate's About card on links to Always true, How it moves, How it is built and the Glossary, How it is built opening the Model file paired by name, else the one its `related` names.

#### Scenario: Task on an unsplit file

- **Given** a context with `domain.md` and `model.md`
- **And** *Task* draws its lifecycle
- **When** the reader opens Task's About
- **Then** the card reads *What is always true · N →*, *How it moves →*, *How it is built →* and *Glossary →*
- **And** *How it is built* opens `model.md` on Diagram

#### Scenario: A split whose related names its Model file

- **Given** `domain.boekingsservice.md` whose chapter's `related` names `model.domain-services.md`
- **And** `model.md` beside it
- **When** the reader follows *How it is built* from that file's page
- **Then** `model.domain-services.md` opens

#### Scenario: A name match wins over related

- **Given** that split with `model.boekingsservice.md` beside it
- **When** the reader follows *How it is built* from its page
- **Then** `model.boekingsservice.md` opens

### Requirement: A unit's events say who hears them and when none is sent yet

```meta
type: requirement
tests: [unit:dotnet:Backlog.UI.Components.UnitTests.DomainUnitsTests.An_event_a_chapter_says_is_not_emitted_is_not_sent, seam:dotnet:Backlog.UI.Components.UnitTests.DomainUnitPageTests.A_units_events_say_what_the_rest_of_the_domain_hears_and_when_none_is_sent_yet, integration:dotnet:Backlog.Desktop.UI.UnitTests.DomainViewDomainPageTests.The_events_heading_names_the_domain_the_context_map_heads]
```

The system SHALL head a unit's events *What the rest of ‹domain› hears*, ‹domain› being the context map's heading, and say *Not sent yet.* of each documented event, once under the list when none is sent.

#### Scenario: Tasks publishes no events yet

- **Given** a context map headed *Backlog* and a Tasks `domain.md` saying *This context publishes no domain events yet.*
- **When** the reader opens Task's About
- **Then** the events read under *What the rest of Backlog hears*, with one *Not sent yet.* under the list

## Behaviour view

```meta
type: requirements
related: [.devbook/domain/devbook/features.md#behaviour-view]
```

> The requirements of the Behaviour page, behind the
> [Behaviour view](context.md#behaviour-view) switch: one menu row for a context's
> features and requirements, a graph read from three roots and unfolded a level
> at a time, each requirement's proof, and where that proof came from.

### Requirement: The flag off keeps the Features and Requirements rows

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DomainViewBehaviourPageTests.With_the_flag_off_the_menu_lists_Features_and_Requirements_as_before]
```

The system SHALL list a context's Features and Requirements rows as before while the `behaviour-view` switch is off.

#### Scenario: With the flag off the menu lists Features and Requirements as before

- **Given** the `behaviour-view` switch is off
- **When** the reader opens a context holding `features.md` and `requirements.md`
- **Then** the menu lists a Features row and a Requirements row
- **And** it lists no Behaviour row

### Requirement: One Behaviour row replaces Features and Requirements

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookMenuBehaviourRowTests.One_Behaviour_row_replaces_the_Features_and_Requirements_rows_in_reading_order, integration:dotnet:Backlog.Desktop.UI.UnitTests.DomainViewBehaviourPageTests.With_the_flag_on_the_Behaviour_row_opens_the_graph_on_the_Features_root, integration:dotnet:Backlog.Desktop.UI.UnitTests.DomainViewBehaviourPageTests.Switching_the_flag_on_while_the_pane_is_open_draws_the_menu_again]
```

The system SHALL list one Behaviour row in place of a context's Features and Requirements rows while the `behaviour-view` switch is on, between Actors and Skills.

#### Scenario: One Behaviour row replaces the Features and Requirements rows in reading order

- **Given** the `behaviour-view` switch is on
- **When** the reader opens a context holding domain, actors, features, requirements, skills and model files
- **Then** the menu lists Domain, Actors, Behaviour, Skills and Model in that order

#### Scenario: With the flag on the Behaviour row opens the graph on the Features root

- **Given** the `behaviour-view` switch is on
- **When** the reader picks a context's Behaviour row
- **Then** the Behaviour page opens on the Features root
- **And** no Unit view or As written choice is drawn

#### Scenario: Switching the flag on while the pane is open draws the menu again

- **Given** the reader has a context open with the switch off
- **When** the reader turns the `behaviour-view` switch on
- **Then** the menu lists a Behaviour row
- **And** the Features row is gone

### Requirement: The Behaviour page offers its files' click demos

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DomainViewDemoTests.The_Behaviour_row_offers_the_demos_of_its_features_and_requirements_files]
```

The system SHALL offer the click demos of a context's features and requirements files on its Behaviour page, as Demo options after a first Behaviour option, only when such a demo exists.

#### Scenario: The Behaviour row offers the demos of its features and requirements files

- **Given** the `behaviour-view` switch is on
- **And** a context holding `features.md` and `features.demo.html`
- **When** the reader picks the context's Behaviour row
- **Then** a reading choice at the top offers Behaviour first and Demo after it
- **And** no Unit view or As written choice is drawn

### Requirement: A followed features or requirements reference opens Behaviour

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DomainViewBehaviourPageTests.A_followed_requirement_opens_the_Requirements_root_unfolded_to_it, integration:dotnet:Backlog.Desktop.UI.UnitTests.DomainViewBehaviourPageTests.A_followed_file_with_no_heading_opens_the_root_it_names]
```

The system SHALL open the Behaviour page on the root that lists a followed features or requirements reference, unfolded down to the node it names, while the switch is on.

#### Scenario: A followed requirement opens the Requirements root unfolded to it

- **Given** the `behaviour-view` switch is on
- **When** the reader follows a reference to a requirement in `requirements.md`
- **Then** the Behaviour page opens on the Requirements root
- **And** that requirement is unfolded

#### Scenario: A followed file with no heading opens the root it names

- **Given** the `behaviour-view` switch is on
- **When** the reader follows a reference to `requirements.md` with no heading
- **Then** the Behaviour page opens on the Requirements root

### Requirement: The graph reads from three roots with their counts

```meta
type: requirement
tests: [seam:dotnet:Backlog.UI.Components.UnitTests.DomainBehaviourViewTests.The_root_switch_offers_three_roots_with_their_counts_one_pressed]
```

The system SHALL offer the Features, Requirements and Journeys roots as one choice, each with how many nodes it lists.

#### Scenario: The root switch offers three roots with their counts one pressed

- **Given** a context with two features, three requirements and one journey
- **When** the reader opens its Behaviour page
- **Then** the switch reads Features 2, Requirements 3 and Journeys 1
- **And** Features is pressed

### Requirement: Every node opens folded on its first line

```meta
type: requirement
tests: [seam:dotnet:Backlog.UI.Components.UnitTests.DomainBehaviourViewTests.Every_node_starts_folded_showing_its_first_line]
```

The system SHALL draw every feature, requirement, case, journey and part folded, showing only its first line until the reader unfolds it.

#### Scenario: Every node starts folded showing its first line

- **Given** a feature *Capture* with two requirements
- **When** the reader opens the Features root
- **Then** *Capture* shows its title, its first sentence and its weakest mark
- **And** its requirements are hidden until it is unfolded

### Requirement: An unfolded feature's line drops its first sentence

```meta
type: requirement
tests: [seam:dotnet:Backlog.UI.Components.UnitTests.DomainBehaviourViewTests.An_unfolded_feature_s_line_drops_its_first_sentence_its_lead_opens_with]
```

The system SHALL show a feature's first sentence under its title only while the feature is folded, and an unfolded feature's line only its title, counts and weakest mark, because its body opens with the full lead.

#### Scenario: An unfolded feature's line drops its first sentence its lead opens with

- **Given** a folded feature *Capture* showing its first sentence
- **When** the reader unfolds it
- **Then** its line shows its title, counts and weakest mark only
- **And** its body opens with that sentence

### Requirement: An unfolded requirement's sentence stands below its line

```meta
type: requirement
related: [.devbook/domain/devbook/requirements.md#requirement-a-card-carries-the-remarks-of-its-chapter, .devbook/domain/devbook/requirements.md#requirement-a-remark-keeps-the-passage-the-reader-selected]
tests: [seam:dotnet:Backlog.UI.Components.UnitTests.DomainBehaviourViewTests.An_unfolded_requirement_s_line_shows_its_title_and_its_body_the_sentence, integration:dotnet:Backlog.Desktop.UI.UnitTests.DomainViewCardRemarksTests.Words_selected_in_an_unfolded_requirement]
```

The system SHALL show an unfolded requirement's title on its line and its SHALL sentence below it, where the reader can select its words without folding the requirement.

#### Scenario: An unfolded requirement's line shows its title and its body the sentence

- **Given** a folded requirement whose line shows its SHALL sentence
- **When** the reader unfolds it
- **Then** its line shows its title and its mark
- **And** its body opens with the sentence

#### Scenario: Words selected in an unfolded requirement

- **Given** an unfolded requirement
- **When** the reader selects its sentence and presses the comment button beside the selection
- **Then** the remark quotes the sentence
- **And** it goes on the paragraph that holds it

### Requirement: Unfold one level opens the next level down

```meta
type: requirement
tests: [seam:dotnet:Backlog.UI.Components.UnitTests.DomainBehaviourViewTests.Unfold_one_level_opens_the_next_level_down_on_each_press, seam:dotnet:Backlog.UI.Components.UnitTests.DomainBehaviourViewTests.Unfold_one_level_opens_the_top_level_of_any_root, seam:dotnet:Backlog.UI.Components.UnitTests.DomainBehaviourViewTests.A_root_with_nothing_to_fold_draws_neither_control]
```

The system SHALL unfold every folded node the current root draws when the reader presses *Unfold one level*, and offer it only while a node is folded.

#### Scenario: Unfold one level opens the next level down on each press

- **Given** a feature *Capture* with two requirements, one with two cases
- **When** the reader presses *Unfold one level* three times on the Features root
- **Then** every requirement and case is unfolded
- **And** *Unfold one level* is gone

#### Scenario: Unfold one level opens the top level of any root

- **Given** a context with three requirements and one journey
- **When** the reader presses *Unfold one level* on the Requirements or Journeys root
- **Then** every requirement or the journey is unfolded

#### Scenario: A root with nothing to fold draws neither control

- **Given** a context *Tasks* with no journeys
- **When** the reader opens the Journeys root
- **Then** neither *Unfold one level* nor *Fold all* is drawn

### Requirement: Fold all folds every node back

```meta
type: requirement
tests: [seam:dotnet:Backlog.UI.Components.UnitTests.DomainBehaviourViewTests.Fold_all_folds_every_node_back_to_its_first_line]
```

The system SHALL fold every node back to its first line when the reader presses *Fold all*, and offer it only while a node is unfolded.

#### Scenario: Fold all folds every node back to its first line

- **Given** a followed reference has unfolded a requirement and its feature
- **When** the reader presses *Fold all*
- **Then** every node shows only its first line
- **And** *Unfold one level* is offered in place of *Fold all*

### Requirement: An unfolded feature draws its flow after its lead

```meta
type: requirement
tests: [seam:dotnet:Backlog.UI.Components.UnitTests.DomainBehaviourViewTests.An_unfolded_feature_draws_its_flow_diagram_after_its_lead, seam:dotnet:Backlog.Desktop.UI.UnitTests.DomainBehaviourGraphTests.A_feature_s_diagram_is_its_first_mermaid_block_before_its_first_sub_heading]
```

The system SHALL draw an unfolded feature's flow diagram after its lead, titled with the feature's title, taking the first mermaid block before the feature's first sub-heading.

#### Scenario: An unfolded feature draws its flow diagram after its lead

- **Given** a feature *Capture* whose chapter holds a mermaid flow
- **When** the reader unfolds *Capture* on the Features root
- **Then** its lead is followed by that flow drawn as a diagram
- **And** the diagram is titled *Capture*

#### Scenario: A feature's diagram is its first mermaid block before its first sub-heading

- **Given** a feature chapter with two mermaid blocks before its first sub-heading
- **And** a third mermaid block under that sub-heading
- **When** the graph is read
- **Then** the feature's diagram is the first of those blocks

### Requirement: The graph joins features, requirements, cases and journeys

```meta
type: requirement
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.DomainBehaviourGraphTests.A_requirement_naming_no_feature_lands_under_No_feature, seam:dotnet:Backlog.UI.Components.UnitTests.DomainBehaviourViewTests.A_case_a_part_walks_shows_Proved_by_and_the_part_s_shot_instead_of_its_steps, seam:dotnet:Backlog.UI.Components.UnitTests.DomainBehaviourViewTests.A_part_lists_the_cases_it_proves]
```

The system SHALL hang each requirement under the feature its `related` names, each case under the part its `Proved by:` line names, and each journey under the features its `related` names.

#### Scenario: A case a part walks shows Proved by and the part's shot instead of its steps

- **Given** a case whose `Proved by:` line names part 1 of *Capture a task*
- **When** the reader unfolds that case
- **Then** it reads *Proved by: Capture a task › 1. Write it down*
- **And** it shows that part's shot instead of steps

#### Scenario: A requirement naming no feature lands under No feature

- **Given** a requirement whose group's `related` names no feature
- **When** the reader opens the Requirements root
- **Then** that requirement is listed under *No feature*

#### Scenario: A part lists the cases it proves

- **Given** a part that one case's `Proved by:` line names
- **When** the reader unfolds that part on the Journeys root
- **Then** its Proves list names the case and its requirement's SHALL sentence

### Requirement: A requirement's mark says how far its proof reached

```meta
type: requirement
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.DomainBehaviourGraphTests.A_requirement_linked_only_at_the_unit_level_reads_unit_only_whatever_its_result, seam:dotnet:Backlog.Desktop.UI.UnitTests.DomainBehaviourGraphTests.A_test_that_ran_and_did_not_pass_reads_failed, seam:dotnet:Backlog.UI.Components.UnitTests.DomainBehaviourViewTests.A_chip_shows_only_the_requirements_on_its_rung_and_the_faults_carry_their_tone]
```

The system SHALL mark each requirement proven, passed, failed, linked, unit only or no test, with its highest linked level, and filter the Requirements root by one mark at a time.

#### Scenario: A requirement linked only at the unit level reads unit only whatever its result

- **Given** a requirement whose only linked test is a unit test
- **And** that test passed
- **When** the reader opens the Requirements root
- **Then** the requirement's mark reads *unit only*

#### Scenario: A test that ran and did not pass reads failed

- **Given** a requirement whose linked seam test ran on the evidence ref
- **And** that test failed
- **When** the reader opens the Requirements root
- **Then** the requirement's mark reads *failed*

#### Scenario: A chip shows only the requirements on its rung and the faults carry their tone

- **Given** a context with one requirement that has no test
- **When** the reader presses the *no test* chip
- **Then** only that requirement is listed
- **And** the chip keeps the error tone

### Requirement: A stale journey proves nothing past passed

```meta
type: requirement
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.DomainBehaviourGraphTests.A_stale_journey_drops_the_cases_its_parts_prove_and_their_requirement_from_proven_to_passed, seam:dotnet:Backlog.UI.Components.UnitTests.DomainBehaviourViewTests.A_stale_journey_reads_stale_with_its_date_and_greys_its_shots]
```

The system SHALL read a journey that changed since its run as stale with its run's date, grey its shots, and drop the requirements its parts prove from proven to passed.

#### Scenario: A stale journey reads stale with its date and greys its shots

- **Given** a journey whose steps changed after its run on 3 December
- **When** the reader opens the Journeys root
- **Then** the journey's run reads *stale · ran 3 Dec*
- **And** its shots are greyed

#### Scenario: A stale journey drops the cases its parts prove and their requirement from proven to passed

- **Given** a requirement the trace marks proven
- **And** the journey part that proves it changed since its run
- **When** the reader opens the Requirements root
- **Then** the requirement's mark reads *passed*

### Requirement: An unfolded stale journey says why it proves less

```meta
type: requirement
tests: [seam:dotnet:Backlog.UI.Components.UnitTests.DomainBehaviourViewTests.An_unfolded_stale_journey_says_its_page_changed_since_its_run, seam:dotnet:Backlog.Desktop.UI.UnitTests.DomainBehaviourGraphTests.A_stale_journey_carries_the_page_s_signature_and_the_one_its_run_proved]
```

The system SHALL warn on an unfolded stale journey of its page's signature and its run's, or that the run predates page signatures, that its shots are the old run's, and that its cases read passed until it runs again.

#### Scenario: An unfolded stale journey says its page changed since its run

- **Given** a journey whose page changed after its run
- **When** the reader unfolds that journey
- **Then** a warning names both signatures
- **And** it says the shots are the old run's
- **And** it says its cases read passed until it runs again

#### Scenario: A stale journey carries the page's signature and the one its run proved

- **Given** a journey whose run proved another signature than its page's
- **When** the graph is read
- **Then** the journey carries both signatures
- **And** a run that proved no signature leaves the run's signature empty

### Requirement: The source line names where the proof came from

```meta
type: requirement
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.DomainBehaviourGraphTests.A_trace_table_makes_the_evidence_the_source, seam:dotnet:Backlog.Desktop.UI.UnitTests.DomainBehaviourGraphTests.Without_a_trace_a_committed_run_is_the_source, seam:dotnet:Backlog.Desktop.UI.UnitTests.DomainBehaviourGraphTests.Without_a_trace_runs_published_on_the_evidence_ref_keep_the_evidence_the_source, seam:dotnet:Backlog.Desktop.UI.UnitTests.DomainBehaviourGraphTests.Without_a_trace_the_source_line_follows_the_configured_evidence_ref, seam:dotnet:Backlog.Desktop.UI.UnitTests.DomainBehaviourGraphTests.Without_a_trace_or_a_run_the_source_line_says_when_the_source_is_off, seam:dotnet:Backlog.UI.Components.UnitTests.DomainBehaviourViewTests.The_source_line_says_where_the_proof_came_from_in_its_tone, seam:dotnet:Backlog.UI.Components.UnitTests.DomainBehaviourViewTests.A_committed_run_badges_its_shots, seam:dotnet:Backlog.UI.Components.UnitTests.DomainBehaviourViewTests.With_no_source_the_shots_read_not_run_yet]
```

The system SHALL name under the page's header whether its proof came from the evidence ref's trace, from the run committed beside `scenarios.md`, or from nothing yet, and say when the evidence source is off.

#### Scenario: Without a trace a committed run is the source

- **Given** the evidence ref holds no trace table
- **And** a run is committed beside `scenarios.md`
- **When** the reader opens the Behaviour page
- **Then** the source line names the committed run in the warning tone

#### Scenario: A trace table makes the evidence the source

- **Given** the evidence ref holds a trace table
- **When** the reader opens the Behaviour page
- **Then** the source line names the evidence ref, the trace's commit and its testing level

#### Scenario: Without a trace runs published on the evidence ref keep the evidence the source

- **Given** the evidence ref holds the journeys' runs but no readable trace table
- **When** the reader opens the Behaviour page
- **Then** the source line names the evidence ref, not a committed run

#### Scenario: Without a trace or a run the source line says when the source is off

- **Given** a repository whose evidence source is turned off
- **And** no run is committed beside `scenarios.md`
- **When** the reader opens the Behaviour page
- **Then** the source line reads "The evidence source is turned off"

#### Scenario: The source line says where the proof came from in its tone

- **Given** the proof came from the evidence ref or from a committed run
- **When** the reader opens the Behaviour page
- **Then** the source line reads *Proof from* and names that source
- **And** only a committed run takes the warning tone

#### Scenario: A committed run badges its shots

- **Given** the source is the run committed beside `scenarios.md`
- **When** the reader opens the Journeys root
- **Then** each shot carries a *committed run* badge

#### Scenario: With no source the shots read not run yet

- **Given** no trace and no run
- **When** the reader opens the Behaviour page
- **Then** each shot is a hatched *not run yet* frame
- **And** no mark reaches past linked

### Requirement: A context with no journeys says so

```meta
type: requirement
tests: [seam:dotnet:Backlog.UI.Components.UnitTests.DomainBehaviourViewTests.A_context_with_no_journeys_says_so_and_offers_the_Requirements_root]
```

The system SHALL say on the Journeys root that a context has no journeys yet, and offer to read it from the Requirements root instead.

#### Scenario: A context with no journeys says so and offers the Requirements root

- **Given** a context *Tasks* with no scenarios file
- **When** the reader opens the Journeys root
- **Then** it reads *No journeys in Tasks yet*
- **And** it offers to read from Requirements
