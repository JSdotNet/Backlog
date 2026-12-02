using Backlog.Modules.Devbook.Abstractions;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects;

namespace Backlog.Modules.Sync.Adapters.Annotations;

/// <summary>What one page did: how many documents were written.</summary>
public sealed record AnnotationMergeOutcome(int Applied);

/// <summary>
/// Reconciles a page of the owner's annotation feed with this device's own
/// store, on <see cref="TaskFeedMerge"/>'s terms over the annotation shape.
/// <para>
/// Within a page, the later of two records for one annotation is decided by
/// the replica's stamp, then the writing device's <c>UpdatedAt</c>, then the
/// device id — so two devices never flap. Against the local copy, Devbook
/// decides (<see cref="IDevbookAnnotationReplication"/>, local ADR 0074 §3):
/// an arriving version wins only when it is a later version, the rule the
/// replica applies to a push.
/// </para>
/// <para>
/// This class is also where the wire shape and the store's record meet, in
/// both directions, so "what leaves this machine" and "what is written into
/// it" have one place to be read.
/// </para>
/// </summary>
public sealed class AnnotationReplicaMerge
{
    private readonly IDevbookAnnotationReplication _replication;

    public AnnotationReplicaMerge(IDevbookAnnotationReplication replication)
    {
        ArgumentNullException.ThrowIfNull(replication);

        _replication = replication;
    }

    /// <summary>The wire shape of one stored annotation, tombstone or live.
    /// A tombstone travels without its body: a deletion says nothing about what
    /// the remark said, and a body edited past the service's bound before the
    /// delete would otherwise keep the deletion off every other device.</summary>
    public static AnnotationChange ToChange(DevbookAnnotation annotation)
    {
        ArgumentNullException.ThrowIfNull(annotation);

        return new AnnotationChange(
            annotation.Id,
            annotation.UpdatedAt,
            annotation.DeletedAt,
            new AnnotationPayload(
                annotation.RepositoryAlias,
                annotation.ChapterPath,
                annotation.BlockIndex,
                annotation.DeletedAt is null ? annotation.Body : string.Empty,
                annotation.Author,
                annotation.CreatedAt,
                annotation.Resolved,
                annotation.BlockHash,
                DevbookAnnotationKinds.Name(annotation.Kind),
                annotation.Branch));
    }

    /// <summary>The stored record for one arriving change. A payload without a
    /// kind or a branch — an older build's, or one a service deployed before
    /// them stripped — is a comment on the default branch.</summary>
    public static DevbookAnnotation ToAnnotation(AnnotationChange change)
    {
        ArgumentNullException.ThrowIfNull(change);

        var payload = change.Annotation;

        return new DevbookAnnotation(
            change.Id,
            payload.RepositoryAlias,
            payload.ChapterPath,
            payload.BlockIndex,
            payload.Body,
            payload.Author,
            payload.CreatedAt,
            change.UpdatedAt,
            payload.Resolved,
            change.DeletedAt,
            payload.BlockHash,
            DevbookAnnotationKinds.Parse(payload.Kind),
            DevbookAnnotation.BranchKey(payload.Branch));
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
            if (_replication.Offer(ToAnnotation(record.Change))) applied++;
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
