using Backlog.Modules.Notifications.Abstractions;
using JSdotNet.Domain.Rules;

namespace Backlog.Modules.Notifications.DomainModels.Rules;

/// <summary>
/// The rules a reply meets before the owner accepts it as the answer, one per invariant of
/// <c>.devbook/domain/notifications/domain.invariants.md#reply</c> that
/// <see cref="Notification.Accept"/> holds (local ADR 0079). A reply is no aggregate of its own:
/// the Notification enforces these when it takes one. Like <see cref="NotificationRules"/>, each
/// refusal is coded with its rule's id; the replica the viewers read it back off carries the
/// <c>reply.*</c> code the chapter publishes, through <see cref="NotificationsPublishedCodes"/>.
/// </summary>
public static class ReplyRules
{
    /// <summary>
    /// A reply holds only what the answer spec allows: offered choice ids within its count
    /// limits, text where the spec allows it within its length, and a note where the spec takes
    /// one within its length.
    /// </summary>
    public static readonly Guard<(AnswerSpec Spec, IReadOnlyList<string>? ChoiceIds, string? Text, string? Note)> FitsTheAnswerSpec =
        Rule.Guard<(AnswerSpec Spec, IReadOnlyList<string>? ChoiceIds, string? Text, string? Note)>(
            NotificationRuleIds.FitsTheAnswerSpec,
            reply => ReplyValidation.Validate(reply.Spec, reply.ChoiceIds, reply.Text, reply.Note) is Ok,
            reply => ReplyValidation.Validate(reply.Spec, reply.ChoiceIds, reply.Text, reply.Note) switch
            {
                Failure { Error: var error } => error.Message,
                _ => "The reply does not fit the question.",
            });

    /// <summary>A reply that picks a choice which takes text carries non-empty plain text with it.</summary>
    public static readonly Guard<string?> ChoiceThatTakesTextComesWithText = Rule.Guard<string?>(
        NotificationRuleIds.ChoiceThatTakesTextComesWithText,
        words => !string.IsNullOrWhiteSpace(words),
        "A choice that takes text comes with your words.");

    /// <summary>A reply that reaches the owner after the question closed is rejected as closed.</summary>
    public static readonly Guard<NotificationState> ClosedQuestionTakesNoReply = Rule.Guard<NotificationState>(
        NotificationRuleIds.ClosedQuestionTakesNoReply,
        state => state is not (NotificationState.Closed or NotificationState.Acknowledged),
        "The question was closed, so it takes no answer.");

    /// <summary>A question whose answer spec says <c>answerOn: owner</c> takes a reply from the owner instance only.</summary>
    public static readonly Guard<(AnswerOn AnswerOn, Guid From, Guid Owner)> OwnerOnlyQuestionTakesOwnersReply =
        Rule.Guard<(AnswerOn AnswerOn, Guid From, Guid Owner)>(
            NotificationRuleIds.OwnerOnlyQuestionTakesOwnersReply,
            reply => reply.AnswerOn != AnswerOn.Owner || reply.From == reply.Owner,
            "This question is answered only on the desktop that asked it.");
}
