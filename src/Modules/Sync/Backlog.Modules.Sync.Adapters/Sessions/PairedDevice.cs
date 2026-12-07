using Backlog.Modules.Sync.Abstractions.Services;

namespace Backlog.Modules.Sync.Adapters.Sessions;

/// <summary>
/// The device id this installation was registered under, read off the registration on every
/// ask, so a device that pairs or forgets its pairing while the app runs is answered as it is
/// now. No credential store composed reads as not paired.
/// </summary>
internal sealed class PairedDevice(IDeviceCredentialStore? credentials) : IPairedDevice
{
    public Guid? DeviceId => credentials?.Current?.DeviceId;
}
