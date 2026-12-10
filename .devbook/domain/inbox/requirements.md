# Requirements

```meta
type: requirements
related: [.devbook/domain/inbox/features.md]
```

> What this context's features guarantee, one chapter per feature. Each
> requirement is one SHALL sentence with the scenarios that prove it.

## Columns

```meta
type: requirements
related: [.devbook/domain/inbox/features.md#incoming-queue, .devbook/domain/inbox/features.md#add-by-hand, .devbook/domain/inbox/features.md#filter-by-content-kind, .devbook/domain/inbox/features.md#per-item-triage-actions]
```

### Requirement: Enter files the capture field's title

```meta
type: requirement
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxPaneTests.Enter_in_the_field_files_the_title_and_empties_the_field, seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxPaneTests.Enter_on_a_blank_field_files_nothing]
```

The system SHALL file the text in the header's capture field as the title of a new unfiled item when the reader presses Enter, and empty the field.

#### Scenario: A thought typed at the desk

- **Given** the Inbox pane is open
- **When** the reader types "Ask about the Cosmos emulator" in the capture field and presses Enter
- **Then** an item titled "Ask about the Cosmos emulator" lands in the queue with no notes
- **And** the field is empty

### Requirement: Shift+Enter opens the notes editor

```meta
type: requirement
tests: seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxPaneTests.Shift_enter_opens_the_notes_editor_and_files_nothing
```

The system SHALL open a notes editor under the capture field when the reader presses Shift+Enter in it, and file nothing.

#### Scenario: Adding notes to a thought

- **Given** the reader has typed a title in the capture field
- **When** they press Shift+Enter
- **Then** a notes editor opens under the field with the title kept
- **And** no item is filed

### Requirement: Ctrl+Enter files the title and the notes

```meta
type: requirement
tests: seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxPaneTests.Ctrl_enter_files_the_title_and_the_notes_and_closes_the_notes
```

The system SHALL file the capture field's title together with the notes editor's text as one new item when the reader presses Ctrl+Enter, and empty and close both.

#### Scenario: A thought with notes

- **Given** the capture field holds a title and the notes editor holds two lines
- **When** the reader presses Ctrl+Enter
- **Then** one item is filed with that title and those two lines as its notes
- **And** the notes editor closes

### Requirement: Escape closes the notes editor

```meta
type: requirement
tests: seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxPaneTests.Escape_closes_the_notes_keeps_the_title_and_files_nothing
```

The system SHALL close the notes editor when the reader presses Escape in it, keeping the title in the capture field and filing nothing.

#### Scenario: Changing one's mind about notes

- **Given** the notes editor is open under a typed title
- **When** the reader presses Escape
- **Then** the notes editor closes with the title still in the field
- **And** no item is filed

### Requirement: Rows are grouped by day

```meta
type: requirement
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxPaneTests.Rows_are_grouped_by_day_with_a_count_per_heading, seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxPaneTests.Today_starts_at_midnight_and_an_empty_day_is_not_shown, seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxPaneTests.Today_is_counted_from_local_midnight, seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxPaneTests.A_day_from_another_year_carries_its_year]
```

The system SHALL group the rows under one heading per local calendar day of capture — Today, Yesterday, then the date — each with its count, and SHALL not show a heading for a day with no rows.

#### Scenario: A mixed slice

- **Given** on Monday 14 September, two items captured today, one yesterday, two on Thursday 10 September and one on Saturday 5 September
- **When** the pane shows it
- **Then** the rows read "Today · 2", "Yesterday · 1", "Thu 10 Sep · 2" and "Sat 5 Sep · 1"

#### Scenario: A day from another year

- **Given** on 5 January an item captured on 30 December of the year before
- **When** the pane shows it
- **Then** its heading reads "Tue 30 Dec 2025 · 1"

### Requirement: Kind pills are led by All

```meta
type: requirement
tests: seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxPaneTests.Kind_pills_are_led_by_all_show_the_kinds_in_the_slice_with_counts_and_toggle_the_rows
```

The system SHALL show the kind filters as pills led by an All pill carrying the slice's count, pressed while no kind is, and SHALL clear every kind filter when All is pressed.

#### Scenario: Back to everything

- **Given** the Video pill is pressed and only videos are shown
- **When** the reader presses All
- **Then** every row of the slice is shown and All is the pressed pill

### Requirement: The decisions stay at the foot of the detail

```meta
type: requirement
tests: seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxPaneTests.The_decisions_sit_in_a_bar_at_the_foot_of_the_detail_with_their_keys
```

The system SHALL keep Move to backlog, To Brain, Move to list, Defer and Archive, each naming its key, in a bar at the foot of the detail that stays in view while it scrolls.

#### Scenario: A long article

- **Given** an item whose notes run past the bottom of the detail
- **When** the reader scrolls to the end of the notes
- **Then** the decisions are still in view at the foot of the detail

### Requirement: Sources open from the header

```meta
type: requirement
tests: seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxPaneTests.Sources_take_the_body_and_back_to_inbox_returns_the_queue
```

The system SHALL open the watched sources from a Sources button in the pane's header.

#### Scenario: Checking what is watched

- **Given** the Inbox pane is open
- **When** the reader presses Sources in the header
- **Then** the sources and their settings are shown

## Act on several at once

```meta
type: requirements
related: [.devbook/domain/inbox/features.md#act-on-several-at-once]
```

### Requirement: A shift press picks the run

```meta
type: requirement
tests: seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxPaneTests.Select_puts_a_box_on_every_row_and_a_shift_click_takes_the_range_with_a_running_count
```

The system SHALL give every row between the last box pressed and a box pressed with Shift the state that box now shows, and count the picked items as it does.

#### Scenario: Extending a pick

- **Given** four items are shown and the first is picked
- **When** the reader Shift-presses the third
- **Then** the first three are picked and the bar reads "3 items selected"

#### Scenario: Giving a run back

- **Given** the first three items are picked and the third was pressed last
- **When** the reader Shift-presses the second, which is picked
- **Then** the second and third are given back and one item stays picked

### Requirement: Each item is decided by its own act

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Inbox.UnitTests.BatchTests, seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxPaneTests.Archive_across_the_selection_goes_through_one_batch_and_says_how_many]
```

The system SHALL apply a bulk Archive, Move to list, Tags or Repositories change to each picked item through the single-item act, so an item that act refuses is refused and the others still change.

#### Scenario: One routed item among several archived

- **Given** three picked items, one of them already routed
- **When** the reader archives the selection
- **Then** the other two are archived and the routed item is not

#### Scenario: A list that has gone

- **Given** two picked items and a list that has since been deleted
- **When** the items are moved to that list
- **Then** neither item is changed and both are reported as refused

### Requirement: A partial failure names what it did not change

```meta
type: requirement
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxPaneTests.A_partial_failure_names_the_item_it_could_not_change_rather_than_reporting_success, seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxPaneTests.A_bulk_sentence_leads_with_what_landed_and_names_what_did_not]
```

The system SHALL report a bulk act's changed and already-at-value counts and the title and reason of every item it could not change, as a warning rather than a success when any item was refused.

#### Scenario: One of two refused

- **Given** two picked items, one of which its act refuses
- **When** the reader archives the selection
- **Then** a warning reads "1 item archived." followed by the refused item's title and reason
- **And** that item stays shown and picked

### Requirement: Tags are added, not replaced

```meta
type: requirement
tests: seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxPaneTests.Adding_tags_keeps_each_items_own_and_leaves_an_item_that_has_them_alone
```

The system SHALL add the chosen tags to each picked item's own tags, or take one named tag off each, and SHALL leave unwritten an item already at the result.

#### Scenario: Items with tags of their own

- **Given** three picked items, one already tagged `q4`, one tagged `reading`, one bare
- **When** the reader adds `q4`
- **Then** the second carries `reading` and `q4` and the third `q4`
- **And** the first is counted as already up to date without being written

### Requirement: A decided item keeps its tags and repositories

```meta
type: requirement
tests: seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxPaneTests.Assigning_repositories_replaces_them_and_names_a_routed_item_it_will_not_touch
```

The system SHALL refuse, by name, a bulk tag or repository change to an item that has been routed or archived.

#### Scenario: Repositories across an open and a routed item

- **Given** an open item targeting one repository and a routed item, both picked
- **When** the reader assigns another repository
- **Then** the open item targets only the new repository and the routed item is named as not changed

### Requirement: The selection follows what is shown

```meta
type: requirement
tests: seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxPaneTests.The_selection_survives_a_refresh_is_pruned_by_a_filter_and_clears_when_the_slice_changes
```

The system SHALL keep picked items picked across a pane refresh while they are shown, drop an item when it stops being shown, and empty the selection when another slice opens.

#### Scenario: A refresh while items are picked

- **Given** two items are picked
- **When** a sync brings in a third and the pane refreshes
- **Then** the same two items are still picked

#### Scenario: A filter hides a picked item

- **Given** a picked video and a picked note
- **When** the reader filters to videos
- **Then** only the video is picked

#### Scenario: Opening another list

- **Given** items are picked in the inbox
- **When** the reader opens a list in the side menu
- **Then** nothing is picked

## Triage from the keyboard

```meta
type: requirements
related: [.devbook/domain/inbox/features.md#quick-triage-shortcuts, .devbook/domain/inbox/features.md#triage-mode]
```

### Requirement: A key does what its button does

```meta
type: requirement
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxKeyboardTriageTests.A_and_r_decide_the_chosen_item_the_way_its_buttons_do, seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxKeyboardTriageTests.A_key_does_not_offer_an_act_the_header_withholds, seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxKeyboardTriageTests.L_opens_move_to_list_and_d_offers_review_dates_that_defer_the_item]
```

The system SHALL decide the chosen item by a triage key through the same act its detail's button performs, and SHALL offer by key no act the detail withholds for that item.

#### Scenario: Archiving by key

- **Given** an unprocessed item is chosen
- **When** the reader presses a
- **Then** the item is archived

#### Scenario: A routed item

- **Given** an item already moved to the backlog is chosen
- **When** the reader presses a or d
- **Then** the item stays as it is and no dialog opens

### Requirement: A key in a field types

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.InboxKeyboardTriageTests.Components_js_decides_at_the_keydown_that_a_key_in_a_field_or_with_a_modifier_types, unit:dotnet:Backlog.Desktop.UI.UnitTests.InboxKeyboardTriageTests.The_pane_registers_for_shortcuts_and_no_inbox_markup_arms_a_server_side_prevent_default, seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxKeyboardTriageTests.Typing_a_tag]
```

The system SHALL treat as that place's key, not a shortcut, a letter pressed in a text field or dialog, with Ctrl, Alt or Meta held, or while the focus is outside the Inbox pane.

#### Scenario: Typing a tag

- **Given** the reader is typing in the tag field
- **When** they type "a"
- **Then** the letter appears in the field and nothing is archived

### Requirement: Triage moves on after each decision

```meta
type: requirement
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxKeyboardTriageTests.Triage_shows_one_item_counted_and_moves_on_after_each_decision, seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxKeyboardTriageTests.Past_the_last_row_triage_returns_to_the_item_skipped_on_the_way]
```

In triage mode the system SHALL show one item with its place among the rows shown and go to the next row after each archive, deferral, move to a list or move to the backlog.

#### Scenario: Archiving the first of three

- **Given** triage mode is open on the first of three items
- **When** the reader archives it
- **Then** the second item is shown

#### Scenario: Deciding the last row

- **Given** the reader skipped the first item with j and is on the last
- **When** they archive it
- **Then** the skipped item is shown

### Requirement: Leaving triage keeps the reader's place

```meta
type: requirement
tests: seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxKeyboardTriageTests.Escape_leaves_triage_on_the_row_the_reader_stopped_at
```

The system SHALL return from triage mode to the rows with the item the session stopped at chosen and focused.

#### Scenario: Escape on the second item

- **Given** triage mode shows the second of three items
- **When** the reader presses Escape
- **Then** the list is shown with the second item chosen and focused

### Requirement: T starts triage, G goes to the tags, U undoes

```meta
type: requirement
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxKeyboardTriageTests.T_starts_triage_on_the_chosen_item, seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxKeyboardTriageTests.G_focuses_the_tag_field_and_x_picks_the_chosen_item, seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxUndoTests.U_in_the_pane_undoes_and_the_shortcuts_dialog_lists_it]
```

The system SHALL start triage mode on t, move the focus to the chosen item's tags on g, and undo the session's latest decision on u, leaving every other triage key as it was.

#### Scenario: Starting triage

- **Given** the list is shown with an unprocessed item chosen
- **When** the reader presses t
- **Then** triage mode opens on that item

#### Scenario: Tagging

- **Given** an unprocessed item is chosen
- **When** the reader presses g
- **Then** the focus is in the item's tag field
- **And** pressing t there types the letter

#### Scenario: Undoing by key

- **Given** the reader archived an item a moment ago
- **When** they press u
- **Then** the item is open again

### Requirement: Triage counts the session

```meta
type: requirement
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxTriageModeTests.The_header_counts_the_session_against_the_rows_triage_began_with_and_k_and_j_step, seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxTriageModeTests.The_bar_fills_with_the_rows_decided_since_triage_began_not_the_session_count, seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxTriageNavigationTests.Starting_triage_on_a_routed_row_opens_the_next_open_one_and_counts_only_open_rows, seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxTriageNavigationTests.Skip_and_previous_step_over_routed_rows, seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxTriageNavigationTests.A_decision_moves_on_past_a_routed_row]
```

The system SHALL show over triage mode the line "n of total · m decided this session" with a progress bar, counting only the slice's open items, and SHALL step over a routed row.

#### Scenario: Halfway through

- **Given** triage began on a slice of 23 open items and the reader has decided 11 of them
- **When** the twelfth item is shown
- **Then** the line reads "12 of 23 · 11 decided this session" and the bar is a little short of half full

#### Scenario: A routed row in the slice

- **Given** a slice of three rows, the second of them already moved to the backlog
- **When** the reader starts triage on the second row
- **Then** the third row is shown and the line starts "2 of 2"

### Requirement: AI cards come first and the suggestions are numbered after them

```meta
type: requirement
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxTriageModeTests.With_two_cards_the_suggestions_number_from_three_and_one_takes_the_duplicate, seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxTriageModeTests.Not_a_duplicate_hides_the_card_and_the_suggestions_renumber_from_one]
```

The system SHALL number the AI cards shown in triage from 1, at most three of them, and number the rule-based suggestions after the last card shown.

#### Scenario: Two cards and three suggestions

- **Given** triage shows an item with a duplicate card, a plan card and three suggestions
- **When** the reader presses 3
- **Then** the first suggestion is taken

#### Scenario: No cards

- **Given** no AI card is shown for the item
- **When** the reader presses 1
- **Then** the first suggestion is taken

### Requirement: Several repositories are picked at once

```meta
type: requirement
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxTriageModeTests.Two_ticked_repositories_and_r_make_one_task_in_each, seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxTriageModeTests.Ticking_writes_the_repositories_and_the_hint_counts_the_entries]
```

The system SHALL offer in triage a repository picker with one box per configured repository, any number of which can be ticked, and SHALL move the item to the backlog in every ticked repository.

#### Scenario: Two repositories

- **Given** triage shows an item and the reader ticks Backlog and backlog-sync
- **When** they press r
- **Then** the item is moved to the backlog as one task in each of the two repositories

### Requirement: Triage shows the decisions as buttons

```meta
type: requirement
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxTriageModeTests.The_defer_button_offers_the_review_dates_as_d_does, seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxKeyboardTriageTests.The_triage_decisions_name_r_b_l_d_and_a_and_g_reaches_the_tags]
```

The system SHALL show in triage mode the buttons Move to backlog, To Brain, Move to list, Defer and Archive, each naming its key and doing what that key does.

#### Scenario: Deferring by button

- **Given** triage mode shows an unprocessed item
- **When** the reader presses the Defer button
- **Then** the review dates to defer to are offered, as d offers them

### Requirement: Up next shows what follows

```meta
type: requirement
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxTriageModeTests.Up_next_lists_the_next_four_and_moves_on_after_a_decision, seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxTriageModeTests.On_the_last_row_up_next_lists_the_items_skipped_on_the_way]
```

The system SHALL list beside the item in triage mode the items that follow it in the slice, in the order triage will show them.

#### Scenario: After a decision

- **Given** Up next lists B and C under item A
- **When** the reader archives A
- **Then** B is shown and Up next lists C first

### Requirement: The last decision is shown with Undo

```meta
type: requirement
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxTriageModeTests.Just_decided_names_the_item_and_the_list_and_undo_takes_it_back]
```

The system SHALL show in triage mode the session's latest decision, naming the item and what was done with it, with an Undo button that takes it back.

#### Scenario: Filing in a list

- **Given** the reader filed ".NET 11 performance" in Reading
- **When** the next item is shown
- **Then** the last decision reads ".NET 11 performance → Reading" with Undo beside it

## AI triage

```meta
type: requirements
related: [.devbook/domain/inbox/features.md#ai-triage-cards, .devbook/arc42/adr/0023-inbox-items-may-be-read-by-the-foundry-model.md]
```

> Local ADR 0023 settles what is sent to the model, and why.

### Requirement: The model is asked only when an item is opened in triage

```meta
type: requirement
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxTriageAdviceStateTests.Opening_an_item_in_triage_asks_once_with_the_configured_repositories, seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxTriageAdviceStateTests.Outside_triage_mode_nothing_is_asked, seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxTriageAdviceStateTests.Without_an_available_advisor_nothing_is_asked_and_nothing_is_exposed, seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxTriageAdviceStateTests.Ask_again_asks_the_advisor_once_more_and_replaces_the_cards, seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxTriageAdviceStateTests.Ask_again_brings_a_dismissed_card_back_only_if_the_new_answer_carries_it, seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxTriageAdviceStateTests.Ask_again_is_offered_once_an_answer_arrived_with_or_without_cards, seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxTriageAdviceStateTests.Ask_again_asks_nothing_outside_triage_without_the_advisor_or_before_a_first_answer, seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxTriageAdviceStateTests.Ask_again_while_a_call_is_pending_asks_nothing_more, seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxTriageAdviceStateTests.A_failed_ask_again_keeps_the_previous_cards_and_dismissals, seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxTriageModeTests.Ask_again_sends_the_item_once_more_and_draws_the_new_cards, seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxTriageModeTests.An_answer_with_no_cards_still_offers_ask_again, seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxTriageModeTests.Ask_again_is_disabled_while_the_call_is_out]
```

