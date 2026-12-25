# Requirements

```meta
type: requirements
related: [.devbook/domain/dev-pc-management/features.md]
```

> What this context's features guarantee, one chapter per feature. Each
> requirement is one SHALL sentence with the scenarios that prove it.

## System tools pane

```meta
type: requirements
related: [.devbook/domain/dev-pc-management/features.md#system-tools-pane]
```

> The requirements of Backlog's link to Dev PCs, and of the pane's header and kind tabs. What an
> app shows of the pane is in [the feature](features.md#system-tools-pane).

### Requirement: Backlog's header links to Dev PCs

```meta
type: requirement
related: [.devbook/arc42/adr/0103-dev-pcs-is-a-second-app-in-this-repository.md]
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.HomeInitialLoadTests.Every_optional_feature_is_off]
```

Backlog SHALL show the link to Dev PCs in its header, whichever optional features are on.

#### Scenario: Every optional feature is off

- **Given** a device where every optional feature is off
- **When** Backlog opens
- **Then** the header shows the Dev PCs link

### Requirement: The host filter narrows every tab and every count

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.DevPc.UnitTests.ToolsPaneTabsTests.The_claude_filter_shows_claude_code_and_claude_desktop_rows_and_no_hostless_ones, seam:dotnet:Backlog.Modules.DevPc.UnitTests.ToolsPaneTabsTests.The_copilot_filter_shows_only_copilot_rows, seam:dotnet:Backlog.Modules.DevPc.UnitTests.ToolsPaneTabsTests.All_hosts_is_the_default_and_shows_every_row, seam:dotnet:Backlog.Modules.DevPc.UnitTests.ToolsPaneTabsTests.The_host_filter_scopes_every_count]
```

The system tools pane SHALL show only Claude Code and Claude Desktop entries under Claude, only Copilot entries under Copilot, and entries for no host only under All hosts, with every tab count following it.

#### Scenario: Claude

- **Given** a catalog with plugins for Copilot, for Claude and for both, an MCP server for Claude Desktop, an application and a checklist item
- **When** the reader chooses the Claude filter
- **Then** the plugins for Claude and for both and the Claude Desktop server show

#### Scenario: Claude leaves out the rest

- **Given** the same catalog
- **When** the reader chooses the Claude filter
- **Then** the Copilot plugin, the application and the checklist item do not show

#### Scenario: Counts follow the filter

- **Given** two plugins that are behind, one for Copilot and one for Claude
- **When** the reader chooses the Copilot filter
- **Then** the Plugins tab counts one entry needing action

### Requirement: Each kind tab counts the entries that need action

```meta
type: requirement
tests: seam:dotnet:Backlog.Modules.DevPc.UnitTests.ToolsPaneTabsTests.Each_kind_tab_counts_its_rows_needing_action_in_the_tone_of_the_worst
```

The system tools pane SHALL mark each kind tab with its count of entries behind, missing or unconfirmed: error tone if any is missing, warning if any is behind, else neutral, and none at zero.

#### Scenario: A missing server

- **Given** one MCP server that is missing and one that is behind
- **When** the pane opens
- **Then** the MCP servers tab reads two in the error tone

#### Scenario: Nothing outstanding

- **Given** applications that are all up to date
- **When** the pane opens
- **Then** the Applications tab carries no count

### Requirement: Entries confirmed by hand are the checklist

```meta
type: requirement
tests: seam:dotnet:Backlog.Modules.DevPc.UnitTests.ToolsPaneTabsTests.The_rows_confirmed_by_hand_are_the_checklist_and_the_rest_are_applications
```

The system tools pane SHALL list the applications confirmed by hand under the Checklist tab and every other application under the Applications tab, or PC settings when it [sets up the PC](#requirement-a-row-that-sets-up-the-pc-is-not-an-application).

#### Scenario: Split

- **Given** an installed application and an item nothing can check
- **When** the reader opens each tab
- **Then** the application is under Applications only

#### Scenario: Split checklist item

- **Given** an installed application and an item nothing can check
- **When** the reader opens each tab
- **Then** the item is under Checklist only

### Requirement: A group with nothing outstanding starts folded

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.DevPc.UnitTests.ToolsPaneTabsTests.A_group_with_nothing_outstanding_starts_folded_and_says_all_up_to_date, seam:dotnet:Backlog.Modules.DevPc.UnitTests.ToolsPaneTests.A_group_with_nothing_outstanding_starts_folded_and_one_with_work_does_not]
```

The system tools pane SHALL draw a catalog group with no entry needing action folded and saying all up to date, and a group with one open.

#### Scenario: Two groups

- **Given** a Baseline group that is up to date and a Team tools group with a missing application
- **When** the pane opens on Applications
- **Then** Baseline is folded and reads All up to date

#### Scenario: A group with work

- **Given** a Team tools group with a missing application
- **When** the pane opens on Applications
- **Then** Team tools is open

### Requirement: A group's fold counts its entries

```meta
type: requirement
tests: seam:dotnet:Backlog.Modules.DevPc.UnitTests.ToolsPaneDesignAlignmentTests.A_fold_names_its_rows_in_the_tabs_noun_and_how_many_need_action
```

The system tools pane SHALL name on each group's fold its title, how many entries of the tab's kind it holds and, when any do, how many need action.

#### Scenario: Fold label

- **Given** a Plugins group of three plugins with one behind
- **When** the pane opens
- **Then** its fold reads "Plugins · 3 plugins · 1 needs action"

### Requirement: The headline counts each kind of outstanding in order

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.DevPc.UnitTests.ToolsPaneDesignAlignmentTests.The_overview_headline_counts_each_kind_of_outstanding_in_order, seam:dotnet:Backlog.Modules.DevPc.UnitTests.ToolsPaneDesignAlignmentTests.A_kind_tab_headline_with_two_kinds_uses_the_tabs_noun, seam:dotnet:Backlog.Modules.DevPc.UnitTests.ToolsPaneTabsTests.The_headline_names_missing_rows_and_mixed_ones]
```

With several kinds outstanding on the open tab, the system tools pane SHALL count those behind, missing and to confirm, separately and in that order.

#### Scenario: Mixed Overview

- **Given** three plugins behind, two applications missing and one unconfirmed checklist item
- **When** the pane opens on the Overview
- **Then** the headline reads "Three updates waiting, two tools missing and one item to confirm"

#### Scenario: Kind tab

- **Given** two plugins behind and one missing
- **When** the reader opens Plugins
- **Then** the headline reads "Two plugins behind and one missing"

### Requirement: A headline with one kind outstanding keeps n of m

```meta
type: requirement
tests: seam:dotnet:Backlog.Modules.DevPc.UnitTests.ToolsPaneDesignAlignmentTests.A_single_kind_of_outstanding_keeps_the_n_of_m_sentence
```

With one kind outstanding on the open tab, the system tools pane SHALL say in its headline how many of the tab's entries are that kind.

#### Scenario: Only behind

- **Given** three plugins of which two are behind
- **When** the reader opens Plugins
- **Then** the headline reads "Two of three plugins are behind"

### Requirement: An open group shows its work before what matches

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.DevPc.UnitTests.ToolsPaneDesignAlignmentTests.An_open_group_lists_its_work_and_holds_the_rest_behind_a_reveal, seam:dotnet:Backlog.Modules.DevPc.UnitTests.ToolsPaneDesignAlignmentTests.A_group_with_only_work_or_only_matches_has_nothing_to_reveal]
```

Under All, the system tools pane SHALL list an open group's entries needing action first, holding its matching entries behind one counting control until it is pressed.

#### Scenario: Reveal

- **Given** a Plugins group with two plugins behind and three that match
- **When** the reader opens Plugins
- **Then** the two behind show with "3 more up to date — show"

#### Scenario: Pressing the reveal

- **Given** that Plugins group
- **When** the reader presses "3 more up to date — show"
- **Then** the three that match show under the two behind

### Requirement: A revealed group stays revealed across a check

```meta
type: requirement
tests: seam:dotnet:Backlog.Modules.DevPc.UnitTests.ToolsPaneDesignAlignmentTests.A_revealed_group_stays_revealed_across_a_refresh
```

The system tools pane SHALL keep a revealed group's matching entries on show when the catalog is checked again.

#### Scenario: Check again

- **Given** a Plugins group whose matching entries the reader revealed
- **When** the reader checks for updates
- **Then** the matching entries still show

### Requirement: The tab and the host filter are remembered on this machine

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.DevPc.UnitTests.ToolsPaneTabsTests.The_tab_and_the_host_filter_are_remembered_on_this_machine, integration:dotnet:Backlog.Modules.DevPc.UnitTests.FileSystem.ToolsViewPreferencesTests.The_tab_and_the_host_filter_survive_a_new_instance_on_the_same_file]
```

The system tools pane SHALL reopen on the tab and the host filter it was last left on, on the same machine.

#### Scenario: Reopen

- **Given** the reader left the pane on the Checklist tab with the Copilot filter
- **When** the pane is opened again on this machine
- **Then** it opens on the Checklist tab with the Copilot filter

### Requirement: A settings file the pane cannot read is left as it is

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.DevPc.UnitTests.FileSystem.ToolsViewPreferencesTests.A_file_it_cannot_read_is_left_byte_for_byte_and_the_choice_is_kept_for_this_run, integration:dotnet:Backlog.Modules.DevPc.UnitTests.FileSystem.ToolsViewPreferencesTests.A_locked_file_is_left_as_it_is_and_the_choice_is_kept_for_this_run]
```

When this machine's settings file cannot be read, the system tools pane SHALL leave the file unchanged and keep the chosen tab and host filter only until the app closes.

#### Scenario: Text that is not JSON

- **Given** a settings file holding text that is not JSON
- **When** the reader opens another tab
- **Then** the file is unchanged

#### Scenario: A locked file

- **Given** a settings file another program holds locked
- **When** the reader opens another tab
- **Then** the file is unchanged with the choice kept until the app closes

### Requirement: The check line says when the catalog was last checked

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.DevPc.UnitTests.ToolsPaneDesignAlignmentTests.The_checked_line_says_when_against_what_and_how_many_already_match, seam:dotnet:Backlog.Modules.DevPc.UnitTests.ToolsPaneDesignAlignmentTests.The_checked_line_ages_on_the_next_render]
```

Under the headline the system tools pane SHALL say how long ago the catalog was checked and how many of the tab's entries match, changing only when the pane redraws.

#### Scenario: Minutes ago

- **Given** a catalog checked twelve minutes ago with five of eight plugins matching
- **When** the reader opens Plugins
- **Then** the line says twelve minutes ago with five of eight matching

#### Scenario: No timer

- **Given** the pane open on a catalog checked just now
- **When** ten minutes pass without a redraw
- **Then** the line still says just now

### Requirement: The pane does not scroll sideways at phone width

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.DevPc.UnitTests.ToolsPaneRequirementCaseTests.Tab_strip, seam:dotnet:Backlog.Modules.DevPc.UnitTests.ToolsPaneRequirementCaseTests.Long_note]
```

