using Backlog.Modules.Notifications.Contracts;
using Backlog.Modules.Notifications.Domain;
using Backlog.Modules.Notifications.Services;
using Backlog.SharedKernel;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Notifications;

/// <summary>Where one stored notification stands, read through <see cref="INotificationReads"/>.</summary>
public sealed class GetNotificationStatusHandler(INotificationReads reads, NotificationsInstance instance)
    : IQueryHandler<GetNotificationStatus.Query, Result<NotificationStatus>>
{
    public async Task<Result<NotificationStatus>> Handle(GetNotificationStatus.Query query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        if (instance.IsViewer) return NotificationsInstance.ViewerOnly;

        return await reads.GetStatusAsync(query.NotificationId, cancellationToken).ConfigureAwait(false) is { } status
            ? status
            : NotificationsErrors.NotFound(query.NotificationId);
    }
}