The system SHALL ask the Foundry model for an item's cards only when the reader opens it in triage mode, at most once per item until the app closes unless Ask again is pressed.

#### Scenario: Browsing the list

- **Given** Foundry is configured
- **When** the reader moves through ten rows in the list with j
- **Then** no item is sent to the model

#### Scenario: Going back an item

- **Given** triage showed item A with its cards before moving on to B
- **When** the reader presses k
- **Then** A is shown with the same cards and no new call is made

#### Scenario: Asking again

- **Given** triage shows item A with the cards the model gave it
- **When** the reader presses Ask again in the AI section
- **Then** A is sent to the model once more and its cards are the new answer

#### Scenario: Asking again after nothing was noticed

- **Given** the model's answer for item A held no card
- **When** triage shows A
- **Then** the AI section says there is no AI card to show and still offers Ask again

### Requirement: Only the settled fields are sent

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.Inbox.Adapters.UnitTests.AzureFoundryInboxTriageAdvisorTests.The_user_message_carries_only_the_fields_the_decision_lets_leave, unit:dotnet:Backlog.Modules.Inbox.Adapters.UnitTests.AzureFoundryInboxTriageAdvisorTests.The_cards_are_asked_with_the_advice_prompt_and_the_item_and_its_context_as_json, seam:dotnet:Backlog.Modules.Inbox.UnitTests.TriageAdvisorTests.An_item_with_a_photo]
```

The system SHALL send the model only the item's title, link, notes, kind, source, person, tags and repository ids, plus the titles, ids, repositories and statuses of open tasks and unprocessed items, the repositories and the lists.

#### Scenario: An item with a photo

- **Given** an unprocessed item with notes and an attached photo
- **When** it is opened in triage
- **Then** the request carries its notes and no attachment
- **And** no closed task or archived item is in it

### Requirement: Without Foundry no AI surface is shown

```meta
type: requirement
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxTriageModeTests.Without_the_advisor_no_ai_surface_is_drawn_and_the_suggestions_number_from_one, seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxTriagePassTests.Let_AI_propose_the_rest_is_drawn_only_while_the_advisor_can_run]
```

The system SHALL show no AI card and no Let AI propose the rest when Foundry is not configured, and SHALL show the rule-based suggestions as it does with Foundry.

#### Scenario: No deployment configured

- **Given** Foundry is not configured
- **When** the reader opens an item in triage
- **Then** no AI card and no Let AI propose the rest are shown
- **And** the item's suggestions are numbered from 1

### Requirement: A failed call hides the cards

```meta
type: requirement
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxTriageAdviceStateTests.A_failed_call_exposes_no_advice_and_is_not_asked_again, seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxTriageAdviceStateTests.A_call_that_throws_exposes_no_advice, unit:dotnet:Backlog.Modules.Inbox.Adapters.UnitTests.AzureFoundryInboxTriageAdvisorTests.An_unreachable_endpoint_and_a_timeout_come_back_as_failed_results, unit:dotnet:Backlog.Modules.Inbox.Adapters.UnitTests.AzureFoundryInboxTriageAdvisorTests.A_client_failure_comes_back_as_a_failed_result_carrying_the_clients_words]
```

The system SHALL show no AI card for an item whose model call failed and SHALL leave triage of that item otherwise unchanged.

#### Scenario: The endpoint cannot be reached

- **Given** Foundry is configured and its endpoint cannot be reached
- **When** the reader opens an item in triage
- **Then** the item is shown with its suggestions and its decisions but no AI card

### Requirement: A Waiting for card asks who before it routes

```meta
type: requirement
related: [.devbook/domain/inbox/features.md#ai-triage-cards, .devbook/domain/inbox/requirements.md#clarify-outcomes]
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxSomedayDoneNowTests.The_waiting_for_card_opens_the_dialog_filled_with_who_and_confirming_routes_it, seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxSomedayDoneNowTests.Cancelling_the_dialog_the_waiting_for_card_opened_routes_nothing, seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxSomedayDoneNowTests.Dismissing_the_waiting_for_card_hides_it_and_routes_nothing, unit:dotnet:Backlog.Modules.Inbox.Adapters.UnitTests.AzureFoundryInboxTriageAdvisorTests.A_waiting_for_card_is_read_with_who_it_waits_on, unit:dotnet:Backlog.Modules.Inbox.Adapters.UnitTests.AzureFoundryInboxTriageAdvisorTests.A_waiting_for_that_names_no_one_writable_is_dropped]
```

The system SHALL show a Waiting for card only when the model names who the item waits on, and SHALL take its main act by opening the Waiting for dialog filled with that name, routing nothing until the reader confirms.

#### Scenario: Confirming the name

- **Given** triage shows the card "Waiting on Sam the roofer" for an item
- **When** the reader takes the card and confirms the name changed to "Sam Jones"
- **Then** the item becomes a task waiting on "Sam Jones" with no follow-up date

#### Scenario: Cancelling

- **Given** the Waiting for card opened the dialog
- **When** the reader cancels it
- **Then** the item is still unprocessed and still shown

#### Scenario: No one named

- **Given** the model reads an item as Waiting for but names no one
- **When** triage shows the item
- **Then** no Waiting for card is shown

### Requirement: Adding to an existing plan files each capture under the plan's tag

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.Inbox.Adapters.UnitTests.FileSystem.InboxBacklogPlanSourceTests, unit:dotnet:Backlog.Modules.Inbox.Adapters.UnitTests.FileSystem.InboxBacklogTargetTests.A_plan_tag_is_written_on_every_entry_and_no_import_runs, seam:dotnet:Backlog.Modules.Inbox.UnitTests.RouteToBacklogTests.A_plan_tag_reaches_the_target, seam:dotnet:Backlog.Modules.Inbox.UnitTests.RouteToBacklogTests.A_plan_tag_that_is_not_a_tag_is_refused_before_the_target_is_asked, seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxTriageModeTests.Adding_to_an_existing_plan_routes_each_member_with_the_plans_tag, seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxTriageModeTests.One_undo_takes_back_everything_added_to_the_plan, seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxTriageModeTests.A_refused_member_leaves_the_item_read_where_it_was, seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxTriageModeTests.The_picker_lists_the_plans_and_choosing_one_adds_the_cards_items, seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxTriageModeTests.With_no_plan_in_the_backlog_the_picker_says_so, seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxTriageModeTests.A_member_decided_since_the_card_was_drawn_is_not_routed_again, seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxTriageModeTests.A_member_that_throws_leaves_the_members_already_routed_undoable]
```

The system SHALL move a plan card's captures to the backlog under an open plan chosen at Add to an existing plan, each task wearing that plan's `+tag` without a plan import, and undo it as one decision.

#### Scenario: Two captures join a plan

- **Given** a plan card groups items A and B and the backlog holds the open plan `+launch`
- **When** the reader adds them to `+launch`
- **Then** A and B each become a task tagged `+launch`
- **And** the plan's unstarted entries are untouched

#### Scenario: Taken back

- **Given** the reader added A and B to `+launch`
- **When** they press u
- **Then** both tasks are gone and A and B are open again

#### Scenario: No plan yet

- **Given** every plan in the backlog is done
- **When** the reader opens Add to an existing plan
- **Then** the picker says there are no plans yet and offers none

## Merge into a task

```meta
type: requirements
related: [.devbook/domain/inbox/features.md#merge-into-a-task]
```

### Requirement: Merging comments on the task and archives the capture

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Inbox.UnitTests.MergeIntoTaskTests.A_merge_hands_the_captures_title_link_and_notes_to_the_task_and_archives_it_as_the_tasks_duplicate, integration:dotnet:Backlog.Modules.Inbox.Adapters.UnitTests.FileSystem.InboxMergeIntoTaskTests.The_captures_title_link_and_notes_land_on_the_task_as_one_comment_and_its_steps_are_kept]
```

The system SHALL add the capture's title, link and notes to the backlog task as a comment and archive the capture with its DuplicateOf naming that task.

#### Scenario: Merging a duplicate

- **Given** a card proposes a task for a capture with a link and notes
- **When** the reader takes Merge into the task
- **Then** the task gets a comment with the capture's title, link and notes
- **And** the capture is archived as the task's duplicate

## Undo a decision

```meta
type: requirements
related: [.devbook/domain/inbox/features.md#undo-a-decision]
```

### Requirement: Every decision of the session can be undone, newest first

```meta
type: requirement
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxUndoTests.U_takes_back_the_newest_decision_first, seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxUndoTests.An_archive_is_undone_by_restoring_the_item_to_unprocessed, seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxUndoTests.A_deferral_is_undone_by_resurfacing_the_item, seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxUndoTests.A_move_to_a_list_is_undone_by_moving_back_to_the_list_it_came_from, seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxUndoTests.With_nothing_to_undo_U_says_so_and_changes_nothing, seam:dotnet:Backlog.Modules.Inbox.UnitTests.UndoDecisionTests.Restoring_an_archived_item_makes_it_unprocessed_again]
```

Until the app closes, the system SHALL undo the session's newest decision not yet undone (any decision [Undo a decision](features.md#undo-a-decision) lists, a bulk act counted as one) and restore the item's earlier state.

#### Scenario: Two decisions undone

- **Given** the reader deferred item A before archiving item B
- **When** they undo twice
- **Then** B reopens first and A second, each as it was before its decision

#### Scenario: After a restart

- **Given** the reader archived an item and closed the app
- **When** the app opens again
- **Then** there is no decision to undo

### Requirement: Undoing a move to the backlog deletes only unstarted tasks

```meta
type: requirement
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxUndoTests.A_route_is_undone_by_returning_the_item_and_deleting_its_tasks_and_the_shell_hears_of_it, seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxUndoTests.A_route_whose_task_has_started_is_refused_in_one_sentence_and_the_next_U_reaches_the_decision_before, seam:dotnet:Backlog.Modules.Inbox.UnitTests.UndoDecisionTests.Returning_a_routed_item_deletes_the_tasks_the_route_made_and_makes_it_unprocessed, seam:dotnet:Backlog.Modules.Inbox.UnitTests.UndoDecisionTests.A_started_task_refuses_the_return_and_the_item_stays_routed, integration:dotnet:Backlog.Modules.Inbox.Adapters.UnitTests.FileSystem.InboxUndoRouteTests.Draft_and_ready_entries_are_deleted_and_an_entry_already_gone_is_no_reason_to_refuse, integration:dotnet:Backlog.Modules.Inbox.Adapters.UnitTests.FileSystem.InboxUndoRouteTests.One_started_entry_refuses_the_lot_by_its_title_and_deletes_nothing]
```

The system SHALL undo a move to the backlog by deleting its tasks only while none has started, and otherwise SHALL refuse with a sentence naming the started task and change nothing.

#### Scenario: Nothing started

- **Given** an item was moved to the backlog as two tasks, neither started
- **When** the reader undoes the move
- **Then** both tasks are deleted and the item is open again

#### Scenario: One task started

- **Given** a move to the backlog whose task "Fix the scroll jump" has started
- **When** the reader undoes the move
- **Then** the undo is refused with a sentence naming "Fix the scroll jump"
- **And** the tasks and the item stay as they are

### Requirement: Undoing a merge keeps the comment

```meta
type: requirement
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxUndoTests.A_merge_is_undone_by_restoring_the_capture_and_clearing_DuplicateOf, seam:dotnet:Backlog.Modules.Inbox.UnitTests.UndoDecisionTests.Restoring_a_merged_capture_clears_DuplicateOf_and_leaves_the_comment_on_the_task]
```

The system SHALL undo a merge by restoring the capture to the state it had before it and SHALL leave the comment the merge added on the task.

#### Scenario: Merged by mistake

- **Given** a capture was merged into a task
- **When** the reader undoes the merge
- **Then** the capture is open again with no DuplicateOf
- **And** the task still carries the comment

### Requirement: An undone decision outlasts its sync echo

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.UndoOutlastsSyncEchoTests.A_restored_capture_stays_open_when_its_own_tombstone_comes_back, integration:dotnet:Backlog.Desktop.UI.UnitTests.UndoOutlastsSyncEchoTests.A_restored_capture_stays_open_when_the_feed_is_replayed_from_the_start, integration:dotnet:Backlog.Desktop.UI.UnitTests.UndoOutlastsSyncEchoTests.A_capture_returned_from_the_backlog_stays_open_when_its_routed_tombstone_comes_back, integration:dotnet:Backlog.Desktop.UI.UnitTests.UndoOutlastsSyncEchoTests.A_dismissal_pushed_after_the_restore_still_archives_the_capture, integration:dotnet:Backlog.Desktop.UI.UnitTests.UndoOutlastsSyncEchoTests.A_restored_note_stays_open_through_its_echo_and_the_phone_shows_it_again]
```

The system SHALL keep an item the reader reopened by undo open when a pull delivers a tombstone stamped at or before the reopening, and SHALL archive the item for a tombstone stamped after it.

#### Scenario: The archive's own echo

- **Given** a phone capture's archive was pushed before being undone
- **When** a pull delivers that acknowledgement back
- **Then** the item is still unprocessed

#### Scenario: A replay days later

- **Given** a phone capture's archive was synced before being undone
- **When** the desktop reads the feed again from the start three days later
- **Then** the item is still unprocessed

#### Scenario: A move to the backlog taken back

- **Given** a phone capture's move to the backlog was pushed before being undone
- **When** the next sync delivers the routed tombstone back
- **Then** the item is unprocessed and routed nowhere

#### Scenario: Dismissed again since

- **Given** a phone capture's archive was pushed before being undone
- **When** another device pushes a tombstone for it stamped after the undo
- **Then** the item is archived

#### Scenario: A note

- **Given** a phone note's archive was pushed before being undone
- **When** its tombstone comes back and the desktop syncs again
- **Then** the note is unprocessed on the desktop and the phone lists it again

### Requirement: An undo that fails is kept for the next u

```meta
type: requirement
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxUndoTests.An_undo_whose_way_back_throws_keeps_the_decision_says_so_and_the_next_U_retries_it, seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxUndoTests.A_bulk_undo_whose_second_way_back_throws_takes_back_the_first_and_keeps_the_second, seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxUndoTests.A_route_whose_way_back_throws_keeps_the_step_and_says_so, seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxUndoTests.A_bulk_undo_with_a_refusal_and_a_throw_says_both_and_keeps_only_the_throw, seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxUndoTests.A_deferral_that_throws_going_back_on_still_counts_the_undo_as_done]
```

The system SHALL keep a decision whose undo failed on top of the session's history and in its counts, say it could not be undone, and take it back on the next successful undo.

#### Scenario: The store fails once

- **Given** the store fails while the reader's archive of an item is taken back
- **When** they undo
- **Then** the undo says "Couldn't undo archive — try again."
- **And** the next undo once the store works brings the item back

#### Scenario: Part of a gesture fails

- **Given** taking back B fails after the reader archived A and B together
- **When** they undo
- **Then** A is open again while B stays archived on top of the history
- **And** the sentence ends "The rest was undone."

#### Scenario: One refused, one failed, one undone

- **Given** A, B and C went to the backlog together
- **And** A's task has started while taking B back fails
- **When** they undo
- **Then** the sentence names A's started task and says 1 of 3 was undone
- **And** only B stays on the history

### Requirement: Undoing a plan takes back its untouched Roadmap Item

```meta
type: requirement
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxPaneTests.Undoing_a_plan_with_a_project_note_takes_its_roadmap_item_back_too]
```

The system SHALL undo a Create plan by deleting its unstarted tasks and the Roadmap Item its project note laid out while nobody has changed that item, and SHALL leave the project note in the Brain.

#### Scenario: Undoing a plan with a project note takes its roadmap item back too

- **Given** a plan made from an item with Also start a project note ticked
- **When** the reader undoes it before any of its tasks has started
- **Then** its tasks and its Roadmap Item are gone

## Inbox zero

```meta
type: requirements
related: [.devbook/domain/inbox/features.md#inbox-zero]
```

### Requirement: An emptied slice reports the session

```meta
type: requirement
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxZeroTests.With_nothing_waiting_after_a_session_the_summary_replaces_the_rows_and_the_detail, seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxZeroTests.A_kind_with_no_decisions_is_left_out_and_no_list_with_waiting_items_leaves_out_its_link, seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxZeroTests.With_no_decisions_this_session_the_first_use_empty_state_stays]
```

When the Inbox empties after decisions this session, the system SHALL show the session's count per decision kind, the five deferred items returning soonest, and links to the fullest list and to Deferred.

#### Scenario: The last item decided

- **Given** the reader archived 4 items this session while seven deferred items have review dates
- **When** the last waiting item is decided
- **Then** the pane counts the 4 archives
- **And** it lists the five deferred items coming back soonest

#### Scenario: A slice that was already empty

- **Given** a list with no open items and no decisions this session
- **When** the reader opens it
- **Then** the plain empty state is shown, with no counts

### Requirement: The inbox is clear only when the Brain's inbox area is too

```meta
type: requirement
tests: seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxZeroTests.Notes_still_to_file_in_the_Brain_keep_the_inbox_from_reading_clear
```

The system SHALL NOT show inbox zero while the Brain's inbox area holds a note to file, even when the unfiled Inbox has none waiting.

#### Scenario: The Inbox emptied, the Brain not

- **Given** the reader decided the last waiting item this session and the Brain's inbox area holds two notes
- **When** the pane redraws
- **Then** the plain empty state is shown instead of "Inbox is clear"
- **And** queue health reads "2 notes to file in the Brain"

## AI triage pass

```meta
type: requirements
related: [.devbook/domain/inbox/features.md#ai-triage-pass, .devbook/arc42/adr/0023-inbox-items-may-be-read-by-the-foundry-model.md]
```

### Requirement: The pass proposes a decision with a reason for every item

```meta
type: requirement
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxTriagePassTests.Pressing_it_opens_the_review_with_the_four_groups_and_their_reasons]
```

The system SHALL show on the review screen, for every unprocessed item of the slice the model placed, a proposed plan, duplicate, single route, list filing or archive, each with its reason.

#### Scenario: Twelve items waiting

- **Given** twelve unprocessed items and the model places ten of them
- **When** the reader asks for the pass
- **Then** the screen shows the ten proposals grouped as plans, duplicates, single routes, filings and archives, each with its reason