At phone width the system tools pane SHALL fit its width, scrolling the tab strip on its own row and wrapping group labels, row actions and long notes inside their cards.

#### Scenario: Tab strip

- **Given** a phone-width window
- **When** the pane opens
- **Then** the tab strip scrolls on its own row

#### Scenario: Long note

- **Given** a row whose note holds a long registry path
- **When** the pane opens at phone width
- **Then** the path breaks inside the card

### Requirement: The keyboard reaches every control

```meta
type: requirement
tests: seam:dotnet:Backlog.Modules.DevPc.UnitTests.ToolsPaneRequirementCaseTests.Along_the_strip
```

The system tools pane SHALL reach every control from the keyboard in reading order, with the arrow keys moving along the host filter and the tab strip.

#### Scenario: Along the strip

- **Given** the keyboard focus on the Plugins tab
- **When** the reader presses the right arrow
- **Then** the focus moves to the Marketplaces tab

### Requirement: Escape closes a dialog before the pane

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.DevPc.UnitTests.DevPcsToolListTests.Dialog_open]
```

Escape in one of the system tools pane's dialogs SHALL close that dialog and leave the pane open.

#### Scenario: Dialog open

- **Given** the Add tool dialog open over the pane
- **When** the reader presses Escape
- **Then** the dialog closes with the pane still open

## Overview tab

```meta
type: requirements
related: [.devbook/domain/dev-pc-management/features.md#overview-tab]
```

> The requirements of the system tools pane's Overview tab.

### Requirement: Overview is where a new machine opens

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.DevPc.UnitTests.ToolsPaneTabsTests.The_overview_is_the_default_tab, seam:dotnet:Backlog.Modules.DevPc.UnitTests.ToolsPaneTabsTests.A_remembered_value_this_build_does_not_know_opens_on_the_defaults]
```

The system tools pane SHALL open on the Overview tab on a machine that has no remembered tab.

#### Scenario: First open

- **Given** a machine that has never been on a tab of the pane
- **When** the pane opens
- **Then** the Overview tab is on show

### Requirement: The headline figures count the entries this machine wants

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.DevPc.UnitTests.ToolsPaneOverviewTests.The_matches_tile_counts_matches_of_the_rows_the_machine_wants, seam:dotnet:Backlog.Modules.DevPc.UnitTests.ToolsPaneOverviewTests.A_row_whose_version_is_unknown_is_not_counted]
```

The Overview SHALL show how many entries match the catalog out of the entries this machine wants and whose version was looked up, saying the matching, behind, missing and unconfirmed shares in words.

#### Scenario: Mixed machine

- **Given** three matching entries, a plugin behind on Claude, an application behind, a hand-installed application missing, an unconfirmed checklist item and a switched-off plugin
- **When** the pane opens
- **Then** Matches the catalog reads 3 of 7

#### Scenario: Shares in words

- **Given** the same machine
- **When** the pane opens
- **Then** the shares read "3 match, 2 updates, 1 missing, 1 unconfirmed"

### Requirement: The Updates figure splits the entries behind by host

```meta
type: requirement
tests: seam:dotnet:Backlog.Modules.DevPc.UnitTests.ToolsPaneOverviewTests.The_updates_tile_counts_updates_and_splits_them_by_host
```

The Overview SHALL count the entries behind as its Updates figure, split by the host each is behind on.

#### Scenario: Behind on Claude and the machine

- **Given** a plugin behind on Claude and an application behind
- **When** the pane opens
- **Then** Updates reads 2 with Claude 1 and Machine 1

### Requirement: The Missing figure splits by who installs

```meta
type: requirement
tests: seam:dotnet:Backlog.Modules.DevPc.UnitTests.ToolsPaneOverviewTests.The_missing_tile_splits_installs_from_here_and_by_hand
```

The Overview SHALL count the missing entries, split into those installable from here and those installed by hand.

#### Scenario: One of each

- **Given** a missing plugin and a missing application installed by hand
- **When** the pane opens
- **Then** Missing reads 2 with 1 from here and 1 by hand

### Requirement: The Stale cache figure counts what nothing loads

```meta
type: requirement
tests: seam:dotnet:Backlog.Modules.DevPc.UnitTests.ToolsPaneOverviewTests.The_stale_cache_tile_counts_cached_versions_nothing_loads
```

The Overview SHALL count the cached versions nothing loads.

#### Scenario: Two stale

- **Given** a plugin with two cached versions nothing loads and one in use
- **When** the pane opens
- **Then** Stale cache reads 2

### Requirement: The Updates split adds up to the Updates figure

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.DevPc.UnitTests.ToolsPaneOverviewTests.The_updates_split_counts_each_row_once_and_adds_up_to_the_tile, seam:dotnet:Backlog.Modules.DevPc.UnitTests.ToolsPaneOverviewTests.The_updates_split_under_a_host_filter_still_adds_up_to_the_tile]
```

The Overview SHALL count every entry behind on exactly one line of the Updates split, so the lines sum to the Updates figure under every host filter.

#### Scenario: Behind on both hosts

- **Given** a plugin for both hosts behind on both, a plugin for both hosts behind on Copilot only, a Claude plugin behind and an application behind
- **When** the pane opens
- **Then** Updates reads 4 with Copilot 1, Claude 1, Both 1 and Machine 1

#### Scenario: Claude filter

- **Given** the same machine
- **When** the reader chooses the Claude filter
- **Then** the plugin behind on Copilot only still counts once, under Copilot

#### Scenario: Claude filter sum

- **Given** the same machine
- **When** the reader chooses the Claude filter
- **Then** the lines sum to the Updates figure

### Requirement: Needs you lists every action in a fixed order

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.DevPc.UnitTests.ToolsPaneOverviewTests.Needs_you_orders_updates_missing_unconfirmed_and_the_stale_cache, seam:dotnet:Backlog.Modules.DevPc.UnitTests.ToolsPaneOverviewTests.Nothing_needing_action_says_everything_matches_the_catalog]
```

The Overview SHALL list one Needs you card per entry needing action: updates first, then missing entries, then unconfirmed checklist items, then the stale cache.

#### Scenario: Order

- **Given** a catalog listing an unconfirmed checklist item, a hand-installed application missing, a missing plugin, a plugin behind and a stale cached version
- **When** the pane opens
- **Then** Needs you reads Update, Install by hand, Install, Confirm, Clear the stale cache

#### Scenario: Nothing to do

- **Given** a catalog whose every entry matches
- **When** the pane opens
- **Then** Needs you says everything matches the catalog

### Requirement: Each Needs you card carries one control

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.DevPc.UnitTests.ToolsPaneOverviewTests.Each_card_carries_the_one_control_its_row_needs, seam:dotnet:Backlog.Modules.DevPc.UnitTests.ToolsPaneOverviewTests.The_cards_controls_act_on_their_row]
```

Each Needs you card SHALL carry exactly one control: Update, Install, a link to the download page for an entry installed by hand, Done here for a checklist item, or Clear for the stale cache.

#### Scenario: One control each

- **Given** a plugin behind, a missing plugin, a hand-installed application missing, an unconfirmed checklist item and a stale cached version
- **When** the pane opens
- **Then** every Needs you card carries exactly one control

### Requirement: A Needs you card says why its step failed

```meta
type: requirement
tests: seam:dotnet:Backlog.Modules.DevPc.UnitTests.ToolsPaneRunStatesTests.A_failed_step_says_why_on_its_needs_you_card_until_the_next_run_starts
```

The Overview SHALL say under the detail of a Needs you card whose step failed in the last Update all why it failed, until the next run starts.

#### Scenario: A failed step

- **Given** an Update all whose step for one plugin failed with "network unreachable"
- **When** the run ends
- **Then** that plugin's card reads "Update all failed here: network unreachable"

#### Scenario: The next run

- **Given** that failed plugin's card
- **When** the next run starts
- **Then** the reason leaves the card

### Requirement: The host filter narrows every Overview figure

```meta
type: requirement
tests: seam:dotnet:Backlog.Modules.DevPc.UnitTests.ToolsPaneOverviewTests.The_host_filter_scopes_every_figure_on_the_overview
```

The Overview SHALL count only the entries the host filter shows, in every tile, in Needs you and in every kind bar.

#### Scenario: Copilot

- **Given** a mixed machine whose only Copilot entry is a matching plugin
- **When** the reader chooses the Copilot filter
- **Then** Matches the catalog reads 1 of 1

#### Scenario: Copilot needs nothing

- **Given** a mixed machine whose only Copilot entry is a matching plugin
- **When** the reader chooses the Copilot filter
- **Then** Needs you says everything matches the catalog

### Requirement: Last run shows the last finished run

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.DevPc.UnitTests.ToolsPaneOverviewTests.The_last_run_card_shows_the_record, seam:dotnet:Backlog.Modules.DevPc.UnitTests.ToolsPaneOverviewTests.A_finished_run_becomes_the_last_run_card, seam:dotnet:Backlog.Modules.DevPc.UnitTests.ToolsPaneOverviewTests.There_is_no_last_run_card_without_a_record]
```

The Overview SHALL show a Last run card for this machine's last finished run, with its outcome, kind, finish time, steps succeeded, duration, last transcript lines and whole transcript a click away.

#### Scenario: Partly failed Update all

- **Given** an Update all that updated one of two tools in 72 seconds
- **When** the pane opens
- **Then** Last run reads Partly failed, Update all, 1 of 2 steps succeeded and 1 min 12 s

#### Scenario: No run yet

- **Given** a machine that has never finished a run
- **When** the pane opens
- **Then** there is no Last run card

### Requirement: The strip's transcript link opens the last run

```meta
type: requirement
tests: seam:dotnet:Backlog.Modules.DevPc.UnitTests.ToolsPaneTabsTests.The_transcript_link_opens_a_saved_run_with_no_commands_yet
```

The tab strip SHALL offer "Last run transcript" whenever this machine has a last finished run, opening that run's whole transcript as the Last run card does.

#### Scenario: After a restart

- **Given** an app just restarted on a machine with a last finished run
- **When** the reader presses Last run transcript
- **Then** that run's whole transcript opens

### Requirement: Without a last run the transcript link opens the command output

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.DevPc.UnitTests.ToolsPaneTabsTests.The_transcript_link_opens_the_last_run_transcript, seam:dotnet:Backlog.Modules.DevPc.UnitTests.ToolsPaneTabsTests.There_is_no_transcript_link_without_a_run_or_a_command]
```

While the pane has command output but no last run, the tab strip's "Last run transcript" SHALL open that output.

#### Scenario: Command output only

- **Given** a pane that has run a check on a machine with no last run
- **When** the reader presses Last run transcript
- **Then** the command output opens

