# Requirements

```meta
type: requirements
related: [.devbook/domain/calendar/features.md]
```

> What the Calendar guarantees, one chapter per feature. The Events layer's promises are
> in [Events on the Calendar](../events/requirements.md#events-on-the-calendar).

## Calendar view

```meta
type: requirements
related: [.devbook/domain/calendar/features.md#calendar-view, .devbook/domain/events/requirements.md#events-on-the-calendar, .devbook/architecture/adr/0099-the-calendar-reads-layers-on-its-own-grid.md]
```

> What the person gets when they lay their work out on a month or a week.

### Requirement: The range is a Month or a Week and is remembered

```meta
type: requirement
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.CalendarGridTests.The_range_control_is_a_fused_pair_with_month_pressed_until_week_is_picked, seam:dotnet:Backlog.Desktop.UI.UnitTests.CalendarGridTests.Picking_a_range_reports_it_and_picking_the_pressed_one_reports_nothing, seam:dotnet:Backlog.Desktop.UI.UnitTests.CalendarSurfaceTests.The_calendar_range_is_read_from_its_view_choices_and_a_pick_is_kept, seam:dotnet:Backlog.Desktop.UI.UnitTests.SurfaceWindowTests.The_calendar_range_is_remembered_and_a_fresh_window_opens_on_it, integration:dotnet:Backlog.Desktop.UI.UnitTests.ShellCalendarViewPreferencesTests.The_range_and_show_plans_round_trip_under_their_stored_names, integration:dotnet:Backlog.Desktop.UI.UnitTests.ShellCalendarViewPreferencesTests.A_range_this_build_does_not_define_reads_as_month]
```

The system SHALL show the Calendar as a Month or a Week, one of the two always picked, and remember the pick on this device but never the date shown.

#### Scenario: Month until Week is picked

- **Given** a device that never picked a range
- **When** the person opens the Calendar
- **Then** Month is pressed and the month is shown

#### Scenario: Week reopens on today's week

- **Given** the person picked Week and stepped to another week
- **When** the app starts again
- **Then** the Calendar opens on Week, on the week holding today

### Requirement: The Week opens where the month is

```meta
type: requirement
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.CalendarGridTests.Week_opens_on_todays_week_in_todays_month_and_on_the_first_week_of_another, seam:dotnet:Backlog.Desktop.UI.UnitTests.CalendarGridTests.The_opening_week_is_todays_in_todays_month_else_the_one_holding_the_first]
```

The system SHALL open the Week on the week holding today when today is in the month shown, and on the month's first week otherwise.

#### Scenario: Today's month

- **Given** today is 18 November 2026, with November 2026 shown
- **When** the person picks Week
- **Then** the week of 16 – 22 November is shown

#### Scenario: Another month

- **Given** today is 6 October 2026, with February 2027 shown
- **When** the person picks Week
- **Then** the week of 1 – 7 February 2027 is shown

### Requirement: Back to the month holding the week's Thursday

```meta
type: requirement
tests: seam:dotnet:Backlog.Desktop.UI.UnitTests.CalendarGridTests.Month_after_week_is_the_month_holding_the_weeks_thursday
```

The system SHALL return from a Week to the month that holds the week's Thursday.

#### Scenario: A week across two months

- **Given** the Calendar shows the week of 28 September – 4 October 2026
- **When** the person picks Month
- **Then** October 2026 is shown, the month holding most of the week's days

### Requirement: A Week folds nothing

```meta
type: requirement
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.CalendarGridTests.Week_shows_the_seven_days_of_todays_week_monday_first_as_one_tall_row_named_by_its_range, seam:dotnet:Backlog.Desktop.UI.UnitTests.CalendarGridTests.A_week_column_lists_every_chip_of_its_day_with_nothing_folded, seam:dotnet:Backlog.Desktop.UI.UnitTests.CalendarGridTests.A_week_draws_the_plan_bars_milestones_hours_and_day_totals_as_the_month_does]
```

The system SHALL list every task of each of a Week's seven days, Monday first, with nothing folded.

#### Scenario: A busy day

- **Given** five tasks are due on one Wednesday
- **When** the person shows that Wednesday's week
- **Then** the Wednesday lists all five tasks

### Requirement: Tasks are drawn while Show tasks is ticked

```meta
type: requirement
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.CalendarSurfaceTests.Show_tasks_is_on_by_default_and_unticking_it_hides_the_chips_and_hours_and_is_remembered, seam:dotnet:Backlog.Desktop.UI.UnitTests.CalendarGridTests.Show_tasks_is_offered_only_while_the_host_has_tasks_and_unticked_draws_no_chip_block_or_total, integration:dotnet:Backlog.Desktop.UI.UnitTests.ShellNavigationStoreTests.Calendar_tasks_are_on_until_turned_off_and_only_off_writes_a_key, integration:dotnet:Backlog.Desktop.UI.UnitTests.ShellCalendarViewPreferencesTests.A_file_written_before_the_calendar_module_reads_back_unchanged]
```

The system SHALL draw the Tasks layer, the tasks and their planned hours, while Show tasks is ticked, tick it on a device that never chose, and remember the choice on this device.

#### Scenario: On until unticked

- **Given** a device whose `shell-navigation.json` holds no Show tasks choice
- **When** the person opens the Calendar
- **Then** the tasks and their hours are drawn

#### Scenario: Unticking hides the tasks

- **Given** the Calendar draws the tasks and their hours
- **When** the person unticks Show tasks
- **Then** no task and no hours are drawn

#### Scenario: Off survives a restart

- **Given** the person unticked Show tasks
- **When** the app starts again
- **Then** Show tasks is still unticked

### Requirement: No Tasks filter narrows the Calendar

```meta
type: requirement
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.SurfaceWindowTests.A_tasks_type_filter_does_not_narrow_the_calendar, seam:dotnet:Backlog.Desktop.UI.UnitTests.CalendarSurfaceTests.The_windows_scope_narrows_the_tasks_and_their_hours_the_brain_included, seam:dotnet:Backlog.Desktop.UI.UnitTests.SurfaceWindowTests.A_chip_pressed_in_the_Calendar_window, seam:dotnet:Backlog.Modules.Calendar.UnitTests.FileSystem.TasksCalendarTasksTests.Only_the_tasks_due_in_the_window_are_read_and_the_tasks_are_available]
```

The system SHALL draw every task due in the range and within the Calendar window's repository scope, whatever the Tasks filter bar holds.

#### Scenario: A filter set on Tasks

- **Given** a prompt due on Monday while the Tasks view is filtered to ideas
- **When** the person shows the Calendar
- **Then** Monday shows the prompt

#### Scenario: The repository scope

- **Given** tasks of two repositories due this week, with one repository pressed in the Calendar window's chips
- **When** the person shows the week
- **Then** only the pressed repository's tasks are drawn

### Requirement: The Calendar draws nothing of the Tasks view

```meta
type: requirement
tests: seam:dotnet:Backlog.Desktop.UI.UnitTests.CalendarSurfaceTests.A_tasks_filter_does_not_reach_the_calendar_and_nothing_of_the_tasks_view_draws_there
```

The system SHALL show no Tasks filter bar, open task, tray of undated tasks or My Day count on the Calendar.

#### Scenario: No filter bar

- **Given** the Tasks view is filtered to ideas
- **When** the person shows the Calendar
- **Then** no filter bar is drawn

### Requirement: Pressing a task opens it in Tasks

```meta
type: requirement
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.SurfaceWindowTests.Pressing_a_calendar_chip_asks_the_main_window_for_the_task_and_keeps_the_calendar, seam:dotnet:Backlog.Desktop.UI.UnitTests.HomeWorkspaceSurfaceTests.A_task_asked_of_this_window_by_another_opens_in_tasks_selected_and_open, seam:dotnet:Backlog.Desktop.UI.UnitTests.ShellWindowJumpsTests.A_task_followed_from_the_calendar_shows_in_the_main_window, seam:dotnet:Backlog.Desktop.UI.UnitTests.CalendarSurfaceTests.Pressing_a_chip_asks_the_windows_navigator_for_the_task_in_tasks, seam:dotnet:Backlog.Desktop.UI.UnitTests.CalendarSurfaceTests.The_calendars_tasks_surface_and_entry_key_are_the_tasks_views_own]
```

The system SHALL show the Tasks view in the main window with a task selected and open when the person presses that task on the Calendar, and keep the Calendar window as it was.

#### Scenario: A due-date chip

- **Given** the task "Refactor sync" is due on Wednesday
- **When** the person presses its chip on the Calendar
- **Then** the main window comes forward on Tasks, with "Refactor sync" selected and open
- **And** the Calendar window still shows the Calendar

### Requirement: Plans and events are drawn without Tasks

```meta
type: requirement
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.CalendarSurfaceTests.Without_tasks_the_calendar_draws_the_plans_and_events_and_offers_no_show_tasks, seam:dotnet:Backlog.Modules.Calendar.UnitTests.FileSystem.TasksCalendarTasksTests.Without_tasks_the_calendar_reads_off_and_never_changes, seam:dotnet:Backlog.Modules.Calendar.UnitTests.MoveTaskDueHandlerTests.Without_tasks_a_move_is_refused, seam:dotnet:Backlog.Modules.Calendar.UnitTests.SetDayHoursHandlerTests.Without_tasks_a_days_hours_are_refused, seam:dotnet:Backlog.Modules.Calendar.UnitTests.FileSystem.TasksCalendarTasksTests.AddCalendarAdapters_without_the_tasks_module_offers_the_calendar_no_tasks, seam:dotnet:Backlog.Modules.Calendar.UnitTests.CalendarTasksLayerTests.AddCalendarModule_without_a_port_resolves_a_tasks_layer_that_offers_no_tasks]
```

The system SHALL draw the Plans and Events layers under their own choices, and offer no Show tasks, in a host with no Tasks module.

#### Scenario: A host without Tasks

- **Given** a host with no Tasks module, Show plans ticked and a plan in this month
- **When** the person opens the Calendar
- **Then** the plan's bar is drawn

#### Scenario: No Show tasks without Tasks

- **Given** a host with no Tasks module
- **When** the person opens the Calendar
- **Then** no Show tasks choice is offered

### Requirement: There is one Calendar window

```meta
type: requirement
related: [.devbook/architecture/adr/0098-the-desktop-shell-stack-view-switch-and-windows.md#6-any-surface-pops-out-as-often-as-asked]
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.ShellWindowJumpsTests.The_Calendar_is_asked_for_again, integration:dotnet:Backlog.Desktop.UI.UnitTests.BrowserTabShellWindowsTests.The_calendar_opens_in_its_one_named_tab, integration:dotnet:Backlog.Desktop.UI.UnitTests.ShellWindowReopenPlanTests.Of_two_remembered_windows_on_a_one_window_surface_the_first_reopens_and_the_second_is_dropped, unit:dotnet:Backlog.Desktop.UI.UnitTests.TakeoverSurfaceRegistrationTests.A_surface_with_a_scope_of_its_own_has_one_window_and_never_the_main_windows_screen]
```

The system SHALL open the Calendar only in one window of its own, and bring that window forward unchanged when the Calendar is asked for again.

#### Scenario: The Calendar is asked for again

- **Given** the Calendar window open with the repository `docs` pressed
- **When** the person presses Calendar in the header
- **Then** the same window comes forward, still on `docs`
- **And** no second Calendar window opens

### Requirement: The Calendar button opens the Calendar window

```meta
type: requirement
related: [.devbook/domain/calendar/features.md#calendar-view, .devbook/design/interaction-guidelines.md#shell-header]
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.HomeDevbookPaneTests.Pressed_while_the_main_window_shows_the_Board, seam:dotnet:Backlog.Desktop.UI.UnitTests.HomeDevbookPaneTests.The_calendar_button_is_a_quiet_option_that_is_never_pressed, unit:dotnet:Backlog.Desktop.UI.UnitTests.GlobalPaneMarkupTests.The_nav_orders_the_workspace_controls_then_the_takeover_groups, seam:dotnet:Backlog.Desktop.UI.UnitTests.HomeWorkspaceSurfaceTests.The_nav_reads_the_workspace_navigation_the_sessions_the_takeovers_then_the_window_links]
```

The system SHALL open the Calendar window, or bring it forward, when the person presses Calendar in the header, and leave the main window as it was.

#### Scenario: Pressed while the main window shows the Board

- **Given** the main window on the Board
- **When** the person presses Calendar
- **Then** the Calendar window is in front
- **And** the main window still shows the Board

### Requirement: The Calendar button's tooltip says whether its window is open

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.HomeDevbookPaneTests.The_Calendar_window_opens, integration:dotnet:Backlog.Desktop.UI.UnitTests.HomeDevbookPaneTests.The_Calendar_window_closes]
```

The system SHALL read "Show the Calendar window" on the Calendar button while that window is open, and "Open the Calendar" otherwise.

#### Scenario: The Calendar window opens

- **Given** no Calendar window is open
- **When** the Calendar window opens
- **Then** the button's tooltip reads "Show the Calendar window"

#### Scenario: The Calendar window closes

- **Given** the Calendar window is open
- **When** the person closes it
- **Then** the button's tooltip reads "Open the Calendar"

### Requirement: A remembered Calendar view opens Tasks

```meta
type: requirement
related: [.devbook/architecture/adr/0098-the-desktop-shell-stack-view-switch-and-windows.md#4-the-shells-choices-are-stored-as-surface-ids-and-older-names-still-read]
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.HomeWorkspaceSurfaceTests.The_Calendar_was_the_main_view_last, integration:dotnet:Backlog.Desktop.UI.UnitTests.ShellNavigationStoreTests.A_calendar_view_an_earlier_build_stored_reads_as_tasks]
```

The system SHALL reopen on Tasks, and report no error, when the main view it stored is the Calendar, which no longer shows in the main window.

#### Scenario: The Calendar was the main view last

- **Given** an earlier Backlog was closed on the Calendar
- **When** the app reopens
- **Then** the main window shows Tasks
- **And** no error is shown

### Requirement: The Calendar window has repository chips of its own

```meta
type: requirement
related: [.devbook/design/interaction-guidelines.md#focus-and-selection, .devbook/design/interaction-guidelines.md#shell-header]
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.SurfaceWindowTests.A_chip_pressed_in_the_Calendar_window, integration:dotnet:Backlog.Desktop.UI.UnitTests.SurfaceWindowTests.A_second_chip_with_Ctrl, seam:dotnet:Backlog.Desktop.UI.UnitTests.SurfaceWindowTests.Ctrl_on_a_pressed_chip_of_the_calendar_window_takes_it_out_of_the_scope, integration:dotnet:Backlog.Desktop.UI.UnitTests.SurfaceWindowTests.Archiving_the_scoped_repository_leaves_the_calendar_window_on_every_repository, integration:dotnet:Backlog.Desktop.UI.UnitTests.SurfaceWindowTests.Relabelling_the_scoped_repository_keeps_the_calendar_window_on_it]
```

The system SHALL narrow the Calendar's tasks to the repositories pressed in its own window, Brain included, take several with Ctrl, and leave the main window's scope as it was.

#### Scenario: A chip pressed in the Calendar window

- **Given** the main window scoped to `backlog` and the Calendar window open
- **When** the person presses `docs` in the Calendar window
- **Then** the Calendar draws only the tasks of `docs`
- **And** the main window is still scoped to `backlog`

#### Scenario: A second chip with Ctrl

- **Given** the Calendar window with `docs` pressed
- **When** the person presses `backlog` there with Ctrl held
- **Then** the Calendar draws the tasks of both repositories

### Requirement: A remembered Calendar window reopens on its own chips

```meta
type: requirement
related: [.devbook/architecture/adr/0098-the-desktop-shell-stack-view-switch-and-windows.md#7-each-window-keeps-its-own-view-state-and-a-window-reopens-only-when-remembered]
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.SurfaceWindowTests.Another_scope_in_the_main_window, integration:dotnet:Backlog.Desktop.UI.UnitTests.SurfaceWindowTests.No_chip_pressed, integration:dotnet:Backlog.Desktop.UI.UnitTests.SurfaceWindowTests.A_window_not_remembered, integration:dotnet:Backlog.Desktop.UI.UnitTests.SurfaceWindowTests.A_remembered_calendar_window_reopens_on_one_chip_on_the_brain_or_on_both, integration:dotnet:Backlog.Desktop.UI.UnitTests.SurfaceWindowTests.Opening_a_remembered_calendar_window_reports_no_other_chips, integration:dotnet:Backlog.Desktop.UI.UnitTests.SurfaceWindowTests.An_unreadable_registry_leaves_the_remembered_chips_until_it_reads_again, integration:dotnet:Backlog.Desktop.UI.UnitTests.SurfaceWindowTests.A_press_on_the_brain_while_the_registry_is_unreadable_is_kept, integration:dotnet:Backlog.Desktop.UI.UnitTests.SurfaceWindowTests.Ctrl_on_the_brain_in_a_window_opened_without_a_registry_adds_it_to_the_scope_it_opens_on, integration:dotnet:Backlog.Infrastructure.FileSystem.UnitTests.ShellWindowStoreTests.A_remembered_window_keeps_a_scope_of_several_and_an_empty_one]
```

The system SHALL reopen a remembered Calendar window on the repository chips last pressed in it, and open one that is not remembered on the main window's last scope.

#### Scenario: Another scope in the main window

- **Given** a remembered Calendar window with `docs` and `backlog` pressed
- **And** the main window scoped to Brain
- **When** the app starts again
- **Then** the Calendar window opens with `docs` and `backlog` pressed

#### Scenario: No chip pressed

- **Given** a remembered Calendar window with no chip pressed
- **And** the main window scoped to `docs`
- **When** the app starts again
- **Then** the Calendar window opens with no chip pressed

#### Scenario: A window not remembered

- **Given** the main window scoped to `docs`
- **And** no remembered Calendar window
- **When** the person opens the Calendar
- **Then** its window opens with `docs` pressed

### Requirement: The Calendar offers no GitHub check on tasks

```meta
type: requirement
tests: seam:dotnet:Backlog.Desktop.UI.UnitTests.SurfaceWindowTests.The_calendar_windows_header_has_its_title_and_chips_and_no_action
```

The system SHALL offer no GitHub check in the Calendar's window.

#### Scenario: No GitHub check

- **Given** the Calendar window is open
- **When** the person reads its header
- **Then** no GitHub check is offered

### Requirement: Plans are drawn only while Show plans is ticked

```meta
type: requirement
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.CalendarSurfaceTests.On_a_device_that_never_chose_the_plans_are_off_until_ticked, seam:dotnet:Backlog.Desktop.UI.UnitTests.CalendarSurfaceTests.Unticking_show_plans_is_remembered_in_the_calendars_view_choices_and_hides_the_plans, seam:dotnet:Backlog.Desktop.UI.UnitTests.CalendarSurfaceTests.A_stored_show_plans_choice_survives_a_restart, seam:dotnet:Backlog.Desktop.UI.UnitTests.CalendarSurfaceTests.Show_plans_and_show_events_are_ticked_apart, seam:dotnet:Backlog.Desktop.UI.UnitTests.CalendarSurfaceTests.Without_a_roadmap_the_calendar_offers_no_plans]
```

The system SHALL draw the Plans layer only while Show plans is ticked, leave it off on a device that never chose, and remember the choice on this device.

#### Scenario: Off until ticked

- **Given** a device that never chose Show plans
- **When** the person opens the Calendar
- **Then** no plan bar is drawn

#### Scenario: The choice survives a restart

- **Given** the person ticked Show plans
- **When** the app starts again
- **Then** the plans are drawn

### Requirement: A plan's window is a bar across its days

```meta
type: requirement
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.CalendarGridPlansTests.A_window_is_cut_at_every_week_row_and_each_later_piece_says_it_carries_on, seam:dotnet:Backlog.Desktop.UI.UnitTests.CalendarGridPlansTests.Overlapping_plans_take_a_lane_each_and_a_lane_is_reused_once_it_is_free, seam:dotnet:Backlog.Desktop.UI.UnitTests.CalendarGridPlansTests.The_bars_are_drawn_in_each_week_row_with_its_lanes_and_a_tooltip_of_title_tag_and_points, seam:dotnet:Backlog.Desktop.UI.UnitTests.CalendarGridPlansTests.A_bar_wears_its_band_colour_when_given_one_and_neutral_grey_otherwise, seam:dotnet:Backlog.Desktop.UI.UnitTests.CalendarGridPlansTests.A_milestone_is_a_diamond_chip_on_its_day, seam:dotnet:Backlog.Desktop.UI.UnitTests.CalendarSurfaceTests.The_plans_windows_milestones_and_shelf_are_drawn_from_the_port, seam:dotnet:Backlog.Desktop.UI.UnitTests.CalendarSurfaceTests.A_bar_wears_its_repository_colour_only_while_the_windows_colours_are_showing]
```

The system SHALL draw each planned item's window as a bar across the days it spans, cut at every week, naming its title, its plan tag and its finished points out of the total.

#### Scenario: A window across two weeks

- **Given** Show plans is ticked for a plan running from a Thursday to the next Tuesday
- **When** the person shows that month
- **Then** the plan is a bar from Thursday to Sunday and a second bar, opening with "…", from Monday to Tuesday

#### Scenario: Overlapping plans

- **Given** two plans whose windows overlap in one week
- **When** the person shows that week
- **Then** each plan's bar takes a row of its own

### Requirement: A shelf plan starts where it is dropped

```meta
type: requirement
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.CalendarGridPlansTests.The_shelf_lists_the_plans_without_a_window_as_drag_sources_beside_the_grid, seam:dotnet:Backlog.Desktop.UI.UnitTests.CalendarGridPlansTests.A_shelf_plan_dropped_on_a_day_reports_that_day_as_its_start_and_nothing_else_does, seam:dotnet:Backlog.Desktop.UI.UnitTests.CalendarSurfaceTests.Dropping_a_shelf_plan_on_a_day_starts_its_window_there_through_the_port, seam:dotnet:Backlog.Desktop.UI.UnitTests.CalendarSurfaceTests.A_refused_shelf_drop_is_said_in_a_toast_and_the_plan_stays_on_the_shelf, seam:dotnet:Backlog.Modules.Calendar.UnitTests.CalendarPlansLayerTests.A_start_passes_the_tag_and_day_and_answers_the_refusal]
```

The system SHALL start a plan from the shelf on the day it is dropped on, through the roadmap, which works out where its window ends.

#### Scenario: Dropped on a day

- **Given** a plan waits on the shelf under Plans without a window
- **When** the person drops it on Monday 7 December
- **Then** the roadmap starts its window on 7 December

#### Scenario: The roadmap refuses

- **Given** a plan on the shelf that the roadmap will not start
- **When** the person drops it on a day
- **Then** the plan stays on the shelf, with the refusal said

### Requirement: A layer that cannot be read leaves the others

```meta
type: requirement
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.CalendarSurfaceTests.A_plans_read_that_fails_leaves_the_tasks_on_the_calendar, seam:dotnet:Backlog.Desktop.UI.UnitTests.CalendarSurfaceTests.An_events_read_that_fails_leaves_the_tasks_on_the_calendar, seam:dotnet:Backlog.Modules.Calendar.UnitTests.CalendarPlansLayerTests.A_read_that_fails_leaves_the_plans_empty_and_still_available, seam:dotnet:Backlog.Modules.Calendar.UnitTests.CalendarEventsLayerTests.A_read_that_fails_leaves_the_events_empty_and_still_available, seam:dotnet:Backlog.Desktop.UI.UnitTests.CalendarSurfaceTests.A_tasks_read_that_fails_leaves_the_plans_on_the_calendar, seam:dotnet:Backlog.Modules.Calendar.UnitTests.CalendarTasksLayerTests.A_read_that_fails_leaves_the_tasks_empty_and_still_available]
```

The system SHALL keep drawing the other layers when one layer cannot be read.

#### Scenario: The plans fail to read

- **Given** Show plans is ticked
- **When** the plans cannot be read
- **Then** the tasks are still drawn by due date, with no plan bar

#### Scenario: The tasks fail to read

- **Given** Show tasks and Show plans are ticked
- **When** the tasks cannot be read
- **Then** the plan bars are still drawn, with no task

### Requirement: The Calendar keeps only its range and choices

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.ShellCalendarViewPreferencesTests.A_file_written_before_the_calendar_module_reads_back_unchanged, integration:dotnet:Backlog.Desktop.UI.UnitTests.ShellCalendarViewPreferencesTests.Show_events_is_off_until_ticked_and_kept_under_its_stored_name_across_a_restart, seam:dotnet:Backlog.Desktop.UI.UnitTests.SurfaceWindowTests.A_shell_navigation_file_from_before_the_window_opens_the_calendar_on_its_range_and_choices, integration:dotnet:Backlog.Desktop.UI.UnitTests.ShellNavigationStoreTests.Calendar_tasks_are_on_until_turned_off_and_only_off_writes_a_key]
```