### Requirement: Low-confidence proposals start unaccepted

```meta
type: requirement
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxTriagePassTests.Low_confidence_starts_unaccepted_and_toggling_changes_the_count_and_Apply, seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxTriagePassTests.A_duplicate_below_the_threshold_starts_on_keep_both_and_an_item_target_offers_keep_the_other]
```

The system SHALL start a proposal whose confidence is below 0.6 unaccepted and every other proposal accepted.

#### Scenario: A doubtful plan

- **Given** the pass proposes one plan at confidence 0.9 and another at 0.4
- **When** the review screen opens
- **Then** the first plan reads Accepted and the second reads Accept

### Requirement: Nothing changes until Apply

```meta
type: requirement
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxTriagePassTests.Discard_and_Back_put_the_pass_away_change_nothing_and_return_to_triage, seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxTriagePassTests.Apply_runs_the_accepted_decisions_and_pushes_one_undo_step_each]
```

The system SHALL change no item, task or list until the reader presses Apply, and SHALL then take every accepted proposal and no other.

#### Scenario: Discarding

- **Given** the review screen shows ten accepted proposals
- **When** the reader presses Discard
- **Then** every item is as it was before the pass

#### Scenario: Applying

- **Given** ten proposals are shown and the reader turns two of them off
- **When** they press Apply
- **Then** the eight accepted proposals are taken and the two others' items are unchanged

### Requirement: Items the model could not place go back to triage

```meta
type: requirement
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxTriagePassTests.Triage_them_puts_the_pass_away_and_opens_triage_on_a_left_over_item]
```

The system SHALL leave every item the model could not place unprocessed and offer it to triage from the review screen.

#### Scenario: Two left over

- **Given** the pass placed ten of twelve items
- **When** the reader looks at the review screen
- **Then** it says two items are left for them
- **And** Triage them opens triage on the first of those two

### Requirement: Apply takes each decision through its own act

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Inbox.UnitTests.TriagePassApplyTests.A_plan_routes_its_members_in_one_batch_under_a_plus_tag_built_from_its_title_with_its_repositories, seam:dotnet:Backlog.Modules.Inbox.UnitTests.TriagePassApplyTests.Two_plans_go_as_two_batches_with_two_different_tags, seam:dotnet:Backlog.Modules.Inbox.UnitTests.TriagePassApplyTests.A_merge_into_a_task_writes_the_comment_and_archives_the_capture_as_its_duplicate, seam:dotnet:Backlog.Modules.Inbox.UnitTests.TriagePassApplyTests.A_single_route_assigns_its_repositories_then_routes, seam:dotnet:Backlog.Modules.Inbox.UnitTests.TriagePassApplyTests.A_filing_moves_the_item_to_its_list_and_an_archive_archives, seam:dotnet:Backlog.Modules.Inbox.UnitTests.TriagePassApplyTests.The_decisions_run_in_the_order_given]
```

The system SHALL apply each accepted proposal through its own act — a plan as one batch route under its own plan tag, a duplicate as a merge or archive — in the order the screen lists them.

#### Scenario: Two plans

- **Given** the reader accepted two plans
- **When** they press Apply
- **Then** the backlog receives two batches, each under a different plan tag that opens with its plan's name

### Requirement: Each applied decision can be undone

```meta
type: requirement
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxTriagePassTests.Apply_runs_the_accepted_decisions_and_pushes_one_undo_step_each]
```

The system SHALL record every decision Apply takes as one step of the session's undo history.

#### Scenario: Taking the last one back

- **Given** Apply took a plan, a merge and an archive
- **When** the reader presses U
- **Then** the archive is taken back and the plan and the merge stay

### Requirement: The first refusal stops Apply and is named

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Inbox.UnitTests.TriagePassApplyTests.The_first_refusal_stops_the_rest_names_the_item_and_leaves_what_landed, seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxTriagePassTests.A_refusal_stops_the_rest_names_the_item_and_keeps_what_applied]
```

The system SHALL stop Apply at the first decision refused, keep every decision already taken, leave the rest untried and on the screen, and say which item was refused and why.

#### Scenario: A merge refused in the middle

- **Given** the backlog refuses the comment of a merge applied between a route and an archive
- **When** Apply runs
- **Then** the route stays while the archive is not tried
- **And** the screen names the item it could not merge

### Requirement: A Waiting for proposal applies with the name the reader leaves

```meta
type: requirement
related: [.devbook/domain/inbox/features.md#ai-triage-pass, .devbook/domain/inbox/requirements.md#clarify-outcomes]
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxTriagePassTests.A_waiting_for_proposal_shows_who_for_the_reader_to_change_then_applies_and_undoes, unit:dotnet:Backlog.Desktop.UI.UnitTests.InboxTriagePassDraftTests.A_waiting_for_carries_the_name_the_reader_left_and_counts_only_while_it_can_be_written, seam:dotnet:Backlog.Modules.Inbox.UnitTests.TriagePassApplyTests.Waiting_for_goes_through_the_route_w_takes_with_the_name_and_no_dates, seam:dotnet:Backlog.Modules.Inbox.UnitTests.TriagePassApplyTests.A_waiting_for_with_no_name_stops_apply_and_names_the_item]
```

The system SHALL show each Waiting for proposal with who the item waits on in an editable field, leave it out of Apply while that name is blank, and apply it as **w** does with that name.

#### Scenario: A name changed before Apply

- **Given** the pass proposes Waiting for on "Sam" for an item
- **When** the reader changes the name to "Sam the roofer" and presses Apply
- **Then** the item becomes a task waiting on "Sam the roofer" with no follow-up date
- **And** **u** takes it back

#### Scenario: A name cleared

- **Given** the pass proposes Waiting for on "Sam" and the reader clears the name
- **When** the reader looks at the header
- **Then** the field says to name who it waits on and Apply does not count the proposal

## Capture attachments

```meta
type: requirements
related: [.devbook/domain/inbox/features.md#capture-attachments]
```

### Requirement: A capture lands whatever happens to its files

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Inbox.UnitTests.AttachmentIntakeTests.A_failed_fetch_is_recorded_on_the_file_and_the_capture_still_lands, seam:dotnet:Backlog.Modules.Inbox.UnitTests.AttachmentIntakeTests.A_fetch_that_throws_is_recorded_rather_than_thrown, seam:dotnet:Backlog.Modules.Inbox.UnitTests.AttachmentIntakeTests.A_file_fetched_but_not_saved_says_this_machine_could_not_keep_it]
```

The desktop SHALL receive a capture into the Inbox even when one of its files
cannot be downloaded or kept, with that file's reason recorded on it.

#### Scenario: The download fails

- **Given** a capture from the phone that names one file
- **When** the desktop syncs and the file cannot be downloaded
- **Then** the item is in the Inbox with the file listed and the reason it failed

#### Scenario: The file cannot be written on this machine

- **Given** a capture naming one file whose download succeeds
- **When** the file cannot be saved into the item's attachment folder
- **Then** the item is in the Inbox and the file says this machine could not keep it

### Requirement: The item is saved before any file is downloaded

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Inbox.UnitTests.AttachmentIntakeTests.The_metadata_is_saved_before_any_file_is_fetched, seam:dotnet:Backlog.Modules.Inbox.UnitTests.AttachmentIntakeTests.The_files_metadata_is_recorded_on_the_item, seam:dotnet:Backlog.Modules.Inbox.UnitTests.AttachmentIntakeTests.Without_a_source_the_files_are_recorded_and_left_waiting]
```

The desktop SHALL record the files a capture names on its item, and save the
item, before it downloads any of them.

#### Scenario: A file is still on its way

- **Given** a capture that names a file
- **When** the item appears in the Inbox before the file has been downloaded
- **Then** the file is listed on the item as *Waiting to download*

### Requirement: A file is kept only when it matches what was sent

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Inbox.UnitTests.AttachmentIntakeTests.Bytes_that_do_not_match_the_captures_digest_are_not_kept, seam:dotnet:Backlog.Modules.Inbox.UnitTests.AttachmentIntakeTests.Each_file_is_written_into_the_items_folder_and_marked_downloaded]
```

The desktop SHALL keep a downloaded file only when its bytes match the sha256
the capture recorded for it.

#### Scenario: The bytes do not match

- **Given** a capture naming a file with a recorded sha256
- **When** the bytes the desktop downloads have a different sha256
- **Then** no file is written and the file is marked failed with its reason

### Requirement: A file no fetch could honour is left off the item

```meta
type: requirement
tests: seam:dotnet:Backlog.Modules.Inbox.UnitTests.AttachmentIntakeTests.A_named_file_no_fetch_could_honour_is_dropped_not_thrown
```

The desktop SHALL receive a capture that names a file with no id or a malformed
digest, leaving that file off the item instead of refusing the capture.

#### Scenario: One good file and one malformed one

- **Given** a capture naming a photo and a second file whose sha256 is not a digest
- **When** the desktop syncs
- **Then** the item is in the Inbox with the photo as its only file

### Requirement: A replayed sync page downloads nothing twice

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Inbox.UnitTests.AttachmentIntakeTests.A_replayed_page_fetches_and_writes_nothing_twice, seam:dotnet:Backlog.Modules.Inbox.UnitTests.AttachmentIntakeTests.A_replay_does_not_retry_a_failed_file_but_records_one_it_lacked, seam:dotnet:Backlog.Modules.Inbox.UnitTests.AttachmentIntakeTests.A_file_already_on_disk_with_the_right_digest_is_not_fetched]
```

When the same capture arrives again, the desktop SHALL download only the files
that have never been tried, while recording any file the item did not have yet.

#### Scenario: The same page arrives twice

- **Given** an item whose files were all downloaded
- **When** the same capture arrives again
- **Then** nothing is downloaded and nothing is written

#### Scenario: A failed file is left for the person

- **Given** an item with one failed file
- **When** the same capture arrives again, now naming one more file
- **Then** the new file is recorded and the failed file is not tried again

#### Scenario: The file is already on disk

- **Given** a file already in the item's attachment folder with the recorded sha256
- **When** the capture is received
- **Then** the file is marked downloaded without being downloaded again

### Requirement: A person can retry a failed file

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Inbox.UnitTests.AttachmentIntakeTests.Retry_fetches_a_failed_file_and_clears_its_error, seam:dotnet:Backlog.Modules.Inbox.UnitTests.AttachmentIntakeTests.Retry_that_fails_again_answers_the_reason_and_records_it, seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxPaneTests.A_file_that_failed_to_download_shows_why_and_retry_brings_it_down]
```

The Inbox SHALL download a failed file again when the person presses Retry on
it, and show either the downloaded file or the new reason.

#### Scenario: The retry succeeds

- **Given** an item showing a failed file with its reason and Retry
- **When** the person presses Retry and the download succeeds
- **Then** the file is shown as downloaded and its reason is gone

#### Scenario: The retry fails again

- **Given** an item showing a failed file
- **When** the person presses Retry and the download fails again
- **Then** the file shows the new reason and still offers Retry

### Requirement: The detail view shows every file an item arrived with

```meta
type: requirement
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxPaneTests.A_captured_picture_is_a_thumbnail_and_a_captured_file_is_a_row_with_open, seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxPaneTests.Clicking_a_picture_previews_it_in_the_app_and_open_in_external_app_hands_it_over, seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxPaneTests.A_file_not_fetched_yet_says_it_is_waiting_and_a_picture_not_on_disk_is_a_row]
```

The Inbox detail view SHALL show a downloaded picture of 8 MB or less as a
thumbnail that previews in the app, and every other file as a row with its size and Open.

#### Scenario: A picture and a document

- **Given** an item whose capture brought a photo and a PDF, both downloaded
- **When** the person opens the item
- **Then** the photo shows as a thumbnail above the body and the PDF as a row with its size and Open

#### Scenario: Clicking a picture previews it

- **Given** an item showing a downloaded photo as a thumbnail
- **When** the person clicks the thumbnail
- **Then** the photo opens in a preview inside the app
- **And** the preview offers Open in external app

#### Scenario: A picture not on this machine

- **Given** an item with a picture that has not been downloaded
- **When** the person opens the item
- **Then** the picture shows as a row saying it is waiting, not as a thumbnail

#### Scenario: A picture over 8 MB

- **Given** an item with a downloaded photo larger than 8 MB
- **When** the person opens the item
- **Then** the photo shows as a file row with its size and Open, not as a thumbnail

### Requirement: An item's kind follows its files

```meta
type: requirement
tests: seam:dotnet:Backlog.Modules.Inbox.UnitTests.AttachmentIntakeTests.A_picture_and_nothing_else_arrives_as_an_image_and_a_file_as_a_document
```

The desktop SHALL mark an item as an `image` when its only content is
pictures, and as a `document` when any of its files is not a picture.

#### Scenario: Only a photo

- **Given** a capture with a photo and no text or link
- **When** it lands in the Inbox
- **Then** the item's kind is `image`

#### Scenario: A PDF

- **Given** a capture with a PDF attached
- **When** it lands in the Inbox
- **Then** the item's kind is `document`

### Requirement: Routed tasks carry the item's files

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Inbox.UnitTests.AttachmentIntakeTests.Routing_hands_the_items_folder_to_the_task_as_its_attachment, seam:dotnet:Backlog.Modules.Inbox.UnitTests.AttachmentIntakeTests.Creating_a_plan_hands_the_items_folder_to_the_import_as_its_attachment, seam:dotnet:Backlog.Modules.Inbox.UnitTests.AttachmentIntakeTests.Routing_an_item_without_files_hands_on_no_attachment]
```

Routing an item with attachments to Tasks SHALL give every task it creates the
item's attachment folder as that task's attachment.

#### Scenario: One repository

- **Given** an item with a downloaded file, assigned to one repository
- **When** the person routes it to Tasks
- **Then** the new task's attachment is the item's attachment folder

#### Scenario: Create plan

- **Given** an item with a downloaded picture and a downloaded PDF
- **When** the person creates a plan from it
- **Then** every task the plan creates has the item's attachment folder as its attachment

#### Scenario: No files

- **Given** an item with no attachments
- **When** the person routes it to Tasks
- **Then** the new task has no attachment

## Delete

```meta
type: requirements
related: [.devbook/domain/inbox/features.md#delete]
```

### Requirement: Delete removes the item after asking

```meta
type: requirement
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxPaneTests.Delete_asks_first_and_cancelling_keeps_the_item, seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxPaneTests.Confirming_delete_removes_the_item_and_clears_the_detail, seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxPaneTests.An_archived_item_can_still_be_deleted]
```

The system SHALL offer Delete on an item in any status, ask for confirmation first, and on confirmation remove the item from every slice so it cannot be found again.

#### Scenario: Cancelling

- **Given** an item is shown in the detail
- **When** the reader cancels a Delete
- **Then** the item is still in the queue

#### Scenario: Confirming

- **Given** an item is shown in the detail
- **When** the reader presses Delete and confirms
- **Then** the item is gone from the queue and the detail shows no item

#### Scenario: Clearing the archive

- **Given** an archived item is shown in the detail
- **When** the reader looks at its acts
- **Then** Archive is not offered and Delete is

### Requirement: The phone hears about a deleted capture

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Inbox.UnitTests.DeleteItemTests.Deleting_an_open_item_from_the_phone_leaves_its_acknowledgement_in_the_outbox, seam:dotnet:Backlog.Modules.Inbox.UnitTests.DeleteItemTests.Once_the_outbox_sends_it_the_deleted_capture_is_forgotten, seam:dotnet:Backlog.Modules.Inbox.UnitTests.DeleteItemTests.Deleting_a_phone_item_the_phone_already_heard_about_owes_it_nothing]
```

Deleting an item that arrived through sync SHALL leave the acknowledgement archiving would, whenever the phone may still be offering the capture, and SHALL keep nothing once that acknowledgement has been sent.

#### Scenario: An open item from the phone

- **Given** an unprocessed item that arrived through sync
- **When** the reader deletes it
- **Then** the outbox holds one acknowledgement for its capture, stamped with the moment it was deleted

#### Scenario: Already acknowledged

- **Given** an archived item from the phone whose acknowledgement has been sent
- **When** the reader deletes it
- **Then** nothing of it is kept

### Requirement: A deleted capture does not come back

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Inbox.UnitTests.DeleteItemTests.A_replay_of_a_deleted_capture_does_not_bring_it_back, seam:dotnet:Backlog.Modules.Inbox.UnitTests.DeleteItemTests.The_phone_withdrawing_a_deleted_capture_forgets_its_acknowledgement, seam:dotnet:Backlog.Modules.Inbox.UnitTests.ReceiveCaptureTests.A_later_copy_of_a_deleted_capture_owes_its_tombstone_again_after_it, seam:dotnet:Backlog.Modules.Inbox.UnitTests.ReceiveCaptureTests.An_older_copy_of_a_deleted_capture_leaves_its_tombstone_as_it_was]
```

The system SHALL not recreate a deleted, unacknowledged capture the replica sends again, SHALL owe its acknowledgement again after a later copy, and SHALL forget it when the replica withdraws the capture.

#### Scenario: A replayed page

- **Given** a capture from the phone was deleted before its acknowledgement was pushed
- **When** the next pull carries the capture again
- **Then** no item is created

#### Scenario: The phone triaged it too

- **Given** a capture from the phone was deleted before its acknowledgement was pushed
- **When** the next pull carries the capture's tombstone
- **Then** the acknowledgement is dropped unsent

#### Scenario: The phone reworded it meanwhile

- **Given** a capture from the phone was deleted before its acknowledgement was pushed
- **When** the next pull carries a copy the phone reworded after the deletion
- **Then** no item is created
- **And** the acknowledgement is owed again under a stamp after that copy

## Queue health

```meta
type: requirements
related: [.devbook/domain/inbox/features.md#queue-health-bar]
```

> What Insights shows of the same numbers is Insights' to promise.

### Requirement: The bar splits the whole unprocessed queue by age

```meta
type: requirement
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxPaneTests.The_queue_health_bar_splits_every_unprocessed_item_by_age_and_calls_out_the_stale_ones, seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxPaneTests.The_middle_part_counts_from_three_days_up_to_the_stale_threshold, seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxPaneTests.The_queue_health_over_line_is_quiet_when_nothing_has_waited_too_long, seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxPaneTests.An_empty_queue_says_nothing_is_waiting]
```

