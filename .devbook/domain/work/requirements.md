# Requirements

```meta
type: requirements
related: [.devbook/domain/work/features.md]
```

> What each feature guarantees: one SHALL sentence per requirement, with its scenarios.

The scenarios that place a plan in time use the default working week: Monday to
Friday 09:00 to 17:30, 8.5 hours a day and 42.5 a week. Friday 9 October 2026 is in
week 41.

## My Day

```meta
type: requirements
related: [.devbook/domain/work/features.md#my-day, .devbook/domain/work/context.md#clear-my-day-overnight, .devbook/arc42/adr/0032-my-day-preferences-ride-the-task-feed.md, .devbook/arc42/adr/0072-the-tasks-pane-groups-by-plan-and-a-plan-is-queued-as-a-whole.md]
```

> A carried task is defined under [My Day](domain.md#my-day).

### Requirement: Today is one open list

```meta
type: requirement
tests: [integration:dotnet:Backlog.Mobile.UI.UnitTests.TodayScreenTests.My_Day_is_one_open_list_timed_by_start_then_untimed_with_done_below, integration:dotnet:Backlog.Mobile.UI.UnitTests.TodayScreenTests.The_screen_names_the_day_and_with_nothing_picked_still_offers_the_add_field]
```

The phone's Today SHALL show today's open My Day tasks as one list with no headings, the timed ones first by their start, each with its block, then the untimed ones in My Day order, with the tasks ticked off today under Done today below it.

#### Scenario: Two timed tasks and untimed ones

- **Given** the desktop gave two tasks in today's My Day the blocks 12:15–12:45 and 10:00–12:00, other tasks in today's My Day have no agenda time, and it is 10:30
- **When** the phone opens Today after its next pull
- **Then** the open list shows the 10:00–12:00 task, then the 12:15–12:45 task, then the untimed tasks in My Day order
- **And** no card, Now, Agenda or Anytime heading shows

### Requirement: Quick add reads a time in the words

```meta
type: requirement
tests: [integration:dotnet:Backlog.Mobile.UI.UnitTests.TodayScreenTests.Enter_adds_the_words_as_a_task_for_today_at_the_time_they_name_and_clears_the_field, integration:dotnet:Backlog.Mobile.UI.UnitTests.TodayScreenTests.Words_with_no_time_add_an_untimed_task_and_blank_words_or_other_keys_add_nothing, unit:dotnet:Backlog.Mobile.UI.UnitTests.QuickAddTextTests.Each_accepted_time_form_gives_its_start, unit:dotnet:Backlog.Mobile.UI.UnitTests.QuickAddTextTests.A_day_word_stays_in_the_title_and_the_time_is_for_today, unit:dotnet:Backlog.Mobile.UI.UnitTests.QuickAddTextTests.A_time_with_nothing_else_is_kept_as_the_title_with_no_start, unit:dotnet:Backlog.Mobile.UI.UnitTests.TaskViewProjectionTests.A_task_added_with_a_time_is_queued_with_todays_agenda_block]
```

Today's quick add SHALL add the words as a task in today's My Day and, when they name a clock time, take the time out of the title and give the task that start today as its agenda time, 30 minutes long.

#### Scenario: A task with a time

- **Given** Today open on the phone
- **When** the reader types "Call Kim at 3pm" and presses Enter
- **Then** today's My Day holds "Call Kim" with the block 15:00–15:30, the field is empty, and the desktop shows the block after it syncs

#### Scenario: A day word and no time

- **Given** Today open on the phone
- **When** the reader types "Send the deck Friday" and presses Enter
- **Then** today's My Day holds the untimed task "Send the deck Friday"

### Requirement: A tick on the phone is the desktop's tick

```meta
type: requirement
```

The system SHALL write a phone tick or untick on a task in today's My Day the way the desktop's checkbox writes it, so an untick clears the tick and leaves its status alone.

#### Scenario: Ticking a task off

- **Given** an untimed task in Today's open list on the phone
- **When** the reader ticks it off on the phone and the desktop syncs
- **Then** the phone shows it under Done today and the desktop shows it ticked off under Completed

#### Scenario: Unticking a task

- **Given** a task the reader ticked off on the phone today, shown under Done today
- **When** the reader unticks it on the phone and the desktop syncs
- **Then** the phone shows it in Today's open list again and the desktop shows it open and unticked, with the status the tick left it in

### Requirement: A repeating task ticked on the phone gets one next occurrence

```meta
type: requirement
```

The desktop SHALL give a repeating task ticked off on the phone exactly one next occurrence, as its own tick does, however often the tick is pulled and however many desktops pull it.

#### Scenario: Ticking a repeating task off

- **Given** a task in today's My Day that repeats weekly and falls due today
- **When** the reader ticks it off on the phone and the desktop syncs
- **Then** the desktop shows it ticked off and holds one new occurrence falling due a week later, which reaches the phone on the desktop's next sync

#### Scenario: Pulling the tick again

- **Given** the desktop has given the phone-ticked repeating task its next occurrence
- **When** the desktop pulls the same documents again, or a second desktop pulls the tick
- **Then** each desktop still holds one next occurrence, and both hold the same one

#### Scenario: Unticking after the next occurrence exists

- **Given** the desktop has given the phone-ticked repeating task its next occurrence
- **When** the reader unticks the task on the phone and the desktop syncs
- **Then** the desktop shows the task unticked and keeps the next occurrence

### Requirement: A step ticked on the phone ticks the task's sub-item

```meta
type: requirement
```

The system SHALL write a step the phone ticks off, from the task's own page or from Focus, as the status of that step's Sub-Item on the task.

#### Scenario: From the task's page

- **Given** the phone shows the page of a task in today's My Day with three steps, reading "0 of 3"
- **When** the reader ticks off the first step
- **Then** the page reads "1 of 3" and the first step is ticked off

#### Scenario: From Focus

- **Given** Focus is open on that task, reading "Step 2 of 3 · now"
- **When** the reader presses Step done — next
- **Then** Focus reads "Step 3 of 3 · now"

#### Scenario: On the desktop

- **Given** the reader ticked off two of the task's three steps on the phone
- **When** the desktop syncs
- **Then** the desktop shows the task's steps as 2 of 3

### Requirement: Move to tomorrow takes the task out of today's My Day

```meta
type: requirement
```

The system SHALL take a task the phone moves to tomorrow out of today's My Day on the phone and on the desktop.

#### Scenario: Moving a task from its page

- **Given** the phone shows the page of an open task in today's My Day
- **When** the reader presses Move to tomorrow and the desktop syncs
- **Then** the phone is back on Today without the task, and the desktop leaves it out of today's My Day and offers Add to My Day on it again

### Requirement: Focus counts down to the end of the block

```meta
type: requirement
```

Focus SHALL count down every second to the end of the task's block, with the first step not yet ticked off shown as the current step.

#### Scenario: Opening Focus during the block

- **Given** a task in today's My Day with the block 10:00–12:00 and three steps, none ticked off, and it is 11:31:20
- **When** the reader opens Focus on it
- **Then** the ring reads 28:40 and moves on every second, and the current step reads "Step 1 of 3 · now"

### Requirement: Focus completes the task once its steps are done

```meta
type: requirement
```

Focus SHALL offer Complete task once every step of the task is ticked off, a press that ticks the task off and returns to Today.

#### Scenario: The last step

- **Given** Focus is open on a task with three steps, two of them ticked off
- **When** the reader presses Step done — next
- **Then** Focus reads "All 3 steps done" and offers Complete task

#### Scenario: Completing the task

- **Given** Focus offers Complete task on a task with all three steps ticked off
- **When** the reader presses Complete task and the desktop syncs
- **Then** the phone is on Today with the task under Done today, and the desktop shows it ticked off with its steps at 3 of 3

### Requirement: An unfinished task carries over when My Day is kept

```meta
type: requirement
```

With Clear My Day overnight off, the system SHALL keep an unfinished task picked for an earlier day in today's My Day on every paired device.

#### Scenario: Yesterday's open task on both heads

- **Given** Clear My Day overnight is off and an open task was picked for yesterday
- **When** the desktop opens the Tasks pane and the phone opens Today after its next pull
- **Then** the desktop counts the task in My Day and shows it under the My Day filter, and the phone shows it in Today's open list, untimed

#### Scenario: The same task with the switch on

- **Given** Clear My Day overnight is on and an open task was picked for yesterday
- **When** the desktop opens the Tasks pane and the phone opens Today after its next pull
- **Then** neither device shows the task in today's My Day

#### Scenario: Taking a carried task out

- **Given** Clear My Day overnight is off and a carried task is in today's My Day on the desktop
- **When** the reader chooses Remove from My Day on it
- **Then** the task leaves My Day, its `myday:` date is cleared, and no other task changes

#### Scenario: Finishing a carried task on the phone

- **Given** Clear My Day overnight is off and the phone shows the page of a carried task
- **When** the reader presses Mark done
- **Then** the phone is on Today with the task under Done today

### Requirement: A carried task ticked off today stays until the day ends

```meta
type: requirement
```

With Clear My Day overnight off, the system SHALL list a task picked for an earlier day under Done today when it was ticked off today, and leave it out when ticked off before today.

#### Scenario: Ticked off today

- **Given** Clear My Day overnight is off and a task picked for two days ago was ticked off this morning
- **When** the reader opens Today on the phone
- **Then** the task is under Done today

#### Scenario: Ticked off yesterday

- **Given** Clear My Day overnight is off and a task picked for two days ago was ticked off yesterday
- **When** the reader opens Today on the phone or the Tasks pane on the desktop
- **Then** the task is not in today's My Day

### Requirement: A task picked for a later day never shows today

```meta
type: requirement
```

The system SHALL leave a task picked for a later day out of today's My Day, whatever Clear My Day overnight says.

#### Scenario: Moved to tomorrow with the switch off

- **Given** Clear My Day overnight is off and the phone shows the page of an open task in today's My Day
- **When** the reader presses Move to tomorrow and the desktop syncs
- **Then** neither device shows the task in today's My Day until tomorrow

### Requirement: A carried task shows no agenda time

```meta
type: requirement
```

The system SHALL show no agenda time for a carried task, on the desktop or the phone.

#### Scenario: Yesterday's block

- **Given** Clear My Day overnight is off and an open task was picked for yesterday with the block 10:00–11:00
- **When** the phone opens Today and the desktop shows the task's row and detail pane
- **Then** the phone shows the task in Today's open list, untimed and without a block, and offers no Focus, and the desktop row shows no block and the detail pane shows no agenda control

### Requirement: A change to the switch reaches every paired device

```meta
type: requirement
```

The system SHALL bring a change to Clear My Day overnight made on one desktop to every paired device on that device's next pull.

#### Scenario: Turning it off on one desktop

- **Given** two paired desktops and a phone, all reading Clear My Day overnight as on
- **When** the reader turns it off on the first desktop and the other devices pull
- **Then** the second desktop reads it as off and all three devices list the same My Day

#### Scenario: Two flips between syncs

- **Given** the reader turns the switch off on the first desktop and later turns it on on the second, before either syncs
- **When** both desktops and the phone sync
- **Then** every device reads the switch as on, the later choice

### Requirement: A device that never set the switch reads it as on

```meta
type: requirement
```

A device that never set Clear My Day overnight SHALL read it as on and send nothing for it.

#### Scenario: A newly paired desktop

- **Given** a desktop has Clear My Day overnight off and a second desktop that never set it is paired
- **When** the second desktop syncs
- **Then** the second desktop sends no choice of its own and reads the switch as off afterwards

#### Scenario: A phone before any choice arrives

- **Given** no desktop has ever set Clear My Day overnight and an open task was picked for yesterday
- **When** the phone opens Today
- **Then** the task is not in today's My Day

### Requirement: A plan is in My Day by the task rule

```meta
type: requirement
related: [.devbook/domain/work/domain.plan.md#roadmap-item, .devbook/arc42/adr/0072-the-tasks-pane-groups-by-plan-and-a-plan-is-queued-as-a-whole.md]
tests: [unit:dotnet:Backlog.Modules.Work.UI.UnitTests.PlanMyDayTests.A_plan_stamped_today_is_in_My_Day_and_one_on_no_day_or_a_later_day_is_not, unit:dotnet:Backlog.Modules.Work.UI.UnitTests.PlanMyDayTests.With_Clear_My_Day_overnight_on_a_plan_picked_yesterday_has_left_My_Day, unit:dotnet:Backlog.Modules.Work.UI.UnitTests.PlanMyDayTests.With_Clear_My_Day_overnight_off_an_unfinished_plan_carries_over_and_a_finished_one_does_not, unit:dotnet:Backlog.Modules.Work.Adapters.UnitTests.Sqlite.SqliteRoadmapPlanReplicaTests.A_plans_my_day_date_travels_with_the_copy_and_a_copy_without_it_reads_as_on_none, unit:dotnet:Backlog.Mobile.UI.UnitTests.TodayPlanLineTests.A_plan_is_in_by_the_task_rule, unit:dotnet:Backlog.Mobile.UI.UnitTests.TaskViewProjectionMyDayTests.With_the_switch_off_a_plan_picked_yesterday_carries_over_until_it_is_finished]
```

The system SHALL read a plan as in today's My Day from its Roadmap Item's My Day date by the rule a task's date is read, under the same Clear My Day overnight setting.

#### Scenario: A plan picked today

- **Given** the person put the plan `+zero-trust-auth` on My Day today
- **When** the person opens My Day on the desktop
- **Then** the plan is listed among today's plans

#### Scenario: A plan picked yesterday with the switch on

- **Given** Clear My Day overnight is on and the plan `+finance-setup` was put on My Day yesterday with entries still open
- **When** the person opens My Day today
- **Then** the plan is not in today's My Day

#### Scenario: A plan picked yesterday with the switch off

- **Given** Clear My Day overnight is off and the plan `+finance-setup` was put on My Day yesterday with entries still open
- **When** the person opens My Day today
- **Then** the plan is in today's My Day as a carried plan

### Requirement: A plan tag with no Roadmap Item gets one on My Day

```meta
type: requirement
related: [.devbook/domain/work/domain.plan.md#roadmap-item]
tests: [unit:dotnet:Backlog.Modules.Work.Plans.UnitTests.PutPlanOnMyDayTests.A_plan_tag_no_item_carries_gets_its_item_on_that_day, unit:dotnet:Backlog.Modules.Work.UI.UnitTests.RoadmapCrossContextAdapterScopeTests.Putting_a_new_plan_tag_on_My_Day_creates_its_roadmap_item_and_reads_the_date_back]
```

The system SHALL create a Roadmap Item carrying the tag and today's My Day date when the person puts a plan tag that no Roadmap Item carries on My Day.

#### Scenario: A tag only entries carry

- **Given** entries carry the plan tag `+lets-bbq-setup` and no Roadmap Item carries it
- **When** the person puts `+lets-bbq-setup` on My Day
- **Then** the roadmap holds an item with the tag `lets-bbq-setup`, today's My Day date and a one-day window on today, unfiled, and the plan is in today's My Day

### Requirement: A plan on My Day shows only what is left for the person

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.Work.UI.UnitTests.PlanMyDayTests.My_Day_lists_Plans_today_above_the_tasks_with_only_the_entries_the_person_holds, unit:dotnet:Backlog.Modules.Work.UI.UnitTests.PlanMyDayTests.An_entry_awaiting_validation_on_an_open_pull_request_is_the_persons_and_one_in_a_session_is_not, unit:dotnet:Backlog.Modules.Work.UI.UnitTests.PlanMyDayTests.A_plan_today_words_its_run_state]
```

The desktop's My Day SHALL show a plan in it with its progress and run state and only those of its entries that are left for the person, held for the person, or awaiting validation.

#### Scenario: A running plan on My Day

- **Given** the plan `+zero-trust-auth` is on today's My Day and running, with 8 of 24 entries done, three in a plan session, one test entry left for the person and one entry held on an unreadable source
- **When** the person opens My Day on the desktop
- **Then** the plan shows "8 of 24" and "Running · unattended", and lists only the test entry and the held entry

### Requirement: The phone shows a plan on Today as one line

```meta
type: requirement
related: [.devbook/arc42/06-runtime-view.md#mobile-my-day-and-task-push]
tests: [unit:dotnet:Backlog.Mobile.UI.UnitTests.TodayScreenTests.A_plan_on_today_is_one_line_heading_the_open_list_without_its_entries, unit:dotnet:Backlog.Mobile.UI.UnitTests.TodayScreenTests.A_day_with_only_a_plan_shows_the_plan_and_not_the_empty_state, unit:dotnet:Backlog.Mobile.UI.UnitTests.TodayPlanLineTests.The_run_state_reads_off_the_open_entries, unit:dotnet:Backlog.Mobile.UI.UnitTests.TaskViewProjectionMyDayTests.The_roadmap_plan_is_kept_with_its_page_and_puts_its_plans_on_Today]
```

The phone's Today SHALL show each plan in today's My Day as one line heading the open list, with its name, its entries done of its total and its run state, without its entries.

#### Scenario: A plan and tasks on Today

- **Given** the plan `+zero-trust-auth` and three tasks are in today's My Day
- **When** the phone opens Today after its next pull
- **Then** Today shows the plan as one line and none of its entries, and the tasks below it

#### Scenario: Only a plan on Today

- **Given** the plan `+lets-bbq` is in today's My Day and no task is
- **When** the phone opens Today after its next pull
- **Then** Today shows the plan's line and not the empty state

### Requirement: My Day offers no suggestions

```meta
type: requirement
```

My Day SHALL list only the tasks and plans the person picked for it, and SHALL suggest none.

#### Scenario: Ready work not picked

- **Given** several ready entries and plans, none picked for today
- **When** the person opens My Day
- **Then** My Day lists none of them and shows no suggestion group

## Linked tasks

```meta
type: requirements
related: [.devbook/domain/work/features.md#linked-tasks, .devbook/domain/work/domain.md#connected-target, .devbook/domain/work/domain.md#source-state, .devbook/arc42/adr/0020-external-items-arrive-as-linked-tasks.md]
```

> ADR 0020 §4 and §9 say why the map and the repository are per target, and §5 says when a deleted task is restored.

### Requirement: A target's repository files its unfiled tasks

```meta
type: requirement
```

The sync SHALL file a target's new linked tasks, and its tasks filed under no repository, under the repository set on that target.

#### Scenario: A GitHub repository with another repository set

- **Given** the connected GitHub repository `JSdotNet/Backlog-issues` with the repository `JSdotNet/Backlog` set, and a new issue in it
- **When** the sync runs
- **Then** the issue's task is filed under `JSdotNet/Backlog`

#### Scenario: A spec-manager product with a repository

- **Given** a connected spec-manager product with the repository `JSdotNet/Backlog` set, and a new item in the product
- **When** the sync runs
- **Then** the item's task is filed under `JSdotNet/Backlog`

#### Scenario: A task brought in before the repository was set

- **Given** a linked task of a spec-manager product, filed under no repository, and the person then sets the repository `JSdotNet/Backlog` on the product
- **When** the sync runs
- **Then** the task is filed under `JSdotNet/Backlog`

### Requirement: A task already filed keeps its repository

```meta
type: requirement
```

The sync SHALL leave a linked task that is filed under a repository under that repository, whatever repository its target names.

#### Scenario: The person filed the task elsewhere

- **Given** a linked task the person filed under `JSdotNet/Website`, and its target has the repository `JSdotNet/Backlog` set
- **When** the sync runs
- **Then** the task is still filed under `JSdotNet/Website`

### Requirement: Without a repository the target decides

```meta
type: requirement
```

The sync SHALL file the linked tasks of a target with no repository set under the target itself when the target is a repository, and under no repository otherwise.

#### Scenario: A GitHub repository

- **Given** the connected GitHub repository `JSdotNet/Backlog` with no repository set, and a new issue in it
- **When** the sync runs
- **Then** the issue's task is filed under `JSdotNet/Backlog`

#### Scenario: A spec-manager product

- **Given** a connected spec-manager product with no repository set, and a new item in it
- **When** the sync runs
- **Then** the item's task is filed under no repository

### Requirement: A mapped status name gives its mapped status

```meta
type: requirement
```

The sync SHALL give a linked task the task status its target's status map holds for the item's source status name, compared without regard to case.

#### Scenario: A refined item on a product with no work status

- **Given** a spec-manager product whose status "Verfijnd" normalises to `Active`, and its status map gives "verfijnd" the status Ready
- **When** the sync brings in a new item in "Verfijnd"
- **Then** the item's task is Ready, not In progress

### Requirement: An unmapped status name takes the fixed map

```meta
type: requirement
```

The sync SHALL give a linked task whose source status name its target's status map does not hold the status the fixed map gives the item's normalised state.

#### Scenario: A status the person left on Default

- **Given** a spec-manager product whose status map holds "Verfijnd" only, and its status "In ontwikkeling" normalises to `Active`
- **When** the sync brings in a new item in "In ontwikkeling"
- **Then** the item's task is In progress

### Requirement: A dropped item is archived whatever the map holds

```meta
type: requirement
```

The sync SHALL archive the task of a dropped item, whatever its target's status map holds for the item's source status name.

#### Scenario: An archived item keeps its last status name

- **Given** a linked task whose target's status map gives "Verfijnd" the status Ready, and the item is archived at the source while still named "Verfijnd"
- **When** the sync runs
- **Then** the task is Archived

### Requirement: A move the map tells apart moves the task

```meta
type: requirement
```

The sync SHALL move a linked task when its item moves between two source statuses that its target's status map resolves to different task statuses, even when both normalise to the same state.

#### Scenario: From refined to in development

- **Given** a Ready linked task whose item is in "Verfijnd", its target's status map gives "Verfijnd" the status Ready and holds nothing for "In ontwikkeling", and both statuses normalise to `Active`
- **When** the item moves to "In ontwikkeling" and the sync runs
- **Then** the task is In progress

### Requirement: An edit to the status map moves no task

```meta
type: requirement
```

The sync SHALL leave the status of a linked task whose item has not moved at the source as it is after the person edits its target's status map.

#### Scenario: Mapping a status that tasks are already in

- **Given** an In progress linked task whose item is in "Verfijnd", and the person maps "Verfijnd" to Ready
- **When** the sync runs and the item has not moved
- **Then** the task is still In progress

### Requirement: A Done the map gives follows the source

```meta
type: requirement
```

The sync SHALL treat a Done that its target's status map gives as the source's Done, so the task is not flagged as finished locally and follows its item's next move at the source.

#### Scenario: A status mapped to Done, then reopened

- **Given** a linked task that is Done because its target's status map gives the item's status "Opgeleverd" the status Done
- **When** the item moves back to "In ontwikkeling" at the source and the sync runs
- **Then** the task is In progress and carries no done-locally flag

### Requirement: A task finished here stays Done

```meta
type: requirement
```

The sync SHALL leave a linked task the person finished here Done, flagging it done here and open at the source, while its target's status map gives its item's source status anything but Done.

#### Scenario: Finished here while the item is refined

- **Given** a linked task whose target's status map gives "Verfijnd" the status Ready, its item is in "Verfijnd", and the person marks the task Done
- **When** the sync runs
- **Then** the task is still Done and is flagged as done here and open at the source

### Requirement: A deleted linked task is never made again

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.Work.Tasks.UnitTests.LinkedTasks.SyncLinkedTasksTests.A_deleted_linked_task_is_never_made_again, unit:dotnet:Backlog.Modules.Work.Tasks.UnitTests.LinkedTasks.DeleteDisconnectedLinkedTasksTests.A_task_brought_back_and_then_deleted_on_its_own_stays_deleted]
```

A sync SHALL NOT create again a linked task the person deleted on its own.

#### Scenario: The person deletes a linked task

- **Given** a linked task for an open GitHub issue, which the person deleted
- **When** the target syncs again
- **Then** the backlog holds no task for that issue

#### Scenario: A restored task deleted on its own

- **Given** a linked task deleted with its source and restored by the sync of the target connected again
- **When** the person deletes that task and the target syncs again
- **Then** the backlog holds no task for that item

### Requirement: Reconnecting a target restores the tasks deleted with it

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.Work.Tasks.UnitTests.LinkedTasks.DeleteDisconnectedLinkedTasksTests.Connecting_the_source_again_brings_the_deleted_tasks_back, unit:dotnet:Backlog.Modules.Work.Tasks.UnitTests.LinkedTasks.SyncLinkedTasksTests.A_linked_task_deleted_with_its_source_is_restored_and_follows_the_source_again, unit:dotnet:Backlog.Modules.Work.Tasks.UnitTests.LinkedTasks.SyncLinkedTasksTests.A_linked_task_deleted_with_its_source_is_restored_past_the_first_sync_cutoff]
```

A sync of a connected target SHALL restore each task that Delete tasks deleted with that target and whose item it fetches, and SHALL update it from the item.

#### Scenario: The target is connected again

- **Given** a disconnected GitHub repository whose tasks the person deleted with Delete tasks, and whose issues are still open
- **When** the person connects the repository again and it syncs
- **Then** each of those tasks is live again, follows its issue, and is counted as restored

#### Scenario: The item is older than the first sync's cut-off

- **Given** a task deleted with its source whose item has not changed for longer than the first sync skips
- **When** the target is connected again and syncs for the first time
- **Then** the task is restored

### Requirement: Restore deleted tasks restores every deleted task of the target

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.Work.Tasks.UnitTests.LinkedTasks.RestoreDeletedLinkedTasksTests, unit:dotnet:Backlog.Desktop.UI.UnitTests.TaskConnectorSettingsTests.Confirming_restores_the_tasks_says_how_many_and_takes_the_offer_away, unit:dotnet:Backlog.Desktop.UI.UnitTests.TaskConnectorSettingsTests.Cancelling_the_restore_confirmation_restores_nothing]
```

After the person confirms, Restore deleted tasks SHALL restore every deleted linked task of one connected target, the tasks deleted one by one included, and no other task.

#### Scenario: The person restores a target's deleted tasks

- **Given** a connected spec-manager product with three deleted tasks, one of them deleted on its own, and a deleted task of another product
- **When** the person chooses Restore deleted tasks on the product's card and confirms
- **Then** the three tasks are live again, and the other product's task stays deleted

#### Scenario: The person cancels

- **Given** a connected target with deleted tasks
- **When** the person chooses Restore deleted tasks and cancels the confirmation
- **Then** every one of those tasks stays deleted

#### Scenario: The target was disconnected meanwhile

- **Given** a target whose card offers Restore deleted tasks
- **When** the target is disconnected and the person then confirms the restore
- **Then** the restore is refused and nothing is restored

### Requirement: The assignee follows the source

```meta
type: requirement
tests: unit:dotnet:Backlog.Modules.Work.Tasks.UnitTests.LinkedTasks.SyncLinkedTasksTests.The_source_overwrites_the_title_the_state_and_the_assignee
```

Each sync SHALL set a linked task's assignee to the one the source names.

#### Scenario: The issue is assigned

- **Given** a linked task whose issue has no assignee
- **When** the issue is assigned to Job and the target syncs
- **Then** the linked task names Job as its assignee

### Requirement: The title follows the source until the person renames it

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.Work.Tasks.UnitTests.LinkedTasks.SyncLinkedTasksTests.The_source_overwrites_the_title_the_state_and_the_assignee, unit:dotnet:Backlog.Modules.Work.Tasks.UnitTests.LinkedTasks.SyncLinkedTasksTests.A_title_renamed_locally_survives_a_changed_source_title, unit:dotnet:Backlog.Modules.Work.Tasks.UnitTests.LinkedTasks.SyncLinkedTasksTests.A_target_whose_title_does_not_follow_the_source_keeps_the_local_title]
```

Each sync SHALL set a linked task's title to the source's, unless the person renamed the task or its Connected Target is set to keep the local title.

#### Scenario: Renamed at the source

- **Given** a linked task whose title nobody changed in Backlog
- **When** the issue is renamed and the target syncs
- **Then** the task has the issue's new title

#### Scenario: Renamed by the person first

- **Given** a linked task the person renamed to "My own name for it"
- **When** the issue is renamed and the target syncs
- **Then** the task is still called "My own name for it"

### Requirement: The status follows the source's state moves

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.Work.Tasks.UnitTests.LinkedTasks.SyncLinkedTasksTests.A_state_change_at_the_source_moves_a_task_the_person_had_moved, unit:dotnet:Backlog.Modules.Work.Tasks.UnitTests.LinkedTasks.SyncLinkedTasksTests.A_task_the_person_started_stays_started_while_the_source_still_says_open]
```

