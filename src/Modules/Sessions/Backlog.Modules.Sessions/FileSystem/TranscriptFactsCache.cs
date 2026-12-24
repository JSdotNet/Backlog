using Backlog.Modules.Sessions.DeliveryRuns;
using Backlog.Modules.Sessions.Extensions;
using Backlog.Modules.Sessions.FileSystem;
using Backlog.Modules.Sessions.GitHub;
using Backlog.Modules.Sessions.Mcp;
using Backlog.Modules.Sessions.Storage;
using Backlog.Modules.Sessions.Subjects;
using Backlog.Modules.Sessions.Sync;
using Backlog.Modules.Sessions.Transcripts;
using System.Text.Json;
using Backlog.Modules.Sessions.Contracts;
using Backlog.Infrastructure.FileSystem;

namespace Backlog.Modules.Sessions.FileSystem;

/// <summary>
/// The disk half of <see cref="ITranscriptFactsCache"/>: one small JSON file per
/// transcript, in a folder of its own under the same root as
/// <see cref="AgentActivityCache"/>.
/// <para>
/// Its own folder, so the two layouts are versioned apart. An entry is named for the
/// transcript alone and checked on read against the length and write time it holds, so
/// a transcript that grew replaces its entry. Non-throwing: a bad entry is a miss.
/// </para>
/// </summary>
public sealed class TranscriptFactsCache(Func<string> cacheRoot) : ITranscriptFactsCache
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    // Raised whenever an entry's facts change meaning, so an older entry reads as a miss.
    private const int Version = 3;

    private const string FolderName = "facts";

    private readonly Func<string> _cacheRoot = cacheRoot ?? throw new ArgumentNullException(nameof(cacheRoot));

    public TranscriptFacts? TryRead(string path, long length, DateTimeOffset writtenAt)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        try
        {
            var entry = EntryPath(path);
            if (!File.Exists(entry)) return null;

            var stored = JsonSerializer.Deserialize<StoredFacts>(File.ReadAllText(entry), JsonOptions);

            // A shape this version cannot read, or a different write of the same
            // file: a miss rather than a guess, either way.
            if (stored is null
                || stored.Version != Version
                || stored.Length != length
                || stored.WrittenAtTicks != writtenAt.UtcTicks)
            {
                return null;
            }

            return new TranscriptFacts(stored.Folder ?? string.Empty, stored.Branch, stored.Turns)
            {
                Entrypoint = stored.Entrypoint,
                PullRequests = [.. stored.PullRequests.Select(pr => new AgentPullRequest(pr.Repository, pr.Number, pr.Url, pr.LinkedAt))],
                ModelUsage = [.. stored.ModelUsage.Select(model => new AgentModelUsage(model.Model, model.InputTokens, model.OutputTokens, model.CacheCreationInputTokens, model.CacheReadInputTokens))]
            };
        }
        catch (Exception exception) when (exception is JsonException or IOException or UnauthorizedAccessException)
        {
            // A half-written or unreadable entry is a miss. Throwing here would fail a
            // whole session read over one file that costs a single pass to replace.
            return null;
        }
    }

    public void Write(string path, long length, DateTimeOffset writtenAt, TranscriptFacts facts)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(facts);

        var entry = EntryPath(path);

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(entry)!);

            File.WriteAllText(entry, JsonSerializer.Serialize(
                new StoredFacts
                {
                    Version = Version,
                    Length = length,
                    WrittenAtTicks = writtenAt.UtcTicks,
                    Folder = facts.Folder,
                    Branch = facts.Branch,
                    Turns = facts.Turns,
                    Entrypoint = facts.Entrypoint,
                    PullRequests = [.. facts.PullRequests.Select(pr => new StoredPullRequest { Repository = pr.Repository, Number = pr.Number, Url = pr.Url, LinkedAt = pr.LinkedAt })],
                    ModelUsage = [.. facts.ModelUsage.Select(model => new StoredModelUsage
                    {
                        Model = model.Model,
                        InputTokens = model.InputTokens,
                        OutputTokens = model.OutputTokens,
                        CacheCreationInputTokens = model.CacheCreationInputTokens,
                        CacheReadInputTokens = model.CacheReadInputTokens
                    })]
                },
                JsonOptions));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // An entry that could not be written is read again next time. Wasteful,
            // not wrong, and far better than failing a read that succeeded.
        }
    }

    public void Forget()
    {
        var root = Path.Combine(_cacheRoot(), FolderName);

        try
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Left behind rather than fatal. The worst outcome is that the list is
            // still answered from disk, which is the state the person was already in.
        }
    }

    private string EntryPath(string path) =>
        Path.Combine(_cacheRoot(), FolderName, CachePaths.Safe(Path.GetFileNameWithoutExtension(path), path) + ".json");

    private sealed record StoredFacts
    {
        public int Version { get; init; }

        public long Length { get; init; }

        public long WrittenAtTicks { get; init; }

        public string? Folder { get; init; }

        public string? Branch { get; init; }

        public int? Turns { get; init; }

        public string? Entrypoint { get; init; }

        public StoredPullRequest[] PullRequests { get; init; } = [];

        public StoredModelUsage[] ModelUsage { get; init; } = [];
    }

    private sealed record StoredPullRequest
    {
        public string Repository { get; init; } = "";

        public int Number { get; init; }

        public string Url { get; init; } = "";

        public DateTimeOffset? LinkedAt { get; init; }
    }

    private sealed record StoredModelUsage
    {
        public string Model { get; init; } = "";

        public long InputTokens { get; init; }

        public long OutputTokens { get; init; }

        public long CacheCreationInputTokens { get; init; }

        public long CacheReadInputTokens { get; init; }
    }
}