The system SHALL store nothing for the Calendar but its range and its layer choices.

#### Scenario: The choices reopen as they were

- **Given** the person left the Calendar on Week with only Show plans and Show events ticked
- **When** the app starts again
- **Then** the Calendar opens on Week with only the plans and events drawn

### Requirement: A change is written through the context that owns it

```meta
type: requirement
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.CalendarSurfaceTests.A_due_date_moves_through_Tasks, seam:dotnet:Backlog.Desktop.UI.UnitTests.CalendarSurfaceTests.Dropping_a_shelf_plan_on_a_day_starts_its_window_there_through_the_port]
```

The system SHALL write every change made on the Calendar through the context that owns what changes.

#### Scenario: A due date moves through Tasks

- **Given** a task is due on Monday
- **When** the person drags its chip to Wednesday
- **Then** Tasks writes Wednesday as its due date

## Planned hours

```meta
type: requirements
related: [.devbook/domain/calendar/features.md#planned-hours, .devbook/domain/work/domain.md#planned-hours]
```

> What the person gets when they set hours aside for a task on a day.

### Requirement: Hours are set from a day's Add hours

```meta
type: requirement
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.CalendarGridHoursTests.Add_hours_on_a_day_reports_the_picked_task_and_its_hours, seam:dotnet:Backlog.Desktop.UI.UnitTests.CalendarGridHoursTests.Add_without_a_task_picked_asks_for_one, seam:dotnet:Backlog.Desktop.UI.UnitTests.CalendarGridHoursTests.Picking_a_task_already_planned_on_the_day_edits_its_block, seam:dotnet:Backlog.Desktop.UI.UnitTests.CalendarSurfaceTests.Hours_added_changed_and_removed_on_a_day_go_through_the_port, seam:dotnet:Backlog.Modules.Calendar.UnitTests.SetDayHoursHandlerTests.Setting_a_days_hours_adds_its_block_and_keeps_the_other_days]
```

