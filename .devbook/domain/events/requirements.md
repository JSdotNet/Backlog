# Requirements

```meta
type: requirements
related: [.devbook/domain/events/features.md]
```

> What Events guarantees, one chapter per feature: one SHALL sentence per
> requirement, with the scenarios and tests that prove it.

## Events pane

```meta
type: requirements
related: [.devbook/domain/events/features.md#events-pane, .devbook/domain/events/domain.md#knowledge-event]
```

> What the person gets when they add an event, decide on it, and see where it is.

### Requirement: An event needs only a title

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Events.UnitTests.EventsScreenTests.A_title_alone_adds_a_spotted_event_and_opens_it, integration:dotnet:Backlog.Modules.Events.UnitTests.EventsScreenTests.A_blank_title_is_refused_in_the_modules_words_and_nothing_is_added, integration:dotnet:Backlog.Modules.Events.UnitTests.EventsPaneTests.A_title_alone_adds_one_spotted_event, integration:dotnet:Backlog.Modules.Events.UnitTests.EventsPaneTests.A_blank_title_is_refused_and_nothing_is_saved]
```

The system SHALL let the person add a knowledge event with a title alone, in the state Spotted.

#### Scenario: A quick entry

- **Given** the Events area is on
- **When** the person adds "dotNET Friday, 27 November" with no other field
- **Then** the pane lists a Spotted event with that title

### Requirement: An event moves forward and may skip states

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Events.UnitTests.EventsScreenTests.A_spotted_event_offers_every_later_state_and_skip_and_marked_going_offers_skip_but_no_way_back, integration:dotnet:Backlog.Modules.Events.UnitTests.EventsPaneDecideTests.A_spotted_event_marked_going_is_going, integration:dotnet:Backlog.Modules.Events.UnitTests.EventsPaneDecideTests.A_going_event_offers_no_way_back_and_refuses_one, integration:dotnet:Backlog.Modules.Events.UnitTests.EventsPaneDecideTests.A_harvested_event_moves_nowhere]
```

The system SHALL offer only the states after an event's current one, including states further on than the next.

#### Scenario: Straight to Going

- **Given** a Spotted event
- **When** the person marks it Going
- **Then** the event is Going

#### Scenario: No way back

- **Given** a Going event
- **When** the person opens its state choice
- **Then** Spotted and Considering are not offered

### Requirement: Skipping asks why

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Events.UnitTests.EventsScreenTests.Skip_asks_why_refuses_a_blank_reason_and_shows_the_reason_once_skipped, integration:dotnet:Backlog.Modules.Events.UnitTests.EventsPaneDecideTests.A_considering_event_skipped_with_a_reason_shows_the_reason, integration:dotnet:Backlog.Modules.Events.UnitTests.EventsPaneDecideTests.A_blank_skip_reason_is_refused, integration:dotnet:Backlog.Modules.Events.UnitTests.EventsPaneDecideTests.A_going_event_called_off_is_skipped_with_its_reason, integration:dotnet:Backlog.Modules.Events.UnitTests.EventsPaneDecideTests.An_attended_event_cannot_be_skipped]
```

The system SHALL skip a Spotted, Considering or Going event only with the reason the person gives, and show that reason on the event.

#### Scenario: Skipped with a reason

- **Given** a Considering event
- **When** the person skips it with the reason "Clashes with the release"
- **Then** the event is Skipped and shows "Clashes with the release"

#### Scenario: A conference called off

- **Given** a Going event
- **When** the person skips it with the reason "Cancelled by the organiser"
- **Then** no harvest task is filed after its end day

#### Scenario: An attended event cannot be skipped

- **Given** an Attended event
- **When** the person opens its state choice
- **Then** Skipped is not offered

### Requirement: An event added by mistake can be removed

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Events.UnitTests.EventsPaneRemoveTests.A_removed_event_leaves_the_list_and_no_longer_opens, integration:dotnet:Backlog.Modules.Events.UnitTests.EventsPaneRemoveTests.An_event_with_a_harvest_task_is_refused_and_kept, integration:dotnet:Backlog.Modules.Events.UnitTests.EventsScreenTests.Remove_asks_to_confirm_and_takes_the_event_off_the_list, integration:dotnet:Backlog.Modules.Events.UnitTests.EventsScreenTests.An_event_with_a_harvest_task_offers_no_remove, integration:dotnet:Backlog.Modules.Events.UnitTests.Storage.SqliteKnowledgeEventRepositoryTests.A_removed_event_is_neither_listed_nor_got, integration:dotnet:Backlog.Modules.Events.UnitTests.Storage.SqliteKnowledgeEventReplicaStoreTests.A_removed_event_is_still_offered_and_taken_as_removed, integration:dotnet:Backlog.Modules.Events.UnitTests.KnowledgeEventReplicationTests.A_removed_event_travels_marked_removed, integration:dotnet:Backlog.Mobile.UI.UnitTests.EventViewProjectionTests.A_removed_event_leaves_the_phone, integration:dotnet:Backlog.Modules.Events.UnitTests.EventsScreenTests.A_remove_refused_because_the_harvest_task_was_filed_meanwhile_says_why_and_keeps_the_event, integration:dotnet:Backlog.Modules.Events.UnitTests.EventsScreenTests.Text_still_waiting_is_written_before_a_remove, integration:dotnet:Backlog.Modules.Events.UnitTests.EventsScreenTests.An_event_removed_elsewhere_meanwhile_counts_as_removed, integration:dotnet:Backlog.Modules.Events.UnitTests.Storage.SqliteKnowledgeEventRepositoryTests.An_old_row_without_removed_reads_as_not_removed, integration:dotnet:Backlog.Modules.Events.UnitTests.Storage.SqliteKnowledgeEventRepositoryTests.Only_a_removed_event_is_known_as_removed, integration:dotnet:Backlog.Modules.Events.UnitTests.KnowledgeEventChangedTests.A_removal_is_announced_and_a_refused_one_is_not]
```

The system SHALL remove an event the person confirms removing, unless it holds a harvest task, from the pane, the Calendar and the phone on every device.

#### Scenario: A duplicate removed

- **Given** an Inbox item routed To Event twice
- **When** the person removes one of the two events and confirms
- **Then** the pane lists one

#### Scenario: An event with a harvest task stays

- **Given** a Going event whose harvest task was filed
- **When** the person opens it
- **Then** Remove is not offered

#### Scenario: Gone on every device

- **Given** an event a second desktop and the phone hold
- **When** the person removes it on one desktop
- **Then** after the next sync neither shows it

### Requirement: Removing an event leaves its tasks and notes

```meta
type: requirement
tests: integration:dotnet:Backlog.Modules.Events.UnitTests.EventsPaneRemoveTests.Removing_leaves_the_prep_task_in_tasks
```

The system SHALL leave the tasks and notes of a removed event where they are.

#### Scenario: Its tasks stay

- **Given** a Spotted event with the prep task "Book the hotel"
- **When** the person removes it
- **Then** the task is still in Tasks

