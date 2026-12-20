using Backlog.Modules.Factory.Abstractions;
using Backlog.Modules.Factory.Autonomy;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using Backlog.Modules.Sync.Abstractions.Services;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Backlog.Modules.Factory.Adapters.Sync;

/// <summary>
/// The Factory's answer to the factory configuration exchange's port (local ADR 0085 §8), which
/// carries the autonomy record alone. The push lists the records changed here in order of
/// <c>UpdatedAt</c>, as the push watermark needs; a pulled one is merged under the autonomy
/// store's lock by <see cref="AutonomyReplicas.Merge"/>. Nothing here reaches
/// <see cref="IAutonomyLevelChanges"/>.
/// </summary>
/// <remarks>Rule: local ADR 0094 §22</remarks>
public sealed partial class FactoryConfigurationReplication : IFactoryConfigurationReplication
{
    private readonly IFactoryAutonomyStore _autonomy;
    private readonly TimeProvider _time;
    private readonly ILogger _log;

    public FactoryConfigurationReplication(
        IFactoryAutonomyStore autonomy,
        TimeProvider? time = null,
        ILogger<FactoryConfigurationReplication>? log = null)
    {
        ArgumentNullException.ThrowIfNull(autonomy);

        _autonomy = autonomy;
        _time = time ?? TimeProvider.System;
        _log = log ?? NullLogger<FactoryConfigurationReplication>.Instance;
    }

    /// <inheritdoc />
    public IReadOnlyList<FactoryConfigurationChange> ListChangedSince(DateTimeOffset watermark) =>
    [
        .. _autonomy.ListChangedSince(watermark)
            .Select(FactoryConfigurationReplicaDocuments.ToChange)
            .OrderBy(change => change.UpdatedAt),
    ];

    /// <inheritdoc />
    public bool Offer(FactoryConfigurationChange change)
    {
        ArgumentNullException.ThrowIfNull(change);

        return OfferAutonomy(change);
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
        var floor = StampFloor();
        var taken = false;
        _autonomy.Update(arriving.RepositoryAlias, held =>
        {
            var next = AutonomyReplicas.Merge(held, arriving, floor);
            taken = next is not null;
            return next;
        });

        return taken;
    }

    /// <summary>
    /// The least stamp a lower taken from an older record may carry: now, or one tick past the
    /// latest stamp of any autonomy record this device holds, for any repository, whichever is
    /// later. The push watermark covers every repository's record and stands no further than the
    /// latest stamp the push ever listed, so a record stamped past them all is listed again.
    /// </summary>
    private DateTimeOffset StampFloor()
    {
        var now = _time.GetUtcNow();
        var latest = _autonomy.ListChangedSince(DateTimeOffset.MinValue).Select(record => record.UpdatedAt)
            .DefaultIfEmpty(DateTimeOffset.MinValue)
            .Max();

        return latest == DateTimeOffset.MinValue || latest.AddTicks(1) <= now ? now : latest.AddTicks(1);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Skipping factory configuration {ConfigurationId} from the sync service: this device could not file it under its repository.")]
    private static partial void LogConfigurationSkipped(ILogger logger, Guid configurationId);
}
