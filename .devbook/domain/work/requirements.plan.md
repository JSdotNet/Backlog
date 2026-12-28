# Planning work that has no task yet

```meta
type: requirements
related: [.devbook/domain/work/features.plan.md]
```

> What the plan's features guarantee, one chapter per feature. Each requirement is
> one SHALL sentence with the scenarios that prove it.

The scenarios that place a plan in time use the default working week: Monday to
Friday 09:00 to 17:30, 8.5 hours a day and 42.5 a week. Friday 9 October 2026 is in
week 41.

## Planning work that has no task yet

```meta
type: requirements
related: [.devbook/domain/work/features.plan.md#planning-work-that-has-no-task-yet]
```

> The item's rules are its
> [invariants](domain.plan.invariants.md#invariant-gathered-tasks-outrank-a-completion-by-hand).

The scenarios plan "Write the launch post" from Monday 5 to Friday 9 October, and
read the roadmap on Monday 12 October.

### Requirement: Complete is offered only while no task carries the plan

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapPlanViewTests.AnOpenTaskLessItem_OffersToComplete_NeverToOpenInTasks, unit:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapPlanViewTests.AnItemTasksCarry_OffersToOpenThemInTasks_NamedForTheItem, integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapBandEditingTests.CompletingFromTheEditor_StoresTheDay_AndDrawsTheBarDone]
```

The system SHALL offer Complete on a plan that no task carries and that is open, and record the day the person completes it as its completion date.

#### Scenario: Completing a task-less plan

- **Given** "Write the launch post" gathers no task and is open
- **When** the person chooses Complete at the end of its bar
- **Then** the plan is completed on Monday 12 October
- **And** its bar stays from Monday 5 to Friday 9 October

#### Scenario: A plan that gathers only a devbook chapter

- **Given** "Write the launch post" gathers one devbook chapter and no task
- **When** the person opens its editor
- **Then** the editor offers Complete

#### Scenario: A plan a task carries

- **Given** a task is filed under "Write the launch post"
- **When** the person opens its editor
- **Then** neither the editor nor the bar offers Complete

### Requirement: The editor offers what fits the plan

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapBandEditingTests.OpenInTasksIsNotOfferedForAnItemNoTaskCarries, integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapBandEditingTests.OpenInTasksIsOfferedForAnExistingItemWithATag_WhenTheShellCanOpenIt, integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapBandEditingTests.CompleteRaisesTheItemsId_ForWorkNoTaskCarries, integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapBandEditingTests.ReopenIsOfferedInsteadOfComplete_OnceTheWorkWasCompleted, integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapBandEditingTests.CompleteIsNotOfferedForNewWork, integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapBandEditingTests.ReopeningFromTheEditor_ClearsTheDay]
```

A plan's editor SHALL offer Open in Tasks only while tasks carry the plan, Complete only while no task does and it is open, and Reopen only while it is completed by hand.

#### Scenario: A plan completed by hand

- **Given** "Write the launch post" gathers no task and was completed on Friday 9 October
- **When** the person opens its editor
- **Then** the editor offers Reopen
- **And** it offers neither Complete nor Open in Tasks

#### Scenario: Reopening

- **Given** "Write the launch post" was completed on Friday 9 October
- **When** the person chooses Reopen in its editor
- **Then** the plan is open again and has no completion date

