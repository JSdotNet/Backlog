using Backlog.Modules.Repositories.Abstractions;
using Backlog.Modules.Repositories.Abstractions.DataTransferObjects;
using Backlog.Modules.Repositories.Abstractions.Services;
using Backlog.Modules.Repositories.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Repositories.Features.ListOpenPullRequests;

/// <summary>The open pull requests of these repositories, by <c>owner/name</c>, or of
/// every active one when null, no older than <paramref name="MaxAge"/>. A name that is
/// not an active repository is not listed.</summary>
internal sealed record ListOpenPullRequestsQuery(IReadOnlyCollection<string>? Repositories, TimeSpan MaxAge);

/// <summary>
/// Lists the open pull requests of the active registered repositories, however a caller names
/// them, through the one cache, and places each in its stack
/// (<see cref="PullRequestStacks.WithParents"/>). An unregistered or archived repository is left
/// out with no failure; its pull requests are still read by number.
/// </summary>
/// <remarks>Rule: local ADR 0102 §9; .devbook/domain/repositories/requirements.md#requirement-github-reads-skip-an-archived-repository</remarks>
internal sealed class ListOpenPullRequestsQueryHandler(PullRequestCache cache, IRegisteredRepositories registry)
    : IQueryHandler<ListOpenPullRequestsQuery, PullRequestListing>
{
    public async Task<PullRequestListing> Handle(ListOpenPullRequestsQuery query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        var listing = await cache.ListOpenAsync(Listed(query.Repositories), query.MaxAge, cancellationToken).ConfigureAwait(false);
        return listing with { PullRequests = PullRequestStacks.WithParents(listing.PullRequests) };
    }

    /// <summary>The active repositories, in the registry's spelling, that
    /// <paramref name="named"/> names — every one when it is null.</summary>
    private IReadOnlyCollection<string> Listed(IReadOnlyCollection<string>? named)
    {
        var active = registry.Active;
        if (named is null) return active;

        var asked = named
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Select(name => name.Trim())
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        return [.. active.Where(repository => asked.Contains(repository.Trim()))];
    }
}
