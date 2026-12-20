namespace Backlog.Modules.Sync.Abstractions.Services;

/// <summary>
/// Which device id the sync service issued this installation at pairing (local ADR 0085 §11). The
/// service stamps every record a device pushes with that id, so an owner that keeps the pulled
/// records — the Sessions context's replicated sources — reads it to tell this machine's own
/// records from the other machines'. Sync answers it over the device's registration.
/// </summary>
public interface IThisDevice
{
    /// <summary>The id this device was registered under, or null while it is not paired.</summary>
    Guid? DeviceId { get; }
}
