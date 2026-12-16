using System.Text.Json.Serialization;

namespace Backlog.Modules.Sync.Api.Adapters.Cosmos.PairingCodes;

/// <summary>
/// One live pairing code as it sits in the <c>pairingCodes</c> container: the domain record's five
/// fields, the <c>ttl</c> that reaps it, and the two Cosmos maintains.
/// <para>
/// <see cref="Id"/> is the partition key and the code hash: the plaintext is never stored, so the
/// hash is the whole address and every operation is a point read or a conditional replace.
/// </para>
/// <para>
/// <see cref="ETag"/> conditions the burn: of two devices racing on one code, the second replace
/// fails its precondition, so <c>TryBurn</c>'s false means "somebody else got there first".
/// </para>
/// <para>
/// <see cref="Ttl"/> is the window plus a grace, so the handler's expiry check — the authoritative
/// one, since reaping is lazy and the emulator does none — still finds the document and can answer
/// "expired" rather than "not found".
/// </para>
/// </summary>
internal sealed class PairingCodeDocument
{
    /// <summary>SHA-256 of the normalized code, hex, and the partition key.
    /// Cosmos requires the property to be called exactly <c>id</c>.</summary>
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    /// <summary>The owner a redeeming device joins. <c>"D"</c> format, like
    /// every other owner id in the account.</summary>
    public string OwnerId { get; set; } = string.Empty;

    /// <summary>Which already-paired device read the code out.</summary>
    public string IssuedBy { get; set; } = string.Empty;

    /// <summary>When the window closes. The handler compares against this; the
    /// <see cref="Ttl"/> beside it is derived from it and is only what tidies
    /// up afterwards.</summary>
    public DateTimeOffset ExpiresAt { get; set; }

    /// <summary>Set once, by the redemption that consumed the code. Written as
    /// <c>false</c> rather than omitted — it is the value the burn's read
    /// checks, and an absent property would read as "not redeemed" only by
    /// accident of a default.</summary>
    public bool Redeemed { get; set; }

    /// <summary>Seconds until Cosmos removes this document. Always present on a
    /// code; the container's <c>defaultTtl</c> is -1, which turns the feature
    /// on and expires nothing unless its own document asks to.</summary>
    [JsonPropertyName("ttl")]
    public int? Ttl { get; set; }

    /// <summary>Cosmos's own write stamp, in unix seconds. Read-only; mapped so
    /// it round-trips rather than being dropped.</summary>
    [JsonPropertyName("_ts")]
    public long Timestamp { get; set; }

    /// <summary>Cosmos's version tag, and the precondition the burn is
    /// conditioned on — see the type summary.</summary>
    [JsonPropertyName("_etag")]
    public string? ETag { get; set; }
}
