using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using Backlog.Modules.Sync.Abstractions.Services;

namespace Backlog.Modules.Sync.Adapters.FactoryConfigurations;

/// <summary>What one page did: how many documents were written.</summary>
public sealed record FactoryConfigurationMergeOutcome(int Applied);

/// <summary>
/// Reconciles a page of the owner's factory configuration feed with this device's own
/// factory records — the devbook subject exchange's rules
/// (<see cref="DevbookSubjects.DevbookSubjectReplicaMerge"/>), because the two devices have
/// to agree on them exactly (local ADR 0081 §1).
/// <para>
/// Within a page, the later of two records for one repository is decided by the
/// replica's stamp, then the writing device's <c>UpdatedAt</c>, then the device
/// id. Against the local copy, the Factory decides, behind
/// <see cref="IFactoryConfigurationReplication"/> (local ADR 0081 §1): whether this
/// device can file a record under its repository, and whether it is a later version
/// than the one held here. A record it cannot file is skipped there, never thrown
/// on, so it cannot stop every other record in the feed.
/// </para>
/// </summary>
public sealed class FactoryConfigurationReplicaMerge
{
    private readonly IFactoryConfigurationReplication _replication;

    public FactoryConfigurationReplicaMerge(IFactoryConfigurationReplication replication)
    {
        ArgumentNullException.ThrowIfNull(replication);

        _replication = replication;
    }

    /// <summary>Whether <paramref name="inbound"/> is the later of two records
    /// for the same repository — the three-field rule, static and pure so it can be
    /// asserted on its own.</summary>
    public static bool Wins(FactoryConfigurationChangeRecord inbound, FactoryConfigurationChangeRecord against)
    {
        ArgumentNullException.ThrowIfNull(inbound);
        ArgumentNullException.ThrowIfNull(against);

        if (inbound.ServerTimestamp != against.ServerTimestamp)
        {
            return inbound.ServerTimestamp > against.ServerTimestamp;
        }

        if (inbound.Change.UpdatedAt != against.Change.UpdatedAt)
        {
            return inbound.Change.UpdatedAt > against.Change.UpdatedAt;
        }

        return string.Compare(
            inbound.DeviceId.ToString("D"),
            against.DeviceId.ToString("D"),
            StringComparison.Ordinal) > 0;
    }

    /// <summary>Applies a page of the feed, reduced to one winner per record
    /// first, and answers how many documents it wrote.</summary>
    public FactoryConfigurationMergeOutcome Apply(IReadOnlyList<FactoryConfigurationChangeRecord> page)
    {
        ArgumentNullException.ThrowIfNull(page);

        var applied = 0;

        foreach (var record in Winners(page))
        {
            if (_replication.Offer(record.Change)) applied++;
        }

        return new FactoryConfigurationMergeOutcome(applied);
    }

    private static IEnumerable<FactoryConfigurationChangeRecord> Winners(IReadOnlyList<FactoryConfigurationChangeRecord> page)
    {
        var winners = new Dictionary<Guid, FactoryConfigurationChangeRecord>();

        foreach (var record in page)
        {
            if (!winners.TryGetValue(record.Change.Id, out var current) || Wins(record, current))
            {
                winners[record.Change.Id] = record;
            }
        }

        return winners.Values;
    }
}
