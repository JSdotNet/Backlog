using System.Text.Json.Serialization;
using Backlog.Infrastructure.Cosmos;

namespace Backlog.Modules.Sync.Api.Adapters.Cosmos.Devices;

/// <summary>
/// One registered device as it sits in the <c>devices</c> container: the domain record's fields,
/// plus the two Cosmos maintains.
/// <para>
/// <see cref="Id"/> is the partition key, unlike the replicas': the hot read,
/// <c>IDeviceRegistry.FindById</c>, finds the owner from the device id alone on every token mint.
/// Decision: local ADR 0005 §Identity
/// </para>
/// <para>
/// The camelCase policy in <see cref="ReplicaDocumentSerialization"/> makes <see cref="OwnerId"/>
/// the <c>ownerId</c> the owner-scoped queries filter on; the Cosmos-reserved names carry an explicit
/// <see cref="JsonPropertyNameAttribute"/>, so a policy change cannot unpartition the container.
/// </para>
/// <para>
/// No <c>ttl</c> and no <c>deletedAt</c>: a registration is kept until the person forgets the
/// device, and the registry is not a replica, so no offline device needs to learn of a deletion.
/// </para>
/// </summary>
internal sealed class DeviceDocument
{
    /// <summary>The device's own id, as <c>Guid.ToString("D")</c>, and the
    /// partition key. Cosmos requires the property to be called exactly
    /// <c>id</c>.</summary>
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    /// <summary>Whose device this is. Not the partition key here — see the type
    /// summary — but <c>"D"</c> format all the same, so it compares equal to the
    /// <c>ownerId</c> every other container is partitioned on.</summary>
    public string OwnerId { get; set; } = string.Empty;

    /// <summary>What a person calls it in the device list.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>SHA-256 of the registration credential, hex. The credential
    /// itself is on the device and nowhere else; a copy of this document is
    /// not a copy of the secret. Null once the device is bound to a key.</summary>
    public string? CredentialHash { get; set; }

    /// <summary>When the device first came in — first registration or pairing,
    /// the record does not distinguish.</summary>
    public DateTimeOffset RegisteredAt { get; set; }

    /// <summary>The device whose pairing code this one redeemed, <c>"D"</c>
    /// format; null for an owner's first device, and absent on a document
    /// written before the field existed.</summary>
    public string? PairedBy { get; set; }

    /// <summary>The device's P-256 public key, base64url SubjectPublicKeyInfo
    /// (local ADR 0058 §2); null, or absent on an older document, for a device
    /// still on a credential.</summary>
    public string? PublicKey { get; set; }

    /// <summary>Cosmos's own write stamp, in unix seconds. Read-only and set by
    /// the store; mapped so it round-trips rather than being dropped.</summary>
    [JsonPropertyName("_ts")]
    public long Timestamp { get; set; }

    /// <summary>Cosmos's version tag. A device is written on registration and
    /// replaced once at most, when it binds a key in place of its credential;
    /// that replace is conditional on this tag, so of two bindings racing on one
    /// device only the first lands.</summary>
    [JsonPropertyName("_etag")]
    public string? ETag { get; set; }
}
