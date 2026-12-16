using System.Text.Json;
using Backlog.Infrastructure.FileSystem;
using Backlog.Modules.Factory.Abstractions;

namespace Backlog.Modules.Factory.Adapters.FileSystem;

/// <summary>
/// Keeps what this device holds beside each repository's <c>.devbook/factory.json</c> (local ADR
/// 0081 as amended) — the draft, the pending pull request, the export and the last file read — as
/// one JSON file per repository in <c>factory-configurations/state</c> under the storage folder.
/// The files directly in <c>factory-configurations</c> are the versioned store Backlog kept before
/// the configuration moved into the repository: read for their live version, for the one-time
/// export, and never written or deleted.
/// <para>
/// The state is held in memory once read, under one lock, and every write rewrites the one file
/// it touched. A file that cannot be read counts as absent rather than fatal: a damaged file must
/// never stop the Factory page from opening. The folder is one of
/// <c>WorkspaceSettingsStore.OwnedRootFolders</c>, so a moved backlog takes it along, the state
/// with it.
/// </para>
/// </summary>
public sealed class FactoryConfigurationStore : IFactoryLocalStore
{
    /// <summary>The folder under the storage root the files go in.</summary>
    public const string FolderName = "factory-configurations";

    /// <summary>The folder under <see cref="FolderName"/> the state files go in.</summary>
    public const string StateFolderName = "state";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    private readonly Func<string> _rootDirectory;
    private readonly Lock _gate = new();

    /// <summary>The root the state was read from; another answer means the backlog moved and
    /// everything is read again.</summary>
    private string? _loadedRoot;

    /// <summary>Keyed by <see cref="FactoryConfigurationIds.AliasKey"/>.</summary>
    private Dictionary<string, FactoryLocalState> _states = new(StringComparer.Ordinal);

    /// <param name="rootDirectory">Where the storage folder is right now — asked on every call,
    /// so a backlog moved from Settings takes its state along.</param>
    public FactoryConfigurationStore(Func<string> rootDirectory)
    {
        ArgumentNullException.ThrowIfNull(rootDirectory);

        _rootDirectory = rootDirectory;
    }

    /// <summary>A store over one fixed folder — what a test composes.</summary>
    public FactoryConfigurationStore(string rootDirectory)
        : this(() => rootDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rootDirectory);
    }

    /// <inheritdoc />
    public FactoryLocalState? Read(string repositoryAlias)
    {
        lock (_gate)
        {
            Load();
            return _states.GetValueOrDefault(FactoryConfigurationIds.AliasKey(repositoryAlias));
        }
    }

    /// <inheritdoc />
    public FactoryLocalState? Update(string repositoryAlias, Func<FactoryLocalState?, FactoryLocalState?> change)
    {
        ArgumentNullException.ThrowIfNull(change);

        lock (_gate)
        {
            Load();
            var key = FactoryConfigurationIds.AliasKey(repositoryAlias);
            var held = _states.GetValueOrDefault(key);

            if (change(held) is not { } next) return held;

            var path = StatePath(key);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            // Written beside and moved over, so a write torn by a crash never leaves a damaged
            // file that would read as no state.
            var temporary = path + ".tmp";
            File.WriteAllText(temporary, JsonSerializer.Serialize(next, JsonOptions));
            File.Move(temporary, path, overwrite: true);
            _states[key] = next;
            return next;
        }
    }

    /// <inheritdoc />
    public FactoryConfigurationVersion? ReadStoredLive(string repositoryAlias)
    {
        var key = FactoryConfigurationIds.AliasKey(repositoryAlias);
        var directory = Path.Combine(_rootDirectory(), FolderName);

        try
        {
            if (!Directory.Exists(directory)) return null;

            // Matched by the alias each file names, as the store that wrote them read them back.
            foreach (var path in Directory.EnumerateFiles(directory, "*.json"))
            {
                if (ReadStored(path) is { } record
                    && string.Equals(FactoryConfigurationIds.AliasKey(record.RepositoryAlias), key, StringComparison.Ordinal)
                    && record.Versions is { Count: > 0 } versions
                    && versions[^1] is { Configuration: not null } live)
                {
                    return live;
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }

        return null;
    }

    /// <summary>One file of the earlier store, or null when it cannot be read.</summary>
    private static StoredRecord? ReadStored(string path)
    {
        try
        {
            return JsonSerializer.Deserialize<StoredRecord>(File.ReadAllText(path), JsonOptions);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            return null;
        }
    }

    private string StatePath(string key) =>
        Path.Combine(_rootDirectory(), FolderName, StateFolderName, CachePaths.Safe(key) + ".json");

    /// <summary>Reads every state file under the current root, once, and again whenever the
    /// root has moved since. Must be called under the lock.</summary>
    private void Load()
    {
        var root = _rootDirectory();
        if (string.Equals(_loadedRoot, root, StringComparison.OrdinalIgnoreCase)) return;

        var states = new Dictionary<string, FactoryLocalState>(StringComparer.Ordinal);
        var directory = Path.Combine(root, FolderName, StateFolderName);

        if (Directory.Exists(directory))
        {
            foreach (var path in Directory.EnumerateFiles(directory, "*.json"))
            {
                if (ReadState(path) is { } state) states[FactoryConfigurationIds.AliasKey(state.RepositoryAlias)] = state;
            }
        }

        _states = states;
        _loadedRoot = root;
    }

    /// <summary>One state file, or null when it cannot be read.</summary>
    private static FactoryLocalState? ReadState(string path)
    {
        try
        {
            var state = JsonSerializer.Deserialize<FactoryLocalState>(File.ReadAllText(path), JsonOptions);
            return state is null || string.IsNullOrWhiteSpace(state.RepositoryAlias) ? null : state;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>The part of a file of the earlier versioned store the export reads: whose it is,
    /// and its versions, oldest first.</summary>
    private sealed record StoredRecord(string? RepositoryAlias, IReadOnlyList<FactoryConfigurationVersion>? Versions);
}
