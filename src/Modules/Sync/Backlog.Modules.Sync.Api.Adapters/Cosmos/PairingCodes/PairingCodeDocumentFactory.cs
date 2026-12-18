using Backlog.Infrastructure.Cosmos;
using Backlog.Modules.Sync.DomainModels;

namespace Backlog.Modules.Sync.Api.Adapters.Cosmos.PairingCodes;

/// <summary>
/// Between the domain record and the stored document, in both directions.
/// <para>
/// Separate from <see cref="CosmosPairingCodeStore"/> so the mapping can be
/// tested without a store: the two things that are easy to get silently wrong
/// here are the spelling of the partition key and the TTL rule, and neither
/// needs an emulator to pin.
/// </para>
/// </summary>
internal static class PairingCodeDocumentFactory
{
    /// <summary>
    /// How long past its own expiry a code document is kept before Cosmos reaps it, in seconds: ten
    /// minutes, the length of the window.
    /// <para>
    /// The grace is for the person: a code typed just after its window closed is answered "that code
    /// has expired" rather than "not one this service issued", which reads like a typo. The handler's
    /// <c>HasExpired</c> decides; the TTL only tidies up.
    /// </para>
    /// </summary>
    public const int ReapGraceSeconds = 600;

    /// <summary>
    /// The document to write for one issued code, with its <c>ttl</c> computed from
    /// <paramref name="now"/>: seconds until the code expires, plus the grace.
    /// <para>
    /// Floored at the grace alone, because Cosmos reads a non-positive <c>ttl</c> as "expire on write"
    /// and a code that vanished at issue would report as never issued. The emulator honours no TTL,
    /// so the tests pin only the property and its number.
    /// </para>
    /// </summary>
    public static PairingCodeDocument From(PairingCode code, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(code);

        var untilExpiry = (int)Math.Ceiling((code.ExpiresAt - now).TotalSeconds);

        return new PairingCodeDocument
        {
            Id = code.CodeHash,
            OwnerId = ReplicaDocumentSerialization.Key(code.OwnerId.Value),
            IssuedBy = ReplicaDocumentSerialization.Key(code.IssuedBy.Value),
            ExpiresAt = code.ExpiresAt,
            Redeemed = code.Redeemed,
            Ttl = Math.Max(untilExpiry, 0) + ReapGraceSeconds,
        };
    }

    /// <summary>
    /// The record to hand back for one stored document, or null for a document
    /// whose owner or issuer is not a GUID — not one this service wrote, and
    /// answered as "no such code" rather than thrown through the handler.
    /// </summary>
    public static PairingCode? ToPairingCode(PairingCodeDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        if (!Guid.TryParse(document.OwnerId, out var ownerId) || !Guid.TryParse(document.IssuedBy, out var issuedBy))
        {
            return null;
        }

        return new PairingCode(
            document.Id,
            new OwnerId(ownerId),
            new DeviceId(issuedBy),
            document.ExpiresAt,
            document.Redeemed);
    }
}
