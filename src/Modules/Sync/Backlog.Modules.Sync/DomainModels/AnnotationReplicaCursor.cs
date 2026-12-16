using Backlog.Modules.Sync.Abstractions.DataTransferObjects;

namespace Backlog.Modules.Sync.DomainModels;

/// <summary>
/// A verified position in one owner's annotation feed.
/// </summary>
/// <remarks>Term: .devbook/domain/sync/domain.md#replica-cursor</remarks>
public readonly record struct AnnotationReplicaCursor(OwnerId Owner, string Continuation)
{
    /// <summary>The only way to get one from something a client sent: through a
    /// <see cref="SyncCursor"/>, which the codec produces and which cannot be
    /// built without the signature having verified against the caller.</summary>
    public AnnotationReplicaCursor(SyncCursor verified)
        : this(verified.Owner, verified.Continuation)
    {
    }
}

/// <summary>
/// One page of an owner's annotation feed, under <see cref="TaskReplicaPage"/>'s
/// contract: <see cref="Cursor"/> is always the position after this page, even
/// when <see cref="Changes"/> is empty, and <see cref="HasMore"/> is false only
/// when the store has said the feed is drained — never inferred from a count.
/// </summary>
public sealed record AnnotationReplicaPage(IReadOnlyList<AnnotationChangeRecord> Changes, AnnotationReplicaCursor Cursor, bool HasMore);
