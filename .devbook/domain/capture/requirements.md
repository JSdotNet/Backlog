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

- **Given** the capture sheet is open from the launcher's Capture shortcut with Inbox chosen
- **When** the reader saves a thought with Add to inbox
- **Then** the synced desktop Inbox shows it as a text item from Mobile

#### Scenario: Note

- **Given** the capture sheet is open from the launcher's Capture shortcut with Note chosen
- **When** the reader saves a thought with Save note
- **Then** the phone Inbox's Notes chip lists the note
- **And** the synced desktop Inbox shows it as a note from Mobile

#### Scenario: Today

- **Given** the capture sheet is open from the launcher's Capture shortcut with Today chosen
- **When** the reader saves a thought with Add to today
- **Then** the synced desktop's My Day shows a new task
- **And** the phone lists it untimed in Today's open list

### Requirement: A save leaves the sheet open for the next thought

```meta
type: requirement
tests: [seam:dotnet:Backlog.Mobile.UI.UnitTests.CaptureSheetTests.Inbox_sends_a_text_capture_and_the_sheet_stays_open_cleared, seam:dotnet:Backlog.Mobile.UI.UnitTests.CaptureSheetTests.A_save_from_any_page_but_Focus_keeps_the_sheet_open, seam:dotnet:Backlog.Mobile.UI.UnitTests.CaptureSheetTests.Note_creates_a_note_through_the_phones_notes, seam:dotnet:Backlog.Mobile.UI.UnitTests.CaptureSheetTests.Today_adds_a_task_picked_for_today]
```

The capture sheet SHALL stay open and cleared after each save, with a line naming what it did and inviting the next thought.

#### Scenario: Inbox

- **Given** the capture sheet is open from the launcher's Capture shortcut with Inbox chosen
- **When** the reader saves a thought
- **Then** the sheet stays open with an empty field and reads "Added to inbox — capture another"

#### Scenario: Note

- **Given** the capture sheet is open from the launcher's Capture shortcut with Note chosen
- **When** the reader saves a thought
- **Then** the sheet stays open with an empty field and reads "Note saved — capture another"

#### Scenario: Today

- **Given** the capture sheet is open from the launcher's Capture shortcut with Today chosen
- **When** the reader saves a thought
- **Then** the sheet stays open with an empty field and reads "Added to today — capture another"

## Speech-to-text capture

```meta
type: requirements
related: [.devbook/domain/capture/features.md#speech-to-text-capture, .devbook/arc42/adr/0045-the-sync-service-relays-dictation-audio-to-foundry-and-keeps-none-of-it.md]
```

> The requirements of dictation on the phone and its two engines, On-device and
> Cloud (local ADR 0045). The feature chapter says what the engines are and why
> Cloud is opt-in; this says what dictation promises. Seam tests prove these
> rules, because no journey walks dictation yet.

### Requirement: Dictation stays on the device until the person chooses Cloud

```meta
type: requirement
tests: [unit:dotnet:Backlog.Mobile.UI.UnitTests.DictationEngineTests.A_phone_that_was_never_asked_dictates_on_the_device, seam:dotnet:Backlog.Mobile.UI.UnitTests.SelectingSpeechTranscriberTests.On_device_is_the_engine_until_the_person_chooses_the_cloud, seam:dotnet:Backlog.Mobile.UI.UnitTests.SelectingSpeechTranscriberTests.A_change_of_engine_applies_from_the_next_turn, seam:dotnet:Backlog.Mobile.UI.UnitTests.SettingsSheetTests.The_dictation_group_offers_the_engine_on_the_device_until_the_person_chooses_the_cloud, seam:dotnet:Backlog.Mobile.UI.UnitTests.SettingsSheetTests.Choosing_the_cloud_engine_is_kept_in_the_phone_settings]
```

The phone SHALL take every dictation turn on the device until the person chooses Cloud under Settings › Dictation › Engine.

#### Scenario: Never chosen

- **Given** a phone whose Dictation engine was never chosen
- **When** the person opens Settings
- **Then** the Engine reads On-device
- **And** the next dictation turn listens on the device

#### Scenario: Cloud chosen

- **Given** the Engine reads On-device
- **When** the person chooses Cloud and presses the mic
- **Then** that turn records for the cloud
- **And** the Engine still reads Cloud when Settings opens again

### Requirement: Audio leaves the phone only on a turn the person starts with Cloud chosen

```meta
type: requirement
tests: [seam:dotnet:Backlog.Mobile.UI.UnitTests.SelectingSpeechTranscriberTests.On_device_is_the_engine_until_the_person_chooses_the_cloud, seam:dotnet:Backlog.Mobile.UI.UnitTests.SelectingSpeechTranscriberTests.The_cloud_takes_the_turn_when_chosen_and_the_phone_is_online, seam:dotnet:Backlog.Mobile.UI.UnitTests.CloudSpeechTranscriberTests.A_stopped_recording_is_posted_to_the_sync_service_and_its_text_heard, seam:dotnet:Backlog.Mobile.UI.UnitTests.CloudSpeechTranscriberTests.A_failed_recording_is_a_failed_turn_with_nothing_posted, seam:dotnet:Backlog.Mobile.UI.UnitTests.CloudSpeechTranscriberTests.An_empty_recording_is_nothing_heard_with_nothing_posted]
```

The phone SHALL send a recording to the sync service only for a dictation turn the person started with Cloud chosen, and only after the recording stops.

#### Scenario: On-device turn

- **Given** the Engine reads On-device
- **When** the person dictates a turn
- **Then** nothing is sent to the sync service

#### Scenario: Cloud turn

- **Given** the Engine reads Cloud and the phone is online
- **When** the person dictates and stops
- **Then** the phone sends that one recording
- **And** the text that comes back is added to the field

