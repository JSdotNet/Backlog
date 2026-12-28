# Requirements

```meta
type: requirements
related: [.devbook/domain/dev-pc-management/features.md]
```

> What this context's features guarantee, one chapter per feature. Each
> requirement is one SHALL sentence with the scenarios that prove it.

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

The tool list page SHALL replace the whole catalog with a valid imported one, keeping the prior catalog as a backup, and leave the catalog untouched when the import is invalid.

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

The tool list page SHALL clear every override this machine recorded against an entry when that entry is removed from the catalog.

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
tests: [unit:dotnet:Backlog.Modules.DevPc.UnitTests.DevToolListFieldsTests.Enabled_is_yes_no_or_the_hosts_it_names, integration:dotnet:Backlog.Modules.DevPc.UnitTests.DevToolListFormatTests.A_list_whose_enabled_names_hosts_loads, integration:dotnet:Backlog.Modules.DevPc.UnitTests.DevToolListFormatTests.A_row_on_only_for_a_host_it_is_not_for_offers_nothing_to_install, unit:dotnet:Backlog.Modules.DevPc.UnitTests.DevToolListFieldsTests.A_host_the_row_is_off_for_is_no_reason_to_install, integration:dotnet:Backlog.Modules.DevPc.UnitTests.ToolsPaneListFormatTests.A_host_the_list_leaves_off_reads_off_on_the_rows_chip, seam:dotnet:Backlog.Modules.DevPc.UnitTests.HarnessDevToolServiceTests.A_row_switched_off_and_on_again_is_on_for_the_hosts_its_list_names]
```

Dev PCs SHALL treat a row as on for every host it is for when its `enabled` is yes, for the hosts it names when `enabled` is a list of hosts, and for none when it is no.

#### Scenario: A plugin on for Claude only

- **Given** a plugin for Copilot and Claude whose `enabled` names Claude
- **When** the reader opens the Plugins tab
- **Then** the row's Copilot chip reads off and nothing offers to install it for Copilot

#### Scenario: A row switched off and on again is on for the hosts its list names

- **Given** a plugin for Copilot and Claude whose `enabled` names Claude
- **When** the person switches it off and on again
- **Then** it is on for Claude only

### Requirement: A list newer than the app is refused

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.DevPc.UnitTests.DevToolListFieldsTests.A_newer_format_is_refused_naming_both_numbers, unit:dotnet:Backlog.Modules.DevPc.UnitTests.DevToolListFieldsTests.A_newer_format_written_as_text_or_a_decimal_is_refused_too, integration:dotnet:Backlog.Modules.DevPc.UnitTests.DevToolListFormatTests.A_list_newer_than_this_app_is_refused_naming_both_numbers]
```

Dev PCs SHALL refuse a tool list whose format number is higher than the one the app reads, with a message naming both numbers; a list with no number is format 1.

#### Scenario: A list from a newer app

- **Given** a tool list stamped with a format this app does not know
- **When** the reader checks the tools
- **Then** Dev PCs names the list's format and the app's

### Requirement: No list the app reads or writes holds a secret

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.DevPc.UnitTests.DevToolListFieldsTests.A_secret_anywhere_in_a_list_is_found_by_its_path, unit:dotnet:Backlog.Modules.DevPc.UnitTests.DevToolListFieldsTests.A_reference_to_a_secret_is_not_a_secret, unit:dotnet:Backlog.Modules.DevPc.UnitTests.DevToolListFieldsTests.A_name_that_only_contains_a_credential_word_is_not_a_credential, unit:dotnet:Backlog.Modules.DevPc.UnitTests.DevToolListFieldsTests.A_refusal_names_the_path_and_never_the_value, integration:dotnet:Backlog.Modules.DevPc.UnitTests.DevToolListFormatTests.A_list_holding_a_secret_is_not_read, unit:dotnet:Backlog.Modules.DevPc.UnitTests.DevToolListFieldsTests.A_credential_written_out_in_an_argument_is_found_at_that_argument, unit:dotnet:Backlog.Modules.DevPc.UnitTests.DevToolListFieldsTests.A_reference_to_a_credential_in_an_argument_is_not_a_secret]
```

Dev PCs SHALL refuse to read, import or write a tool list that holds what it recognises as a token or a written-out credential, naming where it sits and never its value; a reference to an environment variable is neither.

#### Scenario: A token in a server's environment

- **Given** a tool list whose MCP server carries a literal API token in its environment
- **When** the reader checks the tools
- **Then** Dev PCs names the server's environment entry and shows no part of the token

#### Scenario: A credential written out in an argument is found at that argument

- **Given** a tool list whose MCP server has a password written out in one of its arguments
- **When** the reader checks the tools
- **Then** Dev PCs refuses the list and names that argument

#### Scenario: A reference to a credential in an argument is not a secret

- **Given** a tool list whose MCP server has an argument that names an environment variable for its password
- **When** the reader checks the tools
- **Then** Dev PCs reads the list

### Requirement: A row's script stays in the list's scripts folder

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.DevPc.UnitTests.DevToolListFormatTests.A_list_whose_script_climbs_out_of_its_folder_is_not_read, unit:dotnet:Backlog.Modules.DevPc.UnitTests.DevToolListFieldsTests.A_script_resolves_only_inside_the_lists_scripts_folder, unit:dotnet:Backlog.Modules.DevPc.UnitTests.DevToolListFieldsTests.A_list_whose_script_leaves_its_folder_is_refused]
```

Dev PCs SHALL read a row's `script` as a path inside the `scripts` folder beside the list, and refuse a list whose script is rooted or leaves that folder.

#### Scenario: A script that climbs out

- **Given** a row whose script is `../escape.ps1`
- **When** the reader checks the tools
- **Then** Dev PCs refuses the list, naming the row and the script

### Requirement: A write stops when the list changed since it was read

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.DevPc.UnitTests.DevToolListFormatTests.A_write_stops_when_the_list_changed_since_it_was_loaded, integration:dotnet:Backlog.Modules.DevPc.UnitTests.DevToolListFormatTests.An_import_stops_when_a_list_appeared_since_none_was_found]
```

Dev PCs SHALL read the tool list again before writing it and stop, with a message, when it changed since it was loaded.

#### Scenario: Edited by hand meanwhile

- **Given** a tool list edited by hand after Dev PCs loaded it
- **When** the reader adds a tool
- **Then** the add stops with a message to check again

### Requirement: herdr reads the account folders this machine names

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.DevPc.UnitTests.DevToolListFormatTests.A_herdr_row_reads_the_account_folders_of_this_pc_and_never_those_of_the_list, unit:dotnet:Backlog.Modules.DevPc.UnitTests.DevToolListFieldsTests.Herdrs_account_folders_round_trip_through_this_pcs_file]
```

Dev PCs SHALL read herdr's account folders from this machine's own settings and never from the tool list.

#### Scenario: A list naming other folders

- **Given** a tool list naming herdr account folders this machine does not name
- **When** the reader checks the tools
- **Then** a herdr row says this PC has no account folders set

## Setup run

```meta
type: requirements
related: [.devbook/domain/dev-pc-management/features.md#setup-run, .devbook/domain/dev-pc-management/features.md#ai-tools-steps]
```

> The requirements of a setup run: the order of its steps, the administrator steps, the restart, the
> AI tools it installs, and what a failed step does to the others.

### Requirement: The Review says what the app does and what the person does

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.DevPc.UnitTests.Setup.SetupRunTests.The_check_groups_the_rows_into_installs_administrator_and_by_hand, seam:dotnet:Backlog.Modules.DevPc.UnitTests.DevPcsSetupScreenTests.The_review_groups_the_steps_and_counts_what_the_app_can_do, seam:dotnet:Backlog.Modules.DevPc.UnitTests.Setup.SetupRunTests.An_installed_program_whose_check_fails_is_a_step_that_runs_its_script, integration:dotnet:Backlog.Modules.DevPc.UnitTests.RepositoryToolListTests.An_installed_herdr_whose_check_does_not_pass_is_a_step_that_installs_it_again, integration:dotnet:Backlog.Modules.DevPc.UnitTests.RepositoryToolListTests.An_installed_herdr_whose_check_passes_is_done_already, seam:dotnet:Backlog.Modules.DevPc.UnitTests.Setup.SetupRunTests.A_row_in_place_whose_check_fails_is_a_step_that_runs_its_script, integration:dotnet:Backlog.Modules.DevPc.UnitTests.RepositoryToolListTests.A_nuget_cache_on_the_dev_drive_beside_an_npm_cache_elsewhere_is_a_step_that_moves_the_caches, seam:dotnet:Backlog.Modules.DevPc.UnitTests.Setup.SetupRunTests.A_row_confirmed_by_hand_is_done_without_its_check]
```

The Review SHALL show the steps the app installs by itself, those that need an administrator and those the person does by hand, and leave out what counts as done or is off on this PC.

#### Scenario: The check groups the rows into installs administrator and by hand

- **Given** a list with programs that are missing, installed or off here
- **When** the person checks the PC
- **Then** each missing one that is on stands in its own group

#### Scenario: The review groups the steps and counts what the app can do

- **Given** three steps the app can do and one by hand
- **When** the Review opens
- **Then** it says Dev PCs can do 3 of the 4 steps

#### Scenario: An installed program whose check fails is a step that runs its script

- **Given** an installed program without a version to compare, whose check finds something left to do
- **When** the person checks the PC
- **Then** it is a step that runs its script

#### Scenario: An installed herdr whose check does not pass is a step that installs it again

- **Given** an installed herdr that makes its worktrees in another folder
- **When** the person checks the PC
- **Then** the Review offers the step that runs herdr's install script

#### Scenario: An installed herdr whose check passes is done already

- **Given** an installed herdr that is set up as the list has it
- **When** the person checks the PC
- **Then** the Review offers no step for it and counts it as done

#### Scenario: A row in place whose check fails is a step that runs its script

- **Given** a step already in place in its newest version, whose check finds something left to do
- **When** the person checks the PC and starts the run
- **Then** the Review offers the step and the run runs its script

#### Scenario: A nuget cache on the dev drive beside an npm cache elsewhere is a step that moves the caches

- **Given** NuGet's cache on the Dev Drive and npm's cache elsewhere
- **When** the person checks the PC
- **Then** the Review offers the step that moves the package caches

#### Scenario: A row confirmed by hand is done without its check

- **Given** a step the person confirmed by hand
- **When** the person checks the PC
- **Then** it counts as done without its check running

### Requirement: Nothing starts without winget

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.DevPc.UnitTests.DevPcsSetupScreenTests.Without_winget_the_review_links_to_it_and_starts_nothing]
```

While winget does not answer, the Review SHALL link to its download and keep the run from starting.

#### Scenario: Without winget the review links to it and starts nothing

- **Given** a PC without winget
- **When** the Review opens
- **Then** it links to the winget download with Start setup switched off

### Requirement: A step runs only after every step it needs

```meta
type: requirement
related: [.devbook/architecture/adr/0103-dev-pcs-is-a-second-app-in-this-repository.md]
tests: [unit:dotnet:Backlog.Modules.DevPc.UnitTests.Setup.SetupRunTests.Steps_run_in_the_order_their_needs_give_and_the_lists_order_otherwise, seam:dotnet:Backlog.Modules.DevPc.UnitTests.Setup.SetupRunTests.The_run_takes_each_step_only_once_every_step_it_needs_is_done, unit:dotnet:Backlog.Modules.DevPc.UnitTests.Setup.SetupRunTests.Steps_whose_needs_go_round_in_a_circle_are_held_back_last, seam:dotnet:Backlog.Modules.DevPc.UnitTests.Setup.SetupRunTests.A_step_in_place_is_checked_only_after_the_step_it_needs_ran]
```

