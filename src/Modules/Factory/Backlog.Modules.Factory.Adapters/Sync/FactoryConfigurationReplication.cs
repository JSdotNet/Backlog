using Backlog.Modules.Factory.Abstractions;
using Backlog.Modules.Factory.Autonomy;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using Backlog.Modules.Sync.Abstractions.Services;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Backlog.Modules.Factory.Adapters.Sync;

/// <summary>
/// The Factory's answer to the factory configuration exchange's port (local ADR 0081 §1, local
/// ADR 0074 §2): the push reads the records whose versions changed here, without their drafts,
/// and a pulled document is read by <see cref="FactoryConfigurationReplicaDocuments"/> and handed
/// to <see cref="IFactoryConfigurationStore.Apply"/>, which takes it only when strictly later.
/// <para>
/// The autonomy record rides the same loop as kind <c>autonomy</c>, listed beside the
/// configurations in one order by <c>UpdatedAt</c>, which the push watermark needs. A pulled one
/// is merged under the autonomy store's lock by <see cref="AutonomyReplicas.Merge"/>: its settings
/// when later, its level only when lower and set later, never raised. Nothing here reaches
/// <see cref="IAutonomyLevelChanges"/>.
/// </para>
/// </summary>
public sealed partial class FactoryConfigurationReplication : IFactoryConfigurationReplication
{
    private readonly IFactoryConfigurationStore _store;
    private readonly IFactoryAutonomyStore _autonomy;
    private readonly ILogger _log;

    public FactoryConfigurationReplication(
        IFactoryConfigurationStore store,
        IFactoryAutonomyStore autonomy,
        ILogger<FactoryConfigurationReplication>? log = null)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(autonomy);

        _store = store;
        _autonomy = autonomy;
        _log = log ?? NullLogger<FactoryConfigurationReplication>.Instance;
    }

    /// <inheritdoc />
    public IReadOnlyList<FactoryConfigurationChange> ListChangedSince(DateTimeOffset watermark) =>
    [
        .. _store.ListChangedSince(watermark).Select(FactoryConfigurationReplicaDocuments.ToChange)
            .Concat(_autonomy.ListChangedSince(watermark).Select(FactoryConfigurationReplicaDocuments.ToChange))
            .OrderBy(change => change.UpdatedAt),
    ];

    /// <inheritdoc />
    public bool Offer(FactoryConfigurationChange change)
    {
        ArgumentNullException.ThrowIfNull(change);

        if (change.Configuration?.Kind == FactoryConfigurationIds.AutonomyKind) return OfferAutonomy(change);

        if (FactoryConfigurationReplicaDocuments.ToRecord(change) is not { } arriving)
        {
            LogConfigurationSkipped(_log, change.Id);
            return false;
        }

        // The store decides against its own copy, under the lock it writes under, so a save
        // made here while a page is merged is never overwritten by an older copy.
        return _store.Apply(arriving);
    }

    private bool OfferAutonomy(FactoryConfigurationChange change)
    {
        if (FactoryConfigurationReplicaDocuments.ToAutonomyRecord(change) is not { } arriving)
        {
            LogConfigurationSkipped(_log, change.Id);
            return false;
        }

        // Merged under the store's lock, so a raise or a lower the person makes here while a
        // page is merged is weighed against, never overwritten.
        var taken = false;
        _autonomy.Update(arriving.RepositoryAlias, held =>
        {
            var next = AutonomyReplicas.Merge(held, arriving);
            taken = next is not null;
            return next;
        });

        return taken;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Skipping factory configuration {ConfigurationId} from the sync service: this device could not file it under its repository.")]
    private static partial void LogConfigurationSkipped(ILogger logger, Guid configurationId);
}
