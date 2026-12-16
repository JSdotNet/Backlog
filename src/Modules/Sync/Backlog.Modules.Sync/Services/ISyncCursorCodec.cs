using Backlog.Modules.Sync.DomainModels;

namespace Backlog.Modules.Sync.Services;

/// <summary>
/// Turns a store continuation into a cursor a client may hold, and back again —
/// refusing anything it did not mint and anything minted for somebody else.
/// Rule: .devbook/domain/sync/domain.invariants.md#invariant-a-cursor-carries-its-owner
/// Term: .devbook/domain/sync/domain.md#synccursor
/// <para>
/// The port lives in the module and the implementation in the host, as
/// <see cref="IDeviceTokenIssuer"/> does: the signing key belongs with the host.
/// </para>
/// <para>
/// One codec for every feed, dealing in <see cref="SyncCursor"/>: a codec per feed would be a
/// second place for the signature, key derivation and failure codes to drift silently.
/// </para>
/// </summary>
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