A setup run SHALL run a step's install or script only once every step it needs in that run is done, and otherwise follow the order of the list.

#### Scenario: Steps run in the order their needs give and the lists order otherwise

- **Given** a list that names Docker before the WSL it needs
- **When** the person checks the PC
- **Then** WSL comes before Docker with the other steps in the order of the list

#### Scenario: The run takes each step only once every step it needs is done

- **Given** a program whose need stands later in the list
- **When** the run goes on
- **Then** the need is done before the program starts

#### Scenario: Steps whose needs go round in a circle are held back last

- **Given** two steps that need each other
- **When** the person checks the PC
- **Then** both stand last as held back

#### Scenario: A step in place is checked only after the step it needs ran

- **Given** a step in place that needs one still to run
- **When** the run goes on
- **Then** that one runs before the check and the script of the step in place

### Requirement: A step by hand holds back what needs it until it is ticked

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.DevPc.UnitTests.Setup.SetupRunTests.A_step_waiting_for_a_step_by_hand_runs_once_the_person_ticks_it]
```

A step with something left to do that needs one the person does by hand SHALL say what it waits for and run once the person ticks that step.

#### Scenario: A step waiting for a step by hand runs once the person ticks it

- **Given** a step held back by the Dev Drive the person creates
- **When** the person ticks the Dev Drive
- **Then** the step runs with every step that waited for it

### Requirement: An administrator step runs in an elevated process of its own

```meta
type: requirement
related: [.devbook/architecture/adr/0103-dev-pcs-is-a-second-app-in-this-repository.md]
tests: [unit:dotnet:Backlog.Modules.DevPc.UnitTests.Setup.WindowsSetupStepTests.An_administrator_step_starts_powershell_through_the_shell_with_runas, integration:dotnet:Backlog.Modules.DevPc.UnitTests.Setup.WindowsSetupStepTests.An_administrator_step_writes_its_output_to_a_file_the_app_reads_back, seam:dotnet:Backlog.Modules.DevPc.UnitTests.Setup.WindowsSetupStepTests.Saying_no_to_windows_fails_the_step_without_a_result]
```

Each administrator step SHALL run in an elevated process of its own that Windows asks the person about, with its output and result read back by the app.

#### Scenario: An administrator step starts powershell through the shell with runas

- **Given** a step that needs an administrator
- **When** the step starts
- **Then** Windows is asked to run that one process as administrator

#### Scenario: An administrator step writes its output to a file the app reads back

- **Given** an administrator step that ends with restart needed
- **When** its process ends
- **Then** the app shows its output with that result

#### Scenario: Saying no to windows fails the step without a result

- **Given** an administrator step
- **When** the person says no to Windows
- **Then** the step fails and says that Windows was not given permission

### Requirement: A run stops for a restart with its place saved

```meta
type: requirement
related: [.devbook/architecture/adr/0103-dev-pcs-is-a-second-app-in-this-repository.md]
tests: [integration:dotnet:Backlog.Modules.DevPc.UnitTests.Setup.SetupRunTests.A_step_that_asks_for_a_restart_stops_the_run_with_its_place_saved, seam:dotnet:Backlog.Modules.DevPc.UnitTests.Setup.SetupRunTests.A_step_the_list_says_restarts_the_pc_asks_for_it_whatever_its_exit_code, seam:dotnet:Backlog.Modules.DevPc.UnitTests.Setup.SetupRunTests.The_start_after_sign_in_is_arranged_before_a_step_that_may_restart_the_pc_itself]
```

When a step needs a restart, the run SHALL stop there with its place saved and ask the person for the restart.

#### Scenario: A step that asks for a restart stops the run with its place saved

- **Given** a step that ends with restart needed
- **When** the run reaches it
- **Then** no later step starts and the saved run waits for the restart

#### Scenario: A step the list says restarts the pc asks for it whatever its exit code

- **Given** a row marked as needing a restart
- **When** its step ends without asking for one
- **Then** the run asks for the restart

#### Scenario: The start after sign in is arranged before a step that may restart the pc itself

- **Given** a row marked as needing a restart
- **When** its step starts
- **Then** Dev PCs is already set to open after sign-in

### Requirement: A run continues after the restart

```meta
type: requirement
related: [.devbook/architecture/adr/0103-dev-pcs-is-a-second-app-in-this-repository.md]
tests: [integration:dotnet:Backlog.Modules.DevPc.UnitTests.Setup.SetupRunTests.A_saved_run_continues_after_the_restart_where_it_stopped, integration:dotnet:Backlog.Modules.DevPc.UnitTests.Setup.SetupRunTests.A_saved_run_opened_before_the_restart_keeps_waiting_for_it, unit:dotnet:Backlog.Modules.DevPc.UnitTests.Setup.SetupRunTests.A_step_that_restarted_the_pc_itself_runs_again_without_asking_for_a_second_restart, integration:dotnet:Backlog.Modules.DevPc.UnitTests.Setup.SetupRunTests.A_step_that_could_not_finish_before_the_restart_runs_again_after_it]
```

When Dev PCs opens after the restart, it SHALL continue the saved run with the first step that nothing holds back; a failed step waits until the person tries it again.

#### Scenario: A saved run continues after the restart where it stopped

- **Given** a run that stopped for a restart with two steps to go
- **When** the person restarts the PC and signs in
- **Then** the run does those two steps without repeating the first

#### Scenario: A saved run opened before the restart keeps waiting for it

- **Given** a run that waits for a restart
- **When** the person opens Dev PCs again without restarting
- **Then** the run still waits for the restart

#### Scenario: A step that restarted the pc itself runs again without asking for a second restart

- **Given** a step that restarted the PC before it ended
- **When** the run continues after sign-in
- **Then** the step runs again without asking for another restart

#### Scenario: A step that could not finish before the restart runs again after it

- **Given** a program that cannot be installed before a restart
- **When** the run continues after the restart
- **Then** its step runs again before the steps that need it

### Requirement: A run without a list fails no step

```meta
type: requirement
related: [.devbook/architecture/adr/0103-dev-pcs-is-a-second-app-in-this-repository.md]
tests: [integration:dotnet:Backlog.Modules.DevPc.UnitTests.Setup.SetupRunListTests.Without_a_list_no_step_fails_and_the_run_continues_once_the_list_can_be_read, integration:dotnet:Backlog.Modules.DevPc.UnitTests.Setup.SetupRunListTests.The_kept_copy_of_the_list_is_enough_to_continue, integration:dotnet:Backlog.Modules.DevPc.UnitTests.DevPcsSetupScreenTests.A_run_without_a_list_says_why_and_continues_once_there_is_one]
```

When the tool list cannot be opened, the run SHALL start no step, leave those still to do waiting, say why, and go on once the person continues with a list that opens.

#### Scenario: Without a list no step fails and the run continues once the list can be read

- **Given** a saved run whose list cannot be read
- **When** the person continues it
- **Then** its steps keep waiting until the list can be read

#### Scenario: The kept copy of the list is enough to continue

- **Given** a saved run whose list is gone, with a copy kept on this PC
- **When** the person continues it
- **Then** its steps run from that copy

#### Scenario: A run without a list says why and continues once there is one

- **Given** a run that waits for its list
- **When** the person opens Set up this PC
- **Then** it says why the list did not open and offers Continue

### Requirement: Restarting later holds back only what needs the restart

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.DevPc.UnitTests.Setup.SetupRunTests.Restarting_later_runs_the_steps_that_do_not_need_the_restart]
```

When the person chooses to restart later, the run SHALL go on with every step that does not need the restart.

#### Scenario: Restarting later runs the steps that do not need the restart

- **Given** a restart that WSL needs and Git does not
- **When** the person chooses to restart later
- **Then** Git is installed while WSL waits

### Requirement: Stopping a run lets the running step end

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.DevPc.UnitTests.Setup.SetupRunTests.Asking_to_stop_ends_the_run_after_the_step_that_is_running]
```

When the person stops a run, Dev PCs SHALL let the running step end and start no other.

#### Scenario: Asking to stop ends the run after the step that is running

- **Given** a run with Git running and Node.js waiting
- **When** the person asks to stop
- **Then** Git ends done with Node.js still waiting

### Requirement: A run ends on what is done, failed and left by hand

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.DevPc.UnitTests.DevPcsSetupScreenTests.A_run_with_a_failure_ends_on_what_is_done_what_failed_and_the_checklist, seam:dotnet:Backlog.Modules.DevPc.UnitTests.DevPcsSetupScreenTests.The_done_screen_names_a_step_that_ended_without_an_answer_from_its_check_as_not_checked, integration:dotnet:Backlog.Modules.DevPc.UnitTests.DevPcsSetupScreenTests.The_done_screen_names_a_step_the_review_could_not_check_as_not_checked]
```

A finished run SHALL show what is done and, apart from it, what could not be checked, each failed step with a way to try it again and what it held back, and the steps left for the person.

#### Scenario: A run with a failure ends on what is done what failed and the checklist

- **Given** a run where the Windows features for WSL 2 fail
- **When** the run ends
- **Then** it shows Git done, the features to try again, WSL held back and the Dev Drive to do

#### Scenario: The done screen names a step that ended without an answer from its check as not checked

- **Given** a run where Git was installed and Docker Desktop's check gave no answer
- **When** the run ends
- **Then** it shows Git as done and Docker Desktop as not checked

#### Scenario: The done screen names a step the review could not check as not checked

