using System.Diagnostics;
using Backlog.Modules.Sync.Contracts.DataTransferObjects;
using Backlog.Modules.Sync.Domain;
using Backlog.Modules.Sync.Observability;
using Backlog.Modules.Sync.Ports;
using Backlog.Modules.Sync.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Sync;

/// <summary>The <c>NegotiateNotificationNudge</c> use case: its query, and its handler, the module's own (local ADR 0085 §6).</summary>
public static class NegotiateNotificationNudge
{
    /// <summary>A paired desktop asks where to hold its nudge socket (local ADR 0039 §4).</summary>
    public sealed record Query(OwnerScope Scope);

    /// <summary>
    /// Hands out a client access URL for the caller's own owner group — the scope comes from the
    /// token, so there is nothing in the request to choose another owner with — or none where the
    /// host runs without a channel, which tells the desktop to keep polling.
    /// </summary>
    public sealed class Handler(INotificationNudgeChannel channel)
        : IQueryHandler<Query, Result<NotificationNudgeNegotiateResponse>>
    {
        public async Task<Result<NotificationNudgeNegotiateResponse>> Handle(Query query, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(query);

            using var activity = SyncTelemetry.Source.StartActivity("sync.negotiate_notification_nudge", ActivityKind.Internal);
            activity?.SetTag(SyncTelemetry.OwnerIdTag, query.Scope.OwnerId.ToString());
            activity?.SetTag(SyncTelemetry.DeviceIdTag, query.Scope.DeviceId.ToString());

            var url = await channel.GetClientAccessUrlAsync(query.Scope, cancellationToken);

            return new NotificationNudgeNegotiateResponse(url);
        }
    }
}
