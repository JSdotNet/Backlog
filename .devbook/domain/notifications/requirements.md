# Requirements

```meta
type: requirements
related: [.devbook/domain/notifications/features.md]
```

> What Notifications guarantees, one chapter per capability. Each requirement is
> one SHALL sentence with the scenarios that prove it. A requirement names its tests
> once what it guarantees is built.

## Publishing a notification

```meta
type: requirements
related: [.devbook/domain/notifications/features.md#publishing-a-notification, .devbook/domain/notifications/domain.md#notification]
```

> What a source gets when it publishes an alert or a question.

### Requirement: A source publishes an alert or a question

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Notifications.UnitTests.NotificationsTests.Publishing_stores_an_open_notification_owned_by_this_device]
```

The system SHALL let a source on a desktop instance publish an Alert or a Question with a severity of info, warning or critical, and make that instance its owner.

#### Scenario: An agent asks a question

Proved by: scenarios.md#an-agents-question-waits-in-the-centre

### Requirement: A question names its subject

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Notifications.UnitTests.NotificationsTests.A_refused_draft_stores_nothing]
```

The system SHALL refuse a Question that names no subject.

#### Scenario: A question without a subject

- **Given** a source drafts a Question with no subject
- **When** it publishes the draft
- **Then** the publish is refused with no notification stored

### Requirement: A question offers one of four answer shapes

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.Notifications.UnitTests.ReplyInvariantTests.A_question_offers_one_of_four_answer_shapes, unit:dotnet:Backlog.Modules.Notifications.UnitTests.ReplyInvariantTests.Any_other_answer_spec_is_refused, unit:dotnet:Backlog.Modules.Notifications.UnitTests.ReplyInvariantTests.The_owner_accepts_an_open_answer_instead_of_a_choice, unit:dotnet:Backlog.Modules.Notifications.UnitTests.ReplyInvariantTests.The_owner_accepts_a_choice_with_its_words, unit:dotnet:Backlog.Modules.Notifications.UnitTests.ReplyInvariantTests.The_owner_refuses_a_choice_that_takes_text_sent_without_it_and_stays_open, seam:dotnet:Backlog.Modules.Notifications.UnitTests.NotificationCentreScreenTests.A_choice_that_takes_text_is_answered_from_the_pane_with_its_words, unit:dotnet:Backlog.Modules.Notifications.UnitTests.ReplyInvariantTests.A_question_offers_two_to_eight_set_choices, unit:dotnet:Backlog.Modules.Notifications.UnitTests.ReplyInvariantTests.The_owner_keeps_the_note_with_the_accepted_answer, seam:dotnet:Backlog.Modules.Notifications.UnitTests.NotificationCentreTests.An_answer_carries_the_note_written_beside_it, seam:dotnet:Backlog.Modules.Notifications.UnitTests.NotificationCardTests.Seven_or_eight_choices_lay_out_as_a_wrapping_grid_and_fewer_stay_one_row, seam:dotnet:Backlog.Modules.Notifications.UnitTests.NotificationCardTests.A_question_that_takes_a_note_sends_it_with_the_choice_pressed, seam:dotnet:Backlog.Mobile.UI.UnitTests.NotificationScreenTests.Eight_choices_wrap_and_a_note_goes_with_the_choice_into_the_outbox]
```

The system SHALL accept a Question whose answer is single choice from two to eight set choices, multiple choice, open plain text, or choices plus an open answer, each taking an optional note, and nothing else.

#### Scenario: Choices with an open answer

- **Given** a question with three choices and an open answer
- **When** a viewer types "Signals" instead of picking a choice
- **Then** the owner accepts "Signals" as the answer

#### Scenario: A choice that takes text

- **Given** a single-choice question whose choice Revise takes text
- **When** a viewer picks Revise and types "Split the migration in two"
- **Then** the owner accepts Revise with "Split the migration in two" as the answer

#### Scenario: A choice that takes text, sent without it

- **Given** a single-choice question whose choice Revise takes text
- **When** a viewer picks Revise and types nothing
- **Then** the owner rejects the reply as not fitting the answer spec

#### Scenario: Eight choices and a note

- **Given** a question with eight choices and a note of at most 4,000 characters
- **When** a viewer picks "Round half even" with the note "Only for invoice totals"
- **Then** the owner accepts "Round half even" with that note

### Requirement: A notification has no deadline and no default answer

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Notifications.UnitTests.NotificationsTests.A_question_waits_overnight]
```

The system SHALL keep a Question Open until it is answered or closed, however much time passes, and SHALL never answer it on the person's behalf.

#### Scenario: A question waits overnight

- **Given** an Open question nobody answered
- **When** a day passes
- **Then** it is still Open, with no answer

## Attaching images from an agent

```meta
type: requirements
related: [.devbook/domain/notifications/features.md#attaching-images-from-an-agent, .devbook/architecture/adr/0039-notifications-are-an-owned-document-kind-and-push-only-nudges.md#8-an-agent-attaches-images-by-path-and-only-registered-checkouts-are-read]
```

> What an agent gets when it names images on `notify` or `ask`, and what it can never read.

