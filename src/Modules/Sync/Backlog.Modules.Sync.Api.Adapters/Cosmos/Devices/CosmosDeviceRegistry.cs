using System.Net;
using Backlog.Infrastructure.Cosmos;
using Backlog.Modules.Sync.Abstractions;
using Backlog.Modules.Sync.DomainModels;
using Backlog.Modules.Sync.Ports;
using Microsoft.Azure.Cosmos;
using Microsoft.Extensions.Options;

namespace Backlog.Modules.Sync.Api.Adapters.Cosmos.Devices;

/// <summary>
/// The device registry, in Cosmos DB (.devbook/arc42/adr/0005 §Identity).
/// <para>
/// One container, partitioned on <c>/id</c> rather than on the owner — the
/// reasoning is on <see cref="DeviceDocument"/>. The consequence for this class
/// is which of its four reads are point reads and which are queries:
/// <see cref="FindById"/>, the one on every token mint, reads a single document
/// by its own key; <see cref="CountByOwner"/> and <see cref="OwnerExists"/> ask
/// the whole container for one owner's documents, and are correspondingly
/// reserved for the Devices tab and for registration.
/// </para>
/// <para>
/// The isolation story is unchanged by this adapter, and worth restating
/// because the container is now partitioned in a way that makes the wrong
/// read easy: the service reaches Cosmos under one identity that can see every
/// partition, and what keeps an owner inside their own devices is that every
/// caller of the two owner-scoped reads passes the owner out of a verified
/// token. Nothing here re-checks that, and nothing here could — the registry is
/// what the token is minted from.
/// </para>
/// <para>
/// A registry rather than a replica, and the difference shows in what it does
/// not have: no change feed, no cursor, no tombstone, no TTL. A device is
/// written on registration, replaced at most once — when it binds a key in
/// place of its credential (local ADR 0058 §2) — and read many times; there is
/// no offline copy that needs to converge with it.
/// </para>
/// </summary>
internal sealed class CosmosDeviceRegistry : IDeviceRegistry
{
    private const string UnavailableMessage = "The device registry is not available yet. Try again shortly.";

    private readonly CosmosContainerHandle _container;

    public CosmosDeviceRegistry(IServiceProvider services, IOptions<CosmosOptions> options)
    {
        ArgumentNullException.ThrowIfNull(options);

        _container = ReplicaContainers.Open(
            services,
            options.Value.DatabaseName,
            options.Value.DevicesContainerName,
            UnavailableMessage);
    }

    public async Task Add(Device device, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(device);

        var document = DeviceDocumentFactory.From(device);

        try
        {
            // Create rather than upsert. A device id is a v7 GUID this service
            // minted a moment ago, so a collision is not a race between two
            // writers — it is a bug, and a 409 from the store is the right way
            // for it to surface rather than one registration silently
            // overwriting another's credential hash.
            var container = await ContainerAsync(cancellationToken).ConfigureAwait(false);
            await container.CreateItemAsync(
                document,
                new PartitionKey(document.Id),
                cancellationToken: cancellationToken).ConfigureAwait(false);
        }
        catch (CosmosException failure)
        {
            throw Fault(failure);
        }
    }

    public async Task<Device?> FindById(DeviceId id, CancellationToken cancellationToken = default)
    {
        var key = ReplicaDocumentSerialization.Key(id.Value);

        try
        {
            var container = await ContainerAsync(cancellationToken).ConfigureAwait(false);
            var response = await container.ReadItemAsync<DeviceDocument>(
                key,
                new PartitionKey(key),
                cancellationToken: cancellationToken).ConfigureAwait(false);

            return DeviceDocumentFactory.ToDevice(response.Resource);
        }
        catch (CosmosException failure) when (failure.StatusCode is HttpStatusCode.NotFound)
        {
            // Unknown device. The handler answers the same 401 it answers a
            // wrong credential with, so this null carries no information a
            // caller could not already get.
            return null;
        }
        catch (CosmosException failure)
        {
            throw Fault(failure);
        }
    }

    /// <summary>A point read, then a replace conditional on the etag read with it,
    /// so a binding that raced another fails rather than overwriting the key the
    /// other bound.</summary>
    public async Task<bool> BindKey(DeviceId id, string publicKey, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(publicKey);

        var key = ReplicaDocumentSerialization.Key(id.Value);

        try
        {
            var container = await ContainerAsync(cancellationToken).ConfigureAwait(false);
            var read = await container.ReadItemAsync<DeviceDocument>(
                key,
                new PartitionKey(key),
                cancellationToken: cancellationToken).ConfigureAwait(false);

            var document = read.Resource;
            if (!string.IsNullOrEmpty(document.PublicKey))
            {
                return false;
            }

            document.PublicKey = publicKey;
            document.CredentialHash = null;

            await container.ReplaceItemAsync(
                document,
                key,
                new PartitionKey(key),
                new ItemRequestOptions { IfMatchEtag = read.ETag },
                cancellationToken).ConfigureAwait(false);

            return true;
        }
        catch (CosmosException failure) when (failure.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.PreconditionFailed)
        {
            // Gone, or another binding replaced it between the read and this write.
            return false;
        }
        catch (CosmosException failure)
        {
            throw Fault(failure);
        }
    }

    public Task<int> CountByOwner(OwnerId ownerId, CancellationToken cancellationToken = default) =>
        CountOwnedBy(ownerId, cancellationToken);

