using Backlog.Modules.Factory.Contracts;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Factory;

/// <summary>Handles <see cref="ProposeAutonomyPolicy.Command"/> over <see cref="IFactoryAutonomy"/>.</summary>
public sealed class ProposeAutonomyPolicyHandler(IFactoryAutonomy autonomy) : ICommandHandler<ProposeAutonomyPolicy.Command, AutonomySettingsResult>
{
    public Task<AutonomySettingsResult> Handle(ProposeAutonomyPolicy.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        return autonomy.SavePolicyAsync(command.RepositoryAlias, command.Limits, command.Switches, command.Reviewer, command.AutoMerge, command.By, cancellationToken);
    }
}