### Requirement: A moved Brain note shows as missing

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Events.UnitTests.EventsScreenTests.A_linked_note_that_is_there_opens_in_the_devbook_and_a_moved_one_reads_missing, integration:dotnet:Backlog.Modules.Events.UnitTests.EventsPaneLinkTests.A_note_that_moved_shows_as_missing_with_the_title_it_had, integration:dotnet:Backlog.Modules.Brain.UnitTests.Storage.EventsBrainNotesTests.A_note_that_moved_is_left_out_though_the_database_still_names_it]
```

The system SHALL show a linked Brain note that is no longer at its path as missing.

#### Scenario: The note was moved

- **Given** an event linking the Brain note `areas/learning/techorama.md`
- **When** the note is moved to another folder and the person opens the event
- **Then** the link shows as missing

### Requirement: The pane is withdrawn while the area is off

```meta
type: requirement
tests: [integration:dotnet:Backlog.HostComposition.UnitTests.WebHarnessHostTests.The_desktop_harness_composes_the_events_pane_behind_its_switch_which_is_off, integration:dotnet:Backlog.Modules.Events.UnitTests.EventsScreenTests.Add_events_surface_registers_one_flagged_takeover_with_the_event_key_and_a_second_call_adds_nothing, integration:dotnet:Backlog.Desktop.UI.UnitTests.HomeDevbookPaneTests.With_events_off_the_header_has_no_events_button]
```

The system SHALL show no Events pane while the `events` flag is off.

#### Scenario: Area off

- **Given** the `events` flag is off
- **When** the person opens the desktop shell
- **Then** no Events pane is offered

### Requirement: There is one Events window

```meta
type: requirement
related: [.devbook/architecture/adr/0098-the-desktop-shell-stack-view-switch-and-windows.md#6-any-surface-pops-out-as-often-as-asked]
tests: [integration:dotnet:Backlog.Modules.Events.UnitTests.EventsScreenTests.Add_events_surface_registers_one_flagged_takeover_with_the_event_key_and_a_second_call_adds_nothing, integration:dotnet:Backlog.Desktop.UI.UnitTests.ShellWindowJumpsTests.Asked_for_again_without_an_event, integration:dotnet:Backlog.Desktop.UI.UnitTests.ShellWindowJumpsTests.Asked_for_again_on_an_event, integration:dotnet:Backlog.Desktop.UI.UnitTests.BrowserTabShellWindowsTests.Events_opens_in_its_one_named_tab]
```

The system SHALL bring the open Events window forward when Events is asked for again, on the event asked for when one is named and unchanged otherwise.

#### Scenario: Asked for again without an event

- **Given** the Events window open on "Techorama Belgium"
- **When** the person presses Events in the header
- **Then** the same window comes forward, still on "Techorama Belgium"

#### Scenario: Asked for again on an event

- **Given** the Events window open on "Techorama Belgium"
- **When** Events is asked for on "NDC Oslo"
- **Then** the same window comes forward on "NDC Oslo"
- **And** no second Events window opens

### Requirement: The Events button opens the Events window

```meta
type: requirement
related: [.devbook/domain/events/features.md#events-pane]
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.HomeDevbookPaneTests.Pressed_while_the_Events_window_is_open]
```

The system SHALL open the Events window, or bring it forward, when the person presses Events in the header, and leave the main window as it was.

#### Scenario: Pressed while the Events window is open

- **Given** the main window on the Board and the Events window open
- **When** the person presses Events
- **Then** the Events window comes forward
- **And** the main window still shows the Board

### Requirement: The Events button's tooltip says whether its window is open

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.HomeDevbookPaneTests.The_Events_window_opens, integration:dotnet:Backlog.Desktop.UI.UnitTests.HomeDevbookPaneTests.The_Events_window_closes]
```

The system SHALL read "Show the Events window" on the Events button while that window is open, and "Open Events" otherwise.

#### Scenario: The Events window opens

- **Given** no Events window is open
- **When** the Events window opens
- **Then** the button's tooltip reads "Show the Events window"

#### Scenario: The Events window closes

- **Given** the Events window is open
- **When** the person closes it
- **Then** the button's tooltip reads "Open Events"

### Requirement: The Events window stays on its event after a link

```meta
type: requirement
related: [.devbook/domain/events/requirements.md#requirement-a-linked-note-opens-where-it-lives]
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.ShellWindowJumpsTests.A_task_followed_from_an_event, integration:dotnet:Backlog.Desktop.UI.UnitTests.ShellWindowJumpsTests.A_Talk_note_followed_from_an_event, integration:dotnet:Backlog.Desktop.UI.UnitTests.ShellWindowJumpsTests.A_brain_note_opens_in_the_one_brain_window]
```

The system SHALL open a task or a Talk note followed from the Events window in the main window, and keep the Events window on its event.

#### Scenario: A task followed from an event

- **Given** the Events window on an event with the prep task "Book the train"
- **When** the person opens the task
- **Then** the main window comes forward on "Book the train"
- **And** the Events window still shows the event

#### Scenario: A Talk note followed from an event

- **Given** the Events window on an event linking the Talk note "Keynote: Aspire in production"
- **When** the person opens the note
- **Then** the main window comes forward with the Inbox on that note
- **And** the Events window still shows the event

### Requirement: A remembered Events screen opens the last main view

```meta
type: requirement
related: [.devbook/architecture/adr/0098-the-desktop-shell-stack-view-switch-and-windows.md#4-the-shells-choices-are-stored-as-surface-ids-and-older-names-still-read]
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.HomeWorkspaceSurfaceTests.Events_was_on_screen_last, integration:dotnet:Backlog.Desktop.UI.UnitTests.ShellNavigationStoreTests.An_events_surface_an_earlier_build_stored_reads_as_none]
```

The system SHALL reopen on the view last chosen, and report no error, when the last screen it stored is Events, which no longer shows in the main window.

#### Scenario: Events was on screen last

- **Given** an earlier Backlog was closed with Events over the Board
- **When** the app reopens
- **Then** the Board shows
- **And** no error is shown

### Requirement: An assistant opens the Events window on an event

```meta
type: requirement
related: [.devbook/architecture/adr/0098-the-desktop-shell-stack-view-switch-and-windows.md#10-the-surfaces-are-served-as-web-pages-opened-by-open_window-and-backlog]
tests: [seam:dotnet:Backlog.Infrastructure.Mcp.UnitTests.WindowToolsTests.An_event_is_named, seam:dotnet:Backlog.Infrastructure.Mcp.UnitTests.WindowToolsTests.An_event_is_named_for_another_surface]
```

The system SHALL open the Events window on the event an `open_window` call names, and refuse an event named for any other surface.

#### Scenario: An event is named

- **Given** the event "NDC Oslo"
- **When** an assistant calls `open_window` for Events with that event's id
- **Then** the Events window shows "NDC Oslo"

#### Scenario: An event is named for another surface

- **Given** the event "NDC Oslo"
- **When** an assistant calls `open_window` for Tasks with that event's id
- **Then** the call is refused as `window.event_not_accepted`
- **And** no window opens

### Requirement: An edit still waiting is saved when the app exits

```meta
type: requirement
related: [.devbook/architecture/06-runtime-view.md#main-window-close-hide-and-quit]
tests: [integration:dotnet:Backlog.Modules.Events.UnitTests.EventsScreenTests.Quitting_writes_the_text_and_the_address_still_being_typed, integration:dotnet:Backlog.HostComposition.UnitTests.SurfaceWindowPagesTests.Exit_right_after_typing]
```

The system SHALL save an event's edit that has not been written yet when the person exits Backlog with the Events window open.

#### Scenario: Exit right after typing

- **Given** the Events window on "Techorama Belgium"
- **When** the person changes the title to "Techorama 2027" and exits Backlog at once
- **Then** the event reads "Techorama 2027" when Backlog opens again

### Requirement: An assistant adds an event in one write

```meta
type: requirement
related: [.devbook/domain/events/features.md#add-an-event-over-mcp]
tests: [integration:dotnet:Backlog.Modules.Events.UnitTests.EventsPaneAddTests.A_title_alone_adds_one_spotted_event_with_no_dates_in_one_announced_save, integration:dotnet:Backlog.Modules.Events.UnitTests.EventsPaneAddTests.Every_field_is_set_in_one_save_with_typed_dates_and_reads_back, integration:dotnet:Backlog.Modules.Events.UnitTests.EventsPaneAddTests.An_end_before_the_start_is_refused_and_nothing_is_written, integration:dotnet:Backlog.Modules.Events.UnitTests.EventsPaneAddTests.A_time_with_no_offset_is_refused_and_nothing_is_written, integration:dotnet:Backlog.Modules.Events.UnitTests.EventsPaneAddTests.A_venue_and_online_together_are_refused_and_nothing_is_written, integration:dotnet:Backlog.Modules.Events.UnitTests.EventsPaneAddTests.A_negative_cost_or_one_with_no_currency_is_refused_and_nothing_is_written, integration:dotnet:Backlog.Modules.Events.UnitTests.EventsPaneAddTests.A_blank_title_is_refused_and_nothing_is_written, integration:dotnet:Backlog.Modules.Events.UnitTests.EventsPaneAddTests.A_series_named_in_another_casing_is_joined_and_none_is_started, integration:dotnet:Backlog.Modules.Events.UnitTests.EventsPaneAddTests.A_series_name_that_matches_none_starts_one_with_that_name_and_joins_it, integration:dotnet:Backlog.Modules.Events.UnitTests.EventsPaneAddTests.A_name_two_series_share_is_refused_and_nothing_is_written, unit:dotnet:Backlog.Modules.Events.UnitTests.Mcp.EventToolsTests.A_title_alone_is_one_request_with_nothing_else_and_answers_the_spotted_event, unit:dotnet:Backlog.Modules.Events.UnitTests.Mcp.EventToolsTests.Every_argument_maps_to_one_request_and_the_answer_carries_the_dates_as_iso_8601, unit:dotnet:Backlog.Modules.Events.UnitTests.Mcp.EventToolsTests.A_start_is_read_as_iso_8601, unit:dotnet:Backlog.Modules.Events.UnitTests.Mcp.EventToolsTests.A_date_that_is_not_iso_8601_is_refused_and_nothing_is_asked_of_the_pane, unit:dotnet:Backlog.Modules.Events.UnitTests.Mcp.EventToolsTests.An_unknown_ticket_word_is_refused_and_nothing_is_asked_of_the_pane, unit:dotnet:Backlog.Modules.Events.UnitTests.Mcp.EventToolsTests.A_refusal_from_the_module_reaches_the_caller_with_its_code]
```

The system SHALL add the event an assistant's `add_knowledge_event` call describes in one write, Spotted and with its dates from the source Typed, or write nothing when a rule refuses it.

#### Scenario: Techorama from a mail

- **Given** the `events` flag is on
- **When** an assistant calls `add_knowledge_event` with "Techorama Belgium 2027", the series "Techorama" and the start `2027-05-12`
- **Then** the pane lists it Spotted in Techorama from 12 May 2027, from the source Typed

#### Scenario: A refused rule writes nothing

- **Given** no series named "NDC"
- **When** an assistant adds an event in the series "NDC" whose end comes before its start
- **Then** neither the event nor the series "NDC" exists

#### Scenario: A refusal names its rule

- **Given** an event whose end comes before its start
- **When** an assistant adds it
- **Then** the call is refused with `events.knowledge-event.end-not-before-start`

#### Scenario: A series joined in another casing

- **Given** a series named "Techorama"
- **When** an assistant adds an event in the series "techorama"
- **Then** the event joins Techorama without a new series

#### Scenario: A name two series share

- **Given** two series named "dotNET Friday"
- **When** an assistant adds an event in the series "dotNET Friday"
- **Then** the call is refused with `event_series.ambiguous`

### Requirement: The MCP tool is withdrawn while the area is off

```meta
type: requirement
related: [.devbook/domain/events/context.md#events-area, .devbook/architecture/adr/0093-backlogs-mcp-server-hosting-telemetry-grants-and-scopes.md]
tests: [integration:dotnet:Backlog.HostComposition.UnitTests.McpEndpointGateTests.Tool_withdrawn, integration:dotnet:Backlog.HostComposition.UnitTests.McpEndpointGateTests.A_call_to_the_withdrawn_tool, unit:dotnet:Backlog.Infrastructure.Mcp.UnitTests.BacklogMcpToolsTests.The_events_tool_follows_the_events_switch_and_nothing_else]
```

The system SHALL leave `add_knowledge_event` out of the MCP server's tool list, and answer a call to it as an unknown tool, while the `events` flag is off.

#### Scenario: Tool withdrawn

- **Given** the `events` flag is off
- **When** an assistant lists the MCP server's tools
- **Then** the list does not name `add_knowledge_event`

#### Scenario: A call to the withdrawn tool

- **Given** the `events` flag is off
- **When** an assistant calls `add_knowledge_event`
- **Then** the call is answered `Unknown tool: 'add_knowledge_event'`

### Requirement: An open pane shows a change made elsewhere

```meta
type: requirement
related: [.devbook/architecture/08-crosscutting-concepts.md#change-notices]
tests: [integration:dotnet:Backlog.Modules.Events.UnitTests.EventsScreenTests.An_event_added_elsewhere_shows_in_the_open_list_without_a_reload, integration:dotnet:Backlog.Modules.Events.UnitTests.EventsScreenTests.A_change_elsewhere_to_the_open_event_shows_and_keeps_what_the_person_is_typing, integration:dotnet:Backlog.Modules.Events.UnitTests.EventsScreenTests.A_change_elsewhere_while_the_editor_has_a_write_out_reloads_the_list_and_is_kept_once_the_write_lands, integration:dotnet:Backlog.Modules.Events.UnitTests.EventsScreenTests.A_change_elsewhere_landing_while_the_editors_answer_is_out_is_read_once_the_answer_is_in, integration:dotnet:Backlog.Modules.Events.UnitTests.EventsScreenTests.A_change_elsewhere_skipped_during_a_write_that_is_refused_is_read_once_the_queue_is_empty, integration:dotnet:Backlog.Modules.Events.UnitTests.EventsPaneTests.A_save_made_through_another_pane_reaches_this_one_until_it_unsubscribes, integration:dotnet:Backlog.Modules.Events.UnitTests.EventsPaneTests.The_panes_own_saves_are_not_heard_back, integration:dotnet:Backlog.Modules.Events.UnitTests.EventsPaneTests.A_change_saved_elsewhere_while_a_prep_task_is_filed_is_kept, integration:dotnet:Backlog.HostComposition.UnitTests.McpServerCompositionTests.An_event_added_over_mcp_reaches_an_events_pane_open_in_another_scope, integration:dotnet:Backlog.HostComposition.UnitTests.MauiDesktopCompositionTests.The_maui_head_builds_the_events_tool_and_an_open_events_pane_hears_what_it_adds]
```

The system SHALL show an event added or changed outside an open Events pane in that pane without a reload by hand, and SHALL keep what the person is typing in it.

#### Scenario: Added over MCP while the pane is open

- **Given** the Events window open
- **When** an assistant adds "dotNET Friday, 27 November" over MCP
- **Then** the pane lists it as Spotted, without a reload by hand

#### Scenario: An edit in progress is kept

- **Given** the person typing a new title for a Spotted event open in the pane
- **When** the event is marked Considering in another window
- **Then** the title field keeps what the person typed

#### Scenario: A change elsewhere shows in the open event

- **Given** a Spotted event open in the pane
- **When** the event is marked Considering in another window
- **Then** the pane shows it Considering

### Requirement: The pane lists events by date, Upcoming then Past

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Events.UnitTests.EventsScreenTests.The_list_draws_events_by_date_upcoming_then_past_and_draws_no_empty_section, integration:dotnet:Backlog.Modules.Events.UnitTests.EventsScreenTests.With_no_events_the_pane_says_so_and_offers_to_add_one, integration:dotnet:Backlog.Modules.Events.UnitTests.EventsPaneListTests.Upcoming_lists_the_soonest_first_whatever_the_state_and_no_past_section_is_answered, integration:dotnet:Backlog.Modules.Events.UnitTests.EventsPaneListTests.The_undated_close_upcoming_and_past_lists_the_most_recent_first, integration:dotnet:Backlog.Modules.Events.UnitTests.EventsPaneListTests.With_only_past_events_no_upcoming_section_is_answered, integration:dotnet:Backlog.Modules.Events.UnitTests.EventsPaneListTests.An_event_still_running_today_is_upcoming_and_one_that_ended_yesterday_is_past, integration:dotnet:Backlog.Modules.Events.UnitTests.EventsPaneListTests.Past_lists_the_event_that_ended_last_first, integration:dotnet:Backlog.Modules.Events.UnitTests.EventsPaneListTests.A_skipped_event_keeps_its_date_section, integration:dotnet:Backlog.Modules.Events.UnitTests.EventPresentationTests.A_row_date_is_short_and_carries_its_year_only_outside_this_one]
```

The system SHALL list the events in two sections whatever their state, Upcoming with the events not yet over soonest first and then the undated ones, and Past with the rest most recent first, drawing no empty section.

#### Scenario: Soonest first, whatever the state

- **Given** the Going event "NDC Oslo" in June 2027 and the Spotted event "dotNET Friday" in November 2026
- **When** the person opens the Events pane on 24 November 2026
- **Then** Upcoming lists "dotNET Friday" before "NDC Oslo"

#### Scenario: No empty section

- **Given** only past events
- **When** the person opens the Events pane
- **Then** no Upcoming section is drawn

#### Scenario: Undated last

- **Given** an undated event "Azure Meetup" and an upcoming event "NDC Oslo" in June 2027
- **When** the person opens the Events pane
- **Then** "Azure Meetup" closes Upcoming with its date reading "No date"

#### Scenario: Past most recent first

- **Given** the Harvested events "Techorama 2025" in May 2025 and "dotNET Friday" in September 2026
- **When** the person opens the Events pane
- **Then** Past lists "dotNET Friday" before "Techorama 2025"

#### Scenario: A skipped event keeps its date

- **Given** a Skipped event "NDC London" in January 2027
- **When** the person opens the Events pane
- **Then** "NDC London" is listed under Upcoming by its date

#### Scenario: Still running today

- **Given** an event running from 23 to 25 November 2026
- **When** the person opens the Events pane on 24 November 2026
- **Then** the event is listed under Upcoming

#### Scenario: No events yet

- **Given** the person has no events
- **When** they open the Events pane
- **Then** the pane says there are no events yet and offers to add one

### Requirement: Upcoming events on the map are numbered in date order

```meta
type: requirement
related: [.devbook/domain/events/features.md#events-map, .devbook/domain/events/domain.md#map-number]
tests: [integration:dotnet:Backlog.Modules.Events.UnitTests.EventsPaneListTests.Upcoming_events_on_the_map_are_numbered_in_list_order, integration:dotnet:Backlog.Modules.Events.UnitTests.EventsPaneListTests.An_event_with_no_map_point_takes_no_number_and_the_next_one_on_the_map_follows_on, integration:dotnet:Backlog.Modules.Events.UnitTests.EventsPaneListTests.Past_and_skipped_events_on_the_map_are_unnumbered, integration:dotnet:Backlog.Modules.Events.UnitTests.EventsPaneListTests.An_upcoming_event_marked_attended_early_keeps_its_number, integration:dotnet:Backlog.Modules.Events.UnitTests.EventsScreenTests.Upcoming_events_on_the_map_are_numbered_in_date_order_on_rows_and_pins_and_past_ones_are_grey, integration:dotnet:Backlog.HostComposition.UnitTests.SurfaceWindowPagesTests.The_served_events_window_draws_the_map_with_its_numbered_pins]
```

The system SHALL number the upcoming events that have a map point and are not Skipped from 1 in list order, and show each number on both the event's row and its pin.

#### Scenario: Numbers follow the dates

- **Given** the upcoming events "dotNET Friday" in Utrecht, "Techorama Belgium" in Antwerp and "NDC Oslo" in Oslo, each with a map point
- **When** the person opens the Events pane
- **Then** their rows and pins read 1, 2 and 3 in that order

#### Scenario: An event off the map takes no number

- **Given** the upcoming online event "Build"
- **When** the person opens the Events pane
- **Then** "Build" has no number

#### Scenario: The next one on the map follows on

- **Given** the upcoming events "dotNET Friday" in Utrecht then the online "Build" then "NDC Oslo" in Oslo
- **When** the person opens the Events pane
- **Then** "NDC Oslo" is 2

#### Scenario: Past and skipped events are unnumbered

- **Given** a Harvested event "Techorama 2025" with a map point
- **When** the person opens the Events pane
- **Then** "Techorama 2025" has a grey pin with no number

#### Scenario: A skipped event has no pin

- **Given** a Skipped upcoming event "NDC London" with a map point
- **When** the person opens the Events pane
- **Then** "NDC London" has neither a number nor a pin

#### Scenario: Attended before its last day

- **Given** an event running from 23 to 25 November 2026 with a map point, marked Attended, on 24 November 2026
- **When** the person opens the Events pane
- **Then** it is listed under Upcoming with a number, in the grey tone

### Requirement: Picking a pin or a row selects the event in both

```meta
type: requirement
related: [.devbook/domain/events/features.md#events-map]
tests: [integration:dotnet:Backlog.Modules.Events.UnitTests.EventsScreenTests.Picking_a_pin_selects_its_row_and_opens_it_and_picking_a_row_presses_its_pin, integration:dotnet:Backlog.UI.Components.UnitTests.TileMapTests.Picking_a_pin_tells_the_host_which_mark]
```

The system SHALL select an event on the map and in the list together when the person picks its pin or its row, and open it in the editor.

#### Scenario: A pin picked

- **Given** the pin numbered 2 for "Techorama Belgium"
- **When** the person picks the pin
- **Then** the row "Techorama Belgium" is selected and the editor shows the event

#### Scenario: A row picked

- **Given** the row "NDC Oslo", numbered 3
- **When** the person picks the row
- **Then** pin 3 is selected and the editor shows the event

### Requirement: A numbered event out of view shows on the map's edge

```meta
type: requirement
related: [.devbook/domain/events/features.md#events-map]
tests: [integration:dotnet:Backlog.Modules.Events.UnitTests.EventsScreenTests.A_numbered_event_out_of_view_is_a_pill_on_the_edge_its_hint_says_so_and_the_pill_selects_it, integration:dotnet:Backlog.UI.Components.UnitTests.TileMapTests.A_numbered_mark_out_of_view_is_a_pill_on_its_edge_and_an_unnumbered_one_is_nothing, integration:dotnet:Backlog.UI.Components.UnitTests.TileMapTests.Picking_a_pill_brings_its_mark_into_view_and_selects_it]
```

The system SHALL show each numbered event whose map point is out of view as a pill with its number on the map's nearest edge, and bring it into view and select it when the pill is picked.

#### Scenario: Oslo out of view

- **Given** "NDC Oslo" numbered 3 on a map zoomed on Belgium
- **When** the person looks at the map
- **Then** a pill numbered 3 sits on the map's top edge

#### Scenario: The pill picked

- **Given** the pill numbered 3 on the map's edge
- **When** the person picks it
- **Then** the map shows pin 3

#### Scenario: The pill selects its event

- **Given** the pill numbered 3 for "NDC Oslo" on the map's edge
- **When** the person picks it
- **Then** "NDC Oslo" is selected in the list and the editor

### Requirement: An event off the map says why

```meta
type: requirement
related: [.devbook/domain/events/features.md#events-map, .devbook/domain/events/domain.md#not-on-the-map]
tests: [integration:dotnet:Backlog.Modules.Events.UnitTests.EventsScreenTests.An_event_off_the_map_says_why_on_its_row_and_gets_no_number, integration:dotnet:Backlog.Modules.Events.UnitTests.EventPresentationTests.The_place_line_says_why_an_event_is_not_on_the_map_in_four_words]
```

The system SHALL mark an event's row with why it has no pin: online, no venue yet while it has no address, an address the geocoder could not find, or an address not looked up yet.

#### Scenario: Online

- **Given** the online event "Build"
- **When** the person opens the Events pane
- **Then** its row reads "Online · not on the map"

#### Scenario: No venue yet

- **Given** a Spotted event "dotNET Friday" with no place
- **When** the person opens the Events pane
- **Then** its row reads "No venue yet · not on the map"

#### Scenario: A venue name with no address

- **Given** an event with the venue name "Jaarbeurs" and no address
- **When** the person opens the Events pane
- **Then** its row reads "No venue yet · not on the map"

#### Scenario: Address not found

- **Given** an event whose saved address "Nowherestraat 1, Nergenshuizen" geocoding could not place
- **When** the person opens the Events pane
- **Then** its row reads "Address not found · not on the map"

#### Scenario: Address not looked up yet

- **Given** an event whose address "Groenendaallaan 394, 2030 Antwerpen, Belgium" was saved while the desktop was offline
- **When** the person opens the Events pane
- **Then** its row reads "Address not looked up yet · not on the map"

### Requirement: The venue field says where the event is on the map

```meta
type: requirement
related: [.devbook/domain/events/features.md#events-map]
tests: [integration:dotnet:Backlog.Modules.Events.UnitTests.EventPresentationTests.The_venue_hint_says_the_number_or_why_the_event_is_not_on_the_map, integration:dotnet:Backlog.Modules.Events.UnitTests.EventsScreenTests.An_online_event_offers_no_address_and_its_hint_says_it_is_not_on_the_map, integration:dotnet:Backlog.Modules.Events.UnitTests.EventsScreenTests.A_numbered_event_out_of_view_is_a_pill_on_the_edge_its_hint_says_so_and_the_pill_selects_it, integration:dotnet:Backlog.Modules.Events.UnitTests.EventsScreenTests.A_past_event_on_the_map_reads_in_grey_and_a_skipped_one_says_it_is_not_on_the_map, integration:dotnet:Backlog.Modules.Events.UnitTests.EventsScreenTests.An_address_save_lands_at_once_and_the_hint_says_it_is_being_looked_up_until_the_answer]
```

The system SHALL show under the editor's venue field whether the event is on the map, as its number or in grey, whether its address is being looked up, or why it is not on the map.

#### Scenario: On the map

- **Given** "Techorama Belgium" numbered 2 and in the map's view
- **When** the person opens it in the editor
- **Then** the venue field reads "On the map as 2."

#### Scenario: Out of view

- **Given** "NDC Oslo" numbered 3, outside the map's view
- **When** the person opens it in the editor
- **Then** the venue field reads "Outside the map's view."

#### Scenario: A past event on the map

- **Given** the Harvested event "Techorama 2025" with a map point
- **When** the person opens it in the editor
- **Then** the venue field reads "On the map, in grey."

#### Scenario: A skipped event

- **Given** the Skipped event "NDC London" with a map point
- **When** the person opens it in the editor
- **Then** the venue field reads "Skipped: not on the map."

#### Scenario: Being looked up

- **Given** "Techorama Belgium" open in the editor
- **When** the person saves the address "Groenendaallaan 394, 2030 Antwerpen, Belgium"
- **Then** the venue field reads "Looking up the address…" until the geocoder answers

#### Scenario: Online

- **Given** the online event "Build"
- **When** the person opens it in the editor
- **Then** the venue field reads "Online: not on the map."

#### Scenario: No address

- **Given** an event with the venue name "Jaarbeurs" and no address
- **When** the person opens it in the editor
- **Then** the venue field reads "Add an address to put it on the map."

#### Scenario: Address not found

- **Given** an event whose address geocoding could not place
- **When** the person opens it in the editor
- **Then** the venue field reads "Address not found: check it."

#### Scenario: Address not looked up yet

- **Given** an event whose address was saved while the desktop had no map key
- **When** the person opens it in the editor
- **Then** the venue field says the address is not looked up yet

### Requirement: An address is geocoded once, when it is saved

```meta
type: requirement
related: [.devbook/domain/events/features.md#events-map, .devbook/domain/events/domain.md#place, .devbook/architecture/adr/0101-events-its-own-context-and-its-map.md]
tests: [integration:dotnet:Backlog.Modules.Events.UnitTests.EventsPaneLookupTests.A_new_address_is_sent_once_and_its_point_kept, integration:dotnet:Backlog.Modules.Events.UnitTests.EventsPaneLookupTests.A_changed_address_is_sent_and_moves_the_point, integration:dotnet:Backlog.Modules.Events.UnitTests.EventsPaneLookupTests.An_unchanged_address_is_not_sent_again_and_keeps_its_point, integration:dotnet:Backlog.Modules.Events.UnitTests.EventsPaneLookupTests.An_address_saved_with_no_answer_back_is_kept_not_looked_up_yet, integration:dotnet:Backlog.Modules.Events.UnitTests.EventsPaneLookupTests.The_next_save_of_a_place_not_looked_up_yet_sends_it_again, integration:dotnet:Backlog.Modules.Events.UnitTests.EventsPaneLookupTests.Look_up_now_sends_an_address_not_looked_up_yet, integration:dotnet:Backlog.Modules.Events.UnitTests.EventsPaneLookupTests.Look_up_now_sends_an_address_not_found_again, integration:dotnet:Backlog.Modules.Events.UnitTests.EventsScreenTests.An_address_typed_part_by_part_is_saved_and_looked_up_once_when_the_focus_leaves_its_fields]
```

The system SHALL geocode an event's address only when it is saved new or changed or Look up now is picked, storing the point found or none, and keep one it could not look up as not looked up yet.

#### Scenario: A new address placed

- **Given** "Techorama Belgium" with no address
- **When** the person saves the address "Groenendaallaan 394, 2030 Antwerpen, Belgium"
- **Then** the map shows the event's pin at the point geocoding found

#### Scenario: A changed address moves the pin

- **Given** "Techorama Belgium" with a point in Antwerp
- **When** the person changes the town to "Brussel" and saves
- **Then** the event's pin moves to the new point

#### Scenario: Drawing sends nothing

- **Given** ten events with saved addresses
- **When** the person opens, pans and zooms the map
- **Then** no address is sent to the geocoder

#### Scenario: An unchanged address is not looked up again

- **Given** "Techorama Belgium" with an address and its point
- **When** the person changes the event's title and saves
- **Then** the address is not sent to the geocoder

#### Scenario: An address saved offline waits for the next save

- **Given** the desktop has no connection
- **When** the person saves "Techorama Belgium" with an address
- **Then** its address is not looked up yet rather than not found

#### Scenario: Nothing looks it up in the background

- **Given** an address saved while the desktop had no connection
- **When** the connection returns
- **Then** nothing sends the address until the next save or Look up now

### Requirement: Look up now says when nothing was looked up

```meta
type: requirement
related: [.devbook/domain/events/features.md#events-map, .devbook/domain/events/domain.md#address-lookup]
tests: [integration:dotnet:Backlog.Modules.Events.UnitTests.EventsScreenTests.Look_up_now_that_gets_no_answer_says_nothing_was_looked_up_and_keeps_the_address_not_found, integration:dotnet:Backlog.Modules.Events.UnitTests.EventsPaneLookupTests.Look_up_now_that_gets_no_answer_says_so_and_keeps_the_address_not_found]
```

The system SHALL tell the person when Look up now gets no answer from the geocoder, and keep the address's lookup as it was.

#### Scenario: The map service out of reach

- **Given** an address that reads Address not found while the geocoder cannot be reached
- **When** the person picks Look up now
- **Then** the editor reads "Nothing was looked up: the map service could not be reached. Try again later."

#### Scenario: The lookup is kept

- **Given** an address that reads Address not found while the geocoder cannot be reached
- **When** the person picks Look up now
- **Then** the address still reads Address not found

### Requirement: The map says when it has no key

```meta
type: requirement
related: [.devbook/domain/events/features.md#events-map, .devbook/architecture/adr/0101-events-its-own-context-and-its-map.md]
tests: [integration:dotnet:Backlog.Modules.Events.UnitTests.EventsScreenTests.With_no_map_key_the_map_says_so_offers_settings_and_sends_nothing_and_the_list_still_opens_events, integration:dotnet:Backlog.Modules.Events.UnitTests.EventsScreenTests.A_map_key_saved_or_cleared_in_another_window_shows_or_hides_the_map_of_an_open_pane, integration:dotnet:Backlog.UI.Components.UnitTests.TileMapTests.With_no_tile_source_the_map_says_so_and_loads_nothing, integration:dotnet:Backlog.UI.Components.UnitTests.TileMapTests.The_missing_source_note_offers_the_hosts_way_to_fix_it, integration:dotnet:Backlog.HostComposition.UnitTests.SurfaceWindowPagesTests.The_served_events_window_says_when_the_map_has_no_key]
```

The system SHALL show a note offering Settings in place of the map while no map key is saved, and keep the list and the editor working.

#### Scenario: No map key

- **Given** no Azure Maps key is saved
- **When** the person opens the Events pane
- **Then** the map area reads "The map needs an Azure Maps key."

#### Scenario: No map key offers Settings

- **Given** no Azure Maps key is saved
- **When** the person opens the Events pane
- **Then** the map area offers "Open Settings"

#### Scenario: The list still opens events

- **Given** no Azure Maps key is saved
- **When** the person picks a row in the Events pane
- **Then** the editor opens the event

### Requirement: The map says when it is offline

```meta
type: requirement
related: [.devbook/domain/events/features.md#events-map, .devbook/architecture/adr/0101-events-its-own-context-and-its-map.md]
tests: [integration:dotnet:Backlog.Modules.Events.UnitTests.EventsScreenTests.With_tiles_out_of_reach_the_map_shows_the_offline_note_and_the_list_keeps_its_numbers_and_opens_events, integration:dotnet:Backlog.UI.Components.UnitTests.TileMapTests.Tiles_that_cannot_be_reached_show_the_offline_note_in_place_of_the_marks]
```

The system SHALL show an offline note in place of the map while the map tiles cannot be reached, and keep the list and the editor working.

#### Scenario: No connection

- **Given** the desktop has no connection
- **When** the person opens the Events pane
- **Then** the map area reads "The map needs a connection."

#### Scenario: The list keeps its numbers

- **Given** the desktop has no connection
- **When** the person opens the Events pane
- **Then** the list shows every event with its number

### Requirement: The map's place in the pane lasts for the session

```meta
type: requirement
related: [.devbook/domain/events/features.md#events-map]
tests: [integration:dotnet:Backlog.Modules.Events.UnitTests.EventsScreenTests.Hide_map_gives_the_list_the_whole_column_and_show_map_brings_it_back_resizable, integration:dotnet:Backlog.Modules.Events.UnitTests.EventsScreenTests.The_map_hidden_and_its_height_stay_for_the_session_when_the_pane_opens_again]
```

The system SHALL let the person hide the map and resize it against the list, and keep whether it shows, its height and its zoom for the session only.

#### Scenario: Hide map gives the list the whole column and show map brings it back resizable

- **Given** the Events pane with the map above the list
- **When** the person hides the map
- **Then** the list takes the whole column
- **And** Show map brings the map back, resizable

#### Scenario: The map hidden and its height stay for the session when the pane opens again

- **Given** the person grew the map before hiding it
- **When** the Events pane opens again in the same session
- **Then** the map is hidden
- **And** Show map brings it back at the height the person gave it

### Requirement: Emptying a cost's currency keeps the cost

```meta
type: requirement
related: [.devbook/domain/events/features.md#deciding-on-an-event, .devbook/domain/events/domain.invariants.md#invariant-a-cost-is-not-negative-and-names-its-currency]
tests: integration:dotnet:Backlog.Modules.Events.UnitTests.EventsScreenTests.Emptying_the_currency_of_a_saved_cost_keeps_the_cost_and_says_a_currency_is_needed
```

The system SHALL keep a saved cost as it was, and say a currency is needed, when the person empties its currency in the editor.

#### Scenario: Emptying the currency of a saved cost keeps the cost and says a currency is needed

- **Given** "Techorama Belgium" with the saved cost 749 EUR
- **When** the person empties the currency field
- **Then** the event keeps the cost 749 EUR
- **And** the field says a currency is needed

### Requirement: A linked note opens where it lives

```meta
type: requirement
related: [.devbook/domain/events/features.md#linking-notes, .devbook/domain/events/domain.md#note-link]
tests: [integration:dotnet:Backlog.Modules.Events.UnitTests.EventsScreenTests.A_talk_note_opens_the_inbox_on_that_note, integration:dotnet:Backlog.Modules.Events.UnitTests.EventsScreenTests.A_talk_note_offers_no_jump_while_no_inbox_surface_is_registered, integration:dotnet:Backlog.Desktop.UI.UnitTests.ShellWindowJumpsTests.A_brain_note_opens_in_the_one_brain_window, integration:dotnet:Backlog.Desktop.UI.UnitTests.ShellWindowJumpsTests.A_Talk_note_followed_from_an_event]
```

The system SHALL open a linked Brain note in the Brain window, and a linked Talk note in the Inbox on that note when the host has an Inbox.

#### Scenario: A Brain note opens in the Brain window

- **Given** an event linking the Brain note "Techorama takeaways"
- **When** the person opens the link
- **Then** the Brain window shows "Techorama takeaways"

#### Scenario: A talk note opens the inbox on that note

- **Given** an event linking the Talk note "Keynote: Aspire in production"
- **When** the person opens the link
- **Then** the Inbox opens on that note, in the list it is filed in

#### Scenario: A talk note offers no jump while no inbox surface is registered

- **Given** a host with no Inbox
- **When** the person opens an event linking the Talk note "Keynote: Aspire in production"
- **Then** the note shows by its title with no jump

### Requirement: The note picker narrows to what is typed

```meta
type: requirement
related: [.devbook/domain/events/features.md#linking-notes]
tests: integration:dotnet:Backlog.Modules.Events.UnitTests.EventsScreenTests.The_note_picker_narrows_its_list_to_the_notes_matching_what_is_typed
```

The system SHALL narrow the note picker's list to the notes whose title or path holds what the person types, whatever its case.

#### Scenario: The note picker narrows its list to the notes matching what is typed

- **Given** the Brain notes "Aspire takeaways", "Techorama notes" and "NDC Oslo"
- **When** the person types "TECHO" in the note picker
- **Then** the picker lists "Techorama notes" alone

## To Event route

```meta
type: requirements
related: [.devbook/domain/events/features.md#to-event-route]
```

> What an Inbox item routed To Event becomes.

### Requirement: A routed item becomes a Spotted event

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Events.UnitTests.SpotKnowledgeEventTests.A_routed_item_becomes_a_Spotted_event_with_its_title_and_link, seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxToEventTests.To_Event_in_triage_routes_the_item_says_so_and_moves_on]
```

The system SHALL turn an Inbox item routed To Event into a Spotted knowledge event with the item's title and link.

#### Scenario: An event page routed

- **Given** an Inbox item "Techorama Netherlands 2026" with a link to its page
- **When** the person routes it To Event
- **Then** a Spotted event "Techorama Netherlands 2026" with that link exists

#### Scenario: The item leaves the queue

- **Given** an Inbox item in triage
- **When** the person routes it To Event
- **Then** the item leaves the queue

### Requirement: Found dates travel with the item

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Events.UnitTests.SpotKnowledgeEventTests.Dates_read_from_the_page_travel_with_the_date_source_Event_page, seam:dotnet:Backlog.Modules.Events.UnitTests.SpotKnowledgeEventTests.A_multi_day_edition_keeps_its_end, unit:dotnet:Backlog.Modules.Capture.UnitTests.InboxCaptureDeliveryTests.An_event_page_captures_facts_travel_to_the_intake, seam:dotnet:Backlog.Modules.Inbox.UnitTests.RouteToEventTests.An_event_page_capture_keeps_its_facts_on_the_item]
```

The system SHALL give the event the dates and place its capture found, with the date source Event page.

#### Scenario: Dates read from the page

- **Given** an Inbox item whose capture found 27 November 2026 from 16:30 `+01:00` in Nieuwegein
- **When** the person routes it To Event
- **Then** the event starts on 27 November 2026 at 16:30 `+01:00` in Nieuwegein, from the event page

### Requirement: An item without dates still arrives

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Events.UnitTests.SpotKnowledgeEventTests.An_item_without_dates_still_arrives_with_none, seam:dotnet:Backlog.Modules.Inbox.UnitTests.RouteToEventTests.An_item_with_no_facts_still_routes]
```

The system SHALL create the event without dates when the capture found none.

#### Scenario: No date found

- **Given** an Inbox item whose capture found no date
- **When** the person routes it To Event
- **Then** a Spotted event with no dates and no date source exists

### Requirement: A found date that breaks a rule does not stop the route

```meta
type: requirement
related: [.devbook/domain/events/domain.invariants.md#invariant-the-end-is-not-before-the-start, .devbook/domain/events/domain.invariants.md#invariant-a-time-carries-its-utc-offset]
tests: [seam:dotnet:Backlog.Modules.Events.UnitTests.SpotKnowledgeEventTests.An_end_before_the_start_is_dropped_and_the_start_kept, seam:dotnet:Backlog.Modules.Events.UnitTests.SpotKnowledgeEventTests.A_start_with_a_time_and_no_offset_keeps_its_day_alone]
```

The system SHALL make the event from a routed item whose found end comes before its start by dropping the end, and from one whose found time has no offset by keeping its day alone.

#### Scenario: An end before the start is dropped and the start kept

- **Given** an Inbox item whose capture found a start on 28 October 2026 and an end on 26 October 2026
- **When** the person routes it To Event
- **Then** the event starts on 28 October 2026
- **And** it has no end

#### Scenario: A start with a time and no offset keeps its day alone

- **Given** an Inbox item whose capture found 26 October 2026 at 09:00 with no offset
- **When** the person routes it To Event
- **Then** the event starts on 26 October 2026 with no time

## Prep tasks

```meta
type: requirements
related: [.devbook/domain/events/features.md#prep-tasks]
```

> What a task filed from an event, or linked to one, is born with.

### Requirement: A prep task files under the Brain

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Events.UnitTests.EventsScreenTests.Add_prep_task_files_the_title_alone_and_lists_it_with_its_status, integration:dotnet:Backlog.Modules.Events.UnitTests.EventsPaneLinkTests.A_prep_task_is_filed_with_its_title_alone_and_listed_by_id_with_its_status, integration:dotnet:Backlog.Modules.Events.UnitTests.EventsPaneLinkTests.A_refused_filing_links_nothing, integration:dotnet:Backlog.Modules.Events.UnitTests.FileSystem.EventsTaskTargetTests.Filing_appends_after_the_backlog_with_no_repository_and_answers_the_id]
```

The system SHALL file a prep task created from an event with no repository, and link it to the event by its id.

#### Scenario: Book the hotel

- **Given** a Going event "Techorama Belgium"
- **When** the person creates the prep task "Book hotel in Antwerp" from it
- **Then** the event lists it as a prep task

#### Scenario: Filed under the Brain

- **Given** a Going event "Techorama Belgium"
- **When** the person creates the prep task "Book hotel in Antwerp" from it
- **Then** the task is listed under the Brain scope

### Requirement: A task does not show its event

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Events.UnitTests.FileSystem.EventsTaskTargetTests.A_prep_task_parses_back_to_its_title_alone, integration:dotnet:Backlog.Modules.Events.UnitTests.FileSystem.EventsTaskTargetTests.Nothing_a_title_holds_becomes_structure]
```

The system SHALL leave every task linked to an event without a field, tag or link that names the event.

#### Scenario: The task reads as any other

- **Given** a prep task filed from an event
- **When** the person opens the task in Tasks
- **Then** nothing on it names the event

### Requirement: An existing task can be linked

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Events.UnitTests.EventsPaneLinkTests.An_existing_task_is_linked_by_its_id_and_nothing_is_written_to_it, integration:dotnet:Backlog.Modules.Events.UnitTests.EventsPaneLinkTests.A_task_this_backlog_does_not_hold_is_refused_in_words, integration:dotnet:Backlog.Modules.Events.UnitTests.EventsScreenTests.Link_task_refuses_an_id_this_backlog_does_not_hold_in_words]
```

The system SHALL let the person link an existing task to an event by its id, leaving the task unchanged.

#### Scenario: Link the budget question

- **Given** a task "Ask about training budget" and a Considering event
- **When** the person links the task to the event
- **Then** the event lists the task

#### Scenario: The linked task is unchanged

- **Given** a task "Ask about training budget" and a Considering event
- **When** the person links the task to the event
- **Then** the task is unchanged

#### Scenario: An unknown id is refused

- **Given** no task with that id in this backlog
- **When** the person links the id to an event
- **Then** the pane says "No task with that id in this backlog"

### Requirement: The event lists its tasks with their status

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Events.UnitTests.EventsScreenTests.A_linked_task_this_backlog_no_longer_holds_reads_not_in_this_backlog, integration:dotnet:Backlog.Modules.Events.UnitTests.EventsScreenTests.A_task_changing_underneath_reads_the_open_events_chips_again, integration:dotnet:Backlog.Modules.Events.UnitTests.EventsPaneLinkTests.A_linked_task_this_backlog_no_longer_holds_reads_as_not_in_this_backlog, integration:dotnet:Backlog.Modules.Events.UnitTests.FileSystem.EventsTaskTargetTests.A_lookup_answers_the_held_tasks_with_their_status_in_words]
```

The system SHALL list each task linked to an event with its title and status, and a task this backlog does not hold as not in this backlog.

#### Scenario: A task no longer held

- **Given** an event linking a task this backlog no longer holds
- **When** the person opens the event
- **Then** the task reads as not in this backlog

#### Scenario: A task changed elsewhere

- **Given** an open event listing the task "Book hotel in Antwerp" as Draft
- **When** the task is marked Done in Tasks
- **Then** the event lists the task as Done

## Harvest task

```meta
type: requirements
related: [.devbook/domain/events/features.md#harvest-task, .devbook/domain/events/domain.md#harvest-task-policy]
```

> What the Harvest Task Policy promises, proved `integration` because no user triggers it.

### Requirement: A harvest task is filed the day after

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Events.UnitTests.HarvestTaskPolicyTests.A_going_event_gets_its_harvest_task_the_day_after_it_ends, integration:dotnet:Backlog.Modules.Events.UnitTests.HarvestTaskPolicyTests.A_going_event_is_not_due_on_its_last_day, integration:dotnet:Backlog.Modules.Events.UnitTests.HarvestTaskWorkerTests.A_due_event_is_harvested_shortly_after_the_app_starts, integration:dotnet:Backlog.Modules.Events.UnitTests.HarvestTaskWorkerTests.An_event_ending_today_is_harvested_once_the_local_day_turns]
```

The system SHALL file a task titled `Harvest <event title>` with no repository on the first local day after a Going event's end date, and link it to the event as its harvest task.

#### Scenario: The day after Techorama

- **Given** a Going event "Techorama Belgium" that ends on 14 May
- **When** a desktop starts its local day on 15 May
- **Then** the task "Harvest Techorama Belgium" exists under the Brain scope, linked to the event as its harvest task

#### Scenario: Not on the last day

- **Given** a Going event that ends today
- **When** the desktop checks during the day
- **Then** no harvest task is filed

### Requirement: One harvest task per event

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Events.UnitTests.HarvestTaskPolicyTests.A_second_check_files_no_second_harvest_task, integration:dotnet:Backlog.Modules.Events.UnitTests.HarvestTaskPolicyTests.An_event_already_holding_a_harvest_task_gets_none_filed, integration:dotnet:Backlog.Modules.Events.UnitTests.HarvestTaskPolicyTests.Two_desktops_file_one_harvest_task_between_them]
```

The system SHALL file at most one harvest task per event, however many of the person's desktops see its end day pass.

#### Scenario: Two desktops

- **Given** two desktops that both run the morning after a Going event's end day
- **When** both have synced
- **Then** exactly one harvest task exists for the event

### Requirement: Harvested completes the harvest task

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Events.UnitTests.HarvestTaskPolicyTests.Marking_the_event_harvested_completes_its_open_harvest_task, integration:dotnet:Backlog.Modules.Events.UnitTests.HarvestTaskPolicyTests.A_finished_harvest_task_is_left_as_it_is, integration:dotnet:Backlog.Modules.Events.UnitTests.FileSystem.EventsTaskTargetTests.Completing_an_open_task_marks_it_done_where_it_stands, integration:dotnet:Backlog.Modules.Events.UnitTests.FileSystem.EventsTaskTargetTests.Completing_an_open_task_ticks_it_off_today_with_its_steps, integration:dotnet:Backlog.Modules.Events.UnitTests.FileSystem.EventsTaskTargetTests.Completing_a_finished_task_leaves_it_as_it_is]
```

The system SHALL complete an event's harvest task when the event is marked Harvested, if the task is still open.

#### Scenario: Takeaways written

- **Given** an Attended event whose harvest task is open
- **When** the person marks the event Harvested
- **Then** the harvest task is Done

#### Scenario: The task was already finished

- **Given** an Attended event whose harvest task is already Done
- **When** the person marks the event Harvested
- **Then** the task is unchanged

### Requirement: Harvested files the Talk notes into the Brain

```meta
type: requirement
related: [.devbook/architecture/adr/0085-solution-structure-modules-use-case-files-and-contracts.md, .devbook/architecture/adr/0100-inbox-capture-and-clarify.md]
tests: [integration:dotnet:Backlog.Modules.Events.UnitTests.HarvestTalkNotesTests.Each_talk_note_is_written_into_the_brains_inbox_with_its_words_unchanged, integration:dotnet:Backlog.Modules.Events.UnitTests.HarvestTalkNotesTests.The_talk_link_becomes_a_brain_link_to_that_path_in_its_place, integration:dotnet:Backlog.Modules.Events.UnitTests.HarvestTalkNotesTests.The_inbox_note_is_archived_once_the_brain_link_is_saved, integration:dotnet:Backlog.Modules.Events.UnitTests.HarvestTalkNotesTests.A_brain_path_filed_away_later_shows_as_missing, integration:dotnet:Backlog.Desktop.UI.UnitTests.EventsTalkNotesOverSqliteTests.A_talk_note_is_written_into_the_brains_inbox_with_its_words_unchanged_and_then_archived, integration:dotnet:Backlog.Desktop.UI.UnitTests.EventsTalkNotesOverSqliteTests.A_talk_note_with_a_photo_stays_in_the_inbox_with_it]
```

The system SHALL, when an event is marked Harvested, write each open Talk note it links with no files attached into the Brain's inbox unchanged, link the event to it by its Brain path, and archive the Inbox note.

#### Scenario: The keynote's notes move

- **Given** a Brain set and an Attended event linking the Talk note "Keynote: Aspire in production"
- **When** the person marks the event Harvested
- **Then** the Brain's inbox holds a note "Keynote: Aspire in production" with the Talk note's words

#### Scenario: The event links the Brain note

- **Given** a Brain set and an Attended event linking the Talk note "Keynote: Aspire in production"
- **When** the person marks the event Harvested
- **Then** the event links that note by its Brain path, where the Talk note was

#### Scenario: The Talk note is archived

- **Given** a Brain set and an Attended event linking the Talk note "Keynote: Aspire in production"
- **When** the person marks the event Harvested
- **Then** the Talk note is archived in the Inbox

#### Scenario: Filed away later

- **Given** a harvested event whose Talk note was filed into the Brain's inbox
- **When** `tend-brain` files that note away to another folder
- **Then** the pane shows the link as missing

### Requirement: Harvested with no Brain set leaves the Talk notes

```meta
type: requirement
related: [.devbook/domain/events/requirements.md#requirement-harvested-files-the-talk-notes-into-the-brain]
tests: [integration:dotnet:Backlog.Modules.Events.UnitTests.HarvestTalkNotesTests.With_no_brain_set_the_talk_note_and_its_link_stay, integration:dotnet:Backlog.Desktop.UI.UnitTests.EventsTalkNotesOverSqliteTests.With_no_brain_set_the_talk_note_stays_in_the_inbox]
```

The system SHALL leave each Talk note and its link as they are when an event is marked Harvested while no Brain is set.

#### Scenario: No Brain set

- **Given** no Brain set and an Attended event linking a Talk note
- **When** the person marks the event Harvested
- **Then** the Talk note stays in the Inbox and the event still links it

### Requirement: Finishing the task leaves the event

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Events.UnitTests.HarvestTaskPolicyTests.Finishing_the_harvest_task_in_tasks_leaves_the_event_going]
```

The system SHALL leave an event's state unchanged when its harvest task is completed in Tasks.

#### Scenario: Done in Tasks

- **Given** a Going event with an open harvest task
- **When** the person marks the task Done in Tasks
- **Then** the event is still Going

### Requirement: The harvest raises no notification

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Events.UnitTests.HarvestTaskPolicyTests.Filing_and_completing_a_harvest_task_raises_no_notification]
```

The system SHALL raise no notification when it files or completes a harvest task.

#### Scenario: Filed quietly

- **Given** a Going event whose end day has passed
- **When** the harvest task is filed
- **Then** the notification centre holds nothing about it

## Events on the Calendar

```meta
type: requirements
related: [.devbook/domain/events/features.md#events-on-the-calendar]
```

> What the Calendar's events layer shows, and what it leaves alone.

### Requirement: Decided events span their days

```meta
type: requirement
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.CalendarGridEventsTests.A_three_day_conference_is_a_filled_bar_across_its_days_named_by_title_state_and_place, seam:dotnet:Backlog.Desktop.UI.UnitTests.CalendarGridEventsTests.An_event_still_being_weighed_up_is_dashed_and_a_decided_one_is_filled, seam:dotnet:Backlog.Modules.Events.UnitTests.KnowledgeEventReaderTests.Only_decided_events_are_read_in_the_order_they_were_saved, seam:dotnet:Backlog.Desktop.UI.UnitTests.CalendarSurfaceTests.The_events_and_their_key_dates_are_drawn_from_the_port_once_the_box_is_ticked]
```

The system SHALL draw each Considering, Going, Attended and Harvested event with dates across its days on the Calendar while Show events is on.

#### Scenario: A three-day conference

- **Given** a Going event from 12 to 14 May with Show events on
- **When** the person opens the Calendar on May
- **Then** the event spans 12, 13 and 14 May

#### Scenario: Spotted stays off

- **Given** a Spotted event on 27 November with Show events on
- **When** the person opens the Calendar on November
- **Then** 27 November shows no event

### Requirement: Key dates mark their day

```meta
type: requirement
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.CalendarGridEventsTests.Early_bird_is_a_diamond_on_its_day_naming_the_event_and_hidden_while_the_box_is_unticked, unit:dotnet:Backlog.Modules.Calendar.UnitTests.FileSystem.EventsCalendarEventsTests.An_event_with_no_start_draws_no_bar_but_keeps_its_key_dates, seam:dotnet:Backlog.Desktop.UI.UnitTests.CalendarSurfaceTests.The_events_and_their_key_dates_are_drawn_from_the_port_once_the_box_is_ticked]
```

The system SHALL mark each key date of an event the layer draws on that date.

#### Scenario: Early bird

- **Given** a Considering event with the key date "Early bird ends" on 3 March
- **When** the person opens the Calendar on March with Show events on
- **Then** 3 March shows "Early bird ends"

### Requirement: The Calendar changes no event

```meta
type: requirement
tests: seam:dotnet:Backlog.Desktop.UI.UnitTests.CalendarGridEventsTests.An_event_bar_is_no_drag_source_and_no_drop_reports_a_change_for_it
```

The system SHALL change no knowledge event from the Calendar.

#### Scenario: An event is not dragged

- **Given** a Going event on the Calendar
- **When** the person tries to drag it to another day
- **Then** the event keeps its dates

### Requirement: No events layer while the area is off

```meta
type: requirement
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.CalendarSurfaceTests.With_the_events_area_off_there_is_no_box_and_nothing_drawn_whatever_was_ticked, seam:dotnet:Backlog.Desktop.UI.UnitTests.CalendarSurfaceTests.No_show_events_box_is_offered_before_the_events_read_lands, seam:dotnet:Backlog.Desktop.UI.UnitTests.CalendarSurfaceTests.A_returning_calendar_offers_no_show_events_box_before_its_own_read_lands, unit:dotnet:Backlog.Modules.Calendar.UnitTests.CalendarEventsLayerTests.With_the_events_area_off_the_layer_offers_no_events, integration:dotnet:Backlog.HostComposition.UnitTests.WebHarnessHostTests.The_desktop_harness_composes_the_events_pane_behind_its_switch_which_is_off, unit:dotnet:Backlog.Modules.Calendar.UnitTests.FileSystem.EventsCalendarEventsTests.With_the_events_area_off_nothing_is_read_and_no_events_are_offered]
```

The system SHALL offer no Show events choice on the Calendar while the `events` flag is off.

#### Scenario: Layer withdrawn

- **Given** the `events` flag is off
- **When** the person opens the Calendar
- **Then** Show events is not offered

## Events on the phone

```meta
type: requirements
related: [.devbook/domain/events/features.md#events-on-the-phone]
```

> What the phone shows of an event, and the one thing it may add.

### Requirement: The phone reads events

```meta
type: requirement
tests: [integration:dotnet:Backlog.Mobile.UI.UnitTests.EventScreenTests.The_detail_shows_every_field_and_nothing_that_edits, integration:dotnet:Backlog.Mobile.UI.UnitTests.EventScreenTests.The_list_shows_upcoming_events_soonest_first_and_leaves_skipped_and_past_ones_off]
```

The system SHALL show the person's knowledge events on the phone without offering any change to them.

#### Scenario: At the venue

- **Given** a Going event synced to the phone
- **When** the person opens it on the phone
- **Then** its dates, place, link, key dates and notes show

#### Scenario: Nothing edits on the phone

- **Given** a Going event synced to the phone
- **When** the person opens it on the phone
- **Then** no field can be edited

### Requirement: A Brain note shows by its title

```meta
type: requirement
tests: integration:dotnet:Backlog.Mobile.UI.UnitTests.EventScreenTests.A_talk_note_the_phone_holds_opens_and_a_brain_note_shows_its_title_only
```

The system SHALL show a Brain note linked to an event on the phone by its title only.

#### Scenario: Takeaways on the phone

- **Given** an event linking the Brain note "Techorama takeaways"
- **When** the person opens the event on the phone
- **Then** "Techorama takeaways" shows with no way to open it

### Requirement: A Talk note is attached through a desktop

```meta
type: requirement
tests: [integration:dotnet:Backlog.Mobile.UI.UnitTests.EventScreenTests.Attaching_a_note_from_its_event_queues_one_request_waits_then_lists_it_once_the_desktop_links_it, integration:dotnet:Backlog.Mobile.UI.UnitTests.EventScreenTests.A_note_waiting_or_sent_is_not_offered_again_and_its_notice_survives_a_revisit, integration:dotnet:Backlog.Mobile.UI.UnitTests.EventScreenTests.A_skipped_event_offers_no_note_to_attach, integration:dotnet:Backlog.Mobile.UI.UnitTests.EventScreenTests.A_note_attached_to_two_events_shows_each_request_on_its_own_event, integration:dotnet:Backlog.Mobile.UI.UnitTests.EventScreenTests.A_request_the_outbox_parked_says_why_on_the_event_and_goes_on_a_tap, integration:dotnet:Backlog.Modules.Sync.Adapters.UnitTests.EventAttachmentRequestSyncTests.A_request_from_the_phone_goes_to_events_and_its_tombstone_waits_for_the_push, integration:dotnet:Backlog.HostComposition.UnitTests.MauiDesktopCompositionTests.The_maui_head_attaches_a_talk_note_the_phone_asked_for_while_the_events_area_is_on, integration:dotnet:Backlog.Modules.Events.UnitTests.EventAttachmentRequestsTests.Attached_twice_the_event_holds_one_link_and_is_not_saved_again, integration:dotnet:Backlog.Modules.Sync.Adapters.UnitTests.EventAttachmentRequestSyncTests.A_request_met_while_the_events_area_is_off_is_applied_once_the_area_is_on_again, integration:dotnet:Backlog.Modules.Sync.Adapters.UnitTests.EventAttachmentRequestSyncTests.A_request_held_while_the_events_area_is_off_survives_a_restart_and_is_applied_once_the_area_is_on, integration:dotnet:Backlog.Modules.Events.UnitTests.EventAttachmentRequestsTests.A_request_for_a_removed_event_is_retired_unapplied, integration:dotnet:Backlog.Modules.Sync.Adapters.UnitTests.EventAttachmentRequestSyncTests.A_request_for_a_removed_event_is_retired_unapplied]
```

The system SHALL attach a Talk note chosen on an event's page on the phone to that event once one of the person's desktops applies the request.

#### Scenario: A note from the keynote

- **Given** a Going event and a Talk note "Keynote" in the phone Inbox
- **When** the person opens the event on the phone, attaches "Keynote" and a desktop syncs
- **Then** the event links "Keynote" on every device

#### Scenario: Not offered twice

- **Given** the person attached "Keynote" from the event's page and the request is waiting or sent
- **When** the person comes back to the event
- **Then** the page does not offer "Keynote" again and still says where its request stands

#### Scenario: A skipped event

- **Given** a Skipped event and a Talk note "Keynote" on the phone
- **When** the person opens the event on the phone
- **Then** the page offers no note to attach

#### Scenario: Attached twice

- **Given** an event already linking the Talk note "Keynote"
- **When** a second request for the same note is applied
- **Then** the event still links "Keynote" once

#### Scenario: Held while the area is off

- **Given** a desktop with the `events` flag off holding a request from the phone
- **When** the person turns the flag on
- **Then** the event links the note

### Requirement: The event's page says where a request stands

```meta
type: requirement
related: [.devbook/domain/events/features.md#attach-a-talk-note, .devbook/domain/events/domain.md#attachment-request]
tests: [integration:dotnet:Backlog.Mobile.UI.UnitTests.EventScreenTests.A_request_the_outbox_parked_says_why_on_the_event_and_goes_on_a_tap, integration:dotnet:Backlog.Mobile.UI.UnitTests.EventScreenTests.A_request_the_service_refused_says_why_and_attaching_again_from_the_event_sends_a_new_one]
```

The system SHALL say on an event's page on the phone whether each request to attach a note to it waits to send, was sent, was not sent with the reason and a retry, or was refused with the reason.

#### Scenario: A request the outbox parked says why on the event and goes on a tap

- **Given** a request to attach "Keynote" to "Techorama 2026" the phone gave up sending
- **When** the person opens "Techorama 2026" on the phone
- **Then** the page says the request is not sent yet, with the reason
- **And** a tap on its retry sends it

#### Scenario: A request the service refused says why and attaching again from the event sends a new one

- **Given** a request to attach "Keynote" to "Techorama 2026" the service refused
- **When** the person opens "Techorama 2026" on the phone
- **Then** the page says why "Keynote" could not be attached
- **And** attaching "Keynote" again sends a new request

### Requirement: A Talk note names the events it is attached to

```meta
type: requirement
related: [.devbook/domain/events/features.md#attach-a-talk-note, .devbook/domain/capture/features.md#talk-note]
tests: [integration:dotnet:Backlog.Mobile.UI.UnitTests.EventViewProjectionTests.The_events_a_talk_note_is_attached_to_are_found_by_the_note, integration:dotnet:Backlog.Mobile.UI.UnitTests.EventScreenTests.A_request_the_outbox_parked_says_why_on_the_note_and_goes_on_a_tap]
```

The system SHALL show on a Talk note's page on the phone each event that lists the note, and where a request for it still on the phone stands.

#### Scenario: The events a talk note is attached to are found by the note

- **Given** "Techorama 2026" lists the Talk note "Keynote"
- **When** the person opens "Keynote" on the phone
- **Then** the note reads "Attached to" with "Techorama 2026"

#### Scenario: A request the outbox parked says why on the note and goes on a tap

- **Given** a request to attach "Keynote" to "Techorama 2026" the phone gave up sending
- **When** the person opens "Keynote" on the phone
- **Then** the note says the request is not sent yet, with the reason
- **And** a tap on its retry sends it

### Requirement: No Events screen while the area is off

```meta
type: requirement
related: [.devbook/domain/events/context.md#events-area]
tests: [integration:dotnet:Backlog.Mobile.UI.UnitTests.EventScreenTests.A_switch_turned_off_withdraws_the_screen_and_a_later_one_on_brings_it_back, integration:dotnet:Backlog.Mobile.UI.UnitTests.EventScreenTests.A_phone_that_already_holds_the_switch_off_never_offers_the_screen, integration:dotnet:Backlog.Mobile.UI.UnitTests.EventViewProjectionTests.The_latest_switch_decides_whether_the_screen_is_offered, integration:dotnet:Backlog.Modules.Sync.Adapters.UnitTests.KnowledgeEventSyncWorkerTests.Turning_the_area_off_sends_the_withdrawal_alone_and_then_stops, integration:dotnet:Backlog.Modules.Sync.Adapters.UnitTests.KnowledgeEventSyncWorkerTests.An_area_turned_off_while_sync_is_off_is_withdrawn_once_sync_comes_on, integration:dotnet:Backlog.Modules.Sync.Adapters.UnitTests.KnowledgeEventSyncWorkerTests.The_first_sight_of_the_switch_sends_nothing, integration:dotnet:Backlog.Modules.Sync.Adapters.UnitTests.KnowledgeEventSyncWorkerTests.Turning_the_area_on_sends_the_switch_with_the_first_exchange]
```

The system SHALL show no Events screen on the phone while the `events` flag a desktop last switched is off.

#### Scenario: Phone area off

- **Given** the `events` flag is off
- **When** the person opens the phone app
- **Then** no Events screen is offered

#### Scenario: A desktop turns the area off

- **Given** a phone that shows the Events tab
- **When** the phone syncs after the person turns the `events` flag off on a desktop
- **Then** the Events tab and the event pages leave the phone

#### Scenario: The events stay stored

- **Given** a phone that holds events
- **When** the phone syncs after the person turns the `events` flag off on a desktop
- **Then** the events stay stored on the phone

#### Scenario: The latest switch wins

- **Given** a phone that shows the Events tab
- **When** a second desktop turns the `events` flag back on after the first turned it off
- **Then** the phone shows the Events tab again
