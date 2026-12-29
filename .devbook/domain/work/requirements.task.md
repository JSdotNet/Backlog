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
related: [.devbook/domain/work/features.task.md#my-day, .devbook/domain/work/context.md#clear-my-day-overnight, .devbook/architecture/adr/0088-what-rides-the-task-feed.md, .devbook/architecture/adr/0097-goals-and-impediments-replace-sprints.md]
```

> A carried task is defined under [My Day](domain.md#my-day).

### Requirement: Today is one open list

```meta
type: requirement
tests: [integration:dotnet:Backlog.Mobile.UI.UnitTests.TodayScreenTests.My_Day_is_one_open_list_timed_by_start_then_untimed_with_done_below, integration:dotnet:Backlog.Mobile.UI.UnitTests.TodayScreenTests.The_screen_names_the_day_and_with_nothing_picked_still_offers_the_add_field]
```

The phone's Today SHALL show today's open My Day tasks as one unheaded list, the timed ones first by start with their block, then the untimed ones in My Day order, and today's ticked-off tasks under Done today below.

#### Scenario: Two timed tasks and untimed ones

- **Given** two My Day tasks with the blocks 12:15–12:45 and 10:00–12:00
- **And** untimed My Day tasks
- **When** the phone opens Today
- **Then** the 10:00–12:00 task comes before the 12:15–12:45 task
- **And** the untimed tasks follow in My Day order
- **And** no heading shows

### Requirement: Quick add reads a time in the words

```meta
type: requirement
tests: [integration:dotnet:Backlog.Mobile.UI.UnitTests.TodayScreenTests.Enter_adds_the_words_as_a_task_for_today_at_the_time_they_name_and_clears_the_field, integration:dotnet:Backlog.Mobile.UI.UnitTests.TodayScreenTests.Words_with_no_time_add_an_untimed_task_and_blank_words_or_other_keys_add_nothing, unit:dotnet:Backlog.Mobile.UI.UnitTests.QuickAddTextTests.Each_accepted_time_form_gives_its_start, unit:dotnet:Backlog.Mobile.UI.UnitTests.QuickAddTextTests.A_day_word_stays_in_the_title_and_the_time_is_for_today, unit:dotnet:Backlog.Mobile.UI.UnitTests.QuickAddTextTests.A_time_with_nothing_else_is_kept_as_the_title_with_no_start, unit:dotnet:Backlog.Mobile.UI.UnitTests.TaskViewProjectionTests.A_task_added_with_a_time_is_queued_with_todays_agenda_block]
```

Today's quick add SHALL add the words as a task in today's My Day, moving a clock time they name out of the title into a 30-minute agenda time starting then.

#### Scenario: A task with a time

- **Given** Today open on the phone
- **When** the reader types "Call Kim at 3pm" and presses Enter
- **Then** today's My Day holds "Call Kim" with the block 15:00–15:30
- **And** the field is empty
- **And** the desktop shows the block after it syncs

#### Scenario: A day word and no time

- **Given** Today open on the phone
- **When** the reader types "Send the deck Friday" and presses Enter
- **Then** today's My Day holds the untimed task "Send the deck Friday"

### Requirement: A tick on the phone is the desktop's tick

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.MyDayPhoneAndDesktopTests.Ticking_a_task_off, integration:dotnet:Backlog.Desktop.UI.UnitTests.MyDayPhoneAndDesktopTests.Unticking_a_task]
```

The system SHALL write a phone tick or untick on a task in today's My Day the way the desktop's checkbox writes it, so an untick clears the tick and leaves its status alone.

#### Scenario: Ticking a task off

- **Given** an untimed task in Today's open list on the phone
- **When** the reader ticks it off on the phone and the desktop syncs
- **Then** the phone shows it under Done today and the desktop shows it ticked off under Completed

#### Scenario: Unticking a task

- **Given** a task the reader ticked off on the phone today
- **When** the reader unticks it and the desktop syncs
- **Then** the phone shows it in Today's open list again
- **And** the desktop shows it unticked, in the status the tick left

### Requirement: A repeating task ticked on the phone gets one next occurrence

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.MyDayPhoneAndDesktopTests.Ticking_a_repeating_task_off, integration:dotnet:Backlog.Desktop.UI.UnitTests.MyDayPhoneAndDesktopTests.Pulling_the_tick_again, integration:dotnet:Backlog.Desktop.UI.UnitTests.MyDayPhoneAndDesktopTests.Unticking_after_the_next_occurrence_exists]
```

The desktop SHALL give a repeating task ticked off on the phone exactly one next occurrence, as its own tick does, however often the tick is pulled and however many desktops pull it.

#### Scenario: Ticking a repeating task off

- **Given** a weekly My Day task due today
- **When** the phone ticks it off and the desktop syncs
- **Then** the desktop shows it ticked off
- **And** it holds one occurrence due a week later
- **And** the phone gets it on the next sync

#### Scenario: Pulling the tick again

- **Given** the desktop has given the phone-ticked repeating task its next occurrence
- **When** a second desktop pulls the tick and the first pulls it again
- **Then** each desktop still holds one next occurrence
- **And** both hold the same one

#### Scenario: Unticking after the next occurrence exists

- **Given** the desktop has given the phone-ticked repeating task its next occurrence
- **When** the reader unticks the task on the phone and the desktop syncs
- **Then** the desktop shows the task unticked and keeps the next occurrence

### Requirement: A step ticked on the phone ticks the task's sub-item

```meta
type: requirement
tests: [seam:dotnet:Backlog.Mobile.UI.UnitTests.TaskPageStepTests.From_the_task_s_page, seam:dotnet:Backlog.Mobile.UI.UnitTests.FocusScreenTests.From_Focus, integration:dotnet:Backlog.Desktop.UI.UnitTests.MyDayPhoneAndDesktopTests.On_the_desktop]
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
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.MyDayPhoneAndDesktopTests.Moving_a_task_from_its_page]
```

The system SHALL take a task the phone moves to tomorrow out of today's My Day on the phone and on the desktop.

#### Scenario: Moving a task from its page

- **Given** a My Day task's page on the phone
- **When** the reader presses Move to tomorrow and the desktop syncs
- **Then** the phone returns to Today without it
- **And** the desktop drops it from My Day
- **And** offers Add to My Day on it

### Requirement: Focus counts down to the end of the block

```meta
type: requirement
tests: [seam:dotnet:Backlog.Mobile.UI.UnitTests.FocusScreenTests.Opening_Focus_during_the_block]
```

Focus SHALL count down every second to the end of the task's block, with the first step not yet ticked off shown as the current step.

#### Scenario: Opening Focus during the block

- **Given** a task with the block 10:00–12:00 and three open steps
- **And** it is 11:31:20
- **When** the reader opens Focus on it
- **Then** the ring reads 28:40 and counts down every second
- **And** the current step reads "Step 1 of 3 · now"

### Requirement: Focus completes the task once its steps are done

```meta
type: requirement
tests: [seam:dotnet:Backlog.Mobile.UI.UnitTests.FocusScreenTests.The_last_step, integration:dotnet:Backlog.Desktop.UI.UnitTests.MyDayPhoneAndDesktopTests.Completing_the_task]
```

Focus SHALL offer Complete task once every step of the task is ticked off, a press that ticks the task off and returns to Today.

#### Scenario: The last step

- **Given** Focus is open on a task with three steps, two of them ticked off
- **When** the reader presses Step done — next
- **Then** Focus reads "All 3 steps done" and offers Complete task

#### Scenario: Completing the task

- **Given** Focus offers Complete task on a three-step task
- **When** the reader presses Complete task and the desktop syncs
- **Then** the phone shows the task under Done today
- **And** the desktop shows it ticked off with its steps at 3 of 3

### Requirement: An unfinished task carries over when My Day is kept

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.MyDayCarryOverBetweenDevicesTests.Yesterday_s_open_task_on_both_heads, integration:dotnet:Backlog.Desktop.UI.UnitTests.MyDayCarryOverBetweenDevicesTests.The_same_task_with_the_switch_on, integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.MyDayScopeTests.Taking_a_carried_task_out, seam:dotnet:Backlog.Mobile.UI.UnitTests.CarriedTaskScreenTests.Finishing_a_carried_task_on_the_phone]
```

With Clear My Day overnight off, the system SHALL keep an unfinished task picked for an earlier day in today's My Day on every paired device.

#### Scenario: Yesterday's open task on both heads

- **Given** Clear My Day overnight is off and a task was picked yesterday
- **When** the desktop opens Tasks and the phone opens Today
- **Then** the desktop lists it under the My Day filter
- **And** the phone shows it untimed in Today's open list

#### Scenario: The same task with the switch on

- **Given** Clear My Day overnight is on and an open task was picked for yesterday
- **When** the desktop opens the Tasks pane and the phone opens Today after its next pull
- **Then** neither device shows the task in today's My Day

#### Scenario: Taking a carried task out

- **Given** Clear My Day overnight is off and a carried task is in today's My Day on the desktop
- **When** the reader chooses Remove from My Day on it
- **Then** the task leaves My Day with its `myday:` date cleared
- **And** no other task changes

#### Scenario: Finishing a carried task on the phone

- **Given** Clear My Day overnight is off and the phone shows the page of a carried task
- **When** the reader presses Mark done
- **Then** the phone is on Today with the task under Done today

### Requirement: A carried task ticked off today stays until the day ends

```meta
type: requirement
tests: [seam:dotnet:Backlog.Mobile.UI.UnitTests.CarriedTaskScreenTests.Ticked_off_today, integration:dotnet:Backlog.Desktop.UI.UnitTests.MyDayCarryOverBetweenDevicesTests.Ticked_off_yesterday]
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
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.MyDayCarryOverBetweenDevicesTests.Moved_to_tomorrow_with_the_switch_off]
```

The system SHALL leave a task picked for a later day out of today's My Day, whatever Clear My Day overnight says.

#### Scenario: Moved to tomorrow with the switch off

- **Given** Clear My Day overnight is off and the phone shows the page of an open task in today's My Day
- **When** the reader presses Move to tomorrow and the desktop syncs
- **Then** neither device shows the task in today's My Day until tomorrow

### Requirement: A carried task shows no agenda time

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.MyDayCarryOverBetweenDevicesTests.Yesterday_s_block]
```

The system SHALL show no agenda time for a carried task, on the desktop or the phone.

#### Scenario: Yesterday's block

- **Given** Clear My Day overnight is off
- **And** a task picked yesterday with the block 10:00–11:00
- **When** both devices show the task
- **Then** the phone lists it untimed without Focus
- **And** the desktop shows no block and no agenda control

### Requirement: A change to the switch reaches every paired device

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.MyDayCarryOverBetweenDevicesTests.Turning_it_off_on_one_desktop, integration:dotnet:Backlog.Desktop.UI.UnitTests.MyDayCarryOverBetweenDevicesTests.Two_flips_between_syncs]
```

The system SHALL bring a change to Clear My Day overnight made on one desktop to every paired device on that device's next pull.

#### Scenario: Turning it off on one desktop

- **Given** two paired desktops and a phone with Clear My Day overnight on
- **When** the reader turns it off on the first desktop and the other devices pull
- **Then** the second desktop reads it as off and all three devices list the same My Day

#### Scenario: Two flips between syncs

- **Given** the reader turns the switch off on the first desktop and later turns it on on the second, before either syncs
- **When** both desktops and the phone sync
- **Then** every device reads the switch as on, the later choice

### Requirement: A device that never set the switch reads it as on

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.MyDayPreferencesSyncBetweenDevicesTests.A_newly_paired_desktop, seam:dotnet:Backlog.Mobile.UI.UnitTests.CarriedTaskScreenTests.A_phone_before_any_choice_arrives]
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
related: [.devbook/domain/work/domain.plan.md#roadmap-item, .devbook/architecture/adr/0097-goals-and-impediments-replace-sprints.md]
tests: [integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.PlanMyDayTests.A_plan_stamped_today_is_in_My_Day_and_one_on_no_day_or_a_later_day_is_not, integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.PlanMyDayTests.With_Clear_My_Day_overnight_on_a_plan_picked_yesterday_has_left_My_Day, integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.PlanMyDayTests.With_Clear_My_Day_overnight_off_an_unfinished_plan_carries_over_and_a_finished_one_does_not, integration:dotnet:Backlog.Modules.Work.UnitTests.Plans.Storage.SqliteRoadmapPlanReplicaTests.A_plans_my_day_date_travels_with_the_copy_and_a_copy_without_it_reads_as_on_none, unit:dotnet:Backlog.Mobile.UI.UnitTests.TodayPlanLineTests.A_plan_is_in_by_the_task_rule, seam:dotnet:Backlog.Mobile.UI.UnitTests.TaskViewProjectionMyDayTests.With_the_switch_off_a_plan_picked_yesterday_carries_over_until_it_is_finished]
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
tests: [unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.PutPlanOnMyDayTests.A_plan_tag_no_item_carries_gets_its_item_on_that_day, integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapCrossContextAdapterScopeTests.Putting_a_new_plan_tag_on_My_Day_creates_its_roadmap_item_and_reads_the_date_back]
```

The system SHALL create a Roadmap Item carrying the tag and today's My Day date when the person puts a plan tag that no Roadmap Item carries on My Day.

#### Scenario: A tag only entries carry

- **Given** a plan tag `+lets-bbq-setup` no Roadmap Item carries
- **When** the person puts it on My Day
- **Then** the roadmap holds an unfiled item tagged `lets-bbq-setup`
- **And** it carries today's My Day date and a one-day window
- **And** the plan is in My Day

### Requirement: A plan on My Day shows only what is left for the person

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.PlanMyDayTests.My_Day_lists_Plans_today_above_the_tasks_with_only_the_entries_the_person_holds, unit:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.PlanMyDayTests.An_entry_awaiting_validation_on_an_open_pull_request_is_the_persons_and_one_in_a_session_is_not, unit:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.PlanMyDayTests.A_plan_today_words_its_run_state]
```

The desktop's My Day SHALL show a plan in it with its progress and run state and only those of its entries that are left for the person, held for the person, or awaiting validation.

#### Scenario: A running plan on My Day

- **Given** running plan `+zero-trust-auth` on My Day with 8 of 24 done
- **And** three in a session, one left for the person, one held
- **When** My Day opens
- **Then** it shows "8 of 24" and "Running · unattended"
- **And** only the left and held entries show

### Requirement: The phone shows a plan on Today as one line

```meta
type: requirement
related: [.devbook/architecture/06-runtime-view.md#mobile-my-day-and-task-push]
tests: [seam:dotnet:Backlog.Mobile.UI.UnitTests.TodayScreenTests.A_plan_on_today_is_one_line_heading_the_open_list_without_its_entries, seam:dotnet:Backlog.Mobile.UI.UnitTests.TodayScreenTests.A_day_with_only_a_plan_shows_the_plan_and_not_the_empty_state, unit:dotnet:Backlog.Mobile.UI.UnitTests.TodayPlanLineTests.The_run_state_reads_off_the_open_entries, seam:dotnet:Backlog.Mobile.UI.UnitTests.TaskViewProjectionMyDayTests.The_roadmap_plan_is_kept_with_its_page_and_puts_its_plans_on_Today]
```

The phone's Today SHALL show each plan in today's My Day as one line heading the open list, with its name, its entries done of its total and its run state, without its entries.

#### Scenario: A plan and tasks on Today

- **Given** the plan `+zero-trust-auth` and three tasks are in today's My Day
- **When** the phone opens Today after its next pull
- **Then** Today shows the plan as one line without its entries
- **And** the tasks follow below it

#### Scenario: Only a plan on Today

- **Given** the plan `+lets-bbq` is in today's My Day and no task is
- **When** the phone opens Today after its next pull
- **Then** Today shows the plan's line and not the empty state

### Requirement: My Day offers no suggestions

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.PlanMyDayTests.Ready_work_not_picked]
```

My Day SHALL list only the tasks and plans the person picked for it, and SHALL suggest none.

#### Scenario: Ready work not picked

- **Given** several ready entries and plans, none picked for today
- **When** the person opens My Day
- **Then** My Day lists none of them and shows no suggestion group

### Requirement: Changing one half of an agenda time keeps the other

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.EntryScheduleControlsTests.A_new_start]
```

