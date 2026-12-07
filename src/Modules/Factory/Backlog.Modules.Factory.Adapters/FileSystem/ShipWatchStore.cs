using System.Text.Json;
using Backlog.Infrastructure.FileSystem;
using Backlog.Modules.Factory.Shipping;

namespace Backlog.Modules.Factory.Adapters.FileSystem;

/// <summary>
/// The ship flow's watches (local ADR 0081 §6), one JSON file per run in
/// <see cref="FolderName"/> under the storage folder, beside the runs — apart from them, so the
/// sequencer finishing a run and the watch starting on it never overwrite each other. Read from
/// disk on every call and written through a temporary file, as the run store is.
/// </summary>
public sealed class ShipWatchStore : IShipWatchStore
{
    /// <summary>The folder under the storage folder that holds the watch files.</summary>
    public const string FolderName = "factory-ship";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    private readonly Func<string> _rootDirectory;
    private readonly Lock _gate = new();

    /// <summary>A store over the folder <paramref name="rootDirectory"/> answers, asked on every
    /// call so a moved backlog takes its watches along.</summary>
    public ShipWatchStore(Func<string> rootDirectory)
    {
        ArgumentNullException.ThrowIfNull(rootDirectory);
        _rootDirectory = rootDirectory;
    }

    /// <inheritdoc />
    public ShipWatch? Find(string runId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(runId);

        lock (_gate)
        {
            var watch = Read(PathFor(runId));
            return watch is not null && string.Equals(watch.RunId, runId, StringComparison.Ordinal) ? watch : null;
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<ShipWatch> List()
    {
        lock (_gate)
        {
            var folder = Path.Combine(_rootDirectory(), FolderName);

            try
            {
                return Directory.Exists(folder)
                    ? [.. Directory.EnumerateFiles(folder, "*.json").Select(Read).OfType<ShipWatch>()]
                    : [];
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return [];
            }
        }
    }

    /// <inheritdoc />
    public void Save(ShipWatch watch)
    {
        ArgumentNullException.ThrowIfNull(watch);

        lock (_gate)
        {
            var path = PathFor(watch.RunId);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var temporary = path + ".tmp";
            File.WriteAllText(temporary, JsonSerializer.Serialize(watch, JsonOptions));
            File.Move(temporary, path, overwrite: true);
        }
    }

    private static ShipWatch? Read(string path)
    {
        try
        {
            return File.Exists(path) ? JsonSerializer.Deserialize<ShipWatch>(File.ReadAllText(path), JsonOptions) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            return null;
        }
    }

    private string PathFor(string runId) => Path.Combine(_rootDirectory(), FolderName, CachePaths.Safe(runId) + ".json");
}
