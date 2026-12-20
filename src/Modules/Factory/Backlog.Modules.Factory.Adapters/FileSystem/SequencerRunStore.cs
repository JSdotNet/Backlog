using System.Text.Json;
using Backlog.Infrastructure.FileSystem;
using Backlog.Modules.Factory.Sequencing;

namespace Backlog.Modules.Factory.Adapters.FileSystem;

/// <summary>
/// The runs the Factory sequences (local ADR 0094 §22), one JSON file per run id in
/// <see cref="FolderName"/> under the storage folder — outside git and outside every other
/// context's store, beside the configurations and the autonomy records. Read from disk on every
/// call, so two hosts over one folder see each other's moves; written through a temporary file,
/// so a crash leaves the last whole record.
/// </summary>
public sealed class SequencerRunStore : ISequencerRunStore
{
    /// <summary>The folder under the storage folder that holds the run files.</summary>
    public const string FolderName = "factory-runs";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    private readonly Func<string> _rootDirectory;
    private readonly Lock _gate = new();

    /// <summary>A store over the folder <paramref name="rootDirectory"/> answers, asked on every
    /// call so a moved backlog takes its runs along.</summary>
    public SequencerRunStore(Func<string> rootDirectory)
    {
        ArgumentNullException.ThrowIfNull(rootDirectory);
        _rootDirectory = rootDirectory;
    }

    /// <inheritdoc />
    public SequencerRun? Find(string runId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(runId);

        lock (_gate)
        {
            var path = PathFor(runId);

            try
            {
                if (!File.Exists(path)) return null;

                var run = JsonSerializer.Deserialize<SequencerRun>(File.ReadAllText(path), JsonOptions);
                return run is not null && string.Equals(run.RunId, runId, StringComparison.Ordinal) ? run : null;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
            {
                return null;
            }
        }
    }

    /// <inheritdoc />
    public void Save(SequencerRun run)
    {
        ArgumentNullException.ThrowIfNull(run);

        lock (_gate)
        {
            var path = PathFor(run.RunId);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var temporary = path + ".tmp";
            File.WriteAllText(temporary, JsonSerializer.Serialize(run, JsonOptions));
            File.Move(temporary, path, overwrite: true);
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<SequencerRun> List()
    {
        lock (_gate)
        {
            var folder = Path.Combine(_rootDirectory(), FolderName);
            var runs = new List<SequencerRun>();

            try
            {
                if (!Directory.Exists(folder)) return runs;

                foreach (var path in Directory.EnumerateFiles(folder, "*.json"))
                {
                    try
                    {
                        if (JsonSerializer.Deserialize<SequencerRun>(File.ReadAllText(path), JsonOptions) is { } run) runs.Add(run);
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
                    {
                        // One unreadable file hides that run, not the others.
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return runs;
            }

            return runs;
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<SequencerRun> ListOpen()
    {
        lock (_gate)
        {
            var folder = Path.Combine(_rootDirectory(), FolderName);
            if (!Directory.Exists(folder)) return [];

            var open = new List<SequencerRun>();
            foreach (var path in Directory.EnumerateFiles(folder, "*.json"))
            {
                try
                {
                    if (JsonSerializer.Deserialize<SequencerRun>(File.ReadAllText(path), JsonOptions) is { Done: false } run) open.Add(run);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
                {
                    // A file another host is writing, or one this build cannot read, is skipped.
                }
            }

            return open;
        }
    }

    private string PathFor(string runId) => Path.Combine(_rootDirectory(), FolderName, CachePaths.Safe(runId) + ".json");
}