The system SHALL show in the side menu the unprocessed count and a bar splitting those items into under 3 days, 3 to 14 days and over 14 days with the oldest one's age.

#### Scenario: A mixed queue

- **Given** unprocessed items captured two hours, five days, fifteen days and twenty days ago beside an older archived item
- **When** the pane opens
- **Then** the bar reads "1 under 3 days", "1 from 3 to 14 days" and "2 over 14 days — oldest 20 days"

#### Scenario: Nothing waiting

- **Given** no unprocessed items
- **When** the pane opens
- **Then** the side menu reads "Nothing waiting" and shows no bar

### Requirement: The Brain's inbox area is counted beside the Inbox

```meta
type: requirement
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxPaneTests.Queue_health_counts_the_notes_waiting_in_the_Brains_inbox_area, seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxPaneTests.Without_a_Brain_or_with_nothing_to_file_queue_health_says_nothing_about_the_Brain, seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxPaneTests.Pressing_the_Brain_count_asks_the_host_to_open_the_Brain_at_its_inbox_area, seam:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBrainLinkTests.An_area_folder_asked_for_opens_that_areas_tab, integration:dotnet:Backlog.Modules.Brain.UnitTests.InboxBrainTargetTests.The_notes_in_the_inbox_area_are_counted, integration:dotnet:Backlog.Modules.Brain.UnitTests.InboxBrainTargetTests.Without_a_brain_there_is_no_count]
```

The system SHALL show in queue health "n notes to file in the Brain" while the Brain's inbox area holds notes, opening the Brain at that area when pressed.

#### Scenario: Notes waiting in the Brain

- **Given** a Brain whose inbox area holds three notes
- **When** the pane opens
- **Then** queue health reads "3 notes to file in the Brain"
- **And** pressing it opens the Devbook on the Brain at its inbox area

#### Scenario: No Brain

- **Given** no Brain folder is set
- **When** the pane opens
- **Then** queue health says nothing about the Brain

## Classification and enrichment

```meta
type: requirements
related: [.devbook/domain/inbox/features.md#classification-and-enrichment]
```

### Requirement: Nothing is applied until the reader takes it

```meta
type: requirement
tests: seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxPaneTests.An_open_items_suggestions_are_numbered_rows_and_nothing_is_applied_until_one_is_taken
```

The system SHALL show every suggestion for an open item as a chip, and change the item only when the reader takes one.

#### Scenario: Suggestions on screen

- **Given** an open item for which a tag, a repository and a destination are suggested
- **When** the reader opens it
- **Then** three numbered chips show
- **And** the item is unchanged and still unprocessed

### Requirement: One key takes a suggestion

```meta
type: requirement
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxPaneTests.A_digit_on_the_detail_or_on_the_rows_takes_the_chip_with_that_number, seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxPaneTests.Pressing_a_suggestion_adds_its_tag_and_the_suggestion_leaves_the_list, seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxPaneTests.Taking_the_backlog_suggestion_routes_the_item_and_taking_archive_archives_it]
```

The system SHALL take the suggestion whose chip shows a digit when the reader presses that digit in the list or the detail, and apply it through the act the chip names.

#### Scenario: Taking a repository

- **Given** an open item whose second chip suggests a repository
- **When** the reader presses 2
- **Then** the item is assigned that repository and the chip leaves the row

#### Scenario: Taking the backlog

- **Given** an open item whose chip suggests moving it to the backlog
- **When** the reader presses that chip's digit
- **Then** the item is routed to the backlog and no suggestions remain

### Requirement: Typing is never taken as a suggestion

```meta
type: requirement
tests: seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxPaneTests.A_digit_typed_into_a_picker_or_with_a_modifier_held_takes_nothing
```

The system SHALL leave every suggestion alone when a digit is typed into a field or pressed with a modifier held.

#### Scenario: A digit in the tag picker

- **Given** an open item with a suggestion numbered 1
- **When** the reader types 1 into the tag picker
- **Then** the suggestion is still offered and the item is unchanged

### Requirement: A turned-down suggestion does not come back

```meta
type: requirement
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxPaneTests.A_dismissed_suggestion_is_recorded_and_does_not_come_back_after_a_reload, integration:dotnet:Backlog.Modules.Inbox.Adapters.UnitTests.Sqlite.SqliteInboxRepositoryTests.The_suggestions_a_reader_turned_down_come_back_with_the_item]
```

The system SHALL record a suggestion the reader turns down on the item and never offer it for that item again.

#### Scenario: After a reload

- **Given** an open item with a tag suggestion and a destination suggestion
- **When** the reader turns the tag down and the inbox reloads
- **Then** only the destination is offered, now numbered 1

### Requirement: A suggestion that cannot be taken says why

```meta
type: requirement
tests: seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxPaneTests.A_knowledge_suggestion_says_why_it_cannot_be_taken_has_no_number_and_can_still_be_dismissed
```

The system SHALL show a suggestion that cannot be taken without a number, with the reason it cannot be taken, and let the reader turn it down.

#### Scenario: A suggestion with a reason against it

- **Given** an open article whose only suggestion carries a reason it cannot be taken
- **When** the reader presses 1
- **Then** nothing happens
- **And** the chip still offers its ×

### Requirement: Routing rules are kept only when every line reads

```meta
type: requirement
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.SettingsInboxRoutingRulesTests, integration:dotnet:Backlog.Modules.Inbox.Adapters.UnitTests.FileSystem.InboxRoutingRulesStoreTests]
```

The system SHALL keep the routing rules typed on the Inbox settings page only when every line reads as `pattern => owner/repo`, and otherwise name the line and keep the rules in use.

#### Scenario: A line without an arrow

- **Given** one rule in use
- **When** the reader adds a second line with no `=>`
- **Then** the page names line 2 and the one rule stays in use

## Route to Tasks

```meta
type: requirements
related: [.devbook/domain/inbox/features.md#route-to-tasks]
```

### Requirement: Sibling tasks name each other and share a tag

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.Inbox.Adapters.UnitTests.FileSystem.InboxBacklogTargetTests.Two_repositories_make_siblings_that_name_each_other_and_share_a_general_tag, unit:dotnet:Backlog.Modules.Inbox.Adapters.UnitTests.FileSystem.InboxBacklogTargetTests.Three_repositories_make_siblings_that_each_name_the_other_two, unit:dotnet:Backlog.Modules.Inbox.Adapters.UnitTests.FileSystem.InboxBacklogTargetTests.One_repository_writes_no_sibling_line_and_no_sibling_tag, unit:dotnet:Backlog.Modules.Inbox.Adapters.UnitTests.FileSystem.InboxBacklogTargetTests.Sibling_lines_stay_the_entrys_own_prose_whatever_the_notes_hold, unit:dotnet:Backlog.Modules.Inbox.Adapters.UnitTests.FileSystem.InboxBacklogTargetTests.A_batch_links_the_siblings_of_each_item_and_only_its_own, seam:dotnet:Backlog.Modules.Inbox.UnitTests.RouteToBacklogTests.Three_repositories_go_to_the_target_as_one_request_so_the_siblings_can_name_each_other, seam:dotnet:Backlog.Modules.Inbox.UnitTests.RouteBatchToBacklogTests.Two_and_three_repository_items_go_whole_so_their_siblings_can_name_each_other]
```

The system SHALL make one task per repository for an item assigned to several, each naming the others in a "Same capture in:" line and all tagged `#from-inbox-` with the item id's last eight hex digits.

#### Scenario: Two repositories

- **Given** an item whose id ends in `9c41d07e` assigned to two repositories
- **When** it is moved to the backlog
- **Then** two tasks are made, each naming the other in a "Same capture in:" line
- **And** both are tagged `#from-inbox-9c41d07e`

#### Scenario: One repository

- **Given** an item assigned to one repository
- **When** it is moved to the backlog
- **Then** one task is made, with no "Same capture in:" line and no `#from-inbox-` tag

## Route to Event

```meta
type: requirements
related: [.devbook/domain/inbox/features.md#route-to-event, .devbook/domain/events/requirements.md#to-event-route]
```

> What the To Event route promises the Inbox item. What the event is made of is in
> [Events' requirements](../events/requirements.md#to-event-route).

### Requirement: No To Event route while the area is off

```meta
type: requirement
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxToEventTests.While_the_Events_area_is_off_To_Event_is_not_offered_anywhere, seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxToEventTests.The_shortcuts_dialog_lists_e_only_while_the_area_is_on, seam:dotnet:Backlog.Modules.Inbox.UnitTests.RouteToEventTests.While_the_Events_area_is_off_nothing_is_made_and_the_item_stays, unit:dotnet:Backlog.Modules.Inbox.Adapters.UnitTests.FileSystem.InboxEventTargetTests.The_route_is_withdrawn_while_the_flag_is_off_or_nothing_is_composed]
```

The system SHALL offer no To Event route in triage, in the item's detail or on the **e** key while the `events` flag is off.

#### Scenario: Route withdrawn

- **Given** the `events` flag is off
- **When** the person triages an Inbox item and presses **e**
- **Then** To Event is not offered and the item stays in the queue

### Requirement: The event joins the Series of its watched page

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Events.UnitTests.SpotKnowledgeEventTests.The_event_joins_the_series_whose_page_is_the_watched_page, seam:dotnet:Backlog.Modules.Inbox.UnitTests.RouteToEventTests.A_routed_item_hands_its_title_link_and_facts_to_Events_and_leaves_the_queue, unit:dotnet:Backlog.Modules.Inbox.Adapters.UnitTests.FileSystem.InboxEventTargetTests.The_items_title_link_and_facts_reach_Events_part_for_part]
```

The system SHALL put the event made from an item in the Event Series whose page is the page the item was watched from.

#### Scenario: Techorama again

- **Given** an item read from techorama.nl, the page of the Event Series "Techorama Netherlands"
- **When** the person routes the item To Event
- **Then** the Spotted event is an edition of "Techorama Netherlands"
- **And** no new Series is made

### Requirement: An unknown page starts a Series named after it

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Events.UnitTests.SpotKnowledgeEventTests.An_unknown_page_starts_a_series_named_after_it_and_linked_to_it, seam:dotnet:Backlog.Modules.Events.UnitTests.SpotKnowledgeEventTests.A_page_with_no_title_names_its_series_after_the_host, seam:dotnet:Backlog.Modules.Events.UnitTests.SpotKnowledgeEventTests.An_item_from_no_watched_page_starts_no_series]
```

The system SHALL start a new Event Series, named after the watched page's title and linked to that page, when no Series has the page the item was watched from.

#### Scenario: The first dotNET Friday

- **Given** no Event Series has the page dotnetfriday.nl, whose title is "dotNET Friday"
- **When** the person routes an item read from dotnetfriday.nl To Event
- **Then** a Series "dotNET Friday" linked to dotnetfriday.nl exists
- **And** the Spotted event is its edition

### Requirement: To Event routes once, after the event exists

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Inbox.UnitTests.RouteToEventTests.An_Events_store_that_fails_leaves_the_item_open_and_unrouted, seam:dotnet:Backlog.Modules.Inbox.UnitTests.RouteToEventTests.An_item_already_routed_makes_no_second_event, unit:dotnet:Backlog.Modules.Inbox.Adapters.UnitTests.FileSystem.InboxEventTargetTests.A_store_that_throws_is_the_event_not_made, seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxToEventTests.An_event_Events_did_not_make_is_said_and_the_item_stays]
```

The system SHALL mark an item routed To Event, with the event's id, only once Events has made the event.

#### Scenario: Events cannot take it

- **Given** an unprocessed item and an Events store that fails to write
- **When** the person routes it To Event
- **Then** the item stays unrouted in the queue
- **And** the person is told the event was not made

## Create plan from an item

```meta
type: requirements
related: [.devbook/domain/inbox/features.md#create-plan-from-an-item]
```

### Requirement: A project note is started only when asked

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Inbox.UnitTests.CreatePlanProjectNoteTests.Off_by_default_the_brain_is_not_asked_and_the_plan_goes_as_drafted, seam:dotnet:Backlog.Modules.Inbox.UnitTests.CreatePlanProjectNoteTests.On_the_note_goes_into_projects_titled_as_the_plan_with_the_items_notes_link_and_tag]
```

The system SHALL write a project note for Create plan only when Also start a project note is ticked, into the Brain's projects area, titled as the plan and naming the plan's tag.

#### Scenario: Off by default the brain is not asked and the plan goes as drafted

- **Given** an item with Also start a project note left off
- **When** the reader creates a plan from it
- **Then** the Brain is not asked and the plan goes as drafted

#### Scenario: On the note goes into projects titled as the plan with the items notes link and tag

- **Given** an item with Also start a project note ticked
- **When** the drafter answers with the plan "Sync rewrite"
- **Then** the Brain's projects area holds a note titled "Sync rewrite" that names the plan's tag

### Requirement: A project note waits for a plan

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Inbox.UnitTests.CreatePlanProjectNoteTests.A_draft_that_is_not_a_plan_writes_no_note, seam:dotnet:Backlog.Modules.Inbox.UnitTests.CreatePlanProjectNoteTests.A_note_the_brain_refuses_leaves_tasks_unasked]
```

The system SHALL write the project note only once the drafter has answered with a plan, and SHALL leave Tasks unasked when the Brain refuses the note.

#### Scenario: A draft that is not a plan writes no note

- **Given** an item with Also start a project note ticked
- **When** the drafter answers with something that is not a plan
- **Then** no note is written

#### Scenario: A note the brain refuses leaves tasks unasked

- **Given** an item with Also start a project note ticked
- **When** the Brain refuses the note
- **Then** Tasks is not asked to import the plan

## Route a batch to Tasks

```meta
type: requirements
related: [.devbook/domain/inbox/features.md#route-a-batch-to-tasks, .devbook/domain/inbox/domain.md#batch]
```

### Requirement: A batch is one plan

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Inbox.UnitTests.RouteBatchToBacklogTests.A_selection_routes_as_one_inbox_batch_and_each_item_keeps_only_its_own_entries, seam:dotnet:Backlog.Modules.Inbox.UnitTests.RouteBatchToBacklogTests.A_list_route_is_tagged_with_the_list_name_and_leaves_the_list_standing, seam:dotnet:Backlog.Modules.Inbox.UnitTests.RouteBatchToBacklogTests.Every_batch_is_a_new_plan, seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxPaneTests.The_list_confirm_says_the_deferred_items_stay_when_there_are_any, unit:dotnet:Backlog.Modules.Inbox.Adapters.UnitTests.FileSystem.InboxBacklogTargetTests.A_batch_is_one_document_whose_entries_parse_back_with_the_tag_the_id_and_the_repository]
```

The system SHALL route a batch through one plan import whose entries share a new plan tag: `+inbox-batch-` and eight hex digits for a selection, the list's name and eight hex digits for a list.

#### Scenario: Moving a selection

- **Given** three open items are picked
- **When** the reader chooses Move to backlog
- **Then** one import creates their entries, all tagged `+inbox-batch-` and the same eight hex digits

#### Scenario: Moving a list

- **Given** the list "Reading list" holds two open items
- **When** the reader confirms Move list to backlog
- **Then** both items' entries are tagged `+reading-list-` and eight hex digits
- **And** the list is still there

#### Scenario: A list with deferred items

- **Given** the list "Reading list" holds two open items and one deferred item
- **When** the reader opens Move list to backlog
- **Then** the confirmation says its 1 deferred item stays with the list
- **And** confirming routes only the two open items

### Requirement: Each item keeps its own routing

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Inbox.UnitTests.RouteBatchToBacklogTests.Each_item_goes_with_its_own_facts_and_repositories, unit:dotnet:Backlog.Modules.Inbox.Adapters.UnitTests.FileSystem.InboxBacklogTargetTests.Each_item_gets_back_only_its_own_entries_in_repository_order, unit:dotnet:Backlog.Modules.Inbox.Adapters.UnitTests.FileSystem.InboxBacklogTargetTests.A_batch_names_each_entrys_own_item_as_its_source_and_nothing_else, unit:dotnet:Backlog.Modules.Inbox.Adapters.UnitTests.FileSystem.InboxBacklogTargetTests.An_item_the_import_answered_for_only_in_part_is_named_with_what_was_made_and_the_rest_are_routed, seam:dotnet:Backlog.Modules.Inbox.UnitTests.RouteBatchToBacklogTests.A_save_that_fails_after_the_import_names_the_entries_already_made_and_keeps_the_rest]
```

For each item of a batch, the system SHALL create the draft entries Route to Tasks would create (one per repository, each naming the item as source) and record on it only those entries.

#### Scenario: Two repositories on one item

- **Given** a batch of two items, one assigned to two repositories
- **When** the batch is routed
- **Then** that item records its two entries and the other item records its one

### Requirement: A refused batch routes nothing

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Inbox.UnitTests.RouteBatchToBacklogTests.A_refusal_from_tasks_routes_nothing_and_says_the_whole_batch_was_refused, seam:dotnet:Backlog.Modules.Inbox.UnitTests.RouteBatchToBacklogTests.A_refusal_from_tasks_is_wrapped_only_for_the_items_that_were_sent, seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxPaneTests.A_batch_tasks_refused_moves_nothing_and_the_toast_says_so_once, unit:dotnet:Backlog.Modules.Inbox.Adapters.UnitTests.FileSystem.InboxBacklogTargetTests.A_refusal_from_tasks_comes_back_as_tasks_gave_it_beside_the_items_left_out]
```

The system SHALL leave every item of a batch unrouted when the import refuses the batch, and say that the whole batch was refused and every item is still in the Inbox.

#### Scenario: Tasks refuses the plan

- **Given** three picked items
- **When** the import refuses the document
- **Then** all three are still open in the queue and the message says nothing was routed

### Requirement: A decided item is left out and named

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Inbox.UnitTests.RouteBatchToBacklogTests.Routed_archived_and_missing_items_are_refused_up_front_and_the_rest_still_go, seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxPaneTests.A_decided_item_in_the_selection_is_named_and_never_sent_and_the_rest_still_go]
```

The system SHALL leave an already routed or archived item out of a batch before the import is asked, name it, and route the rest.

#### Scenario: One routed item among three

- **Given** three picked items, one already routed
- **When** the reader chooses Move to backlog
- **Then** the other two are routed and the routed one is named as refused

### Requirement: An item the batch cannot carry is left out and named

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.Inbox.Adapters.UnitTests.FileSystem.InboxBacklogTargetTests.Notes_that_would_split_or_merge_the_document_leave_only_that_item_out, unit:dotnet:Backlog.Modules.Inbox.Adapters.UnitTests.FileSystem.InboxBacklogTargetTests.With_every_item_left_out_tasks_is_not_asked, seam:dotnet:Backlog.Modules.Inbox.UnitTests.RouteBatchToBacklogTests.An_item_the_target_leaves_out_is_named_with_its_own_reason_and_the_rest_still_go, seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxPaneTests.An_item_left_out_of_the_batch_is_named_like_any_refusal_and_the_rest_still_go]
```

