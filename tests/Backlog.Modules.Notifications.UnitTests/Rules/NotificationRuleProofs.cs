using Backlog.Modules.Notifications.Contracts;
using Backlog.Modules.Notifications.Contracts.Rules;
using Backlog.Modules.Notifications.Domain;
using Backlog.Modules.Notifications.Domain.Rules;
using JSdotNet.Domain.Testing;

using static Backlog.Modules.Notifications.UnitTests.Drafts;

namespace Backlog.Modules.Notifications.UnitTests.Rules;

/// <summary>
/// One proving test per rule in <see cref="NotificationRules"/> (local ADR 0079 §4). Each
/// <c>[ProofFact]</c> runs twice: as written, and with its rule knocked out, where it has to fail
/// on an assertion for the rule to read PROVEN. The id is the invariant chapter's <c>rule:</c> in
/// <c>.devbook/domain/notifications/domain.invariants.md#notification</c>.
/// </summary>
public sealed class NotificationRuleProofs
{
    private static Error Refused(NotificationDraft draft) =>
        Assert.IsType<Failure>(Notification.Publish(Guid.NewGuid(), Owner, draft, Now).Value).Error;

    [ProofFact("notifications.notification.only-the-owner-changes-it")]
    public void Another_desktop_cannot_close_the_notification()
    {
        var notification = Published();

        var result = Assert.IsType<Failure>(notification.Close(OtherDesktop, "Not needed", Now).Value).Error;

        Refusal.Is(NotificationRuleIds.OnlyTheOwnerChangesIt, "notification.not_owner", result);
        Assert.Equal(NotificationState.Open, notification.State);
    }

    [ProofFact("notifications.notification.question-has-answer-spec-and-subject")]
    public void A_question_without_a_subject_is_refused()
    {
        var result = Refused(Question() with { Subject = null });

        Refusal.Is(NotificationRuleIds.QuestionHasAnswerSpecAndSubject, "notification.question_incomplete", result);
    }

    [ProofFact("notifications.notification.question-has-answer-spec-and-subject")]
    public void An_alert_with_an_answer_spec_is_refused()
    {
        var result = Refused(Alert() with { Answer = YesNo() });

        Refusal.Is(NotificationRuleIds.QuestionHasAnswerSpecAndSubject, "notification.alert_with_answer_spec", result);
    }

    [ProofFact("notifications.notification.kind-and-severity-are-known")]
    public void A_kind_off_the_set_is_refused()
    {
        var result = Refused(Alert() with { Kind = (NotificationKind)42 });

        Refusal.Is(NotificationRuleIds.KindAndSeverityAreKnown, "notification.unknown_kind", result);
    }

    [ProofFact("notifications.notification.acknowledgement-settles-only-an-open-alert")]
    public void A_question_is_not_acknowledged()
    {
        var notification = Published();

        var result = Assert.IsType<Failure>(notification.Acknowledge(Owner, Now).Value).Error;

        Refusal.Is(NotificationRuleIds.AcknowledgementSettlesOnlyAnOpenAlert, "notification.wrong_kind", result);
        Assert.Equal(NotificationState.Open, notification.State);
    }

    [ProofFact("notifications.notification.acknowledgement-settles-only-an-open-alert")]
    public void A_closed_alert_is_not_acknowledged()
    {
        var alert = Published(Alert());
        Assert.IsType<Ok>(alert.Close(Owner, "Run finished", Now).Value);

        var result = Assert.IsType<Failure>(alert.Acknowledge(Owner, Now.AddMinutes(1)).Value).Error;

        Refusal.Is(NotificationRuleIds.AcknowledgementSettlesOnlyAnOpenAlert, "notification.already_settled", result);
        Assert.Equal(NotificationState.Closed, alert.State);
        Assert.Equal(Now, alert.SettledAt);
    }

    [ProofFact("notifications.notification.kind-and-severity-are-known")]
    public void A_severity_off_the_set_is_refused()
    {
        var result = Refused(Alert() with { Severity = (NotificationSeverity)42 });

        Refusal.Is(NotificationRuleIds.KindAndSeverityAreKnown, "notification.unknown_severity", result);
    }

    [ProofFact("notifications.notification.state-moves-once-from-open")]
    public void A_closed_notification_stays_closed()
    {
        var notification = Published();
        Assert.IsType<Ok>(notification.Close(Owner, "Done", Now).Value);

        var again = Assert.IsType<Failure>(notification.Close(Owner, "Again", Now.AddMinutes(1)).Value).Error;

        Refusal.Is(NotificationRuleIds.StateMovesOnceFromOpen, "notification.already_settled", again);
        Assert.Equal("Done", notification.CloseReason);
        Assert.Equal(Now, notification.SettledAt);
    }

    [ProofFact("notifications.notification.question-has-at-most-one-answer")]
    public void A_second_reply_to_an_answered_question_is_rejected_as_already_answered()
    {
        var notification = Published();
        var first = Assert.IsType<Ok<NotificationAnswer>>(notification.Accept(Reply(notification, choices: ["yes"]), Owner, Now).Value).Value;

        var second = Assert.IsType<Failure>(notification.Accept(Reply(notification, choices: ["no"]), Owner, Now.AddMinutes(1)).Value).Error;

        Refusal.Is(NotificationRuleIds.QuestionHasAtMostOneAnswer, "notification.already_answered", second);
        Assert.Equal(first, notification.Answer);
    }

    [ProofFact("notifications.notification.content-stays-within-bounds")]
    public void A_title_past_80_characters_is_refused()
    {
        var result = Refused(Alert() with { Title = new string('t', NotificationDraftRules.MaxTitleLength + 1) });

        Refusal.Is(NotificationRuleIds.ContentStaysWithinBounds, "notification.content_too_long", result);
    }

    [ProofFact("notifications.notification.origin-stays-within-bounds")]
    public void An_origin_whose_place_runs_over_a_line_is_refused()
    {
        var result = Refused(Question() with { Origin = new NotificationOrigin("Backlog", "Pairing\nsecond line") });

        Refusal.Is(NotificationRuleIds.OriginStaysWithinBounds, "notification.origin_invalid", result);
    }

    [ProofFact("notifications.notification.only-an-alert-carries-actions")]
    public void A_question_with_an_action_is_refused()
    {
        var result = Refused(Question() with { Actions = [new NotificationAction("Open run", "backlog://window/sessions?session=run-1")] });

        Refusal.Is(NotificationRuleIds.OnlyAnAlertCarriesActions, "notification.action_invalid", result);
    }

    [ProofFact("notifications.notification.at-most-six-screenshots")]
    public void A_seventh_screenshot_is_refused()
    {
        var shots = Path.Combine(Path.GetTempPath(), "run-58", "shots");
        NotificationImage[] seven =
        [
            .. Enumerable.Range(1, 7).Select(n => new NotificationImage($"shot-{n}.png", "image/png", 120_000, Path.Combine(shots, $"shot-{n}.png")))
        ];

        var result = Refused(Question() with { Images = seven });

        Refusal.Is(NotificationRuleIds.AtMostSixScreenshots, "notification.image_invalid", result);
    }
}