The system SHALL let the person set hours for a task on a day from that day's Add hours…, which asks for the task and the figure.

#### Scenario: Three hours on a Monday

- **Given** the task "Refactor sync" has no hours on Monday
- **When** the person gives it 3 hours through Monday's Add hours…
- **Then** Monday shows "Refactor sync · 3h" apart from its due-date chips

#### Scenario: No task picked

- **Given** a day's Add hours… is open
- **When** the person adds a figure with no task picked
- **Then** they are asked for a task, with nothing set

### Requirement: A Shift drag sets hours and leaves the due date

```meta
type: requirement
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.CalendarGridHoursTests.A_shift_drop_opens_the_days_editor_for_that_task_and_moves_no_due_date, seam:dotnet:Backlog.Desktop.UI.UnitTests.CalendarGridHoursTests.A_shift_drop_on_a_day_the_task_already_has_hours_on_edits_that_block]
```

The system SHALL ask only for the figure when a task is dragged onto a day with Shift held, and leave its due date as it was.

#### Scenario: Hours on another day

- **Given** a task due on Friday
- **When** the person Shift-drags it onto Tuesday, giving 2
- **Then** the task is still due on Friday, with 2 hours on Tuesday

### Requirement: A figure that cannot be planned is refused with why

```meta
type: requirement
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.CalendarGridHoursTests.Hours_that_are_no_number_to_plan_are_said_and_not_reported, seam:dotnet:Backlog.UI.Components.UnitTests.PlannedHoursEditorTests.A_figure_that_is_no_number_is_said_and_not_reported, seam:dotnet:Backlog.UI.Components.UnitTests.PlannedHoursEditorTests.A_figure_out_of_range_is_handed_on_and_the_field_goes_back, unit:dotnet:Backlog.UI.Components.UnitTests.CalendarHoursTests.A_figure_that_is_no_number_of_hours_reads_as_none, integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.TasksPanePlannedHoursTests.A_refused_figure_is_said_and_nothing_is_written, seam:dotnet:Backlog.Modules.Calendar.UnitTests.SetDayHoursHandlerTests.A_refused_figure_comes_back_in_words, seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.SetPlannedHoursTests.A_figure_out_of_range_is_refused_and_nothing_is_written]
```

