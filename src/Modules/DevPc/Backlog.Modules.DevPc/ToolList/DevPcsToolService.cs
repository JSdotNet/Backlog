using Backlog.Modules.DevPc.Contracts;

namespace Backlog.Modules.DevPc.ToolList;

/// <summary>
/// The Dev PCs app's tools service: the list its settings name, read by <see cref="IToolListReader"/>,
/// answered by the tools service the host builds over that file. A list that is not from a checkout
/// cannot be created, added to, removed from or imported into (local ADR 0103 §4); this PC's own
/// choices and runs are unaffected.
/// </summary>
public sealed class DevPcsToolService : IDevToolService, IDevPcsToolList, IDisposable
{
    /// <summary>What a refused edit of a list read from GitHub says.</summary>
    public const string ReadOnlyMessage =
        "This list is read from GitHub, so it cannot be edited here. Choose a checkout in Settings to edit it.";

    /// <summary>What a refused change of a plugin row says while the list runs the AI tools script as a step.</summary>
    public const string PluginsByScriptMessage =
        "The plugins are installed and updated by the AI tools step of your list, so they cannot be changed here.";

    /// <summary>What a refused edit of the kept copy says: the checkout or GitHub could not be read.</summary>
    public const string CopyMessage =
        "This is the copy kept on this PC, so it cannot be edited. Edit the list once its checkout can be read again.";

    private readonly IDevPcsSettingsStore _settings;
    private readonly IToolListReader _reader;
    private readonly Func<string, IDevToolService> _serviceFor;
    private readonly SemaphoreSlim _reloading = new(1, 1);

    private IDevToolService? _inner;
    private string? _innerPath;

    // Whether the last listing left the plugin rows to the AI tools script; null before the first one.
    private bool? _pluginsByScript;

    /// <param name="settings">Where the list comes from.</param>
    /// <param name="reader">What reads it.</param>
    /// <param name="serviceFor">Builds the tools service over a list file: the CLI-running one in the
    /// app, the catalog-only one in the harness.</param>
    public DevPcsToolService(IDevPcsSettingsStore settings, IToolListReader reader, Func<string, IDevToolService> serviceFor)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(serviceFor);

