# Invariants

```meta
type: invariants
```

What each aggregate on [`domain.md`](domain.md) enforces, one chapter per aggregate: each rule, where it is enforced, and the unit test that proves it.

## Inbox Item

```meta
type: invariants
related: [.devbook/domain/inbox/domain.md#inbox-item, .devbook/domain/inbox/domain.md#attachment]
tests: [unit:dotnet:Backlog.Modules.Inbox.UnitTests.InboxAttachmentTests]
```

> The rules the Inbox Item holds its state and its [attachments](domain.md#attachment) to.

### Invariant: Source link and capture instant never change

```meta
type: invariant
tests: unit:dotnet:Backlog.Modules.Inbox.UnitTests.InboxItemTests.The_capture_instant_and_the_source_url_have_no_setter
```

The original source link and `captured_at` are preserved unchanged for the life of the item.

Enforced at: structure — constructor (neither has a setter)

### Invariant: Status follows the lifecycle

```meta
type: invariant
rule: inbox.item.status-lifecycle
tests: [unit:dotnet:Backlog.Modules.Inbox.UnitTests.Rules.InboxItemRuleProofs.An_unprocessed_item_is_not_resurfaced, unit:dotnet:Backlog.Modules.Inbox.UnitTests.InboxItemTests.An_item_that_is_still_open_can_be_archived]
```

Status moves only along the [lifecycle](domain.md#inbox-item): an `unprocessed` item is routed (`triaged`), deferred or archived. A `deferred` item returns to `unprocessed`, or is routed or archived.

Enforced at: `InboxItemRules.StatusLifecycle` (`inbox.item.status-lifecycle`), in `Defer()`, `Resurface()`, `Archive()`, `Restore()`, `ReturnFromBacklog()` and `CanRoute()`, which every route takes, each refusing with an `Error` coded by the rule id

### Invariant: One routing target

```meta
type: invariant
rule: inbox.item.routed-once
tests: [unit:dotnet:Backlog.Modules.Inbox.UnitTests.Rules.InboxItemRuleProofs.A_routed_item_is_not_routed_again, unit:dotnet:Backlog.Modules.Inbox.UnitTests.InboxItemTests.Routing_happens_exactly_once]
```

A routing decision records exactly one `Routing Target`; a second routing is refused.

Enforced at: `InboxItemRules.RoutedOnce` (`inbox.item.routed-once`), in `CanRoute()`, which `RouteToBacklog()`, `RouteToBrain()`, `RouteToEvent()` and `LinkToTask()` all take

### Invariant: A routed item is never archived

```meta
type: invariant
rule: inbox.item.routed-item-never-archived
tests: [unit:dotnet:Backlog.Modules.Inbox.UnitTests.Rules.InboxItemRuleProofs.A_routed_item_is_not_archived, unit:dotnet:Backlog.Modules.Inbox.UnitTests.InboxItemTests.A_routed_item_cannot_be_archived]
```

A routed item is never archived: routing is the terminal outcome of triage.

Enforced at: `InboxItemRules.RoutedItemNeverArchived` (`inbox.item.routed-item-never-archived`), in `Archive()`

### Invariant: An archived item is never routed

```meta
type: invariant
rule: inbox.item.archived-item-never-routed
tests: [unit:dotnet:Backlog.Modules.Inbox.UnitTests.Rules.InboxItemRuleProofs.An_archived_item_is_not_routed, unit:dotnet:Backlog.Modules.Inbox.UnitTests.InboxItemTests.An_archived_item_cannot_be_routed]
```

An archived item is never routed.

Enforced at: `InboxItemRules.ArchivedItemNeverRouted` (`inbox.item.archived-item-never-routed`), in `CanRoute()`

### Invariant: A deleted item still owes the phone what it owed

```meta
type: invariant
rule: inbox.item.delete-keeps-owed-acknowledgement
tests: [unit:dotnet:Backlog.Modules.Inbox.UnitTests.Rules.InboxItemRuleProofs.Deleting_an_open_phone_capture_still_owes_the_phone_its_acknowledgement, unit:dotnet:Backlog.Modules.Inbox.UnitTests.DeleteItemTests.Deleting_an_open_item_from_the_phone_leaves_its_acknowledgement_in_the_outbox, unit:dotnet:Backlog.Modules.Inbox.UnitTests.DeleteItemTests.Deleting_a_decided_item_whose_acknowledgement_has_not_left_keeps_it]
```

Deleting a [replica-backed item](domain.md#replica-backed-item) leaves an acknowledgement pending when the item was still open, and keeps one an earlier decision had not yet sent.

Enforced at: `InboxItemRules.DeleteKeepsOwedAcknowledgement` (`inbox.item.delete-keeps-owed-acknowledgement`), in `Delete()`

### Invariant: Only an open replica capture takes the phone's later wording

```meta
type: invariant
rule: inbox.item.capture-edit-needs-an-open-replica
tests: [unit:dotnet:Backlog.Modules.Inbox.UnitTests.Rules.InboxItemRuleProofs.An_archived_capture_takes_no_later_wording_from_the_phone, unit:dotnet:Backlog.Modules.Inbox.UnitTests.CaptureEditTests.A_later_edit_of_an_open_capture_replaces_its_title_and_body_and_nothing_else, unit:dotnet:Backlog.Modules.Inbox.UnitTests.CaptureEditTests.An_edit_of_a_deferred_capture_is_taken_too, unit:dotnet:Backlog.Modules.Inbox.UnitTests.CaptureEditTests.An_edit_stamped_at_or_before_the_copy_held_changes_nothing, unit:dotnet:Backlog.Modules.Inbox.UnitTests.CaptureEditTests.A_later_copy_with_the_same_words_is_not_an_edit, unit:dotnet:Backlog.Modules.Inbox.UnitTests.CaptureEditTests.An_edit_of_a_decided_capture_changes_nothing, unit:dotnet:Backlog.Modules.Inbox.UnitTests.CaptureEditTests.An_edit_of_an_item_with_no_replica_behind_it_changes_nothing, unit:dotnet:Backlog.Modules.Inbox.UnitTests.CaptureEditTests.A_note_or_a_meeting_is_refused]
```

A later copy of a capture replaces the item's title and body, and nothing else, only while the item is open and [replica-backed](domain.md#replica-backed-item), its stamp is after `edited_at`, and its words differ. A note is refused, because it syncs both ways as a note.

Enforced at: `InboxItemRules.CaptureEditNeedsAnOpenReplica` (`inbox.item.capture-edit-needs-an-open-replica`), in `ApplyCaptureEdit()`, applied by `ReceiveCapture`

### Invariant: Reopening an item records when

```meta
type: invariant
rule: inbox.item.reopening-records-when
tests: [unit:dotnet:Backlog.Modules.Inbox.UnitTests.Rules.InboxItemRuleProofs.Restoring_an_archived_item_records_when, unit:dotnet:Backlog.Modules.Inbox.UnitTests.InboxItemTests.Restoring_stamps_when_the_item_was_reopened, unit:dotnet:Backlog.Modules.Inbox.UnitTests.InboxItemTests.Returning_from_the_backlog_stamps_when_the_item_was_reopened, unit:dotnet:Backlog.Modules.Inbox.UnitTests.UndoDecisionTests.Restoring_records_when_the_item_was_reopened, unit:dotnet:Backlog.Modules.Inbox.UnitTests.UndoDecisionTests.Returning_records_when_the_item_was_reopened]
```

Restoring an item or returning it from the backlog sets `restored_at` to that instant on the handler's clock, and an item never reopened has none.

Enforced at: `InboxItemRules.ReopeningRecordsWhen` (`inbox.item.reopening-records-when`), in `Restore()`, `ReturnFromBacklog()`

### Invariant: A reopened item outlasts its own tombstone

```meta
type: invariant
rule: inbox.item.reopened-item-outlasts-its-tombstone
tests: [unit:dotnet:Backlog.Modules.Inbox.UnitTests.Rules.InboxItemRuleProofs.A_tombstone_stamped_before_the_restore_leaves_the_item_open, unit:dotnet:Backlog.Modules.Inbox.UnitTests.InboxItemTests.A_reopened_item_was_restored_since_a_withdrawal_at_or_before_the_reopening_and_not_after, unit:dotnet:Backlog.Modules.Inbox.UnitTests.ReceiveCaptureTests.A_tombstone_stamped_before_the_item_was_restored_leaves_it_open, unit:dotnet:Backlog.Modules.Inbox.UnitTests.ReceiveCaptureTests.A_tombstone_stamped_before_the_item_was_returned_from_the_backlog_leaves_it_open, unit:dotnet:Backlog.Modules.Inbox.UnitTests.ReceiveCaptureTests.A_tombstone_stamped_after_the_restore_still_archives_the_item]
```

A tombstone stamped at or before an open item's `restored_at` leaves the item open, and one stamped after it archives the item as any tombstone does.
A dismissal stamped at or before the reopening by a skewed clock is therefore ignored, which is accepted over an undo that does not hold.

Enforced at: `InboxItemRules.ReopenedItemOutlastsItsTombstone` (`inbox.item.reopened-item-outlasts-its-tombstone`), in `IsRestoredSince()`, applied by `ReceiveCapture`

### Invariant: A deferred item resurfaces

```meta
type: invariant
rule: inbox.item.due-deferral-resurfaces
tests: [unit:dotnet:Backlog.Modules.Inbox.UnitTests.Rules.InboxItemRuleProofs.A_deferral_whose_date_is_reached_comes_back_unprocessed, unit:dotnet:Backlog.Modules.Inbox.UnitTests.DeferAndResurfaceTests.The_sweep_returns_every_deferred_item_whose_date_is_reached_and_touches_nothing_else]
```

A deferred item resurfaces as `unprocessed` when its `deferred_until` date is reached; an undated deferral is never due, and a date still ahead leaves it deferred.

Enforced at: `InboxItemRules.DueDeferralResurfaces` (`inbox.item.due-deferral-resurfaces`), in `ResurfaceIfDue()`, applied by the `ResurfaceDueItems` sweep the pane runs each time it opens

### Invariant: Deferring again changes the review date

```meta
type: invariant
rule: inbox.item.deferral-sets-review-date
tests: [unit:dotnet:Backlog.Modules.Inbox.UnitTests.Rules.InboxItemRuleProofs.Deferring_a_deferred_item_moves_its_review_date, unit:dotnet:Backlog.Modules.Inbox.UnitTests.DeferAndResurfaceTests.A_deferred_item_can_be_deferred_again_to_a_new_date]
```

Deferring an item that is already deferred changes its review date; a routed or archived item cannot be deferred.

Enforced at: `InboxItemRules.DeferralSetsReviewDate` (`inbox.item.deferral-sets-review-date`), in `Defer()`

### Invariant: Every item has a content kind

```meta
type: invariant
rule: inbox.item.unknown-kind-keeps-its-word
tests: [unit:dotnet:Backlog.Modules.Inbox.UnitTests.Rules.InboxItemRuleProofs.A_kind_this_build_does_not_know_keeps_its_word, unit:dotnet:Backlog.Modules.Inbox.UnitTests.InboxItemTests.An_unknown_kind_slug_survives_as_its_own_word]
```

Every item has a `Content Kind`; `text` is the kind of an item nobody has looked at, and a kind this build does not know keeps its own word.

Enforced at: constructor; `InboxItemRules.UnknownKindKeepsItsWord` (`inbox.item.unknown-kind-keeps-its-word`), in `SetKind()`

### Invariant: A source person is an @name tag

```meta
type: invariant
rule: inbox.item.source-person-carries-its-sigil
tests: [unit:dotnet:Backlog.Modules.Inbox.UnitTests.Rules.CaptureIntakeRuleProofs.A_person_sent_without_its_sigil_is_stored_with_one, unit:dotnet:Backlog.Modules.Inbox.UnitTests.ReceiveCaptureTests.A_capture_with_tags_and_a_person_files_both]
```

A `Source` person, when present, is a stored `@name` tag — the sigil is the whole of the difference from a general tag.

Enforced at: constructor; `ReceiveCapture.Handler.SourcePersonCarriesItsSigil` (`inbox.item.source-person-carries-its-sigil`), in `ReceiveCapture`, which adds the `@` however the capture sent it

### Invariant: A person is never a tag

```meta
type: invariant
rule: inbox.item.person-is-never-a-tag
tests: [unit:dotnet:Backlog.Modules.Inbox.UnitTests.Rules.InboxItemRuleProofs.A_person_among_the_tags_is_refused_and_the_tags_stay, unit:dotnet:Backlog.Modules.Inbox.UnitTests.InboxItemTests.A_person_is_refused_as_a_tag, unit:dotnet:Backlog.Modules.Inbox.UnitTests.Rules.InboxCommandRuleProofs.A_person_is_not_set_as_a_tag]
```

A person is never a tag: a `@name` among the tags is refused.

Enforced at: `InboxItemFieldRules.PersonIsNeverATag` (`inbox.item.person-is-never-a-tag`), in `SetTags()`, which leaves the tags as they were; the validation step of the handler pipeline asks it before the handler of `SetTags` runs

### Invariant: Tags are bare and distinct

```meta
type: invariant
rule: inbox.item.tags-are-bare-and-distinct
tests: [unit:dotnet:Backlog.Modules.Inbox.UnitTests.Rules.InboxItemRuleProofs.Tags_are_stored_bare_and_once, unit:dotnet:Backlog.Modules.Inbox.UnitTests.InboxItemTests.Tags_are_stored_bare_and_deduplicated_by_name]
```

Tags are stored bare (no `#`) and de-duplicated by canonical name.

Enforced at: `InboxItemRules.TagsAreBareAndDistinct` (`inbox.item.tags-are-bare-and-distinct`), in `SetTags()`

### Invariant: Repositories are distinct

```meta
type: invariant
rule: inbox.item.repositories-are-distinct
tests: [unit:dotnet:Backlog.Modules.Inbox.UnitTests.Rules.InboxItemRuleProofs.Two_spellings_of_one_repository_are_one_assignment, unit:dotnet:Backlog.Modules.Inbox.UnitTests.InboxItemTests.Repositories_are_distinct_without_regard_to_case]
```

Assigned repositories are distinct without regard to case.

Enforced at: `InboxItemRules.RepositoriesAreDistinct` (`inbox.item.repositories-are-distinct`), in `SetRepoIds()`

### Invariant: Filing is not triage

```meta
type: invariant
rule: inbox.item.filing-is-not-triage
tests: [unit:dotnet:Backlog.Modules.Inbox.UnitTests.Rules.InboxItemRuleProofs.An_archived_item_is_still_filed, unit:dotnet:Backlog.Modules.Inbox.UnitTests.InboxItemTests.Filing_is_allowed_in_every_state_including_archived]
```

Filing is not triage: `list_id` may change in any state, archived included.

Enforced at: `InboxItemRules.FilingIsNotTriage` (`inbox.item.filing-is-not-triage`), in `MoveToList()`

### Invariant: A synced item keeps the capture's id

```meta
type: invariant
tests: unit:dotnet:Backlog.Modules.Inbox.UnitTests.InboxItemTests.A_replica_capture_keeps_the_captures_id
```

An item that arrived through sync carries the capture's own id.

Enforced at: structure — constructor (`FromCapture`); its ordinary test is `InboxItemTests.A_replica_capture_keeps_the_captures_id`

### Invariant: Capture tags go through SetTags

```meta
type: invariant
rule: inbox.item.capture-tags-go-through-set-tags
tests: [unit:dotnet:Backlog.Modules.Inbox.UnitTests.Rules.CaptureIntakeRuleProofs.A_capture_s_tags_are_stored_bare_and_once, unit:dotnet:Backlog.Modules.Inbox.UnitTests.ReceiveCaptureTests.A_capture_with_tags_and_a_person_files_both]
```

A capture's tags reach the item only through `SetTags()`, so they are stored bare and de-duplicated like any other.

Enforced at: `ReceiveCapture.Handler.CaptureTagsGoThroughSetTags` (`inbox.item.capture-tags-go-through-set-tags`), in `ReceiveCapture`

### Invariant: A person among capture tags is refused

```meta
type: invariant
rule: inbox.item.person-among-capture-tags-is-refused
tests: [unit:dotnet:Backlog.Modules.Inbox.UnitTests.Rules.CaptureIntakeRuleProofs.A_person_among_a_capture_s_tags_is_dropped_and_the_rest_kept, unit:dotnet:Backlog.Modules.Inbox.UnitTests.ReceiveCaptureTests.A_person_among_the_tags_is_refused_as_a_tag_and_the_capture_still_lands]
```

A `@name` among a capture's tags is refused as a tag and does not become the person; intake still takes the rest of the capture rather than failing.

Enforced at: `ReceiveCapture.Handler.PersonAmongCaptureTagsIsRefused` (`inbox.item.person-among-capture-tags-is-refused`), in `ReceiveCapture` and `ReceiveNote`

### Invariant: The capture's person travels as its one @name tag

```meta
type: invariant
rule: inbox.item.person-travels-as-its-one-name-tag
tests: [unit:dotnet:Backlog.Sync.Api.UnitTests.Rules.InboxCaptureEdgeRuleProofs.A_tag_that_reads_as_a_person_is_refused_and_nothing_is_written, unit:dotnet:Backlog.Modules.Inbox.UnitTests.Sync.CaptureReplicationTests.A_captures_person_tag_arrives_as_its_person_and_its_body_as_its_body]
```

On the replica, the capture's person travels as the one `@name` tag on its document; the sync service refuses any other tag that reads as a person.

Enforced at: `InboxEndpoints.PersonTravelsAsItsOneNameTag` (`inbox.item.person-travels-as-its-one-name-tag`), in `InboxEndpoints.OutOfBounds`, which refuses with `inbox.capture_invalid`; `NoteReplication.ToCapture()` reads the one `@name` tag as the person

### Invariant: A resent capture is the same capture

```meta
type: invariant
rule: inbox.item.resent-capture-is-the-same-capture
tests: [unit:dotnet:Backlog.Modules.Sync.UnitTests.Rules.InboxCaptureRuleProofs.A_capture_sent_again_with_its_id_is_answered_as_stored_and_nothing_is_written, unit:dotnet:Backlog.Sync.Api.UnitTests.InboxCaptureEndpointTests.A_retry_with_the_same_id_answers_the_stored_capture_and_writes_nothing]
```

A capture sent again with the same client id is the same capture: the service answers the stored one and writes no second document, and never brings an acknowledged one back.

Enforced at: `CaptureInboxItem.Handler.ResentCaptureIsTheSameCapture` (`inbox.item.resent-capture-is-the-same-capture`), in `CaptureInboxItem.Handler`

### Invariant: An item holds each file once

```meta
type: invariant
rule: inbox.item.file-held-once
tests: [unit:dotnet:Backlog.Modules.Inbox.UnitTests.Rules.InboxItemRuleProofs.A_file_the_item_holds_is_not_recorded_again, unit:dotnet:Backlog.Modules.Inbox.UnitTests.InboxAttachmentTests.A_file_is_recorded_once_by_id]
```

An item's attachments are distinct by id. Recording files only adds the ones
the item does not have yet. A replayed page, or the same capture offered twice,
therefore records nothing twice.

Enforced at: `InboxItemRules.FileHeldOnce` (`inbox.item.file-held-once`), in `RecordAttachments()`

### Invariant: Recording a file again changes nothing about it

```meta
type: invariant
rule: inbox.item.recording-again-keeps-the-file
tests: [unit:dotnet:Backlog.Modules.Inbox.UnitTests.Rules.InboxItemRuleProofs.A_replayed_capture_does_not_reset_a_downloaded_file, unit:dotnet:Backlog.Modules.Inbox.UnitTests.InboxAttachmentTests.Recording_again_does_not_reset_a_downloaded_file]
```

Recording a file that is already on the item leaves it exactly as it was: its
metadata, and whether it is downloaded. A replay cannot reset a downloaded file
to waiting.

Enforced at: `InboxItemRules.RecordingAgainKeepsTheFile` (`inbox.item.recording-again-keeps-the-file`), in `RecordAttachments()`

### Invariant: What the capture said about a file never changes

```meta
type: invariant
tests: unit:dotnet:Backlog.Modules.Inbox.UnitTests.InboxAttachmentTests.A_file_is_recorded_once_by_id
```

An attachment's name, content type, size and sha256 stay as they were first
recorded. Every change to the local copy keeps them as they are. They record
what was sent, like the capture instant.

Enforced at: structure — `InboxAttachment` (no setters; `Downloaded()` and `Failed()` copy the capture's members unchanged), `RecordAttachments()`

### Invariant: A file is on this machine or it is not, never both

```meta
type: invariant
rule: inbox.item.file-is-here-or-not
tests: [unit:dotnet:Backlog.Modules.Inbox.UnitTests.Rules.InboxItemRuleProofs.A_download_after_a_failure_clears_the_failure, unit:dotnet:Backlog.Modules.Inbox.UnitTests.InboxAttachmentTests.A_file_is_downloaded_or_failed_never_both]
```

A downloaded file has a local path and a download time and no error. A file
that is not downloaded has neither of them and may have the reason its last
fetch failed. A local path and an error are never kept together.

Enforced at: `InboxItemRules.FileIsHereOrNot` (`inbox.item.file-is-here-or-not`), in `MarkAttachmentDownloaded()`, `MarkAttachmentFailed()`

### Invariant: A file no fetch could honour is refused

```meta
type: invariant
rule: inbox.item.unfetchable-file-is-refused
tests: [unit:dotnet:Backlog.Modules.Inbox.UnitTests.Rules.InboxAttachmentRuleProofs.A_file_whose_digest_no_fetch_could_check_is_refused, unit:dotnet:Backlog.Modules.Inbox.UnitTests.InboxAttachmentTests.A_file_no_fetch_could_honour_is_refused]
```

A file named with an empty id, a negative size, or a sha256 that is not 64 hex
characters is refused. Without these the desktop could not ask for the file or
check the bytes it got back.

Enforced at: `InboxAttachment.UnfetchableFileIsRefused` (`inbox.item.unfetchable-file-is-refused`), in `InboxAttachment.Named()`

### Invariant: A file with no name or type is still a file

```meta
type: invariant
rule: inbox.item.nameless-file-is-still-a-file
tests: [unit:dotnet:Backlog.Modules.Inbox.UnitTests.Rules.InboxAttachmentRuleProofs.A_file_with_no_name_or_type_takes_its_id_and_the_octet_stream_type, unit:dotnet:Backlog.Modules.Inbox.UnitTests.InboxAttachmentTests.A_file_with_no_name_or_type_is_still_a_file]
```

A file with a blank name takes its id as its name, and a file with a blank
content type takes `application/octet-stream`.

Enforced at: `InboxAttachment.NamelessFileIsStillAFile` (`inbox.item.nameless-file-is-still-a-file`), in `InboxAttachment.Named()`

### Invariant: Each file has one safe name in its item's folder

```meta
type: invariant
rule: inbox.item.file-name-is-unique-in-its-folder
tests: [unit:dotnet:Backlog.Modules.Inbox.UnitTests.Rules.InboxItemRuleProofs.Two_files_with_one_name_are_kept_under_two_names, unit:dotnet:Backlog.Modules.Inbox.UnitTests.InboxAttachmentTests.File_names_are_safe_and_the_second_file_under_a_name_gets_its_id]
```

Each file has one stable name in the item's
[attachment folder](domain.md#attachment-folder). Characters a file system
refuses are replaced. A later file that would share an earlier file's name gets
`-` and the first eight characters of its id before the extension. The first
file keeps the name, so a retry writes to the same place the first attempt did.

Enforced at: `InboxItemRules.FileNameIsUniqueInItsFolder` (`inbox.item.file-name-is-unique-in-its-folder`), in `AttachmentFileName()`

### Invariant: An archived duplicate names what it duplicates

```meta
type: invariant
rule: inbox.item.duplicate-names-what-it-duplicates
tests: [unit:dotnet:Backlog.Modules.Inbox.UnitTests.MergeOnRouteTests.A_merge_routes_the_kept_item_alone_and_archives_the_others_as_its_duplicates]
```

An item archived as a duplicate records the inbox item it duplicates in
`DuplicateOf`. An item that names nothing is a duplicate of nothing.

Enforced at: `InboxItemRules.DuplicateNamesWhatItDuplicates` (`inbox.item.duplicate-names-what-it-duplicates`), in `Archive()`

### Invariant: A suggestion is turned down once, by its key

```meta
type: invariant
rule: inbox.item.suggestion-turned-down-once
tests: [unit:dotnet:Backlog.Modules.Inbox.UnitTests.Rules.InboxItemRuleProofs.A_suggestion_turned_down_twice_is_recorded_once, unit:dotnet:Backlog.Modules.Inbox.UnitTests.SuggestionTests.Dismissing_twice_writes_once_and_a_blank_key_or_a_missing_item_is_refused]
```

A turned-down suggestion is recorded once, by its key in lower case: a second
refusal of the same key, in any case, changes nothing. A blank key is refused
(`inbox.suggestion.key_required`).

Enforced at: `InboxItemRules.SuggestionTurnedDownOnce` (`inbox.item.suggestion-turned-down-once`), in `DismissSuggestion()`

## Inbox List

```meta
type: invariants
related: [.devbook/domain/inbox/domain.md#inbox-list]
```

### Invariant: A list is named

```meta
type: invariant
rule: inbox.list.named
tests: [unit:dotnet:Backlog.Modules.Inbox.UnitTests.Rules.OrganizerRuleProofs.A_list_is_not_renamed_to_nothing, unit:dotnet:Backlog.Modules.Inbox.UnitTests.OrganizerTests.Renaming_trims_and_refuses_a_blank, unit:dotnet:Backlog.Modules.Inbox.UnitTests.Rules.InboxCommandRuleProofs.A_list_is_not_created_without_a_name, unit:dotnet:Backlog.Modules.Inbox.UnitTests.Rules.InboxCommandRuleProofs.A_list_is_not_renamed_to_nothing]
```

A list has a non-empty name, stored trimmed.

Enforced at: `InboxListRules.Named` (`inbox.list.named`), in the constructor and `Rename()`; the validation step of the handler pipeline asks it before the handler of `CreateList` and `RenameList` runs

### Invariant: Deleting a list unfiles its items

```meta
type: invariant
rule: inbox.list.deleting-unfiles-its-items
tests: [unit:dotnet:Backlog.Modules.Inbox.UnitTests.Rules.OrganizerRuleProofs.Deleting_a_list_unfiles_what_it_held, unit:dotnet:Backlog.Modules.Inbox.UnitTests.OrganizerTests.Deleting_a_list_returns_its_items_to_the_inbox]
```

Deleting a list returns every item it held to the unfiled inbox.

Enforced at: `DeleteListHandler.DeletingUnfilesItsItems` (`inbox.list.deleting-unfiles-its-items`), in the `DeleteList` command

### Invariant: Items are filed only in lists that exist

```meta
type: invariant
rule: inbox.list.items-filed-only-in-existing-lists
tests: [unit:dotnet:Backlog.Modules.Inbox.UnitTests.Rules.OrganizerRuleProofs.An_item_is_not_filed_in_a_list_that_does_not_exist, unit:dotnet:Backlog.Modules.Inbox.UnitTests.OrganizerTests.Filing_an_item_in_a_list_that_does_not_exist_is_refused]
```

An item is only filed in a list that exists.

Enforced at: `MoveToListHandler.ItemsFiledOnlyInExistingLists` (`inbox.list.items-filed-only-in-existing-lists`), in the `MoveToList` command

## Inbox Group

```meta
type: invariants
related: [.devbook/domain/inbox/domain.md#inbox-group]
```

### Invariant: A group is named

```meta
type: invariant
rule: inbox.group.named
tests: [unit:dotnet:Backlog.Modules.Inbox.UnitTests.Rules.OrganizerRuleProofs.A_group_is_not_renamed_to_nothing, unit:dotnet:Backlog.Modules.Inbox.UnitTests.OrganizerTests.A_group_is_named_uniquely_and_renamed_under_the_same_rule, unit:dotnet:Backlog.Modules.Inbox.UnitTests.Rules.InboxCommandRuleProofs.A_group_is_not_created_without_a_name, unit:dotnet:Backlog.Modules.Inbox.UnitTests.Rules.InboxCommandRuleProofs.A_group_is_not_renamed_to_nothing]
```

A group has a non-empty name, stored trimmed.

Enforced at: `InboxGroupRules.Named` (`inbox.group.named`), in the constructor and `Rename()`; the validation step of the handler pipeline asks it before the handler of `CreateGroup` and `RenameGroup` runs

### Invariant: Removing a group never removes a list

```meta
type: invariant
rule: inbox.group.ungrouping-keeps-its-lists
tests: [unit:dotnet:Backlog.Modules.Inbox.UnitTests.Rules.OrganizerRuleProofs.Ungrouping_moves_the_group_s_lists_to_the_top_level, unit:dotnet:Backlog.Modules.Inbox.UnitTests.OrganizerTests.Ungrouping_moves_the_lists_to_the_top_level_and_removes_the_group]
```

Removing a group never removes a list: its lists are moved to the top level first.

Enforced at: `UngroupListsHandler.UngroupingKeepsItsLists` (`inbox.group.ungrouping-keeps-its-lists`), in the `UngroupLists` command

## Classification

```meta
type: invariants
related: [.devbook/domain/inbox/domain.md#classification]
tests: [unit:dotnet:Backlog.Modules.Inbox.UnitTests.SuggestionTests]
```

> The rules Classification holds its suggestions to, whoever asks for them.

### Invariant: Suggesting changes nothing

```meta
type: invariant
tests: unit:dotnet:Backlog.Modules.Inbox.UnitTests.SuggestionTests.Suggesting_changes_nothing_about_the_item
```

Asking for suggestions leaves the item exactly as it was: no tag, repository,
status or stamp changes until the reader takes a suggestion through its own act.

Enforced at: structure — `InboxClassifier.Suggest()`; its ordinary test is `SuggestionTests.Suggesting_changes_nothing_about_the_item`

### Invariant: A turned-down suggestion is never offered again

```meta
type: invariant
rule: inbox.classification.dismissed-is-never-offered-again
tests: [unit:dotnet:Backlog.Modules.Inbox.UnitTests.Rules.ClassificationRuleProofs.A_tag_turned_down_is_not_offered_again, unit:dotnet:Backlog.Modules.Inbox.UnitTests.SuggestionTests.A_dismissed_suggestion_is_not_offered_again_whatever_proposes_it, unit:dotnet:Backlog.Modules.Inbox.UnitTests.SuggestionTests.A_dismissed_destination_is_not_replaced_by_another_guess]
```

A suggestion whose key the item records as turned down is not offered for that
item, whatever proposes it. A turned-down destination is not replaced by
another one.

Enforced at: `InboxClassifier.DismissedIsNeverOfferedAgain` (`inbox.classification.dismissed-is-never-offered-again`), in `InboxClassifier.Suggest()`

### Invariant: A decided item is offered nothing

```meta
type: invariant
rule: inbox.classification.decided-item-offered-nothing
tests: [unit:dotnet:Backlog.Modules.Inbox.UnitTests.Rules.ClassificationRuleProofs.An_archived_item_is_offered_nothing, unit:dotnet:Backlog.Modules.Inbox.UnitTests.SuggestionTests.A_routed_or_archived_item_is_offered_nothing]
```

A routed or archived item is offered no suggestion: its tags and repositories
are what that decision was made with.

Enforced at: `InboxClassifier.DecidedItemOfferedNothing` (`inbox.classification.decided-item-offered-nothing`), in `InboxClassifier.Suggest()`

### Invariant: What the item carries is not suggested

```meta
type: invariant
rule: inbox.classification.carried-is-not-suggested
tests: [unit:dotnet:Backlog.Modules.Inbox.UnitTests.Rules.ClassificationRuleProofs.A_tag_the_item_carries_is_not_suggested, unit:dotnet:Backlog.Modules.Inbox.UnitTests.SuggestionTests.A_tag_the_item_already_carries_is_not_offered, unit:dotnet:Backlog.Modules.Inbox.UnitTests.SuggestionTests.A_repository_already_assigned_is_not_offered_and_two_rules_for_one_repository_offer_it_once]
```

A tag the item carries, or a repository it is assigned, is not suggested, and
nothing is suggested twice.

Enforced at: `InboxClassifier.CarriedIsNotSuggested` (`inbox.classification.carried-is-not-suggested`), in `InboxClassifier.Suggest()`