The system SHALL refuse a figure that is not a number, is none, or is more than a whole day, with a sentence that says why, and write nothing.

#### Scenario: More than a day

- **Given** a day's hours editor is open
- **When** the person gives 30
- **Then** the day's hours stay as they were, with a sentence saying why

#### Scenario: Back to the figure that stood

- **Given** in Tasks, the open task's Planned hours shows 3 on a day
- **When** the person types "abc" for that day
- **Then** the day goes back to 3

### Requirement: A day adds its hours up against the working day

```meta
type: requirement
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.CalendarGridHoursTests.A_day_totals_its_blocks_against_its_capacity, seam:dotnet:Backlog.Desktop.UI.UnitTests.CalendarGridHoursTests.Without_a_capacity_the_total_stands_alone_and_is_never_over, seam:dotnet:Backlog.Desktop.UI.UnitTests.CalendarSurfaceTests.A_day_totals_its_blocks_against_the_capacity_the_port_answers_and_marks_a_day_over_it]
```

The system SHALL add up a day's hours against the hours the person works that day, from the roadmap's working week and days off.

#### Scenario: Within the day

- **Given** a Monday of 8 working hours holds 3 and 2.5 hours
- **When** the person shows that week
- **Then** Monday reads "5.5h / 8h", unmarked

