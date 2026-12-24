using Backlog.Modules.Notifications.Contracts;
using Backlog.Modules.Notifications.Domain;

using static Backlog.Modules.Notifications.UnitTests.Drafts;

namespace Backlog.Modules.Notifications.UnitTests;

/// <summary>
/// One test or more per rule of <c>.devbook/domain/notifications/domain.invariants.md#notification</c>,
/// named after the invariant it proves.
/// </summary>
public sealed class NotificationInvariantTests
{
    // --- Only the owner instance changes a notification ---------------------------------

    [Fact]
    public void The_publishing_device_owns_the_notification()
    {
        var notification = Published();

        Assert.Equal(Owner, notification.OwnerInstanceId);
        Assert.Equal(NotificationState.Open, notification.State);
    }

    [Fact]
    public void Only_the_owner_instance_closes_a_notification()
    {
        var notification = Published();

        var result = Assert.IsType<Failure>(notification.Close(OtherDesktop, "Not needed", Now).Value).Error;

        Refusal.Is(NotificationRuleIds.OnlyTheOwnerChangesIt, "notification.not_owner", result);
        Assert.Equal(NotificationState.Open, notification.State);
    }

    [Fact]
    public void Only_the_owner_instance_accepts_a_reply()
    {
        var notification = Published();

        var result = Assert.IsType<Failure>(notification.Accept(Reply(notification, choices: ["yes"]), OtherDesktop, Now).Value).Error;

        Refusal.Is(NotificationRuleIds.OnlyTheOwnerChangesIt, "notification.not_owner", result);
        Assert.Null(notification.Answer);
    }

    [Fact]
    public void Only_the_owner_instance_acknowledges_an_alert()
    {
        var alert = Published(Alert());

        Refusal.Is(NotificationRuleIds.OnlyTheOwnerChangesIt, "notification.not_owner", Assert.IsType<Failure>(alert.Acknowledge(Phone, Now).Value).Error);
        Refusal.Is(NotificationRuleIds.OnlyTheOwnerChangesIt, "notification.not_owner", Assert.IsType<Failure>(alert.CloseForSubject(new CloseNotificationsForSubject.Command(Session, "gone"), Phone, Now).Value).Error);
    }

    // --- A question has an answer spec and a subject -------------------------------------

    [Fact]
    public void A_question_without_a_subject_is_refused()
    {
        var draft = Question() with { Subject = null };

        var result = Assert.IsType<Failure>(Notification.Publish(Guid.NewGuid(), Owner, draft, Now).Value).Error;

        Refusal.Is(NotificationRuleIds.QuestionHasAnswerSpecAndSubject, "notification.question_incomplete", result);
    }

    [Fact]
    public void A_question_without_an_answer_spec_is_refused()
    {
        var draft = Question() with { Answer = null };

        Refusal.Is(NotificationRuleIds.QuestionHasAnswerSpecAndSubject, "notification.question_incomplete", Assert.IsType<Failure>(Notification.Publish(Guid.NewGuid(), Owner, draft, Now).Value).Error);
    }

    [Fact]
    public void An_alert_may_have_no_subject_and_carries_no_answer_spec()
    {
        Assert.IsType<Ok<Notification>>(Notification.Publish(Guid.NewGuid(), Owner, Alert(subject: null), Now).Value);

        var withSpec = Alert() with { Answer = YesNo() };
        Refusal.Is(NotificationRuleIds.QuestionHasAnswerSpecAndSubject, "notification.alert_with_answer_spec", Assert.IsType<Failure>(Notification.Publish(Guid.NewGuid(), Owner, withSpec, Now).Value).Error);
    }

    [Fact]
    public void A_subject_names_its_context_type_and_id()
    {
        var draft = Question(subject: new NotificationSubject("sessions", " ", "sess-91"));

        Assert.Equal("notification.subject_incomplete", Assert.IsType<Failure>(Notification.Publish(Guid.NewGuid(), Owner, draft, Now).Value).Error.Code);
    }

    [Fact]
    public void A_notification_names_its_source()
    {
        var draft = Question() with { Source = new NotificationSource("sessions", "") };

        Assert.Equal("notification.source_required", Assert.IsType<Failure>(Notification.Publish(Guid.NewGuid(), Owner, draft, Now).Value).Error.Code);
    }

    // --- Kind and severity come from their fixed sets ----------------------------------

    [Fact]
    public void An_unknown_kind_is_refused()
    {
        var draft = Question() with { Kind = (NotificationKind)7 };

        Refusal.Is(NotificationRuleIds.KindAndSeverityAreKnown, "notification.unknown_kind", Assert.IsType<Failure>(Notification.Publish(Guid.NewGuid(), Owner, draft, Now).Value).Error);
    }

