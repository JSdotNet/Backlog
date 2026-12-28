# Invariants

```meta
type: invariants
```

What each aggregate on [`domain.md`](domain.md) enforces, one chapter per aggregate, with the unit tests that prove each rule built so far.

## Notification

```meta
type: invariants
related: [.devbook/domain/notifications/domain.md#notification]
```

> The rules the Notification holds its kind, its answer and its lifecycle to.

### Invariant: Only the owner instance changes a notification

```meta
type: invariant
rule: notifications.notification.only-the-owner-changes-it
tests: [unit:dotnet:Backlog.Modules.Notifications.UnitTests.Rules.NotificationRuleProofs.Another_desktop_cannot_close_the_notification, unit:dotnet:Backlog.Modules.Notifications.UnitTests.NotificationInvariantTests.Only_the_owner_instance_closes_a_notification, unit:dotnet:Backlog.Modules.Notifications.UnitTests.NotificationInvariantTests.Only_the_owner_instance_accepts_a_reply, unit:dotnet:Backlog.Modules.Notifications.UnitTests.NotificationInvariantTests.Only_the_owner_instance_acknowledges_an_alert]
```

Every state change and every accepted answer comes from the owner instance that published the notification (`notification.not_owner`). One writer per document is what lets the replica carry it without merge rules.

Enforced at: `NotificationRules.OnlyTheOwnerChangesIt` (`notifications.notification.only-the-owner-changes-it`), in every mutation — `Acknowledge()`, `Accept()`, `Close()` and `CloseForSubject()` — which refuse with `notification.not_owner`

### Invariant: A question has an answer spec and a subject

```meta
type: invariant
rule: notifications.notification.question-has-answer-spec-and-subject
tests: [unit:dotnet:Backlog.Modules.Notifications.UnitTests.Rules.NotificationRuleProofs.A_question_without_a_subject_is_refused, unit:dotnet:Backlog.Modules.Notifications.UnitTests.Rules.NotificationRuleProofs.An_alert_with_an_answer_spec_is_refused, unit:dotnet:Backlog.Modules.Notifications.UnitTests.NotificationInvariantTests.A_question_without_a_subject_is_refused, unit:dotnet:Backlog.Modules.Notifications.UnitTests.NotificationInvariantTests.A_question_without_an_answer_spec_is_refused, unit:dotnet:Backlog.Modules.Notifications.UnitTests.NotificationInvariantTests.An_alert_may_have_no_subject_and_carries_no_answer_spec, unit:dotnet:Backlog.Modules.Notifications.UnitTests.Rules.NotificationCommandRuleProofs.A_question_without_an_answer_spec_is_refused]
```

A notification of kind Question carries an answer spec and a subject (`notification.question_incomplete`). An alert carries no answer spec, and may have no subject.

Enforced at: `NotificationDraftRules.QuestionHasAnswerSpecAndSubject` (`notifications.notification.question-has-answer-spec-and-subject`), in `Publish()`; the validation step of the handler pipeline asks it before the handler of `PublishNotification` runs

### Invariant: Kind and severity come from their fixed sets

```meta
type: invariant
rule: notifications.notification.kind-and-severity-are-known
tests: [unit:dotnet:Backlog.Modules.Notifications.UnitTests.Rules.NotificationRuleProofs.A_severity_off_the_set_is_refused, unit:dotnet:Backlog.Modules.Notifications.UnitTests.Rules.NotificationRuleProofs.A_kind_off_the_set_is_refused, unit:dotnet:Backlog.Modules.Notifications.UnitTests.NotificationInvariantTests.An_unknown_kind_is_refused, unit:dotnet:Backlog.Modules.Notifications.UnitTests.NotificationInvariantTests.An_unknown_severity_is_refused, unit:dotnet:Backlog.Modules.Notifications.UnitTests.Rules.NotificationCommandRuleProofs.A_severity_nobody_knows_is_refused]
```

The kind is Alert or Question, and the severity is info, warning or critical (`notification.unknown_kind`, `notification.unknown_severity`).

Enforced at: `NotificationDraftRules.KindAndSeverityAreKnown` (`notifications.notification.kind-and-severity-are-known`), in `Publish()`; the validation step of the handler pipeline asks it before the handler of `PublishNotification` runs

### Invariant: No deadline and no default answer