The system SHALL keep an agenda time's duration when the desktop changes its start, and its start when the desktop changes its duration.

#### Scenario: A new start

- **Given** a task in today's My Day with the block 10:45–11:30
- **When** the person picks 14:00 as its start
- **Then** the block reads 14:00–14:45

### Requirement: The phone changes only a task open in today's My Day

```meta
type: requirement
tests: [seam:dotnet:Backlog.Mobile.UI.UnitTests.TaskScreenTests.A_task_picked_for_tomorrow]
```

The system SHALL offer a task's steps, Move to tomorrow and Mark done on the phone only while the task is in today's My Day and not yet ticked off.

#### Scenario: A task picked for tomorrow

- **Given** a task picked for tomorrow's My Day
- **When** the person opens its page on the phone
- **Then** its steps show locked without Move to tomorrow, Mark done or Focus

### Requirement: Focus is offered only for a timed open task

```meta
type: requirement
tests: [seam:dotnet:Backlog.Mobile.UI.UnitTests.TaskScreenTests.An_untimed_task]
```

The system SHALL offer Focus on the phone only for a task with an agenda time today that is not yet ticked off.

#### Scenario: An untimed task

- **Given** an untimed task in today's My Day
- **When** the person opens it from Today
- **Then** its own page opens with no Focus on this

## Linked tasks

```meta
type: requirements
related: [.devbook/domain/work/features.task.md#linked-tasks, .devbook/domain/work/domain.md#connected-target, .devbook/domain/work/domain.md#source-state, .devbook/architecture/adr/0096-entry-text-import-and-the-roadmap.md]
```

> ADR 0096 §14 and §18 say why the map and the repository are per target, and §15 says when a deleted task is restored.

### Requirement: A target's repository files its unfiled tasks

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.LinkedTasks.SyncLinkedTasksTests.A_GitHub_repository_with_another_repository_set, seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.LinkedTasks.SyncLinkedTasksTests.A_spec_manager_product_with_a_repository, seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.LinkedTasks.SyncLinkedTasksTests.A_task_brought_in_before_the_repository_was_set]
```

The sync SHALL file a target's new linked tasks, and its tasks filed under no repository, under the repository set on that target.

#### Scenario: A GitHub repository with another repository set

- **Given** the connected GitHub repository `JSdotNet/Backlog-issues` with the repository `JSdotNet/Backlog` set
- **And** a new issue in it
- **When** the sync runs
- **Then** the issue's task is filed under `JSdotNet/Backlog`

#### Scenario: A spec-manager product with a repository

- **Given** a connected spec-manager product with the repository `JSdotNet/Backlog` set
- **And** a new item in the product
- **When** the sync runs
- **Then** the item's task is filed under `JSdotNet/Backlog`

#### Scenario: A task brought in before the repository was set

- **Given** a linked task of a spec-manager product, filed under no repository
- **And** the person then sets the repository `JSdotNet/Backlog` on the product
- **When** the sync runs
- **Then** the task is filed under `JSdotNet/Backlog`

### Requirement: A task already filed keeps its repository

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.LinkedTasks.SyncLinkedTasksTests.The_person_filed_the_task_elsewhere]
```

The sync SHALL leave a linked task that is filed under a repository under that repository, whatever repository its target names.

#### Scenario: The person filed the task elsewhere

- **Given** a linked task the person filed under `JSdotNet/Website`
- **And** its target has the repository `JSdotNet/Backlog` set
- **When** the sync runs
- **Then** the task is still filed under `JSdotNet/Website`

### Requirement: Without a repository the target decides

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.LinkedTasks.LinkedTaskFilingByTargetTests.A_GitHub_repository, seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.LinkedTasks.LinkedTaskFilingByTargetTests.A_spec_manager_product]
```

The sync SHALL file the linked tasks of a target with no repository set under the target itself when the target is a repository, and under no repository otherwise.

#### Scenario: A GitHub repository

- **Given** the connected GitHub repository `JSdotNet/Backlog` with no repository set
- **And** a new issue in it
- **When** the sync runs
- **Then** the issue's task is filed under `JSdotNet/Backlog`

#### Scenario: A spec-manager product

- **Given** a connected spec-manager product with no repository set
- **And** a new item in it
- **When** the sync runs
- **Then** the item's task is filed under no repository

### Requirement: A mapped status name gives its mapped status

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.LinkedTasks.SyncLinkedTasksTests.A_refined_item_on_a_product_with_no_work_status]
```

The sync SHALL give a linked task the task status its target's status map holds for the item's source status name, compared without regard to case.

#### Scenario: A refined item on a product with no work status

- **Given** a spec-manager product whose status "Verfijnd" normalises to `Active`
- **And** its status map gives "verfijnd" the status Ready
- **When** the sync brings in a new item in "Verfijnd"
- **Then** the item's task is Ready, not In progress

### Requirement: An unmapped status name takes the fixed map

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.LinkedTasks.SyncLinkedTasksTests.A_status_the_person_left_on_Default]
```

The sync SHALL give a linked task whose source status name its target's status map does not hold the status the fixed map gives the item's normalised state.

#### Scenario: A status the person left on Default

- **Given** a spec-manager product whose status map holds "Verfijnd" only
- **And** its status "In ontwikkeling" normalises to `Active`
- **When** the sync brings in a new item in "In ontwikkeling"
- **Then** the item's task is In progress

### Requirement: A dropped item is archived whatever the map holds

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.LinkedTasks.SyncLinkedTasksTests.An_archived_item_keeps_its_last_status_name]
```

The sync SHALL archive the task of a dropped item, whatever its target's status map holds for the item's source status name.

#### Scenario: An archived item keeps its last status name

- **Given** a linked task whose target's status map gives "Verfijnd" the status Ready
- **And** the item is archived at the source while still named "Verfijnd"
- **When** the sync runs
- **Then** the task is Archived

### Requirement: A move the map tells apart moves the task

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.LinkedTasks.SyncLinkedTasksTests.From_refined_to_in_development]
```

The sync SHALL move a linked task when its item moves between two source statuses that its target's status map resolves to different task statuses, even when both normalise to the same state.

#### Scenario: From refined to in development

- **Given** a Ready linked task whose item is in "Verfijnd"
- **And** its status map maps "Verfijnd" to Ready and not "In ontwikkeling"
- **And** both statuses normalise to `Active`
- **When** the item moves to "In ontwikkeling" and the sync runs
- **Then** the task is In progress

### Requirement: An edit to the status map moves no task

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.LinkedTasks.SyncLinkedTasksTests.Mapping_a_status_that_tasks_are_already_in]
```

The sync SHALL leave the status of a linked task whose item has not moved at the source as it is after the person edits its target's status map.

#### Scenario: Mapping a status that tasks are already in

- **Given** an In progress linked task whose item is in "Verfijnd"
- **And** the person maps "Verfijnd" to Ready
- **When** the sync runs and the item has not moved
- **Then** the task is still In progress

### Requirement: A Done the map gives follows the source

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.LinkedTasks.SyncLinkedTasksTests.A_status_mapped_to_Done_then_reopened]
```

The sync SHALL treat a Done that its target's status map gives as the source's Done, so the task is not flagged as finished locally and follows its item's next move at the source.

#### Scenario: A status mapped to Done, then reopened

- **Given** a linked task Done because its status map gives "Opgeleverd" the status Done
- **When** the item moves back to "In ontwikkeling" and the sync runs
- **Then** the task is In progress and carries no done-locally flag

### Requirement: A task finished here stays Done

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.LinkedTasks.SyncLinkedTasksTests.Finished_here_while_the_item_is_refined]
```

The sync SHALL leave a linked task the person finished here Done, flagging it done here and open at the source, while its target's status map gives its item's source status anything but Done.

#### Scenario: Finished here while the item is refined

- **Given** a linked task whose status map gives "Verfijnd" the status Ready
- **And** its item is in "Verfijnd" and the person marks the task Done
- **When** the sync runs
- **Then** the task is still Done
- **And** it is flagged done here, open at the source

### Requirement: A deleted linked task is never made again

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.LinkedTasks.SyncLinkedTasksTests.A_deleted_linked_task_is_never_made_again, seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.LinkedTasks.DeleteDisconnectedLinkedTasksTests.A_task_brought_back_and_then_deleted_on_its_own_stays_deleted]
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
tests: [seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.LinkedTasks.DeleteDisconnectedLinkedTasksTests.Connecting_the_source_again_brings_the_deleted_tasks_back, seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.LinkedTasks.SyncLinkedTasksTests.A_linked_task_deleted_with_its_source_is_restored_and_follows_the_source_again, seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.LinkedTasks.SyncLinkedTasksTests.A_linked_task_deleted_with_its_source_is_restored_past_the_first_sync_cutoff]
```

A sync of a connected target SHALL restore each task that Delete tasks deleted with that target and whose item it fetches, and SHALL update it from the item.

#### Scenario: The target is connected again

- **Given** a disconnected GitHub repository whose tasks Delete tasks deleted
- **And** its issues are still open
- **When** the person connects the repository again and it syncs
- **Then** each of those tasks is live again and follows its issue
- **And** each is counted as restored

#### Scenario: The item is older than the first sync's cut-off

- **Given** a task deleted with its source whose item has not changed for longer than the first sync skips
- **When** the target is connected again and syncs for the first time
- **Then** the task is restored

### Requirement: Restore deleted tasks restores every deleted task of the target

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.LinkedTasks.RestoreDeletedLinkedTasksTests, seam:dotnet:Backlog.Desktop.UI.UnitTests.TaskConnectorSettingsTests.Confirming_restores_the_tasks_says_how_many_and_takes_the_offer_away, seam:dotnet:Backlog.Desktop.UI.UnitTests.TaskConnectorSettingsTests.Cancelling_the_restore_confirmation_restores_nothing]
```

After the person confirms, Restore deleted tasks SHALL restore every deleted linked task of one connected target, the tasks deleted one by one included, and no other task.

#### Scenario: The person restores a target's deleted tasks

- **Given** a product with three deleted tasks, one deleted on its own
- **And** a deleted task of another product
- **When** the person confirms Restore deleted tasks on the product's card
- **Then** the three tasks are live again
- **And** the other product's task stays deleted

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
tests: seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.LinkedTasks.SyncLinkedTasksTests.The_source_overwrites_the_title_the_state_and_the_assignee
```

Each sync SHALL set a linked task's assignee to the one the source names.

#### Scenario: The issue is assigned

- **Given** a linked task whose issue has no assignee
- **When** the issue is assigned to Job and the target syncs
- **Then** the linked task names Job as its assignee

### Requirement: The title follows the source until the person renames it

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.LinkedTasks.SyncLinkedTasksTests.The_source_overwrites_the_title_the_state_and_the_assignee, seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.LinkedTasks.SyncLinkedTasksTests.A_title_renamed_locally_survives_a_changed_source_title, seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.LinkedTasks.SyncLinkedTasksTests.A_target_whose_title_does_not_follow_the_source_keeps_the_local_title]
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
tests: [seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.LinkedTasks.SyncLinkedTasksTests.A_state_change_at_the_source_moves_a_task_the_person_had_moved, seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.LinkedTasks.SyncLinkedTasksTests.A_task_the_person_started_stays_started_while_the_source_still_says_open]
```

A sync SHALL move a linked task's status to the one its item's source status gives through the status map or [Source State](domain.md#source-state) only when the item moved since the last sync.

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
tests: [seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.LinkedTasks.SyncLinkedTasksTests.The_walk_is_the_shortest_path_along_the_lifecycle, seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.LinkedTasks.SyncLinkedTasksTests.A_closed_item_walks_its_ready_task_to_done_and_ticks_it_without_a_start]
```

A sync SHALL reach a linked task's new status along the shortest path of the [Task lifecycle](domain.task.md#task)'s own edges, without stamping a start for a status it only passes through.

#### Scenario: A ready task's issue is closed

- **Given** a `ready` linked task with no start date
- **When** its issue is closed and the target syncs
- **Then** the task is `done` and ticked off, having passed through `in_progress`
- **And** it still has no start date

### Requirement: What arrives with an item is copied once

```meta
type: requirement
tests: seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.LinkedTasks.SyncLinkedTasksTests.The_body_labels_effort_and_due_date_are_copied_once
```

The system SHALL copy an item's body, labels, effort and due date onto its linked task when the task is created, and SHALL NOT change them on later syncs.

#### Scenario: The source rewrites the body

- **Given** a linked task whose body the person added notes to
- **When** the issue's body, labels, effort and due date change and the target syncs
- **Then** the task keeps its body with the notes
- **And** it keeps its first labels, effort and due date

### Requirement: Two devices make one task for one item

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.LinkedTasks.SyncLinkedTasksTests.Two_devices_syncing_the_same_items_make_the_same_tasks, unit:dotnet:Backlog.Modules.Work.UnitTests.Tasks.LinkedTasks.LinkedTaskIdsTests.The_same_item_always_gives_the_same_id]
```

The system SHALL give the linked task for one item the same id on every device that syncs the item, so the person's devices hold one task for it.

#### Scenario: Both machines sync the same repository

- **Given** two paired devices that both connected the same repository
- **When** both sync it
- **Then** each issue is one task on both devices

### Requirement: An item that leaves the source archives its task

```meta
type: requirement
tests: seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.LinkedTasks.SyncLinkedTasksTests.A_vanished_item_archives_and_flags_its_task_and_does_not_delete_it
```

A sync SHALL archive and flag the linked task of an item the source no longer returns, and SHALL NOT delete it.

#### Scenario: The issue is gone

- **Given** a `ready` linked task whose issue no longer appears at the source
- **When** the target syncs
- **Then** the task is `archived` and flagged as gone from the source
- **And** it is still in the backlog

### Requirement: Only the first plan label files the task

```meta
type: requirement
related: [.devbook/domain/work/domain.md#source-label]
tests: seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.LinkedTasks.SyncLinkedTasksTests.Only_the_first_plan_label_becomes_the_plan_tag_and_the_task_is_flagged
```

A sync SHALL make only an item's first `+` label the linked task's plan tag, and SHALL flag the task when the item carries more than one.

#### Scenario: An issue carries two plan labels

- **Given** an issue labelled `+alpha`, `bug` and `+beta`
- **When** the target syncs
- **Then** the linked task carries the tags `+alpha` and `bug`
- **And** it is flagged for several plan labels

### Requirement: A sync never creates a Roadmap Item

```meta
type: requirement
related: [.devbook/domain/work/domain.plan.md#roadmap-tag, .devbook/architecture/adr/0096-entry-text-import-and-the-roadmap.md]
tests: [seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.LinkedTasks.SyncLinkedTasksTests.The_sync_is_given_nothing_that_can_create_a_roadmap_item, seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.LinkedTasks.SyncLinkedTasksTests.A_plan_label_files_the_task_under_its_plan_and_a_task_without_one_under_none]
```

A sync SHALL file a linked task under the plan its plan label names, and SHALL NOT create a Roadmap Item for that plan.

#### Scenario: A plan label names a plan the roadmap does not have

- **Given** no Roadmap Item tagged `offline-sync`
- **When** an issue labelled `+Offline Sync` syncs
- **Then** its linked task is filed under `+offline-sync`
- **And** the roadmap still has no item for it

### Requirement: A failed sync writes nothing and says why

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.LinkedTasks.LinkedTaskSyncFailureCardTests.The_source_cannot_be_reached]
```

The system SHALL write nothing from a failed sync of a connected target, and show on its card why and when it failed until a later sync succeeds.

#### Scenario: The source cannot be reached

- **Given** a connected target whose source does not answer
- **When** its sync runs
- **Then** no task changes and the card says why the sync failed and when

### Requirement: A target connected again keeps its tasks from Delete tasks

```meta
type: requirement
related: [.devbook/domain/work/features.task.md#deleting-the-tasks-of-a-disconnected-source]
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.TaskConnectorSettingsTests.Reconnected_while_the_dialog_is_open]
```

The system SHALL delete none of a disconnected source's tasks when its target was connected again before the person confirmed Delete tasks.

#### Scenario: Reconnected while the dialog is open

- **Given** the confirmation of Delete tasks open for a disconnected source
- **When** the target is connected again before the person confirms
- **Then** no task is deleted

### Requirement: The blocked mark follows the source's moves

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.LinkedTasks.SyncLinkedTasksTests.An_item_blocked_at_the_source_is_created_blocked_today_with_its_reason, seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.LinkedTasks.SyncLinkedTasksTests.An_item_the_source_blocks_marks_its_task_blocked_on_the_day_of_the_move, seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.LinkedTasks.SyncLinkedTasksTests.An_item_the_source_unblocks_unblocks_its_task_and_drops_the_reason, seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.LinkedTasks.SyncLinkedTasksTests.A_blocked_mark_the_person_changed_stands_while_the_source_does_not_move]
```

