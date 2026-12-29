# Requirements

```meta
type: requirements
related: [.devbook/domain/insights/features.md]
```

> What this context's features guarantee, one chapter per feature. Each
> requirement is one SHALL sentence with the scenarios that prove it.

The scenarios use the default working week, Monday to Friday 09:00 to 17:30, and
calendar weeks: week 41 runs from Monday 5 to Sunday 11 October 2026.

## Personal productivity dashboard

```meta
type: requirements
related: [.devbook/domain/insights/features.md#personal-productivity-dashboard]
```

> The window the dashboard opens in, the ways into and out of it, and its repository
> chips.

### Requirement: There is one Insights window

```meta
type: requirement
related: [.devbook/architecture/adr/0098-the-desktop-shell-stack-view-switch-and-windows.md#6-any-surface-pops-out-as-often-as-asked]
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.InsightsWindowTests.Insights_is_asked_for_again, integration:dotnet:Backlog.Desktop.UI.UnitTests.ShellWindowJumpsTests.Insights_asked_for_again_is_the_same_window_and_no_tab, integration:dotnet:Backlog.Desktop.UI.UnitTests.BrowserTabShellWindowsTests.Insights_opens_in_its_one_named_tab, integration:dotnet:Backlog.Desktop.UI.UnitTests.ShellWindowReopenPlanTests.Of_two_remembered_windows_on_a_one_window_surface_the_first_reopens_and_the_second_is_dropped, unit:dotnet:Backlog.Desktop.UI.UnitTests.TakeoverSurfaceRegistrationTests.A_surface_with_a_scope_of_its_own_has_one_window_and_never_the_main_windows_screen]
```

The system SHALL open Insights only in one window of its own, and bring that window forward when Insights is asked for again, unchanged unless a tab is asked for.

#### Scenario: Insights is asked for again

- **Given** the Insights window is open on its Cost tab with `docs` pressed
- **When** the person presses Insights in the header
- **Then** the same window comes forward, still on Cost and `docs`
- **And** no second Insights window opens

### Requirement: The Insights button opens the Insights window

```meta
type: requirement
related: [.devbook/domain/insights/features.md#personal-productivity-dashboard, .devbook/design/interaction-guidelines.md#shell-header]
tests: integration:dotnet:Backlog.Desktop.UI.UnitTests.HomeDevbookPaneTests.Insights_pressed_while_the_main_window_shows_the_Roadmap
```

The system SHALL open the Insights window, or bring it forward, when the person presses Insights in the header, and leave the main window as it was.

#### Scenario: Insights pressed while the main window shows the Roadmap

- **Given** the main window shows the Roadmap and no Insights window is open
- **When** the person presses Insights in the header
- **Then** the Insights window opens
- **And** the main window still shows the Roadmap

### Requirement: The Insights button's tooltip says whether its window is open

```meta
type: requirement
related: [.devbook/design/interaction-guidelines.md#shell-header]
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.HomeDevbookPaneTests.The_Insights_window_opens, integration:dotnet:Backlog.Desktop.UI.UnitTests.HomeDevbookPaneTests.The_Insights_window_closes]
```

The system SHALL read "Show the Insights window" on the Insights button while that window is open, and "Open Insights" otherwise.

#### Scenario: The Insights window opens

- **Given** no Insights window is open
- **When** the Insights window opens
- **Then** the button's tooltip reads "Show the Insights window"

#### Scenario: The Insights window closes

- **Given** the Insights window is open
- **When** the person closes it
- **Then** the button's tooltip reads "Open Insights"

### Requirement: A remembered Insights screen opens the last main view

```meta
type: requirement
related: [.devbook/architecture/adr/0098-the-desktop-shell-stack-view-switch-and-windows.md#4-the-shells-choices-are-stored-as-surface-ids-and-older-names-still-read]
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.HomeWorkspaceSurfaceTests.Insights_was_on_screen_last, integration:dotnet:Backlog.Desktop.UI.UnitTests.HomeWorkspaceSurfaceTests.Insights_was_stored_as_Dashboard, seam:dotnet:Backlog.Desktop.UI.UnitTests.ShellNavigationStoreTests.An_insights_surface_an_earlier_build_stored_reads_as_none]
```

The system SHALL reopen on the view last chosen, and report no error, when the last screen it stored is Insights, or Dashboard, its older name.

#### Scenario: Insights was on screen last

- **Given** the stored last screen is Insights and the view last chosen is Board
- **When** the app starts
- **Then** the main window shows Board
- **And** no error is shown

#### Scenario: Insights was stored as Dashboard

- **Given** an older build stored Dashboard as the last screen, over Board
- **When** the app starts
- **Then** the main window shows Board
- **And** no error is shown

### Requirement: The Insights window has repository chips of its own

```meta
type: requirement
related: [.devbook/design/interaction-guidelines.md#focus-and-selection, .devbook/design/interaction-guidelines.md#shell-header]
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.InsightsWindowTests.A_chip_pressed_in_the_Insights_window, integration:dotnet:Backlog.Desktop.UI.UnitTests.InsightsWindowTests.A_second_repository_added_with_Ctrl, integration:dotnet:Backlog.Desktop.UI.UnitTests.InsightsWindowTests.The_only_chip_let_go_of_shows_the_figures_of_every_repository, integration:dotnet:Backlog.Desktop.UI.UnitTests.InsightsWindowTests.The_brain_chip_narrows_the_insights_window_to_the_brain]
```

The system SHALL apply to Insights the repository chips pressed in its own window, Brain included, take several with Ctrl, and leave the main window's scope as it was.

#### Scenario: A chip pressed in the Insights window

- **Given** the main window is scoped to `backlog` and the Insights window is open
- **When** the person presses `docs` in the Insights window
- **Then** Insights shows the figures of `docs`
- **And** the main window is still scoped to `backlog`

#### Scenario: A second repository added with Ctrl

- **Given** the Insights window is scoped to `docs`
- **When** the person presses `backlog` there with Ctrl
- **Then** Insights shows the figures of both repositories

### Requirement: A remembered Insights window reopens on its own chips

```meta
type: requirement
related: [.devbook/architecture/adr/0098-the-desktop-shell-stack-view-switch-and-windows.md#7-each-window-keeps-its-own-view-state-and-a-window-reopens-only-when-remembered]
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.InsightsWindowTests.The_main_window_is_on_another_scope, integration:dotnet:Backlog.Desktop.UI.UnitTests.InsightsWindowTests.The_Insights_window_was_left_with_no_chip_pressed, integration:dotnet:Backlog.Desktop.UI.UnitTests.InsightsWindowTests.An_Insights_window_that_is_not_remembered]
```

The system SHALL reopen a remembered Insights window on the repository chips last pressed in it, and open one that is not remembered on the main window's last scope.

#### Scenario: The main window is on another scope

- **Given** a remembered Insights window was on `docs` and `backlog` when the app closed
- **And** the main window is on Brain
- **When** the app starts again
- **Then** the Insights window reopens on `docs` and `backlog`
- **And** the main window stays on Brain

#### Scenario: The Insights window was left with no chip pressed

