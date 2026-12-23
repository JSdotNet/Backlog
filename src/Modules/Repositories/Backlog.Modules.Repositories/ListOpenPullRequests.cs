using Backlog.Modules.Repositories.Contracts;
using Backlog.Modules.Repositories.Contracts.DataTransferObjects;
using Backlog.Modules.Repositories.Contracts.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Repositories;

/// <summary>The open pull requests of the active registered repositories, each placed in its
/// stack, through the one cache (local ADR 0102 §10).</summary>
public static class ListOpenPullRequests
{
    /// <summary>The open pull requests of these repositories, by <c>owner/name</c>, or of
    /// every active one when null, no older than <paramref name="MaxAge"/>. A name that is
    /// not an active repository is not listed.</summary>
    public sealed record Query(IReadOnlyCollection<string>? Repositories, TimeSpan MaxAge);

    /// <summary>
    /// Lists the open pull requests of the active registered repositories, however a caller names
    /// them, through <see cref="IPullRequestReads"/>, and places each in its stack
    /// (<see cref="PullRequestStacks.WithParents"/>). An unregistered or archived repository is left
    /// out with no failure; its pull requests are still read by number.
    /// </summary>
    /// <remarks>Rule: local ADR 0102 §9; .devbook/domain/repositories/requirements.md#requirement-github-reads-skip-an-archived-repository</remarks>
    internal sealed class Handler(IPullRequestReads reads, IRegisteredRepositories registry)
        : IQueryHandler<Query, PullRequestListing>
    {
        public async Task<PullRequestListing> Handle(Query query, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(query);

            var listing = await reads.ListOpenAsync(Listed(query.Repositories), query.MaxAge, cancellationToken).ConfigureAwait(false);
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
}