### Requirement: The footer names where the setup comes from

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.DevPc.UnitTests.ToolsPaneDesignAlignmentTests.The_overview_footer_names_the_catalog_and_this_machines_choices_file, seam:dotnet:Backlog.Modules.DevPc.UnitTests.ToolsPaneDesignAlignmentTests.A_host_that_names_no_choices_file_gets_only_the_catalog_in_the_footer]
```

At its foot the Overview SHALL name the catalog this machine reads and, where named, the file of its own choices.

#### Scenario: Catalog and choices file

- **Given** a host that names this machine's choices file
- **When** the pane opens
- **Then** the footer names the catalog with the choices file

### Requirement: The footer offers Add tool and Import only where the host can write

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.DevPc.UnitTests.ToolsPaneDesignAlignmentTests.A_read_only_host_gets_the_footer_paths_and_no_catalog_acts, seam:dotnet:Backlog.Modules.DevPc.UnitTests.ToolsPaneTabsTests.The_toolbar_exists_once_and_overview_keeps_the_catalog_acts_in_its_footer]
```

The Overview's footer SHALL offer Add tool and Import only where the host can write the catalog.

#### Scenario: Read-only host

- **Given** a host that only reads the catalog
- **When** the pane opens
- **Then** the footer offers neither Add tool nor Import

### Requirement: A machine with no catalog is offered three ways to start

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.DevPc.UnitTests.ToolsPaneRunStatesTests.No_catalog_offers_two_option_cards_and_one_at_a_time, seam:dotnet:Backlog.Modules.DevPc.UnitTests.ToolsPaneRunStatesTests.One_at_a_time_creates_the_catalog_then_opens_the_add_form]
```

On a machine with no catalog, the Overview SHALL offer to create it from this machine, import a team catalog or create an empty one.

#### Scenario: Three choices

- **Given** a machine with no catalog
- **When** the pane opens
- **Then** it offers Create from this machine, Import a team catalog and an empty catalog

### Requirement: A machine with no catalog is told where it would go

```meta
type: requirement
tests: seam:dotnet:Backlog.Modules.DevPc.UnitTests.ToolsPaneTests.No_catalog_offers_creating_one_and_names_where_it_goes
```

On a machine with no catalog, the Overview SHALL name the path the catalog would be written to.

#### Scenario: Where it would go

- **Given** a machine with no catalog
- **When** the pane opens
- **Then** the Overview names the path the catalog would be written to

### Requirement: An empty catalog offers to add or import only where the host can write

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.DevPc.UnitTests.ToolsPaneRunStatesTests.An_empty_catalog_offers_adding_or_importing_as_cards, seam:dotnet:Backlog.Modules.DevPc.UnitTests.ToolsPaneRunStatesTests.An_empty_catalog_on_a_read_only_host_offers_no_cards]
```

On a catalog with nothing in it, the Overview SHALL offer to add a tool or import a team catalog where the host can write the catalog and say it is read-only elsewhere.

#### Scenario: Writable host

- **Given** an empty catalog on a host that can write it
- **When** the pane opens
- **Then** the Overview offers Add tool and Import

#### Scenario: Read-only host

- **Given** an empty catalog on a host that only reads it
- **When** the pane opens
- **Then** the Overview says the catalog is read-only here

### Requirement: A hand-installed entry links to its download page

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.DevPc.UnitTests.ToolsPaneOverviewTests.An_install_by_hand_links_to_the_catalogs_download_page_when_it_names_one, seam:dotnet:Backlog.Modules.DevPc.UnitTests.ToolsPaneOverviewTests.An_install_by_hand_without_a_linkable_download_page_falls_back_to_the_derived_link, seam:dotnet:Backlog.Modules.DevPc.UnitTests.ToolsPaneOverviewTests.An_install_by_hand_with_no_download_page_links_to_its_tab]
```

The Overview SHALL link a hand-installed entry to its catalog's http or https download page, else to its winget id's winstall.app page or its VS Code extension's Marketplace page, else to its kind's tab.

#### Scenario: Catalog page

- **Given** a missing application installed by hand whose entry names https://example.com/tool
- **When** the pane opens
- **Then** its Needs you card links to https://example.com/tool

#### Scenario: Winget id

- **Given** a missing application installed by hand with the winget id Contoso.Tool and no download page
- **When** the pane opens
- **Then** its card links to the winstall.app page for Contoso.Tool

#### Scenario: Neither

- **Given** a missing entry installed by hand with no download page and no winget id or extension
- **When** the pane opens
- **Then** its card links to its kind's tab

### Requirement: A kind bar opens its tab

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.DevPc.UnitTests.ToolsPaneOverviewTests.By_kind_draws_one_bar_per_kind_tab_and_each_opens_its_tab, seam:dotnet:Backlog.Modules.DevPc.UnitTests.ToolsPaneOverviewTests.A_by_kind_link_takes_focus_to_the_tab_it_opens]
```

The Overview SHALL show one bar per kind counting the entries that match, which when pressed opens that kind's tab with the keyboard focus on that tab in the strip.

#### Scenario: Press a bar

- **Given** the Overview with a Plugins bar reading four of five
- **When** the reader presses that bar
- **Then** the Plugins tab opens with the focus on it in the strip

## Catalog authoring

```meta
type: requirements
related: [.devbook/domain/dev-pc-management/features.md#catalog-authoring]
```

> The requirements of authoring the tool catalog from the machine.

### Requirement: An import replaces the whole catalog or nothing

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.DevPc.UnitTests.DevToolTests.Importing_replaces_the_catalog_and_keeps_the_previous_one_beside_it, integration:dotnet:Backlog.Modules.DevPc.UnitTests.DevToolTests.Importing_invalid_json_leaves_the_previous_catalog_byte_identical]
```

The system tools pane SHALL replace the whole catalog with a valid imported one, keeping the prior catalog as a backup, and leave the catalog untouched when the import is invalid.

#### Scenario: Valid import

- **Given** a catalog with three entries
- **When** the reader imports a valid catalog of two entries
- **Then** the catalog holds those two entries with the prior one kept as a backup

#### Scenario: Invalid import

- **Given** a catalog with three entries
- **When** the reader pastes text that is not a valid catalog
- **Then** the import is rejected with the three entries still declared

### Requirement: Removing an entry clears this machine's overrides for it

```meta
type: requirement
tests: integration:dotnet:Backlog.Modules.DevPc.UnitTests.DevToolTests.Removing_a_tool_drops_its_catalog_entry_and_its_pc_override
```

The system tools pane SHALL clear every override this machine recorded against an entry when that entry is removed from the catalog.

#### Scenario: Switched-off plugin

- **Given** a plugin this machine has switched off
- **When** the reader removes the plugin from the catalog
- **Then** this machine's choices hold no override for that plugin

### Requirement: A checkout without a list can be given one

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.DevPc.UnitTests.DevPcs.ToolListReaderTests.A_checkout_without_a_list, integration:dotnet:Backlog.Modules.DevPc.UnitTests.DevPcs.ToolListReaderTests.A_checkout_folder_that_does_not_exist, integration:dotnet:Backlog.Modules.DevPc.UnitTests.DevPcsToolListTests.A_checkout_without_a_list, integration:dotnet:Backlog.Modules.DevPc.UnitTests.DevPcsToolListTests.A_checkout_folder_that_does_not_exist]
```

When the checkout named in its settings exists but holds no tool list, Dev PCs SHALL say so and offer to create one there, from this PC or empty, on the Tool list page.

#### Scenario: A checkout without a list

- **Given** a checkout folder that exists and holds no tool list
- **When** the person opens the Tool list page
- **Then** the page offers to create a list in that checkout

#### Scenario: A checkout folder that does not exist

- **Given** settings that name a checkout folder that is gone
- **When** the person opens the Tool list page
- **Then** the page offers no list to create

### Requirement: The start screen creates a list

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.DevPc.UnitTests.DevPcsStartScreenTests.A_list_from_this_PC, integration:dotnet:Backlog.Modules.DevPc.UnitTests.DevPcsStartScreenTests.An_empty_list, integration:dotnet:Backlog.Modules.DevPc.UnitTests.DevPcsStartScreenTests.A_folder_that_has_a_list, integration:dotnet:Backlog.Modules.DevPc.UnitTests.DevPcsStartScreenTests.A_folder_that_cannot_be_written]
```

The start screen SHALL create a list, from this PC or empty, in a checkout folder the person names, and then use that list.

#### Scenario: A list from this PC

- **Given** a folder without a list and an MCP server registered with Claude
- **When** the person creates a list there from this PC
- **Then** Dev PCs uses the new list with that server in it

#### Scenario: An empty list

- **Given** a folder without a list
- **When** the person creates an empty list there
- **Then** Dev PCs uses the new list with no entries

#### Scenario: A folder that has a list

- **Given** a folder that already has a list
- **When** the person creates a list there
- **Then** Dev PCs uses the existing list as it was

#### Scenario: A folder that cannot be written

- **Given** a folder without a list that cannot be written
- **When** the person creates a list there
- **Then** the start screen says why no list was created

### Requirement: A failed create keeps the chosen source

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.DevPc.UnitTests.DevPcsStartScreenTests.A_mistyped_folder, integration:dotnet:Backlog.Modules.DevPc.UnitTests.DevPcsStartScreenTests.A_folder_that_takes_no_list]
```

When a create leaves no list in the folder the person names, the start screen SHALL keep the source chosen before it.

#### Scenario: A mistyped folder

- **Given** a start screen that read the list from GitHub
- **When** the person creates a list in a folder that does not exist
- **Then** the list is still read from GitHub

#### Scenario: A folder that takes no list

- **Given** a start screen that read the list from GitHub
- **When** the person creates a list in a folder that cannot be written
- **Then** the list is still read from GitHub

### Requirement: Creating a catalog leaves an existing one alone

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.DevPc.UnitTests.DevToolTests.Creating_a_catalog_over_one_that_exists_is_refused_and_changes_nothing, integration:dotnet:Backlog.Modules.DevPc.UnitTests.DevToolCatalogSeedTests.Creating_from_this_machine_over_an_existing_catalog_is_refused_and_changes_nothing, integration:dotnet:Backlog.Modules.DevPc.UnitTests.DevToolCatalogSeedTests.The_seeded_write_refuses_an_existing_catalog_too, integration:dotnet:Backlog.Modules.DevPc.UnitTests.DevPcs.DevPcsToolServiceTests.A_catalog_appears_meanwhile]
```

Dev PCs SHALL create a catalog only where none exists, writing over no existing catalog.

#### Scenario: A catalog appears meanwhile

- **Given** a machine offered the choice to create a catalog
- **When** a catalog appears at that path before the reader chooses
- **Then** creating leaves the existing catalog as it was

### Requirement: A catalog created from this machine carries no secret

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.DevPc.UnitTests.ToolsPaneRequirementCaseTests.A_server_with_a_token, integration:dotnet:Backlog.Modules.DevPc.UnitTests.DevPcsStartScreenTests.A_server_with_a_token]
```

Dev PCs SHALL leave every header and environment value out of a catalog created from this machine.

#### Scenario: A server with a token

- **Given** an MCP server registered with Claude with an Authorization header and an API key in its environment
- **When** the reader creates the catalog from this machine
- **Then** the server's entry carries neither value