    /// <summary>The owner's devices: a cross-partition query like
    /// <see cref="CountOwnedBy"/>, bounded the same way, by how many machines one
    /// person owns. Run while a pairing code is open, and by the device list.</summary>
    public async Task<IReadOnlyList<Device>> ListByOwner(OwnerId ownerId, CancellationToken cancellationToken = default)
    {
        var query = new QueryDefinition("SELECT * FROM c WHERE c.ownerId = @owner")
            .WithParameter("@owner", ReplicaDocumentSerialization.Key(ownerId.Value));

        var container = await ContainerAsync(cancellationToken).ConfigureAwait(false);
        using var results = container.GetItemQueryIterator<DeviceDocument>(query);

        try
        {
            var devices = new List<Device>();

            while (results.HasMoreResults)
            {
                foreach (var document in await results.ReadNextAsync(cancellationToken).ConfigureAwait(false))
                {
                    if (DeviceDocumentFactory.ToDevice(document) is { } device) devices.Add(device);
                }
            }

            return devices;
        }
        catch (CosmosException failure)
        {
            throw Fault(failure);
        }
    }

    /// <summary>A point read to check the owner, then a point delete. The read is
    /// what keeps one owner from removing another's device: the container is
    /// partitioned on the device id, so the delete alone could not tell.</summary>
    public async Task<bool> Remove(OwnerId ownerId, DeviceId id, CancellationToken cancellationToken = default)
    {
        if (await FindById(id, cancellationToken).ConfigureAwait(false) is not { } device || device.OwnerId != ownerId)
        {
            return false;
        }

        var key = ReplicaDocumentSerialization.Key(id.Value);

        try
        {
            var container = await ContainerAsync(cancellationToken).ConfigureAwait(false);
            await container.DeleteItemAsync<DeviceDocument>(key, new PartitionKey(key), cancellationToken: cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (CosmosException failure) when (failure.StatusCode is HttpStatusCode.NotFound)
        {
            // Removed between the read and the delete: the outcome asked for.
            return false;
        }
        catch (CosmosException failure)
        {
            throw Fault(failure);
        }
    }

    public async Task<bool> OwnerExists(OwnerId ownerId, CancellationToken cancellationToken = default) =>
        await CountOwnedBy(ownerId, cancellationToken).ConfigureAwait(false) > 0;

    /// <summary>A cross-partition query for one id of a device under any other owner,
    /// <c>TOP 1</c> so it stops at the first. Run only by a signed-in enrolment on a
    /// service with no pinned owner, a handful of times a year.</summary>
    public async Task<bool> AnyOutside(OwnerId ownerId, CancellationToken cancellationToken = default)
    {
        // A document with no ownerId compares as undefined and is not counted: it is
        // not one this service wrote.
        var query = new QueryDefinition("SELECT TOP 1 VALUE c.id FROM c WHERE c.ownerId != @owner")
            .WithParameter("@owner", ReplicaDocumentSerialization.Key(ownerId.Value));

        var container = await ContainerAsync(cancellationToken).ConfigureAwait(false);
        using var results = container.GetItemQueryIterator<string>(query);

        try
        {
            while (results.HasMoreResults)
            {
                if ((await results.ReadNextAsync(cancellationToken).ConfigureAwait(false)).Count > 0)
                {
                    return true;
                }
            }

            return false;
        }
        catch (CosmosException failure)
        {
            throw Fault(failure);
        }
    }

    /// <summary>
    /// The count query, and it crosses partitions on purpose —
    /// see <see cref="DeviceDocument"/>. One query rather than a count and an
    /// exists apiece: the count is what both callers actually want, and a
    /// separate <c>EXISTS</c> would save nothing on a result set bounded by how
    /// many machines a person owns.
    /// </summary>
    private async Task<int> CountOwnedBy(OwnerId ownerId, CancellationToken cancellationToken)
    {
        var query = new QueryDefinition("SELECT VALUE COUNT(1) FROM c WHERE c.ownerId = @owner")
            .WithParameter("@owner", ReplicaDocumentSerialization.Key(ownerId.Value));

        var container = await ContainerAsync(cancellationToken).ConfigureAwait(false);
        using var results = container.GetItemQueryIterator<int>(query);

        try
        {
            var count = 0;

            while (results.HasMoreResults)
            {
                foreach (var partial in await results.ReadNextAsync(cancellationToken).ConfigureAwait(false))
                {
                    // A cross-partition aggregate arrives already merged by the
                    // SDK; summing is for the shape of the API, not for the
                    // arithmetic.
                    count += partial;
                }
            }

            return count;
        }
        catch (CosmosException failure)
        {
            throw Fault(failure);
        }
    }

    private ValueTask<Container> ContainerAsync(CancellationToken cancellationToken) =>
        _container.ContainerAsync(cancellationToken);

    /// <summary>What a Cosmos failure becomes on the way out: a coded problem
    /// rather than an unclassified 500 (inherited ADR 0017). Two answers rather
    /// than the replica's three — nothing here can be too large.</summary>
    private static SyncReplicaException Fault(CosmosException failure) =>
        failure.StatusCode is HttpStatusCode.TooManyRequests
            ? new SyncReplicaException(
                SyncErrorCodes.ReplicaBusy,
                "The device registry is busy. Try again shortly.",
                failure)
            : new SyncReplicaException(SyncErrorCodes.ReplicaUnavailable, UnavailableMessage, failure);
}
