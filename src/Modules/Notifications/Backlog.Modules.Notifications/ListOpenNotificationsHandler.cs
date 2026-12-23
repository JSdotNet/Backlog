using Backlog.Modules.Notifications.Contracts;
using Backlog.Modules.Notifications.Domain;
using Backlog.Modules.Notifications.Services;
using Backlog.SharedKernel;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Notifications;

/// <summary>The open notifications, whole, read through <see cref="INotificationReads"/>, so the exchange
/// never sees the aggregate and never writes one.</summary>
public sealed class ListOpenNotificationsHandler(INotificationReads reads)
    : IQueryHandler<ListOpenNotifications.Query, IReadOnlyList<NotificationSnapshot>>
{
    public Task<IReadOnlyList<NotificationSnapshot>> Handle(ListOpenNotifications.Query query, CancellationToken cancellationToken = default) =>
        reads.ListOpenSnapshotsAsync(cancellationToken);
}