### Requirement: A plan completed by hand is drawn finished where it was planned

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapPlanViewTests.ATaskLessItemCompletedByHand_IsDrawnFinished_WhereItWasPlanned_AndNeverOverdue, unit:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapPlanViewTests.ATaskLessItemCompletedByHand_IsDrawnFinished_WithoutAForecastToo, integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapBandEditingTests.CompletingFromTheEditor_StoresTheDay_AndDrawsTheBarDone]
```

The system SHALL draw a plan completed by hand over its planned window, locked and in the done style [every finished part wears](#requirement-a-finished-part-is-drawn-as-done), and never as overdue or as work with no task yet.

#### Scenario: A plan completed after its window ended

- **Given** the task-less "Write the launch post" was completed on Monday 12 October
- **When** the roadmap draws the plan
- **Then** its bar runs from Monday 5 to Friday 9 October in the done style
- **And** it is locked with no overdue alert or task-less outline

### Requirement: The dashboard reads a plan completed by hand as finished

```meta
type: requirement
related: [.devbook/domain/insights/features.md#whether-each-plan-will-land-in-its-window]
tests: [unit:dotnet:Backlog.Modules.Insights.UnitTests.FileSystem.RoadmapPlanProgressSourceTests.A_task_less_item_completed_by_hand_crosses_as_finished_on_the_day_it_was_completed, unit:dotnet:Backlog.Modules.Insights.UnitTests.FileSystem.RoadmapPlanProgressSourceTests.An_item_its_tasks_carry_crosses_by_its_tasks_whatever_day_was_set_by_hand, seam:dotnet:Backlog.Modules.Insights.UnitTests.FileSystem.PlanOutlookCompletedByHandTests.The_outlook_after_completing, seam:dotnet:Backlog.Modules.Insights.UnitTests.FileSystem.PlanOutlookCompletedByHandTests.A_task_filed_after_completing]
```

The system SHALL report a plan completed by hand as Finished in the dashboard's plan outlook, with its completion date as the day it landed.

#### Scenario: The outlook after completing

- **Given** "Write the launch post" gathers no task and was completed on Thursday 8 October
- **When** the person reads the dashboard's plan outlook
- **Then** the plan reads Finished and landed on Thursday 8 October

#### Scenario: A task filed after completing

- **Given** "Write the launch post" was completed on Thursday 8 October and an open task was filed under it afterwards
- **When** the person reads the dashboard's plan outlook
- **Then** the plan is not read as Finished, because its task is open

## Syncing the plan between devices

```meta
type: requirements
related: [.devbook/domain/work/features.plan.md#syncing-the-plan-between-devices]
```

### Requirement: The newer saved plan replaces the older whole

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.RoadmapSyncBetweenDevicesTests.Both_devices_saved]
```

The system SHALL replace a synced plan whole with the newer of two saves on every paired device, rather than merge the two item by item.

#### Scenario: Both devices saved

- **Given** two paired devices with sync on, each of which saved the plan since they last synced
- **When** the devices sync
- **Then** both hold the plan saved later, without the earlier save's changes

### Requirement: A device that never saved a plan sends none

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.RoadmapSyncBetweenDevicesTests.Pairing_a_new_machine]
```

The system SHALL send no plan from a device that has never saved one, so a newly paired device shows the plan another device holds.

#### Scenario: Pairing a new machine

- **Given** a device holding a plan
- **And** a newly paired device that has never saved one
- **When** the devices sync
- **Then** both show the first device's plan

## Carrying the pace with the person

```meta
type: requirements
related: [.devbook/domain/work/features.plan.md#carrying-the-pace-with-the-person]
```

### Requirement: Day overrides travel inside the working week

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.RoadmapSyncBetweenDevicesTests.A_blocked_day_reaches_the_other_device, integration:dotnet:Backlog.Desktop.UI.UnitTests.RoadmapSyncBetweenDevicesTests.A_blocked_day_reaches_a_device_that_never_saved_a_pace, integration:dotnet:Backlog.Desktop.UI.UnitTests.RoadmapSyncBetweenDevicesTests.A_newer_change_to_the_week_wins_with_its_overrides]
```

The system SHALL carry day overrides inside the working week of the synced pace document, under that week's own change stamp, so the newer change to the week wins with its overrides.

#### Scenario: A blocked day reaches the other device

- **Given** two paired devices with sync on
- **And** the first device keeps a pace of its own
- **When** the person blocks Friday 9 October on the first device
- **Then** the second device counts no hours on Friday 9 October

#### Scenario: A blocked day reaches a device that never saved a pace

- **Given** the first device keeps a pace of its own
- **And** a paired device never saved or pulled one
- **When** the person blocks Friday 9 October on the first device and the devices sync
- **Then** the paired device counts no hours on Friday 9 October

#### Scenario: A newer change to the week wins with its overrides

- **Given** the first device blocked Friday 9 October and the second device has not pulled it
- **When** the person changes Monday's hours on the second device and the devices sync
- **Then** both devices hold the second device's working week
- **And** Friday 9 October is worked

### Requirement: A working week without overrides has none

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.RoadmapSyncBetweenDevicesTests.A_pace_saved_before_overrides_existed]
```

The system SHALL read a working week that carries no overrides list as one with no day overrides.

#### Scenario: A pace saved before overrides existed

- **Given** a pace document whose working week has no overrides list
- **When** the roadmap opens
- **Then** every date counts the hours its weekday's pattern gives it

### Requirement: The pace syncs apart from the plan

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.RoadmapSyncBetweenDevicesTests.Pace_on_one_device_plan_on_the_other]
```

The system SHALL sync the pace and the working week apart from the plan, so a pace changed on one device and the plan edited on another both survive.

#### Scenario: Pace on one device, plan on the other

- **Given** two paired devices with sync on
- **When** the person changes the pace on the first device and moves a plan on the second before they sync
- **Then** both devices hold the new pace and the moved plan

### Requirement: A device that never set a pace sends none

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.RoadmapSyncBetweenDevicesTests.Pairing_a_device_with_no_pace]
```

The system SHALL send no pace from a device on which no pace was ever set, so that device reads the pace another paired device sends instead of seven points a week.

#### Scenario: Pairing a device with no pace

- **Given** a device placing plans at 12 points a week
- **And** a newly paired device on which no pace was set
- **When** the devices sync
- **Then** both place plans at 12 points a week

## Reading the near term closely

```meta
type: requirements
related: [.devbook/domain/work/features.plan.md#reading-the-near-term-closely]
```

### Requirement: A date that is not worked is hatched

```meta
type: requirement
tests: [seam:dotnet:Backlog.UI.Components.UnitTests.RoadmapDayToggleAxisTests.A_blocked_Friday, seam:dotnet:Backlog.UI.Components.UnitTests.RoadmapDayToggleAxisTests.An_unblocked_Saturday]
```

The system SHALL draw the head and column of every date counting no hours, unworked weekday or blocked, in a pattern weekend's colours and hatching, and every other date as an ordinary head.

#### Scenario: A blocked Friday

- **Given** the person blocked Friday 9 October
- **When** the axis shows that week in days
- **Then** Friday 9 October's head and column look exactly like Sunday 11 October's

#### Scenario: An unblocked Saturday

- **Given** the person unblocked Saturday 10 October
- **When** the axis shows that week in days
- **Then** Saturday 10 October's head and column look like Thursday 8 October's, with no hatching

### Requirement: A day head does not look like a button

```meta
type: requirement
tests: [seam:dotnet:Backlog.UI.Components.UnitTests.RoadmapDayToggleAxisTests.The_axis_at_rest]
```

The system SHALL draw a day head with the same border, fill and text it had before heads became toggles, so nothing but keyboard focus sets it apart from the original axis.

#### Scenario: The axis at rest

- **Given** the default working week and no day overrides
- **When** the axis shows the week of Monday 5 October in days
- **Then** no day head shows a button border, fill or shadow

#### Scenario: Keyboard focus

- **Given** the axis shows the week of Monday 5 October in days
- **When** the person tabs to Friday 9 October's head
- **Then** that head shows a focus outline

### Requirement: A date that breaks the pattern is marked

```meta
type: requirement
tests: [seam:dotnet:Backlog.UI.Components.UnitTests.RoadmapDayToggleAxisTests.One_blocked_date_among_a_pattern_week, seam:dotnet:Backlog.UI.Components.UnitTests.RoadmapDayToggleAxisTests.One_unblocked_weekend_date]
```

The system SHALL put a small marker on the head of every date that carries a day override, and on no other head, without changing the look its worked or not-worked state gives it.

#### Scenario: One blocked date among a pattern week

- **Given** the person blocked Friday 9 October
- **When** the axis shows that week in days
- **Then** Friday 9 October's head looks like Sunday 11 October's and carries the marker
- **And** Sunday 11 October's head does not

#### Scenario: One unblocked weekend date

- **Given** the person unblocked Saturday 10 October
- **When** the axis shows that week in days
- **Then** Saturday 10 October's head looks like an ordinary head and carries the marker

### Requirement: A week head sums its dates

```meta
type: requirement
tests: [seam:dotnet:Backlog.UI.Components.UnitTests.RoadmapDayToggleAxisTests.A_week_with_one_blocked_and_one_unblocked_date]
```

The system SHALL count as each week head's planned hours the sum of the working hours of its seven dates, day overrides included.

#### Scenario: A week with one blocked and one unblocked date

- **Given** today is Saturday 3 October, the person blocked Friday 9 October and unblocked Saturday 10 October, whose stored hours are 10:00 to 14:00
- **When** the axis shows week 41
- **Then** its head reads 38 hours

### Requirement: The Hours switch shows or hides the hours line

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapBandWorkingDayTests.Turning_the_hours_off, integration:dotnet:Backlog.Desktop.UI.UnitTests.RoadmapSyncBetweenDevicesTests.The_choice_stays_on_the_device]
```

The system SHALL put one Hours switch on the roadmap toolbar, on by default and remembered on the device without syncing, and show no hours on any head while it
is off.

#### Scenario: Turning the hours off

- **Given** the Hours switch is on
- **When** the person turns it off
- **Then** no day or week head shows an hours figure
- **And** every column keeps its width

#### Scenario: The choice stays on the device

- **Given** two paired devices with sync on
- **And** the person turned the Hours switch off on the first
- **When** the person restarts the first and opens the roadmap on the second
- **Then** the first device's switch is still off and the second's is on

### Requirement: A head that has begun shows its actual hours

```meta
type: requirement
tests: [seam:dotnet:Backlog.UI.Components.UnitTests.RoadmapDayToggleAxisTests.A_past_day, seam:dotnet:Backlog.UI.Components.UnitTests.RoadmapDayToggleAxisTests.A_past_worked_day_with_no_stretches, integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapBandWorkingDayTests.A_past_day_not_worked, seam:dotnet:Backlog.UI.Components.UnitTests.RoadmapDayToggleAxisTests.Today, seam:dotnet:Backlog.UI.Components.UnitTests.RoadmapDayToggleAxisTests.The_current_week, seam:dotnet:Backlog.UI.Components.UnitTests.RoadmapDayToggleAxisTests.A_day_still_to_come]
```

The system SHALL show only actual hours up to now on each begun day and week head, today and the current week included, and only planned hours on each head still to come.

#### Scenario: A past day

- **Given** today is Monday 12 October and the person's working stretches total 6.2 hours on Thursday 8 October, a worked day
- **When** the axis shows Thursday 8 October
- **Then** its head reads "6.2h"

#### Scenario: A past worked day with no stretches

- **Given** today is Monday 12 October and the person has no working stretches on Wednesday 7 October, a worked day
- **When** the axis shows Wednesday 7 October
- **Then** its head reads "0h"

#### Scenario: A past day not worked

- **Given** today is Monday 12 October and the person's working stretches total 2 hours on Saturday 10 October, a day the pattern leaves off
- **When** the axis shows Saturday 10 October
- **Then** its head reads "2.0h"

#### Scenario: Today

- **Given** today is Monday 12 October, a worked day
- **And** the person's working stretches total 3 hours so far
- **When** the axis shows today
- **Then** its head reads "3.0h"

#### Scenario: The current week

- **Given** today is Wednesday 14 October and the person's working stretches total 15.5 hours since Monday 12 October
- **When** the axis shows week 42
- **Then** its head reads "15.5h"

#### Scenario: A day still to come

- **Given** today is Monday 12 October and Tuesday 13 October is a worked day
- **When** the axis shows Tuesday 13 October
- **Then** its head reads "8.5h"

### Requirement: Actual hours count the person's working stretches

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Work.UnitTests.Plans.RoadmapActualHoursTests.Two_turns_20_minutes_apart_join, seam:dotnet:Backlog.Modules.Work.UnitTests.Plans.RoadmapActualHoursTests.Two_turns_40_minutes_apart_stay_apart, seam:dotnet:Backlog.Modules.Work.UnitTests.Plans.RoadmapActualHoursTests.The_pause_counts_from_the_end_of_the_answer, seam:dotnet:Backlog.Modules.Work.UnitTests.Plans.RoadmapActualHoursTests.Moving_between_sessions_within_half_an_hour, seam:dotnet:Backlog.Modules.Work.UnitTests.Plans.RoadmapActualHoursTests.An_evening_past_midnight_counts_on_its_own_date, seam:dotnet:Backlog.Modules.Work.UnitTests.Plans.RoadmapActualHoursTests.A_stretch_across_four_in_the_morning_counts_toward_both_dates, seam:dotnet:Backlog.Modules.Work.UnitTests.Plans.RoadmapActualHoursTests.An_open_stretch_counts_up_to_now, seam:dotnet:Backlog.Modules.Work.UnitTests.Plans.RoadmapActualHoursTests.A_stretch_ends_at_the_end_of_the_reply, seam:dotnet:Backlog.Modules.Work.UnitTests.Plans.RoadmapActualHoursTests.Overnight_subagent_work_adds_nothing, seam:dotnet:Backlog.Modules.Work.UnitTests.Plans.RoadmapActualHoursTests.Overlapping_stretches_count_once]
```

The system SHALL count as a date's actual hours the time the person's working stretches cover on that date, over every session on every paired machine, counting overlapping time once.

#### Scenario: Two turns 20 minutes apart join

- **Given** the person prompted at 10:00 and the agent answered until 10:05
- **And** the person prompted again at 10:20 and the agent answered until 10:30
- **When** the axis shows Thursday 8 October
- **Then** its actual hours are one stretch from 10:00 to 10:30

#### Scenario: Two turns 40 minutes apart stay apart

- **Given** the person prompted at 10:00 and the agent answered until 10:05
- **And** the person prompted again at 10:40 and the agent answered until 10:45
- **When** the axis shows Thursday 8 October
- **Then** its actual hours are two 5-minute stretches

#### Scenario: The pause counts from the end of the answer

- **Given** the person prompted at 09:00 and the agent answered until 09:40
- **And** the person prompted again at 09:45 and the agent answered until 09:50
- **When** the axis shows Thursday 8 October
- **Then** its actual hours are one stretch from 09:00 to 09:50

#### Scenario: Moving between sessions within half an hour

- **Given** on Thursday 8 October the person worked a stretch from 10:00 to 10:20 in one session and a stretch from 10:40 to 11:00 in another
- **When** the axis shows that day
- **Then** its actual hours are one hour, from 10:00 to 11:00

#### Scenario: An evening past midnight counts on its own date

- **Given** the person worked one stretch from 23:00 on Wednesday 7 October to 02:00 on Thursday 8 October
- **When** the axis shows both days
- **Then** Wednesday 7 October's actual hours are 3 hours and Thursday 8 October gains none

#### Scenario: A stretch across four in the morning counts toward both dates

- **Given** the person worked one stretch from 03:00 to 05:00 on Thursday 8 October
- **When** the axis shows both days
- **Then** Wednesday 7 October gains 1 hour and Thursday 8 October gains 1 hour

#### Scenario: An open stretch counts up to now

- **Given** it is 14:00 on Monday 12 October and the agent has been answering the person's 13:30 turn since then
- **When** the axis shows today
- **Then** today's actual hours are 30 minutes

#### Scenario: A stretch ends at the end of the reply

- **Given** the person prompted at 11:00 and the agent answered until 11:45
- **And** the person made no turn after it
- **When** the axis shows Thursday 8 October
- **Then** its actual hours are one stretch of 45 minutes, from 11:00 to 11:45

#### Scenario: Overnight subagent work adds nothing

- **Given** the reply to the person's last turn on Wednesday 7 October ended at 22:10
- **And** subagents worked on until 06:00 on Thursday 8 October with no human turn
- **When** the axis shows Thursday 8 October
- **Then** the subagent work adds no actual hours

#### Scenario: Overlapping stretches count once

- **Given** on Thursday 8 October the person worked a stretch from 14:00 to 15:00 on one paired machine and a stretch from 14:30 to 15:30 on the other
- **When** the axis shows that day
- **Then** its actual hours are 1.5 hours

### Requirement: Only the person's turns make a stretch

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Work.UnitTests.Plans.RoadmapActualHoursTests.A_hand_back_or_a_task_notification_is_not_a_human_turn, seam:dotnet:Backlog.Modules.Work.UnitTests.Plans.RoadmapActualHoursTests.An_answer_to_the_agent_s_question_is_a_human_turn, seam:dotnet:Backlog.Modules.Work.UnitTests.Plans.RoadmapActualHoursTests.A_session_that_does_not_record_who_made_a_turn]
```

The system SHALL start or extend a working stretch only at a human turn.

#### Scenario: A hand-back or a task notification is not a human turn

- **Given** the person prompted at 10:00 and the agent answered until 10:05
- **And** at 10:20 a task notification and a hand-back made the agent answer until 10:40
- **When** the axis shows Thursday 8 October
- **Then** its actual hours are one stretch from 10:00 to 10:05

#### Scenario: An answer to the agent's question is a human turn

- **Given** the person prompted at 10:00 and the agent asked a question at 10:10
- **And** the person answered at 10:25 and the agent answered until 10:35
- **When** the axis shows Thursday 8 October
- **Then** its actual hours are one stretch from 10:00 to 10:35

#### Scenario: A session that does not record who made a turn

- **Given** a Copilot session ran from 09:00 to 12:00 on Thursday 8 October
- **When** the axis shows that day
- **Then** that session adds no actual hours

### Requirement: A begun head's hours open the report behind them

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapBandWorkingDayTests.Checking_a_day_s_figure, integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapBandWorkingDayTests.The_day_head_still_toggles]
```

The system SHALL let the person open, from the hours on a begun day or week head, the working days of its week with each day's total and the working stretches it adds up from.

#### Scenario: Checking a day's figure

- **Given** today is Monday 5 October and Thursday 1 October's head reads "4.0h"
- **When** the person presses "4.0h"
- **Then** the report opens on 28 September to 4 October
- **And** Thursday's total reads 4.0h
- **And** each stretch shows when it ran, its length and its prompts

#### Scenario: The day head still toggles

- **Given** Thursday 1 October's head reads "4.0h"
- **When** the person presses "4.0h"
- **Then** Thursday 1 October stays a worked day

### Requirement: A begun head shows no hours when actual hours cannot be read

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapBandWorkingDayTests.Session_activity_is_unreadable]
```

The system SHALL show no hours on a head that has begun when the actual hours cannot be read, because a planned figure there would read as hours worked.

#### Scenario: Session activity is unreadable

- **Given** today is Monday 12 October and session activity is unreadable
- **When** the roadmap opens on last week in days
- **Then** last week's, today's and week 42's heads show no hours
- **And** Tuesday 13 October's head reads "8.5h"
- **And** the bars are drawn as before

### Requirement: The axis is ruled finer near today

```meta
type: requirement
tests: [seam:dotnet:Backlog.UI.Components.UnitTests.RoadmapNearTermAxisTests.Reading_the_roadmap_on_Monday_12_October]
```

The system SHALL rule the axis a column a day over last, this and next week, a column a week over the three weeks either side, then months for about a quarter, then quarters.

#### Scenario: Reading the roadmap on Monday 12 October

- **Given** today is Monday 12 October
- **When** the roadmap opens
- **Then** each date from Monday 5 to Sunday 25 October has a column
- **And** each week from Monday 14 September and from Monday 26 October, three either side, has one

### Requirement: The past is ruled only as far back as something drawn

```meta
type: requirement
tests: [seam:dotnet:Backlog.UI.Components.UnitTests.RoadmapNearTermAxisTests.Nothing_before_September]
```