### Requirement: An agent attaches images to an alert or a question

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Notifications.UnitTests.Mcp.NotificationToolsImageTests.Notify_with_images_publishes_each_real_path_in_call_order_and_answers_the_id, integration:dotnet:Backlog.Modules.Notifications.UnitTests.Mcp.NotificationToolsImageTests.Ask_which_of_two_layouts_carries_both_images_in_order, integration:dotnet:Backlog.Modules.Notifications.UnitTests.Mcp.NotificationToolsImageTests.A_relayed_ask_with_images_is_refused_before_the_relay_is_asked, integration:dotnet:Backlog.Modules.Notifications.UnitTests.Mcp.NotificationToolsImageTests.No_images_and_an_empty_list_publish_as_before_without_asking_for_the_checkouts]
```

The system SHALL open the body of an agent's alert or question with the up to six images its call names by full path, answering the call before any upload, and SHALL refuse images on a relayed question.

#### Scenario: An alert with a screenshot

- **Given** a 1 MB `after.png` in an agent's worktree of a registered repository
- **When** the agent calls `notify` with its full path
- **Then** the call answers the notification's id before any upload
- **And** the owner's centre and the phone show the image above the body

#### Scenario: A question about two layouts

- **Given** two `png` files in a registered clone
- **When** an agent asks "Which of these two layouts?" and names both files
- **Then** the question opens with both images, in the order they were named

#### Scenario: A relayed question

- **Given** a session hook that relays a question dialog with its `toolUseId`
- **When** the call names an image
- **Then** the call is refused without asking a question

### Requirement: Attaching images needs the scope to report runs

```meta
type: requirement
related: [.devbook/architecture/adr/0093-backlogs-mcp-server-hosting-telemetry-grants-and-scopes.md#11-scopes-decide-who-may-call-a-tool-that-is-switched-on]
tests: [integration:dotnet:Backlog.HostComposition.UnitTests.McpScopeGateTests.The_question_hook_naming_an_image_is_refused_for_want_of_runs_write, integration:dotnet:Backlog.HostComposition.UnitTests.McpScopeGateTests.An_images_argument_in_another_case_is_refused_for_want_of_runs_write, unit:dotnet:Backlog.Channel.Mcp.UnitTests.McpScopePoliciesTests.A_call_naming_images_needs_runs_write_as_well_as_notify_ask, unit:dotnet:Backlog.Channel.Mcp.UnitTests.McpScopePoliciesTests.A_call_naming_no_images_needs_notify_ask_alone, unit:dotnet:Backlog.Channel.Mcp.UnitTests.McpScopePoliciesTests.An_images_argument_in_any_case_needs_runs_write]
```

The system SHALL refuse a `notify` or `ask` call that names images unless its caller holds both `notify:ask` and `runs:write`.

#### Scenario: The question hook names an image

- **Given** a caller with the Question hook grant, which holds `notify:ask` alone
- **When** it calls `notify` with an image
- **Then** the call is refused
- **And** the same call without the image publishes

### Requirement: Only a file in a registered checkout is read

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Notifications.UnitTests.Mcp.NotificationToolsImageTests.A_path_outside_every_checkout_is_not_allowed_with_one_answer_whether_or_not_it_exists, integration:dotnet:Backlog.Modules.Notifications.UnitTests.Mcp.NotificationToolsImageTests.A_junction_folder_inside_a_checkout_is_not_allowed, integration:dotnet:Backlog.Modules.Notifications.UnitTests.Mcp.NotificationToolsImageTests.A_symbolic_link_folder_inside_a_checkout_is_not_allowed, integration:dotnet:Backlog.Modules.Notifications.UnitTests.Mcp.NotificationToolsImageTests.A_symbolic_link_file_inside_a_checkout_is_not_allowed, integration:dotnet:Backlog.Modules.Notifications.UnitTests.Mcp.NotificationToolsImageTests.A_path_refused_by_its_text_is_not_allowed_and_never_asks_for_the_checkouts, integration:dotnet:Backlog.Modules.Notifications.UnitTests.Mcp.NotificationToolsImageTests.A_path_under_the_git_folder_is_not_allowed, integration:dotnet:Backlog.Modules.Notifications.UnitTests.Mcp.NotificationToolsImageTests.A_worktree_outside_the_clone_folder_that_the_clone_names_back_is_attached, integration:dotnet:Backlog.Modules.Notifications.UnitTests.Mcp.NotificationToolsImageTests.A_worktree_whose_git_file_names_another_entry_is_not_allowed, integration:dotnet:Backlog.Modules.Notifications.UnitTests.Mcp.NotificationToolsImageTests.A_paired_worktree_whose_folder_is_a_junction_is_not_allowed, integration:dotnet:Backlog.Modules.Sync.Adapters.UnitTests.NotificationScreenshotTests.An_agents_alert_whose_image_folder_became_a_junction_after_the_call_uploads_nothing_from_it_and_still_goes, integration:dotnet:Backlog.Modules.Notifications.UnitTests.Sync.NotificationScreenshotOwnerTests.A_screenshot_whose_handle_answers_another_path_than_the_stored_one_gives_no_bytes]
```

The system SHALL read an agent's image only when its full path on a local fixed drive lies inside a registered clone or worktree, outside `.git`, through no link or junction, at the call and every later read.

#### Scenario: A path outside every checkout

- **Given** `C:\Users\me\Pictures\id.png` exists and `C:\Users\me\Pictures\none.png` does not
- **When** an agent names either one
- **Then** both calls are refused with the same `notification.image_not_allowed` message

#### Scenario: A junction inside the checkout

- **Given** a folder `shots` in a registered clone that is a junction to a folder outside it
- **When** an agent names `shots\a.png`
- **Then** the call is refused with `notification.image_not_allowed`

#### Scenario: A network path

- **Given** an agent that names `\\host\share\a.png`
- **When** it calls `notify`
- **Then** the call is refused with `notification.image_not_allowed` before contacting any host

#### Scenario: A folder swapped after the call

- **Given** an alert published with `shots\a.png` but not yet uploaded
- **When** `shots` is replaced by a junction to a folder outside the checkout
- **Then** the desktop pushes the alert without that image

#### Scenario: A worktree outside the clone's folder

- **Given** a worktree at `D:\iswp\12` whose `.git` file and whose registered clone's git metadata name each other
- **When** an agent names an image in it
- **Then** the image is attached

### Requirement: One refused image refuses the call

```meta
type: requirement
related: [.devbook/domain/notifications/domain.invariants.md#invariant-a-notification-opens-with-at-most-six-screenshots]
tests: [integration:dotnet:Backlog.Modules.Notifications.UnitTests.Mcp.NotificationToolsImageTests.A_seven_megabyte_second_image_refuses_the_call_naming_image_2_and_the_5_MB_bound, integration:dotnet:Backlog.Modules.Notifications.UnitTests.Mcp.NotificationToolsImageTests.A_text_file_named_like_a_png_is_refused_by_its_signature, integration:dotnet:Backlog.Modules.Notifications.UnitTests.Mcp.NotificationToolsImageTests.A_seventh_image_refuses_the_call_naming_image_7, integration:dotnet:Backlog.Modules.Notifications.UnitTests.Mcp.NotificationToolsImageTests.An_absent_file_inside_a_checkout_is_not_found, integration:dotnet:Backlog.Modules.Notifications.UnitTests.Mcp.NotificationToolsImageTests.A_body_whose_image_references_pass_32_KB_is_refused_whole_and_not_cut, integration:dotnet:Backlog.Modules.Sync.Adapters.UnitTests.NotificationScreenshotTests.An_agents_alert_with_one_of_its_two_images_deleted_after_the_call_goes_with_the_other]
```

The system SHALL publish nothing when a named image is refused, absent, over 5 MB, beyond the sixth, not the type its extension names, or pushes the body past 32 KB, and SHALL name that image and the rule.

#### Scenario: One of two images is too large

- **Given** an agent names a 1 MB `png` and a 7 MB `png` in a registered clone
- **When** it calls `notify`
- **Then** the call is refused naming the second image and the 5 MB bound

#### Scenario: A renamed file

- **Given** a text file named `key.png` in a registered clone
- **When** an agent names it
- **Then** the call is refused with `notification.image_invalid`

#### Scenario: A file deleted after the call

- **Given** an alert published with two images not yet uploaded
- **When** one of the files is deleted
- **Then** the alert is pushed with the other image alone

## Answering on the owner desktop

```meta
type: requirements
related: [.devbook/domain/notifications/features.md#answering-on-the-owner-desktop, .devbook/domain/notifications/context.md#owner-screens]
```

> What the person gets in the owner desktop's notification centre.

### Requirement: The centre follows the header's repository scope

```meta
type: requirement
related: [.devbook/architecture/adr/0092-the-brain-a-personal-devbook-and-its-own-context.md]
tests: [seam:dotnet:Backlog.Modules.Notifications.UnitTests.NotificationCentreScreenTests.One_scoped_repository_lists_only_what_resolves_to_it_and_says_how_many_wait_outside, seam:dotnet:Backlog.Modules.Notifications.UnitTests.NotificationCentreScreenTests.Several_scoped_repositories_list_their_union, seam:dotnet:Backlog.Modules.Notifications.UnitTests.NotificationCentreScreenTests.The_brain_scoped_lists_what_resolves_to_no_repository, seam:dotnet:Backlog.Modules.Notifications.UnitTests.NotificationCentreScreenTests.A_notification_whose_repository_could_not_be_worked_out_is_listed_under_any_scope, seam:dotnet:Backlog.Modules.Notifications.UnitTests.NotificationCentreScreenTests.A_scope_pressed_while_the_centre_is_open_redraws_the_list_and_picks_what_is_still_shown]
```

The system SHALL list in the centre the notifications about the repositories the header's scope presses, every one while it presses none, those about no repository for the Brain, and always one whose repository is unknown.

#### Scenario: Two repositories pressed

- **Given** Desktop A holds a question about "backlog", one about "fincent" and a pairing question
- **When** the person presses "backlog" and, with Ctrl, "fincent" in the header
- **Then** the centre lists both repositories' questions and not the pairing question

#### Scenario: The Brain pressed

- **Given** the same three questions
- **When** the person presses the Brain
- **Then** the centre lists the pairing question only

#### Scenario: A repository not worked out

- **Given** a question whose source Desktop A cannot read
- **When** the person presses "backlog"
- **Then** the centre still lists the question

### Requirement: A notification's repository is the one its subject names

```meta
type: requirement
related: [.devbook/domain/notifications/context.md#owner-screens, .devbook/domain/notifications/domain.md#subject, .devbook/domain/notifications/domain.md#origin]
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.NotificationRepositoriesTests.A_session_resolved_to_another_repository_than_it_recorded_takes_the_resolved_one, seam:dotnet:Backlog.Desktop.UI.UnitTests.NotificationRepositoriesTests.A_relayed_session_question_resolves_through_the_sessions_resolved_repository, seam:dotnet:Backlog.Desktop.UI.UnitTests.NotificationRepositoriesTests.A_session_question_falls_back_to_the_repository_the_session_recorded, seam:dotnet:Backlog.Desktop.UI.UnitTests.NotificationRepositoriesTests.An_mcp_ask_from_a_session_resolves_as_the_session_does, seam:dotnet:Backlog.Desktop.UI.UnitTests.NotificationRepositoriesTests.A_pull_request_notification_resolves_through_the_repository_its_subject_names, seam:dotnet:Backlog.Desktop.UI.UnitTests.NotificationRepositoriesTests.A_schedule_alert_resolves_through_the_repository_its_place_leads_with, seam:dotnet:Backlog.Desktop.UI.UnitTests.NotificationRepositoriesTests.A_devbook_remark_resolves_through_the_repository_its_chapter_link_names]
```

The system SHALL take the repository of a notification about a session, a pull request, a schedule or a Devbook remark from that session, pull request, schedule or remarked chapter.

#### Scenario: A session resolved to another repository than it recorded

- **Given** a session that recorded one repository and was resolved to "fincent"
- **When** an agent asks a question from that session
- **Then** the question is about "fincent"

#### Scenario: A session with only a recorded repository

- **Given** a session that recorded "backlog" and was resolved to none
- **When** an agent asks a question from that session
- **Then** the question is about "backlog"

#### Scenario: A schedule that needs the person

- **Given** a schedule that runs in "fincent"
- **When** its alert is raised
- **Then** the alert is about "fincent"

#### Scenario: A remark on a chapter

- **Given** a chapter of "backlog"
- **When** a remark on it raises an alert
- **Then** the alert is about "backlog"

### Requirement: A run's question is about the clone its worktree lies in

```meta
type: requirement
related: [.devbook/domain/notifications/context.md#owner-screens, .devbook/domain/notifications/requirements.md#requirement-a-run-at-personal-validation-asks-to-be-approved]
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.NotificationRepositoriesTests.A_runs_validation_question_resolves_through_the_worktree_its_source_key_names, seam:dotnet:Backlog.Desktop.UI.UnitTests.NotificationRepositoriesTests.A_runs_validation_question_outside_every_clone_falls_back_to_the_repository_its_place_names]
```

The system SHALL take the repository of a run's Personal Validation question from the registered clone the run's worktree lies in, and from the repository its origin's place starts with when no registered clone holds it.

#### Scenario: A worktree of a registered clone

- **Given** a run in a worktree of "backlog" whose place names something else
- **When** it reaches Personal Validation
- **Then** its question is about "backlog"

#### Scenario: A worktree outside every clone

- **Given** a run outside every registered clone whose place starts with "fincent"
- **When** it reaches Personal Validation
- **Then** its question is about "fincent"

### Requirement: A task's repository comes before its product's

```meta
type: requirement
related: [.devbook/domain/notifications/context.md#owner-screens, .devbook/domain/notifications/requirements.md#requirement-a-spec-manager-question-reaches-the-person-as-a-question]
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.NotificationRepositoriesTests.A_spec_manager_question_on_a_linked_task_resolves_through_the_tasks_repository, seam:dotnet:Backlog.Desktop.UI.UnitTests.NotificationRepositoriesTests.A_task_filed_under_no_repository_is_the_brains_even_on_a_connected_product, seam:dotnet:Backlog.Desktop.UI.UnitTests.NotificationRepositoriesTests.A_task_the_read_list_does_not_hold_falls_back_to_its_products_connected_repository, seam:dotnet:Backlog.Desktop.UI.UnitTests.NotificationRepositoriesTests.A_spec_manager_question_on_no_task_resolves_through_its_products_connected_repository, seam:dotnet:Backlog.Desktop.UI.UnitTests.NotificationRepositoriesTests.Another_spec_manager_notification_resolves_through_the_product_its_place_names, seam:dotnet:Backlog.Desktop.UI.UnitTests.NotificationRepositoriesTests.A_spec_manager_refusal_alert_resolves_through_the_product_its_source_key_names, seam:dotnet:Backlog.Desktop.UI.UnitTests.PublishedNotificationRepositoriesTests.A_question_on_a_task_is_published_under_the_repository_the_task_is_filed_in]
```

The system SHALL take the repository of a notification about a task the backlog holds from where the task is filed, and of any other spec-manager notification from its product's connected target.

#### Scenario: A question on a linked task

- **Given** a spec-manager question of product "fincent" linked to a task filed under "backlog"
- **When** the question arrives
- **Then** it is about "backlog"

#### Scenario: A task filed under no repository

- **Given** a spec-manager question linked to a task filed under no repository
- **When** the question arrives
- **Then** it is the Brain's, though its product is connected to "fincent"

#### Scenario: A question on no task

- **Given** a product whose connected target is filed under "fincent"
- **When** a question of that product arrives linked to no task
- **Then** it is about "fincent"

### Requirement: A notification that names no known repository is the Brain's

```meta
type: requirement
related: [.devbook/domain/notifications/context.md#owner-screens, .devbook/architecture/adr/0092-the-brain-a-personal-devbook-and-its-own-context.md]
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.NotificationRepositoriesTests.Pairing_and_the_settings_test_are_the_brains, seam:dotnet:Backlog.Desktop.UI.UnitTests.NotificationRepositoriesTests.An_mcp_ask_from_no_session_is_the_brains, seam:dotnet:Backlog.Desktop.UI.UnitTests.NotificationRepositoriesTests.A_session_worked_against_no_repository_is_the_brains, seam:dotnet:Backlog.Desktop.UI.UnitTests.NotificationRepositoriesTests.A_schedule_alert_with_no_repository_and_a_loops_alert_are_the_brains, seam:dotnet:Backlog.Desktop.UI.UnitTests.NotificationRepositoriesTests.A_spec_manager_product_with_no_connected_repository_is_the_brains, seam:dotnet:Backlog.Desktop.UI.UnitTests.NotificationRepositoriesTests.A_devbook_remark_on_no_repository_is_the_brains, seam:dotnet:Backlog.Desktop.UI.UnitTests.NotificationRepositoriesTests.A_repository_this_workspace_does_not_know_is_the_brains, seam:dotnet:Backlog.Desktop.UI.UnitTests.NotificationRepositoriesTests.An_archived_repository_still_resolves]
```

The system SHALL give the Brain every notification whose source was read and names no repository, or names one the workspace does not know.

#### Scenario: A question from no session

- **Given** an agent that runs in no session
- **When** it asks a question over MCP
- **Then** the question is the Brain's

#### Scenario: A loop that needs the person

- **Given** a loop's alert, which names no repository
- **When** the centre lists it
- **Then** the alert is the Brain's

#### Scenario: A repository the workspace does not know

- **Given** a notification about a pull request in a repository that is not registered
- **When** the centre lists it
- **Then** it is the Brain's

#### Scenario: An archived repository

- **Given** a notification about a pull request in an archived repository
- **When** the centre lists it
- **Then** it is about that repository

### Requirement: A source that cannot be read leaves the repository unknown

```meta
type: requirement
related: [.devbook/domain/notifications/context.md#owner-screens, .devbook/domain/notifications/requirements.md#requirement-the-owner-publishes-the-repository-a-notification-is-about]
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.NotificationRepositoriesTests.A_session_catalog_that_cannot_be_read_leaves_its_notifications_unresolved_and_the_rest_resolved, seam:dotnet:Backlog.Desktop.UI.UnitTests.NotificationRepositoriesTests.A_session_the_catalog_does_not_hold_is_left_unresolved, seam:dotnet:Backlog.Desktop.UI.UnitTests.NotificationRepositoriesTests.A_task_notification_read_before_the_task_list_is_left_unresolved_so_the_next_load_asks_again, seam:dotnet:Backlog.Desktop.UI.UnitTests.PublishedNotificationRepositoriesTests.A_task_that_could_not_be_read_leaves_its_question_not_known]
```

The system SHALL leave a notification's repository unknown, never the Brain's, when the session that would name it cannot be read or is no longer held, or the tasks cannot be read.

#### Scenario: The sessions cannot be read

- **Given** a question from a session and a pairing question
- **When** the session records cannot be read
- **Then** the session's question has an unknown repository
- **And** the pairing question is still the Brain's

#### Scenario: A session no longer held

- **Given** a question from a session the records no longer hold
- **When** the centre lists it
- **Then** its repository is unknown

#### Scenario: The tasks are not read yet

- **Given** a question on a linked task
- **When** the centre loads before the task list is read
- **Then** its repository is unknown until a later load

### Requirement: The centre never hides what waits

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Notifications.UnitTests.NotificationCentreScreenTests.The_waiting_badge_counts_open_questions_only_and_follows_answers, seam:dotnet:Backlog.Modules.Notifications.UnitTests.NotificationCentreScreenTests.One_scoped_repository_lists_only_what_resolves_to_it_and_says_how_many_wait_outside, seam:dotnet:Backlog.Modules.Notifications.UnitTests.NotificationCentreScreenTests.Asked_by_narrows_to_a_persons_questions_and_each_option_counts_what_it_keeps, seam:dotnet:Backlog.Modules.Notifications.UnitTests.NotificationCentreScreenTests.Hiding_settled_ones_hides_no_open_question_so_the_subtitle_counts_none_as_filtered, seam:dotnet:Backlog.Modules.Notifications.UnitTests.NotificationCentreScreenTests.Until_the_first_load_is_back_the_subtitle_makes_no_claim_about_what_is_waiting, seam:dotnet:Backlog.Modules.Notifications.UnitTests.NotificationCentreScreenTests.What_the_scope_leaves_out_is_listed_on_request_until_the_header_scope_changes]
```

The system SHALL count every open question on the shell's Notifications option whatever the centre's scope and filters hold, and say in the centre's subtitle how many waiting questions the scope leaves out and the filters hide.

#### Scenario: Questions outside the scope

- **Given** Desktop A holds three open questions, one of them about "backlog"
- **When** the person presses "backlog" in the header
- **Then** the Notifications option still reads 3
- **And** the subtitle reads "1 waiting for an answer · 2 more outside this scope"

#### Scenario: Listing what the scope leaves out

- **Given** the same three questions, with "backlog" pressed in the header
- **When** the person presses "Show the 2 outside this scope"
- **Then** the centre lists all three
- **And** pressing another repository in the header scopes the list again

#### Scenario: A question a filter hides

- **Given** an open question an AI agent asked and one a person asked
- **When** the person picks Person under Asked by
- **Then** the subtitle reads "1 waiting for an answer · 1 hidden by the filters"

#### Scenario: Settled ones hidden

- **Given** one open question and three settled notifications, with Show settled off
- **When** the person opens the centre
- **Then** the subtitle reads "1 waiting for an answer" and counts nothing as hidden

#### Scenario: Before the first load

- **Given** the centre has not yet worked out which repository each notification is about
- **When** the person opens it
- **Then** the subtitle reads "Loading…" until that answer returns

### Requirement: The centre lists open notifications until Show settled is pressed

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Notifications.UnitTests.NotificationCentreScreenTests.By_default_the_centre_lists_only_what_is_open, seam:dotnet:Backlog.Modules.Notifications.UnitTests.NotificationCentreScreenTests.Show_settled_lists_the_settled_ones_after_the_open_and_pressed_again_hides_them, seam:dotnet:Backlog.Modules.Notifications.UnitTests.NotificationCentreScreenTests.With_everything_settled_and_hidden_the_list_says_nothing_waits_and_the_detail_asks_for_no_pick]
```

