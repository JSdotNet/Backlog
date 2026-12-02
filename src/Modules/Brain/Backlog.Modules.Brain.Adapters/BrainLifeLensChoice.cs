using Backlog.Infrastructure.FileSystem;
using Backlog.Modules.Brain.Abstractions;

namespace Backlog.Modules.Brain.Adapters;

/// <summary>
/// Answers the Brain's <see cref="IBrainLifeLensChoice"/> from the device's
/// <see cref="ShellNavigationStore"/>, under its <c>brainLifeLens</c> key: per
/// device and never synced, never in the Brain folder (local ADR 0076 §1), on the
/// footing of Show hidden (<see cref="BrainShowHidden"/>).
/// <para>
/// Read from the store on every access, so a pane the Router built afresh reads
/// the lens as it was left; <see cref="Changed"/> fires only when the lens moves.
/// A host that composed no store still resolves the port: the lens is then held
/// for the life of this instance.
/// </para>
/// </summary>
public sealed class BrainLifeLensChoice : IBrainLifeLensChoice, IDisposable
{
    private readonly ShellNavigationStore? _store;
    private BrainLifeLens _held;
    private BrainLifeLens _last;

    public BrainLifeLensChoice(ShellNavigationStore? store)
    {
        _store = store;
        _last = Lens;
        if (_store is not null) _store.Changed += OnStoreChanged;
    }

    public event Action? Changed;

    public BrainLifeLens Lens => _store is null ? _held : BrainLifeLenses.Parse(_store.BrainLifeLens);

    public void SetLens(BrainLifeLens lens)
    {
        if (_store is not null)
        {
            // The store announces its own save; OnStoreChanged turns that into ours.
            _store.SetBrainLifeLens(lens.Life());
            return;
        }

        _held = lens;
        OnStoreChanged();
    }

    public void Dispose()
    {
        if (_store is not null) _store.Changed -= OnStoreChanged;
    }

    private void OnStoreChanged()
    {
        // The store saves from any window's thread: one announcement per move.
        lock (_gate)
        {
            var lens = Lens;
            if (lens == _last) return;

            _last = lens;
        }

        Changed?.Invoke();
    }

    private readonly Lock _gate = new();
}
