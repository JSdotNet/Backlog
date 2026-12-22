using Backlog.Modules.Factory.Contracts;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Factory;

/// <summary>Handles <see cref="RaiseAutonomy.Command"/> over <see cref="IAutonomyLevelChanges"/>.</summary>
public sealed class RaiseAutonomyHandler(IAutonomyLevelChanges changes) : ICommandHandler<RaiseAutonomy.Command, AutonomyChangeResult>
{
    public Task<AutonomyChangeResult> Handle(RaiseAutonomy.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        return changes.RaiseAsync(command.RepositoryAlias, command.By, cancellationToken);
    }
}
