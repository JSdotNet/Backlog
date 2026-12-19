# Requirements

```meta
type: requirements
related: [.devbook/domain/capture/features.md]
```

> What this context's features guarantee, one chapter per feature. Each
> requirement is one SHALL sentence with the scenarios that prove it.

## One-tap entry

```meta
type: requirements
related: [.devbook/domain/capture/features.md#one-tap-entry]
```

> The requirements of the phone's capture sheet. The feature chapter says what
> the sheet offers and why; this says what it promises. Every scenario opens
> the sheet from the launcher's Capture shortcut, because a save from Focus
> returns to Focus.

### Requirement: The capture sheet files the thought where it was told

```meta
type: requirement
tests: [seam:dotnet:Backlog.Mobile.UI.UnitTests.CaptureSheetTests.Inbox_sends_a_text_capture_and_the_sheet_stays_open_cleared, seam:dotnet:Backlog.Mobile.UI.UnitTests.CaptureSheetTests.Note_creates_a_note_through_the_phones_notes, seam:dotnet:Backlog.Mobile.UI.UnitTests.CaptureSheetTests.Today_adds_a_task_picked_for_today]
```

The capture sheet SHALL file a saved thought where the reader chose: Inbox as an ordinary capture, Note as a note, and Today as a new task in today's My Day.

#### Scenario: Inbox

Proved by: scenarios.md#a-thought-saved-to-the-inbox-reaches-the-desktop

#### Scenario: Note

Proved by: scenarios.md#a-thought-saved-as-a-note-reaches-the-desktop-as-a-note

#### Scenario: Today

Proved by: scenarios.md#a-thought-saved-for-today-is-in-my-day

### Requirement: A save leaves the sheet open for the next thought

```meta
type: requirement
tests: [seam:dotnet:Backlog.Mobile.UI.UnitTests.CaptureSheetTests.Inbox_sends_a_text_capture_and_the_sheet_stays_open_cleared, seam:dotnet:Backlog.Mobile.UI.UnitTests.CaptureSheetTests.A_save_from_any_page_but_Focus_keeps_the_sheet_open, seam:dotnet:Backlog.Mobile.UI.UnitTests.CaptureSheetTests.Note_creates_a_note_through_the_phones_notes, seam:dotnet:Backlog.Mobile.UI.UnitTests.CaptureSheetTests.Today_adds_a_task_picked_for_today]
```

The capture sheet SHALL stay open and cleared after each save, with a line naming what it did and inviting the next thought.

#### Scenario: Inbox

Proved by: scenarios.md#a-thought-saved-to-the-inbox-reaches-the-desktop

#### Scenario: Note

Proved by: scenarios.md#a-thought-saved-as-a-note-reaches-the-desktop-as-a-note

#### Scenario: Today

Proved by: scenarios.md#a-thought-saved-for-today-is-in-my-day

## Speech-to-text capture

```meta
type: requirements
related: [.devbook/domain/capture/features.md#speech-to-text-capture, .devbook/arc42/adr/0083-backlog-calls-no-hosted-model-and-foundry-leaves.md]
```

> What dictation on the phone promises. No journey walks dictation yet.

### Requirement: Dictation stays on the device

```meta
type: requirement
tests: [seam:dotnet:Backlog.Mobile.UI.UnitTests.DictationSessionTests.An_on_device_turn_reads_listening, seam:dotnet:Backlog.Mobile.UI.UnitTests.DictationSessionTests.Leaving_an_on_device_turn_stops_it_and_its_words_still_arrive]
```

The phone SHALL hear every dictation turn with its own recognizer and send no audio off the device for it.

#### Scenario: Dictating a capture

- **Given** a phone that is online and paired
- **When** the person presses the mic in the capture sheet and speaks
- **Then** the words appear in the field as heard
- **And** nothing is sent to the sync service

## Offline-first sync

```meta
type: requirements
related: [.devbook/domain/capture/features.md#offline-first-sync, .devbook/domain/capture/features.md#mobile-capture]
```

### Requirement: A resent capture is delivered once

```meta
type: requirement
tests: [seam:dotnet:Backlog.Mobile.UI.UnitTests.DeviceOutboxTests.A_retried_capture_sends_the_same_id, integration:dotnet:Backlog.Modules.Sync.Api.UnitTests.InboxCaptureEndpointTests.A_retry_with_the_same_id_answers_the_stored_capture_and_writes_nothing]
```

The sync service SHALL answer a capture resent under an id it already holds with the capture it holds, and store nothing new.

#### Scenario: A lost answer

