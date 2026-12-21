using Backlog.Modules.Notifications.Contracts;
using Backlog.Modules.Notifications.Domain;
using Backlog.Modules.Notifications.Services;
using Backlog.SharedKernel;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Notifications;

/// <summary>One notification whole, read through <see cref="INotificationReads"/>.</summary>
public sealed class GetNotificationSnapshotHandler(INotificationReads reads)
    : IQueryHandler<GetNotificationSnapshot.Query, NotificationSnapshot?>
{
    public Task<NotificationSnapshot?> Handle(GetNotificationSnapshot.Query query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        return reads.GetSnapshotAsync(query.NotificationId, cancellationToken);
    }
}
