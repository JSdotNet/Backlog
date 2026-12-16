using Backlog.Infrastructure.Cosmos;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using Backlog.Modules.Sync.DomainModels;

namespace Backlog.Modules.Sync.Api.Adapters.Cosmos.FactoryConfigurations;

/// <summary>
/// Between the wire contract and the stored document, in both directions.
/// Separate from <see cref="CosmosFactoryConfigurationReplica"/> so the partition key
/// spelling can be pinned without an emulator.
/// </summary>
internal static class FactoryConfigurationDocumentFactory
{
    /// <summary>The document to write for one change. No TTL: the container
    /// keeps a factory record for as long as the owner has one.</summary>
    public static FactoryConfigurationDocument From(OwnerScope scope, FactoryConfigurationChange change) =>
        new()
        {
            Id = ReplicaDocumentSerialization.Key(change.Id),
            OwnerId = ReplicaDocumentSerialization.Key(scope.OwnerId.Value),
            DeviceId = ReplicaDocumentSerialization.Key(scope.DeviceId.Value),
            UpdatedAt = change.UpdatedAt,
            Configuration = change.Configuration,
        };

    /// <summary>
    /// The record to hand back for one stored document, or null for a document
    /// this service did not write — a missing payload, or an id or device id
    /// that is not a GUID. Null rather than a throw, so one unreadable document
    /// cannot stop an owner from ever syncing again.
    /// </summary>
    public static FactoryConfigurationChangeRecord? ToRecord(FactoryConfigurationDocument document)
    {
        if (document.Configuration is null
            || !Guid.TryParse(document.Id, out var id)
            || !Guid.TryParse(document.DeviceId, out var deviceId))
        {
            return null;
        }

        return new FactoryConfigurationChangeRecord(
            new FactoryConfigurationChange(id, document.UpdatedAt, document.Configuration),
            deviceId,
            document.Timestamp);
    }

    /// <summary>
    /// The record a pull hands out for one stored document: <see cref="ToRecord"/>'s, or null
    /// as well for a document of the retired <see cref="FactoryRecordKinds.Configuration"/>
    /// kind. Such a document stays in the container, unread, and the write path still reads
    /// it through <see cref="ToRecord"/>.
    /// </summary>
    public static FactoryConfigurationChangeRecord? ToPulled(FactoryConfigurationDocument document) =>
        ToRecord(document) is { } record && FactoryRecordKinds.Replicates(record.Change) ? record : null;
}
