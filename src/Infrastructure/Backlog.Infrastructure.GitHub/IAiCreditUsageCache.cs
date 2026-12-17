namespace Backlog.Infrastructure.GitHub;

/// <summary>
/// Keeps one login's AI-credit usage for calendar months that are over on disk, so an
/// Insights read asks GitHub only about the month still running. A month is stored whole
/// and only once settled (see <see cref="GitHubBillingClient"/>), because an open or
/// just-ended month's report can still move. Per login rather than per person, so a cached
/// month stays right whichever accounts are configured. Synchronous and non-throwing: an
/// entry that cannot be read or written is fetched again. Implemented in
/// <c>Backlog.Infrastructure.FileSystem</c>, as <see cref="IPullRequestDetailCache"/> is.
/// </summary>
public interface IAiCreditUsageCache
{
    /// <summary>What is stored for this login and month, or null when nothing is —
    /// including when what is stored cannot be read or was written by an older
    /// version of this app.</summary>
    GitHubAiCreditUsage? TryRead(string login, int year, int month);

    /// <summary>Stores one settled month. Failure is not reported, because there is
    /// nothing a caller could usefully do about it.</summary>
    void Write(string login, int year, int month, GitHubAiCreditUsage usage);

    /// <summary>Drops every stored month for every login, so the next read asks
    /// GitHub about all of them again.</summary>
    void Forget();
}
