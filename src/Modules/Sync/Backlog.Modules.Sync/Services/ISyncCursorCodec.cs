using Backlog.Modules.Sync.DomainModels;

namespace Backlog.Modules.Sync.Services;

/// <summary>
/// Turns a store continuation into a cursor a client may hold, and back again, refusing anything it
/// did not mint and anything minted for another owner. Implemented in the host, where the signing
/// key belongs. One codec serves every feed, so the signature, key derivation and failure codes
/// cannot drift apart.
/// </summary>
/// <remarks>Term: .devbook/domain/sync/domain.md#synccursor</remarks>
/// <remarks>Rule: .devbook/domain/sync/domain.invariants.md#invariant-a-cursor-carries-its-owner</remarks>
public interface ISyncCursorCodec
{
    /// <summary>Wraps a store continuation for <paramref name="owner"/> in a
    /// signed, opaque string. What comes back is safe to hand a client, because
    /// changing any part of it invalidates it.</summary>
    string Mint(OwnerId owner, string continuation);

    /// <summary>
    /// Unwraps a cursor, or says why not. Two distinct failures, and they are
    /// deliberately not merged: a caller holding something that is not a cursor of
    /// ours, published as <c>sync.cursor_malformed</c>, and a caller holding a real
    /// cursor belonging to somebody else, published as <c>sync.cursor_not_yours</c>.
    /// The second is attributable and must be loud. A refusal a rule makes carries
    /// the rule id; the edge maps it to the published code (local ADR 0079 §3).
    /// </summary>
    Result<SyncCursor> Verify(string cursor, OwnerId caller);
}