The system SHALL always rule the four weeks before this one, and rule earlier months and quarters only when something drawn reaches that far back.

#### Scenario: Nothing before September

- **Given** today is Monday 12 October and nothing drawn starts before Monday 14 September
- **When** the roadmap opens
- **Then** the axis starts on Monday 14 September

### Requirement: The chart fills its width and opens on last week

```meta
type: requirement
tests: [seam:dotnet:Backlog.UI.Components.UnitTests.RoadmapNearTermAxisTests.A_short_plan]
```

The system SHALL widen every column by one factor until the chart from last week on fills the width it is given, and open the chart scrolled to last week.

#### Scenario: A short plan

- **Given** a plan whose last bar ends on Friday 23 October, read on Monday 12 October
- **When** the roadmap opens
- **Then** the chart starts at Monday 5 October and its columns reach the right edge

### Requirement: Every column keeps its width whether worked or not

```meta
type: requirement
related: [.devbook/architecture/adr/0096-entry-text-import-and-the-roadmap.md]
tests: [seam:dotnet:Backlog.UI.Components.UnitTests.RoadmapNearTermAxisTests.A_weekend_column]
```

The system SHALL draw a date the person does not work as wide as a worked date, so a drag of the same distance moves a bar by the same number of days.

#### Scenario: A weekend column

- **Given** a working week of Monday to Friday
- **When** the roadmap draws the days of this week
- **Then** Saturday and Sunday are as wide as Friday

## Blocking and unblocking a day

```meta
type: requirements
related: [.devbook/domain/work/features.plan.md#blocking-and-unblocking-a-day]
```

### Requirement: A day head is a toggle

```meta
type: requirement
tests: [seam:dotnet:Backlog.UI.Components.UnitTests.RoadmapDayToggleAxisTests.The_names_of_a_worked_and_a_day_off]
```

The system SHALL make each day column's head a button that pointer, Enter or Space presses, named "Block" plus the date on a worked date and "Unblock" plus the date on any other.

#### Scenario: The names of a worked and a day off

- **Given** the default working week
- **When** a screen reader reads the heads of Friday 9 and Saturday 10 October
- **Then** it reads "Block Fri 9 Oct" and "Unblock Sat 10 Oct"

#### Scenario: Blocking from the keyboard

- **Given** focus is on Friday 9 October's head
- **When** the person presses Space
- **Then** Friday 9 October is blocked and its head is named "Unblock Fri 9 Oct"

### Requirement: A blocked date counts no hours

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapBandWorkingDayTests.Blocking_a_Friday]
```

The system SHALL count no working hours on a date the person blocked.

#### Scenario: Blocking a Friday

- **Given** Friday 9 October is worked from 09:00 to 17:30
- **When** the person blocks it
- **Then** its head shows no hours and week 41 counts 34 hours

### Requirement: An unblocked date counts its weekday's hours

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapBandWorkingDayTests.Unblocking_a_Saturday]
```

The system SHALL count on a date the person unblocked the hours from the start to the end its weekday stores in the weekly pattern.

#### Scenario: Unblocking a Saturday

- **Given** Saturday is not worked and stores 10:00 to 14:00
- **When** the person unblocks Saturday 10 October
- **Then** that date counts 4 hours and Saturday 17 October still counts none

### Requirement: Returning to the pattern removes the override

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapBandWorkingDayTests.Unblocking_a_blocked_Friday]
```

The system SHALL remove a date's day override when a press makes the date match its weekday's pattern again.

#### Scenario: Unblocking a blocked Friday

- **Given** the person blocked Friday 9 October
- **When** the person presses its head again
- **Then** Friday 9 October holds no override and counts 8.5 hours

### Requirement: A past date can be changed

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapBandWorkingDayTests.Blocking_last_Friday]
```

The system SHALL let the person block or unblock a date that has passed as they would a date to come.

#### Scenario: Blocking last Friday

- **Given** today is Monday 12 October
- **When** the person blocks Friday 9 October
- **Then** Friday 9 October counts no hours and the measured paces count without it

## Setting days off in a list

```meta
type: requirements
related: [.devbook/domain/work/features.plan.md#setting-days-off-in-a-list]
```

### Requirement: The Days off button opens the dialog

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapDaysOffDialogTests.Opening_the_dialog]
```

The system SHALL put a Days off button on the roadmap toolbar that opens the Days off dialog.

#### Scenario: Opening the dialog

- **Given** the roadmap is open
- **When** the person presses Days off on the toolbar
- **Then** the Days off dialog opens

### Requirement: The dialog lists every day override

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapDaysOffDialogTests.Future_overrides_first_past_ones_hidden, integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapDaysOffDialogTests.Showing_the_past]
```

The Days off dialog SHALL list every day override with its date, weekday and blocked or unblocked state, dates to come first and soonest first, and past dates only once the person asks.

#### Scenario: Future overrides first, past ones hidden

- **Given** today is Saturday 3 October
- **And** 25 September and 9 October are blocked and 17 October unblocked
- **When** the person opens the Days off dialog
- **Then** it lists "Fri 9 Oct, blocked" before "Sat 17 Oct, unblocked"
- **And** 25 September is hidden

#### Scenario: Showing the past

- **Given** the same overrides and the Days off dialog is open
- **When** the person presses "Show past"
- **Then** the list also shows "Fri 25 Sep, blocked", after the dates still to come

### Requirement: A range of days off blocks only the worked dates

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapDaysOffDialogTests.Two_weeks_off, integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapDaysOffDialogTests.A_range_over_a_date_already_blocked, integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapDaysOffDialogTests.A_range_over_an_unblocked_Saturday]
```

A range added in the Days off dialog SHALL block each date the weekly pattern works, add no override where it leaves one off, and remove any unblocked override, making every date a day off.

#### Scenario: Two weeks off

- **Given** no day overrides
- **When** the person adds days off from Monday 12 October to Sunday 25 October
- **Then** the ten weekdays from 12 to 23 October are blocked
- **And** the four weekend dates carry no override
- **And** weeks 42 and 43 count no hours

#### Scenario: A range over a date already blocked

- **Given** the person blocked Wednesday 14 October
- **When** the person adds days off from Monday 12 October to Friday 16 October
- **Then** the dialog lists the five dates from 12 to 16 October as blocked, each once

#### Scenario: A range over an unblocked Saturday

- **Given** the person unblocked Saturday 17 October
- **When** the person adds days off from Monday 12 October to Sunday 18 October
- **Then** Saturday 17 October carries no override and counts no hours

### Requirement: A single worked date can be added

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapDaysOffDialogTests.Working_a_Saturday]
```

The system SHALL unblock a single date the person adds as worked in the Days off dialog when the weekly pattern leaves it off, and add no override when the pattern already works it.

#### Scenario: Working a Saturday

- **Given** Saturday is not worked and stores 10:00 to 14:00
- **When** the person adds Saturday 10 October as a worked date
- **Then** the dialog lists "Sat 10 Oct, unblocked" and that date counts 4 hours

#### Scenario: A date the pattern already works

- **Given** the default working week
- **When** the person adds Thursday 8 October as a worked date
- **Then** no override is added and Thursday 8 October counts 8.5 hours

### Requirement: Removing an entry returns its date to the pattern

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapDaysOffDialogTests.Removing_a_blocked_Friday]
```

The system SHALL remove a date's day override when the person removes its entry from the Days off dialog.

#### Scenario: Removing a blocked Friday

- **Given** the person blocked Friday 9 October
- **When** the person removes its entry in the Days off dialog
- **Then** the entry leaves the list and Friday 9 October counts 8.5 hours

### Requirement: The dialog writes the overrides a head press writes

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapDaysOffDialogTests.The_head_shows_a_date_blocked_in_the_dialog, integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapDaysOffDialogTests.A_plan_moves_at_once, integration:dotnet:Backlog.Desktop.UI.UnitTests.RoadmapSyncBetweenDevicesTests.A_range_reaches_the_other_device]
```

The system SHALL record each Days off dialog change as the same day override a press on the date's head records, and lay the bars out again as soon as it is made.

#### Scenario: The head shows a date blocked in the dialog

- **Given** the axis shows week 41 in days
- **When** the person adds Friday 9 October as days off in the dialog
- **Then** Friday 9 October's head looks like Sunday 11 October's
- **And** it carries the marker
- **And** it is named "Unblock Fri 9 Oct"

#### Scenario: A plan moves at once

- **Given** a plan of 7 points at 7 points a week starts on Monday 5 October
- **When** the person adds Wednesday 7 October as days off in the dialog
- **Then** the plan's bar ends on Monday 12 October without the dialog being closed

#### Scenario: A range reaches the other device

- **Given** two paired devices with sync on
- **When** the person adds days off from Monday 12 October to Sunday 25 October on the first device
- **Then** the second device's Days off dialog lists the same ten blocked dates

## Looking back at finished plans

```meta
type: requirements
related: [.devbook/domain/work/features.plan.md#looking-back-at-finished-plans]
```