- **Given** no chip was pressed in a remembered Insights window when the app closed
- **And** the main window is on `docs`
- **When** the app starts again
- **Then** the Insights window reopens with no chip pressed

#### Scenario: An Insights window that is not remembered

- **Given** no Insights window is remembered and the main window is on `docs`
- **When** the person opens Insights
- **Then** its window opens on `docs`

### Requirement: See usage opens the Insights window on its Sessions tab

```meta
type: requirement
related: [.devbook/architecture/adr/0098-the-desktop-shell-stack-view-switch-and-windows.md#5-a-jump-goes-through-the-navigator-of-its-window, .devbook/domain/insights/features.md#what-the-sessions-cost-and-shipped]
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.InsightsWindowTests.No_Insights_window_is_open, integration:dotnet:Backlog.Desktop.UI.UnitTests.InsightsWindowTests.The_Insights_window_is_on_another_tab, integration:dotnet:Backlog.Desktop.UI.UnitTests.InsightsWindowTests.See_usage_pressed_again_after_another_tab_was_picked, integration:dotnet:Backlog.Desktop.UI.UnitTests.InsightsWindowTests.The_weekly_brief_is_shown]
```

The system SHALL show the Sessions tab in the Insights window, opened or brought forward, each time the person presses See usage in Sessions.

#### Scenario: No Insights window is open

- **Given** no Insights window is open
- **When** the person presses See usage in Sessions
- **Then** the Insights window opens on its Sessions tab

#### Scenario: The Insights window is on another tab

- **Given** the Insights window is open on its Cost tab
- **When** the person presses See usage in Sessions
- **Then** the same window comes forward on its Sessions tab

#### Scenario: See usage pressed again after another tab was picked

- **Given** See usage opened the Insights window
- **And** the person then picked its Cost tab
- **When** the person presses See usage again
- **Then** the window shows its Sessions tab

#### Scenario: The weekly brief is shown

- **Given** the Insights window shows the weekly brief
- **When** the person presses See usage in Sessions
- **Then** the brief gives way to the Sessions tab

### Requirement: All sessions opens Sessions in the main window

```meta
type: requirement
related: [.devbook/architecture/adr/0098-the-desktop-shell-stack-view-switch-and-windows.md#5-a-jump-goes-through-the-navigator-of-its-window]
tests: integration:dotnet:Backlog.Desktop.UI.UnitTests.InsightsWindowTests.All_sessions_pressed_on_the_Sessions_tab
```

The system SHALL show Sessions in the main window when the person presses All sessions in Insights, and keep the Insights window as it was.

#### Scenario: All sessions pressed on the Sessions tab

- **Given** the Insights window is open on its Sessions tab
- **When** the person presses All sessions
- **Then** the main window comes forward on Sessions
- **And** the Insights window still shows its Sessions tab

## Six tabs and what each answers

```meta
type: requirements
related: [.devbook/domain/insights/features.md#six-tabs-and-what-each-answers]
```

> The order of the dashboard's tabs, the one the pane opens on, how a tab stands
> when its source fails, the size buckets, the score's size mark, and what the hour
> grid counts.

### Requirement: The tabs come in a fixed order

```meta
type: requirement
tests: integration:dotnet:Backlog.Desktop.UI.UnitTests.InsightsPaneTests.The_sections_are_a_tablist_that_opens_on_overview
```

The system SHALL show the dashboard's tabs in the order Overview, Productivity, Tasks, Sessions, Devbook, Cost.

#### Scenario: Opening the dashboard

- **Given** the dashboard is switched on
- **When** the person opens the dashboard
- **Then** the tab strip reads Overview, Productivity, Tasks, Sessions, Devbook and Cost, in that order

### Requirement: The pane opens on the Overview

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.InsightsPaneTests.The_sections_are_a_tablist_that_opens_on_overview, integration:dotnet:Backlog.Desktop.UI.UnitTests.InsightsPaneTests.A_pane_opened_again_starts_on_overview, integration:dotnet:Backlog.Desktop.UI.UnitTests.InsightsWindowTests.A_remembered_window_that_See_usage_opened]
```

The system SHALL show the Overview tab each time the dashboard pane opens, whichever tab was shown when it last closed, unless it is opened on a tab asked for.

#### Scenario: The first time the pane opens

- **Given** the dashboard is switched on
- **When** the person opens the dashboard
- **Then** the Overview tab is selected and its panel is shown

#### Scenario: The pane opened again after the Cost tab

- **Given** the person had the Cost tab selected when they closed the dashboard
- **When** they open the dashboard again
- **Then** the Overview tab is selected and the Cost tab is not

#### Scenario: A remembered window that See usage opened

- **Given** See usage opened the Insights window on its Sessions tab
- **And** the person had it remembered
- **And** the app closed
- **When** the app starts again
- **Then** the Insights window reopens on the Overview tab

### Requirement: The Devbook tab counts the open drift issues

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.InsightsPaneTests.The_devbook_tab_carries_the_open_drift_issue_count, integration:dotnet:Backlog.Desktop.UI.UnitTests.InsightsPaneTests.The_devbook_tab_has_no_badge_when_no_issue_is_open_or_none_could_be_read]
```

The system SHALL show on the Devbook tab a badge counting the open devbook drift issues, with no badge when none is open or the issues could not be read.

#### Scenario: The Devbook tab carries the open drift issue count

- **Given** three devbook drift issues are open
- **When** the person opens the dashboard
- **Then** the Devbook tab carries a badge reading 3

#### Scenario: The Devbook tab has no badge when no issue is open or none could be read

- **Given** GitHub could not be read for the drift issues
- **When** the person opens the dashboard
- **Then** the Devbook tab carries no badge

### Requirement: A missing figure is not drawn as zero

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.InsightsProductivityTabTests.Came_back_after_review_is_a_dash_when_nothing_was_reviewed, integration:dotnet:Backlog.Desktop.UI.UnitTests.InsightsProductivityTabTests.A_median_with_gaps_is_drawn_across_the_windows_weeks, integration:dotnet:Backlog.Desktop.UI.UnitTests.InsightsTasksTabTests.With_no_pace_the_row_says_so_rather_than_zero_points_a_week, unit:dotnet:Backlog.Modules.Insights.UnitTests.SessionInsightsTests.A_window_in_which_no_session_recorded_usage_has_no_token_figure_rather_than_zero]
```

The system SHALL show a dash, a gap or a sentence saying so, rather than a zero, wherever a figure had nothing to be read from.

#### Scenario: Came back after review is a dash when nothing was reviewed

- **Given** no pull request merged in the window was reviewed
- **When** the Productivity tab is shown
- **Then** the tile for pull requests that came back after review shows a dash

#### Scenario: A median with gaps is drawn across the windows weeks

- **Given** week 41 had no reviewed merge
- **When** the Productivity tab draws the first-review sparkline
- **Then** the line has a gap at week 41

#### Scenario: With no pace the row says so rather than zero points a week

- **Given** no repository in scope has a measured pace
- **When** the Tasks tab is shown
- **Then** the pace figure reads "No pace"

#### Scenario: A window in which no session recorded usage has no token figure rather than zero

- **Given** no session in the window recorded its usage
- **When** the Sessions tab is shown
- **Then** it shows no output token figure

### Requirement: One source failing leaves the other parts standing

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.InsightsPaneTests.One_source_refusing_leaves_the_other_parts_figures_on_screen, integration:dotnet:Backlog.Desktop.UI.UnitTests.InsightsOverviewTests.A_block_whose_source_answers_shows_its_figures_beside_the_others_reasons, integration:dotnet:Backlog.Desktop.UI.UnitTests.InsightsWeeklyBriefTests.A_block_whose_source_is_unavailable_says_so_in_one_line]
```

