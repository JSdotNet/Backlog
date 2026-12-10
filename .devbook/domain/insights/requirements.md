# Requirements

```meta
type: requirements
related: [.devbook/domain/insights/features.md]
```

> What this context's features guarantee, one chapter per feature. Each
> requirement is one SHALL sentence with the scenarios that prove it.

The scenarios use the default working week: Monday to Friday 09:00 to 17:30, 8.5
hours a day and 42.5 a week. Week 41 runs from Monday 5 to Sunday 11 October
2026. No weekly usage reset is set or detected, so the dashboard's weeks are
calendar weeks.

## Six tabs and what each answers

```meta
type: requirements
related: [.devbook/domain/insights/features.md#six-tabs-and-what-each-answers]
```

> The requirements of the dashboard's tabs. The feature chapter says what each tab
> answers; this says the order they come in and which one the pane opens on.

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
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.InsightsPaneTests.The_sections_are_a_tablist_that_opens_on_overview, integration:dotnet:Backlog.Desktop.UI.UnitTests.InsightsPaneTests.A_pane_opened_again_starts_on_overview]
```

The system SHALL show the Overview tab each time the dashboard pane opens, whichever tab was shown when it last closed.

#### Scenario: The first time the pane opens

- **Given** the dashboard is switched on
- **When** the person opens the dashboard
- **Then** the Overview tab is selected and its panel is shown

#### Scenario: The pane opened again after the Cost tab

- **Given** the person had the Cost tab selected when they closed the dashboard
- **When** they open the dashboard again
- **Then** the Overview tab is selected and the Cost tab is not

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

## The header and its controls

```meta
type: requirements
related: [.devbook/domain/insights/features.md#the-header-and-its-controls]
```

> The requirements of the pane's header. The feature chapter says what the header
> holds; this says how its sentence is written and where its controls apply.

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

## Deltas against the previous window

```meta
type: requirements
related: [.devbook/domain/insights/features.md#deltas-against-the-previous-window]
```

> The requirements of the deltas on the headline figures. The feature chapter says
> which figures carry one and how each is shown; this says what each is compared with
> and when it is left out.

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

- **Given** the earliest activity recorded on any machine is 100 days ago, and the agents were active for 40 hours in the last 12 weeks
- **When** the person picks the 12-week window
- **Then** the agent-active time tile shows 40 hours with no delta, because the 12 weeks before began 168 days ago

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

- **Given** Anthropic and Azure AI Foundry both reported spend last month
- **When** the Overview shows spend this month
- **Then** each of their lines carries its own comparison

## What needs you

```meta
type: requirements
related: [.devbook/domain/insights/features.md#what-needs-you]
```

> The requirements of Needs you on the Overview. The feature chapter says what each
> rule reads and how an item reads; this says the order, the rework threshold and the
> empty list.

### Requirement: Needs you lists its items in rule order

```meta
type: requirement
tests: unit:dotnet:Backlog.Modules.Insights.UnitTests.AttentionInsightsTests.The_items_come_in_rule_order_drift_roadmap_budget_rework
```

The system SHALL list the items that need the person in this order: devbook units whose sync failed or whose verdict is conflict, roadmap items behind pace, providers projected past their monthly budget, and rework.

#### Scenario: One item of every kind

- **Given** a devbook unit's last verdict is conflict, a roadmap item is behind pace, Anthropic is projected past its budget, and 5 of 10 reviewed pull requests came back after review
- **When** the Overview shows Needs you
- **Then** it lists the devbook unit first, then the roadmap item, then Anthropic, then the rework

### Requirement: Rework needs you above a quarter of the reviewed pull requests

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.Insights.UnitTests.AttentionInsightsTests.Rework_needs_you_when_more_than_a_quarter_of_reviewed_pull_requests_came_back_after_review, unit:dotnet:Backlog.Modules.Insights.UnitTests.AttentionInsightsTests.Rework_just_over_a_quarter_needs_you, unit:dotnet:Backlog.Modules.Insights.UnitTests.AttentionInsightsTests.Rework_of_exactly_a_quarter_does_not_need_you, unit:dotnet:Backlog.Modules.Insights.UnitTests.AttentionInsightsTests.Rework_divides_by_reviewed_not_merged_pull_requests, unit:dotnet:Backlog.Modules.Insights.UnitTests.AttentionInsightsTests.Rework_over_no_reviewed_pull_requests_does_not_need_you]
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

- **Given** 20 pull requests were merged and 24 reviewed in the window, and 6 came back after review
- **When** the Overview shows Needs you
- **Then** it does not list the rework, because 6 of 24 is exactly a quarter

#### Scenario: No pull request was reviewed

- **Given** 12 pull requests were merged in the window and none was reviewed
- **When** the Overview shows Needs you
- **Then** it does not list the rework

### Requirement: An empty list says nothing needs you

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.Insights.UnitTests.AttentionInsightsTests.Nothing_needs_you_when_every_source_answers_clean, integration:dotnet:Backlog.Desktop.UI.UnitTests.InsightsOverviewTests.Needs_you_says_nothing_needs_you_when_nothing_qualifies, integration:dotnet:Backlog.Desktop.UI.UnitTests.InsightsOverviewTests.Needs_you_names_the_skipped_sources_under_an_empty_list]
```

The system SHALL show "Nothing needs you." in Needs you when no item qualifies.

#### Scenario: Every source answered and nothing qualifies

- **Given** every source Needs you reads answered, and no rule raised an item
- **When** the Overview shows Needs you
- **Then** it shows "Nothing needs you." and nothing else

#### Scenario: A source could not be read

- **Given** the month-end projection could not be read, and no other rule raised an item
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

> The requirements of the month-end projection. The feature chapter says how the Cost
> tab shows it; this says how it is worked out. The scenarios are in August 2026, a
> month of 31 days.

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

- **Given** Anthropic reported 500 on 31 July, and 2, nothing, 4 and 6 on 1 to 4 August
- **When** the dashboard projects Anthropic's spend on 4 August
- **Then** it projects 93: the 12 so far plus an average of 3 a day over the four days for the 27 days left

#### Scenario: Later in the month

- **Given** Anthropic reported 100 on 2 August, 7 on 13 August and 7 on 19 August
- **When** the dashboard projects Anthropic's spend on 19 August
- **Then** it projects 138: the 114 so far plus an average of 2 a day over 13 to 19 August for the 12 days left

#### Scenario: The last day of the month

- **Given** Anthropic reported 10 on 31 August and has a budget of 5
- **When** the dashboard projects Anthropic's spend on 31 August
- **Then** it projects 10, the spend so far, and says Anthropic will pass its budget

### Requirement: Each provider's spend stands alone

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.InsightsHeadlinesTests.Cost_for_several_providers_is_one_clause_each, integration:dotnet:Backlog.Desktop.UI.UnitTests.InsightsOverviewTests.The_spend_tile_shows_a_line_per_provider_and_warns_when_one_will_pass_its_budget, unit:dotnet:Backlog.Modules.Insights.UnitTests.CostInsightsTests.Two_currencies_are_not_added_together]
```

The system SHALL show each spend provider's spend on its own wherever the dashboard shows spend, adding providers only in the spend-over-time chart.

#### Scenario: Cost for several providers is one clause each

- **Given** Anthropic and Azure AI Foundry both reported spend this month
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

## The weekly brief

```meta
type: requirements
related: [.devbook/domain/insights/features.md#the-weekly-brief]
```

> The requirements of the weekly brief. The feature chapter says what the brief
> holds; this says which week it reports and what a week paged back to shows.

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

> The requirements of the longest sessions list. The feature chapter says what a row
> shows; this says which sessions it holds.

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

> The requirements of the dashboard's Hours worked part. The feature chapter
> says what the part shows and why; this says how it splits the actual hours.

### Requirement: Actual hours split at the edges of office hours

```meta
type: requirement
```

The system SHALL show for each day in the dashboard's window the person's actual hours split into the time inside that date's office hours and the time outside them, beside the date's planned hours.

#### Scenario: A stretch that runs past the end of the day

- **Given** the person worked one stretch from 16:00 to 19:00 on Thursday 8 October, a day worked from 09:00 to 17:30
- **When** the dashboard shows that day in the Hours worked part
- **Then** it shows 1.5 hours inside office hours and 1.5 hours outside, against 8.5 hours planned

### Requirement: A blocked date counts all its work outside

```meta
type: requirement
```

The system SHALL count every actual hour on a date the person blocked as outside office hours.

#### Scenario: Work on a blocked Friday

- **Given** the person blocked Friday 9 October and worked one stretch from 10:00 to 12:00 on it
- **When** the dashboard shows that day in the Hours worked part
- **Then** it shows no time inside office hours and 2 hours outside, against no planned hours

### Requirement: An unblocked date has its weekday's office hours

```meta
type: requirement
```

The system SHALL take as the office hours of a date the person unblocked the start and end its weekday stores in the weekly pattern.

#### Scenario: Work on an unblocked Saturday

- **Given** Saturday stores 10:00 to 14:00, the person unblocked Saturday 10 October, and worked one stretch from 13:00 to 15:00 on it
- **When** the dashboard shows that day in the Hours worked part
- **Then** it shows 1 hour inside office hours and 1 hour outside, against 4 hours planned

### Requirement: A week sums its days

```meta
type: requirement
```

The system SHALL show for each week in the dashboard's window the sum of its days' time inside office hours, time outside them, and planned hours.

#### Scenario: A week with a late day and a blocked day

- **Given** in week 41 the person worked from 16:00 to 19:00 on Thursday 8 October and from 10:00 to 12:00 on Friday 9 October, which they blocked, and worked no other stretch
- **When** the dashboard shows week 41 in the Hours worked part
- **Then** it shows 1.5 hours inside office hours and 3.5 hours outside, against 34 hours planned

## Drift at a glance

```meta
type: requirements
related: [.devbook/domain/insights/features.md#drift-at-a-glance]
```

> The requirements of the Devbook tab. The feature chapter says what it shows; this
> says how the drift issues stand beside the units.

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

> The requirements of the roadmap timeline. The feature chapter draws how an outlook
> is decided; this says where a finished bar ends, what counts as behind and when a
> plan has no pace.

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

## Asking AI about a part

```meta
type: requirements
related: [.devbook/domain/insights/features.md#asking-ai-about-a-part]
```

> The requirements of a dashboard part's Ask AI control. The feature chapter says
> what the assistant reads; this says what the control begins and when it is shown.

### Requirement: A part's Ask AI begins a question naming the part

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.HomeWorkspaceSurfaceTests.A_dashboard_parts_ask_ai_opens_the_panel_on_the_dashboard_with_a_question_naming_the_part, integration:dotnet:Backlog.Desktop.UI.UnitTests.HomeWorkspaceSurfaceTests.A_dashboard_parts_ask_ai_clears_an_earlier_answer, integration:dotnet:Backlog.Desktop.UI.UnitTests.HomeWorkspaceSurfaceTests.A_dashboard_parts_ask_ai_ends_an_ask_in_flight, integration:dotnet:Backlog.Desktop.UI.UnitTests.InsightsPartFrameTests]
```

The system SHALL open the assistant on Insights with the question begun `About the "<part>" chart: ` when the person presses an Insights part's Ask AI.

#### Scenario: Asking about the Throughput part

- **Given** the assistant is switched on and the dashboard is open
- **When** the person presses Ask AI on the Throughput part
- **Then** the assistant opens on Insights with the question `About the "Throughput" chart: ` for the person to finish

#### Scenario: An answer from an earlier question is on screen

- **Given** the assistant shows an answer to an earlier question
- **When** the person presses Ask AI on the Throughput part
- **Then** the earlier answer is cleared and the question begins `About the "Throughput" chart: `

### Requirement: No part offers Ask AI while the assistant is off

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.HomeWorkspaceSurfaceTests.No_dashboard_part_offers_ask_ai_while_the_assistant_is_off, integration:dotnet:Backlog.Desktop.UI.UnitTests.InsightsPartFrameTests.Without_a_handler_cascaded_the_frame_draws_no_ask_ai]
```

The system SHALL show no Ask AI control on any dashboard part while the AI assistant is switched off.

#### Scenario: The assistant is switched off

- **Given** the AI assistant is switched off
- **When** the person opens the dashboard
- **Then** no part shows an Ask AI control

### Requirement: The assistant reads every tab's figures

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.InsightsAiContentSourceTests.The_figures_of_every_tab_come_first_one_line_each_in_a_fixed_order, integration:dotnet:Backlog.Desktop.UI.UnitTests.InsightsAiContentSourceTests.An_unavailable_insight_is_a_line_saying_so_and_the_others_are_still_sent]
```

The system SHALL give the assistant one line of figures for every part on every tab, whichever part's Ask AI the person pressed.

#### Scenario: The figures of every tab come first one line each in a fixed order

- **Given** the assistant is switched on
- **When** the person asks about the Throughput part
- **Then** the assistant reads a line for every part of every tab

#### Scenario: An unavailable insight is a line saying so and the others are still sent

- **Given** the spend could not be read
- **When** the person asks about the Throughput part
- **Then** the assistant reads the spend's reason beside every other part's figures