### Requirement: The Completed switch shows or hides finished plans

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapPlanViewTests.WithFinishedWorkHidden_AFinishedItemIsNotDrawn_NorTheArrowToIt, unit:dotnet:Backlog.Desktop.UI.UnitTests.ShellNavigationStoreTests.The_roadmap_completed_switch_is_on_until_turned_off_and_off_survives_a_restart, integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapBandTests.TheCompletedSwitch_IsOnUntilTurnedOff_AndOffIsKeptOnThisDevice]
```

The system SHALL put one Completed switch on the roadmap toolbar beside Hours, on by default and kept per device, unsynced, and while off draw no plan that is all done or completed by hand.

#### Scenario: Turning the finished plans off

- **Given** "Write the launch post" is finished
- **And** "Publish the launch" waits on it in the same lane
- **When** the person turns the Completed switch off
- **Then** "Write the launch post" is not drawn
- **And** its lane closes up and draws no arrow

#### Scenario: The choice stays on the device

- **Given** two paired devices with sync on
- **And** the person turned the Completed switch off on the first
- **When** the person restarts the first and opens the roadmap on the second
- **Then** the first device's switch is still off and the second's is on

### Requirement: A finished plan is drawn where its work ran

```meta
type: requirement
related: [.devbook/domain/work/domain.md#roadmap-item-gathering]
tests: [integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapBandForecastTests.A_plan_that_finished_early, integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapBandForecastTests.No_completion_is_known]
```

The system SHALL draw a plan whose gathered tasks are all done from its earliest task start to its latest completion, or to its planned end but not after today when no completion is known.

#### Scenario: A plan that finished early

- **Given** a plan planned to end on Friday 30 October whose tasks ran from Monday 5 to Thursday 8 October
- **When** the roadmap draws it on Monday 12 October
- **Then** its bar runs from Monday 5 to Thursday 8 October

#### Scenario: No completion is known

- **Given** a plan planned to end on Friday 30 October, whose tasks were all done with no completion day recorded
- **When** the roadmap draws it on Monday 12 October
- **Then** its bar ends on Monday 12 October

### Requirement: A plan read off its work is locked

```meta
type: requirement
related: [.devbook/domain/work/features.plan.md#forecasting-work-in-flight]
tests: [integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapBandForecastTests.Dragging_a_finished_plan, integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapBandForecastTests.Opening_a_plan_in_flight]
```

The system SHALL keep the bar of a plan whose dates are read off its work, finished or in flight, from being dragged, while opening it still edits the stored item.

#### Scenario: Dragging a finished plan

- **Given** a plan whose tasks are all done
- **When** the person drags its bar
- **Then** the bar stays where its work ran

#### Scenario: Opening a plan in flight

- **Given** a plan some of whose tasks are done and some open
- **When** the person opens it and changes its title
- **Then** the stored item carries the new title

## Archiving a finished plan's project note

```meta
type: requirements
related: [.devbook/domain/work/features.plan.md#archiving-a-finished-plans-project-note]
```

### Requirement: A plan that finishes is offered the archive move once

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.ProjectNoteArchiveTests.A_plan_that_finishes_while_the_app_is_open_is_offered_once, integration:dotnet:Backlog.Desktop.UI.UnitTests.ProjectNoteArchiveTests.A_plan_already_finished_when_the_app_opens_is_left_to_the_weekly_review, integration:dotnet:Backlog.Desktop.UI.UnitTests.ProjectNoteArchiveTests.A_Brain_with_no_archive_area_is_never_offered_the_move, integration:dotnet:Backlog.Desktop.UI.UnitTests.ProjectNoteArchiveTests.An_old_plan_is_not_offered_when_the_archive_area_appears_later, unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.FinishedProjectNoteTests.Only_a_finished_plans_resolved_project_notes_are_selected, integration:dotnet:Backlog.Modules.Brain.UnitTests.BrainRoadmapProjectNotesTests.Only_a_note_in_the_projects_area_can_be_archived, seam:dotnet:Backlog.UI.Components.UnitTests.ToastTrayTests.An_offer_draws_its_button_runs_it_on_the_press_and_goes]
```

The system SHALL offer **Move the project note to the archive** once per device when a plan whose project note sits in the projects area of a Brain with an archive area finishes while the app is open.

#### Scenario: The last task of a plan is ticked off

- **Given** the plan "House move" names `#brain:projects/house.md`
- **And** one of its tasks is still open
- **When** the person ticks that task off
- **Then** a toast says "House move is done" and offers **Move the project note to the archive**

### Requirement: The press moves the note unchanged and the Knowledge Ref follows

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.ProjectNoteArchiveTests.The_press_moves_the_file_unchanged_and_the_Knowledge_Ref_follows, integration:dotnet:Backlog.Desktop.UI.UnitTests.ProjectNoteArchiveTests.Pressing_the_offer_archives_the_note_and_says_where_it_went, unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.FinishedProjectNoteTests.Every_ref_naming_the_moved_note_follows_it_with_its_heading_kept, integration:dotnet:Backlog.Modules.Brain.UnitTests.BrainRoadmapProjectNotesTests.The_move_answers_the_new_path_and_keeps_the_bytes]
```

On the press, the system SHALL move the note's file byte for byte into the Brain's archive area and point every Knowledge Ref of the plan that named it at the new path, heading kept.

#### Scenario: Pressing the offer

- **Given** the offer for "House move", whose Knowledge Ref is `#brain:projects/house.md#budget`
- **When** the person presses **Move the project note to the archive**
- **Then** the note is at `archive/house.md` with the same bytes
- **And** the plan's Knowledge Ref reads `#brain:archive/house.md#budget`

### Requirement: A refused move leaves the plan unchanged

```meta
type: requirement
related: [.devbook/domain/work/features.plan.md#archiving-a-finished-plans-project-note]
tests: integration:dotnet:Backlog.Desktop.UI.UnitTests.ProjectNoteArchiveTests.A_refused_move_leaves_the_plan_as_it_was
```

The system SHALL leave the plan's Knowledge Refs unchanged when the Brain refuses to move its project note.

#### Scenario: The archive already holds the note's name

- **Given** the offer for "House move"
- **And** the archive area already holds a `house.md`
- **When** the person presses **Move the project note to the archive**
- **Then** the plan's Knowledge Ref still reads `#brain:projects/house.md`

### Requirement: Dismissing the offer changes nothing

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.ProjectNoteArchiveTests.Dismissing_the_offer_changes_nothing_and_it_is_not_offered_again, seam:dotnet:Backlog.UI.Components.UnitTests.ToastTrayTests.A_toast_with_no_action_draws_no_button]
```

The system SHALL write nothing when the offer is dismissed or times out, and SHALL not offer the same plan again on that device, after a restart or after the plan is reopened and finished again.

#### Scenario: Dismissing the offer

- **Given** the person dismissed the offer for "House move"
- **And** restarted the app
- **When** the person reopens a task of the plan and ticks it off again
- **Then** no offer appears
- **And** the note is still at `projects/house.md` with the plan's refs unchanged

### Requirement: The weekly review lists finished plans' project notes

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Brain.UnitTests.Mcp.BrainReviewToolTests.The_review_lists_the_project_notes_of_finished_plans_to_archive, seam:dotnet:Backlog.Modules.Brain.UnitTests.Mcp.BrainReviewToolTests.A_host_with_no_roadmap_lists_nothing_to_archive, integration:dotnet:Backlog.Desktop.UI.UnitTests.ProjectNoteArchiveTests.A_finished_plan_lists_its_project_notes_once_each_and_nothing_else]
```

The system SHALL answer, through `list_brain_reviews` under `toArchive`, every finished plan's project note still in the projects area, with its path, its title and the plan's title, whether or not the plan was offered the move.

#### Scenario: The weekly review after a dismissed offer

- **Given** "House move" is finished and its offer was dismissed
- **When** an assistant calls `list_brain_reviews`
- **Then** `toArchive` lists `projects/house.md` with the plan "House move"

## Forecasting work in flight

```meta
type: requirements
related: [.devbook/domain/work/features.plan.md#forecasting-work-in-flight]
```

### Requirement: A finished part is drawn as done

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapBandForecastTests.A_finished_part_beside_an_open_one, integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapBandForecastTests.A_finished_plan_looking_back]
```

The system SHALL draw a part whose counted tasks are all done in a done style that tells it apart from an unfinished part by more than its lock and its full fill.

#### Scenario: A finished part beside an open one

- **Given** a plan's own task in `finance` is done and in `fincent` is open
- **And** shared tasks filed under both are still open
- **When** the roadmap draws the plan
- **Then** only `finance`'s bar is drawn in the done style
- **And** both are locked

#### Scenario: A finished plan looking back

- **Given** a plan whose tasks were all done by Friday 9 October
- **When** the person scrolls the roadmap back to that week
- **Then** each of its bars is drawn in the done style

### Requirement: A part that counts no task is done only with its plan

```meta
type: requirement
related: [.devbook/domain/work/features.plan.md#forecasting-work-in-flight]
tests: [integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapBandForecastTests.A_repository_holding_none_of_the_plan_s_tasks]
```

The system SHALL draw a part that counts no task in the done style only when the whole plan is finished.

#### Scenario: A repository holding none of the plan's tasks

- **Given** a plan filed under `app` and `docs` whose one task is filed under `app` alone and is open
- **When** the roadmap draws the plan on Monday 12 October
- **Then** neither `app`'s bar nor `docs`'s is drawn in the done style

### Requirement: A begun part starts when its work began

```meta
type: requirement
related: [.devbook/domain/work/domain.md#roadmap-item-gathering]
tests: [integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapBandForecastTests.Work_begun_before_a_hand_placed_window]
```

The system SHALL start a forecast part whose work has begun on the earliest start of its begun tasks, before or after the plan's planned start, for a plan placed by hand too.

#### Scenario: Work begun before a hand-placed window

- **Given** a plan placed by hand from Monday 19 October, whose task in `app` was started on Wednesday 7 October and is still open
- **When** the roadmap draws it on Monday 12 October
- **Then** `app`'s part starts on Wednesday 7 October

### Requirement: An unestimated open task counts as one point

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapBandForecastTests.Two_unsized_tasks]
```

The system SHALL count each open task that registered no estimate as one point when forecasting how long a part's open work takes.

#### Scenario: Two unsized tasks

- **Given** a part whose two open tasks registered no estimate, its repository at 2 points a week, nothing begun
- **When** the roadmap draws it on Monday 12 October
- **Then** the part ends on Friday 16 October

### Requirement: A pinned end moves only the parts that end latest

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapBandForecastTests.Pinning_a_plan_of_two_parts]
```

The system SHALL end every part tied for a plan's latest forecast end on its pinned end, not before the first day its open work can be drawn on, and leave every other part on its forecast.

#### Scenario: Pinning a plan of two parts

- **Given** a plan in flight forecast to end on Friday 16 October in `app` and Friday 23 in `site`
- **When** the person pins its end on Friday 30 October
- **Then** `site`'s part ends on Friday 30 October
- **And** `app`'s still ends on Friday 16

### Requirement: Pulling an earlier part's end pins the plan's end

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapBandForecastTests.Pulling_the_first_part]
```

The system SHALL pin a plan's end as many days later as a pull on an earlier part's end moved that part, and show the forecast with its pace in the detail of each part the pin moved.

#### Scenario: Pulling the first part

- **Given** the unpinned plan of the previous scenario
- **When** the person pulls `app`'s end from Friday 16 to Tuesday 20 October
- **Then** the plan's end is pinned on Tuesday 27 October
- **And** `site`'s detail still shows its forecast end of Friday 23 October

## Placing a plan in time

```meta
type: requirements
related: [.devbook/domain/work/features.plan.md#placing-a-plan-in-time]
```

Unless a scenario says otherwise, the scenarios start on Monday 12 October, and each
plan waits on nothing and is still sized by its effort.

### Requirement: Each repository draws its own part at its own pace

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapBandPartsTests, integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.ImportPlanAcrossRoadmapTests.A_plan_waiting_on_a_plan_imported_with_it_starts_the_worked_day_after_it_ends, unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.RoadmapItemPartsTests, unit:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapPlanViewTests.OneRepositorysSliceOfALargePlan_SpansOnlyThatRepositorysWork]
```

The system SHALL lay out a plan sized by its effort as one part per repository, each counting the tasks it carries at its repository's pace from the day after what it waits on ends.

#### Scenario: A part waits on another repository's part

- **Given** a plan's 4-point task in `site` waits on its 4-point task in `app`
- **And** both are at 4 points a week
- **When** the roadmap lays the plan out
- **Then** `app`'s part runs 12 to 16 October
- **And** `site`'s runs 19 to 23 October

#### Scenario: One repository's part of a large plan

- **Given** a 52-point plan in seven repositories, 16 open points of it in `fincent`
- **And** `fincent` at 40 points a week, waiting on no other repository
- **When** the roadmap lays the plan out
- **Then** `fincent`'s band draws it on 12 and 13 October only

#### Scenario: Dragging a part moves the whole plan

- **Given** a plan drawn over 12 to 16 October in `app`, 19 to 23 in `site`
- **When** the person drags the `site` part to a new date
- **Then** the plan is moved by hand
- **And** both bands draw it over its one moved window

### Requirement: A plan's window ends on its latest part end

```meta
type: requirement
related: [.devbook/domain/work/features.plan.md#placing-a-plan-in-time]
tests: integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapBandPartsTests.Each_band_draws_its_own_part_and_the_item_stores_their_envelope
```

The system SHALL end the window of a plan laid out in parts on the latest part end.

#### Scenario: The plan ends on its latest part end

- **Given** a plan's last part, in `site`, ends on Friday 23 October
- **And** a second plan waits on it
- **When** the roadmap lays both plans out
- **Then** the first plan ends on Friday 23 October
- **And** the second starts on Monday 26 October

### Requirement: A shared task counts where own work is still open

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapBandForecastTests.A_task_filed_under_two_repositories_counts_in_both, integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapBandForecastTests.A_band_whose_own_task_is_done_draws_finished_while_shared_tasks_stay_open, integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapBandForecastTests.Open_shared_tasks_count_where_own_work_is_still_open, integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapBandForecastTests.Shared_tasks_left_alone_count_where_own_work_ended_last]
```

The system SHALL count a shared task in full in each of its bands still holding open own tasks, else in those whose own work ended last, or in all when none had own tasks.

#### Scenario: A task filed under two repositories counts in both

- **Given** one 8-point task is filed under `app` and `site`
- **And** `app` is placed at 8 points a week and `site` at 4
- **When** the roadmap lays the plan out
- **Then** `app`'s part runs 12 to 16 October
- **And** `site`'s runs 12 to 23 October

#### Scenario: A band whose own task is done draws finished while shared tasks stay open

- **Given** a plan's own `finance` task ran 5 to 6 October and is done
- **And** its own `fincent` task and the shared tasks under both are open
- **When** the roadmap lays the plan out
- **Then** `finance`'s part is drawn finished over 5 to 6 October

#### Scenario: Open shared tasks count where own work is still open

- **Given** that plan with `fincent` at 6 points a week
- **And** `fincent`'s own task is 6 points and its three shared tasks 2 each
- **When** the roadmap lays the plan out
- **Then** `fincent`'s band draws 12 points from Monday 12 to Friday 23 October

#### Scenario: Shared tasks left alone count where own work ended last

- **Given** the plan of the previous scenario
- **And** `fincent`'s own task ran 7 to 8 October and is done
- **When** the roadmap lays the plan out
- **Then** `fincent`'s band carries the 6 shared points from 7 to 16 October
- **And** `finance`'s part stays finished

### Requirement: An effort window counts the overrides

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapBandWorkingDayTests.A_blocked_day_in_the_window, integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapBandWorkingDayTests.An_unblocked_day_in_the_window]
```

The system SHALL count an effort-sized window forward over each date's working hours, giving a blocked date none and an unblocked date its weekday's hours, and re-place it as soon as a date is toggled.

#### Scenario: A blocked day in the window

- **Given** a plan of 7 points at 7 points a week starts on Monday 5 October
- **When** the person blocks Wednesday 7 October
- **Then** the plan ends on Monday 12 October instead of Friday 9 October

#### Scenario: An unblocked day in the window

- **Given** the same plan with Wednesday 7 October blocked
- **And** Saturday stores 09:00 to 17:30
- **When** the person unblocks Saturday 10 October
- **Then** the plan ends on Saturday 10 October

### Requirement: A measured pace counts the hours in its stretch

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Work.UnitTests.Plans.PlanningPaceTests.A_two_week_stretch_with_a_blocked_Friday, seam:dotnet:Backlog.Modules.Work.UnitTests.Plans.PlanningPaceTests.A_stretch_with_no_overrides]
```