The system SHALL show the figures of every dashboard part whose source answered beside the reason of each part whose source could not.

#### Scenario: One source refusing leaves the other parts figures on screen

- **Given** GitHub refuses to answer
- **When** the dashboard is shown
- **Then** the Sessions and Cost parts still show their figures

#### Scenario: A block whose source answers shows its figures beside the others reasons

- **Given** Anthropic cannot be read
- **When** the Overview is shown
- **Then** the throughput block shows its figures beside the spend block's reason

#### Scenario: A block whose source is unavailable says so in one line

- **Given** the spend could not be read
- **When** the weekly brief is shown
- **Then** the Cost block is one line carrying the reason

### Requirement: Merged pull requests are cut into five sizes

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Insights.UnitTests.ProductivityInsightsTests.A_sized_merge_lands_in_the_one_bucket_its_changed_lines_fall_in, seam:dotnet:Backlog.Modules.Insights.UnitTests.ProductivityInsightsTests.The_five_size_buckets_come_out_in_order_with_the_empty_ones_kept, seam:dotnet:Backlog.Modules.Insights.UnitTests.ProductivityInsightsTests.A_merge_with_no_size_read_is_in_no_bucket_and_is_counted_as_left_out, integration:dotnet:Backlog.Desktop.UI.UnitTests.InsightsProductivityTabTests.Size_and_rework_charts_merged_by_size_and_tiles_each_buckets_share]
```

The system SHALL put each merged pull request whose size was read in one bucket by its changed lines: XS under 10, S under 50, M under 200, L under 400, and XL from 400 up.

#### Scenario: A sized merge lands in the one bucket its changed lines fall in

- **Given** a pull request changing exactly 400 lines merged in the window
- **When** the Productivity tab cuts the merged pull requests by size
- **Then** it is in XL, not L

#### Scenario: The five size buckets come out in order with the empty ones kept

- **Given** no pull request between 10 and 49 changed lines merged in the window
- **When** the Productivity tab cuts the merged pull requests by size
- **Then** S is still shown, with none merged

#### Scenario: A merge with no size read is in no bucket and is counted as left out

- **Given** the changed lines of one merged pull request could not be read
- **When** the Productivity tab cuts the merged pull requests by size
- **Then** it is in no bucket and counted as left out

### Requirement: The score counts a change of 400 lines as small

```meta
type: requirement
related: [.devbook/domain/insights/requirements.md#requirement-merged-pull-requests-are-cut-into-five-sizes]
tests: seam:dotnet:Backlog.Modules.Insights.UnitTests.ProductivityInsightsTests.A_merge_of_exactly_400_lines_is_small_to_the_score_and_xl_among_the_sizes
```

The Quality score SHALL count a merged pull request of 400 changed lines or fewer as small, an inclusive ceiling.

#### Scenario: A merge of exactly 400 lines is small to the score and XL among the sizes

- **Given** the only merged pull request in the window changed exactly 400 lines
- **When** the Productivity tab scores and sizes it
- **Then** the score's changed-lines measure counts it as small and the sizes put it in XL

### Requirement: The hour grid draws one calendar week

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Insights.UnitTests.SessionInsightsTests.A_grid_is_a_calendar_week_and_names_the_usage_week_beginning_in_it, seam:dotnet:Backlog.Modules.Insights.UnitTests.SessionInsightsTests.Changing_the_period_moves_the_tiles_and_leaves_the_grid_alone, integration:dotnet:Backlog.Desktop.UI.UnitTests.InsightsSessionsTabTests.The_grid_runs_from_six_to_midnight_titled_with_its_week_and_an_office_hours_key]
```

The system SHALL draw the Sessions tab's hour grid as the seven dated days of one calendar week, Monday to Sunday on this machine's clock, whatever the usage reset, with the window deciding only which weeks can be picked.

#### Scenario: A grid is a calendar week and names the usage week beginning in it

- **Given** the weekly usage reset is Monday at 14:00
- **When** the hour grid shows week 41
- **Then** its rows run from Monday 5 to Sunday 11 October, beside the column that begins on the 5th

#### Scenario: Changing the period moves the tiles and leaves the grid alone

- **Given** the hour grid shows the current week under a 4-week window
- **When** the person picks the 12-week window
- **Then** the grid still shows the current week, not a sum over twelve

### Requirement: A session across the edge of the working day counts on both sides

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Insights.UnitTests.SessionInsightsTests.A_session_across_the_edge_of_the_working_day_counts_on_both_sides_of_it, seam:dotnet:Backlog.Modules.Insights.UnitTests.SessionInsightsTests.An_hour_only_partly_inside_the_working_day_still_counts_as_inside_it, integration:dotnet:Backlog.Desktop.UI.UnitTests.InsightsPaneTests.The_grid_carries_a_day_column_counting_the_sessions_that_ran]
```

The system SHALL count a session in hours when it produced in any clock hour the working hours touch, and outside when it produced in any other, so one session can count in both.

#### Scenario: A session across the edge of the working day counts on both sides of it

- **Given** the day's only session produced from 16:00 to 20:00 on Monday 5 October
- **When** the hour grid counts that day's sessions
- **Then** it shows 1 session, with 1 in hours and 1 outside

#### Scenario: An hour only partly inside the working day still counts as inside it

- **Given** the working day ends at 17:30 and the day's only session produced from 17:35 to 17:55
- **When** the hour grid counts that day's sessions
- **Then** it shows 1 in hours and none outside

### Requirement: The in-hours and outside counts do not sum to the day's sessions

```meta
type: requirement
related: [.devbook/domain/insights/requirements.md#requirement-a-session-across-the-edge-of-the-working-day-counts-on-both-sides]
tests: seam:dotnet:Backlog.Modules.Insights.UnitTests.SessionInsightsTests.The_in_hours_and_outside_counts_are_not_shares_of_the_sessions_that_day
```

The system SHALL show a day's in-hours and outside session counts as two overlapping sets rather than shares of its sessions, so together they can exceed the day's count and never fall short of it.

#### Scenario: The in-hours and outside counts are not shares of the sessions that day

- **Given** one session produced from 10:00 to 12:00 and another from 16:00 to 20:00 on Monday 5 October
- **When** the hour grid counts that day's sessions
- **Then** it shows 2 sessions, 2 in hours and 1 outside

### Requirement: A session that went quiet is not on the go

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Insights.UnitTests.SessionInsightsTests.A_session_that_went_quiet_and_never_resumed_is_not_open_through_the_silence, seam:dotnet:Backlog.Modules.Insights.UnitTests.SessionInsightsTests.A_session_waiting_on_a_prompt_is_open_and_is_not_producing, integration:dotnet:Backlog.Desktop.UI.UnitTests.InsightsPaneTests.The_on_the_go_count_says_it_excludes_a_session_that_never_resumed]
```

The system SHALL count a session as on the go only while it is producing or in a [wait](../sessions/domain.md#wait), because nothing records when a session ended.

#### Scenario: A session that went quiet and never resumed is not open through the silence

- **Given** a session produced from 09:00 to 09:05 and nothing happened in it afterwards
- **When** the hour grid counts the sessions on the go at 13:00
- **Then** that session is not counted

#### Scenario: A session waiting on a prompt is open and is not producing

- **Given** a session stopped at 10:00 and was prompted again at 12:00
- **When** the hour grid counts the sessions on the go at 11:00
- **Then** that session is counted

## The header and its controls

```meta
type: requirements
related: [.devbook/domain/insights/features.md#the-header-and-its-controls]
```

> How the header's sentence is written, where its controls apply, and what the
> repository chips let through.

### Requirement: Headlines and brief sentences come from templates

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.InsightsPaneHeaderTests.A_tab_whose_insight_answers_leads_with_its_sentence, unit:dotnet:Backlog.Desktop.UI.UnitTests.InsightsHeadlinesTests.Tasks_say_the_points_done_of_planned_and_how_many_items_are_behind, unit:dotnet:Backlog.Desktop.UI.UnitTests.WeeklyBriefSentencesTests.A_count_that_went_up_says_how_many_more]
```

The system SHALL write each tab's headline and each weekly brief sentence from a fixed template filled with the figures the tabs read, not by a model.

#### Scenario: A tab whose insight answers leads with its sentence

- **Given** the Sessions tab's figures answered
- **When** the person opens the Sessions tab
- **Then** the header leads with that tab's sentence

#### Scenario: Tasks say the points done of planned and how many items are behind

- **Given** 41 of 55 planned points are done with one roadmap item behind pace
- **When** the person opens the Tasks tab
- **Then** the header reads "41 of 55 points done, 1 behind pace"

#### Scenario: A count that went up says how many more

- **Given** 23 pull requests merged in the reported week against 19 the week before
- **When** the weekly brief is shown
- **Then** the Shipping block reads "23 pull requests merged — 4 more than last week."

### Requirement: A tab that cannot answer is named instead

```meta
type: requirement
tests: integration:dotnet:Backlog.Desktop.UI.UnitTests.InsightsPaneHeaderTests.A_tab_whose_insight_cannot_answer_is_named_instead
```

The system SHALL show the tab's name in place of its headline when the tab's figures cannot answer.

#### Scenario: A tab whose insight cannot answer is named instead

- **Given** the Cost tab's providers cannot be read
- **When** the person opens the Cost tab
- **Then** the header names the Cost tab instead of a sentence

### Requirement: The window opens on twelve weeks

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.Insights.UnitTests.InsightsScopeTests.The_dashboard_still_opens_on_twelve_weeks, integration:dotnet:Backlog.Desktop.UI.UnitTests.InsightsPaneHeaderTests.The_window_is_one_choice_of_four_weeks]
```

The system SHALL offer a window of 4, 8, 12 or 26 weeks as one choice and open the pane on 12 weeks.

#### Scenario: The dashboard still opens on twelve weeks

- **Given** the person picked 26 weeks before closing the pane
- **When** they open the dashboard again
- **Then** the window reads 12 weeks

#### Scenario: The window is one choice of four weeks

- **Given** the dashboard is open
- **When** a screen reader reaches the Window toggle
- **Then** it hears one control offering 4, 8, 12 and 26 weeks

### Requirement: The window and machine do not apply to Devbook or Cost

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.InsightsPaneHeaderTests.The_devbook_tab_says_the_window_and_machine_do_not_apply_and_disables_them, integration:dotnet:Backlog.Desktop.UI.UnitTests.InsightsPaneHeaderTests.The_cost_tab_names_the_month_and_disables_the_window_and_machine]
```

The system SHALL disable the Window toggle and the Machine select while the Devbook or Cost tab is shown.

#### Scenario: The Devbook tab says the window and machine do not apply and disables them

- **Given** the dashboard shows the Overview
- **When** the person opens the Devbook tab
- **Then** the header says "Window and machine don't apply" over both controls disabled

#### Scenario: The Cost tab names the month and disables the window and machine

- **Given** today is 12 October 2026
- **When** the person opens the Cost tab
- **Then** the header names October with both controls disabled

### Requirement: A task counts when a repository it names is in scope

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Insights.UnitTests.TaskInsightsTests.A_task_counts_when_any_of_its_repositories_is_in_scope, seam:dotnet:Backlog.Modules.Insights.UnitTests.TaskInsightsTests.The_brain_counts_the_tasks_that_name_no_repository, integration:dotnet:Backlog.Desktop.UI.UnitTests.InsightsPaneTests.The_tasks_section_draws_completed_and_effort_per_week_and_follows_the_repository_scope]
```

