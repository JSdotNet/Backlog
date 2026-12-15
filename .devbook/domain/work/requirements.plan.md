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
tests: [unit:dotnet:Backlog.Modules.Work.UI.UnitTests.RoadmapPlanViewTests.AnOpenTaskLessItem_OffersToComplete_NeverToOpenInTasks, unit:dotnet:Backlog.Modules.Work.UI.UnitTests.RoadmapPlanViewTests.AnItemTasksCarry_OffersToOpenThemInTasks_NamedForTheItem, integration:dotnet:Backlog.Modules.Work.UI.UnitTests.RoadmapBandEditingTests.CompletingFromTheEditor_StoresTheDay_AndDrawsTheBarDone]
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
tests: [integration:dotnet:Backlog.Modules.Work.UI.UnitTests.RoadmapBandEditingTests.OpenInTasksIsNotOfferedForAnItemNoTaskCarries, integration:dotnet:Backlog.Modules.Work.UI.UnitTests.RoadmapBandEditingTests.OpenInTasksIsOfferedForAnExistingItemWithATag_WhenTheShellCanOpenIt, integration:dotnet:Backlog.Modules.Work.UI.UnitTests.RoadmapBandEditingTests.CompleteRaisesTheItemsId_ForWorkNoTaskCarries, integration:dotnet:Backlog.Modules.Work.UI.UnitTests.RoadmapBandEditingTests.ReopenIsOfferedInsteadOfComplete_OnceTheWorkWasCompleted, integration:dotnet:Backlog.Modules.Work.UI.UnitTests.RoadmapBandEditingTests.CompleteIsNotOfferedForNewWork, integration:dotnet:Backlog.Modules.Work.UI.UnitTests.RoadmapBandEditingTests.ReopeningFromTheEditor_ClearsTheDay]
```

A plan's editor SHALL offer Open in Tasks only while tasks carry the plan, Complete only while no task does and it is open, and Reopen only while it is completed by hand.

#### Scenario: A plan completed by hand

- **Given** "Write the launch post" gathers no task and was completed on Friday 9 October
- **When** the person opens its editor
- **Then** the editor offers Reopen, and neither Complete nor Open in Tasks

#### Scenario: Reopening

- **Given** "Write the launch post" was completed on Friday 9 October
- **When** the person chooses Reopen in its editor
- **Then** the plan is open again and has no completion date

### Requirement: A plan completed by hand is drawn finished where it was planned

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.Work.UI.UnitTests.RoadmapPlanViewTests.ATaskLessItemCompletedByHand_IsDrawnFinished_WhereItWasPlanned_AndNeverOverdue, unit:dotnet:Backlog.Modules.Work.UI.UnitTests.RoadmapPlanViewTests.ATaskLessItemCompletedByHand_IsDrawnFinished_WithoutAForecastToo]
```

