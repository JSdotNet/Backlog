using System.Text.Json;
using System.Text.Json.Serialization;
using Backlog.Modules.DevPc.Abstractions;
using Backlog.SharedKernel.Storage;

namespace Backlog.Modules.DevPc.Adapters.FileSystem;

/// <summary>
/// Answers Dev PC Management's <see cref="IToolsViewPreferences"/> from the module's own settings
/// file on this machine, under <c>pane</c>: <c>{ "pane": { "tab", "hostFilter" } }</c>. Per device
/// and never synced (local ADR 0019 §4); the host names the file (local ADR 0103).
/// </summary>
/// <remarks>The file is the Dev PC app's whole settings file, so a choice rewrites <c>pane</c> and
/// keeps every other key it read.</remarks>
public sealed class ToolsViewPreferences : IToolsViewPreferences
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        WriteIndented = true
    };

    private readonly JsonFileStore<StoredSettings>? _store;
    private string? _tab;
    private string? _hostFilter;

    /// <param name="settingsPath">The Dev PC settings file; null holds both choices for the life
    /// of this instance, for a host that keeps none.</param>
    public ToolsViewPreferences(string? settingsPath)
    {
        if (settingsPath is null) return;

        _store = new JsonFileStore<StoredSettings>(settingsPath, Options);
        var pane = _store.Load()?.Pane;
        _tab = pane?.Tab;
        _hostFilter = pane?.HostFilter;
    }

    public string? Tab => _tab;

    public string? HostFilter => _hostFilter;

    public void SetTab(string tab)
    {
        _tab = tab;
        Save();
    }

    public void SetHostFilter(string hostFilter)
    {
        _hostFilter = hostFilter;
        Save();
    }

    /// <summary>Writes the pane's choices over a fresh read, so what another writer put in the
    /// file since this instance read it stays. A file that is there but cannot be read — locked,
    /// or not JSON this adapter reads — is left as it is, and so is a refused write: the choice
    /// is kept for this run only.</summary>
    private void Save()
    {
        if (_store is null) return;

        var settings = _store.Load();
        if (settings is null)
        {
            if (HasContent(_store.Path)) return;

            settings = new StoredSettings();
        }

        _ = _store.TrySave(settings with { Pane = new StoredPane { Tab = _tab, HostFilter = _hostFilter } });
    }

    /// <summary>Whether the file is there with something in it, which a fresh document would
    /// overwrite. An empty or absent one has nothing to lose.</summary>
    private static bool HasContent(string path)
    {
        try
        {
            return new FileInfo(path) is { Exists: true, Length: > 0 };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return true;
        }
    }

    private sealed record StoredSettings
    {
        public StoredPane? Pane { get; init; }

        /// <summary>Every key this adapter does not own, written back as it was read.</summary>
        [JsonExtensionData]
        public Dictionary<string, JsonElement>? Other { get; init; }
    }

    private sealed record StoredPane
    {
        public string? Tab { get; init; }

        public string? HostFilter { get; init; }
    }
}