The system SHALL count a completed task when any repository it names is in scope, and a task that names none only when no chip is selected or [the Brain is](../brain/requirements.md#requirement-brain-alone-narrows-to-the-tasks-with-no-repository).

#### Scenario: A task counts when any of its repositories is in scope

- **Given** a completed task names the app and site repositories
- **When** the person selects only the site chip
- **Then** the Tasks tab counts the task

#### Scenario: A task that names no repository

- **Given** a completed task names no repository
- **When** the person selects only the site chip
- **Then** the Tasks tab does not count the task

#### Scenario: No chip selected

- **Given** a completed task names no repository
- **When** no repository chip is selected
- **Then** the Tasks tab counts the task

#### Scenario: The brain counts the tasks that name no repository

- **Given** one completed task names the site repository and another names none
- **When** the person selects the Brain and site chips
- **Then** the Tasks tab counts both tasks

### Requirement: A plan that names no repository shows under every scope

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Insights.UnitTests.TaskInsightsTests.An_item_naming_a_repository_out_of_scope_is_dropped_and_a_plan_wide_one_is_kept, integration:dotnet:Backlog.Desktop.UI.UnitTests.InsightsPaneTests.The_roadmap_part_follows_the_repository_scope_and_not_the_machine]
```

The system SHALL show a plan in the window that names no repository whichever repositories are in scope, and any other plan only when a repository it names is.

#### Scenario: A plan that names no repository

- **Given** a plan in the window names no repository
- **When** the person selects only the site chip
- **Then** the Tasks tab shows the plan

#### Scenario: A plan in another repository

- **Given** a plan in the window names only the app repository
- **When** the person selects only the site chip
- **Then** the Tasks tab does not show the plan

### Requirement: On the Sessions tab the chips narrow only the cut by repository

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Insights.UnitTests.SessionInsightsTests.The_repository_rows_follow_the_scope_and_the_totals_do_not, seam:dotnet:Backlog.Modules.Insights.UnitTests.SessionInsightsTests.The_series_ignores_the_repository_filter, seam:dotnet:Backlog.Modules.Insights.UnitTests.SessionInsightsTests.Tokens_by_repository_follow_the_bands_and_the_repository_scope, seam:dotnet:Backlog.Modules.Insights.UnitTests.SessionInsightsTests.The_brain_keeps_the_rows_of_no_configured_repository, integration:dotnet:Backlog.Desktop.UI.UnitTests.InsightsPaneTests.Focusing_a_repository_reaches_the_sessions_part_and_the_caption_says_what_is_out]
```

