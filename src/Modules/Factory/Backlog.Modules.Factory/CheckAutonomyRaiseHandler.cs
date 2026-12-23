using Backlog.Modules.Factory.Contracts;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Factory;

/// <summary>Handles <see cref="CheckAutonomyRaise.Query"/> over <see cref="IFactoryAutonomy"/>.</summary>
public sealed class CheckAutonomyRaiseHandler(IFactoryAutonomy autonomy) : IQueryHandler<CheckAutonomyRaise.Query, AutonomyPreconditions>
{
    public Task<AutonomyPreconditions> Handle(CheckAutonomyRaise.Query query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        return autonomy.CheckAsync(query.RepositoryAlias, query.Target, cancellationToken);
    }
}