The system SHALL list only the open notifications in the owner's centre until the person presses Show settled, which adds after them those answered, acknowledged or closed in the last seven days.

#### Scenario: Opening the centre

Proved by: scenarios.md#an-agents-question-waits-in-the-centre

#### Scenario: Showing the settled ones

- **Given** the same five notifications
- **When** the person presses Show settled
- **Then** the centre lists all five with the open question first
- **And** pressing it again hides the three settled ones

#### Scenario: Everything settled

- **Given** Desktop A's only notification is an answered question
- **When** the person opens the centre
- **Then** the list says nothing is waiting
- **And** Show settled reads 1

### Requirement: Kind narrows the centre to questions or alerts

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Notifications.UnitTests.NotificationCentreScreenTests.Kind_narrows_to_the_alerts_and_clear_filters_lets_everything_back_but_keeps_group_by, seam:dotnet:Backlog.Modules.Notifications.UnitTests.NotificationCentreScreenTests.A_remembered_kind_open_reads_as_all_with_settled_ones_hidden]
```

The system SHALL let the person narrow the owner's centre by Kind to All, Questions or Alerts, and SHALL read a Kind of Open that an older build remembered as All with settled ones hidden.

#### Scenario: Picking Alerts

- **Given** the centre lists an open question and an open alert
- **When** the person picks Alerts under Kind
- **Then** it lists the alert only

#### Scenario: A remembered Open

- **Given** an older build remembered Kind as Open on this desktop
- **When** the person opens the centre
- **Then** Kind reads All with Show settled off

### Requirement: Each centre filter counts what it would list

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Notifications.UnitTests.NotificationCentreScreenTests.Every_tally_counts_only_what_would_be_listed_and_kind_all_counts_the_rows, seam:dotnet:Backlog.Modules.Notifications.UnitTests.NotificationCentreScreenTests.The_settled_tally_counts_under_the_filters, seam:dotnet:Backlog.Modules.Notifications.UnitTests.NotificationCentreScreenTests.Asked_by_narrows_to_a_persons_questions_and_each_option_counts_what_it_keeps]
```

The system SHALL show beside each option of the centre's filters how many notifications it would list under the scope, the other filters and Show settled, and beside Show settled how many settled notifications the scope and the filters keep.

#### Scenario: Tallies follow Show settled

- **Given** an open question, an open alert and one answered, one acknowledged and one closed notification
- **When** the person presses Show settled
- **Then** Kind's All, Questions and Alerts read 5, 3 and 2 instead of 2, 1 and 1

#### Scenario: The settled tally under a filter

- **Given** the same five notifications, with Show settled off
- **When** the person picks Questions under Kind
- **Then** Show settled reads 2, the answered and the closed question

### Requirement: The centre groups its list with what waits first

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Notifications.UnitTests.NotificationCentreScreenTests.With_nothing_scoped_the_list_groups_by_repository_and_the_unfiled_sit_under_brain, seam:dotnet:Backlog.Modules.Notifications.UnitTests.NotificationCentreScreenTests.With_one_repository_scoped_the_list_groups_by_system, seam:dotnet:Backlog.Modules.Notifications.UnitTests.NotificationCentreScreenTests.The_list_groups_notifications_under_their_subject_with_the_open_question_group_first, seam:dotnet:Backlog.Modules.Notifications.UnitTests.NotificationCentreScreenTests.Group_by_asked_by_puts_every_agents_question_in_one_group]
```

The system SHALL group the centre's list by the person's Group by choice, else by repository, or by system while one repository or the Brain alone is pressed, ordering groups and rows open questions first, then newest first.

#### Scenario: Nothing pressed

- **Given** questions about "backlog" and "fincent" and a pairing question
- **When** the person opens the centre with nothing pressed and no Group by chosen
- **Then** the list is grouped by repository, the pairing question under Brain

#### Scenario: One repository pressed

- **Given** no Group by chosen
- **When** the person presses "backlog" in the header
- **Then** the list is grouped by system

#### Scenario: Grouped by subject

- **Given** an alert with no subject and open questions about a session and a task
- **When** the list is grouped by subject
- **Then** the groups holding an open question come before the alert's

### Requirement: The centre remembers its choices and Clear filters resets only the filters

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Notifications.UnitTests.NotificationCentreScreenTests.The_centre_reopens_on_the_group_by_and_filters_chosen_last_on_this_device, seam:dotnet:Backlog.Modules.Notifications.UnitTests.NotificationCentreScreenTests.Show_settled_is_remembered_on_this_device_and_the_centre_reopens_with_it, seam:dotnet:Backlog.Modules.Notifications.UnitTests.NotificationCentreScreenTests.Clear_filters_leaves_show_settled_as_it_was, seam:dotnet:Backlog.Modules.Notifications.UnitTests.NotificationCentreScreenTests.Kind_narrows_to_the_alerts_and_clear_filters_lets_everything_back_but_keeps_group_by, seam:dotnet:Backlog.Modules.Notifications.UnitTests.NotificationCentreScreenTests.A_remembered_choice_this_build_does_not_know_falls_back_to_all]
```

The system SHALL remember the centre's Group by, filters and Show settled on the owner desktop, and SHALL set only the filters back to All when the person presses Clear filters.

#### Scenario: Reopening the centre

- **Given** the person grouped by subject, picked Alerts and pressed Show settled
- **When** they leave the centre and open it again
- **Then** it is grouped by subject with Alerts picked and Show settled pressed

#### Scenario: Clearing the filters

- **Given** the centre is grouped by subject, with Questions picked and Show settled pressed
- **When** the person presses Clear filters
- **Then** Kind reads All
- **And** Group by and Show settled stay as they were

#### Scenario: A choice this build does not know

- **Given** this desktop remembered a Group by and filters this build does not offer
- **When** the person opens the centre
- **Then** it groups by repository with every filter at All