A sync SHALL move a linked task's status to the one its item's source status gives, through its target's status map or else the fixed map of its [Source State](domain.md#source-state), when the item moved at the source since the last sync, and otherwise leave the status where the person put it.

#### Scenario: The person starts the task

- **Given** a linked task for an open issue, which the person moved to `in_progress`
- **When** the target syncs and the issue is still open
- **Then** the task stays `in_progress`

#### Scenario: The source moves the item

- **Given** that task `in_progress`
- **When** the issue is closed and the target syncs
- **Then** the task is `done`

### Requirement: The sync walks the status along the lifecycle

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.Work.Tasks.UnitTests.LinkedTasks.SyncLinkedTasksTests.The_walk_is_the_shortest_path_along_the_lifecycle, unit:dotnet:Backlog.Modules.Work.Tasks.UnitTests.LinkedTasks.SyncLinkedTasksTests.A_closed_item_walks_its_ready_task_to_done_and_ticks_it_without_a_start]
```

A sync SHALL reach a linked task's new status along the shortest path of the [Task lifecycle](domain.task.md#task)'s own edges, without stamping a start for a status it only passes through.

#### Scenario: A ready task's issue is closed

- **Given** a `ready` linked task with no start date
- **When** its issue is closed and the target syncs
- **Then** the task is `done` and ticked off, having passed through `in_progress`, and it still has no start date

### Requirement: What arrives with an item is copied once

```meta
type: requirement
tests: unit:dotnet:Backlog.Modules.Work.Tasks.UnitTests.LinkedTasks.SyncLinkedTasksTests.The_body_labels_effort_and_due_date_are_copied_once
```

The system SHALL copy an item's body, labels, effort and due date onto its linked task when the task is created, and SHALL NOT change them on later syncs.

#### Scenario: The source rewrites the body

- **Given** a linked task whose body the person added notes to
- **When** the issue's body, labels, effort and due date change and the target syncs
- **Then** the task keeps its body with the notes, and its first labels, effort and due date

### Requirement: Two devices make one task for one item

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.Work.Tasks.UnitTests.LinkedTasks.SyncLinkedTasksTests.Two_devices_syncing_the_same_items_make_the_same_tasks, unit:dotnet:Backlog.Modules.Work.Tasks.UnitTests.LinkedTasks.LinkedTaskIdsTests.The_same_item_always_gives_the_same_id]
```

