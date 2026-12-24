using System.Diagnostics;
using Backlog.Modules.Sync.Contracts.DataTransferObjects;
using Backlog.Modules.Sync.Domain;
using Backlog.Modules.Sync.Observability;
using Backlog.Modules.Sync.Ports;
using Backlog.Modules.Sync.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Sync;

/// <summary>The <c>ListNotificationReplies</c> use case: its query, and its handler, the module's own (local ADR 0085 §6).</summary>
public static class ListNotificationReplies
{
    /// <summary>An owner instance asks for the replies addressed to it.</summary>
    public sealed record Query(OwnerScope Scope, Guid OwnerInstanceId, int MaxItems);

    /// <summary>
    /// The replies addressed to one owner instance, oldest first, for the device that speaks for
    /// it: the one that last pushed its notifications. Any other device of the owner is answered
    /// with none. No cursor, because the owner instance deletes each reply
    /// once it has processed it — what is still listed is what it has not.
    /// </summary>
    public sealed class Handler(INotificationReplica replica)
        : IQueryHandler<Query, Result<PullNotificationRepliesResponse>>
    {
        public async Task<Result<PullNotificationRepliesResponse>> Handle(Query query, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(query);

            using var activity = SyncTelemetry.Source.StartActivity("sync.list_notification_replies", ActivityKind.Internal);
            activity?.SetTag(SyncTelemetry.OwnerIdTag, query.Scope.OwnerId.ToString());
            activity?.SetTag(SyncTelemetry.DeviceIdTag, query.Scope.DeviceId.ToString());

            var replies = await replica.ListReplies(query.Scope, query.OwnerInstanceId, query.MaxItems, cancellationToken);

            activity?.SetTag(SyncTelemetry.BatchSizeTag, replies.Count);

            return new PullNotificationRepliesResponse(replies);
        }
    }
}
