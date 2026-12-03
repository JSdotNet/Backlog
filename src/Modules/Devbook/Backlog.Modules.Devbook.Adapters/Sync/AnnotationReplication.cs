using Backlog.Modules.Devbook.Abstractions;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using Backlog.Modules.Sync.Abstractions.Services;

namespace Backlog.Modules.Devbook.Adapters.Sync;

/// <summary>
/// Devbook's answer to the annotation exchange's port (local ADR 0074 §2): the push reads the
/// remarks changed here through <see cref="IDevbookAnnotationStore"/> as wire documents, and a
/// pulled document is read by <see cref="AnnotationReplicaDocuments"/> and offered to
/// <see cref="IDevbookAnnotationReplication"/>, Devbook's rule for whether it replaces the
/// local remark.
/// </summary>
public sealed class AnnotationReplication : IAnnotationReplication
{
    private readonly IDevbookAnnotationStore _store;
    private readonly IDevbookAnnotationReplication _replication;

    public AnnotationReplication(IDevbookAnnotationStore store, IDevbookAnnotationReplication replication)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(replication);

        _store = store;
        _replication = replication;
    }

    /// <inheritdoc />
    public IReadOnlyList<AnnotationChange> ListChangedSince(DateTimeOffset watermark) =>
        [.. _store.ListChangedSince(watermark).Select(AnnotationReplicaDocuments.ToChange)];

    /// <inheritdoc />
    public bool Offer(AnnotationChange change)
    {
        ArgumentNullException.ThrowIfNull(change);

        return _replication.Offer(AnnotationReplicaDocuments.ToAnnotation(change));
    }
}