The system SHALL give the linked task for one item the same id on every device that syncs the item, so the person's devices hold one task for it.

#### Scenario: Both machines sync the same repository

- **Given** two paired devices that both connected the same repository
- **When** both sync it
- **Then** each issue is one task on both devices

### Requirement: An item that leaves the source archives its task

```meta
type: requirement
tests: unit:dotnet:Backlog.Modules.Work.Tasks.UnitTests.LinkedTasks.SyncLinkedTasksTests.A_vanished_item_archives_and_flags_its_task_and_does_not_delete_it
```

A sync SHALL archive and flag the linked task of an item the source no longer returns, and SHALL NOT delete it.

#### Scenario: The issue is gone

- **Given** a `ready` linked task whose issue no longer appears at the source
- **When** the target syncs
- **Then** the task is `archived`, flagged as gone from the source, and still in the backlog

### Requirement: Only the first plan label files the task

```meta
type: requirement
related: [.devbook/domain/work/domain.md#source-label]
tests: unit:dotnet:Backlog.Modules.Work.Tasks.UnitTests.LinkedTasks.SyncLinkedTasksTests.Only_the_first_plan_label_becomes_the_plan_tag_and_the_task_is_flagged
```

A sync SHALL make only an item's first `+` label the linked task's plan tag, and SHALL flag the task when the item carries more than one.