### Requirement: A day over its working hours is marked

```meta
type: requirement
tests: seam:dotnet:Backlog.Desktop.UI.UnitTests.CalendarGridHoursTests.A_day_over_its_capacity_is_marked_with_the_numbers_in_its_tooltip
```

The system SHALL mark a day that holds more hours than the person works that day, with how much more.

#### Scenario: Over the day

- **Given** a Monday of 8 working hours holds 6 and 4 hours
- **When** the person shows that week
- **Then** Monday reads "10h / 8h", marked 2h over

### Requirement: The focus goes back to what opened the hours editor

```meta
type: requirement
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.CalendarGridHoursTests.Saving_a_blocks_editor_sends_the_focus_back_to_its_chip, seam:dotnet:Backlog.Desktop.UI.UnitTests.CalendarGridHoursTests.Closing_a_blocks_editor_without_saving_sends_the_focus_back_to_its_chip, seam:dotnet:Backlog.Desktop.UI.UnitTests.CalendarGridHoursTests.Removing_a_block_sends_the_focus_to_the_days_add_hours, seam:dotnet:Backlog.Desktop.UI.UnitTests.CalendarGridHoursTests.Adding_hours_sends_the_focus_back_to_the_days_add_hours]
```

The system SHALL return the keyboard focus to what opened a day's hours editor when it closes, and to the day's Add hours… once the hours are removed.

#### Scenario: Changed hours

- **Given** the person opened a task's hours on a day
- **When** they save a new figure
- **Then** the focus is back on that task's hours

#### Scenario: Removed hours

- **Given** the person opened a task's hours on a day
- **When** they remove them
- **Then** the focus is on the day's Add hours…

### Requirement: Planned hours move no plan

```meta
type: requirement
tests: integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.ImportPlanAcrossRoadmapTests.Hours_on_a_planned_task
```

The system SHALL leave every plan's window and pace as they were when hours are set, changed or removed.

#### Scenario: Hours on a planned task

- **Given** a task of a plan whose window ends on 9 October
- **When** the person sets 6 hours for it on 2 October
- **Then** the plan's window still ends on 9 October