The system SHALL apply the repository chips on the Sessions tab only to the figures cut by repository, and leave every other figure unchanged by them.

#### Scenario: The repository rows follow the scope and the totals do not

- **Given** four sessions ran in the window, one of them in the site repository
- **When** the person selects only the site chip
- **Then** the chart by repository shows only site while the sessions figure still counts four

## Deltas against the previous window

```meta
type: requirements
related: [.devbook/domain/insights/features.md#deltas-against-the-previous-window]
```

> What each headline figure's delta is compared with, and when it is left out.

### Requirement: A figure is compared with the window just before it

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.InsightsDeltaPartTests.The_merged_pull_requests_tile_says_how_far_it_moved_against_the_previous_window, integration:dotnet:Backlog.Desktop.UI.UnitTests.InsightsDeltaPartTests.The_comparison_names_the_period_the_reader_picked, unit:dotnet:Backlog.Modules.Insights.UnitTests.ProductivityInsightsTests.Eight_weeks_is_compared_with_the_eight_before_it, unit:dotnet:Backlog.Modules.Insights.UnitTests.SessionInsightsTests.Eight_weeks_is_compared_with_the_eight_before_it, unit:dotnet:Backlog.Modules.Insights.UnitTests.TaskInsightsTests.A_quiet_previous_window_is_a_zero_rather_than_no_figure]
```

The system SHALL compare a headline figure over a window of N weeks with the same figure over the N weeks just before that window.

#### Scenario: Eight weeks of merged pull requests

- **Given** the person merged 30 pull requests in the 8 weeks up to today and 24 in the 8 weeks before them
- **When** the person picks the 8-week window
- **Then** the pull requests merged tile shows 30, "up 6 vs previous 8 weeks"

#### Scenario: A quiet previous window is a zero rather than no figure

- **Given** no story points were done in the 8 weeks before the window
- **When** the person picks the 8-week window
- **Then** the story points tile compares with a previous figure of zero

### Requirement: No delta without the whole previous window

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.Insights.UnitTests.SessionInsightsTests.Twenty_six_weeks_has_no_previous_agent_active_time_because_it_was_never_read, unit:dotnet:Backlog.Modules.Insights.UnitTests.SessionInsightsTests.Twelve_weeks_has_no_previous_when_the_records_begin_inside_the_twelve_before, unit:dotnet:Backlog.Modules.Insights.UnitTests.ProductivityInsightsTests.A_baseline_with_no_block_or_an_incomplete_one_gives_no_previous_figure, unit:dotnet:Backlog.Modules.Insights.UnitTests.CostInsightsTests.Copilot_has_no_previous_spend_and_is_not_asked_for_one, integration:dotnet:Backlog.Desktop.UI.UnitTests.InsightsDeltaPartTests.The_merged_pull_requests_tile_draws_no_comparison_when_there_is_no_previous_figure, integration:dotnet:Backlog.Desktop.UI.UnitTests.InsightsDeltaPartTests.The_agent_active_time_tile_compares_as_a_share_and_only_when_there_is_an_earlier_figure, integration:dotnet:Backlog.Desktop.UI.UnitTests.InsightsOverviewTests.Open_drift_reads_on_the_drift_tone_with_no_delta_or_trend]
```

The system SHALL leave out a figure's delta when its source does not hold the figure for the whole previous window.

#### Scenario: Agent-active time over 26 weeks

- **Given** session history reaches back 26 weeks
- **When** the person picks the 26-week window
- **Then** the agent-active time tile shows its figure with no delta

#### Scenario: Session records that begin inside the previous window

- **Given** the earliest activity recorded on any machine is 100 days ago
- **When** the person picks the 12-week window
- **Then** the agent-active time tile shows its figure with no delta

#### Scenario: An incomplete count of merged pull requests

- **Given** GitHub could count only part of the pull requests merged in the 12 weeks before the window
- **When** the person picks the 12-week window
- **Then** the pull requests merged tile shows its figure with no delta

#### Scenario: Copilot spend

- **Given** Copilot reports its spend for the whole month at once
- **When** the Overview shows spend this month
- **Then** Copilot's line shows its spend with no delta

#### Scenario: Drift issues open

- **Given** three devbook drift issues are open
- **When** the Overview shows the drift tile
- **Then** the tile shows 3 with no delta