- **Given** Docker Desktop in place, whose check could not run on the Review
- **When** the run ends
- **Then** it shows Docker Desktop as not checked and not under Done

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
tests: [seam:dotnet:Backlog.Modules.DevPc.UnitTests.Setup.SetupAiToolsTests.On_a_new_pc_every_tool_that_is_on_is_a_step_after_its_program, unit:dotnet:Backlog.Modules.DevPc.UnitTests.Setup.SetupRunTests.A_row_the_app_installs_is_a_step_after_the_program_that_is_still_to_come]
```

While a program that a tool needs is still to be installed, the Review SHALL offer every such tool that is on, after that program, whatever the check read for it.

#### Scenario: On a new pc every tool that is on is a step after its program

- **Given** a PC without Claude Code, Git and Node.js, where no tool can be looked up
- **When** the person checks the PC
- **Then** the Review holds every tool that is on, each step after the programs it needs

#### Scenario: A row the app installs is a step after the program that is still to come

- **Given** a VS Code extension to install on a PC without VS Code
- **When** the person checks the PC
- **Then** the extension is a step after the one that installs VS Code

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
related: [.devbook/architecture/adr/0103-dev-pcs-is-a-second-app-in-this-repository.md]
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

## Script steps

```meta
type: requirements
related: [.devbook/domain/dev-pc-management/features.md#script-steps]
```

> The requirements of a step that runs a script from the list. Which scripts a list may name is
> [the tool list's own rule](#requirement-a-rows-script-stays-in-the-lists-scripts-folder).

### Requirement: A script is read before its first run and after a change

```meta
type: requirement
related: [.devbook/architecture/adr/0103-dev-pcs-is-a-second-app-in-this-repository.md]
tests: [seam:dotnet:Backlog.Modules.DevPc.UnitTests.Setup.SetupRunTests.The_review_shows_a_script_before_its_first_run_and_again_after_it_changed, integration:dotnet:Backlog.Modules.DevPc.UnitTests.DevPcsSetupScreenTests.The_review_shows_the_scripts_to_read_and_starts_only_once_they_are_read, seam:dotnet:Backlog.Modules.DevPc.UnitTests.Setup.SetupRunTests.A_check_that_runs_a_script_not_read_yet_does_not_run_and_shows_the_script, seam:dotnet:Backlog.Modules.DevPc.UnitTests.Setup.SetupRunTests.An_installed_program_whose_check_script_is_not_read_yet_is_a_step_that_shows_the_script, seam:dotnet:Backlog.Modules.DevPc.UnitTests.Setup.SetupRunTests.A_row_in_place_whose_check_script_is_not_read_yet_is_a_step_that_shows_the_script, unit:dotnet:Backlog.Modules.DevPc.UnitTests.Setup.SetupRunTests.A_script_only_a_left_out_step_runs_is_not_shown_to_read]
```

The Review SHALL show each script the run would use that is new or changed since the person read it, and start no run that uses it until the person says it is read.

#### Scenario: The review shows a script before its first run and again after it changed

- **Given** a script the person read and ran once
- **When** its content changes
- **Then** the next Review shows it again as changed

#### Scenario: The review shows the scripts to read and starts only once they are read

- **Given** a step whose script the person has not read
- **When** the Review opens
- **Then** Start setup stays off until the person ticks that the scripts are read

#### Scenario: A check that runs a script not read yet does not run and shows the script

- **Given** a check that runs an unread script
- **When** the person checks the PC
- **Then** the check does not run and the Review shows its script

#### Scenario: An installed program whose check script is not read yet is a step that shows the script

- **Given** an installed program whose check runs an unread script
- **When** the person checks the PC
- **Then** the program is a step and the Review shows the script to read

#### Scenario: A row in place whose check script is not read yet is a step that shows the script

- **Given** a step already in place in its newest version, whose check runs an unread script
- **When** the person checks the PC
- **Then** it is a step of the run and the Review shows the script to read

#### Scenario: A script only a left out step runs is not shown to read

- **Given** an unread script that one step runs
- **When** the person leaves that step out
- **Then** the person is not asked to read the script

### Requirement: A script changed since it was read does not run

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.DevPc.UnitTests.Setup.SetupRunTests.A_script_changed_since_it_was_read_fails_its_step_without_running]
```

A step SHALL fail without running when its script changed after the person read it, unless it already counts as done.

#### Scenario: A script changed since it was read fails its step without running

- **Given** a run started on a script the person read
- **When** the script changes before its step starts
- **Then** the step fails and says that its script changed

### Requirement: A step already done does not run

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.DevPc.UnitTests.Setup.SetupRunTests.A_row_whose_check_answers_done_is_done_already_and_does_not_run, seam:dotnet:Backlog.Modules.DevPc.UnitTests.Setup.SetupRunTests.A_step_its_check_finds_done_before_it_runs_ends_done_without_running_or_a_restart, seam:dotnet:Backlog.Modules.DevPc.UnitTests.Setup.ScriptStepTests.A_check_is_done_when_it_exits_0_and_prints_what_it_expects, seam:dotnet:Backlog.Modules.DevPc.UnitTests.Setup.SetupRunTests.A_row_in_place_whose_check_passes_is_done_already]
```

A step SHALL count as done without running when its check says so, both in the Review and in the run before the step starts.

#### Scenario: A row whose check answers done is done already and does not run

- **Given** a script step whose check answers done
- **When** the person checks the PC
- **Then** the Review counts it as already done

#### Scenario: A step its check finds done before it runs ends done without running or a restart

- **Given** a step that somebody did after the Review
- **When** the run reaches it
- **Then** it ends done without running or asking for a restart

#### Scenario: A check is done when it exits 0 and prints what it expects

- **Given** a check that ends well but does not print the text its row expects
- **When** the check runs
- **Then** the step is not done

#### Scenario: A row in place whose check passes is done already

- **Given** a step already in place in its newest version, whose check answers done
- **When** the person checks the PC
- **Then** the Review counts it as already done

### Requirement: A step in place that no check answered for does not run

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.DevPc.UnitTests.Setup.SetupRunTests.A_row_in_place_whose_check_did_not_run_stays_done_and_is_named_as_not_checked, integration:dotnet:Backlog.Modules.DevPc.UnitTests.DevPcsSetupScreenTests.The_review_names_the_steps_in_place_whose_check_could_not_run, integration:dotnet:Backlog.Modules.DevPc.UnitTests.DevPcsSetupScreenTests.A_step_in_place_that_was_not_checked_yet_says_its_check_runs_first, seam:dotnet:Backlog.Modules.DevPc.UnitTests.Setup.SetupRunTests.A_step_in_place_whose_check_does_not_run_ends_done_without_running, seam:dotnet:Backlog.Modules.DevPc.UnitTests.Setup.SetupRunTests.A_failed_step_in_place_tried_again_is_not_called_done_by_a_check_that_does_not_run, integration:dotnet:Backlog.Modules.DevPc.UnitTests.Setup.SetupRunTests.A_step_in_place_the_app_closed_on_is_not_called_done_by_a_check_that_does_not_run, integration:dotnet:Backlog.Modules.DevPc.UnitTests.DevPcsSetupScreenTests.The_restart_of_a_step_whose_check_runs_first_is_only_possible]
```

Dev PCs SHALL run nothing for a script step it finds in place, with no update known, and say that it was not checked, as long as the step's check has given no answer.

#### Scenario: A row in place whose check did not run stays done and is named as not checked

- **Given** a step already in place in its newest version, whose check does not end or misses its script
- **When** the person checks the PC
- **Then** the step counts as done and the Review names it as not checked

#### Scenario: The review names the steps in place whose check could not run

- **Given** Docker Desktop in its newest version, whose check misses its script
- **When** the Review opens
- **Then** it says that Docker Desktop is not checked

#### Scenario: A step in place that was not checked yet says its check runs first

- **Given** a step already in place whose check runs an unread script
- **When** the Review opens
- **Then** the step says that its check runs before its script

#### Scenario: A step in place whose check does not run ends done without running

- **Given** a step already in place that no check has answered for
- **When** the run reaches it and its check gives no answer
- **Then** the step ends done without running and says that it was not checked

#### Scenario: A failed step in place tried again is not called done by a check that does not run

- **Given** a step in place whose check found something left to do and whose script failed
- **When** the person tries it again and the check gives no answer
- **Then** the script runs again

#### Scenario: A step in place the app closed on is not called done by a check that does not run

- **Given** a run saved while the script of a step in place was running
- **When** the run continues and the check gives no answer
- **Then** the script runs again

#### Scenario: The restart of a step whose check runs first is only possible

- **Given** a step in place that may restart the PC and is not checked yet
- **When** the Review opens
- **Then** the step says that it restarts the PC only if its script runs

### Requirement: A step in place is checked while what it needs is not done

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.DevPc.UnitTests.Setup.SetupRunTests.A_step_in_place_that_waits_for_the_person_is_still_checked_and_holds_nothing_back, seam:dotnet:Backlog.Modules.DevPc.UnitTests.Setup.SetupRunTests.A_step_in_place_left_to_do_waits_for_the_person_before_its_script_runs, seam:dotnet:Backlog.Modules.DevPc.UnitTests.Setup.SetupRunTests.A_step_in_place_whose_need_failed_ends_as_its_check_answers_without_running, seam:dotnet:Backlog.Modules.DevPc.UnitTests.Setup.SetupRunTests.A_step_in_place_that_needs_a_restart_put_off_waits_for_it_without_its_check]
```

When a step in place, not checked yet, needs a step that failed or one left for the person, the run SHALL still check it once it waits for no restart, and keep its script waiting for its needs.

#### Scenario: A step in place that waits for the person is still checked and holds nothing back

- **Given** a step in place that needs one the person has not ticked
- **When** its check answers done
- **Then** it ends done and the step that needs it runs

#### Scenario: A step in place left to do waits for the person before its script runs

- **Given** a step in place that needs one the person has not ticked
- **When** its check finds something left to do
- **Then** its script runs only once the person ticks that step

#### Scenario: A step in place whose need failed ends as its check answers without running

- **Given** a step in place that needs a step that failed
- **When** its check answers
- **Then** it ends done or held back by that answer without running its script

#### Scenario: A step in place that needs a restart put off waits for it without its check

- **Given** a step in place that needs a restart
- **When** the person chooses to restart later
- **Then** it waits for the restart without being checked

### Requirement: herdr's step is done only with its worktrees on the Dev Drive

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.DevPc.UnitTests.Setup.HerdrScriptTests.The_check_fails_while_herdrs_settings_file_is_missing, integration:dotnet:Backlog.Modules.DevPc.UnitTests.Setup.HerdrScriptTests.The_check_fails_while_herdr_makes_its_worktrees_in_another_folder, integration:dotnet:Backlog.Modules.DevPc.UnitTests.Setup.HerdrScriptTests.The_check_passes_once_herdr_makes_its_worktrees_on_the_dev_drive, integration:dotnet:Backlog.Modules.DevPc.UnitTests.Setup.HerdrScriptTests.The_check_fails_on_a_herdr_settings_file_it_cannot_read]
```

The check of the step that installs herdr SHALL fail while herdr's settings are missing, cannot be read, or name another worktrees folder than herdr's on the Dev Drive.

#### Scenario: The check fails while herdrs settings file is missing

- **Given** an installed herdr that never opened
- **When** the check runs
- **Then** the check fails with the advice to open herdr once

#### Scenario: The check fails while herdr makes its worktrees in another folder

- **Given** herdr settings that name another worktrees folder
- **When** the check runs
- **Then** the step is not done

#### Scenario: The check fails on a herdr settings file it cannot read

- **Given** a herdr settings file that is not valid JSON
- **When** the check runs
- **Then** the check fails and names the file without its content

#### Scenario: The check passes once herdr makes its worktrees on the dev drive

- **Given** herdr settings that name herdr's worktrees folder on the Dev Drive
- **When** the check runs
- **Then** the step is done

### Requirement: A step without a check is left to the person

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.DevPc.UnitTests.DevPcsSetupScreenTests.A_script_step_without_a_check_waits_for_the_person_to_tick_it]
```

The Review SHALL leave a script step without a check unticked and say that Dev PCs cannot tell whether it is done.

#### Scenario: A script step without a check waits for the person to tick it

- **Given** a script step whose row has no check
- **When** the Review opens
- **Then** the step is not ticked and says why

### Requirement: A step ends done, failed or restart needed

```meta
type: requirement
related: [.devbook/architecture/adr/0103-dev-pcs-is-a-second-app-in-this-repository.md]
tests: [integration:dotnet:Backlog.Modules.DevPc.UnitTests.Setup.WindowsSetupStepTests.An_administrator_step_writes_its_output_to_a_file_the_app_reads_back, unit:dotnet:Backlog.Modules.DevPc.UnitTests.Setup.WindowsSetupStepTests.An_exit_code_reads_as_its_result, unit:dotnet:Backlog.Modules.DevPc.UnitTests.Setup.WindowsSetupStepTests.A_step_that_ended_without_its_result_file_failed, integration:dotnet:Backlog.Modules.DevPc.UnitTests.Setup.SetupRunTests.A_step_that_asks_for_a_restart_again_after_the_one_it_asked_for_ends_failed_with_its_output]
```

A step that runs SHALL end as done, failed or restart needed, read from its exit code and its row's restart mark, and as failed when it left no result or still cannot install after the restart it asked for.

#### Scenario: An administrator step writes its output to a file the app reads back

- **Given** an administrator step whose script ends with exit code 3010
- **When** its process ends
- **Then** the step reads restart needed

#### Scenario: An exit code reads as its result

- **Given** a script that ends with exit code 1
- **When** its step ends
- **Then** the step reads failed

#### Scenario: A step that ended without its result file failed

- **Given** an administrator step whose process left no result
- **When** its step ends
- **Then** the step reads failed

#### Scenario: A step that asks for a restart again after the one it asked for ends failed with its output

- **Given** a step that runs again after the restart it asked for
- **When** it still cannot install and asks for that restart again
- **Then** it ends failed with its output

### Requirement: Plugin rows are read-only while a script manages them

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.DevPc.UnitTests.Setup.ScriptStepTests.Plugin_rows_are_read_only_while_the_list_runs_the_ai_tools_script_as_a_step, integration:dotnet:Backlog.Modules.DevPc.UnitTests.Setup.ScriptStepTests.Plugin_rows_are_the_apps_again_once_the_ai_tools_step_is_switched_off]
```