- **Given** the phone sent a capture and lost the service's answer
- **When** the phone sends the capture again
- **Then** the service answers with the capture it already holds
- **And** the desktop gets one item

### Requirement: Captures leave in the order they were made

```meta
type: requirement
tests: [seam:dotnet:Backlog.Mobile.UI.UnitTests.DeviceOutboxTests.Entries_made_offline_leave_oldest_first_once_the_network_is_back, seam:dotnet:Backlog.Mobile.UI.UnitTests.DeviceOutboxTests.A_parked_entry_holds_the_ones_behind_it_until_a_resume_sends_them_in_order]
```

The phone SHALL send its waiting captures oldest first, holding the ones behind a capture that waits for a tap.

#### Scenario: Back online

Proved by: scenarios.md#captures-made-offline-arrive-once-the-phone-is-back

#### Scenario: A capture waiting for a tap

- **Given** the oldest waiting capture has used up its retries
- **When** the person taps it
- **Then** it is sent first
- **And** the others follow in order

## Talk note

```meta
type: requirements
related: [.devbook/domain/capture/features.md#talk-note]
```

### Requirement: A picture leaves the phone small and without its location

```meta
type: requirement
tests: [unit:dotnet:Backlog.Mobile.UI.UnitTests.PictureDownscalerTests.The_longest_edge_becomes_1600_and_the_aspect_holds, unit:dotnet:Backlog.Mobile.UI.UnitTests.PictureDownscalerTests.Every_exif_field_but_the_orientation_is_gone, unit:dotnet:Backlog.Mobile.UI.UnitTests.PictureDownscalerTests.A_small_upright_png_is_re_encoded_as_jpeg_at_its_own_size_with_no_exif, seam:dotnet:Backlog.Mobile.UI.UnitTests.NoteOutboxTests.A_phone_photo]
```

The phone SHALL send a picture on a note as a JPEG at most 1600 pixels on its longest side, with every camera detail but its orientation removed.

#### Scenario: A phone photo

- **Given** a note holds a 4000-pixel photo whose details name a location
- **When** the note syncs
- **Then** the picture sent is a JPEG 1600 pixels on its longest side
- **And** it names no location

## Run capture now

```meta
type: requirements
related: [.devbook/domain/capture/features.md#run-capture-now, .devbook/domain/capture/context.md#capture-sources]
```

> How much one run takes from each [target](context.md#capture-sources), and what
> happens when a source fails. A site's feed can list every page it has, so
> without a limit one press could fill the Inbox. A target's first look is the
> first run that finds entries there and gets through them.

### Requirement: The first look at a target delivers only its newest five entries

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Capture.UnitTests.RunCaptureCommandHandlerTests.The_first_look_at_a_target_delivers_its_newest_entries_and_passes_over_the_rest, seam:dotnet:Backlog.Modules.Capture.UnitTests.RunCaptureCommandHandlerTests.A_later_run_delivers_only_what_the_target_added_since, seam:dotnet:Backlog.Modules.Capture.UnitTests.RunCaptureCommandHandlerTests.Each_target_gets_its_own_first_look, seam:dotnet:Backlog.Modules.Capture.UnitTests.RunCaptureCommandHandlerTests.A_target_that_gave_no_entries_has_not_had_its_first_look, seam:dotnet:Backlog.Modules.Capture.UnitTests.RunCaptureCommandHandlerTests.The_first_look_takes_the_newest_by_date_whatever_order_the_feed_lists_them]
```

The first look at a target SHALL deliver at most its five newest entries, taken in the source's own order where it gives no dates, and pass the rest over for good.

#### Scenario: The first look at a target delivers its newest entries and passes over the rest

- **Given** a newly added website whose feed lists 8 entries
- **When** the person presses Run capture now
- **Then** the Inbox gets the 5 newest
- **And** the website's line says it was a first look

#### Scenario: A later run delivers only what the target added since

- **Given** a first look passed over 3 of a website's 8 entries
- **And** the feed has since added one entry
- **When** the person presses Run capture now
- **Then** the Inbox gets only the added entry

#### Scenario: Each target gets its own first look

- **Given** two newly added websites whose feeds list 8 entries each
- **When** the person presses Run capture now
- **Then** the Inbox gets 5 entries from each

#### Scenario: A target that gave no entries has not had its first look

- **Given** an earlier run found no feed on a website
- **And** the website now has a feed of 8 entries
- **When** the person presses Run capture now
- **Then** the Inbox gets the 5 newest

#### Scenario: The first look takes the newest by date whatever order the feed lists them

- **Given** a newly added website whose feed lists its 8 entries oldest first
- **When** the person presses Run capture now
- **Then** the Inbox gets the 5 with the latest dates

### Requirement: A later run takes at most twenty new entries from one target

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Capture.UnitTests.RunCaptureCommandHandlerTests.A_run_takes_at_most_twenty_new_entries_from_one_target]
```