#### Scenario: An issue carries two plan labels

- **Given** an issue labelled `+alpha`, `bug` and `+beta`
- **When** the target syncs
- **Then** the linked task carries the tags `+alpha` and `bug`, and is flagged for several plan labels

### Requirement: A sync never creates a Roadmap Item

```meta
type: requirement
related: [.devbook/domain/work/domain.plan.md#roadmap-tag]
tests: [unit:dotnet:Backlog.Modules.Work.Tasks.UnitTests.LinkedTasks.SyncLinkedTasksTests.The_sync_is_given_nothing_that_can_create_a_roadmap_item, unit:dotnet:Backlog.Modules.Work.Tasks.UnitTests.LinkedTasks.SyncLinkedTasksTests.A_plan_label_files_the_task_under_its_plan_and_a_task_without_one_under_none]
```

A sync SHALL file a linked task under the plan its plan label names, and SHALL NOT create a Roadmap Item for that plan.
The roadmap changes only through a person's gesture (local ADR 0013, ruling 3).

#### Scenario: A plan label names a plan the roadmap does not have

- **Given** no Roadmap Item tagged `offline-sync`
- **When** an issue labelled `+Offline Sync` syncs
- **Then** its linked task is filed under `+offline-sync`, and the roadmap still has no item for it

## Projection

```meta
type: requirements
related: [.devbook/domain/work/features.md#projection]
```

> The policy is not built yet.

### Requirement: Starting work opens one artifact per target repository

```meta
type: requirement
related: [.devbook/domain/work/domain.md#projection]
```

When a task moves from `ready` to `in_progress`, the Projection policy SHALL open one GitHub issue or Copilot CLI task for each `repo_id` the task targets and record each as a Projection Ref.

#### Scenario: A task that targets two repositories

- **Given** a `ready` task that targets the repositories `backlog` and `fincent` and holds no Projection Ref
- **When** the task moves to `in_progress`
- **Then** one GitHub issue is open in `backlog` and one in `fincent`, and the task holds a Projection Ref to each of them

### Requirement: Completing a task closes its artifacts

```meta
type: requirement
related: [.devbook/domain/work/domain.md#projection]
```

When a task is completed, the Projection policy SHALL close every downstream artifact the task's Projection Refs name.

#### Scenario: A task projected into two repositories is ticked off

- **Given** an `in_progress` task holding Projection Refs to an open GitHub issue in `backlog` and one in `fincent`
- **When** the person ticks the task off
- **Then** both issues are closed

## Sub-items and steps

```meta
type: requirements
related: [.devbook/domain/work/features.md#sub-items-and-steps]
```

### Requirement: A step is written in the task's body

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Work.UI.UnitTests.TasksDetailPaneTests.The_markdown_block_writes_the_whole_body_and_leaves_the_metadata_line_alone, integration:dotnet:Backlog.Modules.Work.UI.UnitTests.TasksDetailPaneTests.The_body_is_the_markdown_editor_alone, e2e:dotnet:Backlog.EndToEndTests.ConferenceDayTests]
```

On the desktop, the system SHALL read each `##` chapter written in a task's body as one of its steps, so a step is added, renamed, reordered, ticked and removed by editing that text.

#### Scenario: A step is typed into the body

- **Given** an open task with prose and no steps
- **When** the person types `## Check the totals` at the end of its body
- **Then** the task has one pending step titled "Check the totals"

### Requirement: A view token on the line survives a save

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Work.UI.UnitTests.EntryViewPreferenceRoundTripTests.An_entry_that_prefers_the_markdown_block_still_prefers_it_after_a_reload, integration:dotnet:Backlog.Modules.Work.UI.UnitTests.EntryViewPreferenceRoundTripTests.An_entry_with_no_preference_is_not_given_one_by_being_saved, integration:dotnet:Backlog.Modules.Work.UI.UnitTests.TasksDetailPaneTests.The_body_is_the_markdown_editor_alone]
```

The system SHALL keep a `view:` token found on a task's metadata line, as written, through every save of the task's text and every reload, and write none onto a task that carries none.

#### Scenario: A task carrying view:notes is saved

- **Given** a task with steps whose metadata line carries `view:notes`
- **When** the task's text is saved and the backlog is opened again
- **Then** its metadata line still carries `view:notes`, and its body opens in the Markdown editor as every task's does

#### Scenario: A task with no token is saved

- **Given** a task whose metadata line carries no `view:` token
- **When** the task's text is saved and the backlog is opened again
- **Then** its metadata line still carries none

## Recurring tasks

```meta
type: requirements
related: [.devbook/domain/work/features.md#recurring-tasks, .devbook/domain/work/domain.md#occurrence-spawning]
```

### Requirement: The tick spawns the next occurrence

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.Work.Tasks.UnitTests.RecurringTaskTests.Reaching_Done_spawns_nothing_until_the_entry_is_ticked, unit:dotnet:Backlog.Modules.Work.UI.UnitTests.RecurrenceSuccessorInListTests.Reaching_Done_spawns_nothing_until_the_entry_is_ticked]
```

The system SHALL create the next occurrence of a repeating task when a save ticks it off, and not when its status reaches `done`.

#### Scenario: Done but not ticked

- **Given** a weekly task falling due on 21 August
- **When** its status is set to `done` and nobody ticks it
- **Then** no next occurrence exists

#### Scenario: Ticked after reaching done

- **Given** that task at `done` and unticked
- **When** the person ticks it off
- **Then** one new task exists, falling due on 28 August, and the ticked task stays `done`

### Requirement: The next occurrence carries the repeat and starts the occurrence fresh

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.Work.Tasks.UnitTests.RecurringTaskTests.A_successor_carries_the_repeat_and_leaves_the_occurrence_behind, unit:dotnet:Backlog.Modules.Work.Tasks.UnitTests.RecurringTaskTests.A_successor_points_at_the_same_devbook_chapters, unit:dotnet:Backlog.Modules.Work.Tasks.UnitTests.RecurringTaskTests.A_completed_repeat_with_no_due_date_spawns_an_undated_successor]
```

The system SHALL give the next occurrence what [Occurrence Spawning](domain.md#occurrence-spawning) lists as what the repeat is of, and start it at `ready` with what was about the finished occurrence left empty.

#### Scenario: A weekly review with a step, a reminder and a link

- **Given** a weekly task with one ticked step, a reminder, a My Day date, a dependency and a linked issue
- **When** the person ticks it off
- **Then** the next occurrence has the same title, priority, area, tags, dependency and step, the step is pending, and it has no reminder, no My Day date, no linked issue and no usage history

#### Scenario: A repeat with no due date

- **Given** a weekly task with no due date
- **When** the person ticks it off
- **Then** the next occurrence is `ready` and has no due date

### Requirement: A task that arrives ticked spawns nothing

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.Work.Tasks.UnitTests.RecurringTaskTests.An_entry_typed_in_as_already_done_spawns_nothing, unit:dotnet:Backlog.Modules.Sync.Adapters.UnitTests.TaskReplicaMergeRecurrenceTests.A_task_that_arrives_already_ticked_spawns_nothing]
```