A sync SHALL mark a linked task blocked, or clear the mark, only when its item arrives blocked or was blocked or unblocked at the source since the last sync.

#### Scenario: An item the source blocks marks its task blocked on the day of the move

- **Given** a linked task that is not blocked
- **When** the source blocks its item with the reason "Impeded" and the sync runs
- **Then** the task is marked blocked from today
- **And** it names the reason "Impeded"

#### Scenario: An item the source unblocks unblocks its task and drops the reason

- **Given** a linked task the source blocked
- **When** the source unblocks its item and the sync runs
- **Then** the task is no longer blocked and names no reason

#### Scenario: A blocked mark the person changed stands while the source does not move

- **Given** a linked task the source blocked
- **And** the person cleared its mark
- **When** the sync runs with the item still blocked
- **Then** the task stays unblocked

### Requirement: A task already blocked keeps its day

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.LinkedTasks.SyncLinkedTasksTests.A_task_the_person_marked_blocked_keeps_its_day_when_the_source_blocks_it_too]
```

A sync SHALL keep the day a person marked a linked task blocked when the source blocks its item as well.

#### Scenario: A task the person marked blocked keeps its day when the source blocks it too

- **Given** a linked task the person marked blocked three days ago
- **When** the source blocks its item and the sync runs
- **Then** the task is still blocked from three days ago

### Requirement: The source's devbook references are only added

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.LinkedTasks.SyncLinkedTasksTests.An_items_references_become_its_tasks_devbook_references_and_one_naming_no_page_is_skipped, seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.LinkedTasks.SyncLinkedTasksTests.The_sources_references_are_added_to_the_tasks_and_never_removed, seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.LinkedTasks.SyncLinkedTasksTests.A_reference_the_person_removed_returns_while_the_source_names_it]
```

A sync SHALL add each devbook page or chapter its item names to the linked task's references, and SHALL NOT remove any.

#### Scenario: The sources references are added to the tasks and never removed

- **Given** a linked task with one reference from the source and one the person added
- **When** the item names a different page and the sync runs
- **Then** the task holds all three

#### Scenario: An items references become its tasks devbook references and one naming no page is skipped

- **Given** an item whose references hold "not a page"
- **When** the sync brings it in
- **Then** its task carries no reference for it

#### Scenario: A reference the person removed returns while the source names it

- **Given** a linked task whose item names a page
- **And** the person removed that reference from the task
- **When** the sync runs
- **Then** the task holds the reference again

### Requirement: A source dependency links two linked tasks

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.LinkedTasks.SyncLinkedTasksTests.Waits_on_becomes_a_dependency_when_both_ends_are_linked, seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.LinkedTasks.SyncLinkedTasksTests.A_waited_on_item_linked_later_becomes_a_dependency_then, seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.LinkedTasks.SyncLinkedTasksTests.A_waited_on_item_whose_task_the_person_deleted_is_not_a_dependency]
```

A sync SHALL make a linked task wait on the task of each item its own item waits on, once both tasks exist.

#### Scenario: Waits on becomes a dependency when both ends are linked

- **Given** two linked tasks
- **When** the first one's item waits on the second one's and the sync runs
- **Then** the first task waits on the second

#### Scenario: A waited on item linked later becomes a dependency then

- **Given** a linked task whose item waits on an item with no task
- **When** a later sync brings that item in
- **Then** the first task waits on the new one

### Requirement: A sync removes only dependencies the source named

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.LinkedTasks.SyncLinkedTasksTests.A_waits_on_the_source_drops_is_removed_and_the_persons_own_dependency_stays]
```

A sync SHALL remove a linked task's dependency when the source no longer names it, and SHALL keep every dependency the source never named.

#### Scenario: A waits on the source drops is removed and the persons own dependency stays

- **Given** a linked task with one dependency from the source and one the person added
- **When** the source drops its own and the sync runs
- **Then** the task keeps only the one the person added

### Requirement: A write-back refusal stays until it is settled

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.LinkedTasks.SyncLinkedTasksTests.A_write_back_refusal_is_kept_while_the_task_is_done_here_and_open_at_the_source, seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.LinkedTasks.SyncLinkedTasksTests.A_write_back_refusal_is_dropped_once_the_source_finishes_the_item, seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.LinkedTasks.SyncLinkedTasksTests.A_write_back_refusal_is_dropped_once_the_task_is_no_longer_done, seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.LinkedTasks.CompleteLinkedTaskTests.A_later_success_clears_an_earlier_refusal, seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.LinkedTasks.SaveTaskFromTextWriteBackTests.Reopening_a_task_clears_the_refusal_it_carried]
```

When the source refuses to finish a linked task's item, the system SHALL keep the refusal on the task until a later attempt succeeds, the task is no longer done here, or the source finishes the item.

#### Scenario: A write back refusal is kept while the task is done here and open at the source

- **Given** a task done here whose item the source refused to finish
- **When** the sync finds the item still open
- **Then** the task keeps the refusal

#### Scenario: Reopening a task clears the refusal it carried

- **Given** a done task that carries a refusal
- **When** the person reopens it
- **Then** the refusal is gone

### Requirement: A finished item ticks its task off on the source's day

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.LinkedTasks.SyncLinkedTasksTests.A_closed_item_is_ticked_off_on_the_local_day_the_source_finished_it, seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.LinkedTasks.SyncLinkedTasksTests.A_closed_item_without_a_finish_day_is_ticked_off_today]
```

When a sync moves a task that is not ticked off to Done, it SHALL tick it off on the source's finish day in the person's time zone, or on today when the source names none.

#### Scenario: A closed item is ticked off on the local day the source finished it

- **Given** an item the source finished on Monday
- **When** the sync runs on Wednesday
- **Then** its task is completed on Monday

#### Scenario: A closed item without a finish day is ticked off today

- **Given** an item the source finished without saying when
- **When** the sync runs on Wednesday
- **Then** its task is completed on Wednesday

## Projection

```meta
type: requirements
related: [.devbook/domain/work/features.task.md#projection]
```

> Moving an entry to Done when its pull request merges ships. The policies that open and close a task's artifacts are not built, so they make no requirement here yet.

### Requirement: A merge moves a prompt entry to Done once

```meta
type: requirement
related: [.devbook/domain/work/features.task.md#issue-projection-and-state-read-back, .devbook/architecture/adr/0102-the-repository-registry-accounts-credentials-archive-renames-and-pull-requests.md#11-every-reader-goes-through-a-port-of-its-own]
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.GitHubPushFlowTests.A_merge_into_the_default_branch, seam:dotnet:Backlog.Desktop.UI.UnitTests.GitHubPushFlowTests.A_task_entry]
```

The system SHALL move a prompt entry to Done once per merge of its linked pull request into the repository's default branch or a plan branch, where its lifecycle allows the move.

#### Scenario: A merge into the default branch

- **Given** an in-progress prompt entry linked to an open pull request
- **When** the pull request merges into the default branch
- **Then** the entry moves to Done

#### Scenario: A task entry

- **Given** an in-progress task entry linked to an open pull request
- **When** the pull request merges into the default branch
- **Then** the entry keeps its status

## Sub-items and steps

```meta
type: requirements
related: [.devbook/domain/work/features.task.md#sub-items-and-steps]
```

### Requirement: A step is written in the task's body

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.TasksDetailPaneTests.The_markdown_block_writes_the_whole_body_and_leaves_the_metadata_line_alone, integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.TasksDetailPaneTests.The_body_is_the_markdown_editor_alone, e2e:dotnet:Backlog.EndToEndTests.ConferenceDayTests]
```

On the desktop, the system SHALL read each `##` chapter written in a task's body as one of its steps, so a step is added, renamed, reordered, ticked and removed by editing that text.

#### Scenario: A step is typed into the body

Proved by: scenarios.task.md#the-new-entry-gets-its-first-step

### Requirement: A view token on the line survives a save

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.EntryViewPreferenceRoundTripTests.An_entry_that_prefers_the_markdown_block_still_prefers_it_after_a_reload, integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.EntryViewPreferenceRoundTripTests.An_entry_with_no_preference_is_not_given_one_by_being_saved, integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.TasksDetailPaneTests.The_body_is_the_markdown_editor_alone]
```

The system SHALL keep a `view:` token found on a task's metadata line, as written, through every save of the task's text and every reload, and write none onto a task that carries none.

#### Scenario: A task carrying view:notes is saved

- **Given** a task with steps whose metadata line carries `view:notes`
- **When** the task's text is saved and the backlog is opened again
- **Then** its metadata line still carries `view:notes`
- **And** its body opens in the Markdown editor as every task's does

#### Scenario: A task with no token is saved

- **Given** a task whose metadata line carries no `view:` token
- **When** the task's text is saved and the backlog is opened again
- **Then** its metadata line still carries none

### Requirement: A comment cannot change a task's steps

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.Mcp.TrackerToolsTests.A_comment_that_would_restructure_the_entry_is_refused, seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.Mcp.TrackerToolsTests.A_comment_may_run_to_several_lines_of_prose]
```

The system SHALL refuse a comment in which any line reads as a heading, a checklist item or a code fence, and write nothing.

#### Scenario: A comment that would restructure the entry is refused

- **Given** a task with one step
- **When** an agent comments "Picked this up." with "- [ ] Injected step" on the next line
- **Then** the comment is refused as `comment.not_prose`, naming that line
- **And** the task is unchanged

#### Scenario: A comment may run to several lines of prose

- **Given** a task with one step
- **When** an agent comments two lines of prose, one naming `#deploy`
- **Then** the comment is added whole
- **And** the task still has one step

## Recurring tasks

```meta
type: requirements
related: [.devbook/domain/work/features.task.md#recurring-tasks, .devbook/domain/work/domain.md#occurrence-spawning]
```

### Requirement: The tick spawns the next occurrence

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.RecurringTaskTests.Reaching_Done_spawns_nothing_until_the_entry_is_ticked, integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.RecurrenceSuccessorInListTests.Reaching_Done_spawns_nothing_until_the_entry_is_ticked]
```

The system SHALL create the next occurrence of a repeating task when a save ticks it off, and not when its status reaches `done`.

#### Scenario: Done but not ticked

- **Given** a weekly task falling due on 21 August
- **When** its status is set to `done` and nobody ticks it
- **Then** no next occurrence exists

#### Scenario: Ticked after reaching done

- **Given** that task at `done` and unticked
- **When** the person ticks it off
- **Then** one new task exists, falling due on 28 August
- **And** the ticked task stays `done`

### Requirement: A task that arrives ticked spawns nothing

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.RecurringTaskTests.An_entry_typed_in_as_already_done_spawns_nothing, seam:dotnet:Backlog.Modules.Sync.Adapters.UnitTests.TaskReplicaMergeRecurrenceTests.A_task_that_arrives_already_ticked_spawns_nothing]
```

The system SHALL create no next occurrence for a repeating task that is created already ticked, or that a pull brings to a device for the first time already ticked.

#### Scenario: A pulled task the desktop has never seen

- **Given** a desktop that has never held a weekly task
- **When** a pull brings it in already ticked off
- **Then** the desktop holds that task and no next occurrence of it

### Requirement: A deleted successor is not spawned again

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.RecurringTaskTests.The_person_stops_a_repeat]
```

The system SHALL create no next occurrence for a ticked occurrence whose successor the person deleted.

#### Scenario: The person stops a repeat

- **Given** a weekly task whose next occurrence the person deleted
- **When** the person unticks the weekly task and ticks it off again
- **Then** no next occurrence comes back

### Requirement: Unticking leaves the successor in place

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Sync.Adapters.UnitTests.TaskReplicaMergeRecurrenceTests.An_untick_after_the_spawn_leaves_the_successor_in_place, seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.RecurringTaskTests.Unticking_and_ticking_again_keeps_the_one_successor]
```

The system SHALL keep the next occurrence of a repeating task when the occurrence it followed is unticked, on the desktop or through a pull.

#### Scenario: Unticked on the desktop

- **Given** a weekly task the person ticked off, which now has its next occurrence
- **When** the person unticks it
- **Then** the next occurrence is still in the backlog

## Plans view

```meta
type: requirements
related: [.devbook/domain/work/features.task.md#plans-view, .devbook/architecture/adr/0097-goals-and-impediments-replace-sprints.md]
```

> Local ADR 0097 decides these requirements.