### Requirement: Spend is compared with the same days of last month

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.Insights.UnitTests.CostInsightsTests.The_previous_spend_is_the_same_days_of_last_month, unit:dotnet:Backlog.Modules.Insights.UnitTests.CostInsightsTests.A_shorter_last_month_is_read_to_its_last_day, integration:dotnet:Backlog.Desktop.UI.UnitTests.InsightsDeltaPartTests.Each_spend_tile_compares_with_the_same_days_of_last_month_where_there_is_a_figure]
```

The system SHALL compare a provider's spend this month with its spend over the same days of last month, running to last month's last day when that month was shorter.

#### Scenario: The previous spend is the same days of last month

- **Given** today is 12 October 2026
- **When** the dashboard compares Anthropic's spend this month
- **Then** it compares it with Anthropic's spend from 1 to 12 September

#### Scenario: A shorter last month is read to its last day

- **Given** today is 31 March 2026
- **When** the dashboard compares Anthropic's spend this month
- **Then** it compares it with Anthropic's spend from 1 to 28 February

#### Scenario: Each spend tile compares with the same days of last month where there is a figure

- **Given** Anthropic and Copilot both reported spend last month
- **When** the Overview shows spend this month
- **Then** each line with a figure for the same days of last month carries its own comparison

## What needs you

```meta
type: requirements
related: [.devbook/domain/insights/features.md#what-needs-you]
```

> The order of Needs you, its rework threshold, its empty list and its links.

### Requirement: Needs you lists its items in rule order

```meta
type: requirement
tests: seam:dotnet:Backlog.Modules.Insights.UnitTests.AttentionInsightsTests.The_items_come_in_rule_order_drift_roadmap_budget_rework
```

The system SHALL list the items that need the person in this order: devbook units whose sync failed or whose verdict is conflict, roadmap items behind pace, providers projected past their monthly budget, and rework.

#### Scenario: One item of every kind

- **Given** a conflicting devbook unit, a roadmap item behind pace, a provider past its budget and half the reviewed pull requests back
- **When** the Overview shows Needs you
- **Then** it lists the unit, the roadmap item, the provider and the rework, in that order

### Requirement: Rework needs you above a quarter of the reviewed pull requests

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Insights.UnitTests.AttentionInsightsTests.Rework_needs_you_when_more_than_a_quarter_of_reviewed_pull_requests_came_back_after_review, seam:dotnet:Backlog.Modules.Insights.UnitTests.AttentionInsightsTests.Rework_just_over_a_quarter_needs_you, seam:dotnet:Backlog.Modules.Insights.UnitTests.AttentionInsightsTests.Rework_of_exactly_a_quarter_does_not_need_you, seam:dotnet:Backlog.Modules.Insights.UnitTests.AttentionInsightsTests.Rework_divides_by_reviewed_not_merged_pull_requests, seam:dotnet:Backlog.Modules.Insights.UnitTests.AttentionInsightsTests.Rework_over_no_reviewed_pull_requests_does_not_need_you]
```

The system SHALL list rework under Needs you only when more than 25% of the pull requests reviewed in the window came back after review.

#### Scenario: More than a quarter came back

- **Given** 6 of the 20 pull requests reviewed in the window came back after review
- **When** the Overview shows Needs you
- **Then** it lists "6 pull requests came back after review"

#### Scenario: Just over a quarter came back

- **Given** 25 of the 99 pull requests reviewed in the window came back after review
- **When** the Overview shows Needs you
- **Then** it lists the rework

#### Scenario: Exactly a quarter came back

- **Given** 5 of the 20 pull requests reviewed in the window came back after review
- **When** the Overview shows Needs you
- **Then** it does not list the rework

#### Scenario: The share is of reviewed, not merged, pull requests

- **Given** 6 of the 24 pull requests reviewed in the window came back after review, against 20 merged
- **When** the Overview shows Needs you
- **Then** it does not list the rework

#### Scenario: No pull request was reviewed

- **Given** 12 pull requests were merged in the window and none was reviewed
- **When** the Overview shows Needs you
- **Then** it does not list the rework

### Requirement: An empty list says nothing needs you

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Insights.UnitTests.AttentionInsightsTests.Nothing_needs_you_when_every_source_answers_clean, integration:dotnet:Backlog.Desktop.UI.UnitTests.InsightsOverviewTests.Needs_you_says_nothing_needs_you_when_nothing_qualifies, integration:dotnet:Backlog.Desktop.UI.UnitTests.InsightsOverviewTests.Needs_you_names_the_skipped_sources_under_an_empty_list]
```

The system SHALL show "Nothing needs you." in Needs you when no item qualifies.

#### Scenario: Every source answered and nothing qualifies

- **Given** every source Needs you reads answered without raising an item
- **When** the Overview shows Needs you
- **Then** it shows "Nothing needs you." and nothing else

#### Scenario: A source could not be read

- **Given** no rule raised an item while the month-end projection could not be read
- **When** the Overview shows Needs you
- **Then** it shows "Nothing needs you." followed by the reason the projection could not be read

### Requirement: A Needs you item opens the tab it links to

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.InsightsOverviewTests.A_needs_you_item_opens_the_tab_it_links_to, integration:dotnet:Backlog.Desktop.UI.UnitTests.InsightsOverviewBoardTests.Needs_you_says_everything_else_is_fine_and_links_with_the_rules_action]
```

The system SHALL open the tab holding an item's evidence when the person follows a Needs you item's link.

#### Scenario: A needs you item opens the tab it links to

- **Given** Needs you lists a roadmap item behind pace
- **When** the person follows the item's link
- **Then** the dashboard shows the Tasks tab

#### Scenario: Needs you says everything else is fine and links with the rules action

- **Given** Anthropic is projected past its budget
- **When** the Overview shows Needs you
- **Then** the item's link reads "See spend over time"

## Spend against a monthly budget

```meta
type: requirements
related: [.devbook/domain/insights/features.md#spend-against-a-monthly-budget]
```

> How the month-end projection is worked out and what Copilot's spend holds, shown
> in August 2026, a month of 31 days.

### Requirement: The month-end projection runs on the last seven days

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.Insights.UnitTests.SpendProjectionTests, integration:dotnet:Backlog.Desktop.UI.UnitTests.InsightsCostPartsTests.A_card_shows_spend_of_budget_with_a_projected_marker_and_says_it_will_pass]
```

The system SHALL project a provider's month-end spend as its month-to-date spend plus its average daily spend over this month's last seven days through today, times the days left after today.

#### Scenario: The first day of the month

- **Given** Anthropic reported 3 on 1 August and nothing before it this month
- **When** the dashboard projects Anthropic's spend on 1 August
- **Then** it projects 93: the 3 so far plus 3 a day for the 30 days left

#### Scenario: Fewer than seven days into the month

- **Given** Anthropic reported 500 on 31 July and 12 over 1 to 4 August
- **When** the dashboard projects Anthropic's spend on 4 August
- **Then** it projects 93: the 12 so far plus 3 a day for the 27 days left

#### Scenario: Later in the month

- **Given** Anthropic reported 100 on 2 August and 14 over 13 to 19 August
- **When** the dashboard projects Anthropic's spend on 19 August
- **Then** it projects 138: the 114 so far plus 2 a day for the 12 days left

#### Scenario: The last day of the month

- **Given** Anthropic reported 10 on 31 August
- **When** the dashboard projects Anthropic's spend on 31 August
- **Then** it projects 10, the spend so far

### Requirement: Each provider's spend stands alone

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.InsightsHeadlinesTests.Cost_for_several_providers_is_one_clause_each, integration:dotnet:Backlog.Desktop.UI.UnitTests.InsightsOverviewTests.The_spend_tile_shows_a_line_per_provider_and_warns_when_one_will_pass_its_budget, unit:dotnet:Backlog.Modules.Insights.UnitTests.CostInsightsTests.Two_currencies_are_not_added_together]
```

The system SHALL show each spend provider's spend on its own wherever the dashboard shows spend, adding providers only in the spend-over-time chart.

#### Scenario: Cost for several providers is one clause each

- **Given** Anthropic and Copilot both reported spend this month
- **When** the person opens the Cost tab
- **Then** the headline gives one clause per provider in its own currency

#### Scenario: The spend tile shows a line per provider and warns when one will pass its budget

- **Given** Anthropic and Copilot both reported spend this month
- **When** the Overview shows spend this month
- **Then** the tile shows one line per provider with no total

#### Scenario: Two currencies are not added together

- **Given** Anthropic reports in euros while Copilot reports in US dollars
- **When** the Cost tab draws spend over time
- **Then** the chart says it cannot add them and draws nothing

### Requirement: Copilot spend is what GitHub charged

```meta
type: requirement
tests: seam:dotnet:Backlog.Infrastructure.GitHub.UnitTests.GitHubBillingClientTests.Net_figures_are_read_rather_than_gross_ones
```

The system SHALL show as Copilot spend the net amount GitHub reports, after the plan's included allowance, rather than the gross amount.

#### Scenario: Net figures are read rather than gross ones

- **Given** GitHub reports 12 gross and 4 net for August
- **When** the dashboard shows Copilot's spend
- **Then** it shows 4

### Requirement: Copilot spend adds up every GitHub account on the machine

