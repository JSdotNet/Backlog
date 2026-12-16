using Backlog.Modules.Sync.Adapters;
using Backlog.SharedKernel;

namespace Backlog.Modules.Sync.UI;

/// <summary>
/// The Devices page's value in the settings menu: <see cref="Paired"/> or
/// <see cref="NotPaired"/> — the state the page's headline says in a sentence.
/// </summary>
/// <remarks>
/// <para>
/// Paired while the device holds a credential the service has not rejected and a key this
/// machine can use. Passes through the credential store's and the token provider's events,
/// so every change moves the badge. A host that keeps no credential draws no badge.
/// </para>
/// </remarks>
public sealed class DevicePairingBadgeSource(
    IDeviceCredentialStore? credentials = null,
    SyncTokenProvider? tokens = null) : ISettingsBadgeSource
{
    /// <summary>The badge of a device that holds a credential the service accepts.</summary>
    public const string Paired = "Paired";

    /// <summary>The badge of a device with no credential, or one the service refused.</summary>
    public const string NotPaired = "Not paired";

    public string? Badge => credentials is null
        ? null
        : credentials.Current is not null && tokens?.CredentialRejected != true && tokens?.KeyUnavailable != true ? Paired : NotPaired;

    public event Action? Changed
    {
        add
        {
            if (credentials is not null) credentials.Changed += value;
            if (tokens is null) return;

            tokens.CredentialRejectedChanged += value;
            tokens.KeyUnavailableChanged += value;
        }
        remove
        {
            if (credentials is not null) credentials.Changed -= value;
            if (tokens is null) return;

            tokens.CredentialRejectedChanged -= value;
            tokens.KeyUnavailableChanged -= value;
        }
    }
}