The system SHALL create no next occurrence for a repeating task that is created already ticked, or that a pull brings to a device for the first time already ticked.

#### Scenario: A pulled task the desktop has never seen

- **Given** a desktop that has never held a weekly task
- **When** a pull brings it in already ticked off
- **Then** the desktop holds that task and no next occurrence of it

### Requirement: An occurrence has at most one successor

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.Work.Tasks.UnitTests.RecurringTaskTests.Completing_a_repeating_entry_creates_exactly_one_successor, unit:dotnet:Backlog.Modules.Work.Tasks.UnitTests.RecurringTaskTests.Unticking_and_ticking_again_keeps_the_one_successor, unit:dotnet:Backlog.Modules.Sync.Adapters.UnitTests.TaskReplicaMergeRecurrenceTests.A_successor_already_pulled_is_not_spawned_again, unit:dotnet:Backlog.Modules.Sync.Adapters.UnitTests.TaskReplicaMergeRecurrenceTests.A_replayed_page_spawns_nothing_more]
```

The system SHALL give each occurrence of a repeating task at most one successor, whichever device and however many ticks spawn it.

#### Scenario: Unticked and ticked again

- **Given** a weekly task the person ticked off, which now has its next occurrence
- **When** the person unticks it and ticks it again
- **Then** the backlog still holds one next occurrence

#### Scenario: The successor already arrived from another desktop

- **Given** a desktop that pulled a weekly task's next occurrence from another desktop
- **When** it pulls the tick of that weekly task
- **Then** it creates no second next occurrence

### Requirement: A deleted successor is not spawned again

```meta
type: requirement
```

The system SHALL create no next occurrence for a ticked occurrence whose successor the person deleted.

#### Scenario: The person stops a repeat

- **Given** a weekly task whose next occurrence the person deleted
- **When** the person unticks the weekly task and ticks it off again
- **Then** no next occurrence comes back

### Requirement: Unticking leaves the successor in place

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.Sync.Adapters.UnitTests.TaskReplicaMergeRecurrenceTests.An_untick_after_the_spawn_leaves_the_successor_in_place, unit:dotnet:Backlog.Modules.Work.Tasks.UnitTests.RecurringTaskTests.Unticking_and_ticking_again_keeps_the_one_successor]
```

The system SHALL keep the next occurrence of a repeating task when the occurrence it followed is unticked, on the desktop or through a pull.

#### Scenario: Unticked on the desktop

- **Given** a weekly task the person ticked off, which now has its next occurrence
- **When** the person unticks it
- **Then** the next occurrence is still in the backlog

## Plans view

```meta
type: requirements
related: [.devbook/domain/work/features.md#plans-view, .devbook/arc42/adr/0072-the-tasks-pane-groups-by-plan-and-a-plan-is-queued-as-a-whole.md]
```

> Local ADR 0072 decides these requirements.

### Requirement: The rail opens on Now, across plans

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.Work.UI.UnitTests.PlanRailTests.The_list_always_draws_the_rail_with_no_switch_and_opens_on_Now_across_plans, unit:dotnet:Backlog.Desktop.UI.UnitTests.HomeWorkspaceSurfaceTests.The_list_opens_on_the_rail_with_Now_across_plans_whatever_grouping_was_stored, unit:dotnet:Backlog.Desktop.UI.UnitTests.ShellTasksViewPreferencesTests.A_stored_list_grouping_is_read_without_error_and_dropped_at_the_next_write]
```

The Tasks list SHALL show the plan rail whenever it opens, with Now, across plans selected, and SHALL offer no switch that takes the rail away.

#### Scenario: Opening Tasks

- **Given** a window with the Tasks list in the List layout
- **When** the person opens Tasks
- **Then** the plan rail is shown with Now, across plans selected, and no Plans or Flat switch is offered

#### Scenario: A stored Flat choice

- **Given** a window whose stored layout choice is Flat, saved before the switch was retired
- **When** the app is restarted and the window opens Tasks
- **Then** the plan rail is shown with Now, across plans selected, and no error is raised

### Requirement: The plan rail lists each plan with its progress and run state

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.Work.UI.UnitTests.PlanRailTests.Each_plan_carries_its_done_and_total_a_progress_line_and_its_run_state_as_coloured_text, unit:dotnet:Backlog.Modules.Work.UI.UnitTests.PlanRailTests.The_rail_lists_Now_each_plan_and_Without_plan_in_order_with_their_counts]
```

The plan rail SHALL list Now, across plans, then each plan with a progress line, its done and total entry counts and its run state as text, then Without plan with its count, in that order, and no My Day item.

#### Scenario: Plans in view

- **Given** the plan `+zero-trust-auth` has 8 of 24 entries done and a running plan session, the plan `+gtd-para` is queued second, and 172 open entries carry no plan
- **When** the person opens Tasks
- **Then** the rail lists Now, across plans, `zero-trust-auth` with "8/24" and "Running", `gtd-para` with "Queued 2nd", and Without plan with "172", and no My Day item

### Requirement: Pressing the selected rail item again shows every entry

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.Work.UI.UnitTests.PlanRailTests.One_rail_item_at_a_time_a_plan_lets_go_of_Without_plan_and_Without_plan_of_the_plan, unit:dotnet:Backlog.Modules.Work.UI.UnitTests.PlanRailTests.Selecting_a_plan_lists_that_plan_and_selecting_it_again_lets_go]
```

The plan rail SHALL hold one selected item at a time, and pressing the selected item again SHALL clear the selection so the list shows every entry the filters let through.

#### Scenario: Selecting another item

- **Given** `zero-trust-auth` is selected on the rail
- **When** the person presses Without plan
- **Then** Without plan is selected and `zero-trust-auth` is not

#### Scenario: Letting go of the selected item

- **Given** `zero-trust-auth` is selected on the rail
- **When** the person presses `zero-trust-auth` again
- **Then** no rail item is selected and the list shows the entries of every plan and the entries in no plan

### Requirement: The selected plan reads as Now, Next and Later

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.Work.UI.UnitTests.PlanSectionsTests.The_selected_plan_groups_its_entries_into_Now_Next_and_Later, unit:dotnet:Backlog.Modules.Work.UI.UnitTests.PlanSectionsTests.The_unlock_line_names_only_waiting_entries_one_landing_away, unit:dotnet:Backlog.Modules.Work.UI.UnitTests.PlanSectionsTests.The_selected_plan_stands_alone_and_the_rail_still_lists_the_other_plans_and_Without_plan]
```

The Plans view SHALL show the selected plan's entries in a session under Now, its ready entries under Next, and under Later one line for its waiting entries naming what unlocks next and one line for its done entries, and nothing else in the main column.

#### Scenario: A plan mid-run

- **Given** the plan `+zero-trust-auth` has three entries in a session, three ready, ten waiting of which #20 waits on #14 and #17, and eight done
- **When** the person selects it on the rail
- **Then** Now lists the three entries in a session with their stages, Next lists the three ready ones, and Later reads "10 waiting — next to unlock: #20 when #14 and #17 land" and "8 done" on two lines

#### Scenario: The other plans stay on the rail

- **Given** the plans `+zero-trust-auth` and `+gtd-para`, and open entries that carry no plan
- **When** the person selects `zero-trust-auth` on the rail
- **Then** the main column holds no line for `gtd-para` and no unplanned entry, and `gtd-para` and Without plan are still listed on the rail

### Requirement: The list controls stay above every rail view

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.Work.UI.UnitTests.PlanRailTests.The_list_controls_New_entry_and_Import_stay_in_every_rail_view, unit:dotnet:Backlog.Modules.Work.UI.UnitTests.FlatListTests.A_filter_narrows_the_selected_plan_and_the_plan_stays_selected]
```

The Tasks list SHALL show the status tabs, the quick views, the Type, Source and `#tag` filters, the sort and Select → new plan above the list whatever rail item is selected, and with none selected.

#### Scenario: A plan selected

- **Given** `zero-trust-auth` is selected on the rail
- **When** the person looks above the list
- **Then** the status tabs, the quick views, the Type, Source and `#tag` filters, the sort and Select → new plan are offered

#### Scenario: A filter narrows the selected plan

- **Given** `zero-trust-auth` is selected on the rail and holds a prompt and a task
- **When** the person filters on the Type prompt
- **Then** the main column holds the prompt and not the task, and `zero-trust-auth` stays selected

