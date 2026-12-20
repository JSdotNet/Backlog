using Backlog.Modules.Repositories.Abstractions;
using Backlog.Modules.Repositories.Abstractions.DataTransferObjects;
using Backlog.Modules.Repositories.Abstractions.Services;

namespace Backlog.Modules.Repositories.Services;

/// <summary>
/// What every pull-request command does around its one call to GitHub: refuse an archived
/// repository's pull request with no call, act on the status kept for it — reading it first when
/// none is kept — then read its repository again and say so through <paramref name="changed"/>.
/// <para>
/// The re-read runs after a refusal too, to correct a reader that drew a pull request GitHub had
/// moved on from; and the change is said even when the caller leaves, since the act was made.
/// </para>
/// </summary>
/// <remarks>Rule: local ADR 0102 §10</remarks>
internal sealed class PullRequestActs(PullRequestCache cache, IRegisteredRepositories registry, Action<PullRequestsChanged> changed)
{
    public async Task<Result> RunAsync(
        PullRequestReference pullRequest,
        Func<PullRequestStatus, CancellationToken, Task<Result>> act,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pullRequest);
        ArgumentNullException.ThrowIfNull(act);

        if (!registry.IsConfigured) return Result.Failure(PullRequestErrors.NotConfigured);

        var acted = pullRequest with { RepositoryFullName = pullRequest.RepositoryFullName.Trim() };
        if (registry.IsArchived(acted.RepositoryFullName)) return Result.Failure(PullRequestErrors.Archived(acted));

        var status = cache.KeptStatus(acted);
        if (status is null)
        {
            var read = await cache.ReadAsync([acted], PullRequestReadOptions.FreshFor, cancellationToken).ConfigureAwait(false);
            status = read.PullRequests.FirstOrDefault();

            if (status is null)
            {
                return Result.Failure(read.Failures.FirstOrDefault() is { } failure
                    ? PullRequestErrors.Refused(failure.Message)
                    : PullRequestErrors.NotFound(acted));
            }
        }

        var result = await act(status, cancellationToken).ConfigureAwait(false);

        try
        {
            await cache.RereadAfterActAsync(acted, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // The transport gave up on the re-read, not the caller: GitHub has already
            // acted, so the caller hears what it did.
        }
        finally
        {
            changed(new PullRequestsChanged([acted.RepositoryFullName], [acted]));
        }

        return result;
    }
}
