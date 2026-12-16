using Backlog.Modules.Sync.Abstractions.DataTransferObjects;

namespace Backlog.Modules.Sync.DomainModels;

/// <summary>
/// A verified position in one owner's session feed.
/// <para>
/// No string overload on the port: it would give the owner check a bypass, and the
/// bypass would be the shorter call.
/// </para>
/// </summary>
/// <remarks>Term: .devbook/domain/sync/domain.md#replica-cursor</remarks>
public readonly record struct SessionReplicaCursor(OwnerId Owner, string Continuation)
{
    /// <summary>The only way to get one from something a client sent: through a
    /// <see cref="SyncCursor"/>, which the codec produces and which cannot be
    /// built without the signature having verified against the caller.</summary>
    public SessionReplicaCursor(SyncCursor verified)
        : this(verified.Owner, verified.Continuation)
    {
    }
}

/// <summary>
/// One page of an owner's session feed.
/// <para>
/// <see cref="Cursor"/> is always the position after this page, even when
/// <see cref="Sessions"/> is empty. <see cref="HasMore"/> is false only when the store
/// has said the feed is drained, never inferred from a count: Cosmos returns short pages
/// near its response size ceiling.
/// </para>
/// </summary>
public sealed record SessionReplicaPage(
    IReadOnlyList<SessionRecordEntry> Sessions,
    SessionReplicaCursor Cursor,
    bool HasMore);