After a target's first look, a run SHALL deliver at most twenty of its new entries, newest first or in the source's own order where it gives no dates, and pass the rest over for good.

#### Scenario: A run takes at most twenty new entries from one target

- **Given** a website that had its first look and now lists 30 new entries
- **When** the person presses Run capture now twice
- **Then** the first run delivers the 20 newest
- **And** its line says older ones were passed over
- **And** the second delivers nothing

### Requirement: A failing source does not stop the run

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Capture.UnitTests.RunCaptureCommandHandlerTests.An_adapter_that_throws_does_not_fail_the_run, seam:dotnet:Backlog.Modules.Capture.UnitTests.RunCaptureCommandHandlerTests.A_delivery_that_throws_is_that_sources_line_and_keeps_the_count_delivered_before_it, seam:dotnet:Backlog.Modules.Capture.UnitTests.RunCaptureCommandHandlerTests.An_enabled_source_with_no_adapter_reports_zero_new_items_and_says_so]
```

A run SHALL go on past a source that fails or has no Source Adapter yet, say so on that source's own line, and still count what that source had delivered.

#### Scenario: An adapter that throws does not fail the run

- **Given** YouTube and website are on and the YouTube feed times out
- **When** the person presses Run capture now
- **Then** the YouTube line says the feed timed out
- **And** the website still gets its own line

#### Scenario: A delivery that throws is that sources line and keeps the count delivered before it

- **Given** YouTube has 3 new videos and the second cannot be delivered
- **When** the person presses Run capture now
- **Then** the YouTube line reads 1 new item and the reason
- **And** the next source is still run

#### Scenario: An enabled source with no adapter reports zero new items and says so

- **Given** a source is on that has no Source Adapter yet
- **When** the person presses Run capture now
- **Then** its line says no adapter is available yet
- **And** it counts no new items

## Event page monitor

```meta
type: requirements
related: [.devbook/domain/capture/features.md#event-page-monitor, .devbook/domain/capture/domain.md#event-facts]
```

> What the event page source promises. The feature chapter says what it is for;
> its reading order and known limits are in context.md. The examples are the first pages it
> watches: dotNET Friday and Techorama.

### Requirement: The monitor takes the first step that gives an edition to come

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Capture.Adapters.UnitTests.EventPageAdapterTests.An_eventbrite_listing_watched_directly_is_read_from_its_own_structured_data, seam:dotnet:Backlog.Modules.Capture.Adapters.UnitTests.EventPageAdapterTests.Dotnet_friday_is_read_one_hop_away_on_its_eventbrite_listing, seam:dotnet:Backlog.Modules.Capture.Adapters.UnitTests.EventPageAdapterTests.Techorama_nl_is_read_from_the_dates_in_its_image_text, seam:dotnet:Backlog.Modules.Capture.Adapters.UnitTests.EventPageAdapterTests.Dotnet_friday_still_linking_its_passed_listing_is_read_on_to_the_next_date_in_its_text, seam:dotnet:Backlog.Modules.Capture.Adapters.UnitTests.EventPageAdapterTests.A_passed_structured_event_on_the_page_is_read_past_to_its_registration_link]
```

The event page monitor SHALL take an edition's dates and place from the first step giving an edition not yet ended: a schema.org event on the page, one a registration link away, or a date in the page text.

#### Scenario: Structured data on the page

- **Given** a watched page whose schema.org event starts 2026-11-27T16:30+01:00 in Nieuwegein
- **When** the person presses Run capture now
- **Then** the Inbox gets one item starting 27 November 2026 at 16:30 `+01:00` in Nieuwegein

#### Scenario: One hop to Eventbrite

- **Given** dotnetfriday.nl names 27 November in its text and links to an Eventbrite listing with a schema.org event
- **When** the person presses Run capture now
- **Then** the item takes the listing's start, 16:30 `+01:00`, rather than the page text's date

#### Scenario: A date in the page text

- **Given** techorama.nl has no schema.org event and its text reads `26 - 28 OCT 2026`
- **When** the person presses Run capture now
- **Then** the item starts on 26 October 2026 and ends on 28 October 2026, with no time

#### Scenario: A passed listing and the next date in the text

- **Given** dotnetfriday.nl links its 27 November 2026 listing, now passed
- **And** its text reads `Join us on February 12, 2027`
- **When** the person presses Run capture now
- **Then** the Inbox gets one item starting on 12 February 2027

### Requirement: Dutch and English month names are read alike

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Capture.Adapters.UnitTests.EventPageAdapterTests.A_dutch_page_is_read_like_an_english_one, unit:dotnet:Backlog.Infrastructure.Web.UnitTests.PageDatesTests.A_date_in_the_text_is_read, unit:dotnet:Backlog.Infrastructure.Web.UnitTests.PageDatesTests.A_month_is_known_by_its_first_three_letters_in_either_language]
```

The event page monitor SHALL read a date pattern whose month is written in English or in Dutch, in full or abbreviated.

#### Scenario: A Dutch page

- **Given** a watched page whose text reads `11 - 13 mei 2027`
- **When** the person presses Run capture now
- **Then** the item starts on 11 May 2027 and ends on 13 May 2027

### Requirement: A page with no date still arrives

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Capture.Adapters.UnitTests.EventPageAdapterTests.A_page_with_no_date_arrives_with_its_link_only]
```