While the AI tools script is a step that is on, Dev PCs SHALL offer no install or update of a plugin row and refuse to switch or remove it, with the reason.

#### Scenario: Plugin rows are read only while the list runs the ai tools script as a step

- **Given** a list with the AI tools script on
- **When** the person switches a plugin off
- **Then** the switch is refused with the reason

#### Scenario: Plugin rows are the apps again once the ai tools step is switched off

- **Given** a list with the AI tools script off
- **When** the person opens the list
- **Then** no plugin row is held by the script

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
tests: [integration:dotnet:Backlog.Modules.DevPc.UnitTests.Setup.AiToolScriptTests.Each_herdr_account_gets_the_plugins_on_for_herdr_and_loses_those_that_are_off, integration:dotnet:Backlog.Modules.DevPc.UnitTests.Setup.AiToolScriptTests.The_check_notices_a_plugin_its_source_has_a_newer_version_of, integration:dotnet:Backlog.Modules.DevPc.UnitTests.Setup.AiToolScriptTests.The_check_only_notes_a_version_it_cannot_read]
```

The herdr step SHALL, in each account folder this machine names, install, update and switch on the plugins on for herdr, uninstall those that are off, and leave a plugin the list does not name.

#### Scenario: Each herdr account gets the plugins on for herdr and loses those that are off

- **Given** two herdr accounts, one with a plugin that is off for herdr and one of the person's own
- **When** the step runs
- **Then** both accounts hold the plugins on for herdr, the one that is off is gone and the person's own stays

#### Scenario: The check notices a plugin its source has a newer version of

- **Given** an account with an older version of a plugin than its source publishes
- **When** the person checks the PC
- **Then** the step is not done

#### Scenario: The check only notes a version it cannot read

- **Given** a plugin whose published version cannot be read
- **When** the person checks the PC
- **Then** the check says so and does not fail for it

### Requirement: herdr's accounts hold the MCP servers that are on for herdr

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.DevPc.UnitTests.Setup.AiToolScriptTests.Each_herdr_account_gets_the_servers_on_for_herdr, integration:dotnet:Backlog.Modules.DevPc.UnitTests.Setup.AiToolScriptTests.A_server_registered_otherwise_than_the_list_has_it_is_registered_again, integration:dotnet:Backlog.Modules.DevPc.UnitTests.Setup.AiToolScriptTests.A_server_that_holds_more_than_the_list_knows_is_named_and_left_alone, integration:dotnet:Backlog.Modules.DevPc.UnitTests.Setup.AiToolScriptTests.A_registered_server_that_is_off_for_herdr_is_noted_and_left_alone, integration:dotnet:Backlog.Modules.DevPc.UnitTests.Setup.AiToolScriptTests.A_server_a_command_file_would_read_wrong_is_skipped_with_a_note]
```

The herdr step SHALL register in each existing account folder every MCP server on for herdr whose row needs no header or value filled in and this PC's Claude CLI can take, leaving those off or with own settings.

#### Scenario: Each herdr account gets the servers on for herdr

- **Given** two herdr accounts without the MCP servers that are on for herdr
- **When** the check finds them missing and the step runs
- **Then** both accounts have those servers

#### Scenario: A server registered otherwise than the list has it is registered again

- **Given** an account whose server has another command, arguments or URL than the list
- **When** the step runs
- **Then** the server is registered as the list has it

#### Scenario: A server that holds more than the list knows is named and left alone

- **Given** a server that differs from the list and also holds an `env` of the person's own
- **When** the step runs
- **Then** the output names it as left alone, without the values

#### Scenario: A registered server that is off for herdr is noted and left alone

- **Given** an account with a server that is off for herdr
- **When** the PC is checked
- **Then** the check says it stays registered and does not fail for it

#### Scenario: A server a command file would read wrong is skipped with a note

- **Given** a server with a character in its URL that the Claude CLI found here cannot take
- **When** the step runs
- **Then** the output says it was skipped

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

## Setup guide in the app

```meta
type: requirements
related: [.devbook/domain/dev-pc-management/features.md#setup-guide-in-the-app]
```

> The requirements of showing the setup guide beside the steps and on a page of its own.

### Requirement: A step by hand shows how to do it

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.DevPc.UnitTests.DevPcsSetupScreenTests.How_to_do_this_shows_the_guides_part_for_a_step_by_hand]
```

A step the person does by hand SHALL show the part of the setup guide its row names.

#### Scenario: How to do this shows the guides part for a step by hand

- **Given** a guide with a part on the Dev Drive
- **When** the Review shows the Dev Drive step
- **Then** the step shows that part of the guide

### Requirement: A heading the guide lost opens the whole guide

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.DevPc.UnitTests.DevPcsSetupScreenTests.A_step_by_hand_whose_heading_is_gone_links_to_the_whole_guide, seam:dotnet:Backlog.Modules.DevPc.UnitTests.DevPcsGuideScreenTests.A_heading_that_is_gone_opens_the_whole_guide_and_says_so]
```

When the guide has no part under the heading a step names, Dev PCs SHALL say so and offer the whole guide.

#### Scenario: A step by hand whose heading is gone links to the whole guide

- **Given** a step that names a heading the guide no longer has
- **When** the person opens the guide from the step
- **Then** the whole guide opens

#### Scenario: A heading that is gone opens the whole guide and says so

- **Given** a heading the guide no longer has
- **When** the Guide page opens at it
- **Then** the page names the heading with every part listed

### Requirement: A failed step shows what to try

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.DevPc.UnitTests.DevPcsSetupScreenTests.A_failed_step_shows_the_guides_troubleshooting_and_keeps_the_output_behind_a_button, seam:dotnet:Backlog.Modules.DevPc.UnitTests.DevPcsSetupScreenTests.A_failed_step_the_guide_has_no_troubleshooting_for_shows_only_the_output, unit:dotnet:Backlog.Modules.DevPc.UnitTests.Setup.SetupGuideTests.A_link_outside_when_it_fails_see_is_not_troubleshooting]
```

A failed step SHALL show the problems its part of the guide names for when it fails, with the output one press away, or the output itself when the guide has none.

#### Scenario: A failed step shows the guides troubleshooting and keeps the output behind a button

- **Given** a step whose part links to a known problem
- **When** the step fails
- **Then** it shows what to try with a button for the output

#### Scenario: A failed step the guide has no troubleshooting for shows only the output

- **Given** a step whose part links to no problem
- **When** the step fails
- **Then** it shows its output

#### Scenario: A link outside when it fails see is not troubleshooting

- **Given** a step whose part only links to another part in passing
- **When** the step fails
- **Then** that other part is not shown as what to try

### Requirement: The Guide page says who does what

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.DevPc.UnitTests.DevPcsGuideScreenTests.The_guide_page_splits_the_guide_into_what_you_do_and_what_the_app_does, seam:dotnet:Backlog.Modules.DevPc.UnitTests.DevPcsGuideScreenTests.The_guide_page_opens_at_the_heading_it_is_given, unit:dotnet:Backlog.Modules.DevPc.UnitTests.Setup.SetupGuideTests.A_part_is_the_apps_whatever_this_pc_can_install_now]
```

The Guide page SHALL show the whole guide, split into what the person does, what the app does, the problems and the rest.

#### Scenario: The guide page splits the guide into what you do and what the app does

- **Given** a guide with a part by hand and a part the app installs
- **When** the person opens the Guide page
- **Then** each part stands under who does it

#### Scenario: The guide page opens at the heading it is given

- **Given** a step that names the part on Git
- **When** the person opens the guide from it
- **Then** the page opens at Git

#### Scenario: A part is the apps whatever this pc can install now

- **Given** a guide part on a VS Code extension and a PC without VS Code
- **When** the person opens the Guide page
- **Then** the part stands under what the app does

### Requirement: The guide holds every part the list names

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.DevPc.UnitTests.Setup.SetupGuideTests.Every_guide_heading_the_tool_list_names_is_in_the_guide, integration:dotnet:Backlog.Modules.DevPc.UnitTests.Setup.SetupGuideTests.Every_link_inside_the_guide_reaches_one_of_its_headings]
```

The setup guide in this repository SHALL have a part for every heading its tool list names and for every link inside the guide.

#### Scenario: Every guide heading the tool list names is in the guide

- **Given** the tool list and the guide of this repository
- **When** a row names a heading
- **Then** the guide has a part under it

#### Scenario: Every link inside the guide reaches one of its headings

- **Given** the guide of this repository
- **When** a part links to another
- **Then** the guide has that part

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

The tool list page SHALL offer nothing that checks, installs or updates this PC, and show neither a run nor the stale cache.

#### Scenario: The list alone offers no check update or overview

- **Given** a list with a plugin behind
- **When** the tool list page opens
- **Then** it shows no check, Update all, overview or run transcript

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

The tool list page and the Overview SHALL file a row the list marks as a setting under PC settings and not under the applications.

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
tests: [seam:dotnet:Backlog.Modules.DevPc.UnitTests.DevPcsToolListTests.The_list_alone_opens_on_the_first_kind_with_every_group_open_and_counts_the_list, seam:dotnet:Backlog.Modules.DevPc.UnitTests.ToolsPaneTabsTests.A_remembered_value_this_build_does_not_know_opens_on_the_defaults]
```

The tool list page SHALL open on the remembered kind, else the first, with every group open, say how many of the tab's kind the list holds, and how many are on for this PC and switched off here.

#### Scenario: The list alone opens on the first kind with every group open and counts the list

- **Given** three plugins, one switched off here
- **When** the tool list page opens
- **Then** it shows Plugins, all three rows, "Three plugins in the list" and "2 on for this PC · 1 switched off here"

#### Scenario: A remembered value this build does not know opens on the defaults

- **Given** a PC that remembers a tab and a host filter this version does not have
- **When** the tool list page opens
- **Then** it shows Plugins under All hosts

### Requirement: The host filter narrows the rows and the headline count

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.DevPc.UnitTests.ToolsPaneTabsTests.The_claude_filter_shows_claude_code_and_claude_desktop_rows_and_leaves_the_hostless_kinds, seam:dotnet:Backlog.Modules.DevPc.UnitTests.ToolsPaneTabsTests.The_copilot_filter_shows_only_copilot_rows_of_the_kinds_that_name_hosts, seam:dotnet:Backlog.Modules.DevPc.UnitTests.ToolsPaneTabsTests.All_hosts_is_the_default_and_shows_every_row, seam:dotnet:Backlog.Modules.DevPc.UnitTests.ToolsPaneTabsTests.The_host_filter_narrows_the_headline_count]
```

[Where it applies](#requirement-the-tool-list-page-filters-by-host-only-where-entries-name-hosts), the host filter SHALL narrow the rows and the headline's count to Claude Code and Claude Desktop entries under Claude, and to Copilot entries under Copilot.

#### Scenario: The Claude filter shows Claude Code and Claude Desktop rows and leaves the hostless kinds

- **Given** plugins for Copilot, for Claude and for both, an MCP server for Claude Desktop, an application and a checklist item
- **When** the person chooses the Claude filter
- **Then** only the plugin for Copilot is hidden

#### Scenario: The Copilot filter shows only Copilot rows of the kinds that name hosts

- **Given** the same list
- **When** the person chooses the Copilot filter
- **Then** Plugins and MCP servers hold only the plugins for Copilot and for both

#### Scenario: All hosts is the default and shows every row

- **Given** a PC with no remembered host filter
- **When** the tool list page opens
- **Then** All hosts is chosen with every entry on show

#### Scenario: The host filter narrows the headline count

- **Given** a list with one plugin for Copilot and two for Claude
- **When** the person chooses the Copilot filter
- **Then** the headline reads "One plugin in the list"

### Requirement: Entries confirmed by hand are the checklist

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.DevPc.UnitTests.ToolsPaneTabsTests.The_rows_confirmed_by_hand_are_the_checklist_and_the_rest_are_applications]
```