### Requirement: Creating a catalog from this machine says what it left out

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.DevPc.UnitTests.ToolsPaneRequirementCaseTests.What_was_left_out, integration:dotnet:Backlog.Modules.DevPc.UnitTests.DevPcsStartScreenTests.What_was_left_out, integration:dotnet:Backlog.Modules.DevPc.UnitTests.DevToolCatalogSeedTests.Backlogs_own_server_is_left_out_and_said_to_be_registered_from_settings]
```

After creating a catalog from this machine, Dev PCs SHALL say what it left out.

#### Scenario: What was left out

- **Given** a plugin installed for one project only
- **When** the reader creates the catalog from this machine
- **Then** Dev PCs says the project plugin was left out

#### Scenario: Backlog's own server

- **Given** the `backlog` MCP server registered with Claude
- **When** the reader creates the catalog from this machine
- **Then** Dev PCs says Backlog registers that server from its Settings

## Tool list format

```meta
type: requirements
related: [.devbook/domain/dev-pc-management/features.md#copilot-tool-catalog]
```

> The requirements of reading and writing the maintained tool list's format.

### Requirement: A row is on for the hosts its list names

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.DevPc.UnitTests.DevToolListFieldsTests.Enabled_is_yes_no_or_the_hosts_it_names, integration:dotnet:Backlog.Modules.DevPc.UnitTests.DevToolListFormatTests.A_list_whose_enabled_names_hosts_loads, integration:dotnet:Backlog.Modules.DevPc.UnitTests.DevToolListFormatTests.A_row_on_only_for_a_host_it_is_not_for_offers_nothing_to_install, unit:dotnet:Backlog.Modules.DevPc.UnitTests.DevToolListFieldsTests.A_host_the_row_is_off_for_is_no_reason_to_install, integration:dotnet:Backlog.Modules.DevPc.UnitTests.ToolsPaneListFormatTests.A_host_the_list_leaves_off_reads_off_on_the_rows_chip]
```

The system tools pane SHALL treat a row as on for every host it is for when its `enabled` is yes, for the hosts it names when `enabled` is a list of hosts, and for none when it is no.

#### Scenario: A plugin on for Claude only

- **Given** a plugin for Copilot and Claude whose `enabled` names Claude
- **When** the reader opens the Plugins tab
- **Then** the row's Copilot chip reads off and nothing offers to install it for Copilot

### Requirement: A list newer than the app is refused

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.DevPc.UnitTests.DevToolListFieldsTests.A_newer_format_is_refused_naming_both_numbers, unit:dotnet:Backlog.Modules.DevPc.UnitTests.DevToolListFieldsTests.A_newer_format_written_as_text_or_a_decimal_is_refused_too, integration:dotnet:Backlog.Modules.DevPc.UnitTests.DevToolListFormatTests.A_list_newer_than_this_app_is_refused_naming_both_numbers]
```

The system tools pane SHALL refuse a tool list whose format number is higher than the one the app reads, with a message naming both numbers; a list with no number is format 1.

#### Scenario: A list from a newer app

- **Given** a tool list stamped with a format this app does not know
- **When** the reader checks the tools
- **Then** the pane names the list's format and the app's

### Requirement: No list the app reads or writes holds a secret

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.DevPc.UnitTests.DevToolListFieldsTests.A_secret_anywhere_in_a_list_is_found_by_its_path, unit:dotnet:Backlog.Modules.DevPc.UnitTests.DevToolListFieldsTests.A_reference_to_a_secret_is_not_a_secret, unit:dotnet:Backlog.Modules.DevPc.UnitTests.DevToolListFieldsTests.A_name_that_only_contains_a_credential_word_is_not_a_credential, unit:dotnet:Backlog.Modules.DevPc.UnitTests.DevToolListFieldsTests.A_refusal_names_the_path_and_never_the_value, integration:dotnet:Backlog.Modules.DevPc.UnitTests.DevToolListFormatTests.A_list_holding_a_secret_is_not_read]
```

The system tools pane SHALL refuse to read, import or write a tool list that holds a literal secret, naming where it sits and never its value; a reference to an environment variable is not a secret.

#### Scenario: A token in a server's environment

- **Given** a tool list whose MCP server carries a literal API token in its environment
- **When** the reader checks the tools
- **Then** the pane names the server's environment entry and shows no part of the token

### Requirement: A row's script stays in the list's scripts folder

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.DevPc.UnitTests.DevToolListFormatTests.A_list_whose_script_climbs_out_of_its_folder_is_not_read, unit:dotnet:Backlog.Modules.DevPc.UnitTests.DevToolListFieldsTests.A_script_resolves_only_inside_the_lists_scripts_folder, unit:dotnet:Backlog.Modules.DevPc.UnitTests.DevToolListFieldsTests.A_list_whose_script_leaves_its_folder_is_refused]
```

The system tools pane SHALL read a row's `script` as a path inside the `scripts` folder beside the list, and refuse a list whose script is rooted or leaves that folder.

#### Scenario: A script that climbs out

- **Given** a row whose script is `../escape.ps1`
- **When** the reader checks the tools
- **Then** the pane refuses the list, naming the row and the script

### Requirement: A write stops when the list changed since it was read

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.DevPc.UnitTests.DevToolListFormatTests.A_write_stops_when_the_list_changed_since_it_was_loaded, integration:dotnet:Backlog.Modules.DevPc.UnitTests.DevToolListFormatTests.An_import_stops_when_a_list_appeared_since_none_was_found]
```

The system tools pane SHALL read the tool list again before writing it and stop, with a message, when it changed since the pane loaded it.

#### Scenario: Edited by hand meanwhile

- **Given** a tool list edited by hand after the pane loaded it
- **When** the reader adds a tool
- **Then** the add stops with a message to check again

### Requirement: herdr reads the account folders this machine names

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.DevPc.UnitTests.DevToolListFormatTests.A_herdr_row_reads_the_account_folders_of_this_pc_and_never_those_of_the_list, unit:dotnet:Backlog.Modules.DevPc.UnitTests.DevToolListFieldsTests.Herdrs_account_folders_round_trip_through_this_pcs_file]
```

The system tools pane SHALL read herdr's account folders from this machine's own settings and never from the tool list.

#### Scenario: A list naming other folders

- **Given** a tool list naming herdr account folders this machine does not name
- **When** the reader checks the tools
- **Then** a herdr row says this PC has no account folders set

## Setup run

```meta
type: requirements
related: [.devbook/domain/dev-pc-management/features.md#setup-run, .devbook/domain/dev-pc-management/features.md#ai-tools-steps]
```

> The requirements of the steps that install the list's AI tools, and of what a failed step does to
> the others.

### Requirement: A setup run installs the AI tools

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.DevPc.UnitTests.Setup.SetupAiToolsTests.An_outstanding_tool_is_installed_and_one_that_is_off_here_is_not]
```

A setup run SHALL add every marketplace of the list that is missing or moved, and install each plugin, MCP server and command-line tool that is on for this PC and missing or behind.

#### Scenario: An outstanding tool is installed and one that is off here is not

- **Given** a list with tools that are missing, some of them off on this PC
- **When** the person checks the PC
- **Then** the steps hold only the missing tools that are on

### Requirement: A tool whose program is still to come is a step

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.DevPc.UnitTests.Setup.SetupAiToolsTests.On_a_new_pc_every_tool_that_is_on_is_a_step_after_its_program]
```

While a program that a tool needs is still to be installed, the Review SHALL offer every such tool that is on, after that program, whatever the check read for it.

#### Scenario: On a new pc every tool that is on is a step after its program

- **Given** a PC without Claude Code, Git and Node.js, where no tool can be looked up
- **When** the person checks the PC
- **Then** the Review holds every tool that is on, each step after the programs it needs

### Requirement: The Review shows the AI tools as a few steps

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.DevPc.UnitTests.Setup.SetupAiToolsTests.Each_plugin_repository_is_one_step_with_its_marketplace_first, seam:dotnet:Backlog.Modules.DevPc.UnitTests.Setup.SetupAiToolsTests.A_step_with_nothing_to_do_is_not_offered, seam:dotnet:Backlog.Modules.DevPc.UnitTests.DevPcsSetupScreenTests.The_review_says_what_an_ai_tools_step_installs_and_what_it_takes_off]
```

The Review SHALL show one step per plugin repository, one for the MCP servers and one for the command-line tools, each saying what it installs and takes off, and none with nothing to do.

#### Scenario: Each plugin repository is one step with its marketplace first

- **Given** plugins of two repositories, two MCP servers and a command-line tool to install
- **When** the person checks the PC
- **Then** the Review shows four steps, each marketplace before its plugins

#### Scenario: A step with nothing to do is not offered

- **Given** a PC where every tool is as the list has it
- **When** the person checks the PC
- **Then** the Review offers no step for them and counts them as done

#### Scenario: The review says what an ai tools step installs and what it takes off

- **Given** a repository with two plugins to install and one that is off but still there
- **When** the Review opens
- **Then** its step counts what it installs and names what it takes off

### Requirement: Claude's rules come after the plugins that bring them

```meta
type: requirement
related: [.devbook/domain/dev-pc-management/features.md#claude-steps]
tests: [seam:dotnet:Backlog.Modules.DevPc.UnitTests.Setup.SetupAiToolsTests.The_rules_step_runs_after_the_step_that_holds_its_plugin, seam:dotnet:Backlog.Modules.DevPc.UnitTests.Setup.SetupAiToolsTests.A_plugin_that_is_installed_or_off_here_holds_back_no_rules]
```

The step that adds Claude's rules SHALL run after the step that installs the plugin they come from, and SHALL not wait for a plugin that is installed or off here.

#### Scenario: The rules step runs after the step that holds its plugin

- **Given** a plugin with rules that is not installed yet
- **When** the person checks the PC
- **Then** the step that installs the plugin comes first and the rules step waits for it

#### Scenario: A plugin that is installed or off here holds back no rules

- **Given** a plugin with rules that is installed already
- **When** the person checks the PC
- **Then** the rules step waits for no plugin

### Requirement: A failed step holds back only the steps that need it

```meta
type: requirement
related: [.devbook/arc42/adr/0103-dev-pcs-is-a-second-app-in-this-repository.md]
tests: [seam:dotnet:Backlog.Modules.DevPc.UnitTests.Setup.SetupRunTests.A_failed_step_holds_back_only_the_steps_that_need_it_however_far_down, seam:dotnet:Backlog.Modules.DevPc.UnitTests.Setup.SetupAiToolsTests.A_failed_plugin_step_holds_back_only_claudes_rules_until_it_is_tried_again, seam:dotnet:Backlog.Modules.DevPc.UnitTests.Setup.SetupAiToolsTests.One_failed_tool_is_named_with_its_reason_and_does_not_stop_the_others]
```

A step SHALL name each tool that failed with its reason, still do its other tools, and hold back only the steps that need it until it is tried again.

#### Scenario: A failed step holds back only the steps that need it however far down

- **Given** a program that fails to install, with two steps after it that need it
- **When** the run goes on
- **Then** those two are held back and every other step runs

#### Scenario: A failed plugin step holds back only claudes rules until it is tried again

