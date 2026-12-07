using System.Text.Json;
using Backlog.Infrastructure.FileSystem;
using Backlog.Modules.Factory.Abstractions;

namespace Backlog.Modules.Factory.Adapters.FileSystem;

/// <summary>
/// Keeps each repository's factory configuration record — its valid versions and its draft —
/// as one JSON file per repository in <c>factory-configurations</c> under the storage folder
/// (local ADR 0081 §1): the Factory's own store, outside git and outside every other context's
/// store, as local ADR 0044 §2 keeps a devbook subject's state.
/// <para>
/// Everything is held in memory once read, under one lock, and every write rewrites the one file
/// it touched. A file that cannot be read counts as absent rather than fatal: a damaged file must
/// never stop the Factory page from opening, and the next open seeds the repository again.
/// The folder is one of <c>WorkspaceSettingsStore.OwnedRootFolders</c>, so a moved backlog takes
/// its configurations along.
/// </para>
/// </summary>
public sealed class FactoryConfigurationStore : IFactoryConfigurationStore
{
    /// <summary>The folder under the storage root the files go in.</summary>
    public const string FolderName = "factory-configurations";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    private readonly Func<string> _rootDirectory;
    private readonly Lock _gate = new();

    /// <summary>The root the records were read from; another answer means the backlog moved and
    /// everything is read again.</summary>
    private string? _loadedRoot;

    /// <summary>Keyed by <see cref="FactoryConfigurationIds.AliasKey"/>.</summary>
    private Dictionary<string, FactoryConfigurationRecord> _records = new(StringComparer.Ordinal);

    /// <param name="rootDirectory">Where the storage folder is right now — asked on every call,
    /// so a backlog moved from Settings takes its configurations along.</param>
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
    public FactoryConfigurationRecord? Read(string repositoryAlias)
    {
        lock (_gate)
        {
            Load();
            return _records.GetValueOrDefault(FactoryConfigurationIds.AliasKey(repositoryAlias));
        }
    }

    /// <inheritdoc />
    public FactoryConfigurationRecord? Update(string repositoryAlias, Func<FactoryConfigurationRecord?, FactoryConfigurationRecord?> change)
    {
        ArgumentNullException.ThrowIfNull(change);

        lock (_gate)
        {
            Load();
            var key = FactoryConfigurationIds.AliasKey(repositoryAlias);
            var held = _records.GetValueOrDefault(key);

            if (change(held) is not { } next) return held;

            Write(key, next);
            return next;
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<FactoryConfigurationRecord> ListChangedSince(DateTimeOffset watermark)
    {
        lock (_gate)
        {
            Load();
            return [.. _records.Values.Where(record => record.UpdatedAt > watermark).OrderBy(record => record.UpdatedAt)];
        }
    }

    /// <inheritdoc />
    public bool Apply(FactoryConfigurationRecord arriving)
    {
        ArgumentNullException.ThrowIfNull(arriving);

        lock (_gate)
        {
            Load();
            var key = FactoryConfigurationIds.AliasKey(arriving.RepositoryAlias);
            var held = _records.GetValueOrDefault(key);

            if (held is not null && arriving.UpdatedAt <= held.UpdatedAt) return false;

            // The versions are the other device's whole; the draft is this device's own.
            Write(key, arriving with { Draft = held?.Draft });
            return true;
        }
    }

    /// <summary>Must be called under the lock.</summary>
    private void Write(string key, FactoryConfigurationRecord record)
    {
        var path = PathFor(key);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        // Written beside and moved over, so a write torn by a crash never leaves a damaged file
        // that would read as no configuration.
        var temporary = path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(record, JsonOptions));
        File.Move(temporary, path, overwrite: true);
        _records[key] = record;
    }

    private string PathFor(string key) => Path.Combine(_rootDirectory(), FolderName, CachePaths.Safe(key) + ".json");

    /// <summary>Reads every file under the current root, once, and again whenever the root has
    /// moved since. Must be called under the lock.</summary>
    private void Load()
    {
        var root = _rootDirectory();
        if (string.Equals(_loadedRoot, root, StringComparison.OrdinalIgnoreCase)) return;

        var records = new Dictionary<string, FactoryConfigurationRecord>(StringComparer.Ordinal);
        var directory = Path.Combine(root, FolderName);

        if (Directory.Exists(directory))
        {
            foreach (var path in Directory.EnumerateFiles(directory, "*.json"))
            {
                if (ReadFile(path) is { } record)
                {
                    records[FactoryConfigurationIds.AliasKey(record.RepositoryAlias)] = record;
                }
            }
        }

        _records = records;
        _loadedRoot = root;
    }

    /// <summary>One file, or null when it cannot be read or holds no valid version: the type
    /// says a record always has one, and the file on disk says what it likes.</summary>
    private static FactoryConfigurationRecord? ReadFile(string path)
    {
        try
        {
            var record = JsonSerializer.Deserialize<FactoryConfigurationRecord>(File.ReadAllText(path), JsonOptions);

            if (record is null
                || string.IsNullOrWhiteSpace(record.RepositoryAlias)
                || record.Versions is null
                || record.Versions.Count == 0
                || record.Versions.Any(version => version is null || version.Configuration is null))
            {
                return null;
            }

            return record;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            return null;
        }
    }
}