The tool list page SHALL list the applications confirmed by hand under the Checklist tab and every other application under the Applications tab, or PC settings when it [sets up the PC](#requirement-a-row-that-sets-up-the-pc-is-not-an-application).

#### Scenario: The rows confirmed by hand are the checklist and the rest are applications

- **Given** an application and an item nothing can check
- **When** the person opens each tab
- **Then** the application is under Applications only and the item under Checklist only

### Requirement: A group's fold counts its entries

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.DevPc.UnitTests.ToolsPaneDesignAlignmentTests.A_fold_names_its_rows_in_the_tabs_noun]
```

The tool list page SHALL name on each group's fold its title and how many entries of the tab's kind it holds.

#### Scenario: A fold names its rows in the tabs noun

- **Given** a list with three plugins and one MCP server
- **When** the tool list page opens
- **Then** the folds read "Plugins · 3 plugins" and "MCP servers · 1 MCP server"

### Requirement: The tab and the host filter are remembered on this machine

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.DevPc.UnitTests.ToolsPaneTabsTests.The_tab_and_the_host_filter_are_remembered_on_this_machine, integration:dotnet:Backlog.Modules.DevPc.UnitTests.FileSystem.ToolsViewPreferencesTests.The_tab_and_the_host_filter_survive_a_new_instance_on_the_same_file]
```

The tool list page SHALL reopen on the tab and the host filter it was last left on, on the same machine.

#### Scenario: The tab and the host filter are remembered on this machine

- **Given** the page was left on Checklist after Copilot was chosen on Plugins
- **When** the page is opened again on this machine
- **Then** it opens on Checklist with Copilot still chosen on Plugins

#### Scenario: The tab and the host filter survive a new instance on the same file

- **Given** a tab and a host filter kept in the settings file
- **When** the app starts again
- **Then** it reads the same tab and host filter

### Requirement: A settings file the pane cannot read is left as it is

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.DevPc.UnitTests.FileSystem.ToolsViewPreferencesTests.A_file_it_cannot_read_is_left_byte_for_byte_and_the_choice_is_kept_for_this_run, integration:dotnet:Backlog.Modules.DevPc.UnitTests.FileSystem.ToolsViewPreferencesTests.A_locked_file_is_left_as_it_is_and_the_choice_is_kept_for_this_run]
```

When this machine's settings file cannot be read, the tool list page SHALL leave the file unchanged and keep the chosen tab and host filter only until the app closes.

#### Scenario: A file it cannot read is left byte for byte and the choice is kept for this run

- **Given** a settings file holding text that is not JSON
- **When** the person opens another tab
- **Then** the file is unchanged with the choice kept until the app closes

#### Scenario: A locked file is left as it is and the choice is kept for this run

- **Given** a settings file another program holds locked
- **When** the person opens another tab
- **Then** the file is unchanged with the choice kept until the app closes

### Requirement: The tool list page offers Add tool and Import only where the host can write

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.DevPc.UnitTests.ToolsPaneTabsTests.The_toolbar_exists_once_on_the_tab_on_show, seam:dotnet:Backlog.Modules.DevPc.UnitTests.ToolsPaneTests.A_host_that_cannot_edit_the_catalog_is_offered_none_of_the_four_acts]
```

The tool list page SHALL offer Add tool and Import beside the filters of the open tab, and only where the host can write the list.

#### Scenario: The toolbar exists once on the tab on show

- **Given** a list this PC can edit
- **When** the person opens MCP servers
- **Then** Add tool and Import show once, on that tab

#### Scenario: A host that cannot edit the catalog is offered none of the four acts

- **Given** a host that only reads the list
- **When** the tool list page opens
- **Then** it offers no Create, Add tool, Import or Remove

### Requirement: A machine with no catalog is offered three ways to start

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.DevPc.UnitTests.ToolsPaneRunStatesTests.No_catalog_offers_two_option_cards_and_one_at_a_time, seam:dotnet:Backlog.Modules.DevPc.UnitTests.ToolsPaneRunStatesTests.One_at_a_time_creates_the_catalog_then_opens_the_add_form, seam:dotnet:Backlog.Modules.DevPc.UnitTests.ToolsPaneRunStatesTests.No_catalog_on_a_read_only_host_offers_no_cards]
```

On a machine with no catalog, the tool list page SHALL offer, where the host can write one, to create it from this machine, import a team catalog or add tools one at a time.

#### Scenario: No catalog offers two option cards and one at a time

- **Given** a machine with no catalog
- **When** the tool list page opens
- **Then** it offers Create from this machine, Import a team catalog and adding tools one at a time

#### Scenario: One at a time creates the catalog then opens the add form

- **Given** a machine with no catalog
- **When** the person presses add tools one at a time
- **Then** an empty catalog is created with the Add tool form open

#### Scenario: No catalog on a read only host offers no cards

- **Given** a machine with no catalog and a host that only reads one
- **When** the tool list page opens
- **Then** it offers no way to start

### Requirement: A machine with no catalog is told where it would go

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.DevPc.UnitTests.ToolsPaneTests.No_catalog_offers_creating_one_and_names_where_it_goes]
```

Where a machine with no catalog can be given one, the tool list page SHALL name the path the catalog would be written to.

#### Scenario: No catalog offers creating one and names where it goes

- **Given** a machine with no catalog
- **When** the tool list page opens
- **Then** it names the path the catalog would be written to

### Requirement: An empty catalog offers to add or import only where the host can write

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.DevPc.UnitTests.ToolsPaneRunStatesTests.An_empty_catalog_offers_adding_or_importing_as_cards, seam:dotnet:Backlog.Modules.DevPc.UnitTests.ToolsPaneRunStatesTests.An_empty_catalog_on_a_read_only_host_offers_no_cards]
```

On a catalog with nothing in it, the tool list page SHALL offer to add a tool or import a team catalog where the host can write the catalog and say it is read-only elsewhere.

#### Scenario: An empty catalog offers adding or importing as cards

- **Given** an empty catalog on a host that can write it
- **When** the tool list page opens
- **Then** it offers Add tool and Import

#### Scenario: An empty catalog on a read only host offers no cards

- **Given** an empty catalog on a host that only reads it
- **When** the tool list page opens
- **Then** it says this host cannot add to the catalog

### Requirement: The pane does not scroll sideways at phone width

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.DevPc.UnitTests.ToolsPaneRequirementCaseTests.Tab_strip, seam:dotnet:Backlog.Modules.DevPc.UnitTests.ToolsPaneRequirementCaseTests.Long_note]
```

At phone width the tool list page SHALL fit its width, scrolling the tab strip on its own row and wrapping group labels, row actions and long notes inside their cards.

#### Scenario: Tab strip

- **Given** a phone-width window
- **When** the tool list page opens
- **Then** the tab strip scrolls on its own row

#### Scenario: Long note

- **Given** a row whose note holds a long registry path
- **When** the tool list page opens at phone width
- **Then** the path breaks inside the card

### Requirement: The keyboard reaches every control

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.DevPc.UnitTests.ToolsPaneRequirementCaseTests.Along_the_strip]
```

The tool list page SHALL reach every control from the keyboard in reading order, with the arrow keys moving along the host filter and the tab strip.

#### Scenario: Along the strip

- **Given** the keyboard focus on the Plugins tab
- **When** the person presses the right arrow
- **Then** the focus moves to the Marketplaces tab

### Requirement: Escape closes a dialog before the pane

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.DevPc.UnitTests.DevPcsToolListTests.Dialog_open]
```

Escape in one of the tool list page's dialogs SHALL close that dialog and leave the page open.

#### Scenario: Dialog open

- **Given** the Add tool dialog open over the page
- **When** the person presses Escape
- **Then** the dialog closes with the page still open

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
tests: [seam:dotnet:Backlog.Modules.DevPc.UnitTests.DevPcsToolListTests.Show_output_opens_the_last_run_on_the_overview, seam:dotnet:Backlog.Modules.DevPc.UnitTests.DevPcsOverviewTests.The_last_run_line_says_when_the_run_finished_and_how_it_ended, seam:dotnet:Backlog.Modules.DevPc.UnitTests.DevPcsOverviewTests.Without_a_record_the_overview_says_no_run_and_offers_no_output]
```

The Overview SHALL say on which day the last run finished and how it ended, and show its whole output in a dialog of its own, without leaving the Overview.

#### Scenario: Show output opens the last run on the overview

- **Given** a last run with output
- **When** the person presses Show output
- **Then** a dialog shows the output and the Overview stays open

#### Scenario: The last run line says when the run finished and how it ended

- **Given** an Update all that updated one of two tools
- **When** the Overview opens
- **Then** its last run line gives the day and "1 of 2 updated"

#### Scenario: Without a record the Overview says no run and offers no output

- **Given** a PC that has never finished a run
- **When** the Overview opens
- **Then** it says there is no run on this PC yet and offers no Show output

## Settings

```meta
type: requirements
related: [.devbook/domain/dev-pc-management/features.md#settings]
```

> The requirements of the sections on Dev PCs' Settings page about this PC's own choices, app
> updates and Backlog, and of the link that leads from Backlog to Dev PCs.

### Requirement: Settings lists what this PC switched itself

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.DevPc.UnitTests.DevPcsSettingsSectionsTests.An_entry_off_here_and_on_in_the_list, seam:dotnet:Backlog.Modules.DevPc.UnitTests.DevPcsSettingsSectionsTests.A_choice_equal_to_the_list_is_listed_too, seam:dotnet:Backlog.Modules.DevPc.UnitTests.DevPcsSettingsSectionsTests.A_choice_for_an_entry_that_left_the_list_is_not_listed]
```

Dev PCs SHALL list in its Settings every entry of the list this PC has its own on or off choice for, with what the list says and what this PC says.

#### Scenario: An entry off here and on in the list

- **Given** an entry the list has on and this PC switched off
- **When** Settings opens
- **Then** the entry shows with "On in the list, off here" and Follow the list

#### Scenario: A choice equal to the list is listed too

- **Given** an entry this PC switched off and on again, which the list has on for every host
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

### Requirement: Backlog's header links to Dev PCs

```meta
type: requirement
related: [.devbook/architecture/adr/0103-dev-pcs-is-a-second-app-in-this-repository.md]
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.HomeInitialLoadTests.Every_optional_feature_is_off]
```

Backlog SHALL show the link to Dev PCs in its header, whichever optional features are on.

#### Scenario: Every optional feature is off

- **Given** a device where every optional feature is off
- **When** Backlog opens
- **Then** the header shows the Dev PCs link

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

### Requirement: The Overview says when this PC was last checked

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.DevPc.UnitTests.DevPcsOverviewTests.The_overview_says_when_this_pc_was_last_checked]
```

The Overview SHALL say when this PC was last checked against the list, as of the last time the Overview was redrawn.

#### Scenario: The Overview says when this PC was last checked

- **Given** an Overview that checked this PC twelve minutes ago
- **When** the person presses Whole list
- **Then** it reads "Checked 12 minutes ago"

### Requirement: The Overview's count of a type opens its tab

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.DevPc.UnitTests.DevPcsToolListTests.The_overviews_link_opens_the_tool_list_in_settings, seam:dotnet:Backlog.Modules.DevPc.UnitTests.DevPcsToolListTests.The_overviews_count_of_vs_code_extensions_opens_the_applications_tab]
```

