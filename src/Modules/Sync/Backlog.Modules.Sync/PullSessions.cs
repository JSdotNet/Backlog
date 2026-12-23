using System.Diagnostics;
using Backlog.Modules.Sync.Contracts.DataTransferObjects;
using Backlog.Modules.Sync.Domain;
using Backlog.Modules.Sync.Observability;
using Backlog.Modules.Sync.Ports;
using Backlog.Modules.Sync.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Sync;

/// <summary>The <c>PullSessions</c> use case: its query, and its handler, the module's own (local ADR 0085 §6).</summary>
public static class PullSessions
{
    /// <summary>
    /// A device asks for every session record its owner's machines have written
    /// since the cursor it holds. A null or empty <see cref="Since"/> means "from the
    /// beginning", which is what a freshly paired device sends: there is no separate
    /// bootstrap, so the first pull is the same call as the ten-thousandth.
    /// </summary>
    public sealed record Query(OwnerScope Scope, string? Since, int MaxItems);

    /// <summary>
    /// Verifies the cursor, reads one page, and mints the next cursor. The cursor is checked
    /// <em>before</em> the replica is touched, since the store would read whichever partition an
    /// unverified one names. A fresh cursor comes back even when the page is empty, because the
    /// feed's position advances anyway.
    /// </summary>
    /// <remarks>Rule: .devbook/domain/sync/domain.invariants.md#invariant-a-cursor-carries-its-owner</remarks>
    /// <remarks>Term: .devbook/domain/sync/domain.md#replica-cursor</remarks>
    public sealed class Handler(ISessionReplica replica, ISyncCursorCodec cursors)
        : IQueryHandler<Query, Result<PullSessionsResponse>>
    {
        public async Task<Result<PullSessionsResponse>> Handle(
            Query query,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(query);

            using var activity = SyncTelemetry.Source.StartActivity("sync.pull_sessions", ActivityKind.Internal);
            activity?.SetTag(SyncTelemetry.OwnerIdTag, query.Scope.OwnerId.ToString());
            activity?.SetTag(SyncTelemetry.DeviceIdTag, query.Scope.DeviceId.ToString());

            if (string.IsNullOrWhiteSpace(query.Since)) return await PageAsync(null);

            var verified = cursors.Verify(query.Since, query.Scope.OwnerId);
            return verified switch
            {
                Ok<SyncCursor>(var since) => await PageAsync(new SessionReplicaCursor(since)),
                Failure { Error: var error } => Rejected(error),
            };

            async Task<Result<PullSessionsResponse>> PageAsync(SessionReplicaCursor? cursor)
            {
                var page = await replica.ReadChanges(query.Scope.OwnerId, cursor, query.MaxItems, cancellationToken);

                activity?.SetTag(SyncTelemetry.BatchSizeTag, page.Sessions.Count);

                return new PullSessionsResponse(
                    page.Sessions,
                    cursors.Mint(query.Scope.OwnerId, page.Cursor.Continuation),
                    page.HasMore);
            }

            Error Rejected(Error error)
            {
                SyncTelemetry.CursorRejected.Add(1, new KeyValuePair<string, object?>(
                    SyncTelemetry.ReasonTag, error.Code));

                activity?.SetStatus(ActivityStatusCode.Error, error.Code);

                return error;
            }
        }
    }
}