The system SHALL draw a plan completed by hand over its planned window, locked and in the done style [every finished part wears](#requirement-a-finished-part-is-drawn-as-done), and never as overdue or as work with no task yet.

#### Scenario: A plan completed after its window ended

- **Given** "Write the launch post" gathers no task and was completed on Monday 12 October
- **When** the roadmap draws the plan
- **Then** its bar runs from Monday 5 to Friday 9 October in the done style
- **And** the bar is locked, carries no overdue alert, and is not outlined as work with no task yet

### Requirement: Keep-up leaves a plan completed by hand alone

```meta
type: requirement
tests: unit:dotnet:Backlog.Modules.Work.Plans.UnitTests.RoadmapItemCompletionTests.TheKeepUpProjection_LeavesAnItemCompletedByHandWhereItWasPlanned
```

The system SHALL leave the window of a plan completed by hand as it is stored, even when the plan is sized by its effort.

#### Scenario: An effort-sized plan completed by hand

- **Given** "Write the launch post" was placed by its effort, gathers no task, and was completed on Thursday 8 October
- **When** the roadmap draws the plan on Monday 12 October
- **Then** its window stays from Monday 5 to Friday 9 October and does not start today

### Requirement: Work waiting on a plan completed by hand waits until its completion date

```meta
type: requirement
tests: unit:dotnet:Backlog.Modules.Work.Plans.UnitTests.RoadmapItemCompletionTests.WhatWaitsOnAnItemCompletedByHand_IsReleasedWhenItWasCompleted_NotWhenItsWindowEnds
```

The system SHALL end the wait of every item that depends on a plan completed by hand on the plan's completion date rather than on its planned end.

#### Scenario: Completed early

- **Given** "Publish the launch" waits on "Write the launch post", which was completed on Wednesday 7 October
- **When** the roadmap lays out "Publish the launch"
- **Then** its wait on "Write the launch post" ends on Wednesday 7 October, not on Friday 9 October

### Requirement: The dashboard reads a plan completed by hand as finished

```meta
type: requirement
related: [.devbook/domain/insights/features.md#whether-each-plan-will-land-in-its-window]
tests: [unit:dotnet:Backlog.Modules.Insights.Adapters.UnitTests.FileSystem.RoadmapPlanProgressSourceTests.A_task_less_item_completed_by_hand_crosses_as_finished_on_the_day_it_was_completed, unit:dotnet:Backlog.Modules.Insights.Adapters.UnitTests.FileSystem.RoadmapPlanProgressSourceTests.An_item_its_tasks_carry_crosses_by_its_tasks_whatever_day_was_set_by_hand]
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

## Carrying the pace with the person

```meta
type: requirements
related: [.devbook/domain/work/features.plan.md#carrying-the-pace-with-the-person]
```

### Requirement: Day overrides travel inside the working week

```meta
type: requirement
```

The system SHALL carry day overrides inside the working week of the synced pace document, under that week's own change stamp, so the newer change to the week wins with its overrides.

#### Scenario: A blocked day reaches the other device

- **Given** two paired devices with sync on
- **When** the person blocks Friday 9 October on the first device
- **Then** the second device counts no hours on Friday 9 October

#### Scenario: A newer change to the week wins with its overrides

- **Given** the first device blocked Friday 9 October and the second device has not pulled it
- **When** the person changes Monday's hours on the second device and the devices sync
- **Then** both devices hold the second device's working week, and Friday 9 October is worked

### Requirement: A working week without overrides has none

```meta
type: requirement
```

The system SHALL read a working week that carries no overrides list as one with no day overrides.

#### Scenario: A pace saved before overrides existed

- **Given** a pace document whose working week has no overrides list
- **When** the roadmap opens
- **Then** every date counts the hours its weekday's pattern gives it

## Reading the near term closely

```meta
type: requirements
related: [.devbook/domain/work/features.plan.md#reading-the-near-term-closely]
```

### Requirement: A date that is not worked is hatched

```meta
type: requirement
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
```

The system SHALL put a small marker on the head of every date that carries a day override, and on no other head, without changing the look its worked or not-worked state gives it.

#### Scenario: One blocked date among a pattern week

- **Given** the person blocked Friday 9 October
- **When** the axis shows that week in days
- **Then** Friday 9 October's head looks like Sunday 11 October's and carries the marker, and Sunday 11 October's head does not

#### Scenario: One unblocked weekend date

- **Given** the person unblocked Saturday 10 October
- **When** the axis shows that week in days
- **Then** Saturday 10 October's head looks like an ordinary head and carries the marker

### Requirement: A week head sums its dates

```meta
type: requirement
```

The system SHALL count as each week head's planned hours the sum of the working hours of its seven dates, day overrides included.

#### Scenario: A week with one blocked and one unblocked date

- **Given** today is Saturday 3 October, the person blocked Friday 9 October and unblocked Saturday 10 October, whose stored hours are 10:00 to 14:00
- **When** the axis shows week 41
- **Then** its head reads 38 hours

### Requirement: The Hours switch shows or hides the hours line

```meta
type: requirement
```

The system SHALL put one Hours switch on the roadmap toolbar, on by default and remembered on the device without syncing, and show no hours on any head while it
is off.

#### Scenario: Turning the hours off

- **Given** the Hours switch is on
- **When** the person turns it off
- **Then** no day or week head shows an hours figure, and every column keeps its width

#### Scenario: The choice stays on the device

- **Given** two paired devices with sync on, and the person turned the Hours switch off on the first
- **When** the person restarts the app on the first device and opens the roadmap on the second
- **Then** the first device's switch is still off and the second device's is on

### Requirement: A head that has begun shows its actual hours

```meta
type: requirement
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

- **Given** today is Monday 12 October, a worked day, and the person's working stretches total 3 hours so far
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
```

The system SHALL count as a date's actual hours the time the person's working stretches cover on that date, over every session on every paired machine, counting overlapping time once.

#### Scenario: Two turns 20 minutes apart join

- **Given** on Thursday 8 October the person prompted at 10:00, the agent answered until 10:05, and the person prompted again at 10:20 and the agent answered until 10:30
- **When** the axis shows that day
- **Then** its actual hours are one stretch of 30 minutes, from 10:00 to 10:30

#### Scenario: Two turns 40 minutes apart stay apart

- **Given** on Thursday 8 October the person prompted at 10:00, the agent answered until 10:05, and the person prompted again at 10:40 and the agent answered until 10:45
- **When** the axis shows that day
- **Then** its actual hours are two stretches of 5 minutes each, and the 35 minutes between them count nothing

#### Scenario: The pause counts from the end of the answer

- **Given** on Thursday 8 October the person prompted at 09:00, the agent answered until 09:40, and the person prompted again at 09:45 and the agent answered until 09:50
- **When** the axis shows that day
- **Then** its actual hours are one stretch of 50 minutes, from 09:00 to 09:50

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

- **Given** on Thursday 8 October the person prompted at 11:00, the agent answered until 11:45, and the person made no turn after it
- **When** the axis shows that day
- **Then** its actual hours are one stretch of 45 minutes, from 11:00 to 11:45

#### Scenario: Overnight subagent work adds nothing

- **Given** the person's last turn on Wednesday 7 October came at 22:00, its reply ended at 22:10, and subagents went on working until 06:00 on Thursday 8 October with no human turn
- **When** the axis shows Thursday 8 October
- **Then** the night's subagent work adds no actual hours to it

#### Scenario: Overlapping stretches count once

- **Given** on Thursday 8 October the person worked a stretch from 14:00 to 15:00 on one paired machine and a stretch from 14:30 to 15:30 on the other
- **When** the axis shows that day
- **Then** its actual hours are 1.5 hours

### Requirement: Only the person's turns make a stretch

```meta
type: requirement
```

The system SHALL start or extend a working stretch only at a human turn.

#### Scenario: A hand-back or a task notification is not a human turn

- **Given** on Thursday 8 October the person prompted at 10:00, the agent answered until 10:05, and at 10:20 a task notification and a subagent's hand-back made the agent answer again until 10:40
- **When** the axis shows that day
- **Then** its actual hours are one stretch of 5 minutes, from 10:00 to 10:05

#### Scenario: An answer to the agent's question is a human turn

- **Given** on Thursday 8 October the person prompted at 10:00, the agent asked a question at 10:10, and the person answered it at 10:25 and the agent answered until 10:35
- **When** the axis shows that day
- **Then** its actual hours are one stretch of 35 minutes, from 10:00 to 10:35

#### Scenario: A session that does not record who made a turn

- **Given** a Copilot session ran from 09:00 to 12:00 on Thursday 8 October
- **When** the axis shows that day
- **Then** that session adds no actual hours

### Requirement: A begun head's hours open the report behind them

```meta
type: requirement
```

The system SHALL let the person open, from the hours on a begun day or week head, the working days of its week with each day's total and the working stretches it adds up from.

#### Scenario: Checking a day's figure

- **Given** today is Monday 5 October and Thursday 1 October's head reads "4.0h"
- **When** the person presses "4.0h"
- **Then** the report opens on 28 September to 4 October, Thursday's total reads 4.0h, and its stretches each show when they ran, how long they count and their prompts

#### Scenario: The day head still toggles

- **Given** Thursday 1 October's head reads "4.0h"
- **When** the person presses "4.0h"
- **Then** Thursday 1 October stays a worked day

### Requirement: A begun head shows no hours when actual hours cannot be read

```meta
type: requirement
```

The system SHALL show no hours on a head that has begun when the actual hours cannot be read, because a planned figure there would read as hours worked.

#### Scenario: Session activity is unreadable

- **Given** today is Monday 12 October and the session activity cannot be read
- **When** the roadmap opens on last week in days
- **Then** the heads of last week, today and week 42 show no hours, Tuesday 13 October's head reads "8.5h", and the bars are drawn as before

## Blocking and unblocking a day

```meta
type: requirements
related: [.devbook/domain/work/features.plan.md#blocking-and-unblocking-a-day]
```

### Requirement: A day head is a toggle

```meta
type: requirement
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
```

The system SHALL count no working hours on a date the person blocked.

#### Scenario: Blocking a Friday

- **Given** Friday 9 October is worked from 09:00 to 17:30
- **When** the person blocks it
- **Then** its head shows no hours and week 41 counts 34 hours

### Requirement: An unblocked date counts its weekday's hours

```meta
type: requirement
```

The system SHALL count on a date the person unblocked the hours from the start to the end its weekday stores in the weekly pattern.

#### Scenario: Unblocking a Saturday

- **Given** Saturday is not worked and stores 10:00 to 14:00
- **When** the person unblocks Saturday 10 October
- **Then** that date counts 4 hours and Saturday 17 October still counts none

### Requirement: Returning to the pattern removes the override

```meta
type: requirement
```

The system SHALL remove a date's day override when a press makes the date match its weekday's pattern again.

#### Scenario: Unblocking a blocked Friday

- **Given** the person blocked Friday 9 October
- **When** the person presses its head again
- **Then** Friday 9 October holds no override and counts 8.5 hours

### Requirement: A past date can be changed

```meta
type: requirement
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
```

The system SHALL put a Days off button on the roadmap toolbar that opens the Days off dialog.

#### Scenario: Opening the dialog

- **Given** the roadmap is open
- **When** the person presses Days off on the toolbar
- **Then** the Days off dialog opens

### Requirement: The dialog lists every day override

```meta
type: requirement
```

The Days off dialog SHALL list every day override with its date, weekday and blocked or unblocked state, dates to come first and soonest first, and past dates only once the person asks.

#### Scenario: Future overrides first, past ones hidden

- **Given** today is Saturday 3 October and the person blocked Friday 25 September and Friday 9 October and unblocked Saturday 17 October
- **When** the person opens the Days off dialog
- **Then** it lists "Fri 9 Oct, blocked" and then "Sat 17 Oct, unblocked", and not Friday 25 September

#### Scenario: Showing the past

- **Given** the same overrides and the Days off dialog is open
- **When** the person presses "Show past"
- **Then** the list also shows "Fri 25 Sep, blocked", after the dates still to come

### Requirement: A range of days off blocks only the worked dates

```meta
type: requirement
```

A range added in the Days off dialog SHALL block each date the weekly pattern works, add no override where it leaves one off, and remove any unblocked override, making every date a day off.

#### Scenario: Two weeks off

- **Given** the default working week and no day overrides
- **When** the person adds days off from Monday 12 October to Sunday 25 October
- **Then** the ten weekdays from Monday 12 to Friday 23 October are blocked, the four weekend dates carry no override, and weeks 42 and 43 each count no hours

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
```

The system SHALL remove a date's day override when the person removes its entry from the Days off dialog.

#### Scenario: Removing a blocked Friday

- **Given** the person blocked Friday 9 October
- **When** the person removes its entry in the Days off dialog
- **Then** the entry leaves the list and Friday 9 October counts 8.5 hours

### Requirement: The dialog writes the overrides a head press writes

```meta
type: requirement
```

The system SHALL record each Days off dialog change as the same day override a press on the date's head records, and lay the bars out again as soon as it is made.

#### Scenario: The head shows a date blocked in the dialog

- **Given** the axis shows the week of Monday 5 October in days
- **When** the person adds days off from Friday 9 October to Friday 9 October in the Days off dialog
- **Then** Friday 9 October's head looks like Sunday 11 October's, carries the marker, and is named "Unblock Fri 9 Oct"

#### Scenario: A plan moves at once

- **Given** a plan of 7 points at 7 points a week starts on Monday 5 October
- **When** the person adds days off from Wednesday 7 October to Wednesday 7 October in the Days off dialog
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
tests: [unit:dotnet:Backlog.Modules.Work.UI.UnitTests.RoadmapPlanViewTests.WithFinishedWorkHidden_AFinishedItemIsNotDrawn_NorTheArrowToIt, unit:dotnet:Backlog.Desktop.UI.UnitTests.ShellNavigationStoreTests.The_roadmap_completed_switch_is_on_until_turned_off_and_off_survives_a_restart, integration:dotnet:Backlog.Modules.Work.UI.UnitTests.RoadmapBandTests.TheCompletedSwitch_IsOnUntilTurnedOff_AndOffIsKeptOnThisDevice]
```

The system SHALL put one Completed switch on the roadmap toolbar beside Hours, on by default and kept per device, unsynced, and while off draw no plan that is all done or completed by hand.

#### Scenario: Turning the finished plans off

- **Given** the Completed switch is on, "Write the launch post" was finished on Friday 9 October, and "Publish the launch" waits on it in the same lane
- **When** the person turns the switch off
- **Then** "Write the launch post" is not drawn, its lane closes up over "Publish the launch", and no arrow is drawn between them

#### Scenario: The choice stays on the device

- **Given** two paired devices with sync on, and the person turned the Completed switch off on the first
- **When** the person restarts the app on the first device and opens the roadmap on the second
- **Then** the first device's switch is still off and the second device's is on

## Archiving a finished plan's project note

```meta
type: requirements
related: [.devbook/domain/work/features.plan.md#archiving-a-finished-plans-project-note]
```

### Requirement: A plan that finishes is offered the archive move once

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.ProjectNoteArchiveTests.A_plan_that_finishes_while_the_app_is_open_is_offered_once, unit:dotnet:Backlog.Desktop.UI.UnitTests.ProjectNoteArchiveTests.A_plan_already_finished_when_the_app_opens_is_left_to_the_weekly_review, unit:dotnet:Backlog.Desktop.UI.UnitTests.ProjectNoteArchiveTests.A_Brain_with_no_archive_area_is_never_offered_the_move, unit:dotnet:Backlog.Desktop.UI.UnitTests.ProjectNoteArchiveTests.An_old_plan_is_not_offered_when_the_archive_area_appears_later, unit:dotnet:Backlog.Modules.Work.Plans.UnitTests.FinishedProjectNoteTests.Only_a_finished_plans_resolved_project_notes_are_selected, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainRoadmapProjectNotesTests.Only_a_note_in_the_projects_area_can_be_archived, unit:dotnet:Backlog.UI.Components.UnitTests.ToastTrayTests.An_offer_draws_its_button_runs_it_on_the_press_and_goes]
```

The system SHALL, when a plan whose project note sits in the projects area of a Brain with an archive area becomes finished while the app is open, raise one toast offering **Move the project note to the archive**, and SHALL offer each plan once per device.

#### Scenario: The last task of a plan is ticked off

- **Given** the plan "House move" names `#brain:projects/house.md`, and one of its tasks is still open
- **When** the person ticks that task off
- **Then** a toast says "House move is done" and offers **Move the project note to the archive**

### Requirement: The press moves the note unchanged and the Knowledge Ref follows

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.ProjectNoteArchiveTests.The_press_moves_the_file_unchanged_and_the_Knowledge_Ref_follows, unit:dotnet:Backlog.Desktop.UI.UnitTests.ProjectNoteArchiveTests.Pressing_the_offer_archives_the_note_and_says_where_it_went, unit:dotnet:Backlog.Desktop.UI.UnitTests.ProjectNoteArchiveTests.A_refused_move_leaves_the_plan_as_it_was, unit:dotnet:Backlog.Modules.Work.Plans.UnitTests.FinishedProjectNoteTests.Every_ref_naming_the_moved_note_follows_it_with_its_heading_kept, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainRoadmapProjectNotesTests.The_move_answers_the_new_path_and_keeps_the_bytes]
```

The system SHALL, on the press, move the note's file byte for byte into the Brain's archive area through the link writer, and SHALL point every Knowledge Ref of the plan that named the note at the new path, keeping the heading it named. A refused move SHALL leave the plan unchanged.

#### Scenario: Pressing the offer

- **Given** the offer for "House move", whose Knowledge Ref is `#brain:projects/house.md#budget`
- **When** the person presses **Move the project note to the archive**
- **Then** the note is at `archive/house.md` with the same bytes, and the plan's Knowledge Ref reads `#brain:archive/house.md#budget`

### Requirement: Dismissing the offer changes nothing

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.ProjectNoteArchiveTests.Dismissing_the_offer_changes_nothing_and_it_is_not_offered_again, unit:dotnet:Backlog.UI.Components.UnitTests.ToastTrayTests.A_toast_with_no_action_draws_no_button]
```

The system SHALL write nothing when the offer is dismissed or times out, and SHALL not offer the same plan again on that device, after a restart or after the plan is reopened and finished again.

#### Scenario: Dismissing the offer

- **Given** the offer for "House move"
- **When** the person dismisses it, restarts the app, then reopens a task of the plan and ticks it off again
- **Then** the note is still at `projects/house.md`, the plan's refs are unchanged, and no offer appears

### Requirement: The weekly review lists finished plans' project notes

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.Mcp.BrainReviewToolTests.The_review_lists_the_project_notes_of_finished_plans_to_archive, unit:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.Mcp.BrainReviewToolTests.A_host_with_no_roadmap_lists_nothing_to_archive, unit:dotnet:Backlog.Desktop.UI.UnitTests.ProjectNoteArchiveTests.A_finished_plan_lists_its_project_notes_once_each_and_nothing_else]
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
```

The system SHALL draw a part whose counted tasks are all done in a done style that tells it apart from an unfinished part by more than its lock and its full fill.

A part counts its own tasks and the shared tasks
[it carries](#requirement-a-shared-task-counts-where-own-work-is-still-open), so a
band whose own tasks are all done can draw finished while shared tasks filed under
it are still open. A part that counts no task is drawn as done only when the whole
plan is finished.

#### Scenario: A finished part beside an open one

- **Given** a plan whose own task in `finance` was done on Tuesday 6 October and whose own task in `fincent` is open, with shared tasks filed under both still open
- **When** the roadmap draws the plan on Monday 12 October
- **Then** `finance`'s bar is drawn in the done style, `fincent`'s is not, and both are locked

#### Scenario: A finished plan looking back

- **Given** a plan whose tasks were all done by Friday 9 October
- **When** the person scrolls the roadmap back to that week
- **Then** each of its bars is drawn in the done style

#### Scenario: A repository holding none of the plan's tasks

- **Given** a plan filed under `app` and `docs` whose one task is filed under `app` alone and is open
- **When** the roadmap draws the plan on Monday 12 October
- **Then** neither `app`'s bar nor `docs`'s is drawn in the done style

## Placing a plan in time

```meta
type: requirements
related: [.devbook/domain/work/features.plan.md#placing-a-plan-in-time]
```

### Requirement: Each repository draws its own part at its own pace

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Work.UI.UnitTests.RoadmapBandPartsTests, integration:dotnet:Backlog.Modules.Work.UI.UnitTests.ImportPlanAcrossRoadmapTests.A_plan_waiting_on_a_plan_imported_with_it_starts_the_worked_day_after_it_ends, unit:dotnet:Backlog.Modules.Work.Plans.UnitTests.RoadmapItemPartsTests, unit:dotnet:Backlog.Modules.Work.UI.UnitTests.RoadmapPlanViewTests.OneRepositorysSliceOfALargePlan_SpansOnlyThatRepositorysWork]
```

The system SHALL lay out a plan sized by its effort as one part per repository, each counting its own tasks and the shared tasks it carries at its repository's pace from the day after what it waits on ends, and SHALL end the plan's window on the latest part end.

An [own task](domain.md#own-task) is filed under one repository, and a
[shared task](domain.md#shared-task) under several. Which bands carry a shared
task is
[the next requirement](#requirement-a-shared-task-counts-where-own-work-is-still-open).

The scenarios start on Monday 12 October. Each plan waits on nothing unless the
scenario says so, and its window is still sized by its effort.

#### Scenario: A part waits on another repository's part

- **Given** a plan with a 4-point task in `app` and a 4-point task in `site` that waits on it, both repositories at 4 points a week
- **When** the roadmap lays the plan out
- **Then** `app`'s band draws it from Monday 12 to Friday 16 October and `site`'s band from Monday 19 to Friday 23 October

#### Scenario: The plan ends on its latest part end

- **Given** the plan of the previous scenario, and a second plan of 4 points in `app` that depends on it
- **When** the roadmap lays both plans out
- **Then** the first plan's window is Monday 12 to Friday 23 October, and the second plan starts on Monday 26 October

#### Scenario: One repository's part of a large plan

- **Given** a plan of 52 points filed under seven repositories, of which 16 open points are filed in `fincent` and wait on no other repository's tasks, `fincent` placed at 40 points a week
- **When** the roadmap lays the plan out
- **Then** `fincent`'s band draws the plan from Monday 12 to Tuesday 13 October, and not over the whole plan's window

#### Scenario: Dragging a part moves the whole plan

- **Given** the plan of the first scenario, drawn from Monday 12 to Friday 16 October in `app` and from Monday 19 to Friday 23 October in `site`
- **When** the person drags the `site` part to a new date
- **Then** the plan is moved by hand, and both bands draw it over its one moved window

### Requirement: A shared task counts where own work is still open

```meta
type: requirement
```

The system SHALL count a shared task in full in each of its bands still holding open own tasks, else in those whose own work ended last, or in all when none had own tasks.

A band whose own tasks are all done therefore draws its part as finished, where
its work ran. That holds as long as each open shared task filed under it has another band
whose own work is still open. The scenarios start on Monday 12 October, and each
plan waits on nothing.

#### Scenario: A task filed under two repositories counts in both

- **Given** a plan whose one task of 8 points is filed under `app` and `site`, `app` placed at 8 points a week and `site` at 4
- **When** the roadmap lays the plan out
- **Then** `app`'s band draws it from Monday 12 to Friday 16 October and `site`'s band from Monday 12 to Friday 23 October

#### Scenario: A band whose own task is done draws finished while shared tasks stay open

- **Given** a plan whose own task in `finance`, of 5 points, was started on Monday 5 October and done on Tuesday 6 October, whose own task in `fincent`, of 6 points, is open, and whose three shared tasks of 2 points each, filed under `finance` and `fincent`, are open, `fincent` placed at 6 points a week
- **When** the roadmap lays the plan out
- **Then** `finance`'s band draws its part as finished from Monday 5 to Tuesday 6 October, `fincent`'s band draws 12 points from Monday 12 to Friday 23 October, and the plan's window ends on Friday 23 October

#### Scenario: Shared tasks left alone count where own work ended last

- **Given** the plan of the previous scenario, except that `fincent`'s own task was started on Wednesday 7 October and done on Thursday 8 October
- **When** the roadmap lays the plan out
- **Then** `finance`'s band draws its part as finished from Monday 5 to Tuesday 6 October, and `fincent`'s band draws its part from Wednesday 7 to Friday 16 October, carrying the 6 shared points

### Requirement: An effort window counts the overrides

```meta
type: requirement
```

The system SHALL count an effort-sized window forward over each date's working hours, giving a blocked date none and an unblocked date its weekday's hours, and re-place it as soon as a date is toggled.

#### Scenario: A blocked day in the window

- **Given** a plan of 7 points at 7 points a week starts on Monday 5 October
- **When** the person blocks Wednesday 7 October
- **Then** the plan ends on Monday 12 October instead of Friday 9 October

#### Scenario: An unblocked day in the window

- **Given** the same plan, Wednesday 7 October blocked, and Saturday stores 09:00 to 17:30
- **When** the person unblocks Saturday 10 October
- **Then** the plan ends on Saturday 10 October

### Requirement: A measured pace counts the hours in its stretch

```meta
type: requirement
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
tests: [integration:dotnet:Backlog.Modules.Work.UI.UnitTests.RoadmapBandKeepUpTests.Opening_the_roadmap_stores_the_window_the_work_makes_from_today_and_draws_it, integration:dotnet:Backlog.Modules.Work.UI.UnitTests.RoadmapBandKeepUpTests.A_task_marked_done_stores_the_shorter_window, unit:dotnet:Backlog.Modules.Work.Plans.UnitTests.KeepUpWithWorkTests.AnEffortPlacedItemLeftBehind_IsStoredFromToday_StillPlacedByEffort, unit:dotnet:Backlog.Modules.Work.Plans.UnitTests.KeepUpWithWorkTests.ATaskMarkedDone_PullsTheEndIn_ToWhatIsLeft, unit:dotnet:Backlog.Modules.Work.Plans.UnitTests.KeepUpWithWorkTests.AnItemPlacedByItsDueDate_IsNeverWritten, unit:dotnet:Backlog.Modules.Work.Plans.UnitTests.KeepUpWithWorkTests.AnItemPlacedByHand_IsNeverWritten, unit:dotnet:Backlog.Modules.Work.Plans.UnitTests.EffortWindowTests.ADueDateOrAHandPlacedWindow_IsReadAsStored]
```

The system SHALL lay out again, every time the roadmap is read, each plan whose window is still sized by its effort and whose work is unfinished, from today over the effort not yet done.

The scenarios use a pace of 7 points a week, and nothing in the plans has begun.

#### Scenario: A plan left behind starts today

- **Given** a plan of 7 points sized by its effort, stored from Monday 5 to Friday 9 October
- **When** the roadmap opens on Monday 12 October
- **Then** the plan runs from Monday 12 to Friday 16 October and is still sized by its effort

#### Scenario: A finished task pulls the end in

- **Given** a plan of two 7-point tasks sized by its effort, running from Monday 12 to Friday 23 October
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

### Requirement: A plan is never shorter than its start day

```meta
type: requirement
tests: unit:dotnet:Backlog.Modules.Work.Plans.UnitTests.EffortWindowTests.AWindowIsNeverShorterThanItsStartDay
```

The system SHALL give a plan sized by its effort, and each of its parts, a window of at least the day it starts, however little effort it gathered.

#### Scenario: One point at a fast pace

- **Given** a plan whose one task registered 1 point, placed at 1000 points a week
- **When** the roadmap lays the plan out from Monday 12 October
- **Then** the plan runs on Monday 12 October alone

### Requirement: A due date ends the plan whatever its effort

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.Work.Plans.UnitTests.ImportedPlanPlacementTests.ADueDateEndsTheWindow_WhateverTheEffort, unit:dotnet:Backlog.Modules.Work.Plans.UnitTests.ImportPlanItemsTests.ADueDateEndsTheWindow]
```

The system SHALL end a plan that states a due date on that date, without consulting the pace or the effort its tasks registered.

#### Scenario: A large plan with a near due date

- **Given** a plan due on Friday 23 October whose tasks registered 40 points, and a pace of 7 points a week
- **When** the plan is imported on Monday 12 October
- **Then** the plan runs from Monday 12 to Friday 23 October

### Requirement: A pace that cannot be read is seven points a week

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.Work.Adapters.UnitTests.FileSystem.PlanningVelocitySettingsStoreTests.An_untouched_store_reads_seven_points_a_week_and_writes_no_file, unit:dotnet:Backlog.Modules.Work.Adapters.UnitTests.FileSystem.PlanningVelocitySettingsStoreTests.A_hand_edited_file_the_roadmap_could_not_divide_by_reads_as_the_default]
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
tests: [integration:dotnet:Backlog.Modules.Work.UI.UnitTests.RoadmapBandPaceTests.A_pace_the_roadmap_could_not_divide_by_says_so_and_changes_nothing, unit:dotnet:Backlog.Modules.Work.Adapters.UnitTests.FileSystem.PlanningVelocitySettingsStoreTests.A_pace_of_zero_or_less_is_refused_and_changes_nothing, unit:dotnet:Backlog.Modules.Work.Adapters.UnitTests.FileSystem.PlanningVelocitySettingsStoreTests.A_pace_too_fine_to_write_down_is_refused_rather_than_rounded_away, unit:dotnet:Backlog.Modules.Work.Adapters.UnitTests.FileSystem.PlanningVelocitySettingsStoreTests.A_pace_that_is_not_a_number_is_refused_and_changes_nothing]
```

The system SHALL refuse a typed pace of zero or less, finer than 0.0001, or with a comma as the decimal mark, say why beside the field, and leave the pace as it was.

The scenarios start from a pace of 4 points a week.

#### Scenario: Zero

- **When** the person types 0 as the pace
- **Then** the roadmap says the pace must be above zero, and the pace stays 4

#### Scenario: Finer than four decimal places

- **When** the person types 0.00001 as the pace
- **Then** the roadmap refuses it rather than rounding it, and the pace stays 4

#### Scenario: A decimal comma

- **When** the person types 2,5 as the pace
- **Then** the roadmap refuses it as not a number, and the pace stays 4

## Reading and rescheduling on a timeline

```meta
type: requirements
related: [.devbook/domain/work/features.plan.md#reading-and-rescheduling-on-a-timeline]
```

### Requirement: A drop that moves nothing proposes nothing

```meta
type: requirement
tests: [unit:dotnet:Backlog.UI.Components.UnitTests.RoadmapTimelineTests.A_gesture_that_travelled_no_whole_week_reports_nothing, unit:dotnet:Backlog.UI.Components.UnitTests.RoadmapTimelineTests.An_edge_that_clamps_back_to_where_it_started_reports_nothing]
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
tests: [unit:dotnet:Backlog.Modules.Work.UI.UnitTests.RoadmapPlanViewTests.AnItemTasksCarry_OffersToOpenThemInTasks_NamedForTheItem, unit:dotnet:Backlog.Modules.Work.UI.UnitTests.RoadmapPlanViewTests.AnItemTasksCarry_OffersNothing_WhereTheHostCannotShowTasks, unit:dotnet:Backlog.Modules.Work.UI.UnitTests.RoadmapPlanViewTests.AnOpenTaskLessItem_OffersToComplete_NeverToOpenInTasks, unit:dotnet:Backlog.Modules.Work.UI.UnitTests.RoadmapPlanViewTests.ACompletedTaskLessItem_OffersNothingOnItsBar, unit:dotnet:Backlog.Modules.Work.UI.UnitTests.RoadmapPlanViewTests.AnItemInTwoBands_CarriesItsActionOnTheBarThatEndsLast_Only, unit:dotnet:Backlog.Modules.Work.UI.UnitTests.RoadmapPlanViewTests.EachItemSaysWhetherTasksCarryIt_AndWhetherItWasCompletedByHand, unit:dotnet:Backlog.Modules.Work.UI.UnitTests.RoadmapPlanViewTests.AnItemTasksCarry_IsNotCompletedByHand_WhateverDayWasSet, unit:dotnet:Backlog.Modules.Work.UI.UnitTests.RoadmapPlanViewTests.EveryPartOfAnItemAnswersForTheItem, unit:dotnet:Backlog.Modules.Work.UI.UnitTests.RoadmapPlanViewTests.WithoutTheGatheredWork_NoItemSaysWhatItOffers]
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
tests: unit:dotnet:Backlog.Modules.Work.UI.UnitTests.RoadmapPlanViewTests.OnceTasksCarryAnItemCompletedByHand_TheTasksWin_AndItsPassedWindowIsOverdue
```

The system SHALL draw a bar whose window ended before today while its work is open with an error-red outline, which leaves the bar's leading edge in its band colour, and a "!" chip in the fault tone, and say "Overdue: ended" with the bar's end date in its detail.

#### Scenario: A plan left open past its window

- **Given** a plan placed by hand from Monday 5 to Friday 9 October with one open task
- **When** the roadmap draws it on Monday 12 October
- **Then** its bar has an error-red outline and a "!" chip in the fault tone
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
tests: [unit:dotnet:Backlog.Modules.Work.UI.UnitTests.RoadmapPlanViewTests.EachRepositorysPart_CarriesWhichPartItIs_UnderAKeyItsSiblingsShare, unit:dotnet:Backlog.Modules.Work.UI.UnitTests.RoadmapPlanViewTests.WorkInThreeRepositories_NamesBothOtherBandsAsAlsoIn, unit:dotnet:Backlog.Modules.Work.UI.UnitTests.RoadmapPlanViewTests.WorkNamingOneRepositoryKeepsItsBareId, unit:dotnet:Backlog.Modules.Work.UI.UnitTests.RoadmapPlanViewHandOverTests.EachHandOverPhase_SaysWhichPartItIs_AndWhereTheOthersAre, unit:dotnet:Backlog.Modules.Work.UI.UnitTests.RoadmapPlanViewArchivedTests.The_active_part_of_an_item_says_its_other_part_is_in_an_archived_repository, unit:dotnet:Backlog.Modules.Work.UI.UnitTests.RoadmapPlanViewArchivedTests.With_show_archived_on_the_archived_part_is_named_as_also_in, unit:dotnet:Backlog.UI.Components.UnitTests.RoadmapTimelineTests.A_bar_that_is_one_of_several_parts_carries_a_chip_saying_which_and_a_whole_bar_none, unit:dotnet:Backlog.UI.Components.UnitTests.RoadmapTimelineTests.A_part_count_of_one_draws_no_chip_even_with_a_key]
```

The system SHALL draw each of an item's several parts with an `N/M` chip, numbered in band order or in phase order when the work hands over, and say "Part N of M" in its detail with the other bands its drawn parts sit in, and draw a whole bar with neither.

#### Scenario: An item in three repositories

- **Given** a plan filed in the repositories backlog, fincent and site, banded in that order
- **When** the roadmap draws it
- **Then** its bar in the fincent band carries the chip 2/3
- **And** its detail says "Part 2 of 3 · also in backlog, site"

#### Scenario: Work that hands over and back

- **Given** a plan whose work runs in backlog, then fincent, then backlog again
- **When** the roadmap draws it
- **Then** its bars carry the chips 1/3, 2/3 and 3/3 in phase order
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
tests: [unit:dotnet:Backlog.UI.Components.UnitTests.RoadmapTimelineTests.Pointing_at_one_part_marks_its_siblings_and_nothing_else, unit:dotnet:Backlog.UI.Components.UnitTests.RoadmapTimelineTests.Focusing_one_part_marks_its_siblings_the_way_a_pointer_does, unit:dotnet:Backlog.UI.Components.UnitTests.RoadmapTimelineTests.Pointing_at_a_whole_bar_marks_no_siblings, unit:dotnet:Backlog.UI.Components.UnitTests.RoadmapTimelineTraceTests.A_part_at_an_arrows_far_end_reads_as_both_related_and_a_sibling, unit:dotnet:Backlog.UI.Components.UnitTests.RoadmapTimelineTraceTests.A_sibling_off_the_chain_is_marked_and_not_dimmed]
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
tests: [unit:dotnet:Backlog.UI.Components.UnitTests.RoadmapTimelineTraceTests.Pointing_at_one_link_of_a_chain_traces_the_whole_chain_and_dims_the_rest, unit:dotnet:Backlog.UI.Components.UnitTests.RoadmapTimelineTraceTests.Pointing_at_something_with_no_arrows_dims_nothing, unit:dotnet:Backlog.UI.Components.UnitTests.RoadmapGeometryTraceTests.A_chain_holds_the_links_on_paths_through_the_traced_thing_and_no_others, unit:dotnet:Backlog.UI.Components.UnitTests.RoadmapGeometryTraceTests.Something_with_no_links_is_a_chain_of_itself_alone]
```

While a bar or milestone with arrows is hovered or focused, the system SHALL ring everything else on its chain upstream and downstream, however many links away, and dim whatever is neither on the chain nor a sibling part.

#### Scenario: The middle of a chain

- **Given** plan A, plan B waiting on A, and plan C waiting on B, with plan D unlinked
- **When** the person points at plan B
- **Then** plans A and C are ringed and the two arrows between the three are drawn as traced
- **And** plan D is dimmed

#### Scenario: The start of a chain

- **Given** plan A, plan B waiting on A, and plan C waiting on B
- **When** the person moves keyboard focus to plan A
- **Then** plans B and C are ringed

#### Scenario: Something with no arrows

- **Given** plan D with no arrows beside a chain of plans A, B and C
- **When** the person points at plan D
- **Then** nothing on the chart is dimmed

### Requirement: The arrow-count badge pins the trace

```meta
type: requirement
tests: [unit:dotnet:Backlog.UI.Components.UnitTests.RoadmapTimelineTraceTests.The_badge_pins_the_trace_without_opening_the_bar_and_a_second_press_lets_it_go, unit:dotnet:Backlog.UI.Components.UnitTests.RoadmapTimelineTraceTests.A_badge_carries_no_grip_so_a_press_on_it_never_starts_a_drag, unit:dotnet:Backlog.UI.Components.UnitTests.RoadmapTimelineTraceTests.Pinning_another_bar_moves_the_pin_and_the_pin_wins_over_a_hover, unit:dotnet:Backlog.UI.Components.UnitTests.RoadmapTimelineTraceTests.A_click_on_a_bar_still_opens_it_while_a_trace_is_pinned, unit:dotnet:Backlog.UI.Components.UnitTests.RoadmapTimelineTraceTests.The_first_thing_in_a_chain_has_a_badge_too_and_a_bar_with_no_arrows_has_none, unit:dotnet:Backlog.UI.Components.UnitTests.RoadmapTimelineTraceTests.A_bar_too_short_to_hold_its_badge_leaves_it_off_and_T_still_pins_it, unit:dotnet:Backlog.UI.Components.UnitTests.RoadmapTimelineTraceTests.A_wide_enough_bar_holds_its_badge_and_reserves_room_for_it]
```

The system SHALL show on every bar with arrows that is wide enough to hold it a badge counting the bar's arrows in and out, which pins the bar's trace on a press and releases it on the next, without opening the bar or starting a drag.

#### Scenario: Pinning and releasing

- **Given** plan B waiting on plan A, with plan C waiting on B
- **When** the person presses the badge on plan B
- **Then** the badge reads 2 and the chain A, B, C stays traced with the pointer moved away
- **And** plan B's editor does not open
- **When** the person presses the badge again
- **Then** nothing is ringed or dimmed

#### Scenario: Pressing the badge never drags

- **Given** plan B with arrows, placed from Monday 5 to Friday 16 October
- **When** the person presses its badge and moves the pointer a week along the lane
- **Then** plan B stays from Monday 5 to Friday 16 October

#### Scenario: Moving the pin

- **Given** the trace of plan B is pinned, and plan E is on a chain of its own
- **When** the person points at plan E
- **Then** plan B's chain stays traced
- **When** the person presses the badge on plan E
- **Then** plan E's chain is traced and plan B's is dimmed

#### Scenario: A click while pinned

- **Given** the trace of plan B is pinned
- **When** the person clicks plan C's bar
- **Then** plan C's editor opens

#### Scenario: Who carries a badge

- **Given** plan A with no dependency of its own, plan B waiting on A, and plan D with no arrows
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
tests: [unit:dotnet:Backlog.UI.Components.UnitTests.RoadmapTimelineTraceTests.T_on_a_focused_bar_pins_its_trace_and_T_again_clears_it, unit:dotnet:Backlog.UI.Components.UnitTests.RoadmapTimelineTraceTests.T_on_a_focused_milestone_pins_its_trace]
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
tests: [unit:dotnet:Backlog.UI.Components.UnitTests.RoadmapTimelineTraceTests.Escape_with_a_pin_and_nothing_grabbed_clears_the_pin, unit:dotnet:Backlog.UI.Components.UnitTests.RoadmapTimelineTraceTests.Escape_while_a_bar_is_grabbed_cancels_the_grab_and_keeps_the_pin]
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
tests: unit:dotnet:Backlog.UI.Components.UnitTests.RoadmapTimelineTraceTests.A_pin_on_a_bar_that_leaves_the_chart_is_let_go_and_hovering_traces_again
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
tests: [unit:dotnet:Backlog.UI.Components.UnitTests.RoadmapGeometryTraceTests.An_arrow_alone_in_its_corridor_keeps_exactly_the_plain_path, unit:dotnet:Backlog.UI.Components.UnitTests.RoadmapGeometryTraceTests.Elbows_turning_in_one_column_are_drawn_in_columns_of_their_own, unit:dotnet:Backlog.UI.Components.UnitTests.RoadmapGeometryTraceTests.Detours_returning_along_one_channel_are_drawn_along_channels_of_their_own, unit:dotnet:Backlog.UI.Components.UnitTests.RoadmapGeometryTraceTests.Runs_that_share_a_column_without_overlapping_keep_their_plain_paths, unit:dotnet:Backlog.UI.Components.UnitTests.RoadmapGeometryTraceTests.Returns_that_share_a_channel_without_overlapping_keep_their_plain_paths, unit:dotnet:Backlog.UI.Components.UnitTests.RoadmapGeometryTraceTests.Elbows_with_little_room_take_every_free_column_before_any_two_share_one]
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
tests: unit:dotnet:Backlog.UI.Components.UnitTests.RoadmapGeometryTraceTests.Detours_under_their_own_row_step_down_only_and_never_through_a_bar
```

The system SHALL draw the return of each arrow that doubles back within one row in the gap under that row's bar, each overlapping return lower than the one before while there is room above the next row's bar, and never up through the bar it left.

#### Scenario: Several detours in one row

- **Given** five plans in one row, each waiting on work in that row that ends after it starts, their returns overlapping
- **When** the roadmap draws the arrows
- **Then** each return runs along a channel of its own under the row's bar, each lower than the one before
- **And** none crosses a bar

### Requirement: The roadmap draws a Goals band below its dates

```meta
type: requirement
related: [.devbook/domain/work/features.plan.md#the-goals-band, .devbook/arc42/adr/0075-goals-merge-into-work-and-the-roadmap-draws-them.md#4-the-roadmap-draws-a-goals-band]
tests: [unit:dotnet:Backlog.Modules.Work.UI.UnitTests.RoadmapBandGoalsTests.The_band_sits_below_the_dates_band_with_one_row_per_goal_in_goal_order, unit:dotnet:Backlog.Modules.Work.UI.UnitTests.RoadmapBandGoalsTests.A_span_runs_from_the_earliest_plan_start_to_the_due_day_and_says_title_and_done_of_total, unit:dotnet:Backlog.Modules.Work.UI.UnitTests.RoadmapBandGoalsTests.A_goal_holding_no_plan_starts_on_its_first_attachment_day_and_at_risk_is_drawn_in_the_warning_colour, unit:dotnet:Backlog.Modules.Work.UI.UnitTests.RoadmapBandGoalsTests.Nothing_is_placed_on_a_goals_row, unit:dotnet:Backlog.Modules.Work.UI.UnitTests.RoadmapBandGoalsTests.A_stand_up_read_that_lands_after_the_plan_is_drawn_draws_the_band, unit:dotnet:Backlog.Modules.Work.UI.UnitTests.RoadmapGoalsBandTests.With_no_milestones_the_band_comes_first]
```

The system SHALL draw below the Dates band, in goal order, one locked span per goal from its plans' earliest start, or its first attachment's day, to its due day, titled with `done/total`, a goal At risk carrying a warning chip that reads "At risk" in words, never the ⚠ an impediment puts on a plan.

#### Scenario: A goal holding two plans

- **Given** a goal due 18 December holding +payments-export from 23 November and +bank-files from 1 December, 7 of its 12 items done
- **When** the roadmap draws it
- **Then** its span runs from 23 November to 18 December and reads "Customers get paid faster 7/12"
- **And** it cannot be dragged

#### Scenario: A goal At risk

- **Given** a goal At risk, due 11 December
- **When** the roadmap draws it
- **Then** its span carries a warning chip that reads "At risk"
- **And** the chip is not the ⚠ a held-back plan carries

#### Scenario: A goal holding no plan

- **Given** a goal holding two tasks, the first attached on 26 November
- **When** the roadmap draws it
- **Then** its span starts on 26 November

### Requirement: A goal's landing date is a marker on its row, and no goal draws no band

```meta
type: requirement
related: [.devbook/domain/work/features.plan.md#the-goals-band, .devbook/domain/work/domain.goal.md#goal-forecast]
tests: [unit:dotnet:Backlog.Modules.Work.UI.UnitTests.RoadmapBandGoalsTests.The_landing_marker_follows_the_due_day_when_late_and_is_absent_without_a_landing_date, unit:dotnet:Backlog.Modules.Work.UI.UnitTests.RoadmapBandGoalsTests.No_goal_draws_no_band_and_marks_no_bar, unit:dotnet:Backlog.Modules.Work.UI.UnitTests.RoadmapBandGoalsTests.A_goal_set_while_the_roadmap_is_open_draws_the_band, unit:dotnet:Backlog.Modules.Work.UI.UnitTests.RoadmapGoalsBandTests.A_chart_with_nothing_on_it_gets_no_band]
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
tests: [unit:dotnet:Backlog.Modules.Work.UI.UnitTests.RoadmapBandGoalsTests.Each_plan_the_goal_holds_by_tag_carries_its_mark_and_selecting_the_span_picks_them_out, unit:dotnet:Backlog.Modules.Work.UI.UnitTests.RoadmapBandGoalsTests.A_plan_whose_entry_another_goal_holds_as_a_task_keeps_its_own_goals_mark, unit:dotnet:Backlog.Modules.Work.UI.UnitTests.RoadmapGoalsBandTests.Selecting_a_span_picks_out_the_bars_of_the_plans_it_holds]
```

The system SHALL draw on each bar of a plan a goal holds by its tag the goal's mark, `◆n` by its place in the band, whatever task of the plan another goal holds, and pick those bars out while the goal's span is selected, opening no editor.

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
tests: [unit:dotnet:Backlog.Modules.Work.UI.UnitTests.RoadmapBandGoalsTests.A_plan_an_open_impediment_holds_back_by_its_tag_carries_a_warning_titled_with_it, unit:dotnet:Backlog.Modules.Work.UI.UnitTests.RoadmapGoalsBandTests.A_plan_an_open_impediment_holds_back_through_one_of_its_entries_carries_its_warning, unit:dotnet:Backlog.Modules.Work.UI.UnitTests.RoadmapGoalsBandTests.Without_the_rollup_an_entry_impediment_marks_nothing]
```

The system SHALL draw a ⚠ warning chip, titled with the first-raised open impediment holding the plan back by its tag or through one of its entries, on that plan's bars, and say "Held back:" with the impediment's title in its detail.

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