The Overview SHALL count the list's entries per type and open the tool list page on the tab that holds a type when the person presses it.

#### Scenario: The Overviews link opens the tool list in Settings

- **Given** a list with a plugin
- **When** the person presses Plugins in the count
- **Then** the tool list page opens in Settings with the plugin on show

#### Scenario: The Overviews count of VS Code extensions opens the Applications tab

- **Given** a list with a VS Code extension
- **When** the person presses VS Code extensions in the count
- **Then** the tool list page opens on the Applications tab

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
tests: [seam:dotnet:Backlog.Modules.DevPc.UnitTests.ToolsPaneRequirementCaseTests.A_failed_update, seam:dotnet:Backlog.Modules.DevPc.UnitTests.DevPcsToolListTests.A_refused_switch_says_why]
```

Dev PCs SHALL say whether an update or an install succeeded, and why switching a tool on or off failed.

#### Scenario: A failed update

- **Given** a program whose update fails
- **When** the person presses Update on its row
- **Then** the Overview says why with a last run that failed

#### Scenario: A refused switch says why

- **Given** a plugin this PC cannot switch off
- **When** the person switches it off on the tool list page
- **Then** the page says why

### Requirement: A tool is not called up to date without a version to compare

```meta
type: requirement
related: [.devbook/domain/dev-pc-management/domain.invariants.md#invariant-versions-are-compared-only-within-one-authority]
tests: [seam:dotnet:Backlog.Modules.DevPc.UnitTests.DevPcsOverviewTests.A_version_with_no_newest_to_compare_says_the_newest_is_not_known, seam:dotnet:Backlog.Modules.DevPc.UnitTests.DevPcsOverviewTests.A_row_without_an_installed_version_says_only_what_is_known]
```

For an installed entry other than a plugin, marketplace or MCP server, the Overview SHALL say only what it knows when it has no newest version to compare with the installed one.

#### Scenario: A version with no newest to compare says the newest is not known

- **Given** a program at version 1.0.0 whose newest version could not be looked up
- **When** the Overview shows its row
- **Then** the row reads "Version 1.0.0. The newest version is not known."

#### Scenario: A row without an installed version says only what is known

- **Given** a program whose check found it without a version
- **When** the Overview shows its row
- **Then** the row reads "On this PC."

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

### Requirement: A running Update all locks Update all and the row buttons

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.DevPc.UnitTests.DevPcsOverviewTests.A_running_update_all_locks_update_all_and_the_row_buttons]
```

While an Update all runs, the Overview SHALL keep Update all and the buttons on the list's rows unavailable until it ends.

#### Scenario: A running Update all locks Update all and the row buttons

- **Given** an Update all still running
- **When** the person looks at the Overview
- **Then** Update all and the rows' buttons are unavailable

### Requirement: A read-only host's Update all is kept as a failed run

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.DevPc.UnitTests.ToolsPaneRequirementCaseTests.Read_only_host]
```

On a host that only reads the catalog, the Overview SHALL refuse an Update all before any tool is touched and keep it as a failed last run with no tool steps, the refusal as its transcript.

#### Scenario: Read-only host

- **Given** a host that only reads the catalog
- **When** the person starts Update all
- **Then** the last run says it failed with no tool steps

## Disk space

```meta
type: requirements
related: [.devbook/domain/dev-pc-management/features.md#disk-space]
```

> The requirements of watching the drives and removing the worktrees that can go.

### Requirement: Drives are checked on start and every hour

```meta
type: requirement
related: [.devbook/architecture/adr/0103-dev-pcs-is-a-second-app-in-this-repository.md]
tests: [seam:dotnet:Backlog.Modules.DevPc.UnitTests.Disk.DiskSpaceCoordinatorTests.The_drives_are_checked_when_the_app_starts_and_again_every_hour]
```

While it is open, Dev PCs SHALL check each drive when it starts and every hour after that.

#### Scenario: The drives are checked when the app starts and again every hour

- **Given** Dev PCs just started
- **When** an hour passes
- **Then** the drives are checked a second time

### Requirement: A drive is low below its own limit

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.DevPc.UnitTests.Disk.DiskRuleTests.A_drive_is_low_only_when_its_free_share_is_below_its_limit, seam:dotnet:Backlog.Modules.DevPc.UnitTests.Disk.DiskSpaceCoordinatorTests.A_limit_changed_in_Settings_applies_at_the_next_check]
```

A drive SHALL count as low when its free share is below its limit, which is 15% until the person sets another.

#### Scenario: A drive is low only when its free share is below its limit

- **Given** a drive with exactly 15% free and a limit of 15%
- **When** the drives are checked
- **Then** the drive is not low

#### Scenario: A limit changed in Settings applies at the next check

- **Given** a drive with 19% free and no limit set
- **When** the person sets its limit to 20
- **Then** the next check finds it low

### Requirement: A drive's limit is set in Settings

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.DevPc.UnitTests.Disk.DiskLimitFieldsTests.A_changed_limit_is_saved_and_the_drives_are_checked_against_it, integration:dotnet:Backlog.Modules.DevPc.UnitTests.Disk.DiskLimitFieldsTests.A_limit_outside_1_to_99_is_refused_and_nothing_is_saved]
```

Settings SHALL take a limit from 1 to 99 per drive, save it at once and check the drives against it, and refuse any other value.

#### Scenario: A changed limit is saved and the drives are checked against it

- **Given** a drive with 23% free
- **When** the person sets its limit to 25
- **Then** the limit is saved with the drive now low

#### Scenario: A limit outside 1 to 99 is refused and nothing is saved

- **Given** a drive in Settings
- **When** the person types 100
- **Then** the field says which values it takes with nothing saved

### Requirement: A low drive needs the person

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.DevPc.UnitTests.Disk.DiskSpaceScreensTests.A_low_drive_is_the_first_needs_you_row_and_is_counted_in_the_heading, seam:dotnet:Backlog.Modules.DevPc.UnitTests.Disk.DiskSpaceScreensTests.Without_a_low_drive_the_overview_has_no_disk_row, seam:dotnet:Backlog.Modules.DevPc.UnitTests.Disk.DiskSpaceScreensTests.No_screen_says_that_no_worktree_can_go_before_the_worktrees_were_listed]
```

The Overview SHALL show each low drive first under Needs you, with its free space, what the person can free once that is known, and a way to do it.

#### Scenario: A low drive is the first needs you row and is counted in the heading

- **Given** drive D: with 12% free and 38.4 GB of worktrees that can go
- **When** the person opens the Overview
- **Then** its first row offers to free 38.4 GB on D:

#### Scenario: Without a low drive the overview has no disk row

- **Given** no drive below its limit
- **When** the person opens the Overview
- **Then** it shows nothing about disk space

#### Scenario: No screen says that no worktree can go before the worktrees were listed

- **Given** a low drive whose worktrees could not be listed
- **When** the person opens the Overview
- **Then** its row shows the free space and no amount to free

### Requirement: The Disk space screen says what can be freed where

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.DevPc.UnitTests.Disk.DiskSpaceScreensTests.The_list_shows_each_drive_against_its_limit, seam:dotnet:Backlog.Modules.DevPc.UnitTests.Disk.DiskSpaceScreensTests.The_lead_does_not_promise_space_on_a_low_drive_whose_worktrees_are_elsewhere]
```

The Disk space screen SHALL show each drive against its limit and promise free space only on the drive that holds the worktrees.

#### Scenario: The list shows each drive against its limit

- **Given** drive D: with 12% free and a limit of 15%
- **When** the person opens the Disk space screen
- **Then** D: reads 12%, below your limit of 15%

#### Scenario: The lead does not promise space on a low drive whose worktrees are elsewhere

- **Given** a low drive C: with the only removable worktree on D:
- **When** the person opens the Disk space screen
- **Then** it says no worktree on C: can go now

### Requirement: A worktree can go only without open changes and with its branch merged or gone

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.DevPc.UnitTests.Disk.WorktreeScriptTests.The_report_gives_each_worktree_the_verdict_its_keep_rules_give, integration:dotnet:Backlog.Modules.DevPc.UnitTests.Disk.WorktreeScriptTests.A_worktree_with_a_folder_that_cannot_be_read_is_not_offered_and_not_removed, integration:dotnet:Backlog.Modules.DevPc.UnitTests.Disk.WorktreeScriptTests.A_file_git_does_not_know_keeps_the_worktree_when_git_is_set_not_to_show_it, integration:dotnet:Backlog.Modules.DevPc.UnitTests.Disk.WorktreeScriptTests.A_file_git_was_told_not_to_check_keeps_the_worktree]
```

Dev PCs SHALL offer a worktree for removal only when it has no open changes, is not locked, can be read in full, and its branch is merged or gone on the remote.

#### Scenario: The report gives each worktree the verdict its keep rules give

- **Given** worktrees that are merged, gone on the remote, changed, locked and not merged
- **When** the worktrees are listed
- **Then** only the first two can go while each other one shows its reason

#### Scenario: A worktree with a folder that cannot be read is not offered and not removed

- **Given** a merged worktree with a folder Dev PCs cannot read
- **When** the worktrees are listed
- **Then** it stays with that reason

#### Scenario: A file git does not know keeps the worktree when git is set not to show it

- **Given** a merged worktree with a new file, in a repository set not to show new files
- **When** the worktrees are listed
- **Then** it stays with the reason that it has open changes

#### Scenario: A file git was told not to check keeps the worktree

- **Given** a merged worktree with a file Git was told not to check for changes
- **When** the worktrees are listed
- **Then** it stays with that reason

### Requirement: A worktree with another repository inside it is kept

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.DevPc.UnitTests.Disk.WorktreeScriptTests.A_worktree_with_another_worktree_inside_it_is_kept, integration:dotnet:Backlog.Modules.DevPc.UnitTests.Disk.WorktreeScriptTests.A_worktree_with_a_clone_inside_it_is_kept]
```

Dev PCs SHALL keep a worktree that has another repository or worktree anywhere inside it, and say so when nothing else keeps it.

#### Scenario: A worktree with another worktree inside it is kept

- **Given** a merged worktree with another worktree inside it
- **When** a removal is asked for it
- **Then** both stay

#### Scenario: A worktree with a clone inside it is kept

- **Given** a merged worktree with a clone in a folder Git ignores
- **When** a removal is asked for it
- **Then** both stay

### Requirement: A worktree with a folder link is kept while Git may follow the link

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.DevPc.UnitTests.Disk.WorktreeScriptTests.A_worktree_with_a_folder_link_is_kept_when_git_would_follow_it, integration:dotnet:Backlog.Modules.DevPc.UnitTests.Disk.WorktreeScriptTests.A_worktree_can_go_without_a_folder_link_or_with_a_git_that_leaves_links_alone]
```

Dev PCs SHALL keep a worktree with a folder link inside it unless Git is known to be 2.54.0 or later, because an older one may delete what the link leads to.

#### Scenario: A worktree with a folder link is kept when git would follow it

