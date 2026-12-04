using Backlog.Modules.Factory.Abstractions;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using Backlog.Modules.Sync.Abstractions.Services;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Backlog.Modules.Factory.Adapters.Sync;

/// <summary>
/// The Factory's answer to the factory configuration exchange's port (local ADR 0079 §1, local
/// ADR 0074 §2): the push reads the records whose versions changed here, without their drafts,
/// and a pulled document is read by <see cref="FactoryConfigurationReplicaDocuments"/> and handed
/// to <see cref="IFactoryConfigurationStore.Apply"/>, which takes it only when strictly later.
/// </summary>
public sealed partial class FactoryConfigurationReplication : IFactoryConfigurationReplication
{
    private readonly IFactoryConfigurationStore _store;
    private readonly ILogger _log;

    public FactoryConfigurationReplication(IFactoryConfigurationStore store, ILogger<FactoryConfigurationReplication>? log = null)
    {
        ArgumentNullException.ThrowIfNull(store);

        _store = store;
        _log = log ?? NullLogger<FactoryConfigurationReplication>.Instance;
    }

    /// <inheritdoc />
    public IReadOnlyList<FactoryConfigurationChange> ListChangedSince(DateTimeOffset watermark) =>
        [.. _store.ListChangedSince(watermark).Select(FactoryConfigurationReplicaDocuments.ToChange)];

    /// <inheritdoc />
    public bool Offer(FactoryConfigurationChange change)
    {
        ArgumentNullException.ThrowIfNull(change);

        if (FactoryConfigurationReplicaDocuments.ToRecord(change) is not { } arriving)
        {
            LogConfigurationSkipped(_log, change.Id);
            return false;
        }

        // The store decides against its own copy, under the lock it writes under, so a save
        // made here while a page is merged is never overwritten by an older copy.
        return _store.Apply(arriving);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Skipping factory configuration {ConfigurationId} from the sync service: this device could not file it under its repository.")]
    private static partial void LogConfigurationSkipped(ILogger logger, Guid configurationId);
}
