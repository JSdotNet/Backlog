using Backlog.Modules.Factory.Contracts;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Factory;

/// <summary>Handles <see cref="SaveProtectedPaths.Command"/> over <see cref="IFactoryAutonomy"/>.</summary>
public sealed class SaveProtectedPathsHandler(IFactoryAutonomy autonomy) : ICommandHandler<SaveProtectedPaths.Command, AutonomySettingsResult>
{
    public Task<AutonomySettingsResult> Handle(SaveProtectedPaths.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        return Task.FromResult(autonomy.SaveProtectedPaths(command.RepositoryAlias, command.ProtectedPaths, command.By));
    }
}
