using Backlog.Modules.Factory.Sequencing;
using Backlog.Modules.Repositories.Abstractions.Services;

namespace Backlog.Modules.Factory.Adapters.Repositories;

/// <summary>
/// The open pull requests limit's count (local ADR 0094 §27), through Repositories' one contract
/// (local ADR 0102): the open and draft pull requests <see cref="IPullRequests.ListOpenAsync"/>
/// lists for the repository — the count the Factory map's figure shows. A repository the listing
/// failed, or a read that threw, answers null, which refuses the run.
/// </summary>
public sealed class RepositoryOpenPullRequestCount(IPullRequests pullRequests) : IOpenPullRequestCount
{
    /// <inheritdoc />
    public async Task<int?> CountAsync(string repository, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(repository);

        var name = repository.Trim();

        try
        {
            var listing = await pullRequests.ListOpenAsync([name], cancellationToken: cancellationToken).ConfigureAwait(false);
            if (listing.Failures.Any(failure => string.Equals(failure.RepositoryFullName, name, StringComparison.OrdinalIgnoreCase))) return null;

            return listing.PullRequests.Count(pull => string.Equals(pull.RepositoryFullName, name, StringComparison.OrdinalIgnoreCase));
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return null;
        }
    }
}
