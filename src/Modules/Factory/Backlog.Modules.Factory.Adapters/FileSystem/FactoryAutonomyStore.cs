using System.Text.Json;
using System.Text.Json.Serialization;
using Backlog.Infrastructure.FileSystem;
using Backlog.Modules.Factory.Abstractions;
using Backlog.Modules.Factory.Autonomy;

namespace Backlog.Modules.Factory.Adapters.FileSystem;

/// <summary>
/// Keeps each repository's autonomy record as one JSON file per repository in
/// <c>factory-autonomy</c> under the storage folder (local ADR 0094 §22), beside the
/// configurations in the Factory's own store. Read once, held under one lock, and each write
/// rewrites the one file it touched, written beside and moved over. A file that cannot be read
/// counts as absent: the repository reads its default record — Assisted — so a damaged file can
/// only hold a repository down, never raise it.
/// </summary>
public sealed class FactoryAutonomyStore : IFactoryAutonomyStore
{
    /// <summary>The folder under the storage root the files go in.</summary>
    public const string FolderName = "factory-autonomy";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) },
    };

    private readonly Func<string> _rootDirectory;
    private readonly Lock _gate = new();
    private string? _loadedRoot;
    private Dictionary<string, AutonomyRecord> _records = new(StringComparer.Ordinal);

    /// <param name="rootDirectory">Where the storage folder is right now — asked on every call,
    /// so a moved backlog takes its records along.</param>
    public FactoryAutonomyStore(Func<string> rootDirectory)
    {
        ArgumentNullException.ThrowIfNull(rootDirectory);

        _rootDirectory = rootDirectory;
    }

    /// <summary>A store over one fixed folder — what a test composes.</summary>
    public FactoryAutonomyStore(string rootDirectory)
        : this(() => rootDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rootDirectory);
    }

    /// <inheritdoc />
    public AutonomyRecord? Read(string repositoryAlias)
    {
        lock (_gate)
        {
            Load();
            return _records.GetValueOrDefault(FactoryConfigurationIds.AliasKey(repositoryAlias));
        }
    }

    /// <inheritdoc />
    public AutonomyRecord? Update(string repositoryAlias, Func<AutonomyRecord?, AutonomyRecord?> change)
    {
        ArgumentNullException.ThrowIfNull(change);

        lock (_gate)
        {
            Load();
            var key = FactoryConfigurationIds.AliasKey(repositoryAlias);
            var held = _records.GetValueOrDefault(key);

            if (change(held) is not { } next) return held;

            var path = PathFor(key);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var temporary = path + ".tmp";
            File.WriteAllText(temporary, JsonSerializer.Serialize(next, JsonOptions));
            File.Move(temporary, path, overwrite: true);
            _records[key] = next;
            return next;
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<AutonomyRecord> ListChangedSince(DateTimeOffset watermark)
    {
        lock (_gate)
        {
            Load();
            return [.. _records.Values.Where(record => record.UpdatedAt > watermark).OrderBy(record => record.UpdatedAt)];
        }
    }

    private string PathFor(string key) => Path.Combine(_rootDirectory(), FolderName, CachePaths.Safe(key) + ".json");

    /// <summary>Reads every file under the current root, once, and again whenever the root has
    /// moved since. Must be called under the lock.</summary>
    private void Load()
    {
        var root = _rootDirectory();
        if (string.Equals(_loadedRoot, root, StringComparison.OrdinalIgnoreCase)) return;

        var records = new Dictionary<string, AutonomyRecord>(StringComparer.Ordinal);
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

    /// <summary>One file, or null when it cannot be read or misses a part the record needs.</summary>
    private static AutonomyRecord? ReadFile(string path)
    {
        try
        {
            var record = JsonSerializer.Deserialize<AutonomyRecord>(File.ReadAllText(path), JsonOptions);

            if (record is null
                || string.IsNullOrWhiteSpace(record.RepositoryAlias)
                || !Enum.IsDefined(record.Level)
                || record.OtherDeviceLevel is { } other && !Enum.IsDefined(other)
                || record.OtherDeviceLevel.HasValue != record.OtherDeviceLevelSetAt.HasValue
                || record.Limits is null
                || record.Switches is null
                || record.Reviewer is null
                || record.ProtectedPaths is null
                || record.ProtectedPaths.Any(path => path is null))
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
