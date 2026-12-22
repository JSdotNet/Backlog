using Backlog.Modules.Notifications.Contracts;
using Backlog.Modules.Notifications.Sync;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Tests;

/// <summary>
/// A test's stand-in for the open notifications and one by id, as the exchange reads them through
/// <see cref="ListOpenNotifications"/>, <see cref="GetNotificationSnapshot"/> and
/// <see cref="ListSettledNotificationIds"/>: a test writes the three reads, and this hands each query to them.
/// </summary>
internal abstract class SnapshotReadsDouble :
    IQueryHandler<ListOpenNotifications.Query, IReadOnlyList<NotificationSnapshot>>,
    IQueryHandler<GetNotificationSnapshot.Query, NotificationSnapshot?>,
    IQueryHandler<ListSettledNotificationIds.Query, IReadOnlyList<Guid>>
{
    public abstract Task<IReadOnlyList<NotificationSnapshot>> ListOpenAsync(CancellationToken cancellationToken = default);

    public abstract Task<NotificationSnapshot?> GetAsync(Guid notificationId, CancellationToken cancellationToken = default);

    public abstract Task<IReadOnlyList<Guid>> ListSettledIdsSinceAsync(DateTimeOffset settledSince, CancellationToken cancellationToken = default);

    public Task<IReadOnlyList<NotificationSnapshot>> Handle(ListOpenNotifications.Query query, CancellationToken cancellationToken = default) =>
        ListOpenAsync(cancellationToken);

    public Task<NotificationSnapshot?> Handle(GetNotificationSnapshot.Query query, CancellationToken cancellationToken = default) =>
        GetAsync((query ?? throw new ArgumentNullException(nameof(query))).NotificationId, cancellationToken);

    public Task<IReadOnlyList<Guid>> Handle(ListSettledNotificationIds.Query query, CancellationToken cancellationToken = default) =>
        ListSettledIdsSinceAsync((query ?? throw new ArgumentNullException(nameof(query))).SettledSince, cancellationToken);
}

/// <summary>
/// A test's stand-in for the one reply gate, as the exchange sends a reply through
/// <see cref="AcceptNotificationReply"/> and an acknowledgement through <see cref="AcknowledgeNotificationReply"/>.
/// </summary>
internal abstract class RepliesDouble :
    ICommandHandler<AcceptNotificationReply.Command, Result<NotificationAnswer>>,
    ICommandHandler<AcknowledgeNotificationReply.Command, Result>
{
    public abstract Task<Result<NotificationAnswer>> AcceptReplyAsync(NotificationReply reply, CancellationToken cancellationToken = default);

    public abstract Task<Result> AcknowledgeAsync(NotificationReply acknowledgement, CancellationToken cancellationToken = default);

    public Task<Result<NotificationAnswer>> Handle(AcceptNotificationReply.Command command, CancellationToken cancellationToken = default) =>
        AcceptReplyAsync((command ?? throw new ArgumentNullException(nameof(command))).Reply, cancellationToken);

    public Task<Result> Handle(AcknowledgeNotificationReply.Command command, CancellationToken cancellationToken = default) =>
        AcknowledgeAsync((command ?? throw new ArgumentNullException(nameof(command))).Acknowledgement, cancellationToken);
}

/// <summary>The exchange's half over a test's two stand-ins, as a host composes it over the use cases.</summary>
internal static class ExchangeDoubles
{
    public static NotificationReplication Replication(
        SnapshotReadsDouble snapshots,
        RepliesDouble replies,
        ICommandHandler<CloseNotification.Command, Result>? owner = null,
        INotificationRepositorySource? repositories = null) =>
        new(new NotificationExchangeHandlers(snapshots, snapshots, snapshots, replies, replies, owner), repositories);
}
