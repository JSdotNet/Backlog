using Backlog.Modules.Notifications.Contracts;
using Backlog.Modules.Notifications.Domain;
using Backlog.Modules.Notifications.Services;
using Backlog.SharedKernel;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Notifications;

/// <summary>The accepted answer to one stored notification, read through <see cref="INotificationReads"/>.</summary>
public sealed class GetNotificationAnswerHandler(INotificationReads reads, NotificationsInstance instance)
    : IQueryHandler<GetNotificationAnswer.Query, Result<NotificationAnswer?>>
{
    public async Task<Result<NotificationAnswer?>> Handle(GetNotificationAnswer.Query query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        if (instance.IsViewer) return Result.Failure<NotificationAnswer?>(NotificationsInstance.ViewerOnly);

        return await reads.GetStatusAsync(query.NotificationId, cancellationToken).ConfigureAwait(false) is { } status
            ? Result.Success(status.Answer)
            : Result.Failure<NotificationAnswer?>(NotificationsErrors.NotFound(query.NotificationId));
    }
}
