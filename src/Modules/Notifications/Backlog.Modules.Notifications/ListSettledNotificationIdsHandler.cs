using Backlog.Modules.Notifications.Contracts;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Notifications;

/// <summary>The ids of the notifications settled since a time, read through <see cref="INotificationReads"/>
/// as an id-only query, so the exchange never parses a document it only names.</summary>
public sealed class ListSettledNotificationIdsHandler(INotificationReads reads)
    : IQueryHandler<ListSettledNotificationIds.Query, IReadOnlyList<Guid>>
{
    public Task<IReadOnlyList<Guid>> Handle(ListSettledNotificationIds.Query query, CancellationToken cancellationToken = default) =>
        reads.ListSettledIdsSinceAsync((query ?? throw new ArgumentNullException(nameof(query))).SettledSince, cancellationToken);
}