### Requirement: The rail opens on Now, across plans

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.PlanRailTests.The_list_always_draws_the_rail_with_no_switch_and_opens_on_Now_across_plans, integration:dotnet:Backlog.Desktop.UI.UnitTests.HomeWorkspaceSurfaceTests.The_list_opens_on_the_rail_with_Now_across_plans_whatever_grouping_was_stored, integration:dotnet:Backlog.Desktop.UI.UnitTests.ShellTasksViewPreferencesTests.A_stored_list_grouping_is_read_without_error_and_dropped_at_the_next_write, integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.PlanRailTests.On_a_narrow_column_the_rail_folds_into_the_Filter_menu]
```

The Tasks list SHALL open with Now, across plans selected on the plan rail, shown beside the list in a column wider than 48rem and in the filter bar's Plan menu otherwise, with no switch that takes it away.

#### Scenario: Opening Tasks

- **Given** a window with a wide Tasks list in the List layout
- **When** the person opens Tasks
- **Then** the plan rail is shown with Now, across plans selected
- **And** no Plans or Flat switch is offered

#### Scenario: A narrow list column

- **Given** the plan rail is shown beside the list
- **When** the list column narrows to 48rem
- **Then** the rail is gone from beside the list
- **And** the filter bar's Plan menu holds it with Now, across plans selected

#### Scenario: A stored Flat choice

- **Given** a window whose stored layout choice is Flat, saved before the switch was retired
- **When** the app is restarted and the window opens Tasks
- **Then** the plan rail is shown with Now, across plans selected
- **And** no error is raised

### Requirement: The plan rail lists each plan with its progress and run state

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.PlanRailTests.Each_plan_carries_its_done_and_total_a_progress_line_and_its_run_state_as_coloured_text, integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.PlanRailTests.The_rail_lists_Now_each_plan_and_Without_plan_in_order_with_their_counts]
```

The plan rail SHALL list, in order, Now, across plans, each plan with a progress line, its done and total counts and its run state as text, and Without plan with its count, and no My Day item.

#### Scenario: Plans in view

- **Given** `+zero-trust-auth` running with 8 of 24 done
- **And** `+gtd-para` queued second and 172 unplanned open entries
- **When** the person opens Tasks
- **Then** `zero-trust-auth` reads "8/24" and "Running"
- **And** `gtd-para` reads "Queued 2nd"
- **And** Without plan reads "172"
- **And** no My Day item shows

### Requirement: A plan says what waits on the person and what can be queued

```meta
type: requirement
related: [.devbook/domain/sessions/requirements.md#requirement-the-first-plan-entry-state-that-holds-wins]
tests: [integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.PlanArrangementTests.A_manual_task_and_a_ready_prompt, integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.PlanArrangementTests.Work_the_person_cannot_do_yet, integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.PlanArrangementTests.A_plan_says_what_waits_on_the_person_and_what_can_be_queued]
```

The plan rail SHALL show on each plan how many of its open entries the person can act on now, and how many are ready for a session while the plan is not queued, each left out at zero.

#### Scenario: A manual task and a ready prompt

- **Given** `+finance-setup` is not queued
- **And** it holds one ready task and two ready prompts that wait on nothing
- **When** the person opens Tasks
- **Then** `finance-setup` reads "1 for you" and "2 to queue"

#### Scenario: Work the person cannot do yet

- **Given** the only open entry of `+finance-setup` is a draft task
- **When** the person opens Tasks
- **Then** `finance-setup` reads neither "for you" nor "to queue"

### Requirement: The person orders the plans on the rail

```meta
type: requirement
related: [.devbook/architecture/adr/0098-the-desktop-shell-stack-view-switch-and-windows.md]
tests: [integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.PlanArrangementTests.Moving_a_plan_from_the_keyboard, integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.PlanArrangementTests.Dragging_a_plan_shows_where_it_lands_and_keeps_it_only_on_a_drop, integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.PlanArrangementTests.Selecting_a_plan, integration:dotnet:Backlog.Desktop.UI.UnitTests.ShellTasksViewPreferencesTests.The_arranged_plans_are_read_back_at_the_next_start_and_none_arranged_writes_no_key]
```

The plan rail SHALL list its plans in the order the person gave them on this device, by pointer, keyboard or menu, with a plan never placed after the placed ones by name.

#### Scenario: Moving a plan from the keyboard

- **Given** the rail lists `alpha`, `beta` and `gamma`
- **When** the person presses Alt+Up on `gamma`
- **Then** the rail lists `alpha`, `gamma` and `beta`

#### Scenario: Selecting a plan

- **Given** the rail lists `alpha`, `beta` and `gamma`
- **When** the person selects `gamma`
- **Then** `gamma` is still listed last

### Requirement: A plan for later is listed at the bottom

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.PlanArrangementTests.Marking_a_plan_for_later, integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.PlanArrangementTests.Bringing_a_plan_back, integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.PlanArrangementTests.Dragging_a_plan_shows_where_it_lands_and_keeps_it_only_on_a_drop]
```

The plan rail SHALL list the plans the person marked for later under a Later heading, below every other plan and above Without plan, until the person brings them back.

#### Scenario: Marking a plan for later

- **Given** the rail lists `alpha`, `beta` and `gamma`
- **When** the person chooses Do later on `alpha`
- **Then** the rail lists `alpha` under Later, below `beta` and `gamma`

#### Scenario: Bringing a plan back

- **Given** `alpha` stood first when it was marked for later
- **When** the person chooses Bring back from later on it
- **Then** `alpha` stands first again

### Requirement: Pressing the selected rail item again shows every entry

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.PlanRailTests.One_rail_item_at_a_time_a_plan_lets_go_of_Without_plan_and_Without_plan_of_the_plan, integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.PlanRailTests.Selecting_a_plan_lists_that_plan_and_selecting_it_again_lets_go]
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
tests: [integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.PlanSectionsTests.The_selected_plan_groups_its_entries_into_Now_Next_and_Later, unit:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.PlanSectionsTests.The_unlock_line_names_only_waiting_entries_one_landing_away, integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.PlanSectionsTests.The_selected_plan_stands_alone_and_the_rail_still_lists_the_other_plans_and_Without_plan]
```

The Plans view SHALL show only the selected plan in the main column: its entries in a session under Now, its ready ones under Next, and under Later a waiting line naming what unlocks next and a done line.

#### Scenario: A plan mid-run

- **Given** `+zero-trust-auth` with three entries in a session and three ready
- **When** the person selects it on the rail
- **Then** Now lists the three in a session with their stages
- **And** Next lists the three ready ones

#### Scenario: The Later lines of a plan mid-run

- **Given** `+zero-trust-auth` with eight done and ten waiting, #20 on #14 and #17
- **When** the person selects it on the rail
- **Then** Later reads "10 waiting — next to unlock: #20 when #14 and #17 land"
- **And** a second line reads "8 done"

#### Scenario: The other plans stay on the rail

- **Given** the plans `+zero-trust-auth` and `+gtd-para`
- **And** open entries that carry no plan
- **When** the person selects `zero-trust-auth` on the rail
- **Then** the main column holds no line for `gtd-para` and no unplanned entry
- **And** `gtd-para` and Without plan are still listed on the rail

### Requirement: The list controls stay above every rail view

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.PlanRailTests.The_list_controls_New_entry_and_Import_stay_in_every_rail_view, integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.FlatListTests.A_filter_narrows_the_selected_plan_and_the_plan_stays_selected]
```

The Tasks list SHALL show the status tabs, the quick views, the Type, Source and `#tag` filters, the sort and Select → new plan above the list whatever rail item is selected, and with none selected.

#### Scenario: A plan selected

- **Given** `zero-trust-auth` is selected on the rail
- **When** the person looks above the list
- **Then** the status tabs, the quick views, the Type, Source and `#tag` filters, the sort and Select → new plan are offered

#### Scenario: A filter narrows the selected plan

- **Given** `zero-trust-auth` is selected on the rail and holds a prompt and a task
- **When** the person filters on the Type prompt
- **Then** the main column holds the prompt and not the task
- **And** `zero-trust-auth` stays selected

### Requirement: Select starts a plan from any rail view

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.PlanSectionsTests.Select_new_plan_from_Without_plan_turns_selection_on_over_the_unplanned_entries, integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.FlatListTests.Select_new_plan_is_offered_with_a_plan_selected]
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

### Requirement: Plan rows and wave cards are picked in Select

```meta
type: requirement
related: [.devbook/domain/work/requirements.task.md#requirement-select-starts-a-plan-from-any-rail-view]
tests: [integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.PlanSectionsTests.With_Select_off_no_plan_row_or_wave_card_has_a_selection_box, integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.PlanSectionsTests.Picking_a_plan_row_adds_it_to_the_selection_and_picking_it_again_takes_it_out, integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.PlanSectionsTests.A_wave_cards_box_picks_its_entry_beside_the_card_button, integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.PlanSectionsTests.Select_all_ticks_every_plan_row_in_view_and_unticking_clears_them, integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.PlanSectionsTests.Escape_on_a_plan_rows_box_leaves_Select_and_lets_go_of_the_picked_rows]
```

While Select is on, each plan row and wave card the filters show SHALL carry a selection box that picks its one entry, with no Shift-range, and Escape SHALL leave Select.

#### Scenario: With Select off no plan row or wave card has a selection box

- **Given** `zero-trust-auth` is selected on the rail and Select is off
- **When** the person looks at its rows and wave cards
- **Then** none carries a selection box

#### Scenario: Picking a plan row adds it to the selection and picking it again takes it out

- **Given** `zero-trust-auth` is selected on the rail and Select is on
- **When** the person ticks a plan row's box twice
- **Then** the row's entry is in the selection after the first tick and out after the second

#### Scenario: A wave cards box picks its entry beside the card button

- **Given** `zero-trust-auth` opens in waves and Select is on
- **When** the person ticks a wave card's box
- **Then** the card's entry is picked without opening it

#### Scenario: Select all ticks every plan row in view and unticking clears them

- **Given** `zero-trust-auth` is selected on the rail with Select on
- **When** the person ticks Select all
- **Then** every plan row the filters show is picked

#### Scenario: Escape on a plan rows box leaves Select and lets go of the picked rows

- **Given** two plan rows are picked
- **When** the person presses Escape on a row's box
- **Then** Select is off with no row picked

### Requirement: The plan-view selection bar offers its own actions

```meta
type: requirement
related: [.devbook/domain/work/features.task.md#plans-view, .devbook/domain/work/requirements.task.md#bulk-editing]
tests: [integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.FlatListTests.Delete_closes_the_plan_views_selection_line_and_takes_the_picked_rows]
```

With selection started from Select → new plan, the selection bar SHALL offer Make a plan, Add to plan, Queue each, Status and Delete over the picked entries.

#### Scenario: Delete closes the plan views selection line and takes the picked rows

- **Given** Select → new plan is on with two rows picked
- **When** the person presses Delete on the selection bar
- **Then** both entries are gone and the selection bar closes

### Requirement: New entry joins the selected plan

```meta
type: requirement
related: [.devbook/domain/work/domain.plan.md#roadmap-tag]
tests: [integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.PlanRailTests.A_new_entry_made_with_a_plan_selected_carries_the_plans_tag, integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.PlanRailTests.A_new_entry_made_from_Without_plan_carries_no_plan]
```

The Tasks list SHALL offer New entry in every rail view, and a new entry made while a plan is selected SHALL carry that plan's `+tag`.

#### Scenario: A plan selected

Proved by: scenarios.task.md#a-new-entry-joins-the-plan

#### Scenario: Without plan selected

- **Given** Without plan is selected on the rail
- **When** the person makes a new entry from New entry
- **Then** the entry carries no plan tag and is listed under Without plan

### Requirement: Import is offered in every rail view

```meta
type: requirement
related: [.devbook/domain/work/features.task.md#import]
tests: [integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.PlanRailTests.The_list_controls_New_entry_and_Import_stay_in_every_rail_view]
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
tests: [integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.PlanSectionsTests.A_plan_row_wears_the_list_rows_status_pill_in_its_queue_states_colour, unit:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.PlanEntryStateTests.Each_state_wears_the_list_status_pill_colour_it_maps_to]
```

A plan's task row SHALL wear the list's status pill coloured done for Done and Landed, in progress for In plan session, ready for Ready and Queued with plan, blocked for Held for you, and draft otherwise.

#### Scenario: A done and a ready entry

- **Given** the selected plan holds a Done entry and a Ready entry
- **When** the person opens the done line and looks at both rows
- **Then** the Done row shows a green Done pill
- **And** the Ready row shows a Ready pill in the ready colour

### Requirement: A task row in a plan shows its latest pull request

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.PlanSectionsTests.A_plan_row_shows_its_latest_pull_request_and_the_rest_as_a_count_beside_the_row_button]
```

A task row in a plan SHALL show its latest pull request, merged or open, and a +n count of the others, as a list row does, and a plan's own line SHALL show none.

#### Scenario: An entry with three pull requests

- **Given** a plan entry linked to three pull requests, the latest of them #2158
- **When** the person views the plan
- **Then** the entry's row shows #2158 and "+2"
- **And** the plan's heading and rail row show no pull request

#### Scenario: An entry with no pull request

- **Given** a plan entry linked to no pull request
- **When** the person views the plan
- **Then** the entry's row shows no pull request link

### Requirement: A task row in a plan is checked off like any task

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.PlanSectionsTests.Ticking_a_plan_row_finishes_it_without_opening_it, integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.PlanSectionsTests.Unticking_a_finished_plan_row_reopens_it_without_opening_it]
```

A task row in a plan SHALL carry the check-off box a task without a plan carries, where ticking it finishes the entry, unticking a Done entry reopens it, and pressing it does not open the entry.

#### Scenario: Ticking a plan entry off

Proved by: scenarios.task.md#ticking-an-entry-off-finishes-it

#### Scenario: Unticking a done plan entry

Proved by: scenarios.task.md#unticking-a-done-entry-puts-it-back