The system SHALL measure a pace as the points finished in its measuring period, divided by the working hours that period holds with its day overrides, times the weekly pattern's total hours.

#### Scenario: A two-week stretch with a blocked Friday

- **Given** 17 points were finished over the last two weeks and one Friday in them was blocked
- **When** the roadmap measures the two-week pace
- **Then** it shows 17 ÷ 76.5 × 42.5, about 9.44 points a week

#### Scenario: A stretch with no overrides

- **Given** 17 points were finished over the last two weeks and no date in them carries an override
- **When** the roadmap measures the two-week pace
- **Then** it shows 8.5 points a week

### Requirement: A plan sized by its effort keeps up with its work

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapBandKeepUpTests.Opening_the_roadmap_stores_the_window_the_work_makes_from_today_and_draws_it, integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapBandKeepUpTests.A_task_marked_done_stores_the_shorter_window, unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.KeepUpWithWorkTests.AnEffortPlacedItemLeftBehind_IsStoredFromToday_StillPlacedByEffort, unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.KeepUpWithWorkTests.ATaskMarkedDone_PullsTheEndIn_ToWhatIsLeft, unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.KeepUpWithWorkTests.AnItemPlacedByItsDueDate_IsNeverWritten, unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.KeepUpWithWorkTests.AnItemPlacedByHand_IsNeverWritten, unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.EffortWindowTests.ADueDateOrAHandPlacedWindow_IsReadAsStored]
```

The system SHALL lay out again, every time the roadmap is read, each plan whose window is still sized by its effort and whose work is unfinished, from today over the effort not yet done.

#### Scenario: A plan left behind starts today

- **Given** an unstarted plan of 7 points at 7 points a week, stored from Monday 5 to Friday 9 October
- **When** the roadmap opens on Monday 12 October
- **Then** the plan runs from Monday 12 to Friday 16 October, still sized by its effort

#### Scenario: A finished task pulls the end in

- **Given** a plan of two unstarted 7-point tasks at 7 points a week, running from Monday 12 to Friday 23 October
- **When** one of the tasks is marked done on Monday 12 October
- **Then** the plan ends on Friday 16 October

#### Scenario: A plan placed by its due date keeps its dates

- **Given** a plan placed by its due date from Monday 5 to Friday 30 October
- **When** the roadmap opens on Monday 12 October
- **Then** the plan still runs from Monday 5 to Friday 30 October

#### Scenario: A plan moved by hand keeps its dates

- **Given** a plan the person moved by hand to Monday 5 to Friday 9 October
- **When** the roadmap opens on Monday 12 October
- **Then** the plan still runs from Monday 5 to Friday 9 October

### Requirement: A due date ends the plan whatever its effort

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.ImportedPlanPlacementTests.ADueDateEndsTheWindow_WhateverTheEffort, seam:dotnet:Backlog.Modules.Work.UnitTests.Plans.ImportPlanItemsTests.ADueDateEndsTheWindow]
```

The system SHALL end a plan that states a due date on that date, without consulting the pace or the effort its tasks registered.

#### Scenario: A large plan with a near due date

- **Given** a plan due on Friday 23 October whose tasks registered 40 points
- **And** a pace of 7 points a week
- **When** the plan is imported on Monday 12 October
- **Then** the plan runs from Monday 12 to Friday 23 October

### Requirement: A pace that cannot be read is seven points a week

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Work.UnitTests.FileSystem.PlanningVelocitySettingsStoreTests.An_untouched_store_reads_seven_points_a_week_and_writes_no_file, integration:dotnet:Backlog.Modules.Work.UnitTests.FileSystem.PlanningVelocitySettingsStoreTests.A_hand_edited_file_the_roadmap_could_not_divide_by_reads_as_the_default]
```

The system SHALL read an unset or unreadable pace, and one that is not a positive number, as seven points a working week.

#### Scenario: No pace was ever set

- **Given** the person has never set a pace
- **When** the roadmap places a plan sized by its effort
- **Then** it places the plan at 7 points a week

#### Scenario: A hand-edited pace with a comma

- **Given** the pace file was edited by hand to hold `2,5`
- **When** the roadmap reads the pace
- **Then** the pace in use is 7 points a week, not 25

### Requirement: A typed pace the roadmap cannot store as typed is refused

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapBandPaceTests.A_pace_the_roadmap_could_not_divide_by_says_so_and_changes_nothing, integration:dotnet:Backlog.Modules.Work.UnitTests.FileSystem.PlanningVelocitySettingsStoreTests.A_pace_of_zero_or_less_is_refused_and_changes_nothing, integration:dotnet:Backlog.Modules.Work.UnitTests.FileSystem.PlanningVelocitySettingsStoreTests.A_pace_too_fine_to_write_down_is_refused_rather_than_rounded_away, integration:dotnet:Backlog.Modules.Work.UnitTests.FileSystem.PlanningVelocitySettingsStoreTests.A_pace_that_is_not_a_number_is_refused_and_changes_nothing]
```

The system SHALL refuse a typed pace of zero or less, finer than 0.0001, or with a comma as the decimal mark, say why beside the field, and leave the pace as it was.

#### Scenario: Zero

- **Given** the pace is 4 points a week
- **When** the person types 0 as the pace
- **Then** the roadmap says the pace must be above zero
- **And** the pace stays 4

#### Scenario: Finer than four decimal places

- **Given** the pace is 4 points a week
- **When** the person types 0.00001 as the pace
- **Then** the roadmap refuses it rather than rounding it
- **And** the pace stays 4

#### Scenario: A decimal comma

- **Given** the pace is 4 points a week
- **When** the person types 2,5 as the pace
- **Then** the roadmap refuses it as not a number
- **And** the pace stays 4

### Requirement: An effort window starts on a worked day

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapBandForecastTests.Waiting_on_a_plan_that_ends_on_a_Friday]
```

The system SHALL move the start of a plan or part sized by its effort that falls on a day the person does not work to their next working day.

#### Scenario: Waiting on a plan that ends on a Friday

- **Given** a plan of 7 points at 7 points a week that waits on a plan ending on Friday 9 October
- **When** the roadmap lays it out
- **Then** it runs from Monday 12 to Friday 16 October

### Requirement: A due date before the start places the plan on that day

```meta
type: requirement
related: [.devbook/domain/work/features.plan.md#surfacing-contradictions-instead-of-fixing-them]
tests: [seam:dotnet:Backlog.Modules.Work.UnitTests.Plans.ImportPlanItemsTests.Due_before_what_it_waits_on_ends]
```

The system SHALL keep a due date that falls before the plan could start, place the plan on that one day, and report the contradiction.

#### Scenario: Due before what it waits on ends

- **Given** a plan due on Wednesday 14 October that waits on a plan ending on Friday 16 October
- **When** the plan is imported
- **Then** it runs on Wednesday 14 October alone
- **And** the roadmap reports the contradiction

### Requirement: A plan with nothing sized takes one working week

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Work.UnitTests.Plans.ImportPlanItemsTests.Unsized_tasks_only]
```

The system SHALL give a plan or part with no due date whose gathered work registered no effort one working week.

#### Scenario: Unsized tasks only

- **Given** a plan with no due date whose tasks registered no estimate and which waits on nothing
- **When** it is imported on Monday 12 October
- **Then** it runs from Monday 12 to Friday 16 October

### Requirement: A named repository holding no task draws the plan's window

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapBandForecastTests.Documentation_named_no_task_filed]
```

The system SHALL draw the part of a repository the plan names but files none of its tasks under over the plan's own window.

#### Scenario: Documentation named, no task filed

- **Given** a plan filed under `app` and `docs`, running from Monday 12 to Friday 16 October, whose tasks are all filed under `app`
- **When** the roadmap draws it
- **Then** `docs`'s band draws it from Monday 12 to Friday 16 October

### Requirement: Waiting work follows a moved plan while the importer places it

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapBandForecastTests.The_plan_it_waits_on_moves_later, integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapBandForecastTests.Waiting_work_placed_by_hand]
```

The system SHALL move work that waits on a moved plan to start the day after it ends, keeping its length, while that work is unstarted and its window is still sized by its effort.

#### Scenario: The plan it waits on moves later

- **Given** an unstarted plan of 7 points sized by its effort that waits on a plan ending on Friday 16 October
- **When** the person moves that plan to end on Friday 23 October
- **Then** the waiting plan runs from Monday 26 to Friday 30 October

#### Scenario: Waiting work placed by hand

- **Given** the waiting plan was moved by hand to Monday 19 to Friday 23 October
- **When** the plan it waits on moves to end on Friday 23 October
- **Then** it keeps its dates
- **And** the roadmap reports the contradiction

### Requirement: A re-imported document brings its items up to date

```meta
type: requirement
related: [.devbook/architecture/adr/0096-entry-text-import-and-the-roadmap.md#7-placed_by_import-says-which-rule-placed-a-window]
tests: [seam:dotnet:Backlog.Modules.Work.UnitTests.Plans.ImportPlanItemsTests.A_renamed_plan]
```

The system SHALL bring a planned item's title, repositories, priority and dependencies up to date from the entry carrying its tag in a re-imported roadmap document, keeping the item's identity.

#### Scenario: A renamed plan

- **Given** an item tagged `release-q4` titled "Release"
- **When** a roadmap document whose `release-q4` entry is titled "Q4 release" is re-imported
- **Then** the same item is titled "Q4 release"

### Requirement: An import removes no planned item

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Work.UnitTests.Plans.ImportPlanItemsTests.A_plan_dropped_from_the_document]
```

The system SHALL keep on the plan every item a re-imported roadmap document no longer describes.

#### Scenario: A plan dropped from the document

- **Given** an item tagged `old-plan` that an earlier roadmap document created
- **When** a document without an `old-plan` entry is imported
- **Then** the item tagged `old-plan` is still planned

### Requirement: An import names what it could not do

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Work.UnitTests.Plans.ImportPlanItemsTests.A_plan_entry_with_no_tag, seam:dotnet:Backlog.Modules.Work.UnitTests.Plans.ImportPlanItemsTests.A_tag_two_items_carry]
```

