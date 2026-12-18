namespace Backlog.SharedKernel;

/// <summary>
/// Which machine this installation is, as a fact that survives being renamed.
/// </summary>
/// <remarks>Term: .devbook/domain/work/domain.md#device</remarks>
/// <param name="Id">Minted once, on the first start that finds none; it outlives every
/// name the machine is given.</param>
/// <param name="Name">What the OS calls the machine now, refreshed on every start; a
/// display name, not the identity.</param>
public sealed record DeviceIdentity(Guid Id, string Name);

/// <summary>
/// PORT — the identity of the machine the app is running on. In the kernel because
/// several contexts ask and none owns the answer. Read once when the host composes the
/// adapter, with no refresh: a machine is not renamed mid-session.
/// </summary>
/// <remarks>Term: .devbook/domain/work/domain.md#device</remarks>
public interface IDeviceIdentitySource
{
    /// <summary>This machine, as of when the host composed the adapter.</summary>
    DeviceIdentity Current { get; }
}
