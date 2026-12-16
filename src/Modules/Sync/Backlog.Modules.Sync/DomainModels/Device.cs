using Backlog.SharedKernel.Domain;

namespace Backlog.Modules.Sync.DomainModels;

/// <summary>
/// One registered machine, proving itself by the registration credential behind
/// <paramref name="CredentialHash"/> or the key behind <paramref name="PublicKey"/>;
/// neither is a secret here.
/// </summary>
/// <remarks>Term: .devbook/domain/sync/domain.md#device; rule: .devbook/domain/sync/domain.invariants.md#invariant-a-device-holds-a-key-or-a-credential-never-both</remarks>
/// <param name="Id">This device.</param>
/// <param name="OwnerId">Whose data it may see.</param>
/// <param name="Name">What a person calls it in a device list.</param>
/// <param name="CredentialHash">SHA-256 of the registration credential, hex; null
/// for a device bound to a key.</param>
/// <param name="RegisteredAt">When it first came in — first registration or
/// pairing, the record does not distinguish.</param>
/// <param name="PairedBy">The device that issued the pairing code this one redeemed;
/// null for the first device of an owner, and for a device registered without one.
/// What lets the issuing desktop ask whether to keep the device.</param>
/// <param name="PublicKey">The device's P-256 public key, base64url SubjectPublicKeyInfo;
/// null for a device still on a credential.</param>
public sealed record Device(
    DeviceId Id,
    OwnerId OwnerId,
    string Name,
    string? CredentialHash,
    DateTimeOffset RegisteredAt,
    DeviceId? PairedBy = null,
    string? PublicKey = null) : IAggregateRoot
{
    /// <summary>Whether the device proves itself by signing rather than by its
    /// credential. A key-bound device's credential path is closed.</summary>
    public bool IsKeyBound => PublicKey is not null;
}