The event page monitor SHALL deliver an item with the page's title and link and no dates when no step gives a date.

#### Scenario: No date found

- **Given** a watched page with no schema.org event, no registration link and no date in its text
- **When** the person presses Run capture now
- **Then** the Inbox gets one item with the page's link and no dates

### Requirement: A past edition is skipped

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Capture.Adapters.UnitTests.EventPageAdapterTests.Techorama_be_still_showing_last_springs_edition_gives_no_entry, seam:dotnet:Backlog.Modules.Capture.Adapters.UnitTests.EventPageAdapterTests.Techorama_nl_after_its_edition_gives_no_entry_and_says_why, seam:dotnet:Backlog.Modules.Capture.Adapters.UnitTests.EventPageAdapterTests.Dotnet_friday_after_its_listed_edition_with_no_new_date_says_it_has_passed, seam:dotnet:Backlog.Modules.Capture.Adapters.UnitTests.EventPageAdapterTests.A_failed_hop_after_a_passed_event_is_named_beside_it]
```

The event page monitor SHALL deliver no item for an edition whose end date is before today.

#### Scenario: Last year's edition still on the page

- **Given** today is 10 November 2026 and techorama.be still shows `11 - 13 MAY 2026`
- **When** the person presses Run capture now
- **Then** no item is delivered for techorama.be

#### Scenario: A passed listing and no next date

- **Given** today is 28 November 2026 and dotnetfriday.nl still links its 27 November 2026 listing, with no dated text
- **When** the person presses Run capture now
- **Then** no item is delivered
- **And** the run says the edition ended on 27 November 2026

### Requirement: An edition is delivered once

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Capture.Adapters.UnitTests.EventPageAdapterTests.An_edition_keeps_its_id_across_runs_and_next_years_gets_its_own, seam:dotnet:Backlog.Modules.Capture.UnitTests.RunCaptureCommandHandlerTests.Entries_the_receiving_side_already_holds_are_not_counted_as_new, seam:dotnet:Backlog.Modules.Capture.Adapters.UnitTests.EventPageAdapterTests.Two_editions_in_the_same_year_and_place_are_told_apart_by_their_own_url, seam:dotnet:Backlog.Modules.Capture.Adapters.UnitTests.EventPageAdapterTests.A_passed_edition_still_on_the_page_does_not_move_the_next_ones_id, seam:dotnet:Backlog.Modules.Capture.Adapters.UnitTests.EventPageAdapterTests.The_edition_that_starts_first_keeps_the_plain_id_wherever_the_page_lists_it, seam:dotnet:Backlog.Modules.Capture.Adapters.UnitTests.EventPageAdapterTests.A_later_edition_with_a_url_is_told_apart_from_a_first_one_without, seam:dotnet:Backlog.Modules.Capture.Adapters.UnitTests.EventPageAdapterTests.An_event_carried_twice_is_one_edition]
```

The event page monitor SHALL deliver each edition once, knowing it by its listing id or else by its page URL, year and place, plus its own URL when an earlier upcoming edition shares those.

#### Scenario: A second run

- **Given** the 27 November 2026 dotNET Friday was delivered on an earlier run
- **When** the person presses Run capture now again
- **Then** no new item is delivered for it

#### Scenario: Next year's edition

- **Given** the 2026 edition on techorama.nl was delivered
- **And** the page now shows the 2027 edition
- **When** the person presses Run capture now
- **Then** the Inbox gets one new item, for the 2027 edition

#### Scenario: Two editions in one year and place

- **Given** a watched page lists spring and autumn 2027 Utrecht meetups, each with its own `url`
- **And** the spring one was delivered before
- **When** the person presses Run capture now
- **Then** the Inbox gets one new item, for the autumn meetup

