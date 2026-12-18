namespace Backlog.Modules.Sync.DomainModels;

/// <summary>
/// An owner and a store continuation verified to belong together: what <c>ISyncCursorCodec</c>
/// mints, and hands back after checking a cursor against the caller. No port accepts it: each feed
/// builds its own type from one, such as <see cref="TaskReplicaCursor"/>, so the compiler catches
/// a continuation handed to the wrong feed.
/// </summary>
/// <remarks>Term: .devbook/domain/sync/domain.md#synccursor</remarks>
/// <remarks>Rule: .devbook/domain/sync/domain.invariants.md#invariant-a-cursor-carries-its-owner</remarks>
public readonly record struct SyncCursor(OwnerId Owner, string Continuation);
