using Backlog.Infrastructure.GitHub;
using Backlog.Modules.Insights.Abstractions.Services;

namespace Backlog.Modules.Insights.Adapters.GitHub;

/// <summary>
/// Answers <see cref="IActivityBaselineSource"/> from GitHub: how much the signed-in
/// person merged and closed in each of a series of past blocks.
/// </summary>
/// <remarks>
/// <para>
/// Whose work is resolved here, as <see cref="GitHubActivitySource"/> does, so the port
/// never carries a login: a personal view. The repositories are grouped by the login they
/// are worked as (local ADR 0031 §1), the client asked once per group, the counts summed.
/// </para>
/// <para>
/// A repository Settings does not hold is skipped; a refusal is never a silent zero, which
/// the client's <c>Complete</c> flag carries. No availability method: it rides behind
/// <see cref="IActivitySource"/>'s.
/// </para>
/// </remarks>
internal sealed class GitHubActivityBaselineSource(
    IGitHubActivityBaselineClient baseline,
    IGitHubIdentityClient identity,
    GitHubSettingsStore settings) : IActivityBaselineSource
{
    public async Task<ActivityBaseline> GetBaselineAsync(
        IReadOnlyList<InsightsRepository> repositories,
        IReadOnlyList<ActivityWindow> blocks,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(repositories);
        ArgumentNullException.ThrowIfNull(blocks);

        if (repositories.Count == 0 || blocks.Count == 0) return ActivityBaseline.Empty;

        var login = await identity.GetLoginAsync(cancellationToken).ConfigureAwait(false);

        // No author, no baseline — and an empty one rather than a zeroed one, so the
        // score drops its volume inputs instead of reading the reader as idle.
        if (string.IsNullOrWhiteSpace(login)) return ActivityBaseline.Empty;

        var current = settings.Current;

        var byAuthor = repositories
            .Select(repository => current.Find(repository.Alias))
            .OfType<GitHubRepositoryRef>()

            // An archived repository is not read from GitHub (local ADR 0029).
            .Where(reference => !reference.Archived)
            .GroupBy(
                reference => GitHubActivitySource.AuthorOf(current, reference, login),
                StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (byAuthor.Count == 0) return ActivityBaseline.Empty;

        IReadOnlyList<ActivityBlock> asked = [.. blocks.Select(block => new ActivityBlock(block.From, block.To))];

        var merged = new int[blocks.Count];
        var closed = new int[blocks.Count];
        var complete = true;

        // A group that refuses is left out and the answer marked incomplete, rather
        // than emptying the record the other groups did set: that is the rule the
        // client applies per query and the activity adapter per repository, and a
        // rate limit on one account's searches should not take the volume score off
        // the card for work read under another. What the reader must still not get
        // is a bar quietly set from half the record, and the flag is what says so.
        foreach (var group in byAuthor)
        {
            GitHubActivityBaseline answer;
            try
            {
                answer = await baseline
                    .GetBaselineAsync([.. group], asked, group.Key, cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (GitHubException)
            {
                complete = false;
                continue;
            }
            catch (GitHubNotConfiguredException)
            {
                complete = false;
                continue;
            }

            complete &= answer.Complete;

            // The client answers one row per block it was asked for, in order; an
            // empty answer is the client's own "nothing to ask" and adds nothing.
            for (var index = 0; index < answer.Blocks.Count && index < blocks.Count; index++)
            {
                merged[index] += answer.Blocks[index].MergedPullRequests;
                closed[index] += answer.Blocks[index].ClosedIssues;
            }
        }

        return new ActivityBaseline(
            [.. blocks.Select((block, index) => new ActivityVolume(
                block.From,
                block.To,
                merged[index],
                closed[index]))],
            complete);
    }
}