- **Given** a plugin that fails to install and brings Claude's rules
- **When** the person tries its step again and it succeeds
- **Then** the rules step, held back until then, runs too

#### Scenario: One failed tool is named with its reason and does not stop the others

- **Given** three MCP servers, two of which cannot be registered
- **When** their step runs
- **Then** the third is registered while the failed step names the other two with their reasons

### Requirement: A step finds the programs the run installed

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.DevPc.UnitTests.Setup.SetupAiToolsTests.A_program_an_earlier_step_installed_is_found_without_restarting_the_app, seam:dotnet:Backlog.Modules.DevPc.UnitTests.Setup.SetupAiToolsTests.A_program_that_is_still_missing_fails_the_step]
```

A step SHALL find a program that an earlier step of the run installed without a restart of the app, and SHALL fail with the reason when a program it needs is missing.

#### Scenario: A program an earlier step installed is found without restarting the app

- **Given** a program installed after the app started
- **When** a step that needs it runs
- **Then** the step looks in the folders Windows names now and in those only the app has

#### Scenario: A program that is still missing fails the step

- **Given** a PC without Claude Code, which the person left out of the run
- **When** the MCP servers' step runs
- **Then** it fails and says that the Claude CLI was not found

### Requirement: An AI tools step shows its part of the guide

```meta
type: requirement
related: [.devbook/domain/dev-pc-management/features.md#setup-guide-in-the-app]
tests: [seam:dotnet:Backlog.Modules.DevPc.UnitTests.DevPcsSetupScreenTests.A_failed_ai_tools_step_shows_its_part_of_the_guide]
```

A failed step of the AI tools SHALL show the part of the setup guide that says what to try.

#### Scenario: A failed ai tools step shows its part of the guide

- **Given** a guide with a part on plugins that are not installed
- **When** a plugin step fails
- **Then** the step shows that part

## Claude steps

```meta
type: requirements
related: .devbook/domain/dev-pc-management/features.md#claude-steps
```

### Requirement: Claude's rules are added and none is taken out

```meta
type: requirement
tests: integration:dotnet:Backlog.Modules.DevPc.UnitTests.Setup.AiToolScriptTests.Rules_are_added_once_and_everything_else_in_the_settings_is_kept
```

The rules step SHALL add the allow and deny rules of each installed plugin that is on to Claude's settings, keeping every rule and setting already there.

#### Scenario: Rules are added once and everything else in the settings is kept

- **Given** settings with rules of the person's own and a plugin whose rules are partly there
- **When** the step runs twice
- **Then** the missing rules follow the person's own, once

### Requirement: herdr's accounts hold the plugins that are on for herdr

```meta
type: requirement
tests: integration:dotnet:Backlog.Modules.DevPc.UnitTests.Setup.AiToolScriptTests.Each_herdr_account_gets_the_plugins_on_for_herdr_and_loses_those_that_are_off
```

The herdr step SHALL, in each account folder this machine names, install, update and switch on the plugins on for herdr, uninstall those that are off, and leave a plugin the list does not name.

#### Scenario: Each herdr account gets the plugins on for herdr and loses those that are off

- **Given** two herdr accounts, one with a plugin that is off for herdr and one of the person's own
- **When** the step runs
- **Then** both accounts hold the plugins on for herdr, the one that is off is gone and the person's own stays

### Requirement: A renamed marketplace brings its plugins along

```meta
type: requirement
tests: integration:dotnet:Backlog.Modules.DevPc.UnitTests.Setup.AiToolScriptTests.A_run_that_failed_halfway_still_brings_the_plugins_over_the_next_time
```

The marketplace step SHALL replace a marketplace registered under one of its earlier names and install its plugins from the present name, on or off as they were, over as many runs as that takes.

#### Scenario: A run that failed halfway still brings the plugins over the next time

- **Given** a run that stopped after removing the earlier name
- **When** the step runs again
- **Then** the plugins are installed from the present name as they were, on or off

### Requirement: A moved marketplace is followed with its plugins

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.DevPc.UnitTests.Setup.AiToolScriptTests.A_moved_marketplace_is_added_again_and_its_plugins_come_back_as_they_were, integration:dotnet:Backlog.Modules.DevPc.UnitTests.Setup.AiToolScriptTests.A_marketplace_that_did_not_move_is_only_updated, integration:dotnet:Backlog.Modules.DevPc.UnitTests.Setup.AiToolScriptTests.A_moved_marketplace_that_was_not_added_is_added_with_its_plugins_the_next_time, seam:dotnet:Backlog.Modules.DevPc.UnitTests.DevToolMovedMarketplaceTests.A_moved_marketplace_is_added_again_and_its_plugins_come_back_as_they_were, seam:dotnet:Backlog.Modules.DevPc.UnitTests.DevToolMovedMarketplaceTests.A_marketplace_that_did_not_move_is_only_updated, seam:dotnet:Backlog.Modules.DevPc.UnitTests.DevToolMovedMarketplaceTests.A_moved_marketplace_that_was_not_added_is_added_with_its_plugins_the_next_time]
```

The herdr step and a marketplace row's Update SHALL replace a marketplace registered from another source than the list's and install its plugins again, on or off as they were, over as many runs as that takes.

#### Scenario: A moved marketplace is added again and its plugins come back as they were

- **Given** a marketplace registered from another source than the list's, with a plugin that is off
- **When** the step runs
- **Then** the marketplace is registered from the list's source with its plugins as they were

#### Scenario: A marketplace that did not move is only updated

- **Given** a marketplace registered from the list's source
- **When** the step runs
- **Then** the marketplace is updated and its plugins stay installed

#### Scenario: A moved marketplace that was not added is added with its plugins the next time

- **Given** a run that removed the marketplace and could not add it
- **When** the step runs again
- **Then** the marketplace is added and its plugins are installed as they were

### Requirement: Only a project's second install is removed

```meta
type: requirement
tests: integration:dotnet:Backlog.Modules.DevPc.UnitTests.Setup.AiToolScriptTests.A_second_install_in_a_project
```

The duplicates step SHALL uninstall a plugin from a project only when it is also installed and on for the person everywhere.

#### Scenario: A second install in a project

- **Given** a project with one plugin the person has everywhere and one they do not
- **When** the step runs
- **Then** the first is uninstalled from that project and the second stays

### Requirement: Programs are closed only when the person ticks it

```meta
type: requirement
tests: integration:dotnet:Backlog.Modules.DevPc.UnitTests.Setup.AiToolScriptTests.Only_the_named_programs_and_those_of_the_tools_folder_are_closed
```

A setup run SHALL leave the step that closes programs out until the person ticks it, and the step SHALL close only Claude, Copilot and the programs in the .NET tools folder.

#### Scenario: Only the named programs and those of the tools folder are closed

- **Given** a named program, one in the tools folder and another program
- **When** the step runs
- **Then** the first two are closed and the other still runs

## Tool list page

```meta
type: requirements
related: [.devbook/domain/dev-pc-management/features.md#tool-list-page]
```

> The requirements of Dev PCs' Tool list page, and of the Overview's stale cache, Undo and last run output.

### Requirement: The tool list page offers nothing that checks or updates this PC

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.DevPc.UnitTests.DevPcsToolListTests.The_list_alone_offers_no_check_update_or_overview, seam:dotnet:Backlog.Modules.DevPc.UnitTests.DevPcsToolListTests.The_list_alone_leaves_the_stale_cache_to_the_overview]
```

The tool list page SHALL offer no check, update, install, Overview tab, run transcript, Needs action filter, attention count or stale cache.

#### Scenario: The list alone offers no check update or overview

- **Given** a list with a plugin behind
- **When** the tool list page opens
- **Then** it shows no Check for updates, Update all, Overview tab, transcript link, Needs action filter or tab count

#### Scenario: The list alone leaves the stale cache to the overview

- **Given** a plugin with a cached version nothing loads
- **When** the tool list page opens
- **Then** it shows neither the cached versions nor Clear stale cache

### Requirement: A row on the tool list page is the entry and its switch

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.DevPc.UnitTests.DevPcsToolListTests.A_row_on_the_list_alone_has_its_switch_and_remove, seam:dotnet:Backlog.Modules.DevPc.UnitTests.DevPcsToolListTests.A_row_on_the_list_alone_shows_no_version_or_action, seam:dotnet:Backlog.Modules.DevPc.UnitTests.DevPcsToolListTests.Switching_a_row_off_on_the_list_alone_reaches_the_port]
```

Each row of the tool list page SHALL show the entry with its on-or-off switch for this PC and, where the list can be edited, Remove, and no version, state or action.

#### Scenario: A row on the list alone has its switch and remove

- **Given** a plugin in a list this PC can edit
- **When** the tool list page opens
- **Then** its row has the on-or-off switch and Remove

#### Scenario: A row on the list alone shows no version or action

- **Given** a plugin behind
- **When** the tool list page opens
- **Then** its row shows no Installed, Status or Update

#### Scenario: Switching a row off on the list alone reaches the port

- **Given** a plugin that is on
- **When** the person switches it off
- **Then** it is switched off for this PC

### Requirement: Settings holds the tool list page

```meta
type: requirement
tests: seam:dotnet:Backlog.Modules.DevPc.UnitTests.DevPcsToolListTests.Settings_opens_the_tool_list_on_a_page_of_its_own
```

Dev PCs SHALL show the tool list page as a page of its Settings, beside the page with where the list comes from.

#### Scenario: Settings opens the tool list on a page of its own

- **Given** a list with a plugin
- **When** the person opens Tool list in Settings
- **Then** the plugin shows without the General settings

### Requirement: The tool list page filters by host only where entries name hosts

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.DevPc.UnitTests.DevPcsToolListTests.The_list_alone_offers_the_host_filter_only_where_entries_name_hosts, seam:dotnet:Backlog.Modules.DevPc.UnitTests.DevPcsToolListTests.A_remembered_host_leaves_the_applications_on_the_list_alone]
```

The tool list page SHALL offer and apply the host filter on Plugins and MCP servers, and on no other kind.

#### Scenario: The list alone offers the host filter only where entries name hosts

- **Given** the tool list page
- **When** the person opens Applications
- **Then** no host filter shows

#### Scenario: A remembered host leaves the applications on the list alone

- **Given** a PC whose host filter was last left on Copilot
- **When** the person opens Applications
- **Then** every application shows

### Requirement: A row that sets up the PC is not an application

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.DevPc.UnitTests.DevPcsToolListTests.A_row_that_sets_up_the_pc_is_a_pc_setting_and_not_an_application, seam:dotnet:Backlog.Modules.DevPc.UnitTests.DevPcsToolListTests.The_overview_counts_a_pc_setting_apart_from_the_programs]
```

The tools pane, the tool list page and the Overview SHALL file a row the list marks as a setting under PC settings and not under the applications.

#### Scenario: A row that sets up the PC is a PC setting and not an application

- **Given** a list whose Dev Drive row is marked as a setting
- **When** the tool list page opens
- **Then** the Dev Drive is under PC settings only