### Requirement: An answer given in the centre stays in view until another is picked

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Notifications.UnitTests.NotificationCentreScreenTests.One_answered_here_stays_listed_and_picked_until_another_is_picked, seam:dotnet:Backlog.Modules.Notifications.UnitTests.NotificationCentreScreenTests.The_pane_opens_on_the_open_question_and_answers_it_through_the_centre]
```

The system SHALL keep a notification the person answers or acknowledges in the centre listed and picked, with the answer it got, until they pick another, even while settled ones are hidden.

#### Scenario: Answering in the centre

Proved by: scenarios.md#an-answer-given-in-the-centre-stays-in-view

#### Scenario: Picking another

- **Given** the question just answered in the centre is still listed and picked
- **When** the person picks the other question
- **Then** the answered question leaves the list

### Requirement: A jump to a notification lands on it for that visit

```meta
type: requirement
related: [.devbook/design/interaction-guidelines.md#focus-and-selection]
tests: [seam:dotnet:Backlog.Modules.Notifications.UnitTests.NotificationCentreScreenTests.A_focus_on_a_settled_notification_lists_the_settled_ones_without_remembering_it, seam:dotnet:Backlog.Modules.Notifications.UnitTests.NotificationCentreScreenTests.A_focus_on_a_notification_the_scope_and_a_filter_hide_clears_both_so_the_jump_lands, seam:dotnet:Backlog.Modules.Notifications.UnitTests.NotificationCentreScreenTests.The_pane_opens_on_the_notification_it_is_focused_on]
```

The system SHALL list and pick the notification the centre is opened on, for that visit listing settled ones and clearing whatever filter or scope hides it, and SHALL remember none of it.

#### Scenario: A jump to a closed notification

- **Given** a closed question, with Show settled off
- **When** the centre opens on it, as Open in Backlog opens it
- **Then** the question is picked with Show settled pressed
- **And** the remembered choices still have Show settled off

#### Scenario: A jump past the scope and a filter

- **Given** "backlog" is pressed in the header and Alerts is picked under Kind
- **When** the centre opens on a question about "fincent"
- **Then** the question is listed and picked with Kind at All

## Answering from another device

```meta
type: requirements
related: [.devbook/domain/notifications/features.md#answering-from-another-device, .devbook/domain/notifications/domain.md#reply, .devbook/architecture/06-runtime-view.md#notification-reply]
```

> What a person gets when they answer on the phone or on another desktop.

### Requirement: A viewer's reply becomes the answer only when the owner accepts it

```meta
type: requirement
tests: [seam:dotnet:Backlog.Mobile.UI.UnitTests.NotificationScreenTests.Tapping_a_choice_queues_one_reply_and_the_card_waits_for_the_owner, seam:dotnet:Backlog.Mobile.UI.UnitTests.NotificationScreenTests.The_owner_accepting_the_phones_reply_reads_answered_from_this_phone, seam:dotnet:Backlog.Mobile.UI.UnitTests.NotificationScreenTests.An_owner_that_stopped_pushing_is_offline_and_a_reply_delivers_on_wake]
```

The system SHALL treat a reply from a viewer instance as a proposal, and SHALL settle the question only when the owner instance accepts that reply.

#### Scenario: Answering from the phone

Proved by: scenarios.md#a-reply-from-the-phone-settles-the-question

#### Scenario: The owner is offline

- **Given** Desktop A owns an Open question and is asleep
- **When** the person replies on the phone
- **Then** the phone shows "delivers on wake"
- **And** the question becomes Answered once Desktop A wakes

### Requirement: The first valid reply wins

```meta
type: requirement
tests: [integration:dotnet:Backlog.Sync.Api.UnitTests.NotificationExchangeTests.Two_replies_racing_settle_on_the_first_and_the_second_is_rejected_as_already_answered, seam:dotnet:Backlog.Modules.Notifications.UnitTests.NotificationsTests.Two_replies_racing_settle_on_exactly_one_answer, seam:dotnet:Backlog.Mobile.UI.UnitTests.NotificationScreenTests.An_answer_from_elsewhere_shows_the_answer_that_won]
```

The system SHALL accept the first valid reply the owner processes and reject every later reply as already answered.

#### Scenario: Two replies race

- **Given** an Open question
- **When** the owner processes the phone's Yes before Desktop B's No
- **Then** the answer is Yes
- **And** Desktop B's reply is rejected as already answered

### Requirement: Any paired viewer may answer unless the question says owner only

```meta
type: requirement
related: [.devbook/domain/notifications/domain.invariants.md#invariant-a-reply-comes-from-a-device-paired-now]
tests: [integration:dotnet:Backlog.Sync.Api.UnitTests.NotificationExchangeTests.An_owner_only_question_rejects_the_phones_reply_as_invalid, seam:dotnet:Backlog.Modules.Sync.Adapters.UnitTests.NotificationSyncTests.A_reply_from_a_paired_device_is_accepted, seam:dotnet:Backlog.Modules.Sync.Adapters.UnitTests.NotificationSyncTests.A_reply_from_a_device_not_paired_now_is_rejected_and_the_question_can_be_answered_again]
```

The system SHALL accept a valid reply from any paired viewer instance, critical questions included, unless the question says `answerOn: owner`.

#### Scenario: An owner-only question

- **Given** an Open question that says `answerOn: owner`
- **When** the person replies on the phone
- **Then** the owner rejects the reply
- **And** the question stays Open for Desktop A to answer

#### Scenario: A reply from a revoked device leaves the question open

- **Given** a phone revoked after it pulled an Open question
- **When** the phone's reply reaches Desktop A
- **Then** the owner rejects the reply as from a device not paired now
- **And** the question stays Open

### Requirement: An invalid reply can be sent again

```meta
type: requirement
tests: [integration:dotnet:Backlog.Sync.Api.UnitTests.NotificationExchangeTests.A_reply_that_does_not_fit_is_rejected_as_invalid_and_the_viewer_can_reply_again, seam:dotnet:Backlog.Mobile.UI.UnitTests.NotificationScreenTests.A_rejected_reply_says_why_and_offers_the_answer_again, seam:dotnet:Backlog.Modules.Notifications.UnitTests.NotificationCentreTests.An_invalid_answer_is_rejected_with_its_reason_and_the_question_stays_open]
```

The system SHALL reject a reply that does not fit the answer spec with its reason, and let the viewer reply again.

#### Scenario: An open answer that is too long

- **Given** an open question with a length limit of 200 characters
- **When** a viewer sends 250 characters
- **Then** the reply is rejected as too long
- **And** the viewer can send a shorter one

### Requirement: A dictated answer is sent only when the person sends it

```meta
type: requirement
tests: [seam:dotnet:Backlog.Mobile.UI.UnitTests.NotificationScreenTests.Dictating_an_open_answer_adds_the_words_and_sends_nothing_until_send, seam:dotnet:Backlog.Mobile.UI.UnitTests.NotificationPagerScreenTests.Dictating_on_the_pager_fills_the_box_and_waits_for_send]
```

The system SHALL add the words heard while the person dictates into an answer box to that box, and SHALL send the reply only when the person presses Send.

#### Scenario: Dictating an open answer on the phone

- **Given** an Open question with an open answer that the phone may answer
- **When** the person dictates "ja" into the answer box
- **Then** the box reads "ja" with no reply queued
- **And** pressing Send queues the reply

### Requirement: A viewer acknowledges an alert through its owner

```meta
type: requirement
related: [.devbook/domain/notifications/domain.md#acknowledgement, .devbook/domain/notifications/domain.invariants.md#invariant-an-acknowledgement-settles-only-an-open-alert, .devbook/architecture/adr/0039-notifications-are-an-owned-document-kind-and-push-only-nudges.md]
tests: [integration:dotnet:Backlog.Sync.Api.UnitTests.NotificationExchangeTests.An_acknowledgement_from_the_phone_settles_the_alert_on_every_device, integration:dotnet:Backlog.Sync.Api.UnitTests.NotificationExchangeTests.Dismissed_on_two_devices_the_owner_takes_the_first_and_ignores_the_second, integration:dotnet:Backlog.Sync.Api.UnitTests.NotificationExchangeTests.The_alert_closed_first_rejects_the_acknowledgement_as_closed, seam:dotnet:Backlog.Modules.Notifications.UnitTests.NotificationsTests.Dismissing_an_alert_on_the_phone_marks_it_acknowledged_with_the_phone, seam:dotnet:Backlog.Modules.Notifications.UnitTests.NotificationsTests.Dismissed_on_two_devices_the_owner_takes_the_first_and_ignores_the_second, seam:dotnet:Backlog.Modules.Notifications.UnitTests.NotificationsTests.The_alert_closed_first_rejects_the_acknowledgement_as_closed, seam:dotnet:Backlog.Modules.Sync.Adapters.UnitTests.NotificationSyncTests.An_acknowledgement_from_the_phone_is_taken_while_only_an_alert_is_open, seam:dotnet:Backlog.Modules.Sync.Adapters.UnitTests.NotificationSyncTests.The_owner_is_offline_and_takes_the_acknowledgement_when_it_wakes, seam:dotnet:Backlog.Mobile.UI.UnitTests.NotificationPagerScreenTests.Dismissing_an_alert_on_the_phone_queues_one_acknowledgement_and_it_leaves_the_stack, seam:dotnet:Backlog.Mobile.UI.UnitTests.NotificationScreenTests.The_owner_is_offline_and_a_dismiss_delivers_on_wake, seam:dotnet:Backlog.Mobile.UI.UnitTests.NotificationScreenTests.The_phone_is_offline_and_the_dismiss_waits_in_the_outbox_sending, seam:dotnet:Backlog.Mobile.UI.UnitTests.NotificationScreenTests.The_alert_closed_first_and_every_device_shows_closed, seam:dotnet:Backlog.Mobile.UI.UnitTests.NotificationPagerScreenTests.Refused_by_cloud_sync_returns_the_alert_to_the_stack_with_the_reason]
```

The system SHALL let any paired viewer acknowledge an open alert, mark it Acknowledged only when its owner takes the acknowledgement, then move it from every device's open stack to settled.

#### Scenario: Dismissing an alert on the phone

- **Given** Desktop A owns an open alert
- **When** the person taps Dismiss on it in the phone's pager
- **Then** Desktop A marks the alert Acknowledged
- **And** it leaves every device's open notifications

#### Scenario: The owner is offline

- **Given** Desktop A owns an open alert and is asleep
- **When** the person taps Dismiss on the phone
- **Then** the phone's detail reads "delivers on wake"
- **And** Desktop A marks it Acknowledged when it wakes

#### Scenario: The phone is offline

- **Given** the phone has no network
- **When** the person taps Dismiss on an open alert
- **Then** the acknowledgement waits in the outbox with the detail reading "Sending"

#### Scenario: The alert closed first

- **Given** an acknowledgement from the phone is on its way
- **When** the publisher closes the alert before Desktop A takes the acknowledgement
- **Then** the acknowledgement is rejected as closed
- **And** every device shows the alert Closed

#### Scenario: Refused by cloud sync

- **Given** an acknowledgement in the phone's outbox
- **When** cloud sync refuses it
- **Then** the alert returns to the phone's stack with the reason

#### Scenario: Dismissed on two devices

- **Given** an open alert owned by Desktop A
- **When** the phone and Desktop B both acknowledge it
- **Then** Desktop A takes the first and ignores the second

### Requirement: The phone marks a notification its owner stopped refreshing as stale

```meta
type: requirement
related: [.devbook/domain/notifications/context.md#owner-screens, .devbook/domain/notifications/requirements.md#requirement-a-stale-card-is-dismissed-on-the-phone-alone]
tests: [seam:dotnet:Backlog.Mobile.UI.UnitTests.NotificationStaleTests.A_sleeping_owner_within_two_refreshes, seam:dotnet:Backlog.Mobile.UI.UnitTests.NotificationStaleTests.An_owner_that_stopped_refreshing]
```

The system SHALL show on the phone an open notification its owner last pushed more than 14 days ago as stale, still listed, and SHALL leave it out of the pager's count.

#### Scenario: A sleeping owner within two refreshes

- **Given** Desktop A owns an Open question it last pushed 13 days ago
- **When** the person opens Notifications on the phone
- **Then** the card waits, reads "delivers on wake" and is counted

#### Scenario: An owner that stopped refreshing

- **Given** Desktop A owns an Open question it last pushed 15 days ago
- **When** the person opens Notifications on the phone
- **Then** the card is listed as stale, offers Dismiss and is not counted

### Requirement: A stale card is dismissed on the phone alone

```meta
type: requirement
related: [.devbook/domain/notifications/context.md#owner-screens, .devbook/domain/notifications/requirements.md#requirement-a-viewer-acknowledges-an-alert-through-its-owner]
tests: [seam:dotnet:Backlog.Mobile.UI.UnitTests.NotificationStaleTests.Dismissing_a_stale_card, seam:dotnet:Backlog.Mobile.UI.UnitTests.NotificationStaleTests.The_owner_pushes_it_again]
```

The system SHALL let the person dismiss a stale card from the phone without a reply or an acknowledgement, and SHALL bring the card back once its owner pushes it again.

#### Scenario: Dismissing a stale card

- **Given** a stale Open alert owned by Desktop A
- **When** the person taps Dismiss on its card
- **Then** the card leaves the phone's list with nothing queued in the device outbox

#### Scenario: The owner pushes it again

- **Given** the person dismissed a stale Open question owned by Desktop A
- **When** Desktop A pushes the question again
- **Then** the card is back on the phone as waiting

### Requirement: A question is hidden on the phone alone

```meta
type: requirement
related: [.devbook/domain/notifications/context.md#owner-screens, .devbook/domain/notifications/requirements.md#requirement-hidden-questions-can-be-shown-again, .devbook/domain/notifications/domain.invariants.md#invariant-only-the-owner-instance-changes-a-notification]
tests: [seam:dotnet:Backlog.Mobile.UI.UnitTests.NotificationHiddenTests.Hiding_a_question_only_its_owner_answers, seam:dotnet:Backlog.Mobile.UI.UnitTests.NotificationHiddenTests.The_owner_pushes_a_hidden_question_again, seam:dotnet:Backlog.Mobile.UI.UnitTests.NotificationHiddenTests.The_app_restarts_with_a_question_hidden]
```

The system SHALL let the person hide a waiting question on the phone without sending anything, and SHALL leave it out of the pager and every count until it is shown again or settles.

#### Scenario: Hiding a question only its owner answers

- **Given** an Open question that only Desktop A answers
- **When** the person taps Hide on this phone
- **Then** the question leaves the pager and its counts with nothing queued in the device outbox

#### Scenario: The owner pushes a hidden question again

- **Given** a question hidden on the phone
- **When** Desktop A pushes it again with a later stamp
- **Then** it stays hidden

#### Scenario: The app restarts with a question hidden

- **Given** a question hidden on the phone
- **When** the app starts again
- **Then** it is still hidden

### Requirement: A hidden question stays out of the tray

```meta
type: requirement
related: [.devbook/domain/notifications/context.md#owner-screens, .devbook/domain/notifications/requirements.md#requirement-a-question-is-hidden-on-the-phone-alone]
tests: [seam:dotnet:Backlog.Mobile.UI.UnitTests.PushTrayTests.A_push_for_a_hidden_question, seam:dotnet:Backlog.Mobile.UI.UnitTests.NotificationHiddenTests.Hiding_a_question_the_tray_shows]
```

The system SHALL keep a question hidden on the phone out of the Android tray while it is open.

#### Scenario: A push for a hidden question

- **Given** an Open question hidden on the phone
- **When** a push for it arrives
- **Then** the tray shows no entry for it

#### Scenario: Hiding a question the tray shows

- **Given** a waiting question with an entry in the tray
- **When** the person hides it in the app
- **Then** its tray entry is removed

### Requirement: Hidden questions can be shown again

```meta
type: requirement
related: [.devbook/domain/notifications/context.md#owner-screens, .devbook/domain/notifications/requirements.md#requirement-a-question-is-hidden-on-the-phone-alone, .devbook/design/interaction-guidelines.md#phone-tab-bar]
tests: [seam:dotnet:Backlog.Mobile.UI.UnitTests.NotificationPagerScreenTests.Showing_the_hidden_questions_again, seam:dotnet:Backlog.Mobile.UI.UnitTests.NotificationScreenTests.Opening_a_hidden_question]
```

The system SHALL say at the end of the pager how many questions are hidden on the phone, and SHALL let the person show them again there or on a question's detail.

#### Scenario: Showing the hidden questions again

- **Given** two waiting questions hidden on the phone and nothing else waiting
- **When** the person taps Show again on the end screen
- **Then** both are back in the pager and can be answered

#### Scenario: Opening a hidden question

- **Given** a question hidden on the phone
- **When** the person opens its detail
- **Then** the card says it is hidden and offers Show again without answer controls

### Requirement: Clear all says what happens to each kind first

```meta
type: requirement
related: [.devbook/domain/notifications/context.md#owner-screens, .devbook/domain/notifications/requirements.md#requirement-clear-all-settles-alerts-and-hides-questions]
tests: [seam:dotnet:Backlog.Mobile.UI.UnitTests.NotificationPagerScreenTests.Asking_to_clear_a_mixed_stack, seam:dotnet:Backlog.Mobile.UI.UnitTests.NotificationPagerScreenTests.Cancelling_clear_all]
```

The system SHALL ask before Clear all on the phone, with the number of alerts, questions and stale cards it clears and what happens to each kind.

#### Scenario: Asking to clear a mixed stack

- **Given** two waiting alerts, two waiting questions and one stale card
- **When** the person taps Clear all
- **Then** the dialog counts each kind and says the questions stay open and unanswered on their desktop

#### Scenario: Cancelling clear all

- **Given** the Clear all dialog is open
- **When** the person cancels it
- **Then** every notification is as it was

### Requirement: Clear all settles alerts and hides questions

```meta
type: requirement
related: [.devbook/domain/notifications/context.md#owner-screens, .devbook/domain/notifications/requirements.md#requirement-a-viewer-acknowledges-an-alert-through-its-owner, .devbook/domain/notifications/requirements.md#requirement-a-question-is-hidden-on-the-phone-alone, .devbook/domain/notifications/requirements.md#requirement-a-stale-card-is-dismissed-on-the-phone-alone]
tests: [seam:dotnet:Backlog.Mobile.UI.UnitTests.NotificationHiddenTests.Confirming_clear_all, seam:dotnet:Backlog.Mobile.UI.UnitTests.NotificationPagerScreenTests.A_notification_arrives_while_the_dialog_is_open, seam:dotnet:Backlog.Mobile.UI.UnitTests.NotificationFilterScreenTests.Clearing_under_a_filter]
```

The system SHALL, on confirming Clear all, acknowledge each counted alert through its owner, hide each counted question on the phone, dismiss each counted stale card there, and leave every other notification alone.

#### Scenario: Confirming clear all

- **Given** two waiting alerts, two waiting questions and one stale card
- **When** the person confirms Clear all
- **Then** one acknowledgement per alert is queued, both questions are hidden and the stale card is gone

#### Scenario: A notification arrives while the dialog is open

- **Given** the Clear all dialog counts one question
- **When** a second question arrives before the person confirms
- **Then** only the counted question is hidden

#### Scenario: Clearing under a filter

- **Given** From keeps one waiting question and leaves another out
- **When** the person confirms Clear all
- **Then** only the question the filter keeps is hidden

### Requirement: The owner publishes the repository a notification is about

```meta
type: requirement
related: [.devbook/domain/notifications/context.md#owner-screens, .devbook/architecture/adr/0039-notifications-are-an-owned-document-kind-and-push-only-nudges.md, .devbook/architecture/adr/0092-the-brain-a-personal-devbook-and-its-own-context.md]
tests: [seam:dotnet:Backlog.Modules.Sync.Adapters.UnitTests.NotificationSyncTests.A_push_carries_the_repository_the_owner_worked_out, seam:dotnet:Backlog.Modules.Sync.Adapters.UnitTests.NotificationSyncTests.A_notification_the_owner_could_not_work_out_is_pushed_with_no_repository, integration:dotnet:Backlog.Sync.Api.UnitTests.NotificationExchangeTests.The_repository_the_owner_published_reaches_the_phone_untouched]
```

The system SHALL publish with each notification the owner pushes the repository it is about, as the alias the owner's header shows, or the Brain for one about no repository, and neither when the owner cannot work it out.

#### Scenario: A run's validation question

- **Given** Desktop A aliases its clone of `JSdotNet/Backlog` as "Backlog"
- **When** a run in that clone reaches Personal Validation and Desktop A pushes its question
- **Then** the published question names the repository "Backlog"

#### Scenario: A pairing question

- **Given** a device redeems Desktop A's pairing code
- **When** Desktop A pushes "Pair *device name*?"
- **Then** the published question is the Brain's

#### Scenario: The repository cannot be worked out

- **Given** Desktop A cannot read the source that would name a notification's repository
- **When** it pushes the notification
- **Then** the published notification names neither a repository nor the Brain

#### Scenario: An owner from before the repository was published

- **Given** a notification an older owner pushed without a repository
- **When** the phone reads it
- **Then** its repository reads as not known

### Requirement: The phone filters its notifications by system and repository

```meta
type: requirement
related: [.devbook/domain/notifications/domain.md#origin, .devbook/domain/notifications/context.md#owner-screens]
tests: [seam:dotnet:Backlog.Mobile.UI.UnitTests.NotificationFilterScreenTests.Picking_a_system_narrows_the_pagers_stack_and_its_position, seam:dotnet:Backlog.Mobile.UI.UnitTests.NotificationFilterScreenTests.Picking_the_brain_keeps_the_pairing_question_and_the_not_known_and_drops_the_repositorys]
```

The system SHALL let the person narrow the phone's notification pager by From, the system a notification came from, and by Repository, keeping one whose repository is not known under every Repository choice.

#### Scenario: Picking a system

- **Given** the phone holds open questions from Claude Code and from spec-manager
- **When** the person picks Claude Code under From
- **Then** the pager's stack, its position and its end screen count only Claude Code's waiting questions

#### Scenario: Picking the Brain

- **Given** the phone holds a pairing question and a question about the repository "Backlog"
- **When** the person picks Brain under Repository
- **Then** the pager shows the pairing question and not the one about "Backlog"

#### Scenario: A repository not known

- **Given** a notification whose repository is not known
- **When** the person picks any choice under Repository
- **Then** the notification is still shown

### Requirement: Each phone filter counts what it keeps and shows only a real choice

```meta
type: requirement
related: [.devbook/domain/notifications/requirements.md#requirement-phone-filters-never-hide-what-waits]
tests: [seam:dotnet:Backlog.Mobile.UI.UnitTests.NotificationFilterScreenTests.Each_option_counts_what_it_keeps_under_the_other_filter, seam:dotnet:Backlog.Mobile.UI.UnitTests.NotificationFilterScreenTests.An_option_whose_notifications_are_all_settled_stays_and_counts_zero, seam:dotnet:Backlog.Mobile.UI.UnitTests.NotificationFilterScreenTests.A_filter_with_one_option_is_not_shown, seam:dotnet:Backlog.Mobile.UI.UnitTests.NotificationFilterScreenTests.No_filter_button_with_one_system_and_no_repository]
```

The system SHALL show beside each option of a phone filter how many waiting notifications it would keep under the other filter, and SHALL not show a filter with fewer than two options.

#### Scenario: Counts under the other filter

- **Given** Repository is set to "Backlog", which holds two waiting Claude Code notifications and one from spec-manager
- **When** the person opens From
- **Then** Claude Code reads 2 and spec-manager reads 1

#### Scenario: A settled notification

- **Given** the only spec-manager notification on the phone has been answered
- **When** the person opens From
- **Then** spec-manager is still offered and reads 0

#### Scenario: One system only

- **Given** every notification on the phone came from Claude Code
- **When** the person opens the Notifications screen
- **Then** no From filter is shown

### Requirement: The phone remembers its filters until the person clears them

```meta
type: requirement
tests: [seam:dotnet:Backlog.Mobile.UI.UnitTests.NotificationFilterScreenTests.A_choice_made_in_an_earlier_launch_narrows_the_pager, seam:dotnet:Backlog.Mobile.UI.UnitTests.NotificationFilterScreenTests.Under_a_filter_the_panel_offers_clear_filters_which_clears_them, seam:dotnet:Backlog.Mobile.UI.UnitTests.NotificationFilterScreenTests.A_filter_that_leaves_nothing_says_so_and_clear_filters_shows_everything_again]
```

The system SHALL keep the phone's From and Repository choices on the device across restarts, and SHALL set both back to All when the person presses Clear filters.

#### Scenario: Filters survive a restart

- **Given** the person picked Claude Code under From
- **When** they close the app and open it again on the Notifications screen
- **Then** From still reads Claude Code
- **And** the pager holds only Claude Code's waiting questions

#### Scenario: A filter that leaves nothing

- **Given** the person picked a system no notification comes from any longer
- **When** the screen has nothing left to show
- **Then** it shows an empty state with Clear filters instead of "No notifications"
- **And** pressing Clear filters brings back everything that waits

### Requirement: Phone filters never hide what waits

```meta
type: requirement
tests: [seam:dotnet:Backlog.Mobile.UI.UnitTests.NotificationFilterScreenTests.Under_a_filter_the_button_is_active_and_its_badge_counts_what_waits_elsewhere, seam:dotnet:Backlog.Mobile.UI.UnitTests.NotificationFilterScreenTests.A_filter_that_hides_nothing_waiting_draws_no_badge_and_still_says_it_is_on]
```

The system SHALL mark the phone's filter button, visibly and in its accessible name, while a filter narrows the screen, count on it the waiting items the filters leave out, and still push every notification.

#### Scenario: A question outside the filter

- **Given** the person picked spec-manager under From, which leaves out two of three waiting notifications
- **When** Desktop A publishes a Claude Code question
- **Then** the phone's tray shows it and the filter button reads 3, though the pager does not hold it

#### Scenario: A filter that leaves nothing waiting out

- **Given** every waiting notification came from Claude Code and a settled one from spec-manager
- **When** the person picks Claude Code under From
- **Then** the filter button says that filters are on without a number

### Requirement: Android is the only phone platform

```meta
type: requirement
tests: [integration:dotnet:Backlog.Sync.Api.UnitTests.NotificationPushEndpointTests.A_published_notification_is_pushed_to_its_owner_once, integration:dotnet:Backlog.Sync.Api.UnitTests.NotificationPushEndpointTests.The_hub_is_sent_a_data_only_fcm_v1_message_at_high_priority, unit:dotnet:Backlog.Mobile.UI.UnitTests.PushActionsTests, unit:dotnet:Backlog.Mobile.UI.UnitTests.PushTrayTests, unit:dotnet:Backlog.Mobile.UI.UnitTests.PushMessageTests, unit:dotnet:Backlog.Mobile.UI.UnitTests.NotificationOpenRequestTests]
```

The system SHALL deliver notifications to a phone only on Android.

#### Scenario: A phone receives a question

- **Given** a paired Android phone
- **When** Desktop A publishes a single-choice question with up to three choices
- **Then** the phone shows an OS notification with one action per choice

#### Scenario: A question the tray cannot answer whole

- **Given** a paired Android phone
- **When** Desktop A publishes a multiple-choice question
- **Then** the phone shows an OS notification with no actions
- **And** a tap opens the question in the app

### Requirement: A reply from the tray is queued like one made in the app

```meta
type: requirement
related: [.devbook/domain/notifications/context.md#owner-screens, .devbook/domain/notifications/domain.md#reply, .devbook/architecture/adr/0039-notifications-are-an-owned-document-kind-and-push-only-nudges.md]
tests: [seam:dotnet:Backlog.Mobile.UI.UnitTests.PushReplyTests.A_tapped_choice_queues_a_reply_with_that_choice, seam:dotnet:Backlog.Mobile.UI.UnitTests.PushReplyTests.An_inline_reply_queues_the_typed_text]
```

The system SHALL queue an answer given in the phone's tray, tapped or typed, in the same outbox as a reply made in the app.

#### Scenario: Tapping a choice in the tray

- **Given** the tray shows a question with the choices Yes and No
- **When** the person taps Yes while the phone is offline
- **Then** the outbox holds one reply with Yes

#### Scenario: Typing in the tray

- **Given** the tray shows an open question
- **When** the person types an answer there
- **Then** the outbox holds one reply with the typed text

### Requirement: A question the phone cannot answer takes no reply from the tray

```meta
type: requirement
related: [.devbook/domain/notifications/requirements.md#requirement-a-reply-from-the-tray-is-queued-like-one-made-in-the-app]
tests: [seam:dotnet:Backlog.Mobile.UI.UnitTests.PushReplyTests.A_notification_the_phone_does_not_hold_queues_nothing, seam:dotnet:Backlog.Mobile.UI.UnitTests.PushReplyTests.A_question_settled_before_the_tap_queues_nothing, seam:dotnet:Backlog.Mobile.UI.UnitTests.PushReplyTests.A_choice_the_question_does_not_offer_queues_nothing]
```

The system SHALL queue no reply given in the phone's tray when the phone does not hold the question, holds it as settled, or finds an answer the question does not offer.

#### Scenario: The phone knows the question settled

- **Given** the tray still shows a question the phone has since pulled as settled
- **When** the person taps a choice in the tray
- **Then** no reply is queued

#### Scenario: A question the phone does not hold

- **Given** the tray shows a question the phone does not hold
- **When** the person taps a choice in the tray
- **Then** no reply is queued

## Asking from the contexts

```meta
type: requirements
related: [.devbook/domain/notifications/features.md#asking-from-the-contexts, .devbook/domain/notifications/context.md]
```

> What the contexts that publish promise the person.

### Requirement: A run at Personal Validation asks to be approved

```meta
type: requirement
related: [.devbook/domain/work/requirements.task.md#requirement-a-follow-up-is-filed-once-after-the-gated-entry, .devbook/architecture/adr/0094-agent-sessions-requests-dispatch-questions-loops-and-limits.md#17-a-question-or-a-gate-goes-to-the-project-manager-first]
tests: [integration:dotnet:Backlog.Modules.Sessions.UnitTests.ValidationQuestionTests.The_first_gate_report_with_a_handoff_asks_to_approve_the_run_with_the_handoff_as_its_body, integration:dotnet:Backlog.Modules.Sessions.UnitTests.ValidationQuestionTests.A_gate_that_goes_in_progress_with_no_links_and_no_handoff_asks_nothing_until_a_report_carries_one, integration:dotnet:Backlog.Modules.Sessions.UnitTests.ValidationQuestionTests.A_handoff_longer_than_the_body_holds_is_cut_to_fit_and_ends_with_a_line_that_says_so, integration:dotnet:Backlog.Modules.Sessions.UnitTests.ValidationQuestionTests.A_run_that_names_its_entry_is_offered_approve_approve_with_a_follow_up_revise_and_a_quiet_dismiss, integration:dotnet:Backlog.Modules.Sessions.UnitTests.ValidationQuestionTests.A_run_that_names_no_entry_is_offered_approve_revise_and_a_quiet_dismiss_with_no_follow_up, integration:dotnet:Backlog.Modules.Sessions.UnitTests.ValidationQuestionTests.The_body_carries_neither_the_repository_nor_what_each_answer_does, integration:dotnet:Backlog.Modules.Sessions.UnitTests.ValidationQuestionTests.Dismiss_records_nothing_on_the_runs_approval_and_marks_the_question_dismissed, integration:dotnet:Backlog.Modules.Sessions.UnitTests.ValidationQuestionTests.A_replayed_dismiss_leaves_the_run_unchanged, integration:dotnet:Backlog.Modules.Sessions.UnitTests.ValidationQuestionTests.A_dismiss_after_a_desktop_decision_leaves_that_decision_standing, integration:dotnet:Backlog.Modules.Sessions.UnitTests.ValidationQuestionTests.A_dismissed_question_is_not_asked_again_or_closed_for_the_same_attempt, integration:dotnet:Backlog.Modules.Sessions.UnitTests.ValidationQuestionTests.A_new_attempt_after_a_dismiss_asks_again, integration:dotnet:Backlog.Modules.Sessions.UnitTests.ValidationQuestionTests.A_revise_round_decided_at_the_desktop_after_a_dismiss_asks_again, integration:dotnet:Backlog.Modules.Sessions.UnitTests.ValidationQuestionTests.A_gate_reported_twice_with_its_handoff_asks_once, integration:dotnet:Backlog.Modules.Sessions.UnitTests.ValidationQuestionTests.After_a_revise_round_the_gate_asks_again_with_only_the_new_attempts_handoff, integration:dotnet:Backlog.Modules.Sessions.UnitTests.ValidationQuestionTests.Re_reporting_the_gate_after_it_was_approved_asks_nothing_more, integration:dotnet:Backlog.Modules.Sessions.UnitTests.ValidationQuestionTests.The_answer_is_recorded_on_the_run_as_its_gate_decision, integration:dotnet:Backlog.Modules.Sessions.UnitTests.ValidationQuestionTests.Approve_with_a_follow_up_files_one_entry_after_the_gated_entry_and_records_its_id, integration:dotnet:Backlog.Modules.Sessions.UnitTests.ValidationQuestionTests.A_follow_up_answer_delivered_twice_leaves_the_run_unchanged_and_files_no_second_entry, integration:dotnet:Backlog.Modules.Sessions.UnitTests.ValidationQuestionTests.A_follow_up_whose_gated_entry_is_gone_records_the_approval_with_the_words_and_no_follow_up, integration:dotnet:Backlog.Modules.Sessions.UnitTests.ValidationQuestionTests.A_replayed_answer_changes_nothing_and_the_next_gate_asks_again, integration:dotnet:Backlog.Modules.Sessions.UnitTests.ValidationQuestionTests.A_decision_the_desktop_recorded_after_the_question_wins_over_a_late_answer_and_files_nothing, integration:dotnet:Backlog.Modules.Sessions.UnitTests.ValidationQuestionTests.A_desktop_decision_taken_while_the_follow_up_is_filed_stands, integration:dotnet:Backlog.Modules.Sessions.UnitTests.ValidationQuestionTests.The_gate_moving_on_at_the_desktop_closes_the_unanswered_question, integration:dotnet:Backlog.Modules.Sessions.UnitTests.ValidationQuestionTests.The_body_carries_the_ready_output_and_a_line_per_earlier_reported_stage_before_the_handoff, integration:dotnet:Backlog.Modules.Sessions.UnitTests.ValidationQuestionTests.A_stage_after_the_gate_takes_no_line_and_one_reported_without_output_says_no_evidence_was_reported, integration:dotnet:Backlog.Modules.Sessions.UnitTests.ValidationQuestionTests.The_summary_states_ready_the_stages_without_evidence_verify_and_the_screenshots, integration:dotnet:Backlog.Modules.Sessions.UnitTests.ValidationQuestionTests.The_pull_request_size_read_within_the_budget_is_listed_under_changes_and_in_the_summary, integration:dotnet:Backlog.Modules.Sessions.UnitTests.ValidationQuestionTests.A_pull_request_whose_size_is_not_read_says_so_under_changes, integration:dotnet:Backlog.Modules.Sessions.UnitTests.ValidationQuestionTests.A_web_link_an_earlier_stage_recorded_is_listed_after_the_gates_own_once_and_a_desktop_only_one_is_not, integration:dotnet:Backlog.Modules.Sessions.UnitTests.ValidationQuestionTests.A_stages_line_is_capped_and_ends_with_an_ellipsis, integration:dotnet:Backlog.Modules.Sessions.UnitTests.ValidationQuestionTests.With_the_ready_output_and_the_stages_the_body_still_fits_and_ends_with_the_truncation_line, integration:dotnet:Backlog.Modules.Sessions.UnitTests.ValidationQuestionTests.With_no_reported_stage_the_stages_section_holds_no_fence, integration:dotnet:Backlog.Modules.Sessions.UnitTests.ValidationQuestionTests.A_body_cut_among_the_stages_closes_their_fence_after_a_whole_line_and_stays_within_the_bound, integration:dotnet:Backlog.Modules.Sessions.UnitTests.RunStagesContractTests.The_stages_a_question_lists_are_the_steps_the_cards_draw, seam:dotnet:Backlog.UI.Components.UnitTests.RunStagesTests.A_stages_fence_draws_steps_with_the_blocked_and_the_evidence_free_ones_open, seam:dotnet:Backlog.UI.Components.UnitTests.RunStagesTests.Opening_the_report_of_a_stage, seam:dotnet:Backlog.Modules.Notifications.UnitTests.NotificationCardTests.A_run_stages_fence_in_the_body_draws_steps_and_opening_one_answers_nothing, seam:dotnet:Backlog.Mobile.UI.UnitTests.NotificationStagesCardTests.The_stages_are_steps_and_an_opened_report_stays_open_when_the_card_renders_again, integration:dotnet:Backlog.Modules.Sessions.UnitTests.ValidationQuestionTests.A_link_only_the_desktop_can_open_is_left_out_and_a_web_link_is_listed_after_the_pull_request, integration:dotnet:Backlog.Modules.Sessions.UnitTests.ValidationQuestionTests.With_only_desktop_only_links_the_body_has_no_review_links_heading, integration:dotnet:Backlog.Modules.Sessions.UnitTests.ValidationQuestionTests.A_report_with_only_desktop_only_links_and_no_handoff_still_asks_once, seam:dotnet:Backlog.Modules.Sessions.UnitTests.Mcp.SurfaceToolsTests.Get_run_carries_the_gate_decision_the_answer_chosen_and_the_follow_up_entry, integration:dotnet:Backlog.Modules.Sessions.UnitTests.ValidationQuestionTests.The_pull_request_the_gate_passes_comes_first_under_its_own_heading_in_the_order_sent, integration:dotnet:Backlog.Modules.Sessions.UnitTests.ValidationQuestionTests.A_pull_request_the_run_recorded_earlier_is_shown_when_the_gate_passes_none, integration:dotnet:Backlog.Modules.Sessions.UnitTests.ValidationQuestionTests.With_a_pull_request_approving_reads_as_marking_it_ready_and_without_one_it_is_still_opened_at_the_desktop, unit:dotnet:Backlog.Modules.Sessions.UnitTests.ReviewLinksTests.An_address_only_this_machine_can_open_is_desktop_only, unit:dotnet:Backlog.Modules.Sessions.UnitTests.ReviewLinksTests.A_github_pull_request_address_is_the_pull_request, unit:dotnet:Backlog.Modules.Sessions.UnitTests.ReviewLinksTests.Any_other_address_is_a_page_anyone_can_open, integration:dotnet:Backlog.Modules.Sessions.UnitTests.ValidationQuestionTests.A_run_whose_pull_request_already_merged_or_closed_asks_nothing_at_its_gate, integration:dotnet:Backlog.Modules.Sessions.UnitTests.ValidationQuestionTests.A_run_whose_pull_request_ended_stays_armed_and_asks_once_a_later_report_reads_it_open_or_unread, integration:dotnet:Backlog.Modules.Sessions.UnitTests.ValidationQuestionTests.A_run_whose_pull_request_is_open_a_draft_or_unread_asks_as_before, integration:dotnet:Backlog.Modules.Sessions.UnitTests.ValidationQuestionTests.A_pull_request_read_that_fails_asks_as_before_and_a_run_with_none_reads_nothing, integration:dotnet:Backlog.Modules.Sessions.UnitTests.ValidationQuestionTests.A_pull_request_read_that_outlasts_the_gates_budget_asks_as_before, integration:dotnet:Backlog.Modules.Sessions.UnitTests.ValidationQuestionTests.The_gates_budget_is_for_every_pull_request_the_run_recorded_together_not_for_each, integration:dotnet:Backlog.Modules.Sessions.UnitTests.ValidationQuestionScreenshotTests.Eight_small_pngs_a_seven_megabyte_png_and_a_webm_give_the_six_newest_pngs, integration:dotnet:Backlog.Modules.Sessions.UnitTests.ValidationQuestionScreenshotTests.A_file_of_exactly_five_megabytes_is_named_and_one_byte_more_is_not, integration:dotnet:Backlog.Modules.Sessions.UnitTests.ValidationQuestionScreenshotTests.Jpeg_and_webp_screenshots_are_named_with_their_types, integration:dotnet:Backlog.Modules.Sessions.UnitTests.ValidationQuestionScreenshotTests.A_missing_file_a_repeated_path_and_a_path_outside_the_worktree_are_skipped, integration:dotnet:Backlog.Modules.Sessions.UnitTests.ValidationQuestionScreenshotTests.The_question_names_the_screenshots_on_its_draft_and_leaves_the_body_to_the_exchange, integration:dotnet:Backlog.Modules.Notifications.UnitTests.Sync.NotificationScreenshotOwnerTests.The_pushed_body_opens_with_the_screenshots_and_then_the_handoff, integration:dotnet:Backlog.Modules.Notifications.UnitTests.Sync.NotificationScreenshotOwnerTests.A_body_cut_to_its_bound_keeps_every_screenshot, integration:dotnet:Backlog.Modules.Sync.Adapters.UnitTests.NotificationScreenshotTests.Every_screenshot_is_uploaded_before_the_notification_that_names_it_is_pushed, integration:dotnet:Backlog.Sync.Api.UnitTests.NotificationExchangeTests.A_questions_screenshot_reaches_the_phone_byte_for_byte, seam:dotnet:Backlog.Mobile.UI.UnitTests.NotificationScreenshotCardTests.Both_listed_screenshots_show_above_the_handoff, seam:dotnet:Backlog.Mobile.UI.UnitTests.NotificationScreenshotCardTests.An_id_the_notification_does_not_list_shows_its_name_and_is_not_fetched, seam:dotnet:Backlog.Mobile.UI.UnitTests.NotificationScreenshotCardTests.A_failed_fetch_shows_the_file_name, seam:dotnet:Backlog.Mobile.UI.UnitTests.NotificationScreenshotCardTests.Bytes_whose_hash_does_not_match_the_list_show_the_file_name, seam:dotnet:Backlog.Mobile.UI.UnitTests.NotificationScreenshotCardTests.A_notification_older_than_thirty_days_shows_the_file_names_without_fetching, seam:dotnet:Backlog.Modules.Notifications.UnitTests.NotificationCentreScreenTests.The_owners_card_draws_its_screenshots_from_its_files_above_the_handoff, seam:dotnet:Backlog.Mobile.UI.UnitTests.NotificationScreenshotCardTests.A_markdown_view_without_the_hook_shows_the_name_and_requests_nothing, integration:dotnet:Backlog.Modules.Sessions.UnitTests.ValidationQuestionScreenshotTests.Six_screenshots_and_an_over_long_handoff_still_end_with_the_truncation_line_once_pushed, seam:dotnet:Backlog.Modules.Notifications.UnitTests.NotificationCentreScreenTests.The_owners_card_draws_two_files_with_the_same_bytes_once_as_the_phone_does, integration:dotnet:Backlog.Modules.Sessions.UnitTests.ValidationQuestionTests.A_gate_held_for_the_project_manager_asks_the_person_nothing_while_it_holds, integration:dotnet:Backlog.Modules.Sessions.UnitTests.ValidationQuestionTests.Only_the_gates_report_reads_the_project_managers_hold, integration:dotnet:Backlog.Modules.Sessions.UnitTests.ValidationQuestionTests.A_held_question_is_asked_once_with_its_handoff_when_the_hold_ends_undecided, integration:dotnet:Backlog.Modules.Sessions.UnitTests.ValidationQuestionTests.A_held_question_whose_approval_the_project_manager_decided_is_never_asked, integration:dotnet:Backlog.Modules.Sessions.UnitTests.ValidationQuestionTests.A_held_question_whose_gate_moved_on_is_never_asked, integration:dotnet:Backlog.Modules.Sessions.UnitTests.ValidationQuestionTests.The_next_visit_after_a_held_attempt_asks_afresh, integration:dotnet:Backlog.Modules.Sessions.UnitTests.ValidationQuestionTests.A_hold_already_over_when_the_gate_reports_asks_at_once, integration:dotnet:Backlog.Modules.Sessions.UnitTests.ValidationQuestionTests.A_held_question_whose_publish_failed_stays_held_and_is_asked_by_the_next_call, integration:dotnet:Backlog.Modules.Sessions.UnitTests.ValidationQuestionTests.With_nothing_held_the_ask_is_settled, seam:dotnet:Backlog.Modules.Factory.UnitTests.Sequencing.ProjectManagerGatesTests.Personal_validation_whose_hold_ended_undecided_is_asked_of_the_person_once, seam:dotnet:Backlog.Modules.Factory.UnitTests.Sequencing.ProjectManagerGatesTests.Personal_validation_the_project_manager_decided_is_never_asked_of_the_person, seam:dotnet:Backlog.Modules.Factory.UnitTests.Sequencing.ProjectManagerGatesTests.The_watch_asks_the_person_once_for_a_hold_that_ended_while_nothing_waited, seam:dotnet:Backlog.Modules.Factory.UnitTests.Sequencing.ProjectManagerGatesTests.A_held_question_whose_ask_did_not_settle_is_asked_again_at_the_next_look, seam:dotnet:Backlog.Modules.Factory.UnitTests.Sequencing.ProjectManagerGatesTests.A_project_manager_that_decides_no_gates, seam:dotnet:Backlog.Modules.Factory.UnitTests.Sequencing.ProjectManagerGatesTests.A_project_manager_that_stops_deciding_gates]
```

The system SHALL ask "*run* · Approve or revise", its body the evidence then the gate handoff, once a run's Personal Validation has reported a handoff and no project manager holds it, and record the answer as the run's gate decision.

#### Scenario: The handoff is the body

Proved by: scenarios.md#the-run-asks-to-be-approved

#### Scenario: A gate the project manager holds

- **Given** a run whose Personal Validation a project manager holds for one tick
- **When** the gate reports its handoff
- **Then** nothing is asked until the hold ends
- **And** the person is asked once if the project manager decided nothing, and never if it decided

#### Scenario: A project manager that decides no gates

- **Given** the repository's project manager checked in as deciding no gates
- **When** a run's Personal Validation reports its handoff
- **Then** the person is asked at once

#### Scenario: A project manager that stops deciding gates

- **Given** a run whose Personal Validation question is held for the project manager
- **When** the project manager checks in as deciding no gates
- **Then** the person is asked once, at that check-in

#### Scenario: The evidence on earlier stages

- **Given** a run whose earlier stages reported their outcomes
- **When** its Personal Validation stage reports only a status line
- **Then** the body lists Ready's open items before that status line
- **And** a row of steps shows each stage's name and how it ended

#### Scenario: A stage that reported no evidence

- **Given** a delivery run whose Scope stage is done with no output
- **When** its Personal Validation stage reports its handoff
- **Then** the Scope step starts open, saying no evidence was reported

#### Scenario: Opening the report of a stage

- **Given** a validation question whose Review step is closed
- **When** the person presses that step
- **Then** what Review reported shows under the steps
- **And** a second press closes it

#### Scenario: A run with no screenshot

- **Given** a delivery run that recorded no screenshot
- **When** its Personal Validation stage reports its handoff
- **Then** the body says nothing on the run was verified on screen

#### Scenario: The summary states the decision state

- **Given** a delivery run with a stage that reported no evidence and no screenshot
- **When** its Personal Validation stage reports its handoff
- **Then** the summary counts that stage as one without evidence and says there are no screenshots

#### Scenario: The size of the change

- **Given** a delivery run whose Personal Validation stage passes its draft pull request
- **When** Desktop A reads the pull request's size within the gate's read budget
- **Then** the body lists the lines it adds and removes under Changes and in the summary

#### Scenario: A size not read

- **Given** a delivery run whose Personal Validation stage passes its draft pull request
- **When** its size is not read within the gate's read budget
- **Then** the body lists the size as not read under Changes

#### Scenario: A gate that reports no handoff yet

- **Given** a delivery run whose Personal Validation stage went in progress with no links and no handoff text
- **When** nothing more is reported
- **Then** no question is asked until a report carries links or handoff text

#### Scenario: A handoff longer than the body holds

- **Given** a gate handoff longer than 32 KB
- **When** the question is asked
- **Then** the body holds the handoff cut to fit, ending with a line that says it was truncated

#### Scenario: The pull request comes first

- **Given** a delivery run at Personal Validation whose gate links the app, a draft pull request and a page
- **When** the question is asked
- **Then** its body opens with the pull request under "Pull request"
- **And** the summary says approving readies and may merge it

#### Scenario: A pull request an earlier stage linked

- **Given** a delivery run that linked its pull request on an earlier stage
- **When** its Personal Validation stage reports a handoff with no pull request link
- **Then** the body still shows that pull request first

#### Scenario: A run whose pull request already merged

- **Given** a delivery run whose pull request, linked on an earlier stage, has merged
- **When** its Personal Validation stage reports a handoff
- **Then** no question is asked
- **And** a later report asks it once the pull request reads open again

#### Scenario: A link only the desktop can open is left out

- **Given** a gate that reports a link to the running app on `localhost`, a `file:` evidence link and a web link
- **When** the question is asked
- **Then** its body lists the web link alone

#### Scenario: The run's screenshots open the body

- **Given** a run whose stages reported eight small `png` screenshots, a 7 MB `png` and a `.webm` recording
- **When** the question is asked
- **Then** its body opens with the six newest small screenshots before the handoff
- **And** the stage report finished before any upload

#### Scenario: The phone shows the screenshots

Proved by: scenarios.md#the-phone-shows-the-runs-screenshots

#### Scenario: Approved from the phone

Proved by: scenarios.md#an-approval-from-the-phone-is-the-runs-decision

#### Scenario: Approved with a follow-up

- **Given** a run at Personal Validation that names the entry it works
- **When** Desktop A accepts Approve + follow-up with "Add the docs screenshot"
- **Then** the run records the approval with those words
- **And** exactly one follow-up entry is filed after the gated entry

#### Scenario: A follow-up answer delivered twice

- **Given** an Approve + follow-up answer that already filed its follow-up entry
- **When** the answer is handed to the Sessions handler again
- **Then** the run is unchanged with no second entry filed

#### Scenario: Sent back to revise

- **Given** a delivery run at Personal Validation
- **When** the person answers Revise with "The toast overlaps the header"
- **Then** the run records a rejection with those words
- **And** the flow starts a revise round

#### Scenario: Rejected from an earlier question

- **Given** a validation question an earlier build asked, which still offered Reject
- **When** the person answers Reject
- **Then** the run records a rejection with none of the person's words
- **And** `execute-plan` blocks the entry instead of starting a revise round

#### Scenario: A run that names no entry

- **Given** a delivery run whose file names neither an entry id nor a plan and item
- **When** its Personal Validation stage reports a handoff
- **Then** the question offers Approve, Revise and Dismiss alone

#### Scenario: Dismissed

- **Given** a run at Personal Validation with its question open
- **When** the person answers Dismiss
- **Then** nothing is recorded on the run's approval
- **And** the question is not asked again for that attempt

#### Scenario: The desktop decided first

- **Given** an Open validation question the person approved at Desktop A
- **When** an Approve + follow-up answer from the phone arrives afterwards
- **Then** the desktop's decision stands with no follow-up entry filed

### Requirement: A redeemed pairing code is confirmed on the desktop that showed it

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Sync.Adapters.UnitTests.PairingSubjectsTests.A_device_this_desktops_code_paired_is_asked_about_here_only_as_allow_or_refuse, seam:dotnet:Backlog.Modules.Sync.Adapters.UnitTests.PairingSubjectsTests.Refuse_revokes_the_device_and_ends_the_pairing, seam:dotnet:Backlog.Modules.Sync.Adapters.UnitTests.PairingSubjectsTests.Allow_keeps_the_device_and_ends_the_pairing, seam:dotnet:Backlog.Modules.Sync.Adapters.UnitTests.PairingSubjectsTests.A_code_redeemed_in_its_last_seconds_is_still_asked_about, seam:dotnet:Backlog.Modules.Sync.Adapters.UnitTests.PairingSubjectsTests.The_probe_calls_a_pairing_ended_only_when_this_process_saw_it_end, seam:dotnet:Backlog.Modules.Sync.Adapters.UnitTests.PairingSubjectsTests.A_refusal_replayed_after_a_restart_revokes_from_the_source_key_and_a_device_already_gone_counts, seam:dotnet:Backlog.Modules.Sync.Adapters.UnitTests.DeviceStepUpTests.A_confirmed_refusal_revokes_the_device, seam:dotnet:Backlog.Modules.Sync.Adapters.UnitTests.DeviceStepUpTests.A_refusal_the_person_did_not_confirm_is_never_sent, seam:dotnet:Backlog.Modules.Sync.Adapters.UnitTests.DeviceStepUpTests.A_refusal_nobody_confirms_in_time_expires_and_is_never_sent, seam:dotnet:Backlog.Modules.Sync.Adapters.UnitTests.PairingSubjectsTests.A_refusal_not_confirmed_keeps_the_device_and_asks_to_refuse_it_again, seam:dotnet:Backlog.Modules.Sync.Adapters.UnitTests.PairingSubjectsTests.The_not_refused_alert_is_worded_by_why_Windows_Hello_did_not_confirm]
```

The system SHALL ask "Pair *device name*?" with Allow and Refuse, answerable only on the desktop whose code the device redeemed, revoking the device only when Windows Hello confirms a Refuse.

#### Scenario: A device the person does not know

- **Given** a device called "Unknown" redeemed Desktop A's pairing code
- **When** the person answers Refuse and confirms it with Windows Hello
- **Then** the device is revoked and the pairing ends

#### Scenario: A refusal Windows Hello does not confirm

- **Given** the person answered Refuse to a device called "Unknown"
- **When** the Windows Hello prompt is cancelled or times out
- **Then** the device stays paired
- **And** a Warning alert worded by the cause asks the person to refuse it again

### Requirement: A remark left elsewhere raises an alert

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Devbook.UnitTests.RemarkNotificationStoreTests.A_remark_left_on_another_device_raises_an_info_alert_about_it_linking_to_its_chapter, seam:dotnet:Backlog.Modules.Devbook.UnitTests.RemarkNotificationStoreTests.A_remark_typed_here_a_draft_or_one_already_known_raises_no_alert, seam:dotnet:Backlog.Modules.Devbook.UnitTests.RemarkNotificationStoreTests.A_first_pull_of_old_remarks_raises_no_alert]
```

The system SHALL raise an info alert about a remark left on a Devbook chapter on another device, linking to the chapter, and SHALL raise none for a remark typed on the desktop itself.

#### Scenario: A remark from the laptop

- **Given** the person leaves a remark on "Storage and sync" on Desktop B
- **When** the remark syncs to Desktop A
- **Then** Desktop A raises an info alert about the remark that links to the chapter

### Requirement: A schedule or loop session that needs the person raises one alert

```meta
type: requirement
related: [.devbook/domain/sessions/requirements.md#schedules-and-their-runs, .devbook/domain/sessions/requirements.md#loop-sessions]
tests: [seam:dotnet:Backlog.Modules.Sessions.UnitTests.SessionAlertPublisherTests.The_Manager_stops_with_requests_waiting, seam:dotnet:Backlog.Modules.Sessions.UnitTests.SessionAlertPublisherTests.A_run_that_needs_you_is_published_once_however_many_sweeps_see_it, seam:dotnet:Backlog.Modules.Sessions.UnitTests.SessionAlertPublisherTests.A_stalled_loop_alerts_once_and_closes_when_it_checks_in_again, seam:dotnet:Backlog.Modules.Sessions.UnitTests.SessionAlertPublisherTests.Clearing_one_cause_leaves_the_others_open]
```

The system SHALL publish one Alert per cause when a schedule or a loop session needs the person, attributed to "Backlog · &lt;repository&gt; · Schedules" or "Backlog · Sessions", and SHALL close it when Sessions reports the cause cleared.

#### Scenario: The dispatcher stopped

- **Given** the Manager's session is archived while three session requests wait
- **When** Sessions publishes the alert
- **Then** the centre and Windows show "Session dispatcher stopped" from "Backlog · Sessions", with Open Sessions and Acknowledge

#### Scenario: The dispatcher is back

- **Given** an Open "Session dispatcher stopped" alert
- **When** a Manager checks in again
- **Then** the alert closes on every viewer

### Requirement: An alert's actions stay on its owner

```meta
type: requirement
related: [.devbook/domain/notifications/domain.md#alert-action]
tests: [integration:dotnet:Backlog.Sync.Api.UnitTests.NotificationExchangeTests.A_schedule_alerts_actions_stay_on_the_owner_and_never_reach_the_phone, seam:dotnet:Backlog.Mobile.UI.UnitTests.NotificationScreenTests.A_schedule_alert_with_actions_on_the_owner_offers_dismiss_alone_on_the_phone]
```

The system SHALL offer an alert's actions only on its owner desktop, and only its acknowledgement on every other device.

#### Scenario: A schedule alert on the phone

- **Given** an Open schedule alert that offers Open run and Open Schedules on the owner desktop
- **When** the person opens it on the paired phone
- **Then** the phone offers Dismiss alone

### Requirement: A spec-manager question reaches the person as a question

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Work.UnitTests.SpecManager.SpecManagerQuestionSyncTests.The_questions_assigned_to_the_person_and_the_unassigned_ones_they_can_answer_are_published, seam:dotnet:Backlog.Modules.Work.UnitTests.SpecManager.SpecManagerQuestionSyncTests.A_question_answered_in_spec_manager_closes_with_who_answered_and_what, seam:dotnet:Backlog.Modules.Work.UnitTests.SpecManager.SpecManagerQuestionSyncTests.A_question_reassigned_away_is_withdrawn, seam:dotnet:Backlog.Modules.Work.UnitTests.SpecManager.SpecManagerQuestionComesBackTests.A_question_reassigned_away_and_back_is_asked_again_as_a_new_notification]
```

The system SHALL ask, on a desktop signed in to a spec-manager installation, each question there assigned to the person or unassigned and theirs to answer, and SHALL close it once spec-manager reports it answered, deleted or reassigned away.

#### Scenario: The questions assigned to the person and the unassigned ones they can answer are published

- **Given** Desktop A is signed in to a spec-manager installation
- **When** it pulls a question assigned to the person and an unassigned one they may answer
- **Then** both arrive as questions, each option a choice and "Other" the open answer

#### Scenario: A question answered in spec-manager closes with who answered and what

- **Given** an Open question from spec-manager
- **When** someone answers it in spec-manager
- **Then** the question closes here, naming who answered and what

#### Scenario: A question reassigned away is withdrawn

- **Given** an Open question from spec-manager
- **When** it is reassigned to someone else
- **Then** the question closes here

#### Scenario: A question reassigned away and back is asked again as a new notification

- **Given** a question that closed here when it was reassigned away
- **When** it is reassigned back to the person
- **Then** it arrives as a new question

### Requirement: A spec-manager notification arrives as an alert and is read in both places

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Work.UnitTests.SpecManager.SpecManagerNotificationSyncTests.The_unread_notifications_since_the_first_sign_in_are_published_and_the_question_and_older_ones_are_not, seam:dotnet:Backlog.Modules.Work.UnitTests.SpecManager.SpecManagerNotificationReadsTests.An_acknowledged_alert_is_marked_read_in_spec_manager_once]
```

The system SHALL raise an alert for each unread spec-manager notification created since the person first signed in to that installation from this desktop, mark it read in spec-manager when acknowledged here, and close it here once read there.

#### Scenario: The unread notifications since the first sign-in are published and the question and older ones are not

- **Given** a question, a mention from before the first sign-in and an unread reply from after it
- **When** Desktop A pulls the person's spec-manager notifications
- **Then** only the reply arrives as an alert

#### Scenario: An acknowledged alert is marked read in spec-manager once

- **Given** an Open alert from spec-manager
- **When** the person acknowledges it on any device
- **Then** spec-manager marks the notification read, once

## Closing a notification

```meta
type: requirements
related: [.devbook/domain/notifications/features.md#closing-a-notification, .devbook/domain/notifications/domain.md#notification-state, .devbook/domain/notifications/domain.md#subject]
```

> When a notification stops needing attention without being answered.

### Requirement: The publisher closes a notification

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Notifications.UnitTests.NotificationsTests.The_publisher_closes_a_question_and_a_later_reply_is_rejected_as_closed, integration:dotnet:Backlog.Sync.Api.UnitTests.NotificationExchangeTests.A_reply_after_the_publisher_closed_the_question_is_rejected_as_closed]
```

The system SHALL let the source that published a notification close it, and SHALL reject a reply that reaches the owner after that as closed.

#### Scenario: The agent no longer needs the answer

Proved by: scenarios.md#a-question-the-agent-withdraws-reads-closed

### Requirement: A notification closes when its subject ends

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Sync.Adapters.UnitTests.TaskReplicaMergeSubjectTests.A_task_marked_done_on_the_phone_closes_its_notifications_on_the_owner, integration:dotnet:Backlog.Modules.Work.UnitTests.Tasks.Storage.TaskSubjectClosureTests.Marking_a_task_done_closes_the_notifications_about_it, integration:dotnet:Backlog.Modules.Work.UnitTests.Tasks.Storage.TaskSubjectClosureTests.A_task_that_comes_back_closes_nothing_and_ending_it_again_closes_again, integration:dotnet:Backlog.Modules.Sessions.UnitTests.SessionSubjectClosureTests.A_session_seen_open_and_then_archived_closes_its_notifications_once, integration:dotnet:Backlog.Modules.Sessions.UnitTests.SessionSubjectClosureTests.Finishing_a_run_closes_the_notifications_about_it_whatever_it_finished_on, seam:dotnet:Backlog.Desktop.UI.UnitTests.PullRequestSubjectsTests.A_reading_that_finds_it_merged_or_closed_closes_the_notifications_about_it_once, seam:dotnet:Backlog.Modules.Devbook.UnitTests.RemarkNotificationStoreTests.A_resolve_synced_in_from_another_device_closes_them_the_same_way, seam:dotnet:Backlog.Modules.Sync.Adapters.UnitTests.PairingSubjectsTests.A_code_that_expires_unredeemed_closes_the_notifications_about_its_pairing, integration:dotnet:Backlog.HostComposition.UnitTests.WebHarnessHostTests.The_desktop_harness_composes_a_subject_probe_for_every_context_that_owns_subjects, integration:dotnet:Backlog.HostComposition.UnitTests.WebHarnessHostTests.The_desktop_harness_composes_an_answer_handler_for_every_context_that_asks, integration:dotnet:Backlog.Modules.Sessions.UnitTests.SessionSubjectClosureTests.A_run_still_in_progress_whose_pull_request_merged_or_closed_has_ended_with_that_reason, integration:dotnet:Backlog.Modules.Sessions.UnitTests.SessionSubjectClosureTests.A_run_whose_pull_request_is_open_a_draft_or_unread_stays_live, integration:dotnet:Backlog.Modules.Sessions.UnitTests.SessionSubjectClosureTests.A_run_every_one_of_whose_sessions_is_known_and_archived_has_ended_as_finished, integration:dotnet:Backlog.Modules.Sessions.UnitTests.SessionSubjectClosureTests.A_run_naming_a_session_no_source_knows_stays_live, integration:dotnet:Backlog.Modules.Sessions.UnitTests.SessionSubjectClosureTests.A_run_whose_session_is_only_stalled_or_reaped_stays_live_however_long, integration:dotnet:Backlog.Modules.Sessions.UnitTests.SessionSubjectClosureTests.The_probe_names_why_each_kind_of_subject_ended, integration:dotnet:Backlog.Modules.Sessions.UnitTests.RunPullRequestsTests.A_run_file_and_its_reading_name_the_same_pull_requests_once_each_in_stage_order, integration:dotnet:Backlog.Modules.Sessions.UnitTests.RunPullRequestsTests.A_pull_request_named_only_by_the_runs_issue_field_or_summary_is_not_the_runs_own, integration:dotnet:Backlog.Modules.Sessions.UnitTests.RunPullRequestsTests.The_pull_requests_ended_only_once_every_one_merged_or_closed, integration:dotnet:Backlog.Modules.Sessions.UnitTests.RunPullRequestsTests.No_pull_request_or_one_that_reads_as_nothing_has_not_ended, integration:dotnet:Backlog.Modules.Sessions.UnitTests.RunSubjectWatchTests.A_question_whose_run_pull_request_merged_closes_on_the_next_tick_once, integration:dotnet:Backlog.Modules.Sessions.UnitTests.RunSubjectWatchTests.It_looks_no_more_often_than_every_five_minutes_and_reads_nothing_while_no_validation_question_is_open, integration:dotnet:Backlog.Modules.Sessions.UnitTests.RunSubjectWatchTests.A_read_that_fails_leaves_the_question_open_and_the_next_tick_tries_again, integration:dotnet:Backlog.Modules.Sessions.UnitTests.RunSubjectWatchTests.A_read_that_never_answers_is_abandoned_within_the_tick_and_later_ticks_still_run, integration:dotnet:Backlog.Modules.Sessions.UnitTests.RunSubjectWatchTests.A_tick_that_finds_the_previous_one_still_running_is_skipped, integration:dotnet:Backlog.HostComposition.UnitTests.WebHarnessHostTests.The_desktop_harness_composes_one_watch_over_the_runs_open_questions_wait_on]
```

The system SHALL close every Open notification about a subject when the context that owns the subject reports that it ended, wherever the end happened.

#### Scenario: A task done on the phone

- **Given** an Open question about task T-123, owned by Desktop A
- **When** the person marks T-123 Done on the phone
- **Then** Desktop A closes the question with the reason "Task done"

#### Scenario: A run's pull request merged

- **Given** an Open validation question about a run whose pull request is open
- **When** the pull request merges on GitHub
- **Then** Desktop A's next five-minute look closes the question as "Pull request merged"

#### Scenario: Every session of a run archived

- **Given** an Open validation question about a run still in progress, every session of which the Claude desktop app knows
- **When** the person archives each of them
- **Then** Desktop A closes the question with the reason "Run finished"

#### Scenario: A run whose session only went quiet

- **Given** an Open validation question about a run whose session only stalled
- **When** any amount of time passes
- **Then** the question stays open

#### Scenario: A pull request that cannot be read

- **Given** an Open validation question about a run whose pull request's state cannot be read
- **When** Desktop A next looks
- **Then** the question stays open
- **And** the following look tries again

### Requirement: The person clears older notifications through an agent

```meta
type: requirement
related: [.devbook/architecture/adr/0093-backlogs-mcp-server-hosting-telemetry-grants-and-scopes.md#11-scopes-decide-who-may-call-a-tool-that-is-switched-on, .devbook/domain/sessions/domain.md#question-relay]
tests: [seam:dotnet:Backlog.Modules.Notifications.UnitTests.Mcp.ClearToolsTests.An_alert_older_than_the_cutoff_is_acknowledged_and_a_newer_one_is_untouched, seam:dotnet:Backlog.Modules.Notifications.UnitTests.Mcp.ClearToolsTests.The_cutoff_defaults_to_seven_days, seam:dotnet:Backlog.Modules.Notifications.UnitTests.Mcp.ClearToolsTests.A_cutoff_under_one_day_is_refused_and_nothing_changes, seam:dotnet:Backlog.Modules.Notifications.UnitTests.Mcp.ClearToolsTests.A_notification_settled_after_the_list_was_read_counts_as_skipped, seam:dotnet:Backlog.Modules.Notifications.UnitTests.Mcp.ClearToolsTests.The_answer_names_each_settled_notification_oldest_first, seam:dotnet:Backlog.Modules.Notifications.UnitTests.Mcp.ClearToolsTests.A_second_call_settles_nothing_new, seam:dotnet:Backlog.Modules.Notifications.UnitTests.Mcp.ClearToolsTests.Without_a_centre_or_snapshots_the_tool_refuses_as_not_available, integration:dotnet:Backlog.HostComposition.UnitTests.McpStepUpTests.A_confirmed_admin_tool_runs_after_the_prompt, integration:dotnet:Backlog.HostComposition.UnitTests.McpStepUpTests.A_cancelled_prompt_refuses_the_admin_tool, integration:dotnet:Backlog.HostComposition.UnitTests.McpStepUpTests.An_unavailable_prompt_refuses_the_admin_tool, integration:dotnet:Backlog.HostComposition.UnitTests.McpScopeGateTests.A_grant_without_work_admin_is_refused_clear_notifications]
```

The system SHALL let an agent, on the person's request and with Windows Hello confirming, settle its desktop's Open notifications older than a cutoff of 1 to 3650 days, 7 by default.

#### Scenario: An alert older than the cutoff is acknowledged and a newer one is untouched

- **Given** Desktop A owns an Open alert published ten days ago and one published yesterday
- **When** an agent clears with no cutoff confirmed with Windows Hello
- **Then** the older alert is Acknowledged on every device
- **And** the newer one stays Open

#### Scenario: A notification settled after the list was read counts as skipped

- **Given** an old alert listed for clearing
- **When** the person dismisses it on the phone before the agent's clear reaches it
- **Then** the call answers it as skipped with `already_settled`

#### Scenario: A cutoff out of range is refused and nothing changes

- **When** the agent asks for a cutoff of 0 days
- **Then** the call is refused as `notifications.cutoff_invalid`

#### Scenario: A cancelled prompt refuses the admin tool

- **Given** an agent whose grant holds `work:admin`
- **When** the person cancels the Windows Hello prompt
- **Then** the call is refused with nothing changed

#### Scenario: A grant without work admin is refused clear notifications

- **Given** an agent whose grant lacks `work:admin`
- **When** it calls `clear_notifications`
- **Then** the call is refused before anything is read or settled

### Requirement: Clearing closes a question only when asked and nobody waits on it

```meta
type: requirement
related: [.devbook/domain/sessions/domain.md#question-relay]
tests: [seam:dotnet:Backlog.Modules.Notifications.UnitTests.Mcp.ClearToolsTests.A_question_is_skipped_unless_questions_are_included, seam:dotnet:Backlog.Modules.Notifications.UnitTests.Mcp.ClearToolsTests.An_included_question_is_closed_on_the_person_s_request, seam:dotnet:Backlog.Modules.Notifications.UnitTests.Mcp.ClearToolsTests.An_included_question_closes_with_the_reason_the_call_gives, seam:dotnet:Backlog.Modules.Notifications.UnitTests.Mcp.ClearToolsTests.A_question_a_live_session_still_waits_on_is_skipped_even_when_included, seam:dotnet:Backlog.Modules.Notifications.UnitTests.Mcp.ClearToolsTests.A_question_whose_waiting_question_has_ended_is_closed, seam:dotnet:Backlog.Modules.Notifications.UnitTests.Mcp.ClearToolsTests.A_run_s_personal_validation_question_is_skipped_even_when_included, seam:dotnet:Backlog.Modules.Notifications.UnitTests.Mcp.ClearToolsTests.A_factory_run_gate_question_is_skipped_even_when_included, seam:dotnet:Backlog.Modules.Notifications.UnitTests.Mcp.ClearToolsTests.An_alert_about_a_run_gate_is_still_acknowledged, integration:dotnet:Backlog.HostComposition.UnitTests.ClearToolsGateSubjectTests.The_factory_gate_subject_clear_notifications_skips_is_the_one_the_factory_publishes_under]
```

The system SHALL close a question when clearing only if the call includes questions and no live session or run's gate still waits on it.

#### Scenario: A question is skipped unless questions are included

- **Given** an Open question published ten days ago, about work that is finished
- **When** the agent clears without including questions
- **Then** the answer lists the question as skipped with `question_not_included`

#### Scenario: An included question is closed on the person's request

- **Given** the same question
- **When** the agent clears with questions included
- **Then** the question closes with the reason "Cleared on the person's request"

#### Scenario: A question a live session still waits on is skipped even when included

- **Given** an Open question the Sessions relay published for a session whose waiting question is still open
- **When** the agent clears with questions included
- **Then** the answer lists the question as skipped with `waiting_in_session`

#### Scenario: A run's gate question

- **Given** an Open Personal Validation question about a run
- **When** the agent clears with questions included
- **Then** the answer lists the question as skipped with `gate_question`