### Requirement: Without plan lists the unplanned work

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.PlanRailTests.Without_plan_lists_only_the_open_entries_in_no_plan_and_pressing_it_again_shows_every_entry, integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.FlatListTests.Without_plan_lists_the_open_unplanned_entries_and_no_plan_entry_even_on_My_Day]
```

The Without plan rail item SHALL list the open entries that carry no plan tag, and no plan entry.

#### Scenario: A plan entry on My Day

- **Given** an open unplanned task, a `+zero-trust-auth` entry in today's My Day and a `+zero-trust-auth` entry not in it
- **When** the person selects Without plan
- **Then** the list holds the unplanned task and neither plan entry
- **And** Without plan's count reads "1"

### Requirement: A plan's waves follow its dependencies

```meta
type: requirement
related: [.devbook/domain/work/features.task.md#task-dependencies]
tests: [unit:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.PlanWavesTests.A_chain_puts_each_entry_one_wave_after_the_one_it_waits_on, unit:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.PlanWavesTests.An_entry_depending_across_waves_sits_after_its_latest_dependency, integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.PlanWavesTests.Opening_the_heading_shows_the_plan_alone_in_waves, integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.PlanWavesTests.List_shows_the_plan_as_rows_and_Plans_goes_back]
```

A plan's own view SHALL place each entry one wave after the latest wave of the plan entries it waits on, or in wave 1 when it waits on none, and name the run's plan branch.

#### Scenario: Three waves

- **Given** `+zero-trust-auth` where #1 waits on nothing
- **And** #9 waits on #1 and #14 on #9
- **When** the person opens the plan
- **Then** #1 is in wave 1, #9 in wave 2 and #14 in wave 3
- **And** the run line reads "Lands on plan/zero-trust-auth"

#### Scenario: The list instead of waves

- **Given** the plan's view shows its waves
- **When** the person presses List on the Waves / List toggle
- **Then** the plan's entries show as rows

### Requirement: A row keeps its status pill and ends in copy and queue

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.TasksSessionRequestTests.Hovering_a_row]
```

A Tasks list row SHALL show its status as the shared pill selector, keep every badge it carries, and end in a queue button and a copy button shown while hovered or focused.

#### Scenario: Hovering a row

- **Given** a Ready prompt entry with a plan badge and a tag badge, not hovered
- **When** the person hovers its row
- **Then** the row shows its "Ready" pill with both badges
- **And** it shows the copy button beside its queue button

### Requirement: The selected plan's heading carries its progress and its actions

```meta
type: requirement
```

The system SHALL head the selected plan with its name, a progress bar, how many are done and the points left, its plan branch, its run state, a Roadmap link, its copy and its queue toggle.

#### Scenario: Selecting a plan with work left

Proved by: scenarios.task.md#the-selected-plan-shows-its-work-left

## Manual ordering

```meta
type: requirements
related: [.devbook/domain/work/features.task.md#manual-ordering]
```

### Requirement: Unranked tasks fall back to recency

```meta
type: requirement
tests: integration:dotnet:Backlog.Modules.Work.UnitTests.Tasks.Storage.SqliteTaskRepositoryTests.Listing_puts_hand_ranked_tasks_first_and_falls_back_to_newest
```

The backlog SHALL list tasks by their hand-set rank, and tasks sharing a rank, which includes every task nobody ranked, newest first.

#### Scenario: Two ranked tasks and two unranked ones

- **Given** a task ranked 1 and a task ranked 2
- **And** two tasks nobody ranked, created a day apart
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
tests: [seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.SaveTaskFromTextPlanEntryTests.A_plan_entry_is_refused_rather_than_saved_as_a_task, seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.SaveTaskFromTextPlanEntryTests.An_update_is_refused_on_the_same_terms, seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.SaveTaskFromTextPlanEntryTests.The_refusal_names_import_as_the_way_in]
```

The system SHALL refuse to save entry text of the plan [Entry Kind](domain.md#entry-kind) as a task, whether creating or updating one, and SHALL name Import as the way to bring a plan in.

#### Scenario: A plan entry typed into the backlog

- **Given** entry text whose type word is `plan`
- **When** the person saves it as a task
- **Then** no task is stored
- **And** the refusal names Import

### Requirement: An entry's one plan tag is its plan when the document shares none

```meta
type: requirement
related: [.devbook/domain/work/features.task.md#re-importing-an-updated-plan, .devbook/domain/work/domain.task.md#task, .devbook/architecture/adr/0096-entry-text-import-and-the-roadmap.md]
tests: [seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.ImportPlanRoadmapIntakeTests.Reimporting_a_document_of_several_plans_replaces_each_plans_steps]
```

When no tag is shared by every task entry of an imported document, the system SHALL take each entry's plan id from its one `+` tag, and replace each such plan on its own on re-import.

#### Scenario: A document of two plans imported twice

- **Given** a document whose task entries carry `+site` or `+app`
- **And** no tag all of them share
- **When** the person imports it twice unchanged
- **Then** each step exists once, under the plan its `+` tag names

#### Scenario: A general tag every entry shares

- **Given** a document whose task entries all carry `#release` and no `+` tag
- **When** the person imports it
- **Then** `#release` is the plan id of every entry

### Requirement: An entry drafted from an inbox item arrives as a draft

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.SourceInboxIdTests.A_drafted_entry_stating_ready]
```

The system SHALL create the task of an entry drafted from an inbox item at draft, whatever status the entry's text states.

#### Scenario: A drafted entry stating ready

- **Given** an entry drafted from an inbox item whose text states ready
- **When** the plan is imported
- **Then** its task is at draft

### Requirement: A stated status is set directly

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.ImportPlanTests.A_step_finished_before_import]
```

The system SHALL create an imported task at the status its entry states, a settled one included, set directly rather than as a lifecycle step.

#### Scenario: A step finished before import

- **Given** an entry stating done
- **When** the plan is imported
- **Then** its task is born done

### Requirement: An entry stating no status arrives ready

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.ImportPlanTests.An_entry_with_no_status, seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.ImportPlanTests.A_held_entry_under_a_changed_id]
```

The system SHALL create the task of an entry that states no status, replaces no task of its plan and was not drafted from an inbox item, at ready.

#### Scenario: An entry with no status

- **Given** an entry with no status word
- **When** the plan is imported
- **Then** its task is at ready

#### Scenario: A held entry under a changed id

- **Given** a plan imported once with an entry held at draft
- **When** a new version lists it under another id with no status
- **Then** its task is at ready

### Requirement: An entry stating no type arrives as a task

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.ImportPlanTests.An_entry_with_no_type]
```

The system SHALL create the task of an entry that states no type as a plain task.

#### Scenario: An entry with no type

- **Given** an entry with no type word
- **When** the plan is imported
- **Then** its task has the type task

### Requirement: The plan's order becomes dependencies

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.ImportPlanTests.One_entry_after_another]
```

The system SHALL turn each order a plan declares between its entries into a task dependency between the tasks it creates, with each local entry reference resolved to the real task id.

#### Scenario: One entry after another

- **Given** entry 2 declared after entry 1
- **When** the plan is imported
- **Then** entry 2's task waits on entry 1's task

### Requirement: A plan's side steps land as sub-items ahead of their entry

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.ImportPlanTests.A_plugin_to_install_first]
```

The system SHALL write a plan's setup, devbook and manual steps as sub-items of the task they belong to, ordered ahead of the entry they gate.

#### Scenario: A plugin to install first

- **Given** an entry with a setup step to install a plugin
- **When** the plan is imported
- **Then** its task's first sub-item is that setup step

### Requirement: A reference across the two levels is unresolved

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.ImportPlanRoadmapIntakeTests.A_task_waiting_on_a_plan_entry]
```

The system SHALL report as unresolved a task entry that waits on a plan entry, and a plan entry that waits on a task entry.

#### Scenario: A task waiting on a plan entry

- **Given** a task entry after a plan entry of the same document
- **When** the document is imported
- **Then** the result reports that reference as unresolved

### Requirement: A refused roadmap half leaves the tasks written

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.ImportPlanAcrossRoadmapTests.Plans_waiting_on_each_other_in_a_circle]
```

The system SHALL keep the tasks an import wrote when the roadmap refuses the document's plan entries, and say so in the result.

#### Scenario: Plans waiting on each other in a circle

- **Given** a document whose two plan entries wait on each other and whose task entries are valid
- **When** it is imported
- **Then** the tasks are written and the result names the refused plans

