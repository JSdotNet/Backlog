using System.Diagnostics;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using Backlog.Modules.Sync.DomainModels;
using Backlog.Modules.Sync.Observability;
using Backlog.Modules.Sync.Ports;
using Backlog.Modules.Sync.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Sync.Features.PullFactoryConfigurations;

/// <summary>
/// A device asks for every factory record its owner has changed since the cursor it holds.
/// A null or empty <see cref="Since"/> means "from the beginning".
/// </summary>
public sealed record PullFactoryConfigurationsQuery(OwnerScope Scope, string? Since, int MaxItems);

/// <summary>
/// Verifies the cursor, reads one page, and mints the next cursor — in that order, for the
/// reason <c>PullTasksQueryHandler</c> gives: the cursor is checked against the caller's own
/// owner before the replica is touched.
/// <para>
/// A record of the retired <see cref="FactoryRecordKinds.Configuration"/> kind is left out of
/// the page, whatever the replica handed back: a document stored before the lanes moved to
/// <c>.devbook/factory.json</c> stays in place, unread. The cursor still moves past it.
/// </para>
/// </summary>
public sealed class PullFactoryConfigurationsQueryHandler(IFactoryConfigurationReplica replica, ISyncCursorCodec cursors)
    : IQueryHandler<PullFactoryConfigurationsQuery, Result<PullFactoryConfigurationsResponse>>
{
    public async Task<Result<PullFactoryConfigurationsResponse>> Handle(
        PullFactoryConfigurationsQuery query,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        using var activity = SyncTelemetry.Source.StartActivity("sync.pull_factory_configurations", ActivityKind.Internal);
        activity?.SetTag(SyncTelemetry.OwnerIdTag, query.Scope.OwnerId.ToString());
        activity?.SetTag(SyncTelemetry.DeviceIdTag, query.Scope.DeviceId.ToString());

        if (string.IsNullOrWhiteSpace(query.Since)) return await PageAsync(null);

        var verified = cursors.Verify(query.Since, query.Scope.OwnerId);
        return verified switch
        {
            Ok<SyncCursor>(var since) => await PageAsync(new FactoryConfigurationReplicaCursor(since)),
            Failure { Error: var error } => Rejected(error),
        };

        async Task<Result<PullFactoryConfigurationsResponse>> PageAsync(FactoryConfigurationReplicaCursor? cursor)
        {
            var page = await replica.ReadChanges(query.Scope.OwnerId, cursor, query.MaxItems, cancellationToken);

            activity?.SetTag(SyncTelemetry.BatchSizeTag, page.Changes.Count);

            return new PullFactoryConfigurationsResponse(
                [.. page.Changes.Where(record => FactoryRecordKinds.Replicates(record.Change))],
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