The system SHALL skip a plan entry with no tag, drop a dependency that names nothing, and update only the first of several items sharing a tag, naming each in the import's report.

#### Scenario: A plan entry with no tag

- **Given** a roadmap document holding a plan entry with no tag
- **When** it is imported
- **Then** no item is created for that entry
- **And** the import names it

#### Scenario: A tag two items carry

- **Given** two planned items tagged `launch`
- **When** a roadmap document with a `launch` entry is imported
- **Then** the item created first is updated
- **And** the import names the other

### Requirement: A circular roadmap document is refused whole

```meta
type: requirement
related: [.devbook/domain/work/domain.plan.invariants.md#invariant-a-cycle-is-refused]
tests: [seam:dotnet:Backlog.Modules.Work.UnitTests.Plans.ImportPlanItemsTests.Two_entries_waiting_on_each_other]
```

The system SHALL refuse a roadmap document whose dependencies would make the plan circular, creating and revising nothing, and name the dependency that did not fit.

#### Scenario: Two entries waiting on each other

- **Given** a roadmap document whose entries `alpha` and `beta` each wait on the other
- **When** it is imported
- **Then** the plan is unchanged
- **And** the import names the dependency that closed the circle

### Requirement: A chosen start wins over work already begun

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Work.UnitTests.Plans.ImportPlanItemsTests.AChosenStart_WinsOverWorkThatHasAlreadyBegun, seam:dotnet:Backlog.Modules.Work.UnitTests.Plans.ImportPlanItemsTests.AChosenStartOfToday_WinsOverWorkThatBeganEarlier, seam:dotnet:Backlog.Modules.Work.UnitTests.Plans.ImportPlanItemsTests.AChosenStartBeforeToday_StartsToday, seam:dotnet:Backlog.Modules.Work.UnitTests.Plans.ImportPlanItemsTests.AChosenStart_LeavesTheWindowAsThePersonsPlacement]
```

When the person puts a plan on a day, the system SHALL start its window there even when its work has begun, or at the first day it can start when that is later.

#### Scenario: Work began before the chosen day

- **Given** a plan whose first task began on Monday 12 October
- **When** the person puts the plan on Monday 26 October
- **Then** its window starts on Monday 26 October
- **And** a later import leaves the window as it is

#### Scenario: The chosen day has passed

- **Given** a plan that waits on nothing
- **When** the person puts it on Friday 2 October
- **Then** its window starts on Monday 12 October

### Requirement: The pace in use is the first one that applies

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Work.UnitTests.Plans.PlanningPaceTests.SettingALanesOwnPaceChoosesItForThatLaneAlone, seam:dotnet:Backlog.Modules.Work.UnitTests.Plans.PlanningPaceTests.ARepositoryWithNoChoiceOfItsOwnReadsTheGlobalTypedPaceAndChoice, integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapBandPaceTests.A_stretch_that_measured_nothing_says_so_and_the_next_one_is_placing_the_lane, integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapBandPaceTests.A_band_whose_every_stretch_measured_nothing_says_Mine_is_used_there, unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.PlanningPaceTests.ThePaceInUseIsTheOneChosen, unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.PlanningPaceTests.AChosenStretchThatMeasuredNothingGivesWayToOneThatDid, unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.PlanningPaceTests.WithNoStretchMeasuredTheTypedPaceIsUsed]
```

The system SHALL place work at the pace set by hand for its band, else the chosen measured pace, else the first measured over two, four or eight weeks, else the typed pace.

#### Scenario: Set by hand

- **Given** the band of `backlog` measured 14 points a week
- **When** the person sets its pace to 2.25 by hand
- **Then** its plans are placed at 2.25 points a week

#### Scenario: Nothing chosen

- **Given** a band with no chosen pace that measured 7 points a week over two weeks
- **When** the roadmap places its plans
- **Then** they are placed at 7 points a week

#### Scenario: The chosen weeks measured nothing

- **Given** a band set to its two-week pace that finished work only twenty days ago
- **When** the roadmap places its plans
- **Then** they are placed at the four-week pace

#### Scenario: Nothing was measured at all

- **Given** a band that measured no pace
- **When** the roadmap places its plans
- **Then** they are placed at the typed pace
- **And** the band says Mine is used

