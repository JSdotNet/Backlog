using Backlog.Modules.Notifications.Abstractions;
using JSdotNet.Domain.Rules;

namespace Backlog.Modules.Notifications.DomainModels.Rules;

/// <summary>
/// The rules a reply meets before the owner accepts it as the answer, one per invariant of
/// <c>.devbook/domain/notifications/domain.invariants.md#reply</c> that
/// <see cref="Notification.Accept"/> holds (local ADR 0079). A reply is no aggregate of its own:
/// the Notification enforces these when it takes one. Like <see cref="NotificationRules"/>, each
/// refusal keeps the <c>reply.*</c> code the chapter publishes, since the viewers read it back
/// off the replica.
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
            "notifications.reply.fits-the-answer-spec",
            reply => ReplyValidation.Validate(reply.Spec, reply.ChoiceIds, reply.Text, reply.Note) is Ok,
            reply => ReplyValidation.Validate(reply.Spec, reply.ChoiceIds, reply.Text, reply.Note) switch
            {
                Error error => error.Message,
                Failure { Error: var error } => error.Message,
                _ => "The reply does not fit the question.",
            });

    /// <summary>A reply that picks a choice which takes text carries non-empty plain text with it.</summary>
    public static readonly Guard<string?> ChoiceThatTakesTextComesWithText = Rule.Guard<string?>(
        "notifications.reply.choice-that-takes-text-comes-with-text",
        words => !string.IsNullOrWhiteSpace(words),
        "A choice that takes text comes with your words.");

    /// <summary>A reply that reaches the owner after the question closed is rejected as closed.</summary>
    public static readonly Guard<NotificationState> ClosedQuestionTakesNoReply = Rule.Guard<NotificationState>(
        "notifications.reply.closed-question-takes-no-reply",
        state => state is not (NotificationState.Closed or NotificationState.Acknowledged),
        "The question was closed, so it takes no answer.");

    /// <summary>A question whose answer spec says <c>answerOn: owner</c> takes a reply from the owner instance only.</summary>
    public static readonly Guard<(AnswerOn AnswerOn, Guid From, Guid Owner)> OwnerOnlyQuestionTakesOwnersReply =
        Rule.Guard<(AnswerOn AnswerOn, Guid From, Guid Owner)>(
            "notifications.reply.owner-only-question-takes-owners-reply",
            reply => reply.AnswerOn != AnswerOn.Owner || reply.From == reply.Owner,
            "This question is answered only on the desktop that asked it.");
}