### Requirement: Task entries are laid out on the roadmap only on request

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.ImportPlanRoadmapIntakeTests.Imported_without_asking]
```

The system SHALL lay a document of task entries alone out on the roadmap only when the person asks, as one item per plan tag the entries carry.

#### Scenario: Imported without asking

- **Given** a document of task entries under one plan tag
- **When** it is imported with the roadmap choice off
- **Then** no roadmap item is created

### Requirement: An unknown repository is registered before its task

```meta
type: requirement
related: [.devbook/domain/work/features.task.md#repository-resolution-on-import]
tests: [seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.ImportPlanTests.A_new_repository]
```

On any import but an agent's, the system SHALL register a repository name the registry has not seen, with what the plan states about it, before creating the task that names it.

#### Scenario: A new repository

- **Given** an entry naming a repository the registry has never seen
- **When** the plan is imported
- **Then** the registry holds that repository and the task targets it

### Requirement: The batch's target repository fills only the entries naming none

```meta
type: requirement
related: [.devbook/domain/work/features.task.md#repository-resolution-on-import]
tests: [seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.ImportPlanTests.A_mixed_batch]
```

The system SHALL give every entry that names no repository the import's target repository, set in the Import dialog or by an agent's call, and keep each entry's own repository where it names one.

#### Scenario: A mixed batch

- **Given** a target repository filled in and two entries, one naming its own repository
- **When** the plan is imported
- **Then** each entry keeps its own repository or takes the target

### Requirement: Re-import replaces the plan's unstarted tasks

```meta
type: requirement
related: [.devbook/domain/work/features.task.md#re-importing-an-updated-plan]
tests: [seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.ImportPlanTests.A_dropped_entry]
```

On any re-import but an agent's, the system SHALL delete the plan's draft and ready tasks, those the new version no longer describes included, and write the new version's entries in their place.

#### Scenario: A dropped entry

- **Given** a plan imported once with a ready entry the new version no longer lists
- **When** the new version is imported
- **Then** that task is gone

### Requirement: A replaced entry stating no status keeps its task's status

```meta
type: requirement
related: [.devbook/domain/work/features.task.md#re-importing-an-updated-plan]
tests: [seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.ImportPlanTests.A_held_entry_imported_again, seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.ImportPlanTests.A_held_entry_the_new_version_releases]
```

When a re-imported entry replaces an unstarted task of the same plan and id, states no status and was not drafted from an inbox item, the system SHALL create its task at the status of the task it replaces.

#### Scenario: A held entry imported again

- **Given** a plan imported once with an entry held at draft
- **When** a new version states no status for that entry
- **Then** its task is still at draft

#### Scenario: A held entry the new version releases

- **Given** a plan imported once with an entry held at draft
- **When** a new version states ready for that entry
- **Then** its task is at ready

### Requirement: Re-import updates a task under way

```meta
type: requirement
related: [.devbook/domain/work/features.task.md#re-importing-an-updated-plan]
tests: [seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.ImportPlanTests.New_instructions]
```

The system SHALL bring an in-progress task of a re-imported plan up to date from its entry, moving its status only when the new version restates one.

#### Scenario: New instructions

- **Given** an in-progress task whose entry has new instructions and no status
- **When** the new version is imported
- **Then** the task has the new instructions and is still in progress

### Requirement: Re-import leaves settled tasks alone

```meta
type: requirement
related: [.devbook/domain/work/features.task.md#re-importing-an-updated-plan]
tests: [seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.ImportPlanTests.A_restated_status_on_a_finished_task]
```

The system SHALL skip a re-imported entry whose task is done or archived, a restated status included.

#### Scenario: A restated status on a finished task

- **Given** a done task whose entry now states ready
- **When** the new version is imported
- **Then** the task is still done

### Requirement: Re-import touches only the plan's own tasks

```meta
type: requirement
related: [.devbook/domain/work/features.task.md#re-importing-an-updated-plan]
tests: [seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.ImportPlanTests.A_hand_tagged_task]
```

The system SHALL leave alone a task that carries a re-imported plan's tag but was not created by an import of that plan.

#### Scenario: A hand-tagged task

- **Given** a ready task tagged with the plan by hand
- **When** the new version is imported
- **Then** the task is unchanged

### Requirement: An agent's import updates a matched step in place

```meta
type: requirement
related: [.devbook/domain/work/features.task.md#re-importing-an-updated-plan, .devbook/architecture/adr/0096-entry-text-import-and-the-roadmap.md]
tests: [seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.ImportPlanInPlaceTests.A_ready_step_rewritten_by_an_agent, seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.ImportPlanInPlaceTests.The_same_plan_sent_twice]
```

When an agent's import matches an open task by plan id and `id:`, the system SHALL update that task in place, keeping its id, and its status, blocked mark, waiting-for and Devbook references where the entry states none.

#### Scenario: A ready step rewritten by an agent

- **Given** a plan imported once with a step at ready
- **When** an agent imports a version with a new title and body for that step
- **Then** the same task, under the same id, has the new title and body
- **And** it is still at ready

#### Scenario: The same plan sent twice

- **Given** a plan an agent imported
- **When** the agent imports the same document again
- **Then** the plan has the same tasks under the same ids
- **And** no task is archived

### Requirement: An agent's import archives the steps it drops

```meta
type: requirement
related: [.devbook/domain/work/features.task.md#re-importing-an-updated-plan, .devbook/architecture/adr/0096-entry-text-import-and-the-roadmap.md]
tests: [seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.ImportPlanInPlaceTests.A_step_the_new_version_drops, seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.ImportPlanInPlaceTests.A_linked_task_carrying_the_plan_tag]
```

When an agent imports a new version of a plan, the system SHALL archive, and never delete, each of its unticked draft or ready tasks that an import created and whose `id:` the version does not list.

#### Scenario: A step the new version drops

- **Given** a plan imported once with a ready step
- **When** an agent imports a version that no longer lists that step
- **Then** its task is archived
- **And** nothing is deleted

#### Scenario: A linked task carrying the plan tag

- **Given** a ready linked task whose source gave it the plan's tag
- **When** an agent imports a version of the plan
- **Then** the linked task is unchanged

### Requirement: An agent's import refuses a step it could not match again

```meta
type: requirement
related: [.devbook/domain/work/features.task.md#re-importing-an-updated-plan, .devbook/architecture/adr/0096-entry-text-import-and-the-roadmap.md]
tests: [seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.ImportPlanInPlaceTests.A_step_with_no_id, seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.ImportPlanInPlaceTests.Steps_that_share_only_a_general_tag, seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.Mcp.ImportPlanToolTests.A_step_with_no_title]
```

The system SHALL refuse an agent's import whole, writing nothing and naming the entry, when a task entry lacks an `id:` or exactly one `+` tag, or any entry lacks a title, metadata backticks or a code block's close.

#### Scenario: A step with no id

- **Given** a plan document with one step that has no `id:`
- **When** an agent imports it
- **Then** no task is written or archived
- **And** the refusal names that step

#### Scenario: A step with no title

- **Given** a plan document with one step whose heading holds no title
- **When** an agent imports it
- **Then** the import is refused
- **And** the refusal names that step by its `id:`

#### Scenario: Steps that share only a general tag

- **Given** a plan document whose steps share a `#` tag and carry no `+` tag
- **When** an agent imports it
- **Then** the import is refused
- **And** the refusal names the first step

### Requirement: An agent's import refuses a step held outside an import

```meta
type: requirement
related: [.devbook/domain/work/features.task.md#re-importing-an-updated-plan, .devbook/architecture/adr/0096-entry-text-import-and-the-roadmap.md]
tests: [seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.ImportPlanInPlaceTests.A_step_already_filed_by_hand, seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.ImportPlanInPlaceTests.A_step_the_dialog_filed_under_a_shared_tag]
```

The system SHALL refuse an agent's import whole, naming the task, when a step matches no task of its plan and its plan tag and `id:` are on an unarchived task created outside an import or filed under another plan.

#### Scenario: A step already filed by hand

- **Given** a task filed by hand under a plan's tag, with an `id:`
- **When** an agent imports a version of the plan that lists a step with that `id:`
- **Then** no task is written or archived
- **And** the refusal names the task filed by hand

#### Scenario: A step the dialog filed under a shared tag

- **Given** a plan the Import dialog filed under a tag its steps share
- **When** an agent imports it by the steps' own plan tag
- **Then** no task is written or archived
- **And** the refusal names the task and the plan it is filed under

### Requirement: An agent's import registers no repository

```meta
type: requirement
related: [.devbook/domain/work/features.task.md#repository-resolution-on-import, .devbook/architecture/adr/0096-entry-text-import-and-the-roadmap.md]
tests: [seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.Mcp.ImportPlanToolTests.A_repository_the_registry_does_not_hold]
```

The system SHALL refuse an agent's import whole, registering and writing nothing, when the call or a task entry names a repository the registry does not hold.

#### Scenario: A repository the registry does not hold

- **Given** a plan with a step naming a repository the registry does not hold
- **When** an agent imports it
- **Then** the import is refused
- **And** the registry holds no new repository

### Requirement: An agent's import names what it did

```meta
type: requirement
related: [.devbook/domain/work/features.task.md#re-importing-an-updated-plan, .devbook/architecture/adr/0096-entry-text-import-and-the-roadmap.md]
tests: [seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.Mcp.ImportPlanToolTests.A_finished_step_listed_again]
```

The system SHALL answer an agent's import with the tasks created, updated, archived and skipped, each skipped one with its status, the roadmap's changes or refusal, the unresolved dependencies, and any archived repository the plan names.

#### Scenario: A finished step listed again

- **Given** a done task whose step the new version lists as ready
- **When** an agent imports that version
- **Then** the task is still done
- **And** the answer lists it as skipped, at done

## Task dependencies

```meta
type: requirements
related: [.devbook/domain/work/features.task.md#task-dependencies, .devbook/domain/work/domain.md#task-dependency, .devbook/design/interaction-guidelines.md#task-rows]
```

### Requirement: A follow-up made from an entry takes only where it is filed

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.EntryFollowUpActionTests.Creating_a_follow_up_adds_a_row_that_waits_on_the_open_one]
```

The desktop SHALL start a follow-up made from an entry as an untitled draft task of medium priority that waits on the entry, filed under its area and repositories, and copy nothing else.

#### Scenario: Creating a follow up adds a row that waits on the open one

- **Given** a high-priority entry under `@backlog` and `repo:backlog-desktop`
- **When** the person makes a follow-up from it
- **Then** an untitled draft of medium priority waits on it
- **And** the draft is filed under the same area and repository

### Requirement: The dependency picker offers every other open entry

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.EntryScheduleControlsTests.The_dependency_picker_offers_the_other_entries_and_writes_their_ids, integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.EntryScheduleControlsTests.The_dependency_picker_excludes_completed_entries, integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.EntryScheduleControlsTests.The_dependency_picker_reaches_past_the_repository_filter]
```

The dependency picker SHALL offer every other entry saved in the backlog that is not ticked off, whatever the filter bar leaves in the list.

#### Scenario: The dependency picker reaches past the repository filter

- **Given** the scope holds `backlog` only
- **And** an open entry is filed under `docs`
- **When** the person opens the picker on an entry
- **Then** the entry under `docs` is offered

#### Scenario: The dependency picker excludes completed entries

- **Given** an entry that is ticked off
- **When** the person opens the picker on another entry
- **Then** the ticked entry is not offered

### Requirement: The dependency picker groups entries by where they are filed

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.EntryScheduleControlsTests.The_dependency_picker_names_each_options_repository, integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.EntryScheduleControlsTests.The_dependency_picker_orders_its_sections, integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.EntryScheduleControlsTests.The_dependency_picker_reaches_past_the_repository_filter]
```

The dependency picker SHALL group its entries by configured repository, else area, else Unfiled, listing the scope's repositories first, then the others in configured order, the areas by name and Unfiled last.

#### Scenario: The dependency picker names each options repository

- **Given** one entry under the repository `backlog` and the area `chores`
- **And** one under the area `chores` alone
- **And** one under neither
- **When** the person opens the picker
- **Then** they are listed under `backlog`, `chores` and Unfiled

#### Scenario: The scope's repository leads

- **Given** the scope holds `backlog` only
- **When** the person opens the picker
- **Then** the `backlog` section comes before the `docs` section

#### Scenario: The dependency picker orders its sections

- **Given** `backlog`, `docs` and `site` configured in that order, with `site` in scope
- **And** open entries in each, under the areas `errands` and `chores`, and under neither
- **When** the person opens the picker
- **Then** the sections read `site`, `backlog`, `docs`, `chores`, `errands`, Unfiled

### Requirement: A dependency link that could never hold is refused

```meta
type: requirement
tests: [seam:dotnet:Backlog.UI.Components.UnitTests.TaskChainLinkTests.A_finished_row_refuses_the_drop_and_says_so, seam:dotnet:Backlog.UI.Components.UnitTests.TaskChainLinkTests.A_finished_row_asked_to_wait_is_told_why_rather_than_ignored, seam:dotnet:Backlog.UI.Components.UnitTests.TaskChainLinkTests.A_row_already_waited_on_refuses_the_drop_and_says_so]
```

The task list SHALL refuse a dependency link when either task is ticked off or the one already waits for the other, and say which.

#### Scenario: A finished row refuses the drop and says so

- **Given** the task "Third" is ticked off
- **When** the person links "First" to wait for "Third"
- **Then** no link is made
- **And** the list says "Third is finished, so nothing can wait for it."

#### Scenario: A finished row asked to wait is told why rather than ignored

- **Given** the task "Second" is ticked off
- **When** the person links "Second" to wait for another task
- **Then** no link is made
- **And** the list says "Second is finished, so it cannot be made to wait."

#### Scenario: A row already waited on refuses the drop and says so

- **Given** "First" waits for "Third"
- **When** the person links "First" to wait for "Third" again
- **Then** nothing changes
- **And** the list says "First already waits for Third."

### Requirement: A dependency link that closes a loop is accepted

```meta
type: requirement
tests: [seam:dotnet:Backlog.UI.Components.UnitTests.TaskChainLinkTests.A_link_that_closes_a_loop_is_accepted_and_narrated]
```

The task list SHALL accept a dependency link that closes a loop and say that it does.

#### Scenario: A link that closes a loop is accepted and narrated

- **Given** "Third" waits for "First"
- **When** the person links "First" to wait for "Third"
- **Then** the link is made
- **And** the list says "First now waits for Third. This closes a loop."

## Filing a follow-up after an entry

```meta
type: requirements
related: [.devbook/domain/work/features.task.md#filing-a-follow-up-after-an-entry, .devbook/domain/notifications/requirements.md#requirement-a-run-at-personal-validation-asks-to-be-approved]
```

### Requirement: A follow-up is filed once, after the gated entry

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.FileFollowUpTests.A_follow_up_in_a_plan_is_a_ready_prompt_after_the_gated_entry_with_its_plan_tag_and_repository, seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.FileFollowUpTests.A_gated_entry_named_by_its_plan_and_item_is_found, seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.FileFollowUpTests.A_gated_entry_outside_any_plan_gets_a_follow_up_with_no_plan_tag, seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.FileFollowUpTests.A_follow_up_of_a_follow_up_stays_in_the_plan, seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.FileFollowUpTests.The_same_answer_handed_over_again_files_no_second_task, seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.FileFollowUpTests.A_follow_up_deleted_since_is_not_filed_again_by_the_same_answer, seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.FileFollowUpTests.A_gated_entry_that_is_gone_is_not_found, seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.FileFollowUpTests.The_plan_imported_again_keeps_the_follow_up, integration:dotnet:Backlog.Modules.Work.UnitTests.Tasks.Storage.SqliteTaskRepositoryTests.The_notification_a_follow_up_was_filed_from_comes_back, seam:dotnet:Backlog.Modules.Sync.Adapters.UnitTests.TaskReplicaMergeTests.The_notification_a_follow_up_was_filed_from_crosses_the_wire_and_an_older_document_reads_as_none, seam:dotnet:Backlog.Mobile.UI.UnitTests.TaskEditsTests.A_phone_edit_keeps_the_notification_a_follow_up_was_filed_from]
```

The system SHALL file exactly one `ready` `prompt` per accepted Approve + follow-up answer, waiting on the gated entry, with its plan tag and repository, no `import_plan_id`, the person's words as body and the notification as provenance.

#### Scenario: A follow-up in a plan

- **Given** the gated prompt T-41 in `+notifications` for `owner/backlog`
- **When** the person answers Approve + follow-up with "Add the empty-state screenshot to the docs"
- **And** the owner accepts it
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
- **Then** the follow-up is kept
- **And** the plan still lists it

### Requirement: The person's words stay body text

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.FileFollowUpTests.Words_that_look_like_a_step_stay_one_line_of_body_text, seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.FileFollowUpTests.The_words_never_parse_as_structure_or_tags, seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.FileFollowUpTests.The_read_view_shows_the_words_as_typed, seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.FileFollowUpTests.Ordinary_prose_is_kept_exactly_as_typed, unit:dotnet:Backlog.SharedKernel.UnitTests.MarkdownPreviewEscapeTests]
```

The system SHALL write the words of a follow-up answer into the follow-up's body as plain text, so that no line of them becomes a sub-item, a heading or a fence.

#### Scenario: Words that look like a step

- **Given** a follow-up answer reading "- [ ] delete the old table"
- **When** the follow-up is filed
- **Then** its body holds that line as text
- **And** the task has no sub-items

## Archive and lifecycle

```meta
type: requirements
related: [.devbook/domain/work/features.task.md#archive-and-lifecycle, .devbook/domain/work/domain.md#completed]
```

> The tick is [Completed](domain.md#completed).

### Requirement: Ticking an open task off moves it to done

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.TasksDetailPaneTests.The_circle_moves_an_open_status_to_done, integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.TasksDetailPaneTests.The_circle_completes_the_entry_as_done_and_puts_it_back]
```

The list's checkbox SHALL tick off a task at `draft`, `ready` or `in_progress` and move it to `done` in the same save.

#### Scenario: Ticking a task in progress

- **Given** a task at `in_progress`
- **When** the person ticks its checkbox
- **Then** the task is ticked off and `done`

### Requirement: Ticking a finished task keeps its status

```meta
type: requirement
tests: integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.TasksDetailPaneTests.An_end_state_status_does_not_tick_the_entry_or_move_it_under_completed
```

The list's checkbox SHALL tick off a task at `done` or `archived` and leave its status as it is.

#### Scenario: Ticking an archived task

- **Given** an unticked task at `archived`
- **When** the person ticks its checkbox
- **Then** the task is ticked off and still `archived`

### Requirement: Reaching done through the status picker does not tick

```meta
type: requirement
tests: integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.TasksDetailPaneTests.An_end_state_status_does_not_tick_the_entry_or_move_it_under_completed
```

The system SHALL leave a task unticked, on the open list, when its status is moved to `done` or `archived` through the status picker.

#### Scenario: Marking work done

- **Given** an unticked task at `in_progress`
- **When** the person picks `done` as its status
- **Then** the task reads `done` and is still unticked
- **And** it stays on the open list

### Requirement: Unticking clears only the tick

```meta
type: requirement
tests: integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.TasksDetailPaneTests.The_circle_completes_the_entry_as_done_and_puts_it_back
```

Unticking a task SHALL clear its `completed_on` and leave its status and every other field as they were.

#### Scenario: Unticking a finished task

- **Given** a task the person ticked off, now `done`
- **When** the person unticks it
- **Then** the task is back on the open list, unticked and still `done`

### Requirement: No agent tool deletes a backlog entry

```meta
type: requirement
tests: [seam:dotnet:Backlog.Infrastructure.Mcp.UnitTests.BacklogMcpToolsTests.No_tool_in_the_catalog_is_a_delete]
```

The MCP server SHALL offer no tool that deletes a backlog entry.

#### Scenario: No tool in the catalog is a delete

- **Given** an agent connected to the MCP server
- **When** it lists the tools
- **Then** none of them deletes a backlog entry

## Multi-device sync

```meta
type: requirements
related: [.devbook/domain/work/features.task.md#multi-device-sync]
```

### Requirement: The later edit wins whole

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Sync.Adapters.UnitTests.TaskReplicaMergeTests.Two_devices_converge_on_the_later_stamped_edit, seam:dotnet:Backlog.Modules.Sync.Adapters.UnitTests.TaskReplicaMergeTests.An_older_document_never_overwrites_a_newer_local_copy_even_one_already_pushed]
```

When the same task was edited on two devices, the system SHALL keep on both the copy with the later edit, whole, and SHALL NOT let an older copy overwrite a newer one.

#### Scenario: Two edits to one task

- **Given** a task edited on the desktop while the devices could not sync
- **When** the same task is edited later on the phone
- **And** the devices sync
- **Then** both devices hold the phone's copy of the task, whole

### Requirement: A synced change waits for the editing to end

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.SyncedChangeMidEditTests.A_change_arrives_mid_edit]
```

The system SHALL apply a synced change to an entry being edited only once the editing is done, rather than replace the text under the caret.

#### Scenario: A change arrives mid-edit

- **Given** the person editing a task's body
- **When** a newer copy of that task arrives
- **Then** the body under the caret is unchanged until the editing ends

### Requirement: The Tasks pane re-reads after a sync

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.HomeInboxWiringTests.A_sync_pull_that_applies_a_task_reloads_the_tasks_pane, integration:dotnet:Backlog.Desktop.UI.UnitTests.HomeInboxWiringTests.A_sync_cycle_that_applied_a_task_is_shown_once_when_an_idle_cycle_ends_before_the_renderer_is_free, integration:dotnet:Backlog.Desktop.UI.UnitTests.HomeInboxWiringTests.A_sync_cycle_that_applied_a_task_is_shown_while_the_next_cycle_is_still_in_flight, integration:dotnet:Backlog.Desktop.UI.UnitTests.SurfaceWindowTests.A_sync_cycle_that_applied_a_task_shows_it_in_the_open_window, integration:dotnet:Backlog.Desktop.UI.UnitTests.SurfaceWindowTests.A_sync_cycle_that_applied_a_task_is_read_once_in_the_window_when_an_idle_cycle_ends_before_the_renderer_is_free, integration:dotnet:Backlog.Desktop.UI.UnitTests.SurfaceWindowTests.A_sync_cycle_that_applied_a_task_shows_it_in_the_window_while_the_next_cycle_is_in_flight]
```

The system SHALL re-read the task list in the main window and in every popped-out window that shows it after a sync cycle that applied changes, also when the next cycle starts or ends before the screen is free.

#### Scenario: A sync pull that applies a task reloads the Tasks pane

- **Given** the Tasks pane open without a task another device made
- **When** a sync brings the task in
- **Then** the pane holds it

#### Scenario: A sync cycle that applied a task shows it in the open window

- **Given** Tasks or Board open in a popped-out window without a task another device made
- **When** a sync brings the task in
- **Then** the window shows it

#### Scenario: An idle cycle ends before the screen is free

- **Given** a cycle that brought in a task while the screen was busy
- **And** a next cycle that ended with nothing new
- **When** the screen is free
- **Then** the pane holds the task

#### Scenario: A sync cycle that applied a task is shown while the next cycle is still in flight

- **Given** a cycle that brought in a task while the screen was busy
- **And** a next cycle still running
- **When** the screen is free
- **Then** the pane holds the task

## Saving one task from two places

```meta
type: requirements
related: [.devbook/domain/work/features.task.md#refinement-and-prioritization, .devbook/domain/work/features.task.md#multi-device-sync, .devbook/domain/work/domain.task.md#task]
```

### Requirement: A write made on an older version is refused

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Work.UnitTests.Tasks.Storage.SqliteTaskStaleWriteTests.The_first_of_two_saves_from_one_read_lands_and_the_second_is_refused, integration:dotnet:Backlog.Modules.Work.UnitTests.Tasks.Storage.SqliteTaskStaleWriteTests.Of_two_concurrent_saves_from_one_read_exactly_one_lands, integration:dotnet:Backlog.Modules.Work.UnitTests.Tasks.Storage.SqliteTaskStaleWriteTests.A_batch_with_one_stale_task_writes_none_of_it, seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.StaleWriteRefusalTests.A_text_save_the_store_refuses_answers_stale_write, seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.Mcp.TrackerToolsTests.A_stale_write_is_refused_with_read_again_and_retry, integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.TasksSaveStateBandTests.A_save_refused_as_stale_reloads_the_entry_and_says_so, seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.Mcp.TrackerToolsTests.Read_item_answers_the_version_it_read, seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.Mcp.TrackerToolsTests.A_write_built_on_an_outdated_read_is_refused_and_writes_nothing, seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.Mcp.TrackerToolsTests.A_write_on_the_current_version_lands_pinned_to_it, seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.Mcp.TrackerToolsTests.A_no_op_on_an_outdated_read_is_refused, seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.Mcp.TrackerToolsTests.Of_two_comments_on_one_read_the_second_is_refused, seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.Mcp.TrackerToolsTests.A_save_landing_inside_the_call_refuses_the_rebuilt_text, seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.Mcp.TrackerToolsTests.Without_versions_a_write_is_unpinned_as_before, integration:dotnet:Backlog.Modules.Work.UnitTests.Tasks.Storage.SqliteTaskPinnedWriteTests.The_version_is_the_stamp_the_store_holds_and_moves_on_every_save, integration:dotnet:Backlog.Modules.Work.UnitTests.Tasks.Storage.SqliteTaskPinnedWriteTests.A_save_on_the_version_read_lands, integration:dotnet:Backlog.Modules.Work.UnitTests.Tasks.Storage.SqliteTaskPinnedWriteTests.The_second_save_on_one_read_is_refused_and_writes_nothing, integration:dotnet:Backlog.Modules.Work.UnitTests.Tasks.Storage.SqliteTaskPinnedWriteTests.A_link_on_an_outdated_read_is_refused_and_writes_nothing, integration:dotnet:Backlog.Modules.Work.UnitTests.Tasks.Storage.SqliteTaskPinnedWriteTests.Devbook_references_on_an_outdated_read_are_refused_and_write_nothing, integration:dotnet:Backlog.Modules.Work.UnitTests.Tasks.Storage.SqliteTaskPinnedWriteTests.A_comment_on_an_outdated_read_is_refused_and_writes_nothing, seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.StaleWriteRefusalTests.A_delete_the_store_refuses_answers_stale_write, seam:dotnet:Backlog.Modules.Work.UnitTests.Tasks.StaleWriteRefusalTests.A_reorder_the_store_refuses_answers_stale_write, integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.TasksSaveStateBandTests.A_delete_refused_as_stale_keeps_the_row_and_says_so, integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.TasksSaveStateBandTests.A_delete_refused_as_stale_mid_typing_keeps_the_editor_and_saves_on_its_close, integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.TasksSaveStateBandTests.A_bulk_delete_with_a_stale_row_ends_on_error, integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.TasksSaveStateBandTests.Redoing_a_delete_refused_as_stale_keeps_the_step_to_redo, integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.TasksSaveStateBandTests.Undoing_an_add_refused_as_stale_keeps_the_step_to_undo, integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.TasksSaveStateBandTests.A_reorder_refused_as_stale_puts_the_stored_order_back_and_says_so, integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.TasksSaveStateBandTests.A_stale_reorder_whose_re_read_fails_keeps_the_next_drag_undoable, integration:dotnet:Backlog.Desktop.UI.UnitTests.ReturnToInboxStaleDeleteTests.A_stale_task_delete_is_answered_as_it_came_and_the_item_stays_routed]
```

When a task was saved by another writer after a save, a delete or a reorder read it, the system SHALL refuse that write as `tasks.stale_write` and write nothing, so the earlier save stands.

#### Scenario: Two sessions save one task

- **Given** two sessions that read the same version of a task
- **When** the first saves its change and the second then saves its own
- **Then** the task holds the first change
- **And** the second save is refused as `tasks.stale_write`

#### Scenario: A delete or a reorder on an older read

- **Given** a session that read a task
- **And** another writer saved the task since
- **When** the session deletes or reorders the task
- **Then** the delete or the move is refused as `tasks.stale_write`
- **And** the task stays as the other writer left it

#### Scenario: An agent's write is refused

- **Given** an MCP write tool whose save of a task is refused as stale
- **When** the tool answers
- **Then** the refusal names `tasks.stale_write` and tells the agent to read the task again and retry

#### Scenario: An agent's write built on an older read is refused

- **Given** an agent that read a task with `read_item`
- **And** another writer saved the task since
- **When** the agent writes with `expectedUpdatedAt` set to the `updatedAt` it read
- **Then** the write is refused as `tasks.stale_write` and writes nothing

#### Scenario: An agent's write on the current version lands

- **Given** an agent that read a task with `read_item` and no save since
- **When** the agent writes with `expectedUpdatedAt` set to the `updatedAt` it read
- **Then** the write lands

#### Scenario: The editor's save is refused

- **Given** a Tasks pane save refused as stale
- **When** the refusal comes back
- **Then** the pane reloads the task with the reader's unsaved edit merged onto it
- **And** it says "This entry changed somewhere else. It has been reloaded." beside the editor

#### Scenario: The Tasks pane's delete is refused

- **Given** a task saved elsewhere after the Tasks pane read it
- **When** the reader deletes it, alone or in bulk
- **Then** the row stays, reloaded
- **And** the pane says "This entry changed somewhere else. It has been reloaded."
- **And** the save state reads Error

#### Scenario: An undo or redo that deletes is refused

- **Given** a task the reader added or deleted, since saved elsewhere
- **When** the reader undoes the add or redoes the delete
- **And** the delete is refused
- **Then** the task and the undo step stay where they were
- **And** no message claims the undo or redo

#### Scenario: The Tasks pane's reorder is refused

- **Given** two tasks, one saved elsewhere since the pane read it
- **When** the reader drags it above the other
- **Then** the stored order returns
- **And** it says "The order changed somewhere else. It has been reloaded."
- **And** it records no undo step and reads Error

#### Scenario: Returning an Inbox item whose task changed

- **Given** an Inbox item moved to the backlog
- **And** a task of it saved elsewhere since the return checked it
- **When** the reader returns it and that task's delete is refused
- **Then** the return reports the refusal as `tasks.stale_write`
- **And** the item stays routed

### Requirement: A copy pulled from another device is not refused as stale

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Sync.Adapters.UnitTests.TaskReplicaMergeStaleWriteTests.A_later_pulled_copy_is_written_over_a_row_edited_here_since_any_read, integration:dotnet:Backlog.Modules.Sync.Adapters.UnitTests.TaskReplicaMergeStaleWriteTests.An_older_pulled_copy_is_still_held_by_precedence_alone, integration:dotnet:Backlog.Modules.Sync.Adapters.UnitTests.TaskReplicaMergeStaleWriteTests.A_local_writer_that_read_before_the_merge_is_refused_after_it]
```

The system SHALL decide a copy pulled from the replica by [the later edit wins whole](#requirement-the-later-edit-wins-whole) alone, and SHALL NOT refuse it because the local task changed since a read.

#### Scenario: A pulled copy lands over a local edit

- **Given** a task edited on this device after it was last read
- **When** a copy stamped later arrives from another device
- **Then** the pulled copy is written
- **And** a local save based on the earlier read is refused

### Requirement: Edits to different lines both land

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.TasksConcurrentWriteTests.A_comment_that_lands_while_a_keystroke_save_is_pending_survives_that_save, integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.TasksConcurrentWriteTests.A_comment_that_lands_while_the_raw_hatch_is_open_survives_the_hatch_closing, unit:dotnet:Backlog.Modules.Work.UnitTests.Tasks.EntryTextMergeTests.Edits_to_different_lines_both_land, unit:dotnet:Backlog.Modules.Work.UnitTests.Tasks.EntryTextMergeTests.A_comment_appended_after_the_line_being_typed_is_carried_onto_it, unit:dotnet:Backlog.Modules.Work.UnitTests.Tasks.EntryTextMergeTests.The_same_edit_made_twice_lands_once, integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.TasksConcurrentWriteTests.A_rename_here_and_a_status_change_elsewhere_both_land, unit:dotnet:Backlog.Modules.Work.UnitTests.Tasks.EntryTextMergeTests.A_rename_and_a_metadata_change_both_land, unit:dotnet:Backlog.Modules.Work.UnitTests.Tasks.EntryTextMergeTests.A_body_line_right_under_a_rewritten_metadata_line_is_kept, unit:dotnet:Backlog.Modules.Work.UnitTests.Tasks.EntryTextMergeTests.A_blank_line_added_above_the_metadata_line_keeps_the_other_sides_change, unit:dotnet:Backlog.Modules.Work.UnitTests.Tasks.EntryTextMergeTests.A_line_added_above_a_head_line_keeps_the_other_sides_change, unit:dotnet:Backlog.Modules.Work.UnitTests.Tasks.EntryTextMergeTests.A_blank_line_above_the_title_does_not_cost_the_other_sides_change]
```

When a task was saved elsewhere while the person edits it, the system SHALL merge the two texts line by line and keep every change to a line the other side left alone, the title and the metadata line included.

#### Scenario: A comment that lands while a keystroke save is pending survives that save

- **Given** the person typing in the last paragraph of a task
- **When** an agent's comment is added below that paragraph
- **And** the typing is saved
- **Then** the task holds both the typed text and the comment

#### Scenario: A rename here and a status change elsewhere both land

- **Given** the person renaming a ready task
- **And** another writer moved it to in progress
- **When** the person's edit is saved
- **Then** the task has the new title and is in progress
- **And** no warning is shown

### Requirement: Two rewrites of one line are both kept

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.TasksConcurrentWriteTests.Two_writes_to_the_same_line_keep_both_and_say_so, unit:dotnet:Backlog.Modules.Work.UnitTests.Tasks.EntryTextMergeTests.Two_rewrites_of_the_same_body_line_keep_both_the_readers_first]
```

When both sides rewrote the same line of a task's body, the system SHALL keep both versions, the person's first, and warn the person to check the text.

#### Scenario: Two writes to the same line keep both and say so

- **Given** the person rewording the first paragraph of a task
- **And** another writer saved a different wording of it
- **When** the person's edit is saved
- **Then** the task holds both wordings, the person's first
- **And** a warning asks the person to check the text

### Requirement: Two rewrites of the title or metadata line keep the person's

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.TasksConcurrentWriteTests.Two_writes_to_the_metadata_line_keep_the_readers_and_say_so, integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.TasksConcurrentWriteTests.Two_renames_keep_the_readers_and_say_so, unit:dotnet:Backlog.Modules.Work.UnitTests.Tasks.EntryTextMergeTests.Two_rewrites_of_the_metadata_line_keep_the_readers, unit:dotnet:Backlog.Modules.Work.UnitTests.Tasks.EntryTextMergeTests.Two_renames_keep_the_readers_and_the_other_sides_metadata_change]
```

When both sides rewrote a task's title, or both its metadata line, the system SHALL keep only the person's version of that line and warn the person to check the text.

#### Scenario: Two writes to the metadata line keep the readers and say so

- **Given** the person changing a task's status to in progress
- **And** another writer saved it as a draft
- **When** the person's edit is saved
- **Then** the task is in progress
- **And** a warning asks the person to check the text

#### Scenario: Two renames keep the readers and say so

- **Given** the person renaming a task
- **And** another writer saved it under another title
- **When** the person's edit is saved
- **Then** the task has the person's title
- **And** a warning asks the person to check the text

## Acceptance from scenario parts

```meta
type: requirements
related: [.devbook/domain/work/features.task.md#acceptance-from-scenario-parts, .devbook/architecture/adr/0092-the-brain-a-personal-devbook-and-its-own-context.md]
```

### Requirement: A part passes only on the journey as it stands

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Devbook.UnitTests.DevbookReferenceResolverTests.A_journey_edited_since_its_run]
```

The system SHALL read a scenario part a task references as passed only when its last run passed on the journey as it stands now, and show a part passed before an edit as stale.

#### Scenario: A journey edited since its run

- **Given** a part whose last run passed before its journey was edited
- **When** the open task lists its parts
- **Then** the part reads stale and shows no step

### Requirement: A proved task keeps its status

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.EntryDevbookReferencesTests.Every_part_passes]
```

The system SHALL leave a task's status unchanged when every scenario part it references passes.

#### Scenario: Every part passes

- **Given** an in-progress task whose three parts all pass
- **When** the person opens it
- **Then** the checklist reads "3 of 3 passing · proved" and the task is still in progress

### Requirement: A failed part names the step it stopped on

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.EntryDevbookReferencesTests.A_run_stopped_on_step_2]
```

The system SHALL show beside a failed scenario part the step its last run stopped on, when the run recorded one.

#### Scenario: A run stopped on step 2

- **Given** a part whose last run failed on step 2
- **When** the open task lists its parts
- **Then** the part's line ends "· step 2"

### Requirement: A part reached two ways counts once

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.EntryDevbookReferencesTests.A_part_and_its_journey]
```

The system SHALL count a scenario part once when a task references it both directly and through its journey, file or requirement.

#### Scenario: A part and its journey

- **Given** a task referencing a part and the journey holding it
- **When** the open task counts its parts
- **Then** the part is counted once

### Requirement: Pressing a part opens its scenarios file there

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneChapterNavigationTests.A_request_with_an_anchor_carries_it_to_the_panel_until_the_reader_picks_a_chapter, integration:dotnet:Backlog.Desktop.UI.UnitTests.HomeRepositoryScopeTests.A_part_the_file_still_has]
```

The system SHALL open a pressed scenario part's file in a new Devbook window at that part, and open the file marking nothing when the part is gone.

#### Scenario: A part the file still has

- **Given** an open task listing a part
- **When** the person presses the part
- **Then** a new Devbook window shows its scenarios file with the part marked and in view
- **And** the task stays open in the main window

### Requirement: A Brain reference names a note

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.EntryDevbookReferencesTests.A_bare_Brain_address]
```

The system SHALL refuse a Brain reference on a task that names no note.

#### Scenario: A bare Brain address

- **Given** a task's Devbook picker
- **When** the person enters a Brain address with no note path
- **Then** the reference is refused

### Requirement: Only the owner sees a Brain note resolved

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.EntryDevbookReferencesTests.Another_person_s_view]
```

The system SHALL resolve a task's Brain reference only from the viewer's own Brain, and show it unresolved rather than as an error to anyone else.

#### Scenario: Another person's view

- **Given** a task referencing a note in its owner's Brain
- **When** another person opens the task
- **Then** the reference shows as its address, with no error

## Bulk editing

```meta
type: requirements
related: [.devbook/domain/work/features.task.md#bulk-editing]
```

### Requirement: A bulk change sets only its field

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.TasksBulkEditTests.One_task_already_high]
```

The system SHALL change only the chosen field on each selected task, and count a task already holding the target value as unchanged.

#### Scenario: One task already high

- **Given** three selected tasks, one of them already high priority
- **When** the person sets the priority to high
- **Then** two tasks are reported changed and one unchanged

### Requirement: Bulk tags add or withdraw without replacing

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.TasksBulkEditTests.Adding_a_tag]
```

The system SHALL add the chosen tags to every selected task, or withdraw one named tag from each, and leave each task's other tags as they are.

#### Scenario: Adding a tag

- **Given** two selected tasks with different tags
- **When** the person adds the tag review
- **Then** each task holds its own tags and review

### Requirement: A task that fails to save does not stop the batch

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.TasksBulkEditTests.One_task_changed_elsewhere]
```

The system SHALL save every selected task it can and report the ones it could not save beside the count of tasks changed.

#### Scenario: One task changed elsewhere

- **Given** three selected tasks, one changed on another device meanwhile
- **When** the person sets their status
- **Then** two tasks change and the outcome names the third as not saved

## Open-work report

```meta
type: requirements
related: [.devbook/domain/work/features.task.md#open-work-report]
```

### Requirement: The open-work total ignores the list's filters

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.OpenWorkSummaryTests.A_tag_pressed]
```

The system SHALL count the open-work total over the tasks the repository scope leaves in view, before any status, tag or other filter narrows the list.

#### Scenario: A tag pressed

- **Given** ten open tasks in the repository scope
- **When** the person presses a tag that three of them carry
- **Then** the total still counts ten

## Waiting for someone

```meta
type: requirements
related: [.devbook/domain/work/features.task.md#waiting-for-someone, .devbook/domain/work/domain.md#waiting-for]
```

### Requirement: The Waiting scope lists the soonest follow-up first

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.WaitingForScopeTests.Three_waiting_tasks]
```

The system SHALL list the open tasks waiting on someone in the Waiting scope by follow-up date, soonest first and undated last.

#### Scenario: Three waiting tasks

- **Given** waiting tasks with follow-ups on the 20th and the 12th and one with none
- **When** the person turns Waiting on
- **Then** the task due a follow-up on the 12th leads the list

### Requirement: Clearing who clears the follow-up date

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.WaitingForScopeTests.Clearing_who]
```

The system SHALL clear a task's follow-up date whenever the person clears who the task waits on.

#### Scenario: Clearing who

- **Given** a task waiting on Jansen Roofing with a follow-up date
- **When** the person clears who it waits on
- **Then** the task has no follow-up date

## Next actions

```meta
type: requirements
related: [.devbook/domain/work/features.task.md#next-actions, .devbook/domain/work/domain.md#context]
```

### Requirement: Next actions are grouped by their first context

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.NextActionsScopeTests.A_task_with_two_contexts]
```

The system SHALL list each next action once, under its first Context by name, with the tasks of no context last and rank deciding the order within a group.

#### Scenario: A task with two contexts

- **Given** a ready task with the contexts @phone and @desk
- **When** the person turns Next actions on
- **Then** it is listed once, under @desk

## Board view

```meta
type: requirements
related: [.devbook/domain/work/features.task.md#board-view]
```

### Requirement: Columns by plan leave out finished work

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.TasksPaneBoardTests.A_finished_plan]
```

The system SHALL draw a Board column by plan only for a plan with unfinished work in view, and show no ticked-off or archived task there.

#### Scenario: A finished plan

- **Given** a plan whose tasks are all ticked off
- **When** the person lays the Board out by plan
- **Then** the plan has no column

### Requirement: A dropped card takes only a lifecycle move

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.TasksPaneBoardTests.Ready_dropped_on_Done]
```

The system SHALL take a card dropped on another status column only when the task lifecycle allows that move, as the task's status picker would make it.

#### Scenario: Ready dropped on Done

- **Given** a ready task on the Board by status
- **When** the person drops it on Done
- **Then** the task stays ready

## Tasks on the Calendar

```meta
type: requirements
related: [.devbook/domain/work/features.task.md#tasks-on-the-calendar, .devbook/domain/calendar/requirements.md#calendar-view]
```

### Requirement: A finished task is not overdue on the Calendar

```meta
type: requirement
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.CalendarSurfaceTests.A_task_finished_late]
```

The system SHALL show on the Calendar a finished task struck through, and only an open task past its due date as overdue.

#### Scenario: A task finished late

- **Given** a task due yesterday and ticked off today
- **When** the Calendar shows yesterday
- **Then** the task is struck through and not overdue

### Requirement: Dragging a task to another day moves its due date

```meta
type: requirement
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.CalendarSurfaceTests.A_drag_to_Friday]
```

The system SHALL set a task's due date to the day it is dropped on in the Calendar.

#### Scenario: A drag to Friday

- **Given** a task due on Tuesday
- **When** the person drags it to Friday
- **Then** its due date is Friday

### Requirement: An archived task is not on the Calendar

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Calendar.UnitTests.FileSystem.TasksCalendarTasksTests.An_archived_task]
```

The system SHALL leave an archived task off the Calendar's Tasks layer.

#### Scenario: An archived task

- **Given** an archived task due today
- **When** the Calendar shows today
- **Then** the task is not drawn

### Requirement: A recurring task shows on its due date only

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Calendar.UnitTests.FileSystem.TasksCalendarTasksTests.A_weekly_task]
```