The system SHALL leave out of a batch, and name with its reason, an item whose notes carry a top-level heading or an unclosed code fence, and route the rest.

#### Scenario: A clipped article with its own heading

- **Given** three picked items, one whose notes open with `# Summary`
- **When** the reader chooses Move to backlog
- **Then** the other two are routed and the third is named with the reason it was left out

### Requirement: A batch never registers a repository

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.Inbox.Adapters.UnitTests.FileSystem.InboxBacklogTargetTests.An_item_naming_a_repository_the_workspace_does_not_know_is_left_out_and_never_registered, unit:dotnet:Backlog.Modules.Inbox.Adapters.UnitTests.FileSystem.InboxBacklogTargetTests.A_known_repository_is_known_whatever_its_case_or_spacing, integration:dotnet:Backlog.Modules.Inbox.Adapters.UnitTests.Sqlite.RouteBatchWithRemovedRepositoryTests.A_repository_removed_since_the_item_was_assigned]
```

The system SHALL leave out of a batch, and name, an item assigned to a repository the workspace does not know, and never register that repository.

#### Scenario: A repository removed since the item was assigned

- **Given** two picked items, one assigned to a repository no longer in the workspace
- **When** the batch is routed
- **Then** the other item is routed while the first is named
- **And** the repository is still not in the workspace

### Requirement: One route at a time

```meta
type: requirement
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxPaneTests.A_batch_in_flight_holds_the_single_route, seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxPaneTests.A_single_route_in_flight_holds_the_batch_route]
```

The system SHALL not start a single route while a batch route is running, nor a batch route while a single route is running.

#### Scenario: Moving the shown item during a batch

- **Given** a batch is being routed
- **When** the reader presses Move to backlog on the item the detail shows
- **Then** nothing more is routed and the button stays disabled until the batch finishes

### Requirement: Tasks is refreshed once per batch

```meta
type: requirement
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxPaneTests.Move_to_backlog_across_the_selection_routes_it_as_one_batch_and_refreshes_tasks_once, seam:dotnet:Backlog.Desktop.UI.UnitTests.HomeInboxWiringTests]
```

The system SHALL refresh the Tasks pane once after a batch is routed, however many items it held.

#### Scenario: Five items routed

- **Given** five picked items
- **When** they are routed as a batch
- **Then** the Tasks pane reloads once and shows all their entries

## Order a batch with the drafter

```meta
type: requirements
related: [.devbook/domain/inbox/features.md#order-a-batch-with-the-drafter, .devbook/domain/inbox/domain.md#dependency-tier]
```

### Requirement: The drafter is asked only on the press

```meta
type: requirement
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxPaneTests.Asking_the_AI_adds_its_order_as_switches_marked_inferred_and_confirm_routes_them, seam:dotnet:Backlog.Modules.Inbox.UnitTests.InferBatchOrderTests.The_batch_is_carried_in_the_draft_request_with_each_item_and_the_bare_tag, seam:dotnet:Backlog.Modules.Inbox.UnitTests.InferBatchOrderTests.One_routable_item_has_nothing_to_order_and_the_drafter_is_not_asked, seam:dotnet:Backlog.Modules.Inbox.UnitTests.InferBatchOrderTests.Create_plan_still_asks_about_one_item_with_no_batch]
```

The system SHALL make no model call about a batch until the reader presses Ask the AI to order, and one call per press.

#### Scenario: Opening the panel

- **Given** two picked items and a configured drafter
- **When** the reader routes them and the panel opens
- **Then** the drafter has not been asked
- **And** only the stated dependencies are shown

#### Scenario: Asking

- **Given** the panel is open for two items
- **When** the reader presses Ask the AI to order
- **Then** the drafter is asked once, with both items and the batch's plan tag

### Requirement: Without a drafter the ask says why it cannot run

```meta
type: requirement
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxPaneTests.Ask_the_AI_to_order_is_shown_disabled_with_its_reason_when_no_drafter_is_configured, seam:dotnet:Backlog.Modules.Inbox.UnitTests.InferBatchOrderTests.Without_a_drafter_the_order_is_not_configured_and_nothing_is_read, seam:dotnet:Backlog.Modules.Inbox.UnitTests.InferBatchOrderTests.A_drafter_that_is_not_available_gives_its_own_reason]
```

The system SHALL show Ask the AI to order disabled, titled with the drafter's reason, when no drafter is available.

#### Scenario: No drafter configured

- **Given** no plan drafter is configured
- **When** the reader opens the panel for two items
- **Then** Ask the AI to order is shown disabled with the drafter's reason as its title

### Requirement: An answer reaching outside the batch is refused whole

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.Inbox.Adapters.UnitTests.FileSystem.InboxBacklogTargetTests.A_drafted_order_is_read_as_edges_between_the_items_and_tasks_is_not_asked, unit:dotnet:Backlog.Modules.Inbox.Adapters.UnitTests.FileSystem.InboxBacklogTargetTests.A_drafted_order_naming_a_repository_outside_the_batch_is_refused_whole, unit:dotnet:Backlog.Modules.Inbox.Adapters.UnitTests.FileSystem.InboxBacklogTargetTests.A_drafted_order_naming_an_entry_outside_the_batch_is_refused_whole, seam:dotnet:Backlog.Modules.Inbox.UnitTests.InferBatchOrderTests.The_panels_repositories_are_the_ones_the_answer_may_name, seam:dotnet:Backlog.Modules.Inbox.UnitTests.InferBatchOrderTests.An_answer_the_target_refuses_adds_nothing, seam:dotnet:Backlog.Modules.Inbox.UnitTests.InferBatchOrderTests.A_drafter_failure_comes_back_as_it_is, seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxPaneTests.A_refused_order_is_named_in_the_panel_and_adds_no_switch]
```

The system SHALL offer none of the drafter's order, and say why in the panel, when its answer names a repository no batch item goes to, or an entry or `after:` outside the batch.

#### Scenario: A made-up repository

- **Given** a batch of two items routed to `acme/api`
- **When** the drafter's answer names `acme/web`
- **Then** no dependency is added and the panel says the order names a repository outside this batch

#### Scenario: A made-up item

- **Given** a batch of two items
- **When** the drafter's answer puts one after an id that is not in the batch
- **Then** no dependency is added and the panel says the order names an entry that is not in this batch

#### Scenario: Nothing is imported

- **Given** a batch of two items
- **When** the drafter's answer is read
- **Then** Tasks is not asked and no entry exists until the reader confirms

### Requirement: Inferred dependencies are proposals a person can turn off

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.InboxRouteDraftTests.The_drafters_dependencies_are_added_on_after_the_stated_ones_and_never_twice, unit:dotnet:Backlog.Desktop.UI.UnitTests.InboxRouteDraftTests.An_ask_that_adds_nothing_or_is_refused_says_so_and_confirm_waits_while_it_is_out, seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxPaneTests.Asking_the_AI_adds_its_order_as_switches_marked_inferred_and_confirm_routes_them, seam:dotnet:Backlog.Modules.Inbox.UnitTests.InferBatchOrderTests.Each_edge_read_back_is_an_inferred_dependency_on_the_other_item]
```

The system SHALL add each dependency the drafter infers between two batch items as a switch marked AI-inferred and on, never add one the panel shows between them, and route only the switches left on.

#### Scenario: A new dependency

- **Given** the panel shows no dependency between A and B
- **When** the drafter puts B after A
- **Then** an AI-inferred switch putting B after A is on
- **And** Confirm routes B with `after:` A

#### Scenario: One the item already states

- **Given** the panel puts B after A because B's notes link to A's source
- **When** the drafter also puts B after A
- **Then** the panel still shows one switch for that pair, the stated one

#### Scenario: Turned off

- **Given** an AI-inferred switch putting B after A
- **When** the reader turns it off and confirms
- **Then** B is routed with no `after:` A

#### Scenario: While the ask is out

- **Given** the reader has pressed Ask the AI to order
- **When** the drafter has not answered yet
- **Then** Confirm is disabled until it does

## Route to Brain

```meta
type: requirements
related: [.devbook/domain/inbox/features.md#route-to-brain]
```

> Local ADR 0026 decides the route.

### Requirement: To Brain writes the item as a note in the Brain's inbox area

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Inbox.UnitTests.RouteToBrainTests.A_capture_becomes_a_note_and_the_item_leaves_the_queue_as_routed, integration:dotnet:Backlog.Modules.Brain.UnitTests.InboxBrainTargetTests.A_captured_link_keeps_its_address, integration:dotnet:Backlog.Modules.Brain.UnitTests.InboxBrainTargetTests.An_inbox_note_becomes_a_brain_note_with_its_title_and_body, seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxToBrainTests.To_brain_in_triage_routes_the_item_says_where_it_went_and_moves_on, e2e:dotnet:Backlog.EndToEndTests.BrainTests.To_brain_writes_an_inbox_item_as_a_note_in_the_inbox_area]
```

The system SHALL write an item routed To Brain as a new note in the Brain's inbox area, with the item's title and body, and mark the item routed.

#### Scenario: A capture

- **Given** a captured article titled "Event sourcing in practice" and a Brain under the PARA default
- **When** the reader routes it To Brain
- **Then** `_inbox` holds a note with that title and the capture's body
- **And** the item has left the queue as routed

#### Scenario: An Inbox note

- **Given** an Inbox note titled "Standup" made on the phone
- **When** the reader routes it To Brain on the desktop
- **Then** `_inbox` holds a note titled "Standup" with the same body

### Requirement: A Brain note never rides the task feed

```meta
type: requirement
tests: seam:dotnet:Backlog.Modules.Inbox.UnitTests.RouteToBrainTests.An_inbox_note_keeps_its_title_and_body_and_stays_on_the_phone
```

The system SHALL put no `note` document on the task feed for a note written by To Brain.

#### Scenario: After routing a note

- **Given** an Inbox note the phone shows in its Notes list
- **When** the reader routes it To Brain and the phone pulls after the desktop syncs
- **Then** the phone's Notes list still shows the Inbox note and no second note

### Requirement: No Brain folder, no route

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Inbox.UnitTests.RouteToBrainTests.A_brain_that_refuses_leaves_the_item_open_and_says_why, integration:dotnet:Backlog.Modules.Brain.UnitTests.InboxBrainTargetTests.No_brain_folder_is_refused_with_the_brain_s_own_words, seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxToBrainTests.A_brain_that_is_not_set_up_is_said_and_the_item_stays]
```

The system SHALL refuse To Brain while no Brain folder is set up, say so, and leave the item open.

#### Scenario: First use

- **Given** no Brain folder is set
- **When** the reader routes an item To Brain
- **Then** the item stays in the queue and the reader is told to set up the Brain first

### Requirement: Routing the same item again reuses its untouched note

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainNoteWriterTests.Routing_the_same_item_again_reuses_the_untouched_note_it_wrote, integration:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainNoteWriterTests.An_edited_note_is_not_reused_and_is_left_as_it_is]
```

The system SHALL reuse the note an earlier To Brain of the same item wrote while the file still holds exactly that text, and SHALL write a new note once somebody has edited it.

#### Scenario: Routing the same item again reuses the untouched note it wrote

- **Given** an item whose To Brain route was undone
- **When** the reader routes it To Brain again
- **Then** the Brain holds one note for it

#### Scenario: An edited note is not reused and is left as it is

- **Given** an item routed To Brain and undone after the person edited its note
- **When** the reader routes it To Brain again
- **Then** a second note is written and the edited one is unchanged

## Notes on the phone

```meta
type: requirements
related: [.devbook/domain/inbox/features.md#notes-on-the-phone, .devbook/domain/inbox/domain.md#content-kind]
```

### Requirement: A note saves itself as it is written

```meta
type: requirement
tests: [seam:dotnet:Backlog.Mobile.UI.UnitTests.NotesScreenTests.A_new_note_is_created_a_second_after_typing_stops_and_is_then_in_the_list, seam:dotnet:Backlog.Mobile.UI.UnitTests.NotesScreenTests.The_app_going_to_the_background_before_the_second_is_up_saves_the_edit_at_once, integration:dotnet:Backlog.Mobile.UI.UnitTests.NoteTypeSwitchScreenTests.Note_and_meeting_save_themselves_as_their_own_kind]
```

The phone SHALL save a note a second after typing stops, with no save button, and say in the line at the top that it is saved.

#### Scenario: A new note

- **Given** the editor open on a new entry
- **When** the reader stops typing a new Note's title and body
- **Then** the line at the top reads "Saved"

#### Scenario: The app goes to the background before the second is up

- **Given** the reader is typing a note on the phone
- **When** the app goes to the background less than a second after the last keystroke
- **Then** the note holds what was typed
- **And** the outbox holds it to send

### Requirement: A note made on the phone reaches the desktop as a note

```meta
type: requirement
tests: integration:dotnet:Backlog.Desktop.UI.UnitTests.NoteSyncBetweenPhoneAndDesktopTests.A_note_made_on_the_phone_reaches_the_desktop_inbox_and_stays_on_the_phone
```

The system SHALL bring a note made on the phone into the desktop Inbox as an item whose kind is note.

#### Scenario: After the desktop syncs

- **Given** a note the phone saved
- **When** the desktop syncs
- **Then** the desktop Inbox shows it as a Note with its title

### Requirement: The phone Inbox shows today as one stream

```meta
type: requirement
tests: [integration:dotnet:Backlog.Mobile.UI.UnitTests.PhoneInboxScreenTests.Captures_notes_and_meetings_share_one_list_each_marked_with_its_kind]
```

The phone SHALL show under All, newest first, today's journal lines, captures the desktop has not taken in, and notes and meetings changed today, each row led by its kind's mark.

#### Scenario: Three kinds in one stream

- **Given** a capture the desktop has not taken in, a desktop note and a phone meeting, all from today
- **When** the reader opens the phone Inbox
- **Then** the stream shows all three marked by kind
- **And** the tab bar holds no Notes tab

#### Scenario: A capture the desktop took in

- **Given** a capture and a note the phone made, both shown in the phone Inbox
- **When** the phone pulls after the desktop takes the capture in
- **Then** the capture is gone from the phone Inbox and the note stays

### Requirement: Earlier captures fold into a tray

```meta
type: requirement
tests: [integration:dotnet:Backlog.Mobile.UI.UnitTests.InboxJournalFieldTests.Earlier_days_waiting_captures_fold_into_a_tray_that_presses_captures]
```

The phone SHALL fold the captures it made on earlier days that the desktop has not taken in into one tray row above the stream under All, and a tap on the tray SHALL press Captures.

#### Scenario: Yesterday's capture still waiting

- **Given** a capture the phone made yesterday that the desktop has not taken in
- **When** the reader opens the phone Inbox on All
- **Then** the tray above the stream names the capture
- **And** a tap on the tray presses Captures

### Requirement: Kind chips narrow the phone Inbox

```meta
type: requirement
tests: [integration:dotnet:Backlog.Mobile.UI.UnitTests.PhoneInboxScreenTests.The_kind_chips_are_one_group_with_exactly_one_pressed_and_one_tab_stop, integration:dotnet:Backlog.Mobile.UI.UnitTests.InboxJournalFieldTests.The_journal_chip_narrows_the_stream_to_today_s_lines]
```

The phone SHALL offer the chips All, Journal, Captures, Notes and Meetings above its Inbox stream and show only the chosen kind: today's lines under Journal, every day's items under the others.

#### Scenario: Only the meetings

- **Given** the phone Inbox holds a capture, a note and a meeting
- **When** the reader presses Meetings
- **Then** the list shows only the meeting

#### Scenario: Only today's lines

- **Given** today's journal holds two lines and the phone Inbox holds a capture
- **When** the reader presses Journal
- **Then** the list shows the two lines only

#### Scenario: Back to all

- **Given** the phone Inbox filtered to Notes
- **When** the reader presses All
- **Then** the stream shows today's capture, note and meeting

### Requirement: The editor's type switch says what the words become

```meta
type: requirement
tests: [integration:dotnet:Backlog.Mobile.UI.UnitTests.PhoneInboxScreenTests.There_is_no_add_bar_and_the_journal_field_offers_the_editor, integration:dotnet:Backlog.Mobile.UI.UnitTests.PhoneInboxScreenTests.Expand_opens_the_editor_as_a_new_journal_entry_carrying_the_typed_words, integration:dotnet:Backlog.Mobile.UI.UnitTests.NoteTypeSwitchScreenTests.A_new_entry_opens_on_journal_with_one_type_switch_and_no_title, integration:dotnet:Backlog.Mobile.UI.UnitTests.NoteTypeSwitchScreenTests.The_tools_follow_the_type, integration:dotnet:Backlog.Mobile.UI.UnitTests.NoteTypeSwitchScreenTests.A_journal_line_is_not_saved_as_it_is_typed_and_add_writes_it_into_todays_journal, integration:dotnet:Backlog.Mobile.UI.UnitTests.NoteTypeSwitchScreenTests.Send_on_capture_queues_one_inbox_capture_and_makes_no_note, integration:dotnet:Backlog.Mobile.UI.UnitTests.NoteTypeSwitchScreenTests.Note_and_meeting_save_themselves_as_their_own_kind, integration:dotnet:Backlog.Mobile.UI.UnitTests.NoteTypeSwitchScreenTests.Switching_the_type_of_a_new_entry_with_words_saves_nothing_until_it_is_edited, integration:dotnet:Backlog.Mobile.UI.UnitTests.NoteTypeSwitchScreenTests.An_item_on_the_phone_opens_on_its_own_type_and_keeps_it]
```

The phone SHALL start every new entry in one editor, opened from the Inbox journal field with the words typed so far, whose type switch decides what a save makes, and SHALL keep an item's type once it exists.

#### Scenario: A thought that becomes a capture

