using Backlog.Modules.DevPc.Abstractions;

namespace Backlog.Modules.DevPc.Adapters.ToolList;

/// <summary>
/// Backlog's tools service: the one it wraps, with the list itself read-only, because the list is
/// changed in Dev PCs and only one app writes it (local ADR 0103, Consequences). Creating, adding, removing
/// and importing are refused with <see cref="Reason"/>; updates, installs, switching an entry on or
/// off on this PC, ticking a manual row and clearing the cache still go through.
/// </summary>
public sealed class ListChangedInDevPcsToolService : IDevToolService
{
    /// <summary>What the pane says above the list, and what a refused edit answers.</summary>
    public const string Reason = "This list is changed in Dev PCs. Open Dev PCs to add, edit or remove an entry.";

    private readonly IDevToolService _inner;

    public ListChangedInDevPcsToolService(IDevToolService inner)
    {
        ArgumentNullException.ThrowIfNull(inner);
        _inner = inner;
    }

    public event Action? Changed
    {
        add => _inner.Changed += value;
        remove => _inner.Changed -= value;
    }

    public async Task<DevToolCatalog> ListAsync(CancellationToken ct = default)
    {
        var catalog = await _inner.ListAsync(ct).ConfigureAwait(false);

        return catalog with { CanEditCatalog = false, ReadOnlyReason = Reason };
    }

    public Task<DevToolActionResult> UpdateAsync(string key, CancellationToken ct = default) =>
        _inner.UpdateAsync(key, ct);

    public Task<DevToolActionResult> UpdateAllAsync(CancellationToken ct = default) =>
        _inner.UpdateAllAsync(ct);

    public Task<DevToolActionResult> UpdateAllWithProgressAsync(IProgress<DevToolRunProgress>? progress, CancellationToken ct = default) =>
        _inner.UpdateAllWithProgressAsync(progress, ct);

    public Task<DevToolActionResult> EnableAsync(string key, CancellationToken ct = default) =>
        _inner.EnableAsync(key, ct);

    public Task<DevToolActionResult> DisableAsync(string key, CancellationToken ct = default) =>
        _inner.DisableAsync(key, ct);

    public Task<DevToolActionResult> AcknowledgeAsync(string key, bool acknowledged, CancellationToken ct = default) =>
        _inner.AcknowledgeAsync(key, acknowledged, ct);

    public Task<DevToolActionResult> CreateCatalogAsync(CancellationToken ct = default) => Refused();

    public Task<DevToolActionResult> CreateCatalogFromMachineAsync(CancellationToken ct = default) => Refused();

    public Task<DevToolActionResult> AddAsync(DevToolDraft draft, CancellationToken ct = default) => Refused();

    public Task<DevToolActionResult> RemoveAsync(string key, CancellationToken ct = default) => Refused();

    public Task<DevToolActionResult> ImportAsync(string json, CancellationToken ct = default) => Refused();

    public Task<DevToolActionResult> RemoveCachedVersionAsync(string key, string version, CancellationToken ct = default) =>
        _inner.RemoveCachedVersionAsync(key, version, ct);

    public Task<DevToolActionResult> RemoveStaleCacheAsync(CancellationToken ct = default) =>
        _inner.RemoveStaleCacheAsync(ct);

    public Task<DevToolLastRun?> ReadLastRunAsync(CancellationToken ct = default) =>
        _inner.ReadLastRunAsync(ct);

    public Task SaveLastRunAsync(DevToolLastRun run, CancellationToken ct = default) =>
        _inner.SaveLastRunAsync(run, ct);

    private static Task<DevToolActionResult> Refused() => Task.FromResult(DevToolActionResult.Failed(Reason));
}