#### Scenario: The Overview counts a PC setting apart from the programs

- **Given** a list with one program and a Dev Drive row marked as a setting
- **When** the Overview opens
- **Then** Programs and PC settings each count one

### Requirement: The tool list page counts the list

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.DevPc.UnitTests.DevPcsToolListTests.The_list_alone_opens_on_the_first_kind_with_every_group_open_and_counts_the_list, seam:dotnet:Backlog.Modules.DevPc.UnitTests.DevPcsToolListTests.A_remembered_overview_opens_the_list_alone_on_the_first_kind]
```

The tool list page SHALL open on the remembered kind, else the first, with every group open, say how many of the tab's kind the list holds, and how many are on for this PC and switched off here.

#### Scenario: The list alone opens on the first kind with every group open and counts the list

- **Given** three plugins, one switched off here
- **When** the tool list page opens
- **Then** it shows Plugins, all three rows, "Three plugins in the list" and "2 on for this PC · 1 switched off here"

#### Scenario: A remembered overview opens the list alone on the first kind

- **Given** a PC whose tools pane was last left on its Overview
- **When** the tool list page opens
- **Then** it shows Plugins

### Requirement: The Overview clears the stale cache after asking

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.DevPc.UnitTests.DevPcsToolListTests.Clear_asks_first, seam:dotnet:Backlog.Modules.DevPc.UnitTests.DevPcsToolListTests.Confirming_clears_the_stale_cache_as_the_last_run]
```

The Overview SHALL list Claude's cached versions nothing loads under Needs you and delete them only once the person confirms, keeping the clear as the last run.

#### Scenario: Clear asks first

- **Given** a plugin with one cached version nothing loads
- **When** the person presses Clear under Needs you
- **Then** nothing is deleted until the person confirms

#### Scenario: Confirming clears the stale cache as the last run

- **Given** the Clear the stale cache question
- **When** the person confirms
- **Then** the last run is a Clear stale cache

### Requirement: Undo takes back a Done here

```meta
type: requirement
tests: seam:dotnet:Backlog.Modules.DevPc.UnitTests.DevPcsToolListTests.Undo_takes_back_a_done_here
```

After Done here, the Overview SHALL offer Undo, which takes the confirmation back, until anything else is pressed.

#### Scenario: Undo takes back a done here

- **Given** a step to do by hand that Done here just confirmed
- **When** the person presses Undo
- **Then** the step is no longer confirmed

### Requirement: The Overview shows the last run's output

```meta
type: requirement
tests: seam:dotnet:Backlog.Modules.DevPc.UnitTests.DevPcsToolListTests.Show_output_opens_the_last_run_on_the_overview
```

The Overview SHALL show the last run's whole output in a dialog of its own, without leaving the Overview.

#### Scenario: Show output opens the last run on the overview

- **Given** a last run with output
- **When** the person presses Show output
- **Then** a dialog shows the output and the Overview stays open

## Settings

```meta
type: requirements
related: [.devbook/domain/dev-pc-management/features.md#settings]
```

> The requirements of the sections on Dev PCs' Settings page about this PC's own choices, app
> updates and Backlog.

### Requirement: Settings lists what this PC switched itself

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.DevPc.UnitTests.DevPcsSettingsSectionsTests.An_entry_off_here_and_on_in_the_list, seam:dotnet:Backlog.Modules.DevPc.UnitTests.DevPcsSettingsSectionsTests.A_choice_equal_to_the_list_is_listed_too, seam:dotnet:Backlog.Modules.DevPc.UnitTests.DevPcsSettingsSectionsTests.A_choice_for_an_entry_that_left_the_list_is_not_listed]
```

Dev PCs SHALL list in its Settings every entry of the list this PC switched on or off itself, with what the list says and what this PC says.

#### Scenario: An entry off here and on in the list

- **Given** an entry the list has on and this PC switched off
- **When** Settings opens
- **Then** the entry shows with "On in the list, off here" and Follow the list

#### Scenario: A choice equal to the list is listed too

- **Given** an entry this PC switched off and on again, which the list has on
- **When** Settings opens
- **Then** the entry shows as on by this PC's own choice, with Follow the list

#### Scenario: A choice for an entry that left the list is not listed

- **Given** this PC's choice for an entry the list no longer has
- **When** Settings opens
- **Then** no row shows for it

### Requirement: Follow the list takes this PC's choice out

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.DevPc.UnitTests.DevPcsSettingsSectionsTests.Following_the_list_removes_the_override, seam:dotnet:Backlog.Modules.DevPc.UnitTests.DevPcsSettingsSectionsTests.A_later_change_to_the_list_reaches_this_PC, seam:dotnet:Backlog.Modules.DevPc.UnitTests.DevPcsSettingsSectionsTests.Done_here_stays_when_the_list_is_followed, seam:dotnet:Backlog.Modules.DevPc.UnitTests.DevPcsSettingsSectionsTests.Following_the_list_installs_nothing]
```

Follow the list SHALL remove this PC's on-or-off choice for that one entry and nothing else, so the entry is on or off as the list says from then on.

#### Scenario: Following the list removes the override

- **Given** an entry this PC switched off, among this PC's choices
- **When** the person presses Follow the list on it
- **Then** its row goes and this PC's choices hold no on-or-off choice for it

#### Scenario: A later change to the list reaches this PC

- **Given** an entry that follows the list again
- **When** the list switches it off
- **Then** it is off on this PC

#### Scenario: Done here stays when the list is followed

- **Given** an entry this PC switched off and marked Done here
- **When** the person presses Follow the list on it
- **Then** it is still marked Done here

#### Scenario: Following the list installs nothing

- **Given** an entry this PC switched off that is not installed
- **When** the person presses Follow the list on it
- **Then** no install, update or removal runs

### Requirement: Settings says whether Dev PCs is up to date

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.DevPc.UnitTests.DevPcsSettingsSectionsTests.Dev_PCs_is_up_to_date, seam:dotnet:Backlog.Modules.DevPc.UnitTests.DevPcsSettingsSectionsTests.Check_now_finds_a_new_version, seam:dotnet:Backlog.Modules.DevPc.UnitTests.DevPcsSettingsSectionsTests.The_check_fails, seam:dotnet:Backlog.Modules.DevPc.UnitTests.DevPcsSettingsSectionsTests.A_copy_that_is_not_updated_this_way]
```

Dev PCs SHALL say in its Settings whether it is up to date, checking when the page opens and on Check now, without installing anything.

#### Scenario: Dev PCs is up to date

- **Given** no newer version at the update source
- **When** Settings opens
- **Then** it says Dev PCs is up to date

#### Scenario: Check now finds a new version

- **Given** a version newer than this one, published after Settings opened
- **When** the person presses Check now
- **Then** it says a new version is available

#### Scenario: The check fails

- **Given** the update source cannot be reached
- **When** the person presses Check now
- **Then** it says Dev PCs could not check for a new version

#### Scenario: A copy that is not updated this way

- **Given** a copy of Dev PCs that was not installed from its installer file
- **When** Settings opens
- **Then** it says so and shows no Check now

### Requirement: Settings opens Backlog when it is installed

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.DevPc.UnitTests.DevPcsSettingsSectionsTests.Open_Backlog_opens_it, seam:dotnet:Backlog.Modules.DevPc.UnitTests.DevPcsSettingsSectionsTests.Backlog_is_not_installed, seam:dotnet:Backlog.Modules.DevPc.UnitTests.DevPcsSettingsSectionsTests.Backlog_does_not_open]
```

Dev PCs SHALL say in its Settings whether Backlog is installed on this PC and that Backlog registers its own MCP server, and offer Open Backlog only when it is installed.

#### Scenario: Open Backlog opens it

- **Given** a PC with Backlog installed
- **When** the person presses Open Backlog
- **Then** Backlog is opened

#### Scenario: Backlog is not installed

- **Given** a PC without Backlog
- **When** Settings opens
- **Then** it says Backlog is not installed and shows no Open Backlog

#### Scenario: Backlog does not open

- **Given** a PC with Backlog installed, where Windows refuses to open it
- **When** the person presses Open Backlog
- **Then** Settings says Backlog could not be opened

## Overview list

```meta
type: requirements
related: [.devbook/domain/dev-pc-management/features.md#overview-list]
```

> The requirements of the list on Dev PCs' Overview.

### Requirement: The Overview shows what needs the person or the whole list

```meta
type: requirement
tests: seam:dotnet:Backlog.Modules.DevPc.UnitTests.DevPcsOverviewTests.The_whole_list_also_shows_what_is_fine_and_what_is_off
```

The Overview SHALL show either only the entries that need the person, which it opens on, or every entry in the list, and count both.

#### Scenario: The whole list also shows what is fine and what is off

- **Given** a list with a program missing, one installed and one switched off
- **When** the person presses Whole list
- **Then** all three show, with the third switched off for this PC

### Requirement: The Overview filters on type

```meta
type: requirement
tests: seam:dotnet:Backlog.Modules.DevPc.UnitTests.DevPcsOverviewTests.The_type_filter_shows_one_type_and_an_extension_is_a_type_of_its_own
```

The Overview SHALL narrow to one type of entry the person picks: plugins, programs, PC settings, VS Code extensions, MCP servers, command lines or steps by hand.

#### Scenario: The type filter shows one type and an extension is a type of its own

- **Given** a program, a VS Code extension and a plugin that need the person
- **When** the person picks VS Code extensions
- **Then** only the extension shows

### Requirement: Every row on the Overview says what to do

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.DevPc.UnitTests.DevPcsOverviewTests.A_row_the_app_cannot_install_leads_to_the_setup_run_or_the_guide, seam:dotnet:Backlog.Modules.DevPc.UnitTests.DevPcsOverviewTests.A_command_line_tool_offers_what_can_be_done_with_it]
```

The Overview SHALL give every row that needs the person where it stands and the button that helps, leading to Set up this PC or the setup guide where the Overview cannot do it.

#### Scenario: A row the app cannot install leads to the setup run or the guide

- **Given** a program installed by hand and a step the setup run does
- **When** the person presses each row's button
- **Then** the first opens the guide at its heading and the second opens Set up this PC

#### Scenario: A command line tool offers what can be done with it

- **Given** a missing command-line tool, one that is behind and one that updates itself to a version nothing looks up
- **When** the person reads the Overview
- **Then** the first offers Install and the other two offer Update

### Requirement: A step nothing can check does not need the person

```meta
type: requirement
tests: seam:dotnet:Backlog.Modules.DevPc.UnitTests.DevPcsOverviewTests.A_step_without_a_check_does_not_need_the_person
```

The Overview SHALL leave a setup step whose script has no check out of what needs the person.

#### Scenario: A step without a check does not need the person

- **Given** a list whose only entry is a step with a script and no check
- **When** the Overview opens
- **Then** it says nothing needs the person

### Requirement: Plugins show by repository with what is on and off

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.DevPc.UnitTests.DevPcsOverviewTests.A_repositorys_plugins_show_what_is_on_and_what_is_off, seam:dotnet:Backlog.Modules.DevPc.UnitTests.DevToolPluginGroupTests.Plugins_group_by_the_repository_they_come_from_with_its_marketplace]
```

