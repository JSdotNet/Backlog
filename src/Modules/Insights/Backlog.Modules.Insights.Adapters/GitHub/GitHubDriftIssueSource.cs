using System.Runtime.ExceptionServices;
using Backlog.Infrastructure.GitHub;
using Backlog.Modules.Insights.Abstractions.Insights;
using Backlog.Modules.Insights.Abstractions.Services;

namespace Backlog.Modules.Insights.Adapters.GitHub;

/// <summary>
/// Answers <see cref="IDriftIssueSource"/> from GitHub: the open issues the devbook
/// sweeps filed under <c>devbook-drift</c>, and which of them carry <c>sync-failed</c>.
/// </summary>
/// <remarks>
/// <para>
/// One <c>devbook-drift</c> listing per repository finds both labels. The issue listing,
/// not the search: search shares thirty requests a minute and answers 422 for a
/// repository the routed account cannot see.
/// </para>
/// <para>
/// A repository that fails is skipped and the read marked incomplete, as
/// <see cref="GitHubActivitySource"/> does; when every one fails, the first failure is
/// thrown. Each failure names its repository.
/// </para>
/// Rule: .devbook/domain/insights/requirements.md#requirement-unreadable-issues-leave-the-units-standing
/// </remarks>
internal sealed class GitHubDriftIssueSource(IGitHubClient client, GitHubSettingsStore settings) : IDriftIssueSource
{
    internal const string DriftLabel = "devbook-drift";

    internal const string SyncFailedLabel = "sync-failed";

    public Task<InsightAvailability> GetAvailabilityAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(settings.Current.Repositories.Count == 0
            ? InsightAvailability.Unavailable("no repositories are configured. Add one in Settings and its drift issues appear here.")
            : InsightAvailability.Available);

    public async Task<DriftIssueRead> GetOpenAsync(
        IReadOnlyList<InsightsRepository> repositories,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(repositories);

        var issues = new List<DriftIssue>();
        var complete = true;
        var read = 0;
        Exception? failure = null;
        string? failureText = null;

        foreach (var repository in repositories)
        {
            if (settings.Current.Find(repository.Alias) is not { } reference) continue;

            // Not read from GitHub, and so no failure either (local ADR 0029).
            if (reference.Archived) continue;

            GitHubIssueSearchRead search;
            try
            {
                search = await client
                    .ListOpenIssuesWithLabelAsync(reference, DriftLabel, cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is GitHubException or GitHubNotConfiguredException)
            {
                complete = false;
                failure ??= exception;
                failureText ??= $"{reference.FullName}: {exception.Message}";
                continue;
            }

            read++;
            complete &= !search.Truncated;

            issues.AddRange(search.Issues
                .Where(issue => issue.IsOpen)
                .Select(issue => new DriftIssue(
                    repository.Alias,
                    issue.Number,
                    issue.Title,
                    issue.Url,
                    issue.Labels.Contains(SyncFailedLabel, StringComparer.OrdinalIgnoreCase))));
        }

        if (read == 0 && failure is not null)
        {
            if (failure is GitHubException refused)
            {
                throw new GitHubException(failureText!, refused) { Status = refused.Status, ErrorType = refused.ErrorType };
            }

            ExceptionDispatchInfo.Throw(failure);
        }

        return new DriftIssueRead(issues, complete, failureText);
    }
}