- **Given** "Ask Amsterdam about the cut-off" typed in the journal field
- **When** the reader presses the expand control, chooses Capture and presses Send
- **Then** the outbox holds one Inbox capture with those words
- **And** today's journal is unchanged

#### Scenario: Choosing a type saves nothing

- **Given** a new entry in the editor holding words
- **When** the reader switches it from Journal to Note to Meeting
- **Then** nothing is saved until the reader edits the words

#### Scenario: An existing note

- **Given** a note on the phone
- **When** the reader opens it
- **Then** the switch shows Note and offers no other type

### Requirement: The old Notes address opens the Inbox on notes

```meta
type: requirement
tests: [seam:dotnet:Backlog.Mobile.UI.UnitTests.NotesScreenTests.A_saved_link_to_the_notes_list, seam:dotnet:Backlog.Mobile.UI.UnitTests.NotesScreenTests.A_link_to_one_note]
```

The phone SHALL open `/notes` as its Inbox filtered to Notes, and go on opening `/notes/new` and `/notes/{id}` in the note editor.

#### Scenario: A saved link to the Notes list

- **Given** a link to `/notes`
- **When** the reader follows it
- **Then** the phone Inbox opens with the Notes chip chosen

#### Scenario: A link to one note

- **Given** a link to `/notes/{id}` of an existing note
- **When** the reader follows it
- **Then** the note opens in the editor

## Meetings on the phone

```meta
type: requirements
related: [.devbook/domain/inbox/features.md#meetings, .devbook/domain/inbox/domain.md#meeting]
```

### Requirement: A meeting is started from the editor

```meta
type: requirement
tests: [integration:dotnet:Backlog.Mobile.UI.UnitTests.PhoneInboxScreenTests.A_new_meeting_address_opens_a_meeting_with_its_recording_running_and_the_inbox_lists_it, integration:dotnet:Backlog.Mobile.UI.UnitTests.NoteTypeSwitchScreenTests.The_tools_follow_the_type]
```

The phone SHALL record only into an item of kind meeting, started from the editor's Meeting type with **Record** or from the address `/notes/new?kind=meeting`, which opens a new meeting with its recording running.

#### Scenario: Starting a meeting from the editor

- **Given** the editor open on a new entry and the microphone allowed
- **When** the reader chooses Meeting and presses Record
- **Then** the recording bar runs on the new meeting
- **And** the phone Inbox lists the item marked Meeting

#### Scenario: The meeting address

- **Given** the microphone is allowed
- **When** the reader follows a link to `/notes/new?kind=meeting`
- **Then** the editor opens on a new meeting with the recording bar running

#### Scenario: No Record on a note

- **Given** the editor open on Note
- **When** the reader looks at its tools
- **Then** they offer no Record

### Requirement: A meeting reaches the desktop as a meeting

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.NoteSyncBetweenPhoneAndDesktopTests.A_meeting_made_on_the_phone_reaches_the_desktop_as_a_meeting_and_comes_back_one, seam:dotnet:Backlog.Modules.Inbox.UnitTests.MeetingTests.A_meeting_from_the_phone_reaches_the_desktop_as_a_meeting, seam:dotnet:Backlog.Modules.Inbox.UnitTests.MeetingTests.A_meeting_is_edited_and_pushed_back_as_a_meeting]
```

The system SHALL bring a meeting made on the phone into the desktop Inbox as an item whose kind is meeting, and sync its edits both ways as a note's.

#### Scenario: After the desktop syncs

- **Given** a meeting the phone saved
- **When** the desktop syncs
- **Then** the desktop Inbox shows it with the meeting mark
- **And** the Meetings chip counts it

## Journal on the phone

```meta
type: requirements
related: [.devbook/domain/inbox/features.md#journal-on-the-phone, .devbook/domain/inbox/domain.md#journal, .devbook/domain/brain/features.md#journal, .devbook/arc42/adr/0076-the-brain-gains-a-life-lens-collections-a-journal-and-books.md]
```

### Requirement: A day's journal lines are one journal item saved on the phone first

```meta
type: requirement
tests: [integration:dotnet:Backlog.Mobile.UI.UnitTests.InboxJournalFieldTests.Enter_stamps_the_time_and_writes_the_line_into_today_s_journal_note, integration:dotnet:Backlog.Mobile.UI.UnitTests.JournalWidgetRequestTests.A_line_written_after_the_tap_with_no_signal_is_kept_on_the_phone]
```

The phone SHALL write each journal line, stamped `- HH:MM`, into the one item of kind journal titled with that day, creating it with the day's first line, and keep it on the phone before it is sent.

#### Scenario: Two lines on one day

- **Given** the phone holds no journal item for today
- **When** the reader writes lines at 09:12 and 10:40 offline
- **Then** one journal item titled with today's date holds `- 09:12 …` then `- 10:40 …`
- **And** the item is sent once the phone is back online

### Requirement: A journal never waits in the desktop Inbox

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Inbox.UnitTests.JournalNoteTests.A_journal_never_shows_in_the_queue, seam:dotnet:Backlog.Modules.Inbox.UnitTests.JournalNoteTests.A_journal_is_never_waiting_for_triage]
```

The desktop SHALL keep an item of kind journal out of the Inbox queue and out of AI triage.

#### Scenario: After the desktop syncs a journal

- **Given** a journal item the phone saved
- **When** the desktop syncs
- **Then** the desktop Inbox does not list it
- **And** no count includes it

### Requirement: Each journal line reaches the day's file once, as the phone's

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainJournalPhoneLinesTests.A_line_is_appended_once_however_often_the_note_is_handed_over, integration:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainJournalPhoneLinesTests.A_line_reworded_on_the_phone_after_it_arrived_is_not_appended_again, integration:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainJournalPhoneLinesTests.A_phone_line_edited_in_the_brain_file_is_not_appended_again, integration:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainJournalPhoneLinesTests.Two_identical_lines_need_two_in_the_file_and_desktop_lines_never_count, seam:dotnet:Backlog.Modules.Inbox.UnitTests.JournalNoteTests.On_start_the_last_week_s_journals_not_archived_are_handed_to_the_sink_oldest_day_first, seam:dotnet:Backlog.Modules.Inbox.UnitTests.JournalNoteTests.The_start_up_catch_up_survives_a_failing_sink_and_a_host_without_one, seam:dotnet:Backlog.Modules.Inbox.UnitTests.JournalNoteTests.Start_runs_the_catch_up_once]
```

The desktop SHALL append to the Brain's day file, ending `#phone`, each journal line that file does not yet hold, on every pull and on start for the last week, never twice.

#### Scenario: The same item pulled twice

- **Given** a journal item with two lines, the first in the day's file as the phone's
- **When** the desktop pulls the item twice
- **Then** the day's file holds each line once, the second appended with `#phone`
- **And** the journal item is still on the phone

#### Scenario: A line reworded on either side

- **Given** the day's file holds `- 09:12 cofee with Sam #phone`
- **When** the reader rewords it on the phone to `coffee with Sam` before the desktop pulls the item
- **Then** the day's file still holds one line at 09:12, as it stood

#### Scenario: Lines held back while no Brain was set

- **Given** yesterday's journal item arrived while no Brain folder was set
- **When** the reader sets the Brain folder and starts the app again
- **Then** yesterday's file holds the item's lines, each ending `#phone`

### Requirement: A share through Journal is a line in today's journal

```meta
type: requirement
tests: [integration:dotnet:Backlog.Mobile.UI.UnitTests.JournalShareTargetTests.A_shared_link_becomes_a_timed_line_in_today_s_journal_and_lands_on_the_inbox, integration:dotnet:Backlog.Mobile.UI.UnitTests.JournalShareTargetTests.A_share_before_the_app_was_drawn_is_added_to_the_journal_once, integration:dotnet:Backlog.Mobile.UI.UnitTests.JournalShareTargetTests.A_second_share_is_appended_under_the_first, integration:dotnet:Backlog.Mobile.UI.UnitTests.JournalShareTargetTests.A_shared_photo_is_attached_and_its_line_reads_the_file_name, integration:dotnet:Backlog.Mobile.UI.UnitTests.JournalShareTargetTests.A_shared_file_that_is_no_photo_is_not_kept_and_says_why, integration:dotnet:Backlog.Mobile.UI.UnitTests.JournalShareTargetTests.A_share_with_no_signal_is_kept_on_the_phone_and_waits_to_sync, integration:dotnet:Backlog.Mobile.UI.UnitTests.JournalShareTargetTests.A_share_through_the_capture_entry_still_captures_to_the_inbox, integration:dotnet:Backlog.Mobile.UI.UnitTests.JournalShareTargetTests.A_shared_photo_whose_journal_write_fails_leaves_no_copy_in_the_outbox_folder]
```

The phone SHALL offer Journal in the share sheet, writing a shared text, link or photo into today's journal item as a `- HH:MM` line kept on the phone until sent.

#### Scenario: A link shared with no signal

- **Given** the phone offline at 09:12
- **When** the reader shares a link to Journal from the browser
- **Then** today's journal item ends with `- 09:12` and the link
- **And** no capture reaches the Inbox

#### Scenario: A photo shared from the gallery

- **Given** the reader at 09:12 with no journal item for today
- **When** the reader shares `IMG_2041.jpg` to Journal
- **Then** today's journal item reads `- 09:12 IMG_2041.jpg` and holds the photo as `09-12 IMG_2041.jpg`

### Requirement: A share the journal cannot keep says why

```meta
type: requirement
tests: [integration:dotnet:Backlog.Mobile.UI.UnitTests.JournalShareTargetTests.A_shared_file_that_is_no_photo_is_not_kept_and_says_why, integration:dotnet:Backlog.Mobile.UI.UnitTests.JournalShareTargetTests.A_shared_photo_whose_journal_write_fails_leaves_no_copy_in_the_outbox_folder]
```

The phone SHALL keep nothing of a share through Journal that is a file but no photo, is too large to send, or whose journal write fails, and SHALL say why in the Inbox.

#### Scenario: A shared file that is no photo is not kept and says why

- **Given** the reader shares a PDF through Journal
- **When** the app opens the Inbox
- **Then** today's journal has no new line and the Inbox says why

#### Scenario: A shared photo whose journal write fails leaves no copy in the outbox folder

- **Given** the reader shares a photo through Journal
- **When** the write into today's journal fails
- **Then** no copy of the photo is left in the outbox folder

### Requirement: The Inbox journal field writes a stamped line into today's journal

```meta
type: requirement
tests: [integration:dotnet:Backlog.Mobile.UI.UnitTests.InboxJournalFieldTests.The_header_is_the_date_line_and_the_field_shows_the_time_now_and_names_its_controls, integration:dotnet:Backlog.Mobile.UI.UnitTests.InboxJournalFieldTests.Enter_stamps_the_time_and_writes_the_line_into_today_s_journal_note, integration:dotnet:Backlog.Mobile.UI.UnitTests.InboxJournalFieldTests.Shift_Enter_and_other_keys_send_nothing, integration:dotnet:Backlog.Mobile.UI.UnitTests.InboxJournalFieldTests.The_send_button_sends_and_blank_words_send_nothing, integration:dotnet:Backlog.Mobile.UI.UnitTests.InboxJournalFieldTests.Today_s_lines_are_read_only_newest_first_and_carry_their_marks, integration:dotnet:Backlog.Mobile.UI.UnitTests.InboxJournalFieldTests.Another_day_s_journal_is_not_shown]
```

The phone SHALL offer today's journal field atop its Inbox, where Enter or send writes the words into today's journal item stamped with the time now and shows the line read-only.

#### Scenario: A line from the Inbox

- **Given** the Inbox open at 09:12
- **When** the reader types "Slept badly, coffee early" and presses Enter
- **Then** today's journal item ends `- 09:12 Slept badly, coffee early`
- **And** the field is empty while the stream shows the line

#### Scenario: Another day's journal

- **Given** the phone holds yesterday's journal and none for today
- **When** the reader opens the Inbox
- **Then** neither the stream nor the Journal chip shows yesterday's lines

### Requirement: An old journal address opens the Inbox

```meta
type: requirement
tests: [integration:dotnet:Backlog.Mobile.UI.UnitTests.JournalRedirectTests.An_old_journal_address_opens_the_inbox, integration:dotnet:Backlog.Mobile.UI.UnitTests.JournalRedirectTests.The_old_compose_address_opens_the_inbox_with_the_journal_field_focused]
```

The phone SHALL open `/journal` and every `/journal/<day>` address as its Inbox in place of the address, and `/journal?compose=true` as its Inbox with the journal field focused.

#### Scenario: A saved link to a past day

- **Given** a link to `/journal/2026-11-27`
- **When** the reader follows it
- **Then** the Inbox opens
- **And** Back does not return to the old address

### Requirement: Unsent words wait while another tab is open

```meta
type: requirement
tests: [integration:dotnet:Backlog.Mobile.UI.UnitTests.InboxJournalFieldTests.Unsent_words_survive_a_tab_switch, integration:dotnet:Backlog.Mobile.UI.UnitTests.InboxJournalFieldTests.A_line_whose_write_fails_keeps_its_words_and_says_why]
```

The Inbox journal field SHALL keep its unsent words while the app runs, so leaving the Inbox and coming back brings them back, and a send whose write fails SHALL keep the words and say why.

#### Scenario: A glance at Today mid-thought

- **Given** "Half a thought" typed in the journal field
- **When** the reader opens Today and comes back to the Inbox
- **Then** the field reads "Half a thought"

### Requirement: The Journal widget opens the Inbox journal field

```meta
type: requirement
tests: [integration:dotnet:Backlog.Mobile.UI.UnitTests.JournalWidgetRequestTests.A_tap_that_launched_the_app_opens_the_inbox_with_the_journal_field_focused, integration:dotnet:Backlog.Mobile.UI.UnitTests.JournalWidgetRequestTests.A_tap_while_the_app_is_open_on_another_tab_opens_the_journal_field, integration:dotnet:Backlog.Mobile.UI.UnitTests.JournalWidgetRequestTests.A_tap_on_the_inbox_focuses_the_field_and_a_second_tap_focuses_it_again, integration:dotnet:Backlog.Mobile.UI.UnitTests.JournalWidgetRequestTests.A_line_written_after_the_tap_with_no_signal_is_kept_on_the_phone, integration:dotnet:Backlog.Mobile.UI.UnitTests.JournalWidgetRequestTests.An_unpaired_phone_shows_the_pairing_box]
```

The phone SHALL offer an Android home-screen Journal widget whose tap opens the app on the Inbox with the journal field focused, from any tab and without waiting on the network.

#### Scenario: A tap with no signal

- **Given** the phone offline at 09:12, the app closed
- **When** the reader taps the Journal widget, writes "Train is late" and sends it
- **Then** the app opens on the Inbox with the journal field focused
- **And** today's journal item ends `- 09:12 Train is late`

## Recordings on a note

```meta
type: requirements
related: [.devbook/domain/capture/features.md#meeting-recording, .devbook/domain/inbox/features.md#notes-on-the-phone, .devbook/arc42/06-runtime-view.md#meeting-recording, .devbook/arc42/adr/0048-meeting-audio-is-recorded-as-aac-in-an-adts-stream.md, .devbook/arc42/adr/0049-the-desktop-transcribes-a-meeting-recording-through-foundry-then-removes-the-audio.md]
```