- **Given** a merged worktree with a folder link and Git 2.53.0
- **When** a removal is asked for it
- **Then** it stays with the advice to update Git

#### Scenario: A worktree can go without a folder link or with a git that leaves links alone

- **Given** a merged worktree with a folder link and Git 2.54.0
- **When** the worktrees are listed
- **Then** it can go

### Requirement: No worktree is removed without a confirmation

```meta
type: requirement
related: [.devbook/architecture/adr/0103-dev-pcs-is-a-second-app-in-this-repository.md]
tests: [seam:dotnet:Backlog.Modules.DevPc.UnitTests.Disk.DiskSpaceCoordinatorTests.Listing_removes_nothing, seam:dotnet:Backlog.Modules.DevPc.UnitTests.Disk.DiskSpaceScreensTests.The_confirmation_lists_each_path_and_size_what_it_frees_and_the_three_notes, seam:dotnet:Backlog.Modules.DevPc.UnitTests.Disk.DiskSpaceScreensTests.Keep_them_goes_back_and_removes_nothing, seam:dotnet:Backlog.Modules.DevPc.UnitTests.Disk.DiskSpaceScreensTests.The_confirm_press_passes_exactly_the_ticked_worktrees, seam:dotnet:Backlog.Modules.DevPc.UnitTests.Disk.DiskSpaceScreensTests.A_listing_that_ends_while_the_confirmation_is_open_keeps_the_persons_choice, seam:dotnet:Backlog.Modules.DevPc.UnitTests.Disk.DiskSpaceCoordinatorTests.A_worktree_that_was_not_offered_is_not_passed_to_the_script]
```

Dev PCs SHALL remove only the worktrees the person ticked and then confirmed on a list of their paths and sizes.

#### Scenario: Listing removes nothing

- **Given** a low drive with worktrees that can go
- **When** the worktrees are listed
- **Then** none of them is removed

#### Scenario: The confirmation lists each path and size what it frees and the three notes

- **Given** four ticked worktrees
- **When** the person asks to remove them
- **Then** the confirmation names each path and size with what they free

#### Scenario: A worktree that was not offered is not passed to the script

- **Given** a worktree that stays on this PC
- **When** a removal is asked for it
- **Then** it is kept

#### Scenario: Keep them goes back and removes nothing

- **Given** the confirmation of four worktrees
- **When** the person keeps them
- **Then** the list is back with nothing removed

#### Scenario: The confirm press passes exactly the ticked worktrees

- **Given** one of four worktrees unticked
- **When** the person confirms
- **Then** only the other three are removed

#### Scenario: A listing that ends while the confirmation is open keeps the persons choice

- **Given** an open confirmation of three worktrees
- **When** a new listing finds a fourth
- **Then** the confirmation still removes only the three

### Requirement: A removal keeps the branch

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.DevPc.UnitTests.Disk.WorktreeScriptTests.A_removal_removes_exactly_the_worktrees_passed_and_keeps_their_branches]
```

Removing a worktree SHALL leave its branch in the repository.

#### Scenario: A removal removes exactly the worktrees passed and keeps their branches

- **Given** a merged worktree the person confirmed
- **When** it is removed
- **Then** its branch is still in the repository

### Requirement: A worktree that changed since the list is kept

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.DevPc.UnitTests.Disk.WorktreeScriptTests.A_worktree_passed_that_gained_changes_since_the_report_is_kept_with_its_reason]
```

A removal SHALL keep a worktree that got open changes after it was listed, and say so.

#### Scenario: A worktree passed that gained changes since the report is kept with its reason

- **Given** a confirmed worktree that got a new file after the listing
- **When** the removal reaches it
- **Then** it stays with the reason that it has open changes

### Requirement: Another PC's worktree is left alone

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.DevPc.UnitTests.Disk.WorktreeScriptTests.The_record_of_a_worktree_on_another_pc_is_never_pruned]
```

Dev PCs SHALL never offer a worktree whose folder is on another PC or remove its record.

#### Scenario: The record of a worktree on another pc is never pruned

- **Given** a repository that records a worktree on another PC
- **When** a removal is asked for it
- **Then** its record stays with the reason that its folder is on another PC

### Requirement: A removal shows what came free and what is left

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.DevPc.UnitTests.Disk.DiskSpaceScreensTests.The_done_screen_shows_the_space_freed_the_drive_before_and_after_and_what_was_not_removed, seam:dotnet:Backlog.Modules.DevPc.UnitTests.Disk.DiskSpaceScreensTests.Try_again_removes_the_worktree_left_and_adds_it_to_what_came_free]
```

After a removal Dev PCs SHALL show the space that came free on the drive, and each worktree it could not remove with the reason and a way to try again.

#### Scenario: The done screen shows the space freed the drive before and after and what was not removed

- **Given** a removal of four worktrees where one is in use by a program
- **When** the removal ends
- **Then** it shows the space freed with the fourth and its reason

#### Scenario: Try again removes the worktree left and adds it to what came free

- **Given** a worktree that could not be removed
- **When** the person tries again
- **Then** its space is added to what came free

### Requirement: What a removal left behind goes only while nothing in it changed

```meta
type: requirement
related: [.devbook/architecture/adr/0103-dev-pcs-is-a-second-app-in-this-repository.md]
tests: [integration:dotnet:Backlog.Modules.DevPc.UnitTests.Disk.WorktreeScriptTests.Trying_again_removes_what_a_file_held_open_left_behind, integration:dotnet:Backlog.Modules.DevPc.UnitTests.Disk.WorktreeScriptTests.What_a_removal_left_behind_is_listed_as_one_that_can_go, integration:dotnet:Backlog.Modules.DevPc.UnitTests.Disk.WorktreeScriptTests.A_folder_the_script_was_not_removing_is_kept, integration:dotnet:Backlog.Modules.DevPc.UnitTests.Disk.WorktreeScriptTests.What_a_removal_left_behind_is_kept_when_a_file_in_it_was_changed, integration:dotnet:Backlog.Modules.DevPc.UnitTests.Disk.WorktreeScriptTests.What_a_removal_left_behind_is_kept_when_the_folder_was_made_again]
```

Dev PCs SHALL remove a folder an unfinished removal left behind only while it is the folder noted before that removal, with nothing new or changed in it.

#### Scenario: Trying again removes what a file held open left behind

- **Given** a removal that failed because a program held a file open
- **When** the person closes the program and tries again
- **Then** the folder is gone and its branch stays

#### Scenario: What a removal left behind is listed as one that can go

- **Given** a folder an unfinished removal left behind
- **When** the worktrees are listed
- **Then** it can go, as an earlier removal that did not finish

#### Scenario: A folder the script was not removing is kept

- **Given** a folder left behind by a removal outside Dev PCs
- **When** a removal is asked for it
- **Then** it stays

#### Scenario: What a removal left behind is kept when a file in it was changed

- **Given** a folder left behind, with a file changed since
- **When** a removal is asked for it
- **Then** it stays with that reason

#### Scenario: What a removal left behind is kept when the folder was made again

- **Given** a folder made again where one was left behind
- **When** a removal is asked for it
- **Then** it stays with that reason

### Requirement: A listing that fails says so and keeps the list before it

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.DevPc.UnitTests.Disk.DiskSpaceCoordinatorTests.A_root_whose_report_has_a_problem_keeps_the_worktrees_it_listed_before, integration:dotnet:Backlog.Modules.DevPc.UnitTests.Disk.WorktreeScriptTests.A_report_that_does_not_end_by_its_deadline_is_stopped_and_reported_as_a_problem, seam:dotnet:Backlog.Modules.DevPc.UnitTests.Disk.DiskSpaceCoordinatorTests.Worktrees_that_could_not_be_listed_are_listed_once_the_tool_list_is_read]
```

When the worktrees cannot be listed, Dev PCs SHALL say what went wrong, keep the worktrees it listed before, and list again once the tool list is read.

#### Scenario: A root whose report has a problem keeps the worktrees it listed before

- **Given** worktrees listed on D:
- **When** the next listing of D: fails
- **Then** the screen names the problem beside the worktrees listed before

#### Scenario: A report that does not end by its deadline is stopped and reported as a problem

- **Given** a listing that hangs
- **When** its deadline passes
- **Then** the listing is stopped with a problem that says so

#### Scenario: Worktrees that could not be listed are listed once the tool list is read

- **Given** worktrees that could not be listed before the tool list was read
- **When** the tool list is read
- **Then** they are listed without the person asking

## Worktrees in use

```meta
type: requirements
related: [.devbook/domain/dev-pc-management/features.md#worktrees-in-use]
```

> The requirements of leaving alone a worktree somebody is working in.

### Requirement: A worktree in use is never offered

```meta
type: requirement
related: [.devbook/architecture/adr/0103-dev-pcs-is-a-second-app-in-this-repository.md]
tests: [unit:dotnet:Backlog.Modules.DevPc.UnitTests.Disk.DiskRuleTests.A_worktree_is_in_use_when_a_file_or_a_session_log_changed_in_the_last_24_hours, seam:dotnet:Backlog.Modules.DevPc.UnitTests.Disk.DiskSpaceCoordinatorTests.A_removable_worktree_with_a_session_log_from_the_last_day_stays_as_used, seam:dotnet:Backlog.Modules.DevPc.UnitTests.Disk.DiskSpaceScreensTests.A_worktree_in_use_stays_with_its_reason, integration:dotnet:Backlog.Modules.DevPc.UnitTests.Disk.SessionLogTimesTests.A_claude_log_is_found_in_the_project_folder_named_after_the_path, integration:dotnet:Backlog.Modules.DevPc.UnitTests.Disk.SessionLogTimesTests.A_copilot_session_is_found_by_the_path_its_workspace_names]
```

When a file in a worktree, or a Claude or Copilot session log for its folder, changed in the last 24 hours, Dev PCs SHALL show the worktree under what stays and never offer it.

#### Scenario: A worktree is in use when a file or a session log changed in the last 24 hours

- **Given** a worktree with old files and a Claude session log from an hour ago
- **When** the worktrees are listed
- **Then** it counts as in use

#### Scenario: A removable worktree with a session log from the last day stays as used

- **Given** a merged worktree with a session log from three hours ago
- **When** the worktrees are listed
- **Then** it stays as used in the last 24 hours

#### Scenario: A claude log is found in the project folder named after the path

- **Given** a Claude session that ran in a worktree
- **When** Dev PCs looks for its session logs
- **Then** the time of that log is found

#### Scenario: A copilot session is found by the path its workspace names

- **Given** a Copilot session whose workspace names a worktree
- **When** Dev PCs looks for its session logs
- **Then** the time of that session is found

#### Scenario: A worktree in use stays with its reason

- **Given** a merged worktree used today
- **When** the person opens the Disk space screen
- **Then** it stands under what stays, as used in the last 24 hours

### Requirement: A worktree is asked again just before its removal

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.DevPc.UnitTests.Disk.DiskSpaceCoordinatorTests.A_worktree_used_since_the_list_was_made_is_not_passed_to_the_script, integration:dotnet:Backlog.Modules.DevPc.UnitTests.Disk.WorktreeScriptTests.A_worktree_passed_with_an_ignored_file_written_since_the_cut_off_is_kept_as_used]
```

A removal SHALL keep a confirmed worktree that came into use after it was listed, and say so.

#### Scenario: A worktree used since the list was made is not passed to the script

- **Given** a confirmed worktree where a session started after the listing
- **When** the removal runs
- **Then** it stays as used in the last 24 hours

#### Scenario: A worktree passed with an ignored file written since the cut off is kept as used

- **Given** a confirmed worktree that was built after the listing
- **When** the removal reaches it
- **Then** it stays as used in the last 24 hours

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

## MCP server

```meta
type: requirements
related: [.devbook/domain/dev-pc-management/features.md#mcp-server]
```

> The requirements of Dev PCs' own MCP server, which AI sessions on this PC read and edit the list
> through.

### Requirement: No MCP tool starts an install

```meta
type: requirement
related: [.devbook/architecture/adr/0103-dev-pcs-is-a-second-app-in-this-repository.md]
tests: [seam:dotnet:Backlog.Modules.DevPc.UnitTests.Mcp.DevPcsMcpToolsTests.The_server_serves_six_tools_and_none_installs_updates_or_runs_a_step]
```

The MCP server SHALL offer no tool that installs or updates anything, or runs a setup step.

#### Scenario: The server serves six tools and none installs updates or runs a step

- **Given** an AI session connected to Dev PCs
- **When** it asks which tools there are
- **Then** it gets three that read and three that edit the list

### Requirement: An AI session reads the list with its state on this PC

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.DevPc.UnitTests.Mcp.DevPcsMcpToolsTests.List_entries_answers_each_entry_with_its_state_on_this_pc_and_the_lists_stamp, integration:dotnet:Backlog.Modules.DevPc.UnitTests.Mcp.DevPcsMcpToolsTests.List_entries_narrows_by_kind_and_by_host]
```

The MCP server SHALL answer the entries of the list, by kind and by host when asked, each with its state on this PC as the app shows it.

#### Scenario: List entries answers each entry with its state on this pc and the lists stamp

- **Given** a list with a program that is off here
- **When** a session lists the entries
- **Then** that program reads off and needs nothing

#### Scenario: List entries narrows by kind and by host

- **Given** plugins that are on for Claude only
- **When** a session lists the plugins for Copilot
- **Then** those plugins are not in the answer

### Requirement: An AI session reads this PC's status and the last run

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.DevPc.UnitTests.Mcp.DevPcsMcpToolsTests.Read_status_counts_the_states_and_names_the_list_and_the_last_run, integration:dotnet:Backlog.Modules.DevPc.UnitTests.Mcp.DevPcsMcpToolsTests.Read_step_output_answers_one_step_and_the_runs_transcript]
```