### Requirement: Select starts a plan from any rail view

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.Work.UI.UnitTests.PlanSectionsTests.Select_new_plan_from_Without_plan_turns_selection_on_over_the_unplanned_entries, unit:dotnet:Backlog.Modules.Work.UI.UnitTests.FlatListTests.Select_new_plan_is_offered_with_a_plan_selected]
```

The Tasks list SHALL offer the Select → new plan action in every rail view, turning selection on over the entries the view lists so the ones picked become a new plan.

#### Scenario: Starting a plan from the unplanned work

- **Given** Without plan is selected on the rail
- **When** the person presses Select → new plan
- **Then** selection turns on over the unplanned entries, ready to make a new plan of the ones picked

#### Scenario: Offered with a plan selected

- **Given** `zero-trust-auth` is selected on the rail
- **When** the person looks above the list
- **Then** Select → new plan is offered as it is with Without plan selected

### Requirement: New entry joins the selected plan

```meta
type: requirement
related: [.devbook/domain/work/domain.plan.md#roadmap-tag]
tests: [unit:dotnet:Backlog.Modules.Work.UI.UnitTests.PlanRailTests.A_new_entry_made_with_a_plan_selected_carries_the_plans_tag, unit:dotnet:Backlog.Modules.Work.UI.UnitTests.PlanRailTests.A_new_entry_made_from_Without_plan_carries_no_plan]
```

The Tasks list SHALL offer New entry in every rail view, and a new entry made while a plan is selected SHALL carry that plan's `+tag`.

#### Scenario: A plan selected

- **Given** `zero-trust-auth` is selected on the rail
- **When** the person makes a new entry from New entry
- **Then** the entry carries `+zero-trust-auth` and is listed under that plan

#### Scenario: Without plan selected

- **Given** Without plan is selected on the rail
- **When** the person makes a new entry from New entry
- **Then** the entry carries no plan tag and is listed under Without plan

### Requirement: Import is offered in every rail view

```meta
type: requirement
related: [.devbook/domain/work/features.md#import]
tests: [unit:dotnet:Backlog.Modules.Work.UI.UnitTests.PlanRailTests.The_list_controls_New_entry_and_Import_stay_in_every_rail_view]
```

The Tasks list SHALL offer Import whatever rail item is selected, and with none selected.

#### Scenario: Import beside a plan

- **Given** `zero-trust-auth` is selected on the rail
- **When** the person looks for Import
- **Then** Import is offered as it is with Now, across plans selected

### Requirement: A task row in a plan shows its state as the list's status pill

```meta
type: requirement
related: [.devbook/design/interaction-guidelines.md#quiet-rows, .devbook/design/color-scheme.md#badge-and-chip-tones]
tests: [unit:dotnet:Backlog.Modules.Work.UI.UnitTests.PlanSectionsTests.A_plan_row_wears_the_list_rows_status_pill_in_its_queue_states_colour, unit:dotnet:Backlog.Modules.Work.UI.UnitTests.PlanEntryStateTests.Each_state_wears_the_list_status_pill_colour_it_maps_to]
```

A task row in a plan SHALL show its plan state as the filled status pill a row without a plan wears, in the colour of the status it maps to: Done and Landed as done, In plan session as in progress, Ready and Queued with plan as ready, Held for you as blocked, and Waiting and Left for you as draft.

#### Scenario: A done and a ready entry

- **Given** the selected plan holds a Done entry and a Ready entry
- **When** the person opens the done line and looks at both rows
- **Then** the Done row shows a green Done pill, and the Ready row a Ready pill in the ready colour

### Requirement: A task row in a plan shows its latest pull request

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.Work.UI.UnitTests.PlanSectionsTests.A_plan_row_shows_its_latest_pull_request_and_the_rest_as_a_count_beside_the_row_button]
```

A task row in a plan SHALL show its latest pull request, merged or open, and a +n count of its other pull requests, as the pull request links on a list row do, and a plan's own line SHALL show none.

#### Scenario: An entry with three pull requests

- **Given** a plan entry linked to three pull requests, the latest of them #2158
- **When** the person views the plan
- **Then** the entry's row shows #2158 and "+2", and the plan's heading and rail row show no pull request

#### Scenario: An entry with no pull request

- **Given** a plan entry linked to no pull request
- **When** the person views the plan
- **Then** the entry's row shows no pull request link

### Requirement: A task row in a plan is checked off like any task

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.Work.UI.UnitTests.PlanSectionsTests.Ticking_a_plan_row_finishes_it_without_opening_it, unit:dotnet:Backlog.Modules.Work.UI.UnitTests.PlanSectionsTests.Unticking_a_finished_plan_row_reopens_it_without_opening_it]
```

A task row in a plan SHALL carry the check-off box a task without a plan carries, where ticking it finishes the entry, unticking a Done entry reopens it, and pressing it does not open the entry.

#### Scenario: Ticking a plan entry off

- **Given** a Ready entry in the selected plan
- **When** the person ticks its box
- **Then** the entry is Done, and the entry is not opened

#### Scenario: Unticking a done plan entry

- **Given** a Done entry in the selected plan, ticked off on a day or moved to Done with no completion date
- **When** the person unticks its box
- **Then** the completion date is cleared, a Done status moves back to Ready, and the entry is not opened

### Requirement: Without plan lists the unplanned work

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.Work.UI.UnitTests.PlanRailTests.Without_plan_lists_only_the_open_entries_in_no_plan_and_pressing_it_again_shows_every_entry, unit:dotnet:Backlog.Modules.Work.UI.UnitTests.FlatListTests.Without_plan_lists_the_open_unplanned_entries_and_no_plan_entry_even_on_My_Day]
```

The Without plan rail item SHALL list the open entries that carry no plan tag, and no plan entry.

#### Scenario: A plan entry on My Day

- **Given** an open unplanned task, a `+zero-trust-auth` entry in today's My Day and a `+zero-trust-auth` entry not in it
- **When** the person selects Without plan
- **Then** the list holds the unplanned task and neither plan entry, and Without plan's count reads "1"

### Requirement: A plan's waves follow its dependencies

```meta
type: requirement
related: [.devbook/domain/work/features.md#task-dependencies]
tests: [unit:dotnet:Backlog.Modules.Work.UI.UnitTests.PlanWavesTests.A_chain_puts_each_entry_one_wave_after_the_one_it_waits_on, unit:dotnet:Backlog.Modules.Work.UI.UnitTests.PlanWavesTests.An_entry_depending_across_waves_sits_after_its_latest_dependency, unit:dotnet:Backlog.Modules.Work.UI.UnitTests.PlanWavesTests.Opening_the_heading_shows_the_plan_alone_in_waves, unit:dotnet:Backlog.Modules.Work.UI.UnitTests.PlanWavesTests.List_shows_the_plan_as_rows_and_Plans_goes_back]
```

A plan's own view SHALL place each of its entries one wave after the latest wave among the plan entries it waits on, and the entries waiting on none of them in the first wave, and SHALL name the plan branch the run lands on.

#### Scenario: Three waves

- **Given** the plan `+zero-trust-auth` where #9 waits on #1, #14 waits on #9, and #1 waits on nothing
- **When** the person opens the plan's view
- **Then** #1 is in wave 1, #9 in wave 2, #14 in wave 3, and the run line reads "Lands on plan/zero-trust-auth"

#### Scenario: The list instead of waves

- **Given** the plan's view shows its waves
- **When** the person presses List on the Waves / List toggle
- **Then** the plan's entries show as rows

### Requirement: A row keeps its status pill and ends in copy and queue

```meta
type: requirement
```

A row in the Tasks list SHALL show its status as the same pill selector as any other row, and SHALL end in a copy button shown while the row is hovered or focused and a queue button, keeping every other badge it carries.

#### Scenario: Hovering a row

- **Given** a Ready prompt entry with a plan badge and an effort badge, not hovered
- **When** the person hovers its row
- **Then** the row shows its "Ready" pill with both badges, and shows the copy button beside its queue button

## Manual ordering

```meta
type: requirements
related: [.devbook/domain/work/features.md#manual-ordering]
```

### Requirement: Unranked tasks fall back to recency

```meta
type: requirement
tests: integration:dotnet:Backlog.Modules.Work.Adapters.UnitTests.Sqlite.SqliteTaskRepositoryTests.Listing_puts_hand_ranked_tasks_first_and_falls_back_to_newest
```

The backlog SHALL list tasks by their hand-set rank, and tasks sharing a rank, which includes every task nobody ranked, newest first.

#### Scenario: Two ranked tasks and two unranked ones

- **Given** a task ranked 1, a task ranked 2, and two tasks nobody ranked, created a day apart
- **When** the backlog is listed
- **Then** the two unranked tasks come first, the newer one on top, followed by the tasks ranked 1 and 2

## Import

```meta
type: requirements
related: [.devbook/domain/work/features.md#import, .devbook/domain/work/domain.md#entry-kind]
```

### Requirement: The text save refuses a plan entry

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.Work.Tasks.UnitTests.SaveTaskFromTextPlanEntryTests.A_plan_entry_is_refused_rather_than_saved_as_a_task, unit:dotnet:Backlog.Modules.Work.Tasks.UnitTests.SaveTaskFromTextPlanEntryTests.An_update_is_refused_on_the_same_terms, unit:dotnet:Backlog.Modules.Work.Tasks.UnitTests.SaveTaskFromTextPlanEntryTests.The_refusal_names_import_as_the_way_in]
```

The system SHALL refuse to save entry text of the plan [Entry Kind](domain.md#entry-kind) as a task, whether creating or updating one, and SHALL name Import as the way to bring a plan in.

#### Scenario: A plan entry typed into the backlog

- **Given** entry text whose type word is `plan`
- **When** the person saves it as a task
- **Then** no task is stored, and the refusal names Import

### Requirement: An entry's one plan tag is its plan when the document shares none

```meta
type: requirement
related: [.devbook/domain/work/features.md#re-importing-an-updated-plan, .devbook/domain/work/domain.task.md#task, .devbook/arc42/adr/0007-import-reuses-the-entry-text-grammar.md]
tests: [unit:dotnet:Backlog.Modules.Work.Tasks.UnitTests.ImportPlanRoadmapIntakeTests.Reimporting_a_document_of_several_plans_replaces_each_plans_steps]
```

When no tag is shared by every task entry of an imported document, the system SHALL take an entry's plan id from the one `+` plan tag it carries, and SHALL replace each plan the document names on its own on a re-import.

#### Scenario: A document of two plans imported twice

- **Given** a document whose task entries carry `+site` or `+app`, and no tag all of them share
- **When** the person imports it, then imports it again unchanged
- **Then** each step exists once, under the plan its `+` tag names

#### Scenario: A general tag every entry shares

- **Given** a document whose task entries all carry `#release` and no `+` tag
- **When** the person imports it
- **Then** `#release` is the plan id of every entry

## Filing a follow-up after an entry

```meta
type: requirements
related: [.devbook/domain/work/features.md#filing-a-follow-up-after-an-entry, .devbook/domain/notifications/requirements.md#requirement-a-run-at-personal-validation-asks-to-be-approved]
```

### Requirement: A follow-up is filed once, after the gated entry

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.Work.Tasks.UnitTests.FileFollowUpTests.A_follow_up_in_a_plan_is_a_ready_prompt_after_the_gated_entry_with_its_plan_tag_and_repository, unit:dotnet:Backlog.Modules.Work.Tasks.UnitTests.FileFollowUpTests.A_gated_entry_named_by_its_plan_and_item_is_found, unit:dotnet:Backlog.Modules.Work.Tasks.UnitTests.FileFollowUpTests.A_gated_entry_outside_any_plan_gets_a_follow_up_with_no_plan_tag, unit:dotnet:Backlog.Modules.Work.Tasks.UnitTests.FileFollowUpTests.A_follow_up_of_a_follow_up_stays_in_the_plan, unit:dotnet:Backlog.Modules.Work.Tasks.UnitTests.FileFollowUpTests.The_same_answer_handed_over_again_files_no_second_task, unit:dotnet:Backlog.Modules.Work.Tasks.UnitTests.FileFollowUpTests.A_follow_up_deleted_since_is_not_filed_again_by_the_same_answer, unit:dotnet:Backlog.Modules.Work.Tasks.UnitTests.FileFollowUpTests.A_gated_entry_that_is_gone_is_not_found, unit:dotnet:Backlog.Modules.Work.Tasks.UnitTests.FileFollowUpTests.The_plan_imported_again_keeps_the_follow_up, unit:dotnet:Backlog.Modules.Work.Adapters.UnitTests.Sqlite.SqliteTaskRepositoryTests.The_notification_a_follow_up_was_filed_from_comes_back, unit:dotnet:Backlog.Modules.Sync.Adapters.UnitTests.TaskReplicaMergeTests.The_notification_a_follow_up_was_filed_from_crosses_the_wire_and_an_older_document_reads_as_none, unit:dotnet:Backlog.Mobile.UI.UnitTests.TaskEditsTests.A_phone_edit_keeps_the_notification_a_follow_up_was_filed_from]
```

The system SHALL file exactly one task per accepted Approve + follow-up answer, of type `prompt` and status `ready`, waiting on the gated entry, carrying the gated entry's plan tag and repository and no `import_plan_id`, with the person's words as its body and the answer's notification id as its provenance.

#### Scenario: A follow-up in a plan

- **Given** the gated entry T-41 is a prompt in the plan `+notifications` for `owner/backlog`
- **When** the person answers Approve + follow-up with "Add the empty-state screenshot to the docs", and the owner accepts it
- **Then** one `ready` prompt exists `after:T-41`, tagged `+notifications`, for `owner/backlog`, with those words as its body

#### Scenario: The same answer handed over again

- **Given** a follow-up already filed for notification N-7
- **When** the answer of N-7 is handed to Sessions again
- **Then** no second task is filed

#### Scenario: A gated entry outside any plan

- **Given** the gated entry T-52 carries no plan tag
- **When** the person answers Approve + follow-up with "Rename the setting"
- **Then** one `ready` prompt exists `after:T-52`, with no plan tag

#### Scenario: The plan is imported again

- **Given** a follow-up filed under `+notifications`, not yet started
- **When** the person re-imports an updated `+notifications` plan
- **Then** the follow-up is kept, and the plan still lists it

### Requirement: The person's words stay body text

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.Work.Tasks.UnitTests.FileFollowUpTests.Words_that_look_like_a_step_stay_one_line_of_body_text, unit:dotnet:Backlog.Modules.Work.Tasks.UnitTests.FileFollowUpTests.The_words_never_parse_as_structure_or_tags, unit:dotnet:Backlog.Modules.Work.Tasks.UnitTests.FileFollowUpTests.The_read_view_shows_the_words_as_typed, unit:dotnet:Backlog.Modules.Work.Tasks.UnitTests.FileFollowUpTests.Ordinary_prose_is_kept_exactly_as_typed, unit:dotnet:Backlog.SharedKernel.UnitTests.MarkdownPreviewEscapeTests]
```

The system SHALL write the words of a follow-up answer into the follow-up's body as plain text, so that no line of them becomes a sub-item, a heading or a fence.

#### Scenario: Words that look like a step

- **Given** a follow-up answer reading "- [ ] delete the old table"
- **When** the follow-up is filed
- **Then** its body holds that line as text, and the task has no sub-items

## Archive and lifecycle

```meta
type: requirements
related: [.devbook/domain/work/features.md#archive-and-lifecycle, .devbook/domain/work/domain.md#completed]
```

> The tick is [Completed](domain.md#completed).

### Requirement: Ticking an open task off moves it to done

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.Work.UI.UnitTests.TasksDetailPaneTests.The_circle_moves_an_open_status_to_done, unit:dotnet:Backlog.Modules.Work.UI.UnitTests.TasksDetailPaneTests.The_circle_completes_the_entry_as_done_and_puts_it_back]
```

The list's checkbox SHALL tick off a task at `draft`, `ready` or `in_progress` and move it to `done` in the same save.

#### Scenario: Ticking a task in progress

- **Given** a task at `in_progress`
- **When** the person ticks its checkbox
- **Then** the task is ticked off and `done`

### Requirement: Ticking a finished task keeps its status

```meta
type: requirement
tests: unit:dotnet:Backlog.Modules.Work.UI.UnitTests.TasksDetailPaneTests.An_end_state_status_does_not_tick_the_entry_or_move_it_under_completed
```

The list's checkbox SHALL tick off a task at `done` or `archived` and leave its status as it is.

#### Scenario: Ticking an archived task

- **Given** an unticked task at `archived`
- **When** the person ticks its checkbox
- **Then** the task is ticked off and still `archived`

### Requirement: Reaching done through the status picker does not tick

```meta
type: requirement
tests: unit:dotnet:Backlog.Modules.Work.UI.UnitTests.TasksDetailPaneTests.An_end_state_status_does_not_tick_the_entry_or_move_it_under_completed
```

The system SHALL leave a task unticked, on the open list, when its status is moved to `done` or `archived` through the status picker.

#### Scenario: Marking work done

- **Given** an unticked task at `in_progress`
- **When** the person picks `done` as its status
- **Then** the task reads `done`, is still unticked, and stays on the open list

### Requirement: Unticking clears only the tick

```meta
type: requirement
tests: unit:dotnet:Backlog.Modules.Work.UI.UnitTests.TasksDetailPaneTests.The_circle_completes_the_entry_as_done_and_puts_it_back
```

Unticking a task SHALL clear its `completed_on` and leave its status and every other field as they were.

#### Scenario: Unticking a finished task

- **Given** a task the person ticked off, now `done`
- **When** the person unticks it
- **Then** the task is back on the open list, unticked and still `done`

## Multi-device sync

```meta
type: requirements
related: [.devbook/domain/work/features.md#multi-device-sync]
```

### Requirement: The later edit wins whole

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.Sync.Adapters.UnitTests.TaskReplicaMergeTests.Two_devices_converge_on_the_later_stamped_edit, unit:dotnet:Backlog.Modules.Sync.Adapters.UnitTests.TaskReplicaMergeTests.An_older_document_never_overwrites_a_newer_local_copy_even_one_already_pushed]
```

When the same task was edited on two devices, the system SHALL keep on both the copy with the later edit, whole, and SHALL NOT let an older copy overwrite a newer one.

#### Scenario: Two edits to one task

- **Given** a task renamed on the desktop at ten and renamed again on the laptop at eleven
- **When** both devices have synced
- **Then** both hold the laptop's copy of the task

## Saving one task from two places

```meta
type: requirements
related: [.devbook/domain/work/features.md#refinement-and-prioritization, .devbook/domain/work/features.md#multi-device-sync, .devbook/domain/work/domain.task.md#task]
```

### Requirement: A write made on an older version is refused

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.Work.Adapters.UnitTests.Sqlite.SqliteTaskStaleWriteTests.The_first_of_two_saves_from_one_read_lands_and_the_second_is_refused, unit:dotnet:Backlog.Modules.Work.Adapters.UnitTests.Sqlite.SqliteTaskStaleWriteTests.Of_two_concurrent_saves_from_one_read_exactly_one_lands, unit:dotnet:Backlog.Modules.Work.Adapters.UnitTests.Sqlite.SqliteTaskStaleWriteTests.A_batch_with_one_stale_task_writes_none_of_it, unit:dotnet:Backlog.Modules.Work.Tasks.UnitTests.StaleWriteRefusalTests.A_text_save_the_store_refuses_answers_stale_write, unit:dotnet:Backlog.Modules.Work.Adapters.UnitTests.Mcp.TrackerToolsTests.A_stale_write_is_refused_with_read_again_and_retry, unit:dotnet:Backlog.Modules.Work.UI.UnitTests.TasksSaveStateBandTests.A_save_refused_as_stale_reloads_the_entry_and_says_so, unit:dotnet:Backlog.Modules.Work.Adapters.UnitTests.Mcp.TrackerToolsTests.Read_item_answers_the_version_it_read, unit:dotnet:Backlog.Modules.Work.Adapters.UnitTests.Mcp.TrackerToolsTests.A_write_built_on_an_outdated_read_is_refused_and_writes_nothing, unit:dotnet:Backlog.Modules.Work.Adapters.UnitTests.Mcp.TrackerToolsTests.A_write_on_the_current_version_lands_pinned_to_it, unit:dotnet:Backlog.Modules.Work.Adapters.UnitTests.Mcp.TrackerToolsTests.A_no_op_on_an_outdated_read_is_refused, unit:dotnet:Backlog.Modules.Work.Adapters.UnitTests.Mcp.TrackerToolsTests.Of_two_comments_on_one_read_the_second_is_refused, unit:dotnet:Backlog.Modules.Work.Adapters.UnitTests.Mcp.TrackerToolsTests.A_save_landing_inside_the_call_refuses_the_rebuilt_text, unit:dotnet:Backlog.Modules.Work.Adapters.UnitTests.Mcp.TrackerToolsTests.Without_versions_a_write_is_unpinned_as_before, unit:dotnet:Backlog.Modules.Work.Adapters.UnitTests.Sqlite.SqliteTaskPinnedWriteTests.The_version_is_the_stamp_the_store_holds_and_moves_on_every_save, unit:dotnet:Backlog.Modules.Work.Adapters.UnitTests.Sqlite.SqliteTaskPinnedWriteTests.A_save_on_the_version_read_lands, unit:dotnet:Backlog.Modules.Work.Adapters.UnitTests.Sqlite.SqliteTaskPinnedWriteTests.The_second_save_on_one_read_is_refused_and_writes_nothing, unit:dotnet:Backlog.Modules.Work.Adapters.UnitTests.Sqlite.SqliteTaskPinnedWriteTests.A_link_on_an_outdated_read_is_refused_and_writes_nothing, unit:dotnet:Backlog.Modules.Work.Adapters.UnitTests.Sqlite.SqliteTaskPinnedWriteTests.Devbook_references_on_an_outdated_read_are_refused_and_write_nothing, unit:dotnet:Backlog.Modules.Work.Adapters.UnitTests.Sqlite.SqliteTaskPinnedWriteTests.A_comment_on_an_outdated_read_is_refused_and_writes_nothing, unit:dotnet:Backlog.Modules.Work.UI.UnitTests.SelfAttributedTaskItemsTests.A_pinned_save_and_its_version_are_forwarded_and_marked_as_the_panes_write, unit:dotnet:Backlog.Modules.Work.Tasks.UnitTests.StaleWriteRefusalTests.A_delete_the_store_refuses_answers_stale_write, unit:dotnet:Backlog.Modules.Work.Tasks.UnitTests.StaleWriteRefusalTests.A_reorder_the_store_refuses_answers_stale_write, unit:dotnet:Backlog.Modules.Work.UI.UnitTests.TasksSaveStateBandTests.A_delete_refused_as_stale_keeps_the_row_and_says_so, unit:dotnet:Backlog.Modules.Work.UI.UnitTests.TasksSaveStateBandTests.A_delete_refused_as_stale_mid_typing_keeps_the_editor_and_saves_on_its_close, unit:dotnet:Backlog.Modules.Work.UI.UnitTests.TasksSaveStateBandTests.A_bulk_delete_with_a_stale_row_ends_on_error, unit:dotnet:Backlog.Modules.Work.UI.UnitTests.TasksSaveStateBandTests.Redoing_a_delete_refused_as_stale_keeps_the_step_to_redo, unit:dotnet:Backlog.Modules.Work.UI.UnitTests.TasksSaveStateBandTests.Undoing_an_add_refused_as_stale_keeps_the_step_to_undo, unit:dotnet:Backlog.Modules.Work.UI.UnitTests.TasksSaveStateBandTests.A_reorder_refused_as_stale_puts_the_stored_order_back_and_says_so, unit:dotnet:Backlog.Modules.Work.UI.UnitTests.TasksSaveStateBandTests.A_stale_reorder_whose_re_read_fails_keeps_the_next_drag_undoable, unit:dotnet:Backlog.Desktop.UI.UnitTests.ReturnToInboxStaleDeleteTests.A_stale_task_delete_is_answered_as_it_came_and_the_item_stays_routed, unit:dotnet:Backlog.Desktop.UI.UnitTests.ReturnToInboxStaleDeleteTests.A_stale_delete_midway_through_a_plans_undo_keeps_the_item_routed_and_the_roadmap_item]
```

When a task was saved by another writer after a save, a delete or a reorder read it, the system SHALL refuse that write as `tasks.stale_write` and write nothing, so the earlier save stands.

#### Scenario: Two sessions save one task

- **Given** two sessions that read the same version of a task
- **When** the first saves its change and the second then saves its own
- **Then** the task holds the first change, and the second save is refused as `tasks.stale_write`

#### Scenario: A delete or a reorder on an older read

- **Given** a session that read a task, and a save of that task by another writer since
- **When** the session deletes the task or moves it in the order
- **Then** the delete or the move is refused as `tasks.stale_write`, and the task stays as the other writer left it

#### Scenario: An agent's write is refused

- **Given** an MCP write tool whose save of a task is refused as stale
- **When** the tool answers
- **Then** the refusal names `tasks.stale_write` and tells the agent to read the task again and retry

#### Scenario: An agent's write built on an older read is refused

- **Given** an agent that read a task with `read_item`, and a save of that task by another writer since
- **When** the agent calls a write tool on the task with `expectedUpdatedAt` set to the `updatedAt` that read answered
- **Then** the write is refused as `tasks.stale_write` and writes nothing, and a write whose `expectedUpdatedAt` still matches lands

#### Scenario: The editor's save is refused

- **Given** a task open in the Tasks pane whose save is refused as stale
- **When** the refusal comes back
- **Then** the pane reloads the task with the reader's unsaved edit merged onto it and says "This entry changed somewhere else. It has been reloaded." beside the editor

#### Scenario: The Tasks pane's delete is refused

- **Given** a task in the Tasks pane that another writer saved after the pane read it
- **When** the reader deletes it, alone or in a bulk delete
- **Then** the row stays, the pane reloads the task and says "This entry changed somewhere else. It has been reloaded.", and the save state reads Error, not Saved

#### Scenario: An undo or redo that deletes is refused

- **Given** a task the reader added or deleted, saved by another writer since
- **When** the reader undoes the add or redoes the delete, and the delete is refused
- **Then** the task stays, the step stays where it was so the next undo or redo can try again, and no message says it was undone or redone

#### Scenario: The Tasks pane's reorder is refused

- **Given** two tasks in the Tasks pane, one saved by another writer after the pane read it
- **When** the reader drags that task above the other
- **Then** the pane puts the order the store holds back, says "The order changed somewhere else. It has been reloaded.", records no undo step, and the save state reads Error, not Saved

#### Scenario: Returning an Inbox item whose task changed

- **Given** an Inbox item moved to the backlog, one of whose tasks another writer saved after the return checked it
- **When** the reader returns the item to the inbox and that task's delete is refused
- **Then** the return reports the refusal as `tasks.stale_write`, and the item stays routed to its tasks

### Requirement: A copy pulled from another device is not refused as stale

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.Sync.Adapters.UnitTests.TaskReplicaMergeStaleWriteTests.A_later_pulled_copy_is_written_over_a_row_edited_here_since_any_read, unit:dotnet:Backlog.Modules.Sync.Adapters.UnitTests.TaskReplicaMergeStaleWriteTests.An_older_pulled_copy_is_still_held_by_precedence_alone, unit:dotnet:Backlog.Modules.Sync.Adapters.UnitTests.TaskReplicaMergeStaleWriteTests.A_local_writer_that_read_before_the_merge_is_refused_after_it]
```

The system SHALL decide a copy pulled from the replica by [the later edit wins whole](#requirement-the-later-edit-wins-whole) alone, and SHALL NOT refuse it because the local task changed since a read.

#### Scenario: A pulled copy lands over a local edit

- **Given** a task edited on this device after it was last read
- **When** a copy stamped later arrives from another device
- **Then** the pulled copy is written, and a local save based on the earlier read is refused

## Planning work that has no task yet

```meta
type: requirements
related: [.devbook/domain/work/features.md#planning-work-that-has-no-task-yet]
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
related: [.devbook/domain/work/features.md#carrying-the-pace-with-the-person]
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
related: [.devbook/domain/work/features.md#reading-the-near-term-closely]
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
related: [.devbook/domain/work/features.md#blocking-and-unblocking-a-day]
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
related: [.devbook/domain/work/features.md#setting-days-off-in-a-list]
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
related: [.devbook/domain/work/features.md#looking-back-at-finished-plans]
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
related: [.devbook/domain/work/features.md#archiving-a-finished-plans-project-note]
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
related: [.devbook/domain/work/features.md#forecasting-work-in-flight]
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
related: [.devbook/domain/work/features.md#placing-a-plan-in-time]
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
related: [.devbook/domain/work/features.md#reading-and-rescheduling-on-a-timeline]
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
related: [.devbook/domain/work/requirements.md#planning-work-that-has-no-task-yet]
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
related: [.devbook/domain/work/domain.md#part, .devbook/domain/work/features.md#reading-the-plan-by-repository]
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
related: [.devbook/domain/work/domain.md#part, .devbook/domain/work/features.md#reading-the-plan-by-repository]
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
related: [.devbook/domain/work/features.md#the-goals-band, .devbook/arc42/adr/0075-goals-merge-into-work-and-the-roadmap-draws-them.md#4-the-roadmap-draws-a-goals-band]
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
related: [.devbook/domain/work/features.md#the-goals-band, .devbook/domain/work/domain.goal.md#goal-forecast]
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
related: [.devbook/domain/work/features.md#the-goals-band]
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
related: [.devbook/domain/work/features.md#the-goals-band, .devbook/domain/work/domain.impediment.md#impediment]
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
