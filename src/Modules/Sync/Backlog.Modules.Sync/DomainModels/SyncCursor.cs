namespace Backlog.Modules.Sync.DomainModels;

/// <summary>
/// An owner and a store continuation that have been verified to belong
/// together — what <c>ISyncCursorCodec</c> mints and what it hands back after
/// checking a cursor against the caller.
/// <para>
/// One check for every feed, and deliberately not the type the ports accept:
/// <see cref="TaskReplicaCursor"/> and <see cref="SessionReplicaCursor"/> are each built
/// from one, so the compiler catches a continuation handed to the wrong feed.
/// </para>
/// </summary>
/// <remarks>Term: .devbook/domain/sync/domain.md#synccursor; rule: .devbook/domain/sync/domain.invariants.md#invariant-a-cursor-carries-its-owner</remarks>
public readonly record struct SyncCursor(OwnerId Owner, string Continuation);