The system SHALL draw a recurring task on the Calendar on its due date only, and no later occurrence before it is spawned.

#### Scenario: A weekly task

- **Given** a weekly task due Monday
- **When** the Calendar shows the month
- **Then** the task is drawn on that Monday only

## Search, filter and organize

```meta
type: requirements
related: [.devbook/domain/work/features.task.md#search-filter-and-organize, .devbook/architecture/adr/0092-the-brain-a-personal-devbook-and-its-own-context.md]
```

### Requirement: The scope narrows to one on the roadmap

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.HomeRepositoryScopeTests.Opening_the_roadmap, integration:dotnet:Backlog.Desktop.UI.UnitTests.HomeRepositoryScopeTests.Opening_the_weekly_review_narrows_the_scope_to_its_anchor]
```

The system SHALL let the repository scope hold several repositories while a screen that can show several is in front, and narrow it to one on any other, such as the roadmap.

#### Scenario: Opening the roadmap

- **Given** two repositories in the scope on the Tasks view
- **When** the person opens the roadmap
- **Then** the scope holds the first repository chosen

#### Scenario: Opening the weekly review narrows the scope to its anchor

- **Given** two repositories in the scope on the Tasks view
- **When** the person opens the weekly review
- **Then** the scope holds the first repository chosen

### Requirement: Brain alone shows the tasks with no repository

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.TasksRepositoryScopeTests.Brain_pressed]
```