```meta
type: invariant
tests: [unit:dotnet:Backlog.Modules.Notifications.UnitTests.NotificationInvariantTests.Neither_the_draft_nor_the_notification_carries_a_deadline_or_a_default_answer, unit:dotnet:Backlog.Modules.Notifications.UnitTests.NotificationInvariantTests.A_question_nobody_answered_is_still_open_however_much_time_passes]
```

A notification carries no deadline and no default answer, so time alone never settles a question.

Enforced at: structure — constructor

### Invariant: State moves only forward from Open

```meta
type: invariant
rule: notifications.notification.state-moves-once-from-open
tests: [unit:dotnet:Backlog.Modules.Notifications.UnitTests.Rules.NotificationRuleProofs.A_closed_notification_stays_closed, unit:dotnet:Backlog.Modules.Notifications.UnitTests.NotificationInvariantTests.An_alert_moves_once_from_open_to_acknowledged, unit:dotnet:Backlog.Modules.Notifications.UnitTests.NotificationInvariantTests.Only_an_alert_is_acknowledged, unit:dotnet:Backlog.Modules.Notifications.UnitTests.NotificationInvariantTests.Only_a_question_is_answered, unit:dotnet:Backlog.Modules.Notifications.UnitTests.NotificationInvariantTests.A_closed_notification_stays_closed]
```

A notification starts Open and moves once, to Acknowledged, Answered or Closed (`notification.already_settled`). Only an alert is acknowledged, and only a question is answered.

Enforced at: `NotificationRules.StateMovesOnceFromOpen` (`notifications.notification.state-moves-once-from-open`), in `Accept()`, `Close()` and `CloseForSubject()`; the move to Acknowledged by `NotificationRules.AcknowledgementSettlesOnlyAnOpenAlert`

### Invariant: A question has at most one answer

```meta
type: invariant
rule: notifications.notification.question-has-at-most-one-answer
tests: [unit:dotnet:Backlog.Modules.Notifications.UnitTests.Rules.NotificationRuleProofs.A_second_reply_to_an_answered_question_is_rejected_as_already_answered, unit:dotnet:Backlog.Modules.Notifications.UnitTests.NotificationInvariantTests.The_first_valid_reply_becomes_the_answer_and_every_later_one_is_rejected, unit:dotnet:Backlog.Modules.Notifications.UnitTests.NotificationsTests.Two_replies_racing_settle_on_exactly_one_answer]
```

The first valid reply the owner processes becomes the answer, and every later reply is rejected as already answered (`notification.already_answered`).

Enforced at: `NotificationRules.QuestionHasAtMostOneAnswer` (`notifications.notification.question-has-at-most-one-answer`), in `Accept()`

### Invariant: Title and summary stay within their bounds

```meta
type: invariant
rule: notifications.notification.content-stays-within-bounds
tests: [unit:dotnet:Backlog.Modules.Notifications.UnitTests.Rules.NotificationRuleProofs.A_title_past_80_characters_is_refused, unit:dotnet:Backlog.Modules.Notifications.UnitTests.NotificationInvariantTests.A_title_holds_at_most_80_characters, unit:dotnet:Backlog.Modules.Notifications.UnitTests.NotificationInvariantTests.A_summary_holds_at_most_180_characters, unit:dotnet:Backlog.Modules.Notifications.UnitTests.NotificationInvariantTests.A_body_holds_at_most_32_KB_of_Markdown, unit:dotnet:Backlog.Modules.Notifications.UnitTests.Rules.NotificationCommandRuleProofs.A_title_past_its_bound_is_refused]
```

The title holds at most 80 characters and the summary at most 180, both plain text (`notification.content_too_long`). The body holds at most 32 KB of Markdown.

Enforced at: `NotificationDraftRules.ContentStaysWithinBounds` (`notifications.notification.content-stays-within-bounds`), in `Publish()`; the validation step of the handler pipeline asks it before the handler of `PublishNotification` runs

### Invariant: An origin stays within its bounds

