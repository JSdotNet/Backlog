using Backlog.Modules.Factory.Contracts;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Factory;

/// <summary>Handles <see cref="FindFactoryPause.Query"/> over <see cref="IFactoryPauses"/>.</summary>
public sealed class FindFactoryPauseHandler(IFactoryPauses pauses) : IQueryHandler<FindFactoryPause.Query, FactoryPause?>
{
    public Task<FactoryPause?> Handle(FindFactoryPause.Query query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        return Task.FromResult(pauses.Find(query.RepositoryAlias));
    }
}
