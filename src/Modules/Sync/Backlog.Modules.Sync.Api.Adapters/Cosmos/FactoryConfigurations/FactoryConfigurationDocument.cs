using System.Text.Json.Serialization;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects;

namespace Backlog.Modules.Sync.Api.Adapters.Cosmos.FactoryConfigurations;

/// <summary>
/// One repository's factory record as it sits in the <c>factoryConfigurations</c>
/// container: the wire payload — the alias, the kind and every version as it was
/// sent — plus what the service adds and what Cosmos maintains.
/// <see cref="DevbookSubjects.DevbookSubjectDocument"/>'s envelope, without a
/// tombstone or a TTL, because a factory record is never deleted (local ADR 0079 §1).
/// <para>
/// <see cref="OwnerId"/> is the partition key; the container is created on
/// <c>/ownerId</c> in both the AppHost and <c>infra/sync/main.bicep</c>. The
/// Cosmos-reserved names carry an explicit <see cref="JsonPropertyNameAttribute"/>
/// so a naming-policy change cannot silently unpartition the container.
/// </para>
/// </summary>
internal sealed class FactoryConfigurationDocument
{
    /// <summary>The record's own id, as <c>Guid.ToString("D")</c> — derived from
    /// the alias and the kind on the device, so every device's copy of one
    /// repository's record is this one document.</summary>
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    /// <summary>Whose record this is, and the partition key.</summary>
    public string OwnerId { get; set; } = string.Empty;

    /// <summary>Which of the owner's devices wrote this version.</summary>
    public string DeviceId { get; set; } = string.Empty;

    /// <summary>When the writing device says it changed — a device's clock, not
    /// the store's — and what <c>FactoryConfigurationChangePrecedence</c>
    /// compares.</summary>
    public DateTimeOffset UpdatedAt { get; set; }

    /// <summary>The record itself, stored whole: its versions are kept as they
    /// came, each configuration as the JSON text it was sent as.</summary>
    public FactoryConfigurationPayload? Configuration { get; set; }

    /// <summary>Cosmos's own write stamp, in unix seconds.</summary>
    [JsonPropertyName("_ts")]
    public long Timestamp { get; set; }

    /// <summary>Cosmos's version tag, mapped so it round-trips; the write path
    /// reads it off the response for its compare-and-write.</summary>
    [JsonPropertyName("_etag")]
    public string? ETag { get; set; }
}
