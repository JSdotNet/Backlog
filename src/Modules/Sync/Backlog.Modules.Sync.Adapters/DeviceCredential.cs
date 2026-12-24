using System.Text.Json.Serialization;

namespace Backlog.Modules.Sync.Adapters;

/// <summary>
/// What this device is, from its own point of view: who it belongs to, which
/// device it is, what it calls itself, and — for a device still on one — the
/// long-lived secret it trades for a short-lived token.
/// <para>
/// <paramref name="Credential"/> is written straight into an <see cref="IDeviceCredentialStore"/>
/// and never anywhere else; it is null for a device bound to its <see cref="IDeviceKey"/>.
/// </para>
/// </summary>
/// <remarks>Term: .devbook/domain/sync/domain.md#registration-credential; local ADR 0093 §16</remarks>
public sealed record DeviceCredential(Guid OwnerId, Guid DeviceId, string DeviceName, string? Credential)
{
    /// <summary>Whether this device proves itself with its key rather than a secret.</summary>
    [JsonIgnore]
    public bool IsKeyBound => Credential is null;

    /// <summary>Whether a record read back from a store is one this device can use:
    /// a device id, and either no secret or a non-blank one.</summary>
    internal bool IsUsable => DeviceId != Guid.Empty && (Credential is null || !string.IsNullOrWhiteSpace(Credential));
}
