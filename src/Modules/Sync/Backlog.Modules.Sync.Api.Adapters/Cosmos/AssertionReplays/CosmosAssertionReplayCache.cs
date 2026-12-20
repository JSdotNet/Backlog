using System.Net;
using Backlog.Infrastructure.Cosmos;
using Backlog.Modules.Sync.Abstractions;
using Backlog.Modules.Sync.DomainModels;
using Backlog.Modules.Sync.Ports;
using Microsoft.Azure.Cosmos;
using Microsoft.Extensions.Options;

namespace Backlog.Modules.Sync.Api.Adapters.Cosmos.AssertionReplays;

/// <summary>
/// Spent device assertion ids, in Cosmos DB (local ADR 0093 §16), so every instance of the
/// service refuses an id another already took. The in-memory cache stays the Development stand-in.
/// <para>
/// Spending is one create: a 201 is the first spend; a 409 a replay, or a lapsed id not yet
/// reaped, both refused. Any other failure goes out as the coded fault, so the exchange answers
/// 503 and never mints on an assertion it could not check; the device signs a new one to retry.
/// </para>
/// </summary>
/// <remarks>Rule: .devbook/domain/sync/domain.invariants.md#invariant-an-assertion-is-taken-once</remarks>
internal sealed class CosmosAssertionReplayCache : IAssertionReplayCache
{
    private const string UnavailableMessage = "The assertion replay store is not available yet. Try again shortly.";

    private readonly CosmosContainerHandle _container;
    private readonly TimeProvider _clock;

    public CosmosAssertionReplayCache(IServiceProvider services, IOptions<CosmosOptions> options, TimeProvider clock)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(clock);

        _clock = clock;
        _container = ReplicaContainers.Open(
            services,
            options.Value.DatabaseName,
            options.Value.AssertionReplaysContainerName,
            UnavailableMessage);
    }

    public async Task<bool> TryAdd(DeviceId deviceId, string assertionId, DateTimeOffset acceptableUntil, CancellationToken cancellationToken = default)
    {
        var document = AssertionReplayDocumentFactory.From(deviceId, assertionId, acceptableUntil, _clock.GetUtcNow());

        try
        {
            var container = await _container.ContainerAsync(cancellationToken).ConfigureAwait(false);
            await container.CreateItemAsync(
                document,
                new PartitionKey(document.Id),
                cancellationToken: cancellationToken).ConfigureAwait(false);

            return true;
        }
        catch (CosmosException failure) when (failure.StatusCode is HttpStatusCode.Conflict)
        {
            return false;
        }
        catch (CosmosException failure)
        {
            throw Fault(failure);
        }
    }

    /// <summary>What a Cosmos failure becomes on the way out: a coded problem rather than
    /// an unclassified 500 (inherited ADR 0007).</summary>
    private static SyncReplicaException Fault(CosmosException failure) =>
        failure.StatusCode is HttpStatusCode.TooManyRequests
            ? new SyncReplicaException(
                SyncErrorCodes.ReplicaBusy,
                "The assertion replay store is busy. Try again shortly.",
                failure)
            : new SyncReplicaException(SyncErrorCodes.ReplicaUnavailable, UnavailableMessage, failure);
}