    [Fact]
    public void An_unknown_severity_is_refused()
    {
        var draft = Question() with { Severity = (NotificationSeverity)7 };

        Refusal.Is(NotificationRuleIds.KindAndSeverityAreKnown, "notification.unknown_severity", Assert.IsType<Failure>(Notification.Publish(Guid.NewGuid(), Owner, draft, Now).Value).Error);
    }

    [Theory]
    [InlineData(NotificationKind.Question, NotificationSeverity.Critical)]
    [InlineData(NotificationKind.Alert, NotificationSeverity.Info)]
    [InlineData(NotificationKind.Alert, NotificationSeverity.Critical)]
    public void Severity_is_independent_of_kind(NotificationKind kind, NotificationSeverity severity)
    {
        var draft = (kind == NotificationKind.Question ? Question() : Alert()) with { Severity = severity };

        Assert.IsType<Ok<Notification>>(Notification.Publish(Guid.NewGuid(), Owner, draft, Now).Value);
    }

    // --- No deadline and no default answer ---------------------------------------------

    [Fact]
    public void Neither_the_draft_nor_the_notification_carries_a_deadline_or_a_default_answer()
    {
        static IEnumerable<string> Names(Type type) => type.GetProperties().Select(property => property.Name);

        foreach (var name in Names(typeof(NotificationDraft)).Concat(Names(typeof(Notification))).Concat(Names(typeof(AnswerSpec))))
        {
            Assert.DoesNotContain("Deadline", name, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("Expires", name, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("Default", name, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("Timeout", name, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void A_question_nobody_answered_is_still_open_however_much_time_passes()
    {
        var notification = Published();

        // Nothing in the aggregate reads a clock: a day later, it is exactly as it was.
        var aDayLater = Now.AddDays(1);

        Assert.Equal(NotificationState.Open, notification.State);
        Assert.Null(notification.Answer);
        Assert.IsType<Ok<NotificationAnswer>>(notification.Accept(Reply(notification, choices: ["no"]), Owner, aDayLater).Value);
    }

    // --- State moves only forward from Open --------------------------------------------

    [Fact]
    public void An_alert_moves_once_from_open_to_acknowledged()
    {
        var alert = Published(Alert());

        Assert.IsType<Ok>(alert.Acknowledge(Owner, Now).Value);
        Assert.Equal(NotificationState.Acknowledged, alert.State);
        Assert.Equal(Now, alert.SettledAt);

        Refusal.Is(NotificationRuleIds.AcknowledgementSettlesOnlyAnOpenAlert, "notification.already_settled", Assert.IsType<Failure>(alert.Acknowledge(Owner, Now).Value).Error);
        Refusal.Is(NotificationRuleIds.StateMovesOnceFromOpen, "notification.already_settled", Assert.IsType<Failure>(alert.Close(Owner, null, Now).Value).Error);
        Assert.Equal(NotificationState.Acknowledged, alert.State);
    }

    [Fact]
    public void Only_an_alert_is_acknowledged()
    {
        var question = Published();

        Refusal.Is(NotificationRuleIds.AcknowledgementSettlesOnlyAnOpenAlert, "notification.wrong_kind", Assert.IsType<Failure>(question.Acknowledge(Owner, Now).Value).Error);
    }

    /// <summary>An alert takes no answer: a reply to it is an acknowledgement, which the owner
    /// takes through <see cref="Notification.Acknowledge(NotificationReply, Guid, DateTimeOffset)"/>
    /// rather than <see cref="Notification.Accept"/> (local ADR 0039 §2).</summary>
    [Fact]
    public void Only_a_question_is_answered()
    {
        var alert = Published(Alert());

        var result = Assert.IsType<Failure>(alert.Accept(Reply(alert, choices: ["yes"]), Owner, Now).Value).Error;

        Refusal.Is(NotificationRuleIds.StateMovesOnceFromOpen, "notification.wrong_kind", result);
        Assert.Equal(NotificationState.Open, alert.State);
    }

    // --- An acknowledgement settles only an open alert (a viewer's included) -----------

    [Fact]
    public void A_viewers_acknowledgement_moves_an_open_alert_to_acknowledged_with_its_device()
    {
        var alert = Published(Alert());

        Assert.IsType<Ok>(alert.Acknowledge(Reply(alert, from: Phone), Owner, Now).Value);

        Assert.Equal(NotificationState.Acknowledged, alert.State);
        Assert.Equal(Now, alert.SettledAt);
        Assert.Equal(Phone, alert.AcknowledgedFromDeviceId);
    }

    [Fact]
    public void Acknowledging_on_the_owner_records_the_owner_as_the_device()
    {
        var alert = Published(Alert());

        Assert.IsType<Ok>(alert.Acknowledge(Owner, Now).Value);

        Assert.Equal(Owner, alert.AcknowledgedFromDeviceId);
    }

    [Fact]
    public void An_acknowledgement_of_an_alert_already_acknowledged_changes_nothing()
    {
        var alert = Published(Alert());
        Assert.IsType<Ok>(alert.Acknowledge(Reply(alert, from: Phone), Owner, Now).Value);

        Assert.IsType<Ok>(alert.Acknowledge(Reply(alert, from: OtherDesktop), Owner, Now.AddMinutes(1)).Value);

        Assert.Equal(NotificationState.Acknowledged, alert.State);
        Assert.Equal(Now, alert.SettledAt);
        Assert.Equal(Phone, alert.AcknowledgedFromDeviceId);
    }

    [Fact]
    public void An_acknowledgement_after_the_alert_closed_is_rejected_as_closed()
    {
        var alert = Published(Alert());
        Assert.IsType<Ok>(alert.Close(Owner, "Run finished", Now).Value);

        var result = Assert.IsType<Failure>(alert.Acknowledge(Reply(alert, from: Phone), Owner, Now.AddMinutes(1)).Value).Error;

        Refusal.Is(NotificationRuleIds.AcknowledgementSettlesOnlyAnOpenAlert, "reply.closed", result);
        Assert.Contains("alert", result.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(NotificationState.Closed, alert.State);
        Assert.Null(alert.AcknowledgedFromDeviceId);
    }

    [Theory]
    [InlineData("yes", null, null)]
    [InlineData(null, "Seen it", null)]
    [InlineData(null, null, "noted")]
    public void An_acknowledgement_carrying_a_choice_text_or_note_is_invalid(string? choice, string? text, string? note)
    {
        var alert = Published(Alert());

        var result = Assert.IsType<Failure>(alert.Acknowledge(Reply(alert, from: Phone, choices: choice is null ? [] : [choice], text: text, note: note), Owner, Now).Value).Error;

        Assert.Equal("reply.invalid", result.Code);
        Assert.Equal(NotificationState.Open, alert.State);
    }

    [Fact]
    public void A_reply_to_a_question_is_no_acknowledgement()
    {
        var question = Published();

        var result = Assert.IsType<Failure>(question.Acknowledge(Reply(question, from: Phone), Owner, Now).Value).Error;

        Refusal.Is(NotificationRuleIds.AcknowledgementSettlesOnlyAnOpenAlert, "notification.wrong_kind", result);
        Assert.Equal(NotificationState.Open, question.State);
    }

    [Fact]
    public void Only_the_owner_instance_takes_a_viewers_acknowledgement()
    {
        var alert = Published(Alert());

        var result = Assert.IsType<Failure>(alert.Acknowledge(Reply(alert, from: Phone), OtherDesktop, Now).Value).Error;

        Refusal.Is(NotificationRuleIds.OnlyTheOwnerChangesIt, "notification.not_owner", result);
        Assert.Equal(NotificationState.Open, alert.State);
    }

    [Fact]
    public void A_closed_notification_stays_closed()
    {
        var notification = Published();

        Assert.IsType<Ok>(notification.Close(Owner, "Run finished", Now).Value);
        Assert.Equal(NotificationState.Closed, notification.State);
        Assert.Equal("Run finished", notification.CloseReason);

        Refusal.Is(NotificationRuleIds.StateMovesOnceFromOpen, "notification.already_settled", Assert.IsType<Failure>(notification.Close(Owner, "again", Now).Value).Error);
        Refusal.Is(NotificationRuleIds.StateMovesOnceFromOpen, "notification.already_settled", Assert.IsType<Failure>(notification.CloseForSubject(new CloseNotificationsForSubject.Command(Session, "again"), Owner, Now).Value).Error);
    }

    [Fact]
    public void An_answered_question_is_not_closed_afterwards()
    {
        var notification = Published();
        notification.Accept(Reply(notification, choices: ["yes"]), Owner, Now);

        Refusal.Is(NotificationRuleIds.StateMovesOnceFromOpen, "notification.already_settled", Assert.IsType<Failure>(notification.Close(Owner, null, Now).Value).Error);
        Assert.Equal(NotificationState.Answered, notification.State);
    }

    [Fact]
    public void Closing_for_a_subject_closes_only_a_notification_about_that_subject()
    {
        var notification = Published();

        Assert.Equal("notification.other_subject", Assert.IsType<Failure>(notification.CloseForSubject(new CloseNotificationsForSubject.Command(new("tasks", "task", "T-1"), "Task done"), Owner, Now).Value).Error.Code);
        Assert.IsType<Ok>(notification.CloseForSubject(new CloseNotificationsForSubject.Command(Session, "Session archived"), Owner, Now).Value);
        Assert.Equal("Session archived", notification.CloseReason);
    }

    // --- A question has at most one answer ---------------------------------------------

    [Fact]
    public void The_first_valid_reply_becomes_the_answer_and_every_later_one_is_rejected()
    {
        var notification = Published();

        var first = notification.Accept(Reply(notification, from: Phone, choices: ["yes"]), Owner, Now);
        var second = Assert.IsType<Failure>(notification.Accept(Reply(notification, from: OtherDesktop, choices: ["no"]), Owner, Now).Value).Error;

        Assert.IsType<Ok<NotificationAnswer>>(first.Value);
        Refusal.Is(NotificationRuleIds.QuestionHasAtMostOneAnswer, "notification.already_answered", second);
        Assert.Equal(NotificationState.Answered, notification.State);
        Assert.Equal(["yes"], notification.Answer!.ChoiceIds);
        Assert.Equal(Phone, notification.Answer.FromDeviceId);
    }

    [Fact]
    public void An_invalid_reply_leaves_the_question_open_for_another_reply()
    {
        var notification = Published();

        Refusal.Is(NotificationRuleIds.FitsTheAnswerSpec, "reply.invalid", Assert.IsType<Failure>(notification.Accept(Reply(notification, choices: ["maybe"]), Owner, Now).Value).Error);
        Assert.Equal(NotificationState.Open, notification.State);
        Assert.IsType<Ok<NotificationAnswer>>(notification.Accept(Reply(notification, choices: ["no"]), Owner, Now).Value);
    }

    // --- Title and summary stay within their bounds -------------------------------------

    [Fact]
    public void A_title_holds_at_most_80_characters()
    {
        Assert.IsType<Ok<Notification>>(Notification.Publish(Guid.NewGuid(), Owner, Question() with { Title = new string('t', 80) }, Now).Value);

        var result = Assert.IsType<Failure>(Notification.Publish(Guid.NewGuid(), Owner, Question() with { Title = new string('t', 81) }, Now).Value).Error;
        Refusal.Is(NotificationRuleIds.ContentStaysWithinBounds, "notification.content_too_long", result);
    }

    [Fact]
    public void A_summary_holds_at_most_180_characters()
    {
        Assert.IsType<Ok<Notification>>(Notification.Publish(Guid.NewGuid(), Owner, Question() with { Summary = new string('s', 180) }, Now).Value);

        var result = Assert.IsType<Failure>(Notification.Publish(Guid.NewGuid(), Owner, Question() with { Summary = new string('s', 181) }, Now).Value).Error;
        Refusal.Is(NotificationRuleIds.ContentStaysWithinBounds, "notification.content_too_long", result);
    }

    [Fact]
    public void A_body_holds_at_most_32_KB_of_Markdown()
    {
        Assert.IsType<Ok<Notification>>(Notification.Publish(Guid.NewGuid(), Owner, Question() with { BodyMarkdown = new string('b', 32 * 1024) }, Now).Value);

        var tooLong = Assert.IsType<Failure>(Notification.Publish(Guid.NewGuid(), Owner, Question() with { BodyMarkdown = new string('b', (32 * 1024) + 1) }, Now).Value).Error;
        Refusal.Is(NotificationRuleIds.ContentStaysWithinBounds, "notification.content_too_long", tooLong);

        // Measured in bytes: 11,000 three-byte characters are 33,000 bytes.
        var wide = Assert.IsType<Failure>(Notification.Publish(Guid.NewGuid(), Owner, Question() with { BodyMarkdown = new string('€', 11_000) }, Now).Value).Error;
        Refusal.Is(NotificationRuleIds.ContentStaysWithinBounds, "notification.content_too_long", wide);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Two\nlines")]
    public void A_title_is_one_line_of_text(string title)
    {
        var result = Assert.IsType<Failure>(Notification.Publish(Guid.NewGuid(), Owner, Question() with { Title = title }, Now).Value).Error;

        Assert.Equal("notification.title_required", result.Code);
    }

    [Theory]
    [InlineData("Two\rlines")]
    [InlineData("Two\u0085lines")]
    [InlineData("Two\u2028lines")]
    [InlineData("Two\u2029lines")]
    public void A_title_broken_by_any_line_break_is_refused(string title)
    {
        var result = Assert.IsType<Failure>(Notification.Publish(Guid.NewGuid(), Owner, Question() with { Title = title }, Now).Value).Error;

        Assert.Equal("notification.title_required", result.Code);
    }
}
