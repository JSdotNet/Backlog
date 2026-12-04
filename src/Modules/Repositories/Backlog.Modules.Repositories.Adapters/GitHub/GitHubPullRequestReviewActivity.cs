using System.Collections.Concurrent;
using Backlog.Infrastructure.GitHub;
using Backlog.Modules.Repositories.Abstractions.DataTransferObjects;
using Backlog.Modules.Repositories.Abstractions.Services;

namespace Backlog.Modules.Repositories.Adapters.GitHub;

/// <summary>
/// <see cref="IPullRequestReviewActivity"/> over GitHub: the pull request's reviews and
/// comments by author and time, then each author's permission, asked once per repository and
/// login for <see cref="PermissionKeptFor"/>. An author counts when GitHub names a role of
/// <c>write</c>, <c>maintain</c> or <c>admin</c> and the account is no bot.
/// </summary>
public sealed class GitHubPullRequestReviewActivity(
    Func<string, GitHubRepositoryRef?> findRepository,
    IGitHubReviewActivityClient client,
    TimeProvider? clock = null) : IPullRequestReviewActivity
{
    /// <summary>How long one author's permission is trusted before it is asked again.</summary>
    public static readonly TimeSpan PermissionKeptFor = TimeSpan.FromHours(1);

    /// <summary>The roles that make an author trusted (devbook's engine contract, <b>Ship
    /// blocks</b>).</summary>
    internal static readonly IReadOnlySet<string> TrustedRoles = new HashSet<string>(["write", "maintain", "admin"], StringComparer.Ordinal);

    private readonly Func<string, GitHubRepositoryRef?> _findRepository = findRepository ?? throw new ArgumentNullException(nameof(findRepository));
    private readonly IGitHubReviewActivityClient _client = client ?? throw new ArgumentNullException(nameof(client));
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private readonly ConcurrentDictionary<string, (bool Trusted, DateTimeOffset At)> _permissions = new(StringComparer.OrdinalIgnoreCase);

    /// <inheritdoc />
    public async Task<DateTimeOffset?> LatestTrustedAsync(
        PullRequestReference pullRequest,
        DateTimeOffset after,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(pullRequest);

        if (_findRepository(pullRequest.RepositoryFullName) is not { } repository) return null;

        try
        {
            var said = await _client.ReadAsync(repository, pullRequest.Number, cancellationToken).ConfigureAwait(false);

            // Newest first, so the first trusted author found is the answer and older authors
            // are never asked about.
            foreach (var activity in said.Where(activity => !activity.IsBot && activity.At > after).OrderByDescending(activity => activity.At))
            {
                if (await IsTrustedAsync(repository, activity.Login, cancellationToken).ConfigureAwait(false)) return activity.At;
            }

            return null;
        }
        catch (GitHubException)
        {
            return null;
        }
    }

    private async Task<bool> IsTrustedAsync(GitHubRepositoryRef repository, string login, CancellationToken cancellationToken)
    {
        var key = $"{repository.FullName}@{login}";
        var now = _clock.GetUtcNow();

        if (_permissions.TryGetValue(key, out var kept) && now - kept.At < PermissionKeptFor) return kept.Trusted;

        bool trusted;
        try
        {
            trusted = TrustedRoles.Contains(await _client.ReadPermissionAsync(repository, login, cancellationToken).ConfigureAwait(false));
        }
        catch (GitHubException)
        {
            // Not a collaborator answers 404: someone who may not write. Not kept, so a
            // passing failure is asked again on the next read.
            return false;
        }

        _permissions[key] = (trusted, now);
        return trusted;
    }
}
