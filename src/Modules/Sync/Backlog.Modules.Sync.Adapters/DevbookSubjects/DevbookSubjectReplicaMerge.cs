using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using Backlog.Modules.Sync.Abstractions.Services;

namespace Backlog.Modules.Sync.Adapters.DevbookSubjects;

/// <summary>What one page did: how many documents were written.</summary>
public sealed record DevbookSubjectMergeOutcome(int Applied);

/// <summary>
/// Reconciles a page of the owner's devbook subject feed with this device's own
/// subject states — the annotation exchange's rules (<see cref="Annotations.AnnotationReplicaMerge"/>)
/// without the tombstone, because the two devices have to agree on them exactly.
/// <para>
/// Within a page, the later of two records for one subject is decided by the
/// replica's stamp, then the writing device's <c>UpdatedAt</c>, then the device
/// id. Against the local copy, Devbook decides, behind
/// <see cref="IDevbookSubjectReplication"/> (local ADR 0074 §2): whether this
/// device can file a record under its subject, and whether it is a later version
/// than the one held here. A record it cannot file is skipped there, never thrown
/// on, so it cannot stop every other record in the feed.
/// </para>
/// </summary>
public sealed class DevbookSubjectReplicaMerge
{
    private readonly IDevbookSubjectReplication _replication;

    public DevbookSubjectReplicaMerge(IDevbookSubjectReplication replication)
    {
        ArgumentNullException.ThrowIfNull(replication);

        _replication = replication;
    }

    /// <summary>Whether <paramref name="inbound"/> is the later of two records
    /// for the same subject — the three-field rule, static and pure so it can be
    /// asserted on its own.</summary>
    public static bool Wins(DevbookSubjectChangeRecord inbound, DevbookSubjectChangeRecord against)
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

    /// <summary>Applies a page of the feed, reduced to one winner per subject
    /// first, and answers how many documents it wrote.</summary>
    public DevbookSubjectMergeOutcome Apply(IReadOnlyList<DevbookSubjectChangeRecord> page)
    {
        ArgumentNullException.ThrowIfNull(page);

        var applied = 0;

        foreach (var record in Winners(page))
        {
            if (_replication.Offer(record.Change)) applied++;
        }

        return new DevbookSubjectMergeOutcome(applied);
    }

    private static IEnumerable<DevbookSubjectChangeRecord> Winners(IReadOnlyList<DevbookSubjectChangeRecord> page)
    {
        var winners = new Dictionary<Guid, DevbookSubjectChangeRecord>();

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