        _settings = settings;
        _reader = reader;
        _serviceFor = serviceFor;
    }

    public ToolListReading? Current { get; private set; }

    public event Action? Reloaded;

    public event Action? Changed;

    public Task<ToolListReading> ReloadAsync(CancellationToken ct = default) => ReadAsync(again: true, ct);

    /// <summary>The list open now, read first when nothing has read it yet. The answer may be that there is none:
    /// <see cref="ToolListReading.Found"/>.</summary>
    public async Task<ToolListReading> OpenListAsync(CancellationToken ct = default) =>
        Current ?? await ReadAsync(again: false, ct).ConfigureAwait(false);

    private async Task<ToolListReading> ReadAsync(bool again, CancellationToken ct)
    {
        ToolListReading reading;

        await _reloading.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            // Another caller may have read it while this one waited.
            if (!again && Current is { } open) return open;

            reading = await _reader.ReadAsync(_settings.Load(), ct).ConfigureAwait(false);

            if (!string.Equals(reading.CatalogPath, _innerPath, StringComparison.OrdinalIgnoreCase))
            {
                if (_inner is not null) _inner.Changed -= OnInnerChanged;

                _inner = reading.CatalogPath is { } path ? _serviceFor(path) : null;
                _innerPath = reading.CatalogPath;

                if (_inner is not null) _inner.Changed += OnInnerChanged;
            }

            Current = reading;
            _pluginsByScript = null;
        }
        finally
        {
            _reloading.Release();
        }

        Reloaded?.Invoke();
        Changed?.Invoke();

        return reading;
    }

    public async Task<DevToolCatalog> ListAsync(CancellationToken ct = default)
    {
        var (inner, reading) = await OpenAsync(ct).ConfigureAwait(false);

        var listed = await ListAsync(inner, reading, ct).ConfigureAwait(false);
        if (inner is not null) _pluginsByScript = listed.Tools.Any(tool => tool.ManagedByScript is not null);

        return listed;
    }

    public async Task<DevToolCatalog> PeekAsync(CancellationToken ct = default)
    {
        var (_, reading) = await OpenAsync(ct).ConfigureAwait(false);

        // A service of its own: the stamp a write is held to is kept per service, set by its listing.
        return await ListAsync(reading.CatalogPath is { } path ? _serviceFor(path) : null, reading, ct).ConfigureAwait(false);
    }

    private static async Task<DevToolCatalog> ListAsync(IDevToolService? inner, ToolListReading reading, CancellationToken ct)
    {
        if (inner is null) return new DevToolCatalog([], reading.Message, CatalogExists: false, CatalogPath: string.Empty, CanEditCatalog: false);

        var catalog = await inner.ListAsync(ct).ConfigureAwait(false);
        if (!reading.Found && !catalog.CatalogExists) catalog = catalog with { Message = reading.Message };

        return LeavePluginsToScript(catalog with { CanEditCatalog = catalog.CanEditCatalog && reading.CanEdit });
    }

    public Task<DevToolActionResult> UpdateAsync(string key, CancellationToken ct = default) =>
        PluginAsync(key, () => ForwardAsync(service => service.UpdateAsync(key, ct), ct), ct);

    public Task<DevToolActionResult> UpdateAllAsync(CancellationToken ct = default) =>
        UpdateAllWithProgressAsync(progress: null, ct);

    /// <summary>Forwards "Update all", unless the list runs the AI tools script as a step: then the sweep
    /// runs here over the listing with the plugin rows left to that script.</summary>
    public async Task<DevToolActionResult> UpdateAllWithProgressAsync(IProgress<DevToolRunProgress>? progress, CancellationToken ct = default)
    {
        var (inner, reading) = await OpenAsync(ct).ConfigureAwait(false);
        if (inner is null) return DevToolActionResult.Failed(reading.Message);

        if (!await PluginsByScriptAsync(ct).ConfigureAwait(false))
        {
            return await inner.UpdateAllWithProgressAsync(progress, ct).ConfigureAwait(false);
        }

        var catalog = await ListAsync(ct).ConfigureAwait(false);

        return await DevToolUpdateAll.RunAsync(catalog, (key, token) => inner.UpdateAsync(key, token), progress, ct).ConfigureAwait(false);
    }

    public Task<DevToolActionResult> EnableAsync(string key, CancellationToken ct = default) =>
        PluginAsync(key, () => ForwardAsync(service => service.EnableAsync(key, ct), ct), ct);

    public Task<DevToolActionResult> DisableAsync(string key, CancellationToken ct = default) =>
        PluginAsync(key, () => ForwardAsync(service => service.DisableAsync(key, ct), ct), ct);

    /// <summary>Forwarded for a plugin row too: this changes this PC's choices, not what is installed.</summary>
    public async Task<DevToolActionResult> FollowListAsync(string key, CancellationToken ct = default)
    {
        var result = await ForwardAsync(service => service.FollowListAsync(key, ct), ct).ConfigureAwait(false);

        // The row may be the AI tools step itself, and Settings lists nothing after this.
        _pluginsByScript = null;

        return result;
    }

    public Task<DevToolActionResult> AcknowledgeAsync(string key, bool acknowledged, CancellationToken ct = default) =>
        ForwardAsync(service => service.AcknowledgeAsync(key, acknowledged, ct), ct);

    public Task<DevToolActionResult> CreateCatalogAsync(CancellationToken ct = default) =>
        EditAsync(service => service.CreateCatalogAsync(ct), ct);

    public Task<DevToolActionResult> CreateCatalogFromMachineAsync(CancellationToken ct = default) =>
        EditAsync(service => service.CreateCatalogFromMachineAsync(ct), ct);

    public Task<DevToolActionResult> AddAsync(DevToolDraft draft, CancellationToken ct = default) =>
        EditAsync(service => service.AddAsync(draft, ct), ct);

    public Task<DevToolActionResult> RemoveAsync(string key, CancellationToken ct = default) =>
        PluginAsync(key, () => EditAsync(service => service.RemoveAsync(key, ct), ct), ct);

    public Task<DevToolActionResult> ImportAsync(string json, CancellationToken ct = default) =>
        EditAsync(service => service.ImportAsync(json, ct), ct);

    public Task<DevToolActionResult> RemoveCachedVersionAsync(string key, string version, CancellationToken ct = default) =>
        ForwardAsync(service => service.RemoveCachedVersionAsync(key, version, ct), ct);

    public Task<DevToolActionResult> RemoveStaleCacheAsync(CancellationToken ct = default) =>
        ForwardAsync(service => service.RemoveStaleCacheAsync(ct), ct);

    public async Task<DevToolLastRun?> ReadLastRunAsync(CancellationToken ct = default)
    {
        var (inner, _) = await OpenAsync(ct).ConfigureAwait(false);

        return inner is null ? null : await inner.ReadLastRunAsync(ct).ConfigureAwait(false);
    }

    public async Task SaveLastRunAsync(DevToolLastRun run, CancellationToken ct = default)
    {
        var (inner, _) = await OpenAsync(ct).ConfigureAwait(false);

        if (inner is not null) await inner.SaveLastRunAsync(run, ct).ConfigureAwait(false);
    }

    public void Dispose()
    {
        if (_inner is not null) _inner.Changed -= OnInnerChanged;
        _reloading.Dispose();
    }

    private async Task<(IDevToolService? Inner, ToolListReading Reading)> OpenAsync(CancellationToken ct)
    {
        var reading = await OpenListAsync(ct).ConfigureAwait(false);

        return (_inner, reading);
    }

    private async Task<DevToolActionResult> ForwardAsync(Func<IDevToolService, Task<DevToolActionResult>> act, CancellationToken ct)
    {
        var (inner, reading) = await OpenAsync(ct).ConfigureAwait(false);

        return inner is null ? DevToolActionResult.Failed(reading.Message) : await act(inner).ConfigureAwait(false);
    }

    /// <summary>Forwards an edit of the list when it may be edited. Where there was no list, it is read again
    /// after the edit, so a list just made, here or meanwhile by another, opens as the checkout's own.</summary>
    private async Task<DevToolActionResult> EditAsync(Func<IDevToolService, Task<DevToolActionResult>> act, CancellationToken ct)
    {
        var (_, reading) = await OpenAsync(ct).ConfigureAwait(false);

        if (!reading.CanEdit)
        {
            return DevToolActionResult.Failed(reading.Origin switch
            {
                ToolListOrigin.GitHub => ReadOnlyMessage,
                ToolListOrigin.None => reading.Message,
                _ => CopyMessage
            });
        }

        var result = await ForwardAsync(act, ct).ConfigureAwait(false);
        if (!reading.Found) await ReloadAsync(ct).ConfigureAwait(false);

        return result;
    }

    /// <summary>
    /// The listing with each plugin row read-only while the list holds an enabled step that runs the AI
    /// tools script: no Install or Update, and the script named as what manages it.
    /// </summary>
    /// <remarks>Feature: .devbook/domain/dev-pc-management/features.md#script-steps</remarks>
    internal static DevToolCatalog LeavePluginsToScript(DevToolCatalog catalog)
    {
        if (!DevToolSetupStep.RunsAiToolsScript(catalog.Tools))
        {
            return catalog;
        }

        return catalog with
        {
            Tools = [.. catalog.Tools.Select(tool => tool.Kind is DevToolKind.Plugin
                ? tool with { Installable = false, ManagedByScript = DevToolSetupStep.AiToolsScript }
                : tool)]
        };
    }

    /// <summary>Applies <paramref name="act"/> to the row <paramref name="key"/>, refusing a plugin row while
    /// the AI tools script manages the plugins.</summary>
    private async Task<DevToolActionResult> PluginAsync(string key, Func<Task<DevToolActionResult>> act, CancellationToken ct)
    {
        // The key's prefix says its kind; any other key goes on to the service, which answers it.
        if (key.StartsWith("plugin:", StringComparison.OrdinalIgnoreCase) && await PluginsByScriptAsync(ct).ConfigureAwait(false))
        {
            return DevToolActionResult.Failed(PluginsByScriptMessage);
        }

        return await act().ConfigureAwait(false);
    }

    /// <summary>Whether the plugin rows are left to the AI tools script, as the last listing found; the pane
    /// lists before it offers an action, so a listing runs here only when none ran yet.</summary>
    private async Task<bool> PluginsByScriptAsync(CancellationToken ct) =>
        _pluginsByScript ?? (await ListAsync(ct).ConfigureAwait(false)).Tools.Any(tool => tool.ManagedByScript is not null);

    private void OnInnerChanged() => Changed?.Invoke();
}
