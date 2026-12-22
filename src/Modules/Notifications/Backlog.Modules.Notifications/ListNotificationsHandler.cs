using Backlog.Modules.Notifications.Contracts;
using Backlog.Modules.Notifications.Domain;
using Backlog.Modules.Notifications.Services;
using Backlog.SharedKernel;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Notifications;

/// <summary>The centre's list, read through <see cref="INotificationReads"/>.</summary>
public sealed class ListNotificationsHandler(INotificationReads reads, TimeProvider time)
    : IQueryHandler<ListNotifications.Query, IReadOnlyList<NotificationView>>
{
    public Task<IReadOnlyList<NotificationView>> Handle(ListNotifications.Query query, CancellationToken cancellationToken = default) =>
        reads.ListViewsAsync(time.GetUtcNow() - NotificationView.SettledWindow, cancellationToken);
}
