using Backlog.Modules.Factory.Contracts;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Factory;

/// <summary>Handles <see cref="LowerAutonomy.Command"/> over <see cref="IAutonomyLevelChanges"/>.</summary>
public sealed class LowerAutonomyHandler(IAutonomyLevelChanges changes) : ICommandHandler<LowerAutonomy.Command, AutonomyChangeResult>
{
    public Task<AutonomyChangeResult> Handle(LowerAutonomy.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        return Task.FromResult(changes.Lower(command.RepositoryAlias, command.Target, command.By));
    }
}