```meta
type: invariant
rule: notifications.notification.origin-stays-within-bounds
tests: [unit:dotnet:Backlog.Modules.Notifications.UnitTests.Rules.NotificationRuleProofs.An_origin_whose_place_runs_over_a_line_is_refused, unit:dotnet:Backlog.Modules.Notifications.UnitTests.NotificationOriginTests.A_part_past_its_bound_is_refused, unit:dotnet:Backlog.Modules.Notifications.UnitTests.NotificationOriginTests.An_origin_without_a_system_is_refused, unit:dotnet:Backlog.Modules.Notifications.UnitTests.NotificationOriginTests.A_part_that_runs_over_a_line_is_refused, unit:dotnet:Backlog.Modules.Notifications.UnitTests.NotificationOriginTests.A_link_that_is_not_http_or_https_is_refused, unit:dotnet:Backlog.Modules.Notifications.UnitTests.Rules.NotificationCommandRuleProofs.An_origin_over_two_lines_is_refused]
```

An [origin](domain.md#origin) names its system. Its system holds at most 40
characters, its place 120, who asked 80 and how 40. Each of those four is one line of plain text
(`notification.content_too_long`, `notification.origin_invalid`), which holds none of these:

- line feed;
- carriage return;
- next line (U+0085);
- line separator (U+2028);
- paragraph separator (U+2029).

Its link is an absolute `http` or `https` address.

Enforced at: `NotificationDraftRules.OriginStaysWithinBounds` (`notifications.notification.origin-stays-within-bounds`), in `Publish()`; the validation step of the handler pipeline asks it before the handler of `PublishNotification` runs

### Invariant: Only an alert carries actions, each a backlog window link

```meta
type: invariant
rule: notifications.notification.only-an-alert-carries-actions
tests: [unit:dotnet:Backlog.Modules.Notifications.UnitTests.Rules.NotificationRuleProofs.A_question_with_an_action_is_refused, unit:dotnet:Backlog.Modules.Notifications.UnitTests.NotificationActionTests.A_question_with_actions_is_refused, unit:dotnet:Backlog.Modules.Notifications.UnitTests.NotificationActionTests.More_than_three_actions_are_refused, unit:dotnet:Backlog.Modules.Notifications.UnitTests.NotificationActionTests.A_link_that_is_no_backlog_window_link_is_refused, unit:dotnet:Backlog.Modules.Notifications.UnitTests.NotificationActionTests.A_link_past_2048_characters_is_refused, unit:dotnet:Backlog.Modules.Notifications.UnitTests.NotificationActionTests.A_blank_or_multi_line_label_is_refused, unit:dotnet:Backlog.Modules.Notifications.UnitTests.NotificationActionTests.A_label_past_forty_characters_is_refused, unit:dotnet:Backlog.Modules.Notifications.UnitTests.Rules.NotificationCommandRuleProofs.An_action_that_opens_no_window_is_refused]
```

A question carries no [action](domain.md#alert-action), and an alert at most
three (`notification.action_invalid`). Each label is one line of plain text of at
most 40 characters (`notification.content_too_long`). Each link is a
`backlog://window/…` link that names a surface, of at most 2,048 characters.

Enforced at: `NotificationDraftRules.OnlyAnAlertCarriesActions` (`notifications.notification.only-an-alert-carries-actions`), in `Publish()` on the Notification; the validation step of the handler pipeline asks it before the handler of `PublishNotification` runs

### Invariant: A notification opens with at most six screenshots

```meta
type: invariant
rule: notifications.notification.at-most-six-screenshots
tests: [unit:dotnet:Backlog.Modules.Notifications.UnitTests.Rules.NotificationRuleProofs.A_seventh_screenshot_is_refused, unit:dotnet:Backlog.Modules.Notifications.UnitTests.NotificationImageTests.Six_screenshots_are_taken, unit:dotnet:Backlog.Modules.Notifications.UnitTests.NotificationImageTests.More_than_six_screenshots_are_refused, unit:dotnet:Backlog.Modules.Notifications.UnitTests.NotificationImageTests.A_screenshot_of_a_type_off_the_list_is_refused, unit:dotnet:Backlog.Modules.Notifications.UnitTests.NotificationImageTests.A_screenshot_over_five_megabytes_is_refused, unit:dotnet:Backlog.Modules.Notifications.UnitTests.NotificationImageTests.A_screenshot_without_a_name_or_an_absolute_path_is_refused, unit:dotnet:Backlog.Modules.Notifications.UnitTests.NotificationImageTests.The_same_file_named_twice_is_kept_once, unit:dotnet:Backlog.Modules.Notifications.UnitTests.Rules.NotificationCommandRuleProofs.A_seventh_screenshot_is_refused]
```

A notification names at most six screenshots (`notification.image_invalid`). Each one is a
`png`, `jpeg` or `webp` file of at most 5 MB, with a one-line name of at most 255
characters and the full path of the file on the owner's desktop. The same file named
twice counts as one screenshot. Publishing reads no file.

Enforced at: `NotificationDraftRules.AtMostSixScreenshots` (`notifications.notification.at-most-six-screenshots`), in `Publish()` on the Notification; the validation step of the handler pipeline asks it before the handler of `PublishNotification` runs

## Reply

```meta
type: invariants
related: [.devbook/domain/notifications/domain.md#reply]
```

> The rules a reply must meet before the owner accepts it as the answer.

### Invariant: A reply fits the answer spec

```meta
type: invariant
rule: notifications.reply.fits-the-answer-spec
tests: [unit:dotnet:Backlog.Modules.Notifications.UnitTests.Rules.ReplyRuleProofs.A_reply_that_picks_a_choice_the_question_does_not_offer_is_refused_and_the_question_stays_open, unit:dotnet:Backlog.Modules.Notifications.UnitTests.ReplyInvariantTests.A_single_choice_reply_picks_exactly_one_offered_choice, unit:dotnet:Backlog.Modules.Notifications.UnitTests.ReplyInvariantTests.A_multiple_choice_reply_picks_offered_choices_within_the_limits, unit:dotnet:Backlog.Modules.Notifications.UnitTests.ReplyInvariantTests.An_open_reply_is_plain_text_within_the_length_limit, unit:dotnet:Backlog.Modules.Notifications.UnitTests.ReplyInvariantTests.Choices_with_open_take_one_choice_or_the_open_answer_but_not_both, unit:dotnet:Backlog.Modules.Notifications.UnitTests.ReplyInvariantTests.A_choice_that_takes_no_text_is_refused_with_text, unit:dotnet:Backlog.Modules.Notifications.UnitTests.ReplyInvariantTests.A_choices_text_runs_to_2000_characters_when_the_question_has_no_open_answer, unit:dotnet:Backlog.Modules.Notifications.UnitTests.ReplyInvariantTests.A_choices_text_keeps_within_the_open_answers_limit, unit:dotnet:Backlog.Modules.Notifications.UnitTests.ReplyInvariantTests.A_note_goes_beside_a_choice_or_an_open_answer_within_its_limit, unit:dotnet:Backlog.Modules.Notifications.UnitTests.ReplyInvariantTests.A_question_without_a_note_takes_no_note]
```

A reply holds only what the answer spec allows (`reply.invalid`):

- choice ids the spec offers, within its count limits;
- text where the spec allows it, as the open answer or with a choice that takes text, within its length;
- a note where the spec takes one, within its length.

A choice's text keeps to the open answer's limit, or to 2,000 characters when the question has no open answer. A note never stands in for a choice's words: the words travel as the reply's text, the note beside them.

Enforced at: `ReplyRules.FitsTheAnswerSpec` (`notifications.reply.fits-the-answer-spec`), in `Accept()` on the Notification

### Invariant: A choice that takes text comes with text

```meta
type: invariant
rule: notifications.reply.choice-that-takes-text-comes-with-text
tests: [unit:dotnet:Backlog.Modules.Notifications.UnitTests.Rules.ReplyRuleProofs.A_choice_that_takes_text_sent_without_words_is_refused_and_the_question_stays_open, unit:dotnet:Backlog.Modules.Notifications.UnitTests.ReplyInvariantTests.A_choice_that_takes_text_comes_with_text, unit:dotnet:Backlog.Modules.Notifications.UnitTests.ReplyInvariantTests.The_owner_refuses_a_choice_that_takes_text_sent_without_it_and_stays_open, unit:dotnet:Backlog.Modules.Notifications.UnitTests.ReplyInvariantTests.A_choices_words_and_a_note_travel_apart]
```

A reply that picks a choice which takes text carries non-empty plain text with it (`reply.invalid`). Without it, Approve + follow-up would file an entry with nothing to do.

Enforced at: `ReplyRules.ChoiceThatTakesTextComesWithText` (`notifications.reply.choice-that-takes-text-comes-with-text`), in `Accept()` on the Notification

### Invariant: An acknowledgement settles only an open alert

```meta
type: invariant
related: [.devbook/domain/notifications/domain.md#acknowledgement, .devbook/domain/notifications/domain.invariants.md#invariant-state-moves-only-forward-from-open, .devbook/architecture/adr/0039-notifications-are-an-owned-document-kind-and-push-only-nudges.md]
rule: notifications.notification.acknowledgement-settles-only-an-open-alert
tests: [unit:dotnet:Backlog.Modules.Notifications.UnitTests.Rules.NotificationRuleProofs.A_question_is_not_acknowledged, unit:dotnet:Backlog.Modules.Notifications.UnitTests.Rules.NotificationRuleProofs.A_closed_alert_is_not_acknowledged, unit:dotnet:Backlog.Modules.Notifications.UnitTests.NotificationInvariantTests.An_alert_moves_once_from_open_to_acknowledged, unit:dotnet:Backlog.Modules.Notifications.UnitTests.NotificationInvariantTests.Only_an_alert_is_acknowledged, unit:dotnet:Backlog.Modules.Notifications.UnitTests.NotificationInvariantTests.A_viewers_acknowledgement_moves_an_open_alert_to_acknowledged_with_its_device, unit:dotnet:Backlog.Modules.Notifications.UnitTests.NotificationInvariantTests.Acknowledging_on_the_owner_records_the_owner_as_the_device, unit:dotnet:Backlog.Modules.Notifications.UnitTests.NotificationInvariantTests.An_acknowledgement_of_an_alert_already_acknowledged_changes_nothing, unit:dotnet:Backlog.Modules.Notifications.UnitTests.NotificationInvariantTests.An_acknowledgement_after_the_alert_closed_is_rejected_as_closed, unit:dotnet:Backlog.Modules.Notifications.UnitTests.NotificationInvariantTests.An_acknowledgement_carrying_a_choice_text_or_note_is_invalid, unit:dotnet:Backlog.Modules.Notifications.UnitTests.NotificationInvariantTests.A_reply_to_a_question_is_no_acknowledgement]
```

Only an open alert is acknowledged, once: on the owner's own screen, or by a paired viewer whose acknowledgement the owner takes from the replies. That acknowledgement is a reply without a choice, text or a note. The first moves the alert to Acknowledged and records the device it came from; a later one, from any device, is taken and changes nothing. A question is refused (`notification.wrong_kind`). An alert settled otherwise stays as it is: the owner's own acknowledgement is refused (`notification.already_settled`), and a viewer's that arrives after the alert closed is rejected as closed (`reply.closed`). A viewer's acknowledgement that carries a choice, text or a note is invalid (`reply.invalid`).

Enforced at: `NotificationRules.AcknowledgementSettlesOnlyAnOpenAlert` (`notifications.notification.acknowledgement-settles-only-an-open-alert`), in `Acknowledge()` on the Notification — the owner's own, and `Acknowledge(NotificationReply, …)`, to which `NotificationReplication` hands every reply to an alert through the owner's gate

### Invariant: A reply to a closed question is rejected

```meta
type: invariant
rule: notifications.reply.closed-question-takes-no-reply
tests: [unit:dotnet:Backlog.Modules.Notifications.UnitTests.Rules.ReplyRuleProofs.A_reply_after_the_question_closed_is_rejected_as_closed, unit:dotnet:Backlog.Modules.Notifications.UnitTests.ReplyInvariantTests.A_reply_after_the_question_closed_is_rejected_as_closed]
```

A reply that reaches the owner after the question closed is rejected as closed (`reply.closed`).

Enforced at: `ReplyRules.ClosedQuestionTakesNoReply` (`notifications.reply.closed-question-takes-no-reply`), in `Accept()` on the Notification

### Invariant: An owner-only question takes only the owner's reply

```meta
type: invariant
rule: notifications.reply.owner-only-question-takes-owners-reply
tests: [unit:dotnet:Backlog.Modules.Notifications.UnitTests.Rules.ReplyRuleProofs.An_owner_only_question_rejects_a_phones_reply, unit:dotnet:Backlog.Modules.Notifications.UnitTests.ReplyInvariantTests.An_owner_only_question_rejects_a_viewers_reply_and_takes_the_owners]
```

When the answer spec says `answerOn: owner`, a reply from any viewer instance is rejected (`reply.owner_only`). Without it, any paired viewer may answer.

Enforced at: `ReplyRules.OwnerOnlyQuestionTakesOwnersReply` (`notifications.reply.owner-only-question-takes-owners-reply`), in `Accept()` on the Notification

### Invariant: A reply comes from the same owner

```meta
type: invariant
rule: notifications.reply.comes-from-the-same-owner
tests: [unit:dotnet:Backlog.Modules.Notifications.UnitTests.Rules.NotificationReplicationRuleProofs.A_reply_stamped_with_another_owner_is_refused_as_a_foreign_owner, unit:dotnet:Backlog.Modules.Notifications.UnitTests.Sync.NotificationSyncReplicationTests.A_reply_stamped_with_another_owner_is_refused_as_a_foreign_owner, integration:dotnet:Backlog.Sync.Api.UnitTests.NotificationSyncEndpointTests.A_reply_from_a_device_under_another_owner_is_refused, unit:dotnet:Backlog.Modules.Sync.Adapters.UnitTests.NotificationSyncTests.A_reply_stamped_with_another_owner_is_rejected_and_never_reaches_the_gate]
```

A reply, an acknowledgement included, is accepted only from a device under the same owner as the notification (`reply.foreign_owner`). The sync service checks it first, and the owner instance checks it again.

Enforced at: the sync reply endpoint, and `NotificationReplication.ReplyComesFromTheSameOwner` (`notifications.reply.comes-from-the-same-owner`), in `NotificationReplication.CheckOwner()`, which the owner desktop's notification exchange asks before `Accept()` and which refuses with `reply.foreign_owner`

The sync service stores a reply only in its poster's own partition, against a notification found there. The owner's exchange rejects a reply whose stamped account differs from its own before `Accept()`, which then checks that the reply is addressed to this owner instance (`reply.wrong_instance`).

### Invariant: A reply comes from a device paired now

```meta
type: invariant
related: [.devbook/architecture/adr/0093-backlogs-mcp-server-hosting-telemetry-grants-and-scopes.md#16-a-device-proves-itself-with-a-non-exportable-key, .devbook/architecture/adr/0039-notifications-are-an-owned-document-kind-and-push-only-nudges.md]
rule: notifications.reply.comes-from-a-device-paired-now
tests: [unit:dotnet:Backlog.Modules.Sync.Adapters.UnitTests.Rules.NotificationReplyRuleProofs.A_reply_from_a_revoked_device_is_rejected_and_the_question_can_be_answered_again, unit:dotnet:Backlog.Modules.Sync.Adapters.UnitTests.NotificationSyncTests.A_reply_from_a_device_not_paired_now_is_rejected_and_the_question_can_be_answered_again, unit:dotnet:Backlog.Modules.Sync.Adapters.UnitTests.NotificationSyncTests.A_reply_from_a_revoked_device_is_audited_once_as_a_dropped_answer, unit:dotnet:Backlog.Modules.Sync.Adapters.UnitTests.NotificationSyncTests.A_reply_from_a_paired_device_is_accepted, unit:dotnet:Backlog.Modules.Sync.Adapters.UnitTests.NotificationSyncTests.Three_replies_from_one_device_read_its_standing_once_a_cycle, unit:dotnet:Backlog.Modules.Sync.Adapters.UnitTests.NotificationSyncTests.A_reply_whose_device_cannot_be_checked_is_left_for_the_next_cycle, unit:dotnet:Backlog.Modules.Sync.Adapters.UnitTests.NotificationSyncTests.The_owners_own_reply_is_accepted_without_reading_the_owners_devices]
```

A reply to an Open notification from a device that is not one of the owner's paired devices now, revoked or unknown, is rejected for every source (`reply.unpaired_device`). The audit log records it as a dropped answer, and the notification stays Open for a paired device to answer.

A reply from the owner instance itself is not checked. A device whose standing cannot be read stops the exchange before that reply is deleted, and the next cycle reads it again.

Enforced at: `NotificationSyncSession.ReplyComesFromADevicePairedNow` (`notifications.reply.comes-from-a-device-paired-now`), in the owner desktop's notification exchange (`FromPairedDeviceAsync`) before `Accept()`, which refuses with `reply.unpaired_device`
