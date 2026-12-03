using Backlog.Modules.Insights.Abstractions.Insights;

namespace Backlog.Modules.Insights.Abstractions.Services;

/// <summary>
/// One merged pull request of the person's own, reduced to what productivity and
/// churn are worked out from.
/// <para>
/// <see cref="FirstReviewedAt"/> is null for a pull request nobody reviewed, which
/// is a different fact from one reviewed and never churned: the first excludes it
/// from the churn rate's denominator, the second puts it in as a clean one.
/// </para>
/// <para>
/// <see cref="ChurnComplete"/> is false when the adapter stopped inspecting
/// commits before it ran out of them, so <see cref="FilesRetouched"/> is a floor.
/// </para>
/// </summary>
public sealed record ActivityPullRequest(
    string RepositoryAlias,
    int Number,
    DateTimeOffset MergedAt,
    DateTimeOffset? FirstReviewedAt,
    int ReviewRounds,
    int CommitsAfterFirstReview,
    int ForcePushesAfterFirstReview,
    int FilesRetouched,
    bool ChurnComplete)
{
    /// <summary>What the pull request was called. Null when the adapter did not
    /// read it. No derivation uses it — the Insights view counts pull requests, it
    /// does not read them — but Ask AI names them, and "PR #412" is not a
    /// sentence a person can answer a question about.</summary>
    public string? Title { get; init; }

    /// <summary>How long the first review took to arrive. Null when there was none.</summary>
    public TimeSpan? ReviewTurnaround { get; init; }

    /// <summary>Additions plus deletions. Meaningless unless <see cref="SizeKnown"/>.</summary>
    public int ChangedLines { get; init; }

    /// <summary>Files the diff touches. Meaningless unless <see cref="SizeKnown"/>.</summary>
    public int ChangedFiles { get; init; }

    /// <summary>Whether the size above was actually read. False and zero rather than
    /// absent, for the reason <see cref="ChurnComplete"/> exists: the pull request
    /// still happened, and its zero must not be averaged in as a very small one.</summary>
    public bool SizeKnown { get; init; }

    /// <summary>Every commit on the pull request, before and after any review. Read
    /// off the same call as the size, so it is meaningful exactly when
    /// <see cref="SizeKnown"/> — and zero without it is not a pull request with no
    /// commits, which cannot merge.</summary>
    public int Commits { get; init; }

    /// <summary>How many review verdicts asked for changes. Zero for a pull request
    /// nobody reviewed, which is the honest count rather than a stand-in.</summary>
    public int ChangesRequested { get; init; }

    /// <summary>Merge commits on the branch — syncs with the base branch.
    /// Meaningless unless <see cref="SyncsKnown"/>.</summary>
    public int SyncMerges { get; init; }

    /// <summary>How many of those syncs say they resolved a conflict. A floor: a
    /// merge whose message is silent reads as clean.</summary>
    public int ConflictedSyncMerges { get; init; }

    /// <summary>Whether the branch's commits were actually read. False and zero
    /// rather than absent, for the reason <see cref="SizeKnown"/> is: the pull
    /// request still merged, and its zero must not count as a clean sync.</summary>
    public bool SyncsKnown { get; init; }

    /// <summary>True when anything happened after the first review — the
    /// definition of rework the Insights view uses.</summary>
    public bool HasChurn => CommitsAfterFirstReview > 0 || ForcePushesAfterFirstReview > 0;

    /// <summary>True when the branch was synced with its base at least once and
    /// the commits were read to say so.</summary>
    public bool WasSynced => SyncsKnown && SyncMerges > 0;

    /// <summary>True when at least one sync resolved a conflict — the second kind
    /// of rework the Insights view counts, the integration kind.</summary>
    public bool HasConflictedSync => SyncsKnown && ConflictedSyncMerges > 0;
}

/// <summary>One closed issue of the person's own.</summary>
public sealed record ActivityIssue(string RepositoryAlias, int Number, DateTimeOffset ClosedAt)
{
    /// <summary>What the issue was called, for the reason the pull request
    /// carries its title. Null when the adapter did not read it.</summary>
    public string? Title { get; init; }
}

/// <summary>Everything one window's activity fetch produced.</summary>
public sealed record ActivityReport(
    IReadOnlyList<ActivityPullRequest> PullRequests,
    IReadOnlyList<ActivityIssue> Issues)
{
    public static ActivityReport Empty { get; } = new([], []);

    /// <summary>
    /// Whether every repository in the fetch reported its whole window.
    /// <para>
    /// False means at least one source stopped early — it ran out of pages it was
    /// willing to read before it ran out of pull requests — so
    /// <see cref="PullRequests"/> is a prefix and every count, rate and average
    /// built on it is a floor. It is on the report rather than per repository
    /// because a screen that mixes a complete repository with a truncated one is
    /// showing one number, and that number is the truncated one.
    /// </para>
    /// </summary>
    public bool Complete { get; init; } = true;
}

/// <summary>
/// PORT — the person's own merged pull requests and closed issues, with the
/// review and commit detail post-review churn is counted from.
/// <para>
/// Whose activity is not a parameter: the source resolves the signed-in identity
/// itself, because the Insights view is a personal view and letting a caller pass a
/// login would make it a reporting tool on other people.
/// </para>
/// </summary>
public interface IActivitySource
{
    /// <summary>Whether this source can answer, and why not when it cannot.</summary>
    Task<InsightAvailability> GetAvailabilityAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Activity in the given repositories between the two instants. An empty
    /// repository list means every configured repository.
    /// </summary>
    Task<ActivityReport> GetActivityAsync(
        IReadOnlyList<InsightsRepository> repositories,
        DateTimeOffset from,
        DateTimeOffset to,
        CancellationToken cancellationToken = default);
}