The MCP server SHALL answer this PC's status with its last run, and the output of one step or the whole run.

#### Scenario: Read status counts the states and names the list and the last run

- **Given** a PC whose last run partly failed
- **When** a session reads the status
- **Then** it gets the count per state and that run with its steps

#### Scenario: Read step output answers one step and the runs transcript

- **Given** a last run where one step failed
- **When** a session asks for the output of that step
- **Then** it gets the step as failed with its output

### Requirement: An AI session edits the list in place

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.DevPc.UnitTests.Mcp.DevPcsMcpToolsTests.An_entry_is_added_to_a_list_read_from_a_checkout, integration:dotnet:Backlog.Modules.DevPc.UnitTests.Mcp.DevPcsMcpToolsTests.An_entry_is_changed_in_place_and_keeps_its_neighbours, integration:dotnet:Backlog.Modules.DevPc.UnitTests.Mcp.DevPcsMcpToolsTests.An_entry_is_removed]
```

The MCP server SHALL add, change or remove one entry of a list read from a checkout and leave every other entry as it was.

#### Scenario: An entry is added to a list read from a checkout

- **Given** a list read from a checkout
- **When** a session adds a program
- **Then** the list in the checkout holds it

#### Scenario: An entry is changed in place and keeps its neighbours

- **Given** a list with two programs
- **When** a session renames the first
- **Then** the second stands where it stood

#### Scenario: An entry is removed

- **Given** a list with a command-line tool
- **When** a session removes it
- **Then** the other entries are still there

### Requirement: A list that is not from a checkout is never edited

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.DevPc.UnitTests.Mcp.DevPcsMcpToolsTests.A_list_not_read_from_a_checkout_is_never_edited, integration:dotnet:Backlog.Modules.DevPc.UnitTests.Mcp.DevPcsMcpToolsTests.A_checkout_without_a_list_has_nothing_to_edit]
```

The MCP server SHALL refuse every edit, with the reason, of a list that was not read from a checkout.

#### Scenario: A list not read from a checkout is never edited

- **Given** a list read from GitHub
- **When** a session adds, changes or removes an entry
- **Then** the edit is refused with the list unchanged

#### Scenario: A checkout without a list has nothing to edit

- **Given** a checkout that holds no list
- **When** a session adds an entry
- **Then** the edit is refused with no list written

### Requirement: An edit over MCP keeps the rules of the screens

```meta
type: requirement
related: [.devbook/domain/dev-pc-management/requirements.md#requirement-no-list-the-app-reads-or-writes-holds-a-secret, .devbook/domain/dev-pc-management/requirements.md#requirement-a-write-stops-when-the-list-changed-since-it-was-read]
tests: [integration:dotnet:Backlog.Modules.DevPc.UnitTests.Mcp.DevPcsMcpToolsTests.An_entry_holding_a_secret_is_refused_and_the_list_is_left_as_it_was, integration:dotnet:Backlog.Modules.DevPc.UnitTests.Mcp.DevPcsMcpToolsTests.A_write_stops_when_the_list_changed_since_it_was_read, integration:dotnet:Backlog.Modules.DevPc.UnitTests.Mcp.DevPcsMcpToolsTests.A_plugin_entry_is_read_only_while_the_ai_tools_step_is_on, integration:dotnet:Backlog.Modules.DevPc.UnitTests.Mcp.DevPcsMcpToolsTests.An_entry_with_no_id_another_entrys_id_or_an_unknown_key_is_refused]
```

The MCP server SHALL refuse an edit that the app itself would refuse, with the reason, and leave the list as it was.

#### Scenario: An entry holding a secret is refused and the list is left as it was

- **Given** an entry with a token in its headers
- **When** a session adds it
- **Then** the edit is refused because of the secret

#### Scenario: A write stops when the list changed since it was read

- **Given** a list somebody edited after the session read it
- **When** the session removes an entry
- **Then** the edit is refused with that change kept

#### Scenario: A plugin entry is read only while the ai tools step is on

- **Given** a list with the AI tools script on
- **When** a session changes a plugin
- **Then** the edit is refused with the reason

#### Scenario: An entry with no id another entrys id or an unknown key is refused

- **Given** a list that has the program already
- **When** a session adds it a second time
- **Then** the edit is refused with the reason

### Requirement: A removed or renamed entry loses this PC's switch

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.DevPc.UnitTests.Mcp.DevPcsMcpToolsTests.Removing_or_renaming_an_entry_takes_this_pcs_own_switch_with_it]
```

When a session removes or renames an entry, the MCP server SHALL clear this PC's own choice for it.

#### Scenario: Removing or renaming an entry takes this pcs own switch with it

- **Given** a program this PC switched off
- **When** a session removes it from the list
- **Then** this PC's choice for it is gone too

### Requirement: Registering with Claude changes only Dev PCs' own entry

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.DevPc.UnitTests.Mcp.DevPcsClaudeRegistrationTests.Registering_writes_the_user_scope_entry_without_the_token_and_keeps_the_rest, integration:dotnet:Backlog.Modules.DevPc.UnitTests.Mcp.DevPcsClaudeRegistrationTests.Removing_takes_the_entry_out_and_nothing_else, integration:dotnet:Backlog.Modules.DevPc.UnitTests.Mcp.DevPcsClaudeRegistrationTests.A_settings_file_that_is_not_json_is_left_as_it_was, integration:dotnet:Backlog.Modules.DevPc.UnitTests.Mcp.DevPcsClaudeRegistrationTests.A_server_list_that_is_no_json_object_is_left_as_it_was]
```

Registering or removing the server SHALL change only Dev PCs' own entry in Claude's settings, and never write the token there.

#### Scenario: Registering writes the user scope entry without the token and keeps the rest

- **Given** Claude's settings with Backlog's server in them
- **When** the person registers Dev PCs
- **Then** both servers are there without Dev PCs' token

#### Scenario: Removing takes the entry out and nothing else

- **Given** Claude's settings with both servers
- **When** the person removes Dev PCs
- **Then** only Backlog's server is left

#### Scenario: A settings file that is not json is left as it was

- **Given** Claude's settings that cannot be read
- **When** the person registers Dev PCs
- **Then** the registration fails with the file unchanged

#### Scenario: A server list that is no json object is left as it was

- **Given** Claude's settings with a server list that is not a JSON object
- **When** the person registers Dev PCs
- **Then** the registration fails with the file unchanged

### Requirement: Claude's linked settings file stays a link

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.DevPc.UnitTests.Mcp.DevPcsClaudeRegistrationTests.Registering_through_a_linked_settings_file_writes_its_target_and_keeps_the_link, integration:dotnet:Backlog.Modules.DevPc.UnitTests.Mcp.DevPcsClaudeRegistrationTests.Removing_through_a_linked_settings_file_writes_its_target_and_keeps_the_link, integration:dotnet:Backlog.Modules.DevPc.UnitTests.Mcp.DevPcsClaudeRegistrationTests.Registering_through_a_link_whose_target_is_missing_creates_the_target, integration:dotnet:Backlog.Modules.DevPc.UnitTests.Mcp.DevPcsClaudeRegistrationTests.A_link_to_a_share_that_cannot_be_reached_is_a_failure_and_stays, integration:dotnet:Backlog.Modules.DevPc.UnitTests.Mcp.DevPcsClaudeRegistrationTests.A_link_to_a_drive_that_is_not_connected_is_a_failure_and_stays]
```

When Claude's settings file is a link, Dev PCs SHALL read and change its registration in the file it leads to, leave the link in place, and report a failure when that file's share or drive cannot be reached.

#### Scenario: Registering through a linked settings file writes its target and keeps the link

- **Given** Claude's settings file as a link to a shared one
- **When** the person registers Dev PCs
- **Then** the shared file holds Dev PCs' entry and the link still leads to it

#### Scenario: Removing through a linked settings file writes its target and keeps the link

- **Given** a linked settings file with Dev PCs' entry in the shared one
- **When** the person removes Dev PCs
- **Then** the entry is gone from the shared file and the link still leads to it

#### Scenario: Registering through a link whose target is missing creates the target

- **Given** a link to a settings file that does not exist yet
- **When** the person registers Dev PCs
- **Then** that file exists with Dev PCs' entry and the link still leads to it

#### Scenario: A link to a share that cannot be reached is a failure and stays

- **Given** a link to a settings file on a share this PC cannot reach
- **When** Dev PCs reads, registers or removes its entry
- **Then** it reports a failure and the link stays

#### Scenario: A link to a drive that is not connected is a failure and stays

- **Given** a link to a settings file on a drive that is not connected
- **When** Dev PCs reads, registers or removes its entry
- **Then** it reports a failure and the link stays

### Requirement: A registration that no longer works is not shown as registered

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.DevPc.UnitTests.Mcp.DevPcsClaudeRegistrationTests.An_entry_for_another_port_reads_as_pointing_elsewhere_until_registered_again, integration:dotnet:Backlog.Modules.DevPc.UnitTests.Mcp.DevPcsClaudeRegistrationTests.A_registration_whose_token_is_gone_does_not_read_as_registered]
```

Dev PCs SHALL not read as registered with Claude when the entry names another port or the token is gone.

#### Scenario: An entry for another port reads as pointing elsewhere until registered again

- **Given** an entry that names another port
- **When** the person registers again
- **Then** Dev PCs reads as registered

#### Scenario: A registration whose token is gone does not read as registered

- **Given** a registration whose token file is gone
- **When** Settings reads it
- **Then** it does not read as registered
