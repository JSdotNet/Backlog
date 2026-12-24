using Backlog.Modules.Notifications.Contracts;
using Backlog.Modules.Notifications.Domain;

namespace Backlog.Modules.Notifications.Services;

/// <summary>A viewer's store: it holds no notification of its own, so every read answers none. The
/// handlers refuse a viewer's write before they reach it, and saving through it throws.</summary>
internal sealed class NoNotificationStore : INotificationRepository, INotificationReads
{
    public Task<Notification?> GetAsync(Guid id, CancellationToken cancellationToken = default) => Task.FromResult<Notification?>(null);

    public Task<IReadOnlyList<Notification>> ListOpenAsync(CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<Notification>>([]);

    public Task<IReadOnlyList<Notification>> ListOpenOrSettledSinceAsync(DateTimeOffset settledSince, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Notification>>([]);

    public Task<IReadOnlyList<Notification>> ListAwaitingDeliveryAsync(CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<Notification>>([]);

    public Task SaveAsync(Notification notification, CancellationToken cancellationToken = default) =>
        throw new InvalidOperationException("A viewer stores no notification.");

    public Task<NotificationStatus?> GetStatusAsync(Guid notificationId, CancellationToken cancellationToken = default) => Task.FromResult<NotificationStatus?>(null);

    public Task<NotificationSnapshot?> GetSnapshotAsync(Guid notificationId, CancellationToken cancellationToken = default) => Task.FromResult<NotificationSnapshot?>(null);

    public Task<IReadOnlyList<NotificationSnapshot>> ListOpenSnapshotsAsync(CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<NotificationSnapshot>>([]);

    public Task<IReadOnlyList<NotificationView>> ListViewsAsync(DateTimeOffset settledSince, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<NotificationView>>([]);

    public Task<IReadOnlyList<Guid>> ListSettledIdsSinceAsync(DateTimeOffset settledSince, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<Guid>>([]);
}