> What a meeting recording on a phone note promises, on the phone and on the
> desktop that transcribes it
> ([Meeting recording](../capture/features.md#meeting-recording)).

### Requirement: A note takes AAC audio files

```meta
type: requirement
tests: [unit:dotnet:Backlog.Mobile.UI.UnitTests.AttachmentRulesTests.Recorded_audio_is_not_refused, unit:dotnet:Backlog.Mobile.UI.UnitTests.AttachmentRulesTests.Recorded_audio_reads_as_AAC_audio_and_is_no_picture, unit:dotnet:Backlog.Mobile.UI.UnitTests.AttachmentRulesTests.An_audio_file_with_no_declared_type_is_typed_by_its_extension, integration:dotnet:Backlog.Mobile.UI.UnitTests.NoteRecordingSessionTests.Stop_attaches_the_recording_to_the_note_it_was_started_on, seam:dotnet:Backlog.Mobile.UI.UnitTests.NoteRecordingScreenTests.Recording_shows_the_bar_pause_turns_to_resume_and_stop_attaches_the_recording, seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxPaneTests.A_downloaded_recording_on_a_note_plays_in_its_row]
```

The system SHALL accept an AAC audio file on a note, as `audio/aac`, `audio/mp4` or `audio/x-m4a`, within the per-file limit every note file has.

#### Scenario: A stopped recording

- **Given** a meeting on the phone
- **When** the reader records into it and presses Stop
- **Then** the meeting lists "Recording · <duration>" as AAC audio with its size
- **And** the desktop Inbox item shows the file with a player after the desktop syncs

#### Scenario: An AAC file picked from the phone

- **Given** a note on the phone
- **When** the reader attaches an `.m4a` file
- **Then** the file is on the note, not on the list of files not attached

### Requirement: A long recording rolls over to a second part without a gap

```meta
type: requirement
tests: [unit:dotnet:Backlog.Mobile.UI.UnitTests.AdtsPartWriterTests, integration:dotnet:Backlog.Mobile.UI.UnitTests.NoteRecordingSessionTests.A_recording_that_rolled_over_attaches_every_part_in_order]
```

The phone SHALL close a recording file at 24 MB and go on recording into the next part, "Recording · part 2 · <duration>", then part 3 and on by the same rule, with no audio lost between two parts.

#### Scenario: A meeting longer than one file holds

- **Given** a recording on a note that reaches 24 MB
- **When** the reader presses Stop after recording on
- **Then** the note holds "Recording · <duration>" and "Recording · part 2 · <duration>"
- **And** the second file starts where the first one ends

### Requirement: A recording cut off by a killed app is kept

```meta
type: requirement
tests: [seam:dotnet:Backlog.Mobile.UI.UnitTests.RecordingRecoveryTests, unit:dotnet:Backlog.Mobile.UI.UnitTests.AdtsPartWriterTests.A_frame_cut_short_by_a_killed_write_stays_in_the_file_but_not_in_the_duration]
```

The phone SHALL attach a recording file left behind by an app that was ended while recording to its note as "Recording (interrupted)" the next time the app starts.

#### Scenario: The phone ends the app mid-meeting

- **Given** a recording running on a note
- **When** the reader opens the app again after the phone ended it
- **Then** the note holds "Recording (interrupted)"
- **And** it plays up to the moment the app was ended

### Requirement: A phone call pauses the recording until the reader resumes it

```meta
type: requirement
tests: [integration:dotnet:Backlog.Mobile.UI.UnitTests.NoteRecordingSessionTests.A_phone_call_pauses_the_recording_and_says_so, integration:dotnet:Backlog.Mobile.UI.UnitTests.NoteRecordingSessionTests.The_end_of_a_call_leaves_the_recording_paused_until_it_is_resumed, integration:dotnet:Backlog.Mobile.UI.UnitTests.NoteRecordingSessionTests.Resume_after_a_call_takes_the_call_notice_away, seam:dotnet:Backlog.Mobile.UI.UnitTests.NoteRecordingScreenTests.A_phone_call_pauses_the_bar_and_says_why]
```

The phone SHALL pause a recording when a phone call takes the microphone, say why on the recording bar, and resume only when the reader presses Resume.

#### Scenario: A call comes in

- **Given** a recording running on a note
- **When** a phone call starts
- **Then** the recording bar reads "Paused: a phone call has the microphone"
- **And** the bar and the notification offer Resume

#### Scenario: The call ends

- **Given** a recording paused by a phone call
- **When** the call ends
- **Then** the recording stays paused until the reader presses Resume

### Requirement: A recording uploads over any connection

```meta
type: requirement
tests: [seam:dotnet:Backlog.Mobile.UI.UnitTests.NoteOutboxTests.On_mobile_data]
```

The phone SHALL upload a recording over whatever connection it has, Wi-Fi or mobile data, as it uploads a photo.

#### Scenario: On mobile data

- **Given** a stopped recording on a phone with mobile data only
- **When** the outbox next sends
- **Then** the recording uploads before the note

### Requirement: A recording whose note is deleted elsewhere gets a note of its own

```meta
type: requirement
tests: [integration:dotnet:Backlog.Mobile.UI.UnitTests.NoteRecordingSessionTests.A_note_deleted_elsewhere_while_recording_leaves_the_recording_running, integration:dotnet:Backlog.Mobile.UI.UnitTests.NoteRecordingSessionTests.A_recording_whose_note_was_deleted_elsewhere_gets_a_note_of_its_own_on_stop, seam:dotnet:Backlog.Mobile.UI.UnitTests.NoteRecordingScreenTests.A_note_deleted_elsewhere_says_where_its_recording_went]
```

The phone SHALL save a recording whose note was deleted on the desktop while it ran to a new note named "Recording · <date>".

#### Scenario: The desktop deletes the note mid-meeting

- **Given** a recording running on a note
- **When** the reader presses Stop after the phone pulls the note's deletion
- **Then** the phone Inbox holds a new note "Recording · <date>" with the recording on it

### Requirement: A downloaded recording is transcribed once per file

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Inbox.UnitTests.TranscribeRecordingsTests.A_pulled_note_with_a_recording_is_handed_to_the_queue, seam:dotnet:Backlog.Modules.Inbox.UnitTests.TranscribeRecordingsTests.The_audio_sent_is_the_file_as_it_lies_with_its_type, seam:dotnet:Backlog.Modules.Inbox.UnitTests.TranscribeRecordingsTests.A_sha256_already_transcribed_is_never_sent_again, seam:dotnet:Backlog.Modules.Inbox.UnitTests.TranscribeRecordingsTests.A_recording_not_yet_downloaded_and_a_photo_are_not_sent, seam:dotnet:Backlog.Modules.Inbox.UnitTests.TranscribeRecordingsTests.A_picked_audio_file_is_not_sent_and_stays_on_the_note, seam:dotnet:Backlog.Modules.Inbox.UnitTests.TranscribeRecordingsTests.Only_a_recorder_name_with_a_recording_type_is_a_recording, unit:dotnet:Backlog.Desktop.UI.UnitTests.RecordingNamesAreInboxRecordingsTests.Every_name_the_recorder_gives_is_a_recording_on_the_desktop, seam:dotnet:Backlog.Modules.Inbox.UnitTests.TranscribeRecordingsTests.An_archived_note_is_not_written]
```

The desktop SHALL send each downloaded recording the app made, on a note that is not archived, to transcription with no press, and never send a file whose sha256 it has already transcribed.

#### Scenario: A note arrives with a recording

- **Given** a desktop with Foundry configured
- **When** it pulls a note whose recording then downloads
- **Then** the desktop sends that file, as it lies and with its type, to transcription

#### Scenario: The same file comes back

- **Given** a recording whose sha256 the desktop has already transcribed
- **When** a note names that file again, after a re-sync or a restart
- **Then** the desktop sends nothing

#### Scenario: A file that is not ready or not audio

- **Given** a note holding a photo and a recording still downloading
- **When** the desktop takes up the note
- **Then** it sends neither

#### Scenario: A picked audio file

- **Given** a note holding "standup.m4a", an audio file the reader picked onto it
- **When** the desktop takes up the note
- **Then** it sends nothing
- **And** the file stays on the note

#### Scenario: An archived note

- **Given** an archived note with a downloaded recording
- **When** the desktop takes up the note
- **Then** it sends nothing and writes nothing

### Requirement: A long M4A recording is transcribed in five-minute parts

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.Inbox.Adapters.UnitTests.AzureFoundryInboxRecordingTranscriberTests.A_long_m4a_recording_goes_out_in_five_minute_parts_with_offsets_and_running_prompts, unit:dotnet:Backlog.Modules.Inbox.Adapters.UnitTests.AzureFoundryInboxRecordingTranscriberTests.An_m4a_that_cannot_be_read_fails_with_a_reason_and_sends_nothing, unit:dotnet:Backlog.Infrastructure.AzureFoundry.UnitTests.Mp4AacReaderTests.A_classic_m4a_written_from_adts_reads_back_frame_for_frame, unit:dotnet:Backlog.Infrastructure.AzureFoundry.UnitTests.Mp4AacReaderTests.A_fragmented_m4a_reads_its_frames_from_every_fragment_in_order, unit:dotnet:Backlog.Infrastructure.AzureFoundry.UnitTests.Mp4AacReaderTests.A_cut_off_fragmented_file_reads_up_to_its_last_whole_frame, unit:dotnet:Backlog.Infrastructure.AzureFoundry.UnitTests.Mp4AacReaderTests.A_fragmented_m4a_is_cut_into_parts_with_offsets_from_its_timescale, integration:dotnet:Backlog.Modules.Inbox.Adapters.UnitTests.Sqlite.TranscribeLongRecordingTests.A_40_minute_recording_from_the_browser]
```

The desktop SHALL transcribe an M4A recording of any length in parts of at most 5 minutes, as it does an AAC one.

#### Scenario: A 40-minute recording from the browser

- **Given** a note holding a 40-minute "Recording · <duration>" as one downloaded M4A file
- **When** the transcription answers
- **Then** `## Transcript` holds the text from start to end, headed by an offset about every five minutes

### Requirement: The transcript and summary are appended to the note as it stands

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Inbox.UnitTests.TranscribeRecordingsTests.A_downloaded_recording_is_appended_as_transcript_and_summary_and_removed_from_the_note, seam:dotnet:Backlog.Modules.Inbox.UnitTests.TranscribeRecordingsTests.An_edit_made_while_the_recording_was_out_is_kept_under_the_transcript, seam:dotnet:Backlog.Modules.Inbox.UnitTests.TranscribeRecordingsTests.Appending_a_transcript_never_replaces_the_body_and_a_second_call_changes_nothing, seam:dotnet:Backlog.Modules.Inbox.UnitTests.TranscribeRecordingsTests.Sections_already_in_a_body_saved_with_crlf_are_not_appended_again]
```

The desktop SHALL append a recording's transcript under `## Transcript` and its summary, with the action items as `- [ ]` lines, under `## Summary` to the note body as it stands when the transcription answers, never replacing that body.

#### Scenario: A recording is transcribed

- **Given** a note whose body reads "Agenda: budget." and a downloaded recording on it
- **When** the transcription answers
- **Then** the body reads "Agenda: budget." followed by `## Transcript` with the timestamped text and `## Summary` with the summary and its `- [ ]` action items

#### Scenario: The note was edited while the recording was out

- **Given** a recording sent to transcription
- **When** a phone edit to the note's body arrives before the transcription answers
- **Then** the sections are appended under the edited body

#### Scenario: The sections are already there

- **Given** a note body that already holds a recording's sections, saved with either line ending
- **When** the desktop writes those sections again
- **Then** the body is unchanged

### Requirement: A rolled-over recording is written in part order

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Inbox.UnitTests.TranscribeRecordingsTests.A_rolled_over_recordings_second_file_appends_as_part_2, seam:dotnet:Backlog.Modules.Inbox.UnitTests.TranscribeRecordingsTests.A_first_file_that_fails_holds_back_the_second_so_the_parts_keep_their_order]
```

The desktop SHALL write a note's recordings in the note's order, the second under `## Transcript (part 2)` and `## Summary (part 2)` and so on, and write no recording before an earlier one is written.

#### Scenario: Two files of one meeting

- **Given** a note holding "Recording" and "Recording · part 2", both downloaded
- **When** the desktop transcribes them
- **Then** the body holds `## Transcript` and `## Summary` before `## Transcript (part 2)` and `## Summary (part 2)`
- **And** neither file is left on the note

#### Scenario: The first file fails

- **Given** a note whose first of two recordings fails to transcribe
- **When** the desktop takes up the note
- **Then** the second is not sent
- **And** both files stay on the note

### Requirement: The recording leaves the note once its transcript is written

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Inbox.UnitTests.TranscribeRecordingsTests.A_downloaded_recording_is_appended_as_transcript_and_summary_and_removed_from_the_note, seam:dotnet:Backlog.Modules.Sync.UnitTests.AttachmentStoreHandlerTests.A_note_edit_that_drops_a_file_releases_that_file_once_it_lands]
```

The desktop SHALL remove a recording from its note in the same save that appends its sections, and push the note without it.

#### Scenario: The transcript is written

- **Given** a recording whose sections the desktop has just appended
- **When** the note is saved
- **Then** the note no longer names the recording and waits to push
- **And** once the push lands, the sync service releases the file from the attachment store

### Requirement: A failed transcription changes nothing

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Inbox.UnitTests.TranscribeRecordingsTests.A_failed_transcription_leaves_the_body_and_the_file_and_counts_one_attempt, seam:dotnet:Backlog.Modules.Inbox.UnitTests.TranscribeRecordingsTests.A_failed_write_counts_an_attempt_and_marks_nothing_transcribed_so_the_next_start_tries_again, seam:dotnet:Backlog.Modules.Inbox.UnitTests.TranscribeRecordingsTests.A_file_that_cannot_be_read_counts_an_attempt, seam:dotnet:Backlog.Modules.Inbox.UnitTests.TranscribeRecordingsTests.Nothing_is_sent_or_counted_while_foundry_is_not_configured, seam:dotnet:Backlog.Modules.Inbox.UnitTests.TranscribeRecordingsTests.A_recording_not_yet_downloaded_counts_no_attempt, seam:dotnet:Backlog.Modules.Inbox.UnitTests.TranscribeRecordingsTests.A_save_refused_for_access_counts_an_attempt_too, seam:dotnet:Backlog.Modules.Inbox.UnitTests.TranscribeRecordingsTests.A_failure_that_cannot_be_counted_leaves_the_outcome_as_it_was, integration:dotnet:Backlog.Modules.Inbox.Adapters.UnitTests.FileSystem.FileInboxTranscriptionRecordsTests.A_failure_is_counted_per_sha256_and_kept_after_a_restart_with_its_last_reason, integration:dotnet:Backlog.Modules.Inbox.Adapters.UnitTests.FileSystem.FileInboxTranscriptionRecordsTests.An_unreadable_failures_file_finds_nothing_and_is_not_overwritten]
```

When a recording cannot be transcribed or saved, the desktop SHALL leave the note body and file unchanged, count a failed attempt for its sha256, and retry on the next pull or start.

#### Scenario: The transcription fails

- **Given** a note whose body reads "Agenda." and a downloaded recording on it
- **When** the transcription fails
- **Then** the body still reads "Agenda." with the recording on the note
- **And** one failed attempt is counted for the recording

#### Scenario: The save fails

- **Given** a recording the transcription answered
- **When** saving the note fails
- **Then** its sha256 is not marked transcribed
- **And** a failed attempt is counted

#### Scenario: Foundry is not configured

- **Given** a desktop without Foundry configured
- **When** a note with a downloaded recording arrives
- **Then** nothing is sent
- **And** no attempt is counted

### Requirement: A recording that failed three times waits for Retry

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Inbox.UnitTests.TranscribeRecordingsTests.After_the_third_failure_the_recording_is_not_sent_again, seam:dotnet:Backlog.Modules.Inbox.UnitTests.TranscribeRecordingsTests.A_recording_waiting_for_retry_still_holds_back_the_files_after_it, seam:dotnet:Backlog.Modules.Inbox.UnitTests.TranscribeRecordingsTests.The_inbox_shows_a_transcription_failure_only_once_it_waits_for_retry, seam:dotnet:Backlog.Modules.Inbox.UnitTests.TranscribeRecordingsTests.Retry_clears_the_failure_record_and_queues_the_note_so_the_recording_is_sent_again, seam:dotnet:Backlog.Modules.Inbox.UnitTests.TranscribeRecordingsTests.Retry_on_a_file_the_note_does_not_have_is_refused, seam:dotnet:Backlog.Modules.Inbox.UnitTests.TranscribeRecordingsTests.Retry_that_cannot_clear_the_failure_record_answers_a_failure_rather_than_throwing, seam:dotnet:Backlog.Modules.Inbox.UnitTests.TranscribeRecordingsTests.A_success_removes_the_failure_record, seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxPaneTests.A_recording_that_failed_to_transcribe_three_times_says_why_and_retry_sends_it_again, integration:dotnet:Backlog.Modules.Inbox.Adapters.UnitTests.FileSystem.FileInboxTranscriptionRecordsTests.A_cleared_failure_is_gone_and_clearing_none_changes_nothing]
```

After a recording's third failed attempt, the desktop SHALL stop sending it, show on the note's recording row that transcription failed with the last reason, and send it again only after the reader presses Retry.

#### Scenario: The third failure

- **Given** a recording that has failed twice
- **When** its transcription fails a third time
- **Then** the note's recording row says transcription failed and why
- **And** the next pull and the next start send nothing

#### Scenario: Retry

- **Given** a recording whose row shows that transcription failed
- **When** the reader presses Retry
- **Then** the desktop sends the recording again on its next take-up of the note
- **And** a success appends the sections and removes the file as for any recording

### Requirement: A note that lost its transcript is repaired

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Inbox.UnitTests.TranscribeRecordingsTests.A_phone_edit_that_dropped_the_sections_and_named_the_file_again_is_repaired, seam:dotnet:Backlog.Modules.Inbox.UnitTests.TranscribeRecordingsTests.A_repaired_note_that_is_already_whole_is_left_alone, seam:dotnet:Backlog.Modules.Inbox.UnitTests.TranscribeRecordingsTests.A_sha256_already_transcribed_is_never_sent_again]
```

When a note names a recording whose sha256 the desktop has already transcribed, the desktop SHALL append the sections it kept for that sha256 where the body lacks them and remove the file again, without sending it.

#### Scenario: A phone edit undoes the transcript

- **Given** a recording the desktop transcribed and removed
- **When** a phone edit without the sections names the file again
- **Then** the body is the edited text followed by the kept sections
- **And** the file is gone from the note without being sent again

#### Scenario: The note is already whole

- **Given** a note holding its sections and no longer naming the recording
- **When** the desktop takes up the note again
- **Then** the note is left as it is

## Notes on the desktop

```meta
type: requirements
related: [.devbook/domain/inbox/features.md#notes-on-the-desktop]
```

### Requirement: A desktop edit to a note reaches the phone

```meta
type: requirement
tests: integration:dotnet:Backlog.Desktop.UI.UnitTests.NoteSyncBetweenPhoneAndDesktopTests.An_edit_on_the_desktop_reaches_the_phone
```

The system SHALL bring an edit the desktop makes to a note to the phone Inbox on the phone's next pull.

#### Scenario: Editing the body

- **Given** a note the phone made, shown in the desktop Inbox
- **When** the phone pulls after the reader saves an edited body on the desktop
- **Then** the phone Inbox shows the edited text

### Requirement: An archived note leaves the phone

```meta
type: requirement
tests: integration:dotnet:Backlog.Desktop.UI.UnitTests.NoteSyncBetweenPhoneAndDesktopTests.Archiving_on_the_desktop_removes_the_note_from_the_phone
```

The system SHALL take a note the desktop archives off the phone Inbox on the phone's next pull.

#### Scenario: Archiving on the desktop

- **Given** a note shown in the desktop Inbox and in the phone Inbox
- **When** the phone pulls after the reader archives it on the desktop
- **Then** the note is gone from the phone Inbox

### Requirement: Meetings have a mark and a chip of their own

```meta
type: requirement
tests: seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxPaneTests.A_meeting_has_its_own_mark_and_a_chip_beside_the_notes
```

The desktop Inbox SHALL show a meeting with a meeting mark and offer a Meetings kind chip beside the Notes one.

#### Scenario: A note and a meeting

- **Given** the desktop Inbox holds a note and a meeting
- **When** the reader presses the Meetings chip
- **Then** the list shows only the meeting, with the meeting mark

## Triage stays on the desktop

```meta
type: requirements
related: [.devbook/domain/inbox/features.md#triage-stays-on-the-desktop]
```

> Every scenario starts from captures the phone made. Beside journal lines, notes and
> meetings, they are the only items the phone Inbox shows.

### Requirement: The phone offers no triage

```meta
type: requirement
tests: seam:dotnet:Backlog.Mobile.UI.UnitTests.InboxListTests.The_list_holds_the_phones_own_captures_and_no_row_offers_triage
```

The phone SHALL offer no way to route, defer, accept or archive an Inbox Item, in its Inbox list or on an item opened from it.

#### Scenario: The list

- **Given** the phone Inbox shows two captures the phone made that the desktop has not decided
- **When** the reader looks at the list
- **Then** each row shows its sync state and none offers to route, defer, accept or archive