The Overview SHALL group the plugins by the repository they come from and show for each plugin whether it is on for this PC, for which hosts, and where it stands.

#### Scenario: A repositorys plugins show what is on and what is off

- **Given** a repository with a plugin on and behind and one off but still installed
- **When** the Overview opens
- **Then** both show under the repository, the first On and the second Off and still in its host

#### Scenario: Plugins group by the repository they come from with its marketplace

- **Given** plugins from two repositories
- **When** the Overview groups them
- **Then** each repository has its own plugins and marketplace

### Requirement: A repository's update leaves its plugins as the list has them

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.DevPc.UnitTests.DevToolPluginGroupTests.An_update_takes_what_is_on_and_behind_or_missing_and_what_is_off_and_installed, seam:dotnet:Backlog.Modules.DevPc.UnitTests.DevToolPluginGroupTests.An_update_of_a_repository_acts_on_its_own_rows_marketplace_first_and_no_other_repositorys, seam:dotnet:Backlog.Modules.DevPc.UnitTests.DevPcsOverviewTests.A_repositorys_update_runs_its_plugins_and_is_the_last_run, seam:dotnet:Backlog.Modules.DevPc.UnitTests.DevToolPluginGroupTests.An_update_switches_on_what_the_host_has_switched_off]
```

A repository's Update SHALL install, update or switch on each of its plugins on the hosts it is on for, remove it from each host it is off for, and touch no other repository's plugins.

#### Scenario: An update takes what is on and behind or missing and what is off and installed

- **Given** a repository with one plugin behind and one that is off but installed
- **When** the person presses Update
- **Then** the run takes both

#### Scenario: An update of a repository acts on its own rows marketplace first and no other repositorys

- **Given** two repositories that both need an update
- **When** the person updates one
- **Then** its marketplace goes first and the other repository is left alone

#### Scenario: A repositorys update runs its plugins and is the last run

- **Given** a repository that needs an update
- **When** its Update finishes
- **Then** it is this PC's last run

#### Scenario: An update switches on what the host has switched off

- **Given** a plugin that is on in the list and switched off in Claude
- **When** the person updates its repository
- **Then** Claude has it switched on

### Requirement: Taking a plugin off leaves what came from elsewhere

```meta
type: requirement
tests: seam:dotnet:Backlog.Modules.DevPc.UnitTests.DevToolDetectionTests.Taking_a_plugin_off_leaves_what_came_from_elsewhere
```

An Update SHALL leave a plugin it is to take off where it is when Copilot got it from another source than the list names, or when only a project installed it in Claude.

#### Scenario: Taking a plugin off leaves what came from elsewhere

- **Given** a plugin that is off, with a Copilot copy of the same name from another owner
- **When** the person updates its repository
- **Then** the copy stays in Copilot

## Local tool enablement and updates

```meta
type: requirements
related: [.devbook/domain/dev-pc-management/features.md#local-tool-enablement-and-updates, .devbook/domain/dev-pc-management/features.md#last-run-record]
```

> The requirements of acting on the tools of the machine the person is at.

### Requirement: Each tool action reports its outcome

```meta
type: requirement
tests: seam:dotnet:Backlog.Modules.DevPc.UnitTests.ToolsPaneRequirementCaseTests.A_failed_update
```

The system tools pane SHALL report whether each check, update, install and switch on or off succeeded.

#### Scenario: A failed update

- **Given** a plugin whose update fails
- **When** the reader presses Update on its row
- **Then** the pane says the update failed

### Requirement: A tool is not called up to date without a version to compare

```meta
type: requirement
related: [.devbook/domain/dev-pc-management/domain.invariants.md#invariant-versions-are-compared-only-within-one-authority]
tests: [seam:dotnet:Backlog.Modules.DevPc.UnitTests.ToolsPaneTests.A_tool_whose_available_version_is_unknown_says_so, seam:dotnet:Backlog.Modules.DevPc.UnitTests.ToolsPaneTests.A_row_whose_two_columns_came_from_two_authorities_offers_nothing_to_press]
```

For an installed tool it can update, other than a marketplace, the system tools pane SHALL note "Version unknown" instead of "Up to date" when no host has an available version to compare with the installed one.

#### Scenario: A tool whose available version is unknown says so

- **Given** an installed plugin whose available version could not be looked up
- **When** the pane shows its row
- **Then** the row's note reads "Version unknown"

#### Scenario: A row whose two columns came from two authorities offers nothing to press

- **Given** a plugin whose installed and available versions come from different sources
- **When** the pane shows its row
- **Then** the row's note reads "Version unknown" with no Update offered

### Requirement: A program installed another way is not missing

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.DevPc.UnitTests.DevToolDetectionTests.A_program_that_answers_on_path_is_installed_though_winget_does_not_list_it, seam:dotnet:Backlog.Modules.DevPc.UnitTests.DevToolDetectionTests.A_program_installed_as_a_package_the_entry_names_is_installed, seam:dotnet:Backlog.Modules.DevPc.UnitTests.DevToolDetectionTests.An_mcp_server_an_enabled_claude_plugin_brings_is_installed]
```

A check SHALL read an entry as installed when its program answers on PATH in a version the entry accepts, when a package it also goes by is installed, or when an enabled Claude plugin brings its MCP server.

#### Scenario: A program that answers on path is installed though winget does not list it

- **Given** a program that winget does not list and that answers on PATH
- **When** the list is checked
- **Then** the program is installed and its newest version is unknown

#### Scenario: A program installed as a package the entry names is installed

- **Given** an installed package whose id the entry names as its other id
- **When** the list is checked
- **Then** the entry is installed

#### Scenario: An mcp server an enabled claude plugin brings is installed

- **Given** an MCP server declared by an enabled Claude plugin
- **When** the list is checked
- **Then** the server is installed

### Requirement: A command-line tool is looked up where it installs

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.DevPc.UnitTests.DevToolDetectionTests.A_command_line_tool_is_looked_up_where_it_installs, seam:dotnet:Backlog.Modules.DevPc.UnitTests.DevToolDetectionTests.A_command_line_tool_nothing_could_look_up_is_unknown_not_missing]
```

A check SHALL look a command-line tool up in npm, in the .NET tools or by its command, and call it unknown rather than missing when none of them could answer.

#### Scenario: A command line tool is looked up where it installs

- **Given** a command-line tool installed through npm
- **When** the list is checked
- **Then** it is installed at the version npm lists

#### Scenario: A command line tool nothing could look up is unknown not missing

- **Given** a command-line tool from npm on a PC where npm does not answer
- **When** the list is checked
- **Then** its state is unknown

### Requirement: A command-line tool is installed the way its row names

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.DevPc.UnitTests.DevToolCliToolTests.A_missing_command_line_tool_is_installed_the_way_its_row_names, seam:dotnet:Backlog.Modules.DevPc.UnitTests.DevToolCliToolTests.An_installed_command_line_tool_is_updated_the_way_its_row_names, seam:dotnet:Backlog.Modules.DevPc.UnitTests.DevToolCliToolTests.Switching_a_command_line_tool_off_removes_its_package, seam:dotnet:Backlog.Modules.DevPc.UnitTests.DevToolCliToolTests.Switching_a_command_off_leaves_it_and_says_to_remove_it_by_hand, seam:dotnet:Backlog.Modules.DevPc.UnitTests.DevToolCliToolTests.An_install_script_that_is_not_on_https_is_not_run]
```

Dev PCs SHALL install, update and switch off a command-line tool through the npm package, .NET tool or command its row names, and run an install script only from an https address.

#### Scenario: A missing command line tool is installed the way its row names

- **Given** a missing command-line tool whose row names an npm package
- **When** the person installs it
- **Then** npm installs that package at its newest version

#### Scenario: An installed command line tool is updated the way its row names

- **Given** an installed command-line tool whose row names a command and its update arguments
- **When** the person updates it
- **Then** the command runs with those arguments

#### Scenario: Switching a command line tool off removes its package

- **Given** an installed command-line tool whose row names a .NET tool
- **When** the person switches it off
- **Then** the .NET tool is uninstalled

#### Scenario: Switching a command off leaves it and says to remove it by hand

- **Given** an installed command-line tool whose row names a command
- **When** the person switches it off
- **Then** it stays and the message says to remove it by hand

#### Scenario: An install script that is not on https is not run

- **Given** a missing command-line tool whose install script is on an http address
- **When** the person installs it
- **Then** nothing is downloaded and the install fails

### Requirement: A command-line tool is compared with the newest version its source publishes

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.DevPc.UnitTests.DevToolCliToolTests.An_installed_package_that_is_behind_has_an_update, seam:dotnet:Backlog.Modules.DevPc.UnitTests.DevToolCliToolTests.A_package_whose_newest_version_is_not_answered_is_unknown, seam:dotnet:Backlog.Modules.DevPc.UnitTests.DevToolCliToolTests.Update_all_takes_a_command_line_tool_that_is_behind_and_leaves_a_missing_one]
```

A check SHALL compare an installed npm package or .NET tool with the newest version its source publishes, so that Update all takes the ones that are behind.

#### Scenario: An installed package that is behind has an update

- **Given** an npm package installed at 2.4.2 while npm publishes 2.5.0
- **When** the list is checked
- **Then** its row has an update to 2.5.0

#### Scenario: A package whose newest version is not answered is unknown

- **Given** an installed npm package whose newest version npm does not answer
- **When** the list is checked
- **Then** its state is unknown

#### Scenario: Update all takes a command line tool that is behind and leaves a missing one

- **Given** one npm package that is behind and one that is missing
- **When** the person presses Update all
- **Then** only the one that is behind is updated

### Requirement: A command-line tool counts as installed only when it is there

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.DevPc.UnitTests.DevToolCliToolTests.A_failed_install_names_its_reason, seam:dotnet:Backlog.Modules.DevPc.UnitTests.DevToolCliToolTests.An_install_script_that_leaves_no_command_is_a_failure, seam:dotnet:Backlog.Modules.DevPc.UnitTests.DevToolCliToolTests.A_command_not_on_path_after_its_install_script_asks_for_a_restart_of_the_app]
```

Dev PCs SHALL report a command-line tool install that failed with its reason, and treat an install script that leaves no command at its path as failed.

#### Scenario: A failed install names its reason

- **Given** an npm install that is refused for want of rights
- **When** the person installs the tool
- **Then** the message gives npm's reason and the command to run in an elevated shell

#### Scenario: An install script that leaves no command is a failure

- **Given** an install script that ends well without placing the command
- **When** the person installs the tool
- **Then** the install fails and names the path where the command is absent

#### Scenario: A command not on path after its install script asks for a restart of the app

- **Given** an install script for a command the row names without a path
- **When** the script ends well and the command is still not found
- **Then** the message asks to restart Dev PCs

### Requirement: A running Update all shows its progress