#### Scenario: A moved date

- **Given** an edition delivered on an earlier run whose page now shows a later date
- **When** the person presses Run capture now
- **Then** no new item is delivered
- **And** the Inbox item keeps its first date

### Requirement: The monitor reads pages only when asked

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Capture.Adapters.UnitTests.EventPageAdapterTests.A_day_passing_reads_no_page_until_a_run_is_asked_for, integration:dotnet:Backlog.Modules.Capture.Adapters.UnitTests.CaptureAdapterRegistrationTests.With_the_event_page_source_on_a_day_passes_without_a_read_until_a_run]
```

The event page monitor SHALL read its pages only when the person presses Run capture now.

#### Scenario: The app left open

- **Given** the event page source is on with two watched pages
- **When** a day passes with the app open and nobody presses Run capture now
- **Then** neither page is read

### Requirement: The monitor asks no AI model

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Capture.Adapters.UnitTests.EventPageAdapterTests.A_run_reads_only_the_watched_page_and_its_hop_and_asks_no_ai_model]
```

The event page monitor SHALL read every page by its fixed rules and send no page to an AI model.

#### Scenario: A run

- **Given** the event page source is on with a watched page
- **When** the person presses Run capture now
- **Then** the run reads the page by its fixed rules and calls no model

### Requirement: No event page source while the area is off

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Capture.UnitTests.RunCaptureCommandHandlerTests.A_source_that_is_not_offered_is_not_run_and_its_stored_choice_is_kept, unit:dotnet:Backlog.Modules.Capture.Adapters.UnitTests.EventsAreaSourceAvailabilityTests.The_event_page_is_offered_only_while_the_events_flag_is_on, integration:dotnet:Backlog.Desktop.UI.UnitTests.CaptureSourcesPanelTests.The_event_page_source_is_not_listed_while_it_is_not_offered]
```

The system SHALL neither list nor run the event page source while the `events` flag is off.

#### Scenario: Area off

- **Given** the `events` flag is off
- **And** a stored event page source is switched on
- **When** the person opens the Sources panel and presses Run capture now
- **Then** the panel lists no event page source
- **And** the run reads no event page


## Import manifest

```meta
type: requirements
related: [.devbook/domain/capture/features.md#import-manifest, .devbook/arc42/adr/0017-inbox-import-is-a-capture-source-with-a-markdown-manifest.md]
```

### Requirement: An import adds only the items not already there

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Inbox.UnitTests.ReceiveCaptureTests.A_known_capture_is_not_refiled_by_a_second_import, seam:dotnet:Backlog.Modules.Capture.UnitTests.RunCaptureCommandHandlerTests.An_imports_line_names_its_tool_and_counts_what_was_already_known, unit:dotnet:Backlog.Modules.Capture.Adapters.UnitTests.ImportManifestReaderTests.The_fallback_id_is_the_skills]
```

An import SHALL add only the manifest items whose tool and external id, or else title and capture time, are not already in the Inbox.

#### Scenario: An overlapping manifest

- **Given** a Microsoft To Do manifest of 30 items was imported
- **When** the person imports a manifest holding those 30 items and 12 more
- **Then** the line reads "Import (microsoft-todo): 12 new items · 30 already known."

### Requirement: An import is taken whole

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Capture.UnitTests.RunCaptureCommandHandlerTests.An_import_is_taken_whole_however_many_items_it_holds]
```

One import SHALL add every readable manifest item that no earlier import brought in, however many there are.

#### Scenario: An import is taken whole however many items it holds

- **Given** a manifest of 30 readable items, none imported before
- **When** the person imports it
- **Then** the Inbox gets all 30
- **And** the line says "30 new items · 0 already known"

### Requirement: An unreadable item is skipped and named

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.Capture.Adapters.UnitTests.ImportManifestReaderTests.An_item_that_cannot_be_read_is_skipped_with_a_proofreading_note, unit:dotnet:Backlog.Modules.Capture.Adapters.UnitTests.ImportManifestReaderTests.A_broken_meta_fence_skips_that_item_and_says_which, integration:dotnet:Backlog.Modules.Capture.Adapters.UnitTests.ImportFileAdapterTests.A_broken_item_is_a_note_and_the_rest_still_come]
```

An import SHALL skip a manifest item it cannot read, name it with what to change in the run's line, and import the rest.

#### Scenario: A missing capture time

- **Given** a manifest whose first item "Buy oat milk" has no captured_at
- **When** the person imports it
- **Then** the other items arrive
- **And** the line asks for a captured_at on item 1 "Buy oat milk"