```meta
type: requirement
tests: [seam:dotnet:Backlog.Infrastructure.GitHub.UnitTests.GitHubBillingClientTests.Every_configured_account_is_read_once_and_the_bills_are_added_up, seam:dotnet:Backlog.Infrastructure.GitHub.UnitTests.GitHubBillingClientTests.A_configured_account_is_read_even_when_nobody_is_signed_in, seam:dotnet:Backlog.Infrastructure.GitHub.UnitTests.GitHubBillingClientTests.An_account_github_refuses_leaves_the_others_figures_standing]
```

The system SHALL show as Copilot spend the sum over the signed-in GitHub account and every configured one GitHub answers for, each account once.

#### Scenario: Every configured account is read once and the bills are added up

- **Given** GitHub reports 4 for the signed-in account and 2.50 for a second configured one
- **When** the dashboard shows Copilot's spend
- **Then** it shows 6.50

#### Scenario: The signed-in account is also configured

- **Given** the only configured account is the signed-in one, for which GitHub reports 4
- **When** the dashboard shows Copilot's spend
- **Then** it shows 4

#### Scenario: An account GitHub refuses leaves the others figures standing

- **Given** GitHub reports 4 for one account and refuses the other
- **When** the dashboard shows Copilot's spend
- **Then** it shows 4

## The weekly brief

```meta
type: requirements
related: [.devbook/domain/insights/features.md#the-weekly-brief]
```

> Which week the brief reports, what its title names, and what a week paged back to
> shows.

### Requirement: The brief opens on the last completed week

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.WeeklyBriefSentencesTests.The_reported_week_is_the_last_completed_one_and_reads_back_eight_bars, integration:dotnet:Backlog.Desktop.UI.UnitTests.InsightsWeeklyBriefTests.Read_as_brief_shows_the_brief_in_place_of_the_tabs_and_open_overview_brings_them_back]
```

The system SHALL open the weekly brief on the last completed Monday-to-Sunday week.

#### Scenario: The reported week is the last completed one and reads back eight bars

- **Given** today is Wednesday 14 October 2026
- **When** the person opens the weekly brief
- **Then** it reports week 41 with the eight weeks up to it as bars

#### Scenario: Read as brief shows the brief in place of the tabs and open overview brings them back

- **Given** the dashboard shows the Overview
- **When** the person presses "Read as brief"
- **Then** the brief shows in place of the tabs

### Requirement: The brief's title names the best or quietest shipping week

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.WeeklyBriefSentencesTests.The_title_names_the_best_shipping_week_of_the_quarter, unit:dotnet:Backlog.Desktop.UI.UnitTests.WeeklyBriefSentencesTests.The_title_names_the_quietest_shipping_week_of_the_quarter, unit:dotnet:Backlog.Desktop.UI.UnitTests.WeeklyBriefSentencesTests.Otherwise_the_title_is_the_weeks_counts, integration:dotnet:Backlog.Desktop.UI.UnitTests.InsightsWeeklyBriefTests.Each_block_fills_its_template_from_the_reported_week_and_draws_eight_weeks]
```

The system SHALL title the brief by how the reported week's merges rank among the weeks read up to it: best for the most, quietest for the fewest, and the week's counts in between or when all are equal.

#### Scenario: The title names the best shipping week of the quarter

- **Given** the reported week merged 23 pull requests and no earlier week read merged as many
- **When** the weekly brief is shown
- **Then** its title is "Your best shipping week this quarter."

#### Scenario: The title names the quietest shipping week of the quarter

- **Given** the reported week merged 9 pull requests and every earlier week read merged more
- **When** the weekly brief is shown
- **Then** its title is "Your quietest shipping week this quarter."

#### Scenario: Otherwise the title is the weeks counts

- **Given** the reported week merged 18 pull requests and 14 story points were done, between a busier and a quieter week
- **When** the weekly brief is shown
- **Then** its title is "18 pull requests merged, 14 story points done."

#### Scenario: Every week merged the same number

- **Given** every week read merged 1 pull request, the reported week with 1 story point done
- **When** the weekly brief is shown
- **Then** its title is "1 pull request merged, 1 story point done."

### Requirement: Only the opening week's title counts the cost

```meta
type: requirement
tests: integration:dotnet:Backlog.Desktop.UI.UnitTests.InsightsBriefFiguresTests.The_title_adds_at_a_cost_when_a_provider_passes_its_budget
```

The system SHALL add ", at a cost" to the brief's title only on the last completed week and only while a provider is projected past its budget.

#### Scenario: The title adds at a cost when a provider passes its budget

- **Given** Anthropic is projected past its budget
- **When** the brief shows the last completed week
- **Then** its title ends ", at a cost"

#### Scenario: A week paged back to

- **Given** Anthropic is projected past its budget
- **When** the person pages the brief back one week
- **Then** its title does not say ", at a cost"

### Requirement: An earlier week shows its own figures

```meta
type: requirement
tests: integration:dotnet:Backlog.Desktop.UI.UnitTests.InsightsBriefFiguresTests.An_earlier_week_shows_its_own_figures_not_the_months
```

The system SHALL show a week paged back to with its own points done and spend, rather than the running totals of the plan and the month.

#### Scenario: An earlier week shows its own figures not the months

- **Given** the brief opened on week 41
- **When** the person pages back to week 40
- **Then** the Plan and Cost blocks show week 40's own points and spend

## The longest sessions

```meta
type: requirements
related: [.devbook/domain/insights/features.md#the-longest-sessions]
```

> Which sessions the longest sessions list holds.

