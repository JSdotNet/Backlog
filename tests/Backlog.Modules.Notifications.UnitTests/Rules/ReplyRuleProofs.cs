using Backlog.Modules.Notifications.Abstractions;
using Backlog.Modules.Notifications.DomainModels;
using Backlog.Modules.Notifications.DomainModels.Rules;

using JSdotNet.Domain.Testing;

using static Backlog.Modules.Notifications.UnitTests.Drafts;

namespace Backlog.Modules.Notifications.UnitTests.Rules;

/// <summary>
/// One proving test per rule in <see cref="ReplyRules"/> (local ADR 0079 §4), each through
/// <see cref="Notification.Accept"/>: with the rule knocked out the reply is taken or refused with another code, so the test
/// fails on its assertion. The id is the invariant chapter's <c>rule:</c> in
/// <c>.devbook/domain/notifications/domain.invariants.md#reply</c>.
/// </summary>
public sealed class ReplyRuleProofs
{
    private static AnswerSpec ApproveOrRevise() => new(
    [
        new AnswerChoice("approve", "Approve", AnswerChoiceStyle.Primary),
        new AnswerChoice("revise", "Revise", TakesText: true, Placeholder: "What should change?")
    ]);

    [ProofFact("notifications.reply.fits-the-answer-spec")]
    public void A_reply_that_picks_a_choice_the_question_does_not_offer_is_refused_and_the_question_stays_open()
    {
        var notification = Published();

        var result = Assert.IsType<Failure>(notification.Accept(Reply(notification, choices: ["maybe"]), Owner, Now).Value).Error;

        Refusal.Is(NotificationRuleIds.FitsTheAnswerSpec, "reply.invalid", result);
        Assert.Equal(NotificationState.Open, notification.State);
    }

    [ProofFact("notifications.reply.choice-that-takes-text-comes-with-text")]
    public void A_choice_that_takes_text_sent_without_words_is_refused_and_the_question_stays_open()
    {
        var notification = Published(Question(ApproveOrRevise()));

        var result = Assert.IsType<Failure>(notification.Accept(Reply(notification, choices: ["revise"]), Owner, Now).Value).Error;

        Refusal.Is(NotificationRuleIds.ChoiceThatTakesTextComesWithText, "reply.invalid", result);
        Assert.Equal(NotificationState.Open, notification.State);
    }

    [ProofFact("notifications.reply.closed-question-takes-no-reply")]
    public void A_reply_after_the_question_closed_is_rejected_as_closed()
    {
        var notification = Published();
        Assert.IsType<Ok>(notification.Close(Owner, "Withdrawn", Now).Value);

        var result = Assert.IsType<Failure>(notification.Accept(Reply(notification, choices: ["yes"]), Owner, Now.AddMinutes(1)).Value).Error;

        Refusal.Is(NotificationRuleIds.ClosedQuestionTakesNoReply, "reply.closed", result);
        Assert.Null(notification.Answer);
    }

    [ProofFact("notifications.reply.owner-only-question-takes-owners-reply")]
    public void An_owner_only_question_rejects_a_phones_reply()
    {
        var notification = Published(Question(YesNo(AnswerOn.Owner)));

        var result = Assert.IsType<Failure>(notification.Accept(Reply(notification, from: Phone, choices: ["yes"]), Owner, Now).Value).Error;

        Refusal.Is(NotificationRuleIds.OwnerOnlyQuestionTakesOwnersReply, "reply.owner_only", result);
        Assert.Equal(NotificationState.Open, notification.State);
    }
}
