using Backlog.Infrastructure.FileSystem;
using Backlog.Modules.Brain.Abstractions;

namespace Backlog.Modules.Brain.Adapters;

/// <summary>Answers <see cref="IBrainShowHidden"/> from the device's <see cref="ShellNavigationStore"/>, key <c>brainHiddenShown</c>, as show archived does
/// (<see cref="ShowArchivedRepositories"/>; local ADR 0092 §2). <see cref="Changed"/> fires only when the choice moves, not on every write of the store.</summary>
/// <remarks>Read from the store on every access, so a pane the Router built afresh reads the choice as it was left.
/// A host that composed no store still resolves the port: the choice is then held for the life of this instance.</remarks>
public sealed class BrainShowHidden : IBrainShowHidden, IDisposable
{
    private readonly ShellNavigationStore? _store;
    private bool _held;
    private bool _last;

    public BrainShowHidden(ShellNavigationStore? store)
    {
        _store = store;
        _last = Shown;
        if (_store is not null) _store.Changed += OnStoreChanged;
    }

    public event Action? Changed;

    public bool Shown => _store?.BrainHiddenShown ?? _held;

    public void SetShown(bool shown)
    {
        if (_store is not null)
        {
            // The store announces its own save; OnStoreChanged turns that into ours.
            _store.SetBrainHiddenShown(shown);
            return;
        }

        _held = shown;
        OnStoreChanged();
    }

    public void Dispose()
    {
        if (_store is not null) _store.Changed -= OnStoreChanged;
    }

    private void OnStoreChanged()
    {
        var shown = Shown;
        if (shown == _last) return;

        _last = shown;
        Changed?.Invoke();
    }
}