### Requirement: The longest sessions are the six with the most agent-active time

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.Insights.UnitTests.SessionInsightsTests.The_longest_sessions_are_the_six_with_the_most_agent_active_time_in_the_window, unit:dotnet:Backlog.Modules.Insights.UnitTests.SessionInsightsTests.The_longest_sessions_follow_the_machine_filter, integration:dotnet:Backlog.Desktop.UI.UnitTests.InsightsSessionsTabTests.The_longest_sessions_read_to_the_minute_and_link_to_all_of_them]
```

The system SHALL list, longest first, the six sessions with the most agent-active time in the window and on the machines in scope.

#### Scenario: The longest sessions are the six with the most agent active time in the window

- **Given** the window holds 64 sessions
- **When** the Sessions tab is shown
- **Then** it lists the six with the most agent-active time, longest first

#### Scenario: The longest sessions follow the machine filter

- **Given** the person picked one machine
- **When** the Sessions tab is shown
- **Then** it lists only sessions that ran on that machine

#### Scenario: The longest sessions read to the minute and link to all of them

- **Given** the longest session was agent-active for 2 hours 40 minutes
- **When** the Sessions tab is shown
- **Then** its row reads "2 h 40 m" above a link reading "All 64 sessions →"

## Hours worked

```meta
type: requirements
related: [.devbook/domain/insights/features.md#hours-worked]
```

> How the Hours worked part splits the actual hours.

### Requirement: Actual hours split at the edges of office hours

```meta
type: requirement
tests: seam:dotnet:Backlog.Modules.Insights.UnitTests.FileSystem.AgentActivityHoursWorkedSourceTests.A_stretch_past_the_end_of_the_day_splits_at_it
```

The system SHALL show for each day in the dashboard's window the person's actual hours split into the time inside that date's office hours and the time outside them, beside the date's planned hours.

#### Scenario: A stretch past the end of the day splits at it

- **Given** the person worked from 16:00 to 19:00 on Thursday 8 October
- **When** the Hours worked part shows that day
- **Then** it shows 1.5 hours inside office hours and 1.5 outside, against 8.5 planned

### Requirement: A blocked date counts all its work outside

```meta
type: requirement
tests: seam:dotnet:Backlog.Modules.Insights.UnitTests.FileSystem.AgentActivityHoursWorkedSourceTests.A_blocked_date_counts_all_its_work_outside_and_plans_nothing
```

The system SHALL count every actual hour on a date the person blocked as outside office hours.

#### Scenario: A blocked date counts all its work outside and plans nothing

- **Given** the person worked from 10:00 to 12:00 on Friday 9 October, a date they blocked
- **When** the Hours worked part shows that day
- **Then** it shows 2 hours outside office hours, none inside and none planned

### Requirement: An unblocked date has its weekday's office hours

```meta
type: requirement
tests: seam:dotnet:Backlog.Modules.Insights.UnitTests.FileSystem.AgentActivityHoursWorkedSourceTests.An_unblocked_saturday_uses_the_stored_saturday_times
```

The system SHALL take as the office hours of a date the person unblocked the start and end its weekday stores in the weekly pattern.

#### Scenario: An unblocked Saturday uses the stored Saturday times

- **Given** the person worked from 13:00 to 15:00 on Saturday 10 October, unblocked with Saturday stored as 10:00 to 14:00
- **When** the Hours worked part shows that day
- **Then** it shows 1 hour inside office hours and 1 outside, against 4 planned

### Requirement: A week sums its days

```meta
type: requirement
tests: seam:dotnet:Backlog.Modules.Insights.UnitTests.HoursWorkedInsightsTests.A_week_sums_its_days
```

The system SHALL show for each week in the dashboard's window the sum of its days' time inside office hours, time outside them, and planned hours.

#### Scenario: A week sums its days

- **Given** week 41's only work is 16:00 to 19:00 on Thursday and 10:00 to 12:00 on Friday, which was blocked
- **When** the Hours worked part shows week 41
- **Then** it shows 1.5 hours inside office hours and 3.5 outside, against 34 planned

## Drift at a glance

```meta
type: requirements
related: [.devbook/domain/insights/features.md#drift-at-a-glance]
```

> How the drift issues stand beside the units on the Devbook tab.

### Requirement: Unreadable issues leave the units standing

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.Insights.UnitTests.DriftInsightsTests.Issues_that_cannot_be_read_leave_the_units_standing_and_say_why, integration:dotnet:Backlog.Desktop.UI.UnitTests.InsightsDriftPartTests.Issues_github_cannot_read_show_a_dash_not_a_zero_and_the_units_stay]
```

The system SHALL show the units' last verdicts with the reason when the drift issues could not be read.

#### Scenario: Issues that cannot be read leave the units standing and say why

- **Given** GitHub could not be read for the drift issues
- **When** the Devbook tab is shown
- **Then** it lists the units with the reason the issues are missing

#### Scenario: Issues github cannot read show a dash not a zero and the units stay

- **Given** GitHub could not be read for the drift issues
- **When** the Devbook tab is shown
- **Then** the open issue count is a dash

### Requirement: Failed syncs lead the drift issues

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.InsightsDriftPartTests.A_unit_whose_drift_issue_carries_sync_failed_says_so_and_the_issue_leads, unit:dotnet:Backlog.Modules.Insights.UnitTests.DriftInsightsTests.A_unit_whose_drift_issue_carries_sync_failed_is_marked]
```

The system SHALL list the drift issues labelled sync-failed before the other open drift issues and mark the unit each one names.

#### Scenario: A unit whose drift issue carries sync failed says so and the issue leads

- **Given** two drift issues are open with only the second labelled sync-failed
- **When** the Devbook tab is shown
- **Then** the sync-failed issue is listed first

#### Scenario: A unit whose drift issue carries sync failed is marked

- **Given** a unit's drift issue is labelled sync-failed
- **When** the Devbook tab is shown
- **Then** the unit's row says its sync failed

## Whether each plan will land in its window

```meta
type: requirements
related: [.devbook/domain/insights/features.md#whether-each-plan-will-land-in-its-window]
```

> Where a finished bar ends, what counts as behind and when a plan has no pace.

### Requirement: A finished plan's bar ends where its work landed

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.InsightsPaneTests.A_finished_bar_ends_where_its_work_landed_not_at_its_planned_end, unit:dotnet:Backlog.Modules.Insights.UnitTests.TaskInsightsTests.A_finished_item_planned_to_end_later_does_not_stretch_the_timeline]
```

The system SHALL end a finished plan's timeline bar in the week its work landed rather than at its planned end.

#### Scenario: A finished bar ends where its work landed not at its planned end

- **Given** a plan planned to end in week 44 finished its work in week 41
- **When** the Tasks tab draws the timeline
- **Then** the plan's bar ends in week 41

#### Scenario: A finished item planned to end later does not stretch the timeline

- **Given** the only plan finished in week 41 though planned to end in week 50
- **When** the Tasks tab draws the timeline
- **Then** the axis does not run to week 50

### Requirement: Behind pace counts every plan the same way

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.InsightsOverviewBoardTests.The_points_tile_counts_overdue_items_as_behind_as_their_chips_do, integration:dotnet:Backlog.Desktop.UI.UnitTests.InsightsOverviewTests.Story_points_and_the_roadmap_rows_say_which_items_are_behind]
```

The system SHALL count a plan as behind pace wherever the dashboard counts plans when its projection ends after its window or its window has ended with work still open.

#### Scenario: The points tile counts overdue items as behind as their chips do

- **Given** one plan's window ended with work still open
- **When** the Overview is shown
- **Then** the story points tile counts one item behind pace

#### Scenario: Story points and the roadmap rows say which items are behind

- **Given** one plan's projection ends after its window
- **When** the Overview is shown
- **Then** that plan's roadmap row reads Behind

### Requirement: A plan has no pace only when no part with work left has one

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.Insights.UnitTests.TaskInsightsTests.There_is_no_pace_only_when_no_part_with_work_left_has_one, integration:dotnet:Backlog.Desktop.UI.UnitTests.InsightsPaneTests.An_item_in_two_repositories_says_the_pace_of_each_part_it_was_projected_at]
```

The system SHALL read a plan as having no pace only when none of its parts with work left has a pace in use.

#### Scenario: There is no pace only when no part with work left has one

- **Given** a plan's part in the app repository has a pace while its part in the site repository has none
- **When** the Tasks tab reads the plan's outlook
- **Then** the plan is projected rather than read as having no pace

#### Scenario: An item in two repositories says the pace of each part it was projected at

- **Given** a plan's parts run at 8 points a week in app and 4 in site
- **When** the Tasks tab shows the plan's outlook
- **Then** it reads "app 8, site 4 points a week"
