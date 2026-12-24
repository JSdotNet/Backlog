using System.Text.Json;
using Backlog.Infrastructure.FileSystem;
using Backlog.Modules.Factory.Shipping;

namespace Backlog.Modules.Factory.FileSystem;

/// <summary>
/// The merge queue's merges and the Factory's pauses (local ADR 0094 §27), under
/// <see cref="FolderName"/> in the storage folder: one JSON file per merged run in <c>merges</c>,
/// one per paused repository in <c>pauses</c>, and one per repository the person resumed from a
/// failures pause in <c>resumes</c>, holding when they last did. Read from disk on every call and written through a
/// temporary file, as the ship watches are.
/// </summary>
public sealed class MergeQueueStore : IMergeQueueStore
{
    /// <summary>The folder under the storage folder that holds the queue's files.</summary>
    public const string FolderName = "factory-merge-queue";

    private const string Merges = "merges";
    private const string Paused = "pauses";
    private const string Resumed = "resumes";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    private readonly Func<string> _rootDirectory;
    private readonly Lock _gate = new();

    /// <summary>A store over the folder <paramref name="rootDirectory"/> answers, asked on every
    /// call so a moved backlog takes its queue along.</summary>
    public MergeQueueStore(Func<string> rootDirectory)
    {
        ArgumentNullException.ThrowIfNull(rootDirectory);
        _rootDirectory = rootDirectory;
    }

    /// <inheritdoc />
    public IReadOnlyList<QueuedMerge> List()
    {
        lock (_gate) return ReadAll<QueuedMerge>(Merges);
    }

    /// <inheritdoc />
    public void Save(QueuedMerge merge)
    {
        ArgumentNullException.ThrowIfNull(merge);
        lock (_gate) Write(Merges, merge.RunId, merge);
    }

    /// <inheritdoc />
    public RepositoryPause? Find(string repository)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(repository);

        lock (_gate)
        {
            var pause = Read<RepositoryPause>(PathFor(Paused, Key(repository)));
            return pause is not null && string.Equals(pause.Repository.Trim(), repository.Trim(), StringComparison.OrdinalIgnoreCase) ? pause : null;
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<RepositoryPause> Pauses()
    {
        lock (_gate) return ReadAll<RepositoryPause>(Paused);
    }

    /// <inheritdoc />
    public void Pause(RepositoryPause pause)
    {
        ArgumentNullException.ThrowIfNull(pause);
        lock (_gate)
        {
            var existing = Read<RepositoryPause>(PathFor(Paused, Key(pause.Repository)));
            Write(Paused, Key(pause.Repository), RepositoryPause.Over(existing, pause));
        }
    }

    /// <inheritdoc />
    public RepositoryPause? Resume(string repository, PauseCause cause, DateTimeOffset at)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(repository);

        lock (_gate)
        {
            var path = PathFor(Paused, Key(repository));
            var pause = Read<RepositoryPause>(path);
            if (pause is null || !RepositoryPauseRules.APauseLiftsOnlyForItsOwnCause.Check((pause.Cause, cause))) return null;

            // Only the person's Resume of a failures pause starts the count of failures afresh;
            // a red target lifting on its own leaves it standing.
            if (cause == PauseCause.FailuresInARow) Write(Resumed, Key(repository), new RepositoryResume(repository.Trim(), at));
            if (pause.Beneath is { } beneath) Write(Paused, Key(repository), beneath);
            else if (File.Exists(path)) File.Delete(path);

            return pause;
        }
    }

    /// <inheritdoc />
    public DateTimeOffset? LastResumedAt(string repository)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(repository);

        lock (_gate)
        {
            var resume = Read<RepositoryResume>(PathFor(Resumed, Key(repository)));
            return resume is not null && string.Equals(resume.Repository.Trim(), repository.Trim(), StringComparison.OrdinalIgnoreCase) ? resume.At : null;
        }
    }

    /// <summary>When the person last resumed a repository from a failures pause.</summary>
    private sealed record RepositoryResume(string Repository, DateTimeOffset At);

    private static string Key(string repository) => repository.Trim().ToLowerInvariant().Replace('/', '_');

    private IReadOnlyList<T> ReadAll<T>(string kind)
        where T : class
    {
        var folder = Path.Combine(_rootDirectory(), FolderName, kind);

        try
        {
            return Directory.Exists(folder)
                ? [.. Directory.EnumerateFiles(folder, "*.json").Select(Read<T>).OfType<T>()]
                : [];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    private void Write<T>(string kind, string name, T value)
    {
        var path = PathFor(kind, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(value, JsonOptions));
        File.Move(temporary, path, overwrite: true);
    }

    private static T? Read<T>(string path)
        where T : class
    {
        try
        {
            return File.Exists(path) ? JsonSerializer.Deserialize<T>(File.ReadAllText(path), JsonOptions) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            return null;
        }
    }

    private string PathFor(string kind, string name) => Path.Combine(_rootDirectory(), FolderName, kind, CachePaths.Safe(name) + ".json");
}
