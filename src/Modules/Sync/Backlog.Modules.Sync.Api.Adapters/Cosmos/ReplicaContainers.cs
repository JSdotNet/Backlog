using Backlog.Infrastructure.Cosmos;
using Backlog.Modules.Sync.Abstractions;
using Backlog.Modules.Sync.Ports;

namespace Backlog.Modules.Sync.Api.Adapters.Cosmos;

/// <summary>
/// How every store here opens its container: the technology project's
/// <see cref="CosmosContainerHandle"/>, told what a missing store is in Sync's
/// terms — the coded <see cref="SyncErrorCodes.ReplicaUnavailable"/> the sync
/// service answers as 503, in the store's own words.
/// </summary>
internal static class ReplicaContainers
{
    /// <param name="services">Where the client is resolved from, on first use.</param>
    /// <param name="databaseName">The database, from <see cref="CosmosOptions"/>.</param>
    /// <param name="containerName">The container, from <see cref="CosmosOptions"/>.</param>
    /// <param name="unavailableMessage">What a caller is told when the container
    /// cannot be reached — safe to show a person, and naming which store it was
    /// so the message on a 503 says something.</param>
    internal static CosmosContainerHandle Open(
        IServiceProvider services,
        string databaseName,
        string containerName,
        string unavailableMessage) =>
        new(
            services,
            databaseName,
            containerName,
            failure => new SyncReplicaException(SyncErrorCodes.ReplicaUnavailable, unavailableMessage, failure));
}
