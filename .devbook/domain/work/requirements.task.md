# My Day

```meta
type: requirements
related: [.devbook/domain/work/features.task.md]
```

> What the task's features guarantee, one chapter per feature. Each requirement is
> one SHALL sentence with the scenarios that prove it.

## My Day

```meta
type: requirements
related: [.devbook/domain/work/features.task.md#my-day, .devbook/domain/work/context.md#clear-my-day-overnight, .devbook/arc42/adr/0032-my-day-preferences-ride-the-task-feed.md, .devbook/arc42/adr/0072-the-tasks-pane-groups-by-plan-and-a-plan-is-queued-as-a-whole.md]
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
related: [.devbook/domain/work/features.task.md#linked-tasks, .devbook/domain/work/domain.md#connected-target, .devbook/domain/work/domain.md#source-state, .devbook/arc42/adr/0020-external-items-arrive-as-linked-tasks.md]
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
related: [.devbook/domain/work/features.task.md#projection]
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
related: [.devbook/domain/work/features.task.md#sub-items-and-steps]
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
related: [.devbook/domain/work/features.task.md#recurring-tasks, .devbook/domain/work/domain.md#occurrence-spawning]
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
related: [.devbook/domain/work/features.task.md#plans-view, .devbook/arc42/adr/0072-the-tasks-pane-groups-by-plan-and-a-plan-is-queued-as-a-whole.md]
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
related: [.devbook/domain/work/features.task.md#import]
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
related: [.devbook/domain/work/features.task.md#task-dependencies]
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
related: [.devbook/domain/work/features.task.md#manual-ordering]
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
related: [.devbook/domain/work/features.task.md#import, .devbook/domain/work/domain.md#entry-kind]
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
related: [.devbook/domain/work/features.task.md#re-importing-an-updated-plan, .devbook/domain/work/domain.task.md#task, .devbook/arc42/adr/0007-import-reuses-the-entry-text-grammar.md]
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
related: [.devbook/domain/work/features.task.md#filing-a-follow-up-after-an-entry, .devbook/domain/notifications/requirements.md#requirement-a-run-at-personal-validation-asks-to-be-approved]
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
related: [.devbook/domain/work/features.task.md#archive-and-lifecycle, .devbook/domain/work/domain.md#completed]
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
related: [.devbook/domain/work/features.task.md#multi-device-sync]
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
related: [.devbook/domain/work/features.task.md#refinement-and-prioritization, .devbook/domain/work/features.task.md#multi-device-sync, .devbook/domain/work/domain.task.md#task]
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