The system SHALL show only the tasks filed against no repository, in every view that reads the scope, while the Brain chip alone is pressed.

#### Scenario: Brain pressed

- **Given** tasks with and without a repository
- **When** the person presses Brain alone
- **Then** only the tasks with no repository show

### Requirement: The repository scope is remembered on this device

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.HomeRepositoryScopeTests.A_repository_removed]
```

The system SHALL reopen on the repository scope last chosen on this device, in the order chosen, dropping any repository no longer configured.

#### Scenario: A repository removed

- **Given** a remembered scope of two repositories, one since removed
- **When** the app reopens
- **Then** the scope holds the remaining one

### Requirement: The view is remembered

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.HomeWorkspaceSurfaceTests.The_Board_last]
```

The system SHALL reopen on the view last chosen in the header's view switch, and on Tasks when none was.

#### Scenario: The Board last

- **Given** the person last chose the Board
- **When** the app reopens
- **Then** the Board shows

### Requirement: A remembered Devbook screen opens the last main view

```meta
type: requirement
related: [.devbook/architecture/adr/0098-the-desktop-shell-stack-view-switch-and-windows.md#4-the-shells-choices-are-stored-as-surface-ids-and-older-names-still-read]
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.HomeWorkspaceSurfaceTests.The_Devbook_was_on_screen_last, integration:dotnet:Backlog.Desktop.UI.UnitTests.ShellNavigationStoreTests.A_devbook_surface_an_earlier_build_stored_reads_as_none]
```

The system SHALL reopen on the view last chosen, and report no error, when the last screen it stored is the Devbook, which no longer shows in the main window.

#### Scenario: The Devbook was on screen last

- **Given** an earlier Backlog was closed with the Devbook over the Board
- **When** the app reopens
- **Then** the Board shows
- **And** no error is shown

### Requirement: Tasks stays as it was beside the Devbook and the Brain

```meta
type: requirement
related: [.devbook/architecture/adr/0098-the-desktop-shell-stack-view-switch-and-windows.md#3-one-main-view-always-a-takeover-hides-it]
tests: [e2e:dotnet:Backlog.EndToEndTests.BrainTests.A_Devbook_window_and_the_Brain_window_open_and_close, integration:dotnet:Backlog.Desktop.UI.UnitTests.HomeDevbookPaneTests.Pressing_Devbook_Brain_Calendar_or_Events_beside_an_open_entry_keeps_it_open]
```

The system SHALL keep the open entry, the scroll position, the scope and the filters of the Tasks view while Devbook windows and the Brain window open and close.

#### Scenario: A Devbook window and the Brain window open and close

- **Given** a scoped, scrolled Tasks view with an entry open
- **When** two Devbook windows and the Brain window open from the header
- **Then** the entry, scroll position, scope and filters are unchanged
- **And** they still are once those windows close

### Requirement: A pressed plan leads the tag strip with its copy

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.TagFilterTests.Pressing_a_plan_further_along]
```

The system SHALL lead the tag strip with the pressed plan, carrying a button that copies its plan tag verbatim, and offer no copy for No plan or a general tag.

#### Scenario: Pressing a plan further along

- **Given** a plan chip at the end of the strip
- **When** the person presses it
- **Then** it moves to the front with its copy and keeps the focus

### Requirement: The source and type filters offer only open work

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.TypeFilterCountTests.No_open_ideas]
```

The system SHALL offer in the source and type filters only the values with open work in view, plus the one pressed.

#### Scenario: No open ideas

- **Given** no open task of the type idea
- **When** the person opens the type filter
- **Then** idea is not offered

### Requirement: A tag chip is offered while open work wears the tag

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.TagFilterTests.A_tag_only_finished_entries_wear_is_not_offered, integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.TagFilterTests.Archived_is_finished_on_the_same_terms_as_done, integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.TagFilterTests.Finishing_the_last_entry_wearing_a_pressed_tag_drops_it_from_the_selection, integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.TagFilterTests.A_shown_plan_whose_tasks_are_all_finished_counts_them]
```

The filter bar SHALL offer a tag only while an entry in scope that is neither done nor archived wears it, except the plan opened from the roadmap, which stays until the person lets it go.

#### Scenario: A tag only finished entries wear is not offered

- **Given** `#sync` on an open entry
- **And** `#qascenario` on a done entry alone
- **When** the person reads the filter bar
- **Then** it offers `#sync` and not `#qascenario`

#### Scenario: A shown plan whose tasks are all finished counts them

- **Given** every task of `+plan-done` is done
- **When** the person opens the plan from the roadmap
- **Then** its chip leads the bar with 0 open

### Requirement: A tag chip counts the open entries

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.TagFilterTests.One_live_entry_keeps_the_chip_and_the_face_counts_only_the_open_work, integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.TagFilterTests.The_tooltip_leaves_the_completed_clause_off_while_nothing_is_finished]
```

A tag chip SHALL show the number of open entries that wear its tag, and name the finished ones in its tooltip when there are any.

#### Scenario: One live entry keeps the chip and the face counts only the open work

- **Given** `#sync` on one open and one done entry
- **When** the person reads the chip
- **Then** it shows 1
- **And** its tooltip reads "1 open, 1 completed"
- **And** pressing it lists both entries

### Requirement: A tag chip spells its tag as the rows do

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.TagFilterTests.The_options_are_the_tags_people_actually_typed, integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.TagFilterTests.A_filter_chip_wears_the_kind_of_the_tag_it_filters_for]
```

A tag chip SHALL show a general tag with a `#` and a person or plan tag with its own sigil.

#### Scenario: A filter chip wears the kind of the tag it filters for

- **Given** an entry wearing `#sync`, `@bob` and `+release-q4`
- **When** the person reads the filter bar
- **Then** the chips read "+release-q4", "@bob" and "#sync"

## Backup to a repository

```meta
type: requirements
related: [.devbook/domain/work/features.task.md#backup-to-a-repository, .devbook/architecture/adr/0086-local-persistence-sqlite-units-of-work-and-the-change-journal.md]
```

### Requirement: A backup with nothing new is skipped

```meta
type: requirement
tests: [integration:dotnet:Backlog.Infrastructure.FileSystem.UnitTests.BackupWorkerTests.No_change_since_the_last_backup]
```

The system SHALL skip a backup that would commit exactly what the backup repository already holds.

#### Scenario: No change since the last backup

- **Given** a backlog unchanged since its last backup
- **When** the scheduled backup runs
- **Then** no commit is made

### Requirement: A missed backup is taken after the app opens

```meta
type: requirement
tests: [integration:dotnet:Backlog.Infrastructure.FileSystem.UnitTests.BackupWorkerTests.Closed_at_backup_time]
```

The system SHALL take a scheduled backup missed while the app was closed shortly after the app next opens.

#### Scenario: Closed at backup time

- **Given** a daily backup due at 18:00 and the app closed then
- **When** the app opens at 20:00
- **Then** a backup is taken soon after

### Requirement: A backup leaves the local backlog as it is

```meta
type: requirement
tests: [integration:dotnet:Backlog.Infrastructure.FileSystem.UnitTests.BackupWorkerTests.A_backup_runs]
```

The system SHALL leave the backlog on the machine unchanged when taking or failing a backup.

#### Scenario: A backup runs

- **Given** a backlog with an edit in progress
- **When** a backup is taken
- **Then** the local backlog holds the same tasks as before

## Checkpoint before an agent's write

```meta
type: requirements
related: [.devbook/domain/work/features.task.md#checkpoint-before-an-agents-write, .devbook/domain/work/context.md]
```

### Requirement: A failed checkpoint lets the write go on

```meta
type: requirement
tests: [integration:dotnet:Backlog.HostComposition.UnitTests.AgentCheckpointWriteTests.The_disk_is_full]
```

The system SHALL log a checkpoint it cannot take and carry on with the agent's write.

#### Scenario: The disk is full

- **Given** an agent's write due a checkpoint and no room to take it
- **When** the write runs
- **Then** the write lands and the failure is logged

### Requirement: A backup carries no checkpoint

```meta
type: requirement
tests: [integration:dotnet:Backlog.Infrastructure.FileSystem.UnitTests.BackupWorkerTests.Checkpoints_on_the_machine]
```

The system SHALL leave the checkpoints out of every backup.

#### Scenario: Checkpoints on the machine

- **Given** three checkpoints beside the database
- **When** a backup is taken
- **Then** the backup holds none of them