#### Scenario: An opened item

- **Given** the phone Inbox shows a capture the phone made that the desktop has not decided
- **When** the reader opens it
- **Then** the capture is shown with no button to route, defer, accept or archive it

## Edit and delete a capture on the phone

```meta
type: requirements
related: [.devbook/domain/inbox/features.md#edit-and-delete-a-capture-on-the-phone]
```

### Requirement: A phone edit to a capture reaches the open item

```meta
type: requirement
tests: [seam:dotnet:Backlog.Mobile.UI.UnitTests.InboxListTests.An_edit_in_the_sheet_reaches_the_service_after_a_pause_and_the_row_shows_it, seam:dotnet:Backlog.Mobile.UI.UnitTests.InboxListTests.An_edit_made_offline_shows_on_the_row_at_once_marked_waiting, integration:dotnet:Backlog.Mobile.UI.UnitTests.CaptureEditsTests.Editing_a_capture_still_waiting_rewrites_it_where_it_waits, integration:dotnet:Backlog.Mobile.UI.UnitTests.CaptureEditsTests.Editing_a_capture_that_has_left_queues_an_edit_naming_it, seam:dotnet:Backlog.Mobile.UI.UnitTests.CaptureEditOutboxTests.The_client_puts_the_new_title_and_body_on_the_captures_route, integration:dotnet:Backlog.Modules.Sync.Api.UnitTests.InboxCaptureEditEndpointTests.An_edit_answers_the_reworded_capture_and_the_desktop_pulls_it, seam:dotnet:Backlog.Modules.Inbox.UnitTests.ReceiveCaptureTests.A_later_copy_of_an_open_capture_updates_its_title_and_body, seam:dotnet:Backlog.Modules.Inbox.UnitTests.ReceiveCaptureTests.A_later_copy_of_a_decided_capture_changes_nothing]
```

The system SHALL replace the title and body of an open Inbox item with the phone's later edit of its capture, and SHALL leave a decided item as it is.

#### Scenario: A sent capture

- **Given** a capture the phone sent, open in the desktop Inbox
- **When** the desktop pulls after the reader changes its title on the phone
- **Then** the desktop item shows the new title and its tags, kind and list are unchanged

#### Scenario: A capture still waiting

- **Given** a capture still waiting in the phone's outbox
- **When** the reader changes its body
- **Then** the waiting capture is rewritten in place
- **And** the service receives only the new text

#### Scenario: Decided first

- **Given** a capture the desktop has archived
- **When** a later copy the phone reworded arrives
- **Then** the item stays archived with its old text

### Requirement: An edit on the phone is kept without a save button

```meta
type: requirement
tests: [seam:dotnet:Backlog.Mobile.UI.UnitTests.InboxListTests.Closing_the_sheet_inside_the_wait_keeps_the_edit, seam:dotnet:Backlog.Mobile.UI.UnitTests.InboxListTests.Going_to_the_background_inside_the_wait_keeps_the_edit, seam:dotnet:Backlog.Mobile.UI.UnitTests.InboxListTests.Leaving_the_page_inside_the_wait_keeps_the_edit, seam:dotnet:Backlog.Mobile.UI.UnitTests.InboxListTests.A_blank_title_keeps_the_sheet_open_with_the_reason_until_one_is_typed, seam:dotnet:Backlog.Mobile.UI.UnitTests.InboxListTests.Closing_while_a_save_is_still_writing_waits_for_it_and_stays_open_when_it_fails, seam:dotnet:Backlog.Mobile.UI.UnitTests.InboxListTests.An_edit_that_cannot_be_kept_can_be_discarded_and_the_sheet_closed]
```

The phone SHALL save a capture edit a second after typing stops and at once on closing the sheet, backgrounding or leaving, and keep the sheet open while an edit cannot be kept.

#### Scenario: Closing inside the wait

- **Given** the reader changed a capture's title less than a second ago
- **When** the reader closes the sheet
- **Then** the edit is queued and the row shows it

#### Scenario: A blank title

- **Given** the reader cleared a capture's title
- **When** the reader closes the sheet
- **Then** the sheet stays open with the reason and offers Discard changes

### Requirement: A phone delete archives the open item

```meta
type: requirement
tests: [seam:dotnet:Backlog.Mobile.UI.UnitTests.InboxListTests.Delete_asks_first_and_takes_the_capture_off_the_list, seam:dotnet:Backlog.Mobile.UI.UnitTests.InboxListTests.Deleting_a_capture_still_waiting_never_sends_it, integration:dotnet:Backlog.Mobile.UI.UnitTests.CaptureEditsTests.Deleting_a_capture_that_has_left_queues_one_withdrawal_and_drops_its_waiting_edit, seam:dotnet:Backlog.Mobile.UI.UnitTests.CaptureEditOutboxTests.The_client_acknowledges_on_the_ack_route_and_reports_what_was_answered, seam:dotnet:Backlog.Modules.Inbox.UnitTests.ReceiveCaptureTests.A_tombstone_for_an_unprocessed_item_archives_it_without_owing_an_acknowledgement, unit:dotnet:Backlog.Modules.Sync.UnitTests.InMemoryTaskReplicaPrecedenceTests.A_capture_tombstone_wins_over_a_live_capture_whatever_the_stamps]
```

The phone SHALL delete a capture only after the reader confirms, take it off its list, and send a capture still waiting in the outbox nowhere; the desktop SHALL archive the open item the capture became.

#### Scenario: A sent capture

- **Given** a capture the phone sent, open in the desktop Inbox
- **When** the desktop pulls after the reader confirms Delete on the phone
- **Then** the capture is gone from the phone's list and the desktop item is archived

#### Scenario: A capture still waiting

- **Given** a capture still waiting in the phone's outbox
- **When** the reader deletes it and confirms
- **Then** the capture leaves the outbox and the service never receives it

### Requirement: The phone says when the desktop already dealt with a capture

```meta
type: requirement
tests: [seam:dotnet:Backlog.Mobile.UI.UnitTests.InboxListTests.An_edit_of_a_capture_the_desktop_already_decided_says_so_calmly, seam:dotnet:Backlog.Mobile.UI.UnitTests.CaptureEditOutboxTests.A_capture_the_desktop_already_decided_is_delivered_and_the_person_is_told, integration:dotnet:Backlog.Modules.Sync.Api.UnitTests.InboxCaptureEditEndpointTests.An_edit_of_an_acknowledged_capture_is_not_found_with_the_inbox_code]
```

The phone SHALL count an edit or delete of a capture the desktop already decided as delivered, and SHALL say so in one line rather than as an error.

#### Scenario: Decided while the edit travelled

- **Given** the desktop archived a capture the phone still lists
- **When** the phone sends an edit of it
- **Then** the entry leaves the outbox and the phone says the desktop already dealt with it

### Requirement: A service without the edit route sets the edit aside

```meta
type: requirement
tests: [seam:dotnet:Backlog.Mobile.UI.UnitTests.CaptureEditOutboxTests.An_edit_route_the_service_lacks_is_set_aside_not_delivered]
```

The phone SHALL set aside an edit that an older service answers with a bare 404 or 405, saying "The cloud service cannot change a capture yet.", so later entries still leave.

#### Scenario: An older service

- **Given** a service deployed before the edit route
- **When** the phone sends a capture edit
- **Then** the edit is set aside as refused and the next capture is sent

## Clarify outcomes

```meta
type: requirements
related: [.devbook/domain/inbox/features.md#per-item-triage-actions, .devbook/domain/inbox/features.md#quick-triage-shortcuts, .devbook/domain/inbox/features.md#triage-mode, .devbook/domain/inbox/features.md#route-to-tasks, .devbook/domain/inbox/features.md#route-to-brain, .devbook/arc42/adr/0054-clarify-outcomes-follow-gtd-and-each-item-has-one-home.md]
```

> Local ADR 0054 decides these outcomes. The destination picker, Someday,
> Done now and Waiting for are built.

### Requirement: S, n and w take Someday, Done now and Waiting for

```meta
type: requirement
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxSomedayDoneNowTests.S_files_it_without_a_picker_and_u_takes_it_back, seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxSomedayDoneNowTests.A_decided_item_is_not_routed_again_by_s_or_n, seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxWaitingForTests.W_in_triage_asks_who_and_when_then_routes_and_moves_on, seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxWaitingForTests.A_decided_item_is_not_routed_again_by_w]
```

The system SHALL take Someday on **s**, Done now on **n** and Waiting for on **w** through the same act as the decision's button, and SHALL offer by key no act the detail withholds.

#### Scenario: Someday by key

- **Given** an unprocessed item is chosen and the Brain has a `someday` area
- **When** the reader presses s
- **Then** the item is routed into the `someday` area, as the Someday button routes it

#### Scenario: A routed item

- **Given** an item already moved to the backlog is chosen
- **When** the reader presses n or w
- **Then** the item stays as it is and no task is made

### Requirement: To Brain files where the destination picker points

```meta
type: requirement
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxToBrainTests.B_twice_on_the_detail_keeps_today_s_route_into_the_inbox_area, seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxToBrainTests.Choosing_a_project_files_the_item_into_its_folder, integration:dotnet:Backlog.Modules.Brain.Adapters.UnitTests.BrainNoteWriterTests.The_destinations_are_the_areas_and_the_project_notes, integration:dotnet:Backlog.Modules.Brain.UnitTests.InboxBrainTargetTests.A_route_with_a_destination_lands_in_it_and_names_its_area]
```

The system SHALL offer To Brain a destination picker of the Brain's areas and active `projects` notes, starting on the inbox area, and write the note into the area or beside the project note chosen.

#### Scenario: The default

- **Given** a Brain under the PARA default
- **When** the reader routes an item To Brain without changing the picker
- **Then** the note is written into `_inbox`

#### Scenario: A project

- **Given** a Brain whose `projects` area holds the note `projects/sync-rewrite.md`
- **When** the reader routes an item To Brain with *sync-rewrite* chosen
- **Then** the note is written into `projects/` beside `sync-rewrite.md`
- **And** the item leaves the queue as routed

### Requirement: Someday routes To Brain into the someday area

```meta
type: requirement
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxSomedayDoneNowTests.Someday_in_triage_files_the_item_in_the_someday_area_and_moves_on, seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxSomedayDoneNowTests.A_brain_with_no_someday_area_offers_someday_disabled_with_the_reason]
```

The system SHALL route an item taken as Someday To Brain into the Brain's `someday` area, and SHALL offer Someday disabled, with its reason, while the Brain has no `someday` area.

#### Scenario: A maybe

- **Given** a capture titled "Learn to sail" and a Brain under the PARA default
- **When** the reader takes Someday
- **Then** `someday/` holds a note titled "Learn to sail" and the item has left the queue as routed

#### Scenario: A Brain with its own areas

- **Given** a `CONVENTIONS.md` declaring the areas `work` and `home` only
- **When** the reader looks at the Someday button
- **Then** it is disabled and says the Brain has no `someday` area

### Requirement: Done now creates the task already ticked

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Inbox.UnitTests.RouteToBacklogTests.Done_now_asks_for_one_entry_completed_today_and_routes_the_item_to_it, seam:dotnet:Backlog.Modules.Inbox.UnitTests.RouteToBacklogTests.Done_now_routes_once_and_a_tasks_failure_leaves_the_item_open, unit:dotnet:Backlog.Modules.Inbox.Adapters.UnitTests.FileSystem.InboxBacklogTargetTests.Done_now_writes_a_done_entry_ticked_on_the_day]
```

The system SHALL route an item taken as Done now to a task created ticked, with today's date as its `completed:`, and mark the item routed once the task is saved.

#### Scenario: Two minutes

- **Given** a capture titled "Reply to Anna about Friday"
- **When** the reader takes Done now on 2026-11-12
- **Then** the backlog holds a task titled "Reply to Anna about Friday" ticked on 2026-11-12
- **And** the item has left the queue as routed

#### Scenario: Tasks refuses

- **Given** the Tasks side fails to save the task
- **When** the reader takes Done now
- **Then** no task is made and the item stays in the queue, unrouted

### Requirement: Waiting for creates the task with its waiting-for

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Inbox.UnitTests.RouteToBacklogTests.Waiting_for_routes_like_move_to_backlog_with_the_waiting_for_on_every_entry, seam:dotnet:Backlog.Modules.Inbox.UnitTests.RouteToBacklogTests.Waiting_for_with_nobody_writable_routes_nothing, unit:dotnet:Backlog.Modules.Inbox.Adapters.UnitTests.FileSystem.InboxBacklogTargetTests.Waiting_for_writes_the_waiting_and_followup_tokens, seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxWaitingForTests.Refused_by_tasks_it_leaves_the_item_open_and_the_dialog_up]
```

The system SHALL route an item taken as Waiting for to a task carrying the waiting-for the reader names, who and an optional follow-up date, and mark the item routed once the task is saved.

#### Scenario: A reply owed

- **Given** a capture titled "Quote for the roof"
- **When** the reader takes Waiting for, names "Jansen Roofing" and the follow-up date 2026-11-20
- **Then** the backlog holds the task with `waiting:Jansen Roofing` and `followup:2026-11-20`
- **And** the item has left the queue as routed

### Requirement: Move to backlog may set a due date or My Day

```meta
type: requirement
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxPaneTests.Move_to_backlog_from_the_detail_carries_the_due_date_and_my_day_chosen_beside_it, seam:dotnet:Backlog.Desktop.UI.UnitTests.InboxTriageModeTests.R_routes_with_the_due_date_and_my_day_chosen_in_triage_and_the_next_item_starts_clear, seam:dotnet:Backlog.Modules.Inbox.UnitTests.RouteToBacklogTests.A_due_date_reaches_the_target, seam:dotnet:Backlog.Modules.Inbox.UnitTests.RouteToBacklogTests.Add_to_my_day_picks_the_entry_for_today, unit:dotnet:Backlog.Modules.Inbox.Adapters.UnitTests.FileSystem.InboxBacklogTargetTests.A_due_date_and_my_day_parse_back_onto_the_entry]
```

The system SHALL let the reader set a due date or put the task in My Day as part of Move to backlog, and SHALL save the task with it in the same route.

#### Scenario: Due on Friday

- **Given** an unprocessed item in triage mode
- **When** the reader picks the due date 2026-11-13 and presses r
- **Then** the task the item became is due on 2026-11-13

#### Scenario: Today

- **Given** an unprocessed item in triage mode
- **When** the reader ticks My Day and presses r
- **Then** the task the item became is in today's My Day

## Capture to Inbox over MCP

```meta
type: requirements
related: [.devbook/domain/inbox/features.md#work-the-queue-over-mcp, .devbook/arc42/adr/0054-clarify-outcomes-follow-gtd-and-each-item-has-one-home.md, .devbook/arc42/adr/0012-backlog-is-an-mcp-server-inside-the-desktop-app.md]
```

> Local ADR 0054 decides the tool.

### Requirement: An assistant's capture lands in the Inbox

```meta
type: requirement
tests: [integration:dotnet:Backlog.Desktop.UI.UnitTests.InboxMcpToolsOverSqliteTests.An_assistants_capture_is_a_manual_unprocessed_item_in_the_queue, seam:dotnet:Backlog.Modules.Inbox.Adapters.UnitTests.Mcp.InboxToolsTests.Capture_goes_through_add_by_hand_as_a_manual_capture_and_answers_its_id]
```

The system SHALL make an assistant's `capture_to_inbox` call a new unprocessed Inbox item with the title and notes it sends, and SHALL write nothing into the Brain.

#### Scenario: Remind me

- **Given** an assistant connected to the app's MCP server
- **When** it calls `capture_to_inbox` with the title "Call Anna about the invoice"
- **Then** the queue holds an unprocessed item titled "Call Anna about the invoice"
- **And** the Brain's inbox area is unchanged

### Requirement: A tool call that does not read is refused with a code

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Inbox.Adapters.UnitTests.Mcp.InboxToolsTests.An_unknown_status_is_refused, seam:dotnet:Backlog.Modules.Inbox.Adapters.UnitTests.Mcp.InboxToolsTests.A_reversed_window_is_refused]
```

The system SHALL answer an Inbox tool call naming an unknown id or status, a reversed range, a blank title or a source link that is no web address with a refusal code, and change nothing.

#### Scenario: An unknown status is refused

- **Given** an assistant connected to the app's MCP server
- **When** it lists Inbox items with the status "pending"
- **Then** the call is refused with a code

#### Scenario: A reversed window is refused

- **Given** an assistant connected to the app's MCP server
- **When** it lists Inbox items from a day after the day it lists them to
- **Then** the call is refused with a code

## Imported items

```meta
type: requirements
related: [.devbook/domain/capture/features.md#import-manifest, .devbook/domain/inbox/domain.md#inbox-list, .devbook/arc42/adr/0017-inbox-import-is-a-capture-source-with-a-markdown-manifest.md]
```

> Local ADR 0017 makes import a capture source; these are the rules its items keep in the Inbox.

### Requirement: An imported item is filed only into a list that exists

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Capture.Adapters.UnitTests.InboxCaptureDeliveryTests.An_imports_facts_travel_to_the_intake_and_its_list_is_filed_by_id, seam:dotnet:Backlog.Modules.Capture.Adapters.UnitTests.InboxCaptureDeliveryTests.A_list_that_does_not_exist_lands_the_item_unfiled_and_says_so]
```

The system SHALL file an imported item in the Inbox List its `list` names when that list exists, and otherwise leave it unfiled without creating a list.

#### Scenario: A mapped list

- **Given** an Inbox List "Someday/Maybe"
- **When** a manifest item with `list: Someday/Maybe` is imported
- **Then** the item is filed in "Someday/Maybe"

#### Scenario: A list that does not exist

- **Given** no Inbox List called "Errands"
- **When** a manifest item with `list: Errands` is imported
- **Then** the item lands unfiled without a list being created
- **And** the run's line names "Errands"

### Requirement: An imported item arrives unprocessed

```meta
type: requirement
tests: seam:dotnet:Backlog.Modules.Inbox.UnitTests.ReceiveCaptureTests.A_capture_naming_a_list_is_filed_there_unprocessed
```

The system SHALL give every imported item the state `unprocessed`, filed or not.

#### Scenario: A filed item

- **Given** a manifest item with `list: Someday/Maybe`
- **When** it is imported
- **Then** it waits in the queue unprocessed, in "Someday/Maybe"