### Requirement: A working week with no hours reads as the default week

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Work.UnitTests.Plans.PlanningPaceTests.AnEmptyWeek_MeasuresAsTheDefaultWeek, unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.EffortWindowTests.AnEmptyWeek_PlacesAsTheDefaultWeek]
```

The system SHALL measure a pace and size a window as on the default working week when the person's week works no hours at all.

#### Scenario: No day is worked

- **Given** every weekday of the working week is turned off
- **When** a plan of 7 points at 7 points a week is laid out from Monday 12 October
- **Then** it runs from Monday 12 to Friday 16 October

## Reading and rescheduling on a timeline

```meta
type: requirements
related: [.devbook/domain/work/features.plan.md#reading-and-rescheduling-on-a-timeline]
```

### Requirement: A drop that moves nothing proposes nothing

```meta
type: requirement
tests: [unit:dotnet:Backlog.UI.Components.UnitTests.RoadmapTimelineTests.A_gesture_that_travelled_no_whole_week_reports_nothing, unit:dotnet:Backlog.UI.Components.UnitTests.RoadmapTimelineTests.An_edge_that_clamps_back_to_where_it_started_reports_nothing, seam:dotnet:Backlog.UI.Components.UnitTests.RoadmapTimelineTests.Picked_up_and_put_back, seam:dotnet:Backlog.UI.Components.UnitTests.RoadmapTimelineTests.An_edge_pulled_past_the_other_edge]
```

The system SHALL propose no plan change when a bar is dropped on its own lane less than half a week from its pick-up point, or a pulled edge clamps back to its previous date.

#### Scenario: Picked up and put back

- **Given** a bar from Wednesday 7 to Friday 9 October
- **When** the person drags it less than half a week along its own lane and drops it
- **Then** no change is proposed and the plan is not saved

#### Scenario: An edge pulled past the other edge

- **Given** a bar from Monday 5 to Thursday 8 October
- **When** the person drags its start one week later, past its end
- **Then** the start stays on Monday 5 October and no change is proposed

### Requirement: A bar's end carries one action

```meta
type: requirement
related: [.devbook/domain/work/requirements.plan.md#planning-work-that-has-no-task-yet]
tests: [integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapBandOpenTasksTests.The_bars_own_action_opens_the_plan_in_tasks_without_opening_the_editor, integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapBandOpenTasksTests.A_bar_no_task_carries_offers_complete_and_completing_it_draws_it_done, unit:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapPlanViewTests.AnItemTasksCarry_OffersToOpenThemInTasks_NamedForTheItem, unit:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapPlanViewTests.AnItemTasksCarry_OffersNothing_WhereTheHostCannotShowTasks, unit:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapPlanViewTests.AnOpenTaskLessItem_OffersToComplete_NeverToOpenInTasks, unit:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapPlanViewTests.ACompletedTaskLessItem_OffersNothingOnItsBar, unit:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapPlanViewTests.AnItemInTwoBands_CarriesItsActionOnTheBarThatEndsLast_Only, unit:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapPlanViewTests.EachItemSaysWhetherTasksCarryIt_AndWhetherItWasCompletedByHand, unit:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapPlanViewTests.AnItemTasksCarry_IsNotCompletedByHand_WhateverDayWasSet, unit:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapPlanViewTests.EveryPartOfAnItemAnswersForTheItem, unit:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapPlanViewTests.WithoutTheGatheredWork_NoItemSaysWhatItOffers]
```

While a plan's latest-ending bar is hovered or focused, its end SHALL show Open in Tasks when tasks carry it, Complete when none does and it is open, and no action when completed by hand.

#### Scenario: A plan its tasks carry

- **Given** a plan with one task filed under it
- **When** the person points at its bar
- **Then** the bar's end shows Open in Tasks, which opens the plan's tasks in the Tasks view

#### Scenario: A task-less open plan

- **Given** a plan that gathers no task and is open
- **When** the person moves keyboard focus to its bar
- **Then** the bar's end shows Complete

#### Scenario: A plan completed by hand

- **Given** a plan that gathers no task and was completed by hand
- **When** the person points at its bar
- **Then** the bar's end shows no action

#### Scenario: A bar at rest

- **Given** a plan with one task filed under it
- **When** the bar is neither hovered nor focused
- **Then** its end shows no action

### Requirement: A bar whose window ended with its work open is drawn as an alert

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapPlanViewTests.OnceTasksCarryAnItemCompletedByHand_TheTasksWin_AndItsPassedWindowIsOverdue, integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapBandForecastTests.A_plan_left_open_past_its_window, integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapBandForecastTests.A_plan_whose_tasks_are_all_done, integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapBandForecastTests.A_plan_still_inside_its_window]
```

The system SHALL draw a bar whose window ended before today while its work is open with an error-red outline and a "!" chip in the fault tone, and open its detail with "Overdue: ended" and the end date.

#### Scenario: A plan left open past its window

- **Given** a plan from Monday 5 to Friday 9 October with one open task
- **When** the roadmap draws it on Monday 12 October
- **Then** its bar has an error-red outline and a "!" chip
- **And** its detail opens with "Overdue: ended 9 Oct 2026"

#### Scenario: A plan whose tasks are all done

- **Given** a plan placed by hand from Monday 5 to Friday 9 October whose one task was done on Thursday 8 October
- **When** the roadmap draws it on Monday 12 October
- **Then** its bar carries no overdue alert

#### Scenario: A plan still inside its window

- **Given** a plan placed by hand from Monday 12 to Friday 16 October with one open task
- **When** the roadmap draws it on Monday 12 October
- **Then** its bar carries no overdue alert

### Requirement: Each part says which part it is

```meta
type: requirement
related: [.devbook/domain/work/domain.md#part, .devbook/domain/work/features.plan.md#reading-the-plan-by-repository]
tests: [seam:dotnet:Backlog.UI.Components.UnitTests.RoadmapTimelineTests.A_bar_that_is_one_of_several_parts_carries_a_chip_saying_which_and_a_whole_bar_none, seam:dotnet:Backlog.UI.Components.UnitTests.RoadmapTimelineTests.A_part_count_of_one_draws_no_chip_even_with_a_key, unit:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapPlanViewTests.EachRepositorysPart_CarriesWhichPartItIs_UnderAKeyItsSiblingsShare, unit:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapPlanViewTests.WorkInThreeRepositories_NamesBothOtherBandsAsAlsoIn, unit:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapPlanViewTests.WorkNamingOneRepositoryKeepsItsBareId, unit:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapPlanViewHandOverTests.EachHandOverPhase_SaysWhichPartItIs_AndWhereTheOthersAre, unit:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapPlanViewArchivedTests.The_active_part_of_an_item_says_its_other_part_is_in_an_archived_repository, unit:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapPlanViewArchivedTests.With_show_archived_on_the_archived_part_is_named_as_also_in]
```

The system SHALL mark each of an item's several parts with an `N/M` chip, in band order or phase order when the work hands over, and say "Part N of M" and its other bands in its detail.

#### Scenario: An item in three repositories

- **Given** a plan filed in the repositories backlog, fincent and site, banded in that order
- **When** the roadmap draws it
- **Then** its bar in the fincent band carries the chip 2/3
- **And** its detail says "Part 2 of 3 · also in backlog, site"

#### Scenario: Work that hands over and back

- **Given** a plan whose work runs in backlog then fincent then backlog again
- **When** the roadmap draws it
- **Then** its bars carry 1/3, 2/3 and 3/3 in phase order
- **And** the first says "Part 1 of 3 · handed over between repositories · also in fincent"

#### Scenario: A part in an archived repository that is not drawn

- **Given** a plan filed in backlog and in an archived repository, with Show archived off
- **When** the roadmap draws it
- **Then** its backlog bar says "Part 1 of 2 · 1 in an archived repository and not drawn"
- **And** its detail names no other repository

#### Scenario: An item in one repository

- **Given** a plan filed in the repository backlog alone
- **When** the roadmap draws it
- **Then** its bar carries no part chip
- **And** its detail names no other repository

### Requirement: Pointing at one part marks its siblings

```meta
type: requirement
related: [.devbook/domain/work/domain.md#part, .devbook/domain/work/features.plan.md#reading-the-plan-by-repository]
tests: [seam:dotnet:Backlog.UI.Components.UnitTests.RoadmapTimelineTests.Pointing_at_one_part_marks_its_siblings_and_nothing_else, seam:dotnet:Backlog.UI.Components.UnitTests.RoadmapTimelineTests.Focusing_one_part_marks_its_siblings_the_way_a_pointer_does, seam:dotnet:Backlog.UI.Components.UnitTests.RoadmapTimelineTests.Pointing_at_a_whole_bar_marks_no_siblings, seam:dotnet:Backlog.UI.Components.UnitTests.RoadmapTimelineTraceTests.A_part_at_an_arrows_far_end_reads_as_both_related_and_a_sibling, seam:dotnet:Backlog.UI.Components.UnitTests.RoadmapTimelineTraceTests.A_sibling_off_the_chain_is_marked_and_not_dimmed]
```

While one part is hovered, focused or pinned, the system SHALL draw a dashed frame on each of its sibling parts and leave those siblings undimmed.

#### Scenario: Pointing at a part

- **Given** a plan filed in the repositories backlog and site
- **When** the person points at its bar in the backlog band
- **Then** its bar in the site band carries a dashed frame
- **And** no other bar does

#### Scenario: Focusing a part

- **Given** a plan filed in the repositories backlog and site
- **When** the person moves keyboard focus to its bar in the site band
- **Then** its bar in the backlog band carries a dashed frame

#### Scenario: Pointing at a whole bar

- **Given** a plan filed in the repository backlog alone
- **When** the person points at its bar
- **Then** no bar carries a dashed frame

#### Scenario: A sibling off the traced chain

- **Given** a plan filed in backlog and site whose backlog part waits on another plan and whose site part has no arrows
- **When** the person points at its backlog part
- **Then** its site part carries a dashed frame and is not dimmed

#### Scenario: A sibling at an arrow's far end

- **Given** a plan whose site part waits on its own backlog part
- **When** the person points at the backlog part
- **Then** the site part is ringed as on the chain and carries a dashed frame

### Requirement: Pointing at something traces its whole chain

```meta
type: requirement
tests: [seam:dotnet:Backlog.UI.Components.UnitTests.RoadmapTimelineTraceTests.Pointing_at_one_link_of_a_chain_traces_the_whole_chain_and_dims_the_rest, seam:dotnet:Backlog.UI.Components.UnitTests.RoadmapTimelineTraceTests.Pointing_at_something_with_no_arrows_dims_nothing, unit:dotnet:Backlog.UI.Components.UnitTests.RoadmapGeometryTraceTests.A_chain_holds_the_links_on_paths_through_the_traced_thing_and_no_others, unit:dotnet:Backlog.UI.Components.UnitTests.RoadmapGeometryTraceTests.Something_with_no_links_is_a_chain_of_itself_alone]
```

While a bar or milestone with arrows is hovered or focused, the system SHALL ring everything else on its chain upstream and downstream, however many links away, and dim whatever is neither on the chain nor a sibling part.

#### Scenario: The middle of a chain

- **Given** plan B waits on plan A and plan C on plan B
- **And** plan D is unlinked
- **When** the person points at plan B
- **Then** plans A and C are ringed and both arrows are drawn as traced
- **And** plan D is dimmed

#### Scenario: The start of a chain

- **Given** plan B waits on plan A and plan C on plan B
- **When** the person moves keyboard focus to plan A
- **Then** plans B and C are ringed

#### Scenario: Something with no arrows

- **Given** plan D with no arrows beside a chain of plans A, B and C
- **When** the person points at plan D
- **Then** nothing on the chart is dimmed

### Requirement: The arrow-count badge pins the trace

```meta
type: requirement
tests: [seam:dotnet:Backlog.UI.Components.UnitTests.RoadmapTimelineTraceTests.The_badge_pins_the_trace_without_opening_the_bar_and_a_second_press_lets_it_go, seam:dotnet:Backlog.UI.Components.UnitTests.RoadmapTimelineTraceTests.A_badge_carries_no_grip_so_a_press_on_it_never_starts_a_drag, seam:dotnet:Backlog.UI.Components.UnitTests.RoadmapTimelineTraceTests.Pinning_another_bar_moves_the_pin_and_the_pin_wins_over_a_hover, seam:dotnet:Backlog.UI.Components.UnitTests.RoadmapTimelineTraceTests.A_click_on_a_bar_still_opens_it_while_a_trace_is_pinned, seam:dotnet:Backlog.UI.Components.UnitTests.RoadmapTimelineTraceTests.The_first_thing_in_a_chain_has_a_badge_too_and_a_bar_with_no_arrows_has_none, seam:dotnet:Backlog.UI.Components.UnitTests.RoadmapTimelineTraceTests.A_bar_too_short_to_hold_its_badge_leaves_it_off_and_T_still_pins_it, seam:dotnet:Backlog.UI.Components.UnitTests.RoadmapTimelineTraceTests.A_wide_enough_bar_holds_its_badge_and_reserves_room_for_it]
```

The system SHALL show a badge counting its arrows on every bar with arrows wide enough to hold it, pinning the bar's trace on a press and releasing it on the next, without opening the bar or dragging.

#### Scenario: Pinning and releasing

- **Given** a chain A, B, C
- **When** the person presses plan B's badge
- **Then** the badge reads 2 and the chain stays traced with the pointer away
- **And** B's editor stays shut
- **When** the person presses it again
- **Then** nothing is ringed or dimmed

#### Scenario: Pressing the badge never drags

- **Given** plan B with arrows, placed from Monday 5 to Friday 16 October
- **When** the person presses its badge and moves the pointer a week along the lane
- **Then** plan B stays from Monday 5 to Friday 16 October

#### Scenario: Moving the pin

- **Given** plan B's trace is pinned
- **And** plan E is on another chain
- **When** the person points at plan E
- **Then** plan B's chain stays traced
- **When** the person presses plan E's badge
- **Then** plan E's chain is traced and plan B's is dimmed

#### Scenario: A click while pinned

- **Given** the trace of plan B is pinned
- **When** the person clicks plan C's bar
- **Then** plan C's editor opens

#### Scenario: Who carries a badge

- **Given** plan B waits on plan A, which has no dependency of its own
- **And** plan D has no arrows
- **When** the roadmap draws them
- **Then** plans A and B carry a badge and plan D carries none

#### Scenario: A bar too short for its badge

- **Given** plan B with arrows, placed on one day only
- **When** the roadmap draws it
- **Then** its bar carries no badge
- **When** the person focuses it and presses T
- **Then** its trace is pinned

#### Scenario: A bar with an end action

- **Given** plan B with arrows and one task filed under it, wide enough for its badge
- **When** the person points at its bar
- **Then** the badge sits clear of Open in Tasks at the bar's end

### Requirement: T pins the trace of what has focus

```meta
type: requirement
tests: [seam:dotnet:Backlog.UI.Components.UnitTests.RoadmapTimelineTraceTests.T_on_a_focused_bar_pins_its_trace_and_T_again_clears_it, seam:dotnet:Backlog.UI.Components.UnitTests.RoadmapTimelineTraceTests.T_on_a_focused_milestone_pins_its_trace]
```

The system SHALL pin the trace of the focused bar or milestone when the person presses T, and release it when T is pressed again.

#### Scenario: T on a bar

- **Given** keyboard focus on plan B, which waits on plan A
- **When** the person presses T
- **Then** the chain A, B stays traced with focus moved away
- **When** the person returns focus to plan B and presses T again
- **Then** nothing is ringed or dimmed

#### Scenario: T on a milestone

- **Given** keyboard focus on a milestone that plan A leads to
- **When** the person presses T
- **Then** the milestone is drawn pinned and plan A stays ringed with focus moved away

### Requirement: Escape releases a pin once nothing is grabbed

```meta
type: requirement
tests: [seam:dotnet:Backlog.UI.Components.UnitTests.RoadmapTimelineTraceTests.Escape_with_a_pin_and_nothing_grabbed_clears_the_pin, seam:dotnet:Backlog.UI.Components.UnitTests.RoadmapTimelineTraceTests.Escape_while_a_bar_is_grabbed_cancels_the_grab_and_keeps_the_pin]
```

The system SHALL release a pinned trace when the person presses Escape in the chart, and keep it when that Escape cancels a grab or a pointer gesture.

#### Scenario: Escape with nothing grabbed

- **Given** the trace of plan B is pinned and no bar is grabbed
- **When** the person presses Escape
- **Then** nothing is ringed or dimmed

#### Scenario: Escape while a bar is grabbed

- **Given** the trace of plan B is pinned and the person has grabbed plan C with the keyboard and moved it a week
- **When** the person presses Escape
- **Then** plan C is back where it was
- **And** plan B's chain stays traced

### Requirement: A pin is let go when its bar leaves the chart

```meta
type: requirement
tests: seam:dotnet:Backlog.UI.Components.UnitTests.RoadmapTimelineTraceTests.A_pin_on_a_bar_that_leaves_the_chart_is_let_go_and_hovering_traces_again
```

The system SHALL release a pinned trace when the bar or milestone it is on is no longer drawn on the chart.

#### Scenario: The pinned bar is filtered away

- **Given** the trace of plan B is pinned
- **When** a filter takes plan B off the chart
- **Then** nothing is ringed or dimmed
- **When** the person points at plan C
- **Then** plan C's chain is traced

### Requirement: Arrows sharing a corridor are drawn apart

```meta
type: requirement
tests: [unit:dotnet:Backlog.UI.Components.UnitTests.RoadmapGeometryTraceTests.An_arrow_alone_in_its_corridor_keeps_exactly_the_plain_path, unit:dotnet:Backlog.UI.Components.UnitTests.RoadmapGeometryTraceTests.Elbows_turning_in_one_column_are_drawn_in_columns_of_their_own, unit:dotnet:Backlog.UI.Components.UnitTests.RoadmapGeometryTraceTests.Detours_returning_along_one_channel_are_drawn_along_channels_of_their_own, unit:dotnet:Backlog.UI.Components.UnitTests.RoadmapGeometryTraceTests.Runs_that_share_a_column_without_overlapping_keep_their_plain_paths, unit:dotnet:Backlog.UI.Components.UnitTests.RoadmapGeometryTraceTests.Returns_that_share_a_channel_without_overlapping_keep_their_plain_paths, unit:dotnet:Backlog.UI.Components.UnitTests.RoadmapGeometryTraceTests.Elbows_with_little_room_take_every_free_column_before_any_two_share_one, seam:dotnet:Backlog.UI.Components.UnitTests.RoadmapTimelineCorridorTests.Two_elbows_turning_in_one_column, seam:dotnet:Backlog.UI.Components.UnitTests.RoadmapTimelineCorridorTests.Two_detours_returning_along_one_channel, seam:dotnet:Backlog.UI.Components.UnitTests.RoadmapTimelineCorridorTests.Sharing_without_overlapping, seam:dotnet:Backlog.UI.Components.UnitTests.RoadmapTimelineCorridorTests.An_arrow_alone, seam:dotnet:Backlog.UI.Components.UnitTests.RoadmapTimelineCorridorTests.Little_room]
```

The system SHALL draw arrows whose vertical runs or return detours would overlap in one column or channel in a column or channel each while a free one is left, and draw every other arrow along its plain path.

#### Scenario: Two elbows turning in one column

- **Given** plans B and C both waiting on plan A, their arrows turning down in the same column with overlapping runs
- **When** the roadmap draws the arrows
- **Then** each run is drawn in a column of its own

#### Scenario: Two detours returning along one channel

- **Given** two arrows that loop back to earlier work along the same channel, their returns overlapping
- **When** the roadmap draws the arrows
- **Then** each return is drawn along a channel of its own

#### Scenario: Sharing without overlapping

- **Given** two arrows whose runs share a column, one above the other with no overlap
- **When** the roadmap draws the arrows
- **Then** both keep their plain paths

#### Scenario: An arrow alone

- **Given** one arrow with no other arrow in its column or channel
- **When** the roadmap draws it
- **Then** it keeps exactly its plain path

#### Scenario: Little room

- **Given** three overlapping runs in a gap between bars with room for two free columns beside their own
- **When** the roadmap draws the arrows
- **Then** every free column is taken before any two runs share one

### Requirement: A detour under its own row steps down only

```meta
type: requirement
tests: [unit:dotnet:Backlog.UI.Components.UnitTests.RoadmapGeometryTraceTests.Detours_under_their_own_row_step_down_only_and_never_through_a_bar, seam:dotnet:Backlog.UI.Components.UnitTests.RoadmapTimelineCorridorTests.Several_detours_in_one_row]
```

The system SHALL draw each arrow that doubles back within one row returning under that row's bar, each overlapping return lower while room is left above the next row, never up through the bar it left.

#### Scenario: Several detours in one row

- **Given** five plans in one row each wait on work there that ends after they start
- **And** their returns overlap
- **When** the roadmap draws the arrows
- **Then** each return runs in its own lower channel under the row's bar
- **And** none crosses a bar

### Requirement: The roadmap stays open until another view replaces it

```meta
type: requirement
related: [.devbook/architecture/adr/0098-the-desktop-shell-stack-view-switch-and-windows.md]
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.HomeInboxWiringTests.Escape_in_the_roadmap, integration:dotnet:Backlog.Desktop.UI.UnitTests.HomeInboxWiringTests.Closing_the_Inbox]
```

The system SHALL keep the roadmap as the main view until the person picks another view, and return to it when the Inbox, the Devbook, Insights, Tools, the session list or the pull requests list opened over it closes.

#### Scenario: Escape in the roadmap

- **Given** the roadmap is open with nothing grabbed and no trace pinned
- **When** the person presses Escape
- **Then** the roadmap stays open

#### Scenario: Closing the Inbox

- **Given** the person opened the Inbox from the roadmap
- **When** the person closes the Inbox
- **Then** the roadmap shows again

### Requirement: The band for work under no repository is always drawn

```meta
type: requirement
related: [.devbook/domain/work/features.plan.md#reading-the-plan-by-repository, .devbook/domain/work/domain.md#band]
tests: [integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapBandTests.Every_item_has_a_repository, integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapBandPlaceHereTests.Planning_the_next_project]
```

The system SHALL always draw the band for work under no configured repository, unnamed and uncoloured, announced as "No repository", with one empty "Planned" lane when nothing is filed there.

#### Scenario: Every item has a repository

- **Given** a plan whose items are all filed under configured repositories
- **When** the roadmap draws it
- **Then** a last band with one empty "Planned" lane is drawn
- **And** a screen reader calls it "No repository"

#### Scenario: Planning the next project

- **Given** the roadmap is open
- **When** the person double-clicks in the "Planned" lane of that band
- **Then** a new item filed under no repository is started there

### Requirement: The roadmap draws a Goals band below its dates

```meta
type: requirement
related: [.devbook/domain/work/features.plan.md#the-goals-band, .devbook/architecture/adr/0097-goals-and-impediments-replace-sprints.md#11-the-roadmap-draws-a-goals-band]
tests: [integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapBandGoalsTests.The_band_sits_below_the_dates_band_with_one_row_per_goal_in_goal_order, integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapBandGoalsTests.A_span_runs_from_the_earliest_plan_start_to_the_due_day_and_says_title_and_done_of_total, integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapBandGoalsTests.A_goal_holding_no_plan_starts_on_its_first_attachment_day_and_at_risk_is_drawn_in_the_warning_colour, integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapBandGoalsTests.Nothing_is_placed_on_a_goals_row, integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapBandGoalsTests.A_stand_up_read_that_lands_after_the_plan_is_drawn_draws_the_band, unit:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapGoalsBandTests.With_no_milestones_the_band_comes_first]
```

The system SHALL draw below the Dates band, in goal order, one locked span per goal from its plans' earliest start, or its first attachment's day, to its due day, titled with `done/total`.

#### Scenario: A goal holding two plans

- **Given** a goal due 18 December holding +payments-export from 23 November and +bank-files
- **And** 7 of 12 items are done
- **When** the roadmap draws it
- **Then** it spans 23 November to 18 December
- **And** it reads "Customers get paid faster 7/12"
- **And** it is locked

#### Scenario: A goal holding no plan

- **Given** a goal holding two tasks, the first attached on 26 November
- **When** the roadmap draws it
- **Then** its span starts on 26 November

### Requirement: A goal At risk carries a chip that says so in words

```meta
type: requirement
related: [.devbook/domain/work/features.plan.md#the-goals-band]
tests: integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapBandGoalsTests.A_goal_holding_no_plan_starts_on_its_first_attachment_day_and_at_risk_is_drawn_in_the_warning_colour
```

The system SHALL put on the span of a goal At risk a warning chip reading "At risk" in words, never the ⚠ an impediment puts on a plan.

#### Scenario: A goal At risk

- **Given** a goal At risk, due 11 December
- **When** the roadmap draws it
- **Then** its span carries a warning chip that reads "At risk"
- **And** the chip is not the ⚠ a held-back plan carries

### Requirement: A goal's landing date is a marker on its row, and no goal draws no band

```meta
type: requirement
related: [.devbook/domain/work/features.plan.md#the-goals-band, .devbook/domain/work/domain.goal.md#goal-forecast]
tests: [integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapBandGoalsTests.The_landing_marker_follows_the_due_day_when_late_and_is_absent_without_a_landing_date, integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapBandGoalsTests.No_goal_draws_no_band_and_marks_no_bar, integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapBandGoalsTests.A_goal_set_while_the_roadmap_is_open_draws_the_band, unit:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapGoalsBandTests.A_chart_with_nothing_on_it_gets_no_band]
```

The system SHALL draw a goal's landing date as a marker on its row, none without one, and draw no Goals band while no goal is set.

#### Scenario: A goal landing after its due day

- **Given** a goal due 11 December, expected to land on 23 December
- **When** the roadmap draws it
- **Then** a marker on its row on 23 December reads "lands 23 Dec, after its due day"

#### Scenario: A goal with no landing date

- **Given** a goal with open items and none done in the last four iterations
- **When** the roadmap draws it
- **Then** its row carries no landing marker

#### Scenario: No goal

- **Given** no goal is set
- **When** the roadmap draws the plan
- **Then** no Goals band is drawn and no plan bar carries a goal mark

### Requirement: A goal marks the plans it holds and picks them out

```meta
type: requirement
related: [.devbook/domain/work/features.plan.md#the-goals-band]
tests: [integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapBandGoalsTests.Each_plan_the_goal_holds_by_tag_carries_its_mark_and_selecting_the_span_picks_them_out, integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapBandGoalsTests.A_plan_whose_entry_another_goal_holds_as_a_task_keeps_its_own_goals_mark, unit:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapGoalsBandTests.Selecting_a_span_picks_out_the_bars_of_the_plans_it_holds]
```

The system SHALL mark each bar of a plan a goal holds by its tag with `◆n`, n being the goal's place in the band, and pick those bars out while the goal's span is selected.

#### Scenario: Selecting a goal

- **Given** the first goal holds +payments-export and +bank-files
- **When** the person selects its span
- **Then** both plans' bars carry ◆1 and are picked out
- **And** no plan editor opens

#### Scenario: Another goal holds one of the plan's entries

- **Given** the first goal holds +bank-files and the second holds one of its tasks
- **When** the roadmap draws +bank-files
- **Then** its bar carries ◆1 only

### Requirement: A plan an open impediment holds back carries its warning

```meta
type: requirement
related: [.devbook/domain/work/features.plan.md#the-goals-band, .devbook/domain/work/domain.impediment.md#impediment]
tests: [integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapBandGoalsTests.A_plan_an_open_impediment_holds_back_by_its_tag_carries_a_warning_titled_with_it, unit:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapGoalsBandTests.A_plan_an_open_impediment_holds_back_through_one_of_its_entries_carries_its_warning, unit:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapGoalsBandTests.Without_the_rollup_an_entry_impediment_marks_nothing]
```

The system SHALL put on a plan's bars a ⚠ warning chip titled with the first-raised open impediment holding it back by its tag or an entry, and say "Held back:" with that title in its detail.

#### Scenario: Held back by its tag

- **Given** the open impediment "Bank sample files missing" holds back +bank-files
- **When** the roadmap draws +bank-files
- **Then** its bar carries a warning chip titled "Bank sample files missing"

#### Scenario: Held back through an entry

- **Given** an open impediment holds back one task filed under +bank-files
- **When** the roadmap draws +bank-files
- **Then** its bar carries that impediment's warning

#### Scenario: A resolved impediment

- **Given** a resolved impediment held back +payments-export
- **When** the roadmap draws +payments-export
- **Then** its bar carries no warning

## Reading a plan's steps inside its item

```meta
type: requirements
related: [.devbook/domain/work/features.plan.md#reading-a-plans-steps-inside-its-item]
```

### Requirement: The bar fills with the effort done

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapBandStepsTests.Half_the_effort_done]
```

The system SHALL fill a planned item's bar with the effort done over the effort registered, with the count of unsized steps beside it.

#### Scenario: Half the effort done

- **Given** an item gathering a done 4-point task, an open 4-point task and an open task with no estimate
- **When** the roadmap draws the item
- **Then** its bar is half filled
- **And** one unsized step is counted beside it

## Laying out a plan whose tasks arrived first

```meta
type: requirements
related: [.devbook/domain/work/features.plan.md#laying-out-a-plan-whose-tasks-arrived-first]
```

### Requirement: The shelf lists the plan tags no item holds

```meta
type: requirement
related: [.devbook/domain/work/domain.md#plan-sigil]
tests: [integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapBandShelfTests.A_plan_imported_as_tasks, integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapBandShelfTests.A_general_tag]
```

The system SHALL list on a shelf beside the timeline, one card each, every plan tag written with the plan sigil that tasks carry and no planned item holds, and draw no shelf when there is none.

#### Scenario: A plan imported as tasks

- **Given** two 4-point tasks and one unsized task tagged `+payments-export`
- **And** no item tagged `payments-export`
- **When** the roadmap opens
- **Then** the shelf holds a card reading `+payments-export`, 3 tasks, 8 points, 1 unsized

#### Scenario: A general tag

- **Given** tasks tagged `#payments-export` and no item tagged `payments-export`
- **When** the roadmap opens
- **Then** no shelf is drawn

### Requirement: Plan it lays the plan out from its tasks' effort

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapBandShelfTests.Planning_a_shelved_plan]
```

The system SHALL create, on Plan it, an item titled from the card's tag, filed under its tasks' repositories and placed from their registered effort, and take the card off the shelf.

#### Scenario: Planning a shelved plan

- **Given** the shelf holds a card for `+payments-export`, whose tasks are filed under `app`
- **When** the person presses Plan it
- **Then** an item tagged `payments-export` is placed in `app`'s band
- **And** the card leaves the shelf

### Requirement: An import lays out task-only plans only when asked

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.ImportPlanAcrossRoadmapTests.Refreshing_a_plan_s_tasks]
```

The system SHALL create an item per plan tag of an imported document holding no plan entry only while the Import dialog's option for it, off by default, is on.

#### Scenario: Refreshing a plan's tasks

- **Given** a document of task entries tagged `+payments-export` and no plan entry
- **When** it is imported with the option left off
- **Then** no planned item is created
