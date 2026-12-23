using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Notifications.Contracts;

/// <summary>
/// Answers a question from this device, as the owner's screens do: picks <see cref="Command.ChoiceIds"/>,
/// or writes <see cref="Command.Text"/>, or both where the question takes both, with an optional
/// <see cref="Command.Note"/>. The answer takes the path every reply takes
/// (<see cref="AcceptNotificationReply"/>), with its error codes, so a person can answer again.
/// </summary>
/// <remarks>Term: .devbook/domain/notifications/context.md#owner-screens</remarks>
public static class AnswerNotification
{
    [OutsideUnitOfWork(NotificationWrites.CommitUnderTheGate)]
    public sealed record Command(Guid NotificationId, IReadOnlyList<string> ChoiceIds, string? Text, string? Note = null);
}
