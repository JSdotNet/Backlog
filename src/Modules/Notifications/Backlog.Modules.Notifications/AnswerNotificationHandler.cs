using Backlog.Modules.Notifications.Contracts;
using Backlog.Modules.Notifications.Domain;
using Backlog.Modules.Notifications.Services;
using Backlog.SharedKernel;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Notifications;

/// <summary>Answers a question from this device: the answer is a reply from this device, so one given in
/// the shell's centre, in a Windows notification or by an agent takes the path a phone's reply takes -
/// checked against the question, first valid one wins, handed to the source's handler.</summary>
public sealed class AnswerNotificationHandler(
    ICommandHandler<AcceptNotificationReply.Command, Result<NotificationAnswer>> accept,
    NotificationsInstance instance,
    TimeProvider time) : ICommandHandler<AnswerNotification.Command, Result<NotificationAnswer>>
{
    public Task<Result<NotificationAnswer>> Handle(AnswerNotification.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(command.ChoiceIds);

        if (instance.IsViewer) return Task.FromResult(Result.Failure<NotificationAnswer>(NotificationsInstance.ViewerOnly));

        var me = instance.Me;
        var reply = new NotificationReply(
            Guid.NewGuid(),
            command.NotificationId,
            OwnerInstanceId: me,
            FromDeviceId: me,
            [.. command.ChoiceIds],
            string.IsNullOrWhiteSpace(command.Text) ? null : command.Text,
            time.GetUtcNow(),
            string.IsNullOrWhiteSpace(command.Note) ? null : command.Note);

        return accept.Handle(new AcceptNotificationReply.Command(reply), cancellationToken);
    }
}
