using System.Runtime.CompilerServices;

using Backlog.Modules.Events.Adapters.AzureMaps;
using Backlog.Modules.Events.Abstractions;

// The component's published namespace, not the folder's: see the note at the top
// of Settings.razor for why the two must differ.
namespace Backlog.Desktop.UI.Shell;

/// <summary>
/// The pass the Azure Maps key's first save starts over the addresses saved before it, at
/// most one at a time: a first save made while it runs joins it.
/// <para>
/// One per key store rather than a registered service, so every window reaches the same pass
/// and a host or test with its own store gets its own; held weakly, it goes with the store.
/// </para>
/// </summary>
/// <remarks>Term: .devbook/domain/events/domain.md#address-lookup; local ADR 0101 §10</remarks>
public sealed class KeyFirstAddressPass
{
    private static readonly ConditionalWeakTable<AzureMapsSettingsStore, KeyFirstAddressPass> PerStore = new();

    private readonly Lock _gate = new();

    private Task<AddressLookupPassDto>? _pass;

    private KeyFirstAddressPass()
    {
    }

    /// <summary>The pass of the app that keeps its key in <paramref name="store"/>.</summary>
    public static KeyFirstAddressPass For(AzureMapsSettingsStore store) => PerStore.GetValue(store, _ => new KeyFirstAddressPass());

    /// <summary>The pass still running, or null when none is.</summary>
    public Task<AddressLookupPassDto>? Running
    {
        get
        {
            lock (_gate)
            {
                return _pass is { IsCompleted: false } running ? running : null;
            }
        }
    }

    /// <summary>
    /// The running pass when there is one; otherwise <paramref name="pass"/>, started off the
    /// caller's thread so the save that asked does not wait on the geocoder.
    /// </summary>
    public Task<AddressLookupPassDto> Start(Func<Task<AddressLookupPassDto>> pass)
    {
        ArgumentNullException.ThrowIfNull(pass);

        lock (_gate)
        {
            if (_pass is { IsCompleted: false } running) return running;

            _pass = Task.Run(pass);
            return _pass;
        }
    }
}
