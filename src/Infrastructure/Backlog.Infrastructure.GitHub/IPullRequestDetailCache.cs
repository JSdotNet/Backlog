namespace Backlog.Infrastructure.GitHub;

/// <summary>
/// Everything about a merged pull request that costs calls to work out, and that
/// cannot change again once it is merged. The listing fields (number, title, url,
/// dates) are absent: they come free with the page walk, and a stored title would go
/// stale. <see cref="ChurnComplete"/> and <see cref="SizeKnown"/> travel with the
/// numbers, so a floor never comes back from the cache as a total.
/// </summary>
public sealed record PullRequestDetail
{
    /// <summary>When the first verdict arrived, or null when nobody reviewed it.</summary>
    public DateTimeOffset? FirstReviewedAt { get; init; }

    public int ReviewRounds { get; init; }

    public int ChangesRequested { get; init; }

    public int CommitsAfterFirstReview { get; init; }

    public int ForcePushesAfterFirstReview { get; init; }

    public int FilesRetouched { get; init; }

    /// <summary>False when <see cref="FilesRetouched"/> is a floor rather than a
    /// total.</summary>
    public bool ChurnComplete { get; init; }

    /// <summary>Additions plus deletions.</summary>
    public int ChangedLines { get; init; }

    public int ChangedFiles { get; init; }

    /// <summary>False when the size could not be read, in which case both numbers
    /// above are zero and mean nothing.</summary>
    public bool SizeKnown { get; init; }

    /// <summary>Every commit on the pull request. Read with the size, so meaningful
    /// exactly when <see cref="SizeKnown"/>.</summary>
    public int Commits { get; init; }

    /// <summary>Merge commits on the branch: syncs with the base branch.</summary>
    public int SyncMerges { get; init; }

    /// <summary>How many of those say they resolved a conflict.</summary>
    public int ConflictedSyncMerges { get; init; }

    /// <summary>False when the commits could not be listed, in which case both
    /// numbers above are zero and mean nothing.</summary>
    public bool SyncsKnown { get; init; }
}

/// <summary>
/// Keeps the churn and size detail of merged pull requests on disk, so an Insights
/// read fetches only the pull requests it has not seen before. Only merged pull
/// requests may be stored: their reviews, commits and diff are frozen. Synchronous and
/// non-throwing: an entry that cannot be read is a miss, and one that cannot be written
/// is fetched again next time. Declared here, implemented in
/// <c>Backlog.Infrastructure.FileSystem</c>: the contract is phrased in a
/// <see cref="GitHubRepositoryRef"/>, and where bytes land is the workspace's decision.
/// </summary>
public interface IPullRequestDetailCache
{
    /// <summary>What is stored for this pull request, or null when nothing is —
    /// including when what is stored cannot be read or was written by an older
    /// version of this app.</summary>
    PullRequestDetail? TryRead(GitHubRepositoryRef repository, int number);

    /// <summary>Stores one merged pull request's detail. Failure is not
    /// reported, because there is nothing a caller could usefully do about
    /// it.</summary>
    void Write(GitHubRepositoryRef repository, int number, PullRequestDetail detail);

    /// <summary>Drops everything stored for one repository, so its next read goes
    /// back to GitHub for every pull request: the remedy when the stored copy is
    /// wrong — a repository whose history was rewritten, or a figure somebody does
    /// not believe.</summary>
    void ForgetRepository(GitHubRepositoryRef repository);
}