```meta
type: requirement
tests: seam:dotnet:Backlog.Modules.DevPc.UnitTests.ToolsPaneRunStatesTests.A_run_in_progress_takes_over_the_header_and_disables_both_acts
```

While an Update all runs, the system tools pane SHALL show how many tools it takes, how many are done and how many are running.

#### Scenario: Progress

- **Given** an Update all of three tools with one done and one running
- **When** the pane redraws
- **Then** the header reads Updating with three tools, one done and one running

### Requirement: A running Update all locks Check and Update

```meta
type: requirement
tests: seam:dotnet:Backlog.Modules.DevPc.UnitTests.ToolsPaneRunStatesTests.A_run_in_progress_takes_over_the_header_and_disables_both_acts
```

While an Update all runs, the system tools pane SHALL offer no check or update until it ends.

#### Scenario: Locked

- **Given** an Update all still running
- **When** the reader looks at the toolbar
- **Then** Check and Update are unavailable

### Requirement: This run lists every tool the run takes

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.DevPc.UnitTests.ToolsPaneRunStatesTests.The_queue_names_every_step_with_its_state_versions_and_time, seam:dotnet:Backlog.Modules.DevPc.UnitTests.ToolsPaneRunStatesTests.Before_the_first_report_every_step_the_run_will_take_is_queued]
```

While an Update all runs, the system tools pane SHALL list every tool it takes in order, each with its state, the versions it goes from and to and, once finished, its duration.

#### Scenario: Mid-run

- **Given** an Update all of two plugins whose first finished in eight seconds
- **When** the pane redraws
- **Then** This run reads the first done in 8 s with the second running

### Requirement: A failed step returns its tool to needing action

```meta
type: requirement
tests: seam:dotnet:Backlog.Modules.DevPc.UnitTests.ToolsPaneRunStatesTests.A_failed_step_returns_to_its_row_with_the_error_and_keeps_its_transcript
```

The system tools pane SHALL show a tool whose step failed in the last run as needing action, with the reason under its row, until the next run starts.

#### Scenario: Failed step

- **Given** an Update all whose step for one plugin failed with "network unreachable"
- **When** the run ends
- **Then** the plugin's row needs action with "network unreachable" under it

#### Scenario: Next run

- **Given** that failed plugin
- **When** the next run starts
- **Then** the reason leaves its row

### Requirement: A read-only host's Update all is kept as a failed run

```meta
type: requirement
tests: integration:dotnet:Backlog.Modules.DevPc.UnitTests.ToolsPaneRequirementCaseTests.Read_only_host
```

On a host that only reads the catalog, the system tools pane SHALL refuse an Update all before any tool is touched and keep it as a failed last run with no tool steps, the refusal as its transcript.

#### Scenario: Read-only host

- **Given** a host that only reads the catalog
- **When** the reader starts Update all
- **Then** Last run reads Failed with no tool steps

## Docker data

```meta
type: requirements
related: [.devbook/domain/dev-pc-management/features.md#docker-data, .devbook/domain/dev-pc-management/features.md#containers-by-repository]
```

> The requirements of Docker's card on the Disk space screen.

### Requirement: Docker shows beside the worktrees

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.DevPc.UnitTests.Disk.DockerSpaceScreensTests.Docker_beside_the_worktrees, seam:dotnet:Backlog.Modules.DevPc.UnitTests.Disk.DockerCliTests.A_read_gives_each_kind_its_count_size_and_reclaimable_space_and_the_dangling_images]
```

The Disk space screen SHALL show Docker below the worktrees: each kind of data with its count, size and reclaimable space, and what each clean-up may free.

#### Scenario: Docker beside the worktrees

- **Given** a Docker holding 41.7 GB
- **When** the person opens the Disk space screen
- **Then** Docker reads 41.7 GB below the worktrees, with a row per kind

### Requirement: Stopped containers show per repository

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.DevPc.UnitTests.Disk.DockerSpaceScreensTests.Stopped_containers_show_per_repository_with_count_size_and_last_stop, seam:dotnet:Backlog.Modules.DevPc.UnitTests.Disk.DockerCliTests.A_read_gives_each_stopped_container_its_origin_size_and_when_it_stopped]
```

The card SHALL list the stopped containers in one row per origin, with their number, their size and when the last of them stopped.

#### Scenario: Stopped containers show per repository with count size and last stop

- **Given** three stopped containers of Backlog among others
- **When** the person opens the Disk space screen
- **Then** Backlog has one row with their number, size and last stop

### Requirement: A container is never traced by a guess

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.DevPc.UnitTests.Disk.ContainerOriginsTests.A_folder_label_names_the_repository_the_folder_is_in, seam:dotnet:Backlog.Modules.DevPc.UnitTests.Disk.ContainerOriginsTests.A_compose_project_whose_mounts_are_all_in_one_repository_is_that_repositorys, seam:dotnet:Backlog.Modules.DevPc.UnitTests.Disk.ContainerOriginsTests.A_compose_project_with_mounts_in_two_repositories_keeps_its_own_name, seam:dotnet:Backlog.Modules.DevPc.UnitTests.Disk.ContainerOriginsTests.A_container_whose_own_folder_is_gone_takes_no_folder_from_a_project_of_the_same_name, seam:dotnet:Backlog.Modules.DevPc.UnitTests.Disk.ContainerOriginsTests.An_aspire_network_names_its_application_unless_the_name_is_generic, seam:dotnet:Backlog.Modules.DevPc.UnitTests.Disk.ContainerOriginsTests.Containers_that_cannot_be_traced_are_a_group_of_their_own]
```

The app SHALL trace a stopped container only to what its own labels, or its Compose project or Aspire network, name without contradiction, and list every other one as not traced.

#### Scenario: A compose project with mounts in two repositories keeps its own name

- **Given** a Compose project whose containers mount folders of two repositories
- **When** Docker is read
- **Then** its containers are listed under the Compose project

#### Scenario: Containers that cannot be traced are a group of their own

- **Given** a container without labels
- **When** Docker is read
- **Then** it is listed as not traced

### Requirement: Nothing in Docker is cleaned up but what the confirmation listed

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.DevPc.UnitTests.Disk.DockerSpaceScreensTests.Nothing_is_cleaned_up_before_the_confirmation, seam:dotnet:Backlog.Modules.DevPc.UnitTests.Disk.DockerSpaceScreensTests.Only_what_was_confirmed_is_cleaned_up, seam:dotnet:Backlog.Modules.DevPc.UnitTests.Disk.DockerSpaceScreensTests.Only_the_containers_of_the_repositories_confirmed_are_removed, seam:dotnet:Backlog.Modules.DevPc.UnitTests.Disk.DockerSpaceScreensTests.A_stopped_container_added_after_the_confirmation_is_not_cleaned_up, seam:dotnet:Backlog.Modules.DevPc.UnitTests.Disk.DockerSpaceScreensTests.A_container_that_ran_again_after_the_confirmation_keeps_its_whole_group, seam:dotnet:Backlog.Modules.DevPc.UnitTests.Disk.DockerSpaceScreensTests.A_container_that_runs_after_the_confirmation_keeps_its_whole_group, seam:dotnet:Backlog.Modules.DevPc.UnitTests.Disk.DockerCliTests.A_clean_up_runs_the_one_prune_of_its_target_and_never_all_or_a_volume]
```

The app SHALL clean up in Docker only what the person ticked and then confirmed on a list, and show what Docker freed.

#### Scenario: Nothing is cleaned up before the confirmation

- **Given** untagged images and the build cache ticked
- **When** the person opens the confirmation and keeps them
- **Then** Docker was not asked to clean up anything

#### Scenario: Only what was confirmed is cleaned up

- **Given** the build cache unticked
- **When** the person confirms the clean-up
- **Then** the card reads Docker freed 8.0 GB from untagged images alone

#### Scenario: Only the containers of the repositories confirmed are removed

- **Given** only Backlog's containers ticked
- **When** the person confirms the clean-up
- **Then** only Backlog's containers are removed

#### Scenario: A stopped container added after the confirmation is not cleaned up

- **Given** a container of Backlog that stopped after the person confirmed
- **When** the clean-up runs
- **Then** Backlog's containers are left with a request to look at the list again

#### Scenario: A container that ran again after the confirmation keeps its whole group

- **Given** a confirmed container of Backlog that ran again
- **When** the clean-up runs
- **Then** Backlog's containers are left with a request to look at the list again

### Requirement: Running containers and named volumes stay

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.DevPc.UnitTests.Disk.DockerCliTests.A_removal_names_the_containers_takes_their_volumes_without_a_name_and_never_forces, seam:dotnet:Backlog.Modules.DevPc.UnitTests.Disk.DockerCliTests.A_container_that_runs_again_stays_and_the_others_go, seam:dotnet:Backlog.Modules.DevPc.UnitTests.Disk.DockerSpaceScreensTests.Only_the_containers_of_the_repositories_confirmed_are_removed]
```

The app SHALL leave every running container and every named volume, and say in the confirmation how many volumes without a name go with their containers.

#### Scenario: A container that runs again stays and the others go

- **Given** a confirmed container that starts during the clean-up
- **When** Docker is asked to remove it
- **Then** the container stays, with Docker's reason on the card

### Requirement: Stopped containers are offered without their sizes

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.DevPc.UnitTests.Disk.DockerCliTests.Sizes_that_take_too_long_leave_the_containers_on_the_list, seam:dotnet:Backlog.Modules.DevPc.UnitTests.Disk.DockerSpaceScreensTests.Without_sizes_the_containers_are_still_offered_and_the_build_cache_is_not]
```

The card SHALL offer the stopped containers of a Docker that answers but does not add up its sizes in time.

#### Scenario: Without sizes the containers are still offered and the build cache is not

- **Given** a Docker that is too slow with its sizes
- **When** the person opens the Disk space screen
- **Then** the containers show per repository, their size not known

### Requirement: A Docker that is missing or silent is said so and offers nothing

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.DevPc.UnitTests.Disk.DockerSpaceScreensTests.A_docker_that_is_missing_or_silent_offers_nothing, seam:dotnet:Backlog.Modules.DevPc.UnitTests.Disk.DockerSpaceScreensTests.A_docker_that_stopped_after_the_read_cleans_up_nothing, seam:dotnet:Backlog.Modules.DevPc.UnitTests.Disk.DockerCliTests.A_docker_that_does_not_answer_is_stopped_at_the_deadline_and_reported, seam:dotnet:Backlog.Modules.DevPc.UnitTests.Disk.DockerCliTests.Without_the_docker_command_docker_is_not_installed]
```

Every call to Docker SHALL end within its deadline, and a Docker that is missing, silent or stopped SHALL be named on the card with nothing offered, the worktrees working as before.

#### Scenario: A docker that is missing or silent offers nothing

- **Given** Docker Desktop that does not answer
- **When** the person opens the Disk space screen
- **Then** the card says why with no clean-up offered

#### Scenario: A docker that stopped after the read cleans up nothing

- **Given** a Docker that stopped after the screen read it
- **When** the person confirms a clean-up
- **Then** every step is reported not done
