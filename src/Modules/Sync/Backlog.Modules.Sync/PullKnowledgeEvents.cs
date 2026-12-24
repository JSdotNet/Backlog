using System.Diagnostics;
using Backlog.Modules.Sync.Contracts.DataTransferObjects;
using Backlog.Modules.Sync.Domain;
using Backlog.Modules.Sync.Observability;
using Backlog.Modules.Sync.Ports;
using Backlog.Modules.Sync.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Sync;

/// <summary>The <c>PullKnowledgeEvents</c> use case: its query, and its handler, the module's own (local ADR 0085 §6).</summary>
public static class PullKnowledgeEvents
{
    /// <summary>
    /// A device asks for every knowledge event and series its owner's desktops have changed
    /// since the cursor it holds. A null or empty <see cref="Since"/> means "from the beginning".
    /// </summary>
    public sealed record Query(OwnerScope Scope, string? Since, int MaxItems);

    /// <summary>
    /// Verifies the cursor, reads one page, and mints the next cursor — in that order, for the
    /// reason <c>PullTasks.Handler</c> gives: the cursor is checked against the caller's own
    /// owner before the replica is touched.
    /// </summary>
    public sealed class Handler(IKnowledgeEventReplica replica, ISyncCursorCodec cursors)
        : IQueryHandler<Query, Result<PullKnowledgeEventsResponse>>
    {
        public async Task<Result<PullKnowledgeEventsResponse>> Handle(
            Query query,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(query);

            using var activity = SyncTelemetry.Source.StartActivity("sync.pull_knowledge_events", ActivityKind.Internal);
            activity?.SetTag(SyncTelemetry.OwnerIdTag, query.Scope.OwnerId.ToString());
            activity?.SetTag(SyncTelemetry.DeviceIdTag, query.Scope.DeviceId.ToString());

            if (string.IsNullOrWhiteSpace(query.Since)) return await PageAsync(null);

            var verified = cursors.Verify(query.Since, query.Scope.OwnerId);
            return verified switch
            {
                Ok<SyncCursor>(var since) => await PageAsync(new KnowledgeEventReplicaCursor(since)),
                Failure { Error: var error } => Rejected(error),
            };

            async Task<Result<PullKnowledgeEventsResponse>> PageAsync(KnowledgeEventReplicaCursor? cursor)
            {
                var page = await replica.ReadChanges(query.Scope.OwnerId, cursor, query.MaxItems, cancellationToken);

                activity?.SetTag(SyncTelemetry.BatchSizeTag, page.Changes.Count);

                return new PullKnowledgeEventsResponse(
                    page.Changes,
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