#### Scenario: Nothing recorded

- **Given** the Engine reads Cloud
- **When** a turn ends with an empty or failed recording
- **Then** nothing is sent to the sync service

### Requirement: A phone that cannot reach the cloud dictates on the device without a word

```meta
type: requirement
tests: [seam:dotnet:Backlog.Mobile.UI.UnitTests.SelectingSpeechTranscriberTests.An_offline_or_unpaired_phone_listens_on_the_device_without_a_word, seam:dotnet:Backlog.Mobile.UI.UnitTests.SelectingSpeechTranscriberTests.A_phone_that_cannot_record_dictates_on_the_device_even_with_the_cloud_chosen]
```

With Cloud chosen, a phone that is offline, unpaired, or unable to record SHALL take the turn on the device at once, with no notice.

#### Scenario: Offline

- **Given** the Engine reads Cloud and the phone is offline
- **When** the person presses the mic
- **Then** the turn listens on the device
- **And** no notice is shown

#### Scenario: Cannot record

- **Given** the Engine reads Cloud on a phone that cannot record
- **When** the person presses the mic
- **Then** the turn listens on the device

### Requirement: A cloud that cannot transcribe here hands the rest of the app run to the device

```meta
type: requirement
tests: [seam:dotnet:Backlog.Mobile.UI.UnitTests.CloudSpeechTranscriberTests.A_service_without_the_route_makes_cloud_dictation_unavailable, seam:dotnet:Backlog.Mobile.UI.UnitTests.CloudSpeechTranscriberTests.A_service_with_no_model_configured_makes_cloud_dictation_unavailable, seam:dotnet:Backlog.Mobile.UI.UnitTests.CloudSpeechTranscriberTests.An_unreachable_service_makes_cloud_dictation_unavailable, seam:dotnet:Backlog.Mobile.UI.UnitTests.CloudSpeechTranscriberTests.No_answer_within_sixty_seconds_makes_cloud_dictation_unavailable, seam:dotnet:Backlog.Mobile.UI.UnitTests.SelectingSpeechTranscriberTests.A_cloud_that_cannot_transcribe_here_says_so_once_and_the_device_takes_every_later_turn, seam:dotnet:Backlog.Mobile.UI.UnitTests.SelectingSpeechTranscriberTests.An_unreachable_cloud_falls_back_to_the_device_for_later_turns, seam:dotnet:Backlog.Mobile.UI.UnitTests.SelectingSpeechTranscriberTests.The_fallback_holds_for_every_screen_of_the_app_run_and_not_past_it]
```

When the sync service cannot transcribe here or does not answer within 60 seconds, the phone SHALL end the turn with "Cloud dictation is unavailable here; using on-device." and take every later turn of that app run on the device.

#### Scenario: Service cannot transcribe

- **Given** the Engine reads Cloud and the sync service has no model configured
- **When** the person dictates and stops
- **Then** the turn says cloud dictation is unavailable here
- **And** every later turn, on any screen, listens on the device

#### Scenario: Next start

- **Given** cloud dictation fell back to the device in an earlier app run
- **When** the app starts again and the person dictates
- **Then** the turn records for the cloud again

### Requirement: A failed transcription is a failed turn, not a fallback

```meta
type: requirement
tests: [seam:dotnet:Backlog.Mobile.UI.UnitTests.SelectingSpeechTranscriberTests.A_failed_transcription_is_no_fallback_and_the_next_turn_tries_the_cloud_again, seam:dotnet:Backlog.Mobile.UI.UnitTests.CloudSpeechTranscriberTests.A_refused_upload_is_a_failed_turn_and_the_cloud_stays_in_use]
```

When the model fails to transcribe a recording, the phone SHALL end the turn with "Transcription failed, try again." and give the next turn to the cloud again.

#### Scenario: Model fails

- **Given** the Engine reads Cloud
- **When** the person dictates and the model fails the recording
- **Then** the turn reads "Transcription failed, try again."
- **And** the next turn records for the cloud again

### Requirement: A cloud turn records for five minutes at most

```meta
type: requirement
tests: [seam:dotnet:Backlog.Mobile.UI.UnitTests.CloudSpeechTranscriberTests.A_recording_is_stopped_at_five_minutes]
```

A cloud turn SHALL stop recording after five minutes and send what it recorded.

#### Scenario: Long dictation

- **Given** the Engine reads Cloud
- **When** the person dictates for five minutes without stopping
- **Then** the recording stops and is sent

### Requirement: A cloud turn names the language only when one is chosen

```meta
type: requirement
tests: [unit:dotnet:Backlog.Mobile.UI.UnitTests.DictationEngineTests.A_cloud_turn_hints_only_a_single_language, seam:dotnet:Backlog.Mobile.UI.UnitTests.CloudSpeechTranscriberTests.The_upload_hints_the_dictation_language]
```

A cloud turn SHALL tell the model `nl` when the Dictation language is Dutch, `en` when it is English, and no language for Dutch and English or the phone's language.

#### Scenario: One language

- **Given** the Engine reads Cloud and the Dictation language is Dutch
- **When** the person dictates a turn
- **Then** the recording is sent with the language `nl`

#### Scenario: Two languages

- **Given** the Engine reads Cloud and the Dictation language is Dutch and English
- **When** the person dictates a turn
- **Then** the recording is sent with no language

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

- **Given** three captures were made with no network
- **When** the network comes back
- **Then** the phone sends them oldest first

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

#### Scenario: Foundry configured

- **Given** an AI model is configured for the Inbox and the event page source is on
- **When** the person presses Run capture now
- **Then** the run reads its pages without a call to the model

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
