using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using Backlog.Modules.Sync.Abstractions.Services;

namespace Backlog.Modules.Sync.Adapters.Annotations;

/// <summary>What one page did: how many documents were written.</summary>
public sealed record AnnotationMergeOutcome(int Applied);

/// <summary>
/// Reconciles a page of the owner's annotation feed with this device's own
/// store, on <see cref="TaskFeedMerge"/>'s terms over the annotation shape.
/// <para>
/// Within a page, the later of two records for one annotation is decided by the replica's
/// stamp, then the writing device's <c>UpdatedAt</c>, then the device id, so two devices never
/// flap. Against the local copy, Devbook decides behind <see cref="IAnnotationReplication"/>.
/// </para>
/// </summary>
/// <remarks>Rule: .devbook/domain/sync/domain.invariants.md#invariant-the-later-stamp-wins-and-a-tombstone-wins-a-tie; local ADR 0085 §10</remarks>
public sealed class AnnotationReplicaMerge
{
    private readonly IAnnotationReplication _replication;

    public AnnotationReplicaMerge(IAnnotationReplication replication)
    {
        ArgumentNullException.ThrowIfNull(replication);

        _replication = replication;
    }

    /// <summary>Whether <paramref name="inbound"/> is the later of two records
    /// for the same annotation — the three-field rule, static and pure so it
    /// can be asserted on its own.</summary>
    public static bool Wins(AnnotationChangeRecord inbound, AnnotationChangeRecord against)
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

    /// <summary>
    /// Applies a page of the feed, reduced to one winner per annotation first,
    /// and answers how many documents it wrote. Nothing about this device's own
    /// progress is consulted: whether a copy replaces the local one is Devbook's.
    /// </summary>
    public AnnotationMergeOutcome Apply(IReadOnlyList<AnnotationChangeRecord> page)
    {
        ArgumentNullException.ThrowIfNull(page);

        var applied = 0;

        foreach (var record in Winners(page))
        {
            if (_replication.Offer(record.Change)) applied++;
        }

        return new AnnotationMergeOutcome(applied);
    }

    private static IEnumerable<AnnotationChangeRecord> Winners(IReadOnlyList<AnnotationChangeRecord> page)
    {
        var winners = new Dictionary<Guid, AnnotationChangeRecord>();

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
