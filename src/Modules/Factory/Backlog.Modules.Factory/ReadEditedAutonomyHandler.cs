using Backlog.Modules.Factory.Contracts;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Factory;

/// <summary>Handles <see cref="ReadEditedAutonomy.Query"/> over <see cref="IFactoryAutonomy"/>.</summary>
public sealed class ReadEditedAutonomyHandler(IFactoryAutonomy autonomy) : IQueryHandler<ReadEditedAutonomy.Query, AutonomyRecord>
{
    public Task<AutonomyRecord> Handle(ReadEditedAutonomy.Query query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        return Task.FromResult(autonomy.GetEdited(query.RepositoryAlias));
    }
}
