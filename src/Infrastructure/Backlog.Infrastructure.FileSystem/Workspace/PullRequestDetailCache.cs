using System.Text.Json;
using Backlog.Infrastructure.GitHub;

namespace Backlog.Infrastructure.FileSystem;

/// <summary>
/// The disk half of <see cref="IPullRequestDetailCache"/>: one small JSON file per
/// merged pull request, under one folder per repository.
/// <para>
/// The cache root is a delegate because it is a workspace setting that can move. A
/// file per pull request, so concurrent writes never lose an entry and forgetting a
/// repository is a directory delete.
/// </para>
/// </summary>
public sealed class PullRequestDetailCache(Func<string> cacheRoot) : IPullRequestDetailCache
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    /// <summary>
    /// The shape stored on disk; an entry of any other version is a miss. Bump it
    /// whenever a field is added, removed or changes meaning: a missing field would
    /// otherwise read as the type's default — a false claim about GitHub — and the
    /// cache folder is shared by every checkout on the machine, so never reuse a number.
    /// </summary>
    private const int Version = 4;

    private readonly Func<string> _cacheRoot = cacheRoot ?? throw new ArgumentNullException(nameof(cacheRoot));

    public PullRequestDetail? TryRead(GitHubRepositoryRef repository, int number)
    {
        ArgumentNullException.ThrowIfNull(repository);

        try
        {
            var path = EntryPath(repository, number);
            if (!File.Exists(path)) return null;

            var stored = JsonSerializer.Deserialize<StoredDetail>(File.ReadAllText(path), JsonOptions);

            // A stored shape from another version says nothing this version can
            // read, so it is a miss rather than a guess.
            if (stored is null || stored.Version != Version) return null;

            return new PullRequestDetail
            {
                FirstReviewedAt = stored.FirstReviewedAt,
                ReviewRounds = stored.ReviewRounds,
                ChangesRequested = stored.ChangesRequested,
                CommitsAfterFirstReview = stored.CommitsAfterFirstReview,
                ForcePushesAfterFirstReview = stored.ForcePushesAfterFirstReview,
                FilesRetouched = stored.FilesRetouched,
                ChurnComplete = stored.ChurnComplete,
                ChangedLines = stored.ChangedLines,
                ChangedFiles = stored.ChangedFiles,
                SizeKnown = stored.SizeKnown,
                Commits = stored.Commits,
                SyncMerges = stored.SyncMerges,
                ConflictedSyncMerges = stored.ConflictedSyncMerges,
                SyncsKnown = stored.SyncsKnown
            };
        }
        catch (Exception exception) when (exception is JsonException or IOException or UnauthorizedAccessException)
        {
            // A half-written or unreadable entry is a miss. Throwing here would
            // fail a whole Insights read over one corrupt file that costs a
            // single call to replace.
            return null;
        }
    }

    public void Write(GitHubRepositoryRef repository, int number, PullRequestDetail detail)
    {
        ArgumentNullException.ThrowIfNull(repository);
        ArgumentNullException.ThrowIfNull(detail);

        var path = EntryPath(repository, number);

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);

            File.WriteAllText(path, JsonSerializer.Serialize(
                new StoredDetail
                {
                    Version = Version,
                    FirstReviewedAt = detail.FirstReviewedAt,
                    ReviewRounds = detail.ReviewRounds,
                    ChangesRequested = detail.ChangesRequested,
                    CommitsAfterFirstReview = detail.CommitsAfterFirstReview,
                    ForcePushesAfterFirstReview = detail.ForcePushesAfterFirstReview,
                    FilesRetouched = detail.FilesRetouched,
                    ChurnComplete = detail.ChurnComplete,
                    ChangedLines = detail.ChangedLines,
                    ChangedFiles = detail.ChangedFiles,
                    SizeKnown = detail.SizeKnown,
                    Commits = detail.Commits,
                    SyncMerges = detail.SyncMerges,
                    ConflictedSyncMerges = detail.ConflictedSyncMerges,
                    SyncsKnown = detail.SyncsKnown
                },
                JsonOptions));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // An entry that could not be written is fetched again next time.
            // Wasteful, not wrong, and far better than failing a read that
            // succeeded.
        }
    }

    public void ForgetRepository(GitHubRepositoryRef repository)
    {
        ArgumentNullException.ThrowIfNull(repository);

        var root = RepositoryRoot(repository);

        try
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Left behind rather than fatal. The worst outcome is that the
            // repository is still answered from disk, which is the state the
            // person was already in.
        }
    }

    private string RepositoryRoot(GitHubRepositoryRef repository) =>
        Path.Combine(_cacheRoot(), CachePaths.Safe($"{repository.Owner}-{repository.Name}"));

    private string EntryPath(GitHubRepositoryRef repository, int number) =>
        Path.Combine(RepositoryRoot(repository), $"{number}.json");

    /// <summary>The stored shape. Separate from <see cref="PullRequestDetail"/>
    /// so that the file format is a decision this class makes rather than a
    /// consequence of a record somebody refactors.</summary>
    private sealed record StoredDetail
    {
        public int Version { get; init; }

        public DateTimeOffset? FirstReviewedAt { get; init; }

        public int ReviewRounds { get; init; }

        public int ChangesRequested { get; init; }

        public int CommitsAfterFirstReview { get; init; }

        public int ForcePushesAfterFirstReview { get; init; }

        public int FilesRetouched { get; init; }

        public bool ChurnComplete { get; init; }

        public int ChangedLines { get; init; }

        public int ChangedFiles { get; init; }

        public int Commits { get; init; }

        public bool SizeKnown { get; init; }

        public int SyncMerges { get; init; }

        public int ConflictedSyncMerges { get; init; }

        public bool SyncsKnown { get; init; }
    }
}
