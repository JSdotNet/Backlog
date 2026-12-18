namespace Backlog.Infrastructure.GitHub;

/// <summary>
/// One merged pull request as the listing walk found it: the fields that come free
/// with the page, and nothing that costs a further call. A title renamed after the
/// merge is an update, which puts the pull request back at the top of the next walk
/// and overwrites the row.
/// </summary>
public sealed record ListedPullRequest(
    int Number,
    string Url,
    string Title,
    DateTimeOffset CreatedAt,
    DateTimeOffset MergedAt);

/// <summary>One closed issue as the listing walk found it.</summary>
public sealed record ListedIssue(int Number, string Url, string Title, DateTimeOffset ClosedAt);

/// <summary>How much of a repository's history one listing has walked.</summary>
/// <param name="CoveredFrom">The earliest instant every merged pull request (or closed
/// issue) is known from. A window that starts at or after this can be answered from the
/// listing plus a delta walk; one that starts before it has to walk back to its own start.
/// </param>
/// <param name="WalkedThrough">The latest <c>updated_at</c> the last complete walk saw.
/// Sorted by <c>updated</c> descending, the next walk can stop at the first row older
/// than this: anything merged or closed since was updated since.</param>
public sealed record ActivityListingCoverage(DateTimeOffset CoveredFrom, DateTimeOffset WalkedThrough);

/// <summary>
/// Everything a listing walk of one repository, for one author, has found so far, and
/// how far it is known to be complete. Pull requests and issues carry separate coverage,
/// because one walk can run out of pages while the other finishes. Coverage is null
/// until a walk has reached anything; rows are kept from every walk, and a walk that ran
/// out of pages covers only from the oldest row it reached.
/// </summary>
public sealed record ActivityListing(
    IReadOnlyList<ListedPullRequest> PullRequests,
    IReadOnlyList<ListedIssue> Issues,
    ActivityListingCoverage? PullRequestCoverage,
    ActivityListingCoverage? IssueCoverage)
{
    public static ActivityListing Empty { get; } = new([], [], null, null);
}

/// <summary>
/// Keeps the merged pull requests and closed issues a listing walk has already found on
/// disk, so an Insights read walks only the pages that changed since; the step before
/// <see cref="IPullRequestDetailCache"/>. Per author as well as per repository, because
/// "yours" is a fact about who asked. Synchronous and non-throwing: an entry that cannot
/// be read or written is walked in full, wasteful but not wrong. Implemented in
/// <c>Backlog.Infrastructure.FileSystem</c>, for the reason that interface gives.
/// </summary>
public interface IActivityListingCache
{
    /// <summary>What is stored for this repository and author, or null when nothing
    /// is — including when what is stored cannot be read or was written by an
    /// older version of this app.</summary>
    ActivityListing? TryRead(GitHubRepositoryRef repository, string author);

    /// <summary>Replaces what is stored for this repository and author. Failure is
    /// not reported, because there is nothing a caller could usefully do about
    /// it.</summary>
    void Write(GitHubRepositoryRef repository, string author, ActivityListing listing);

    /// <summary>Drops everything stored for one repository, every author's listing
    /// included, so its next read walks the whole window again.</summary>
    void ForgetRepository(GitHubRepositoryRef repository);
}
