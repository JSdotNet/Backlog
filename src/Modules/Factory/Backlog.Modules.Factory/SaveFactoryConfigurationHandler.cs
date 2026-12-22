using Backlog.Modules.Factory.Contracts;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Factory;

/// <summary>Handles <see cref="SaveFactoryConfiguration.Command"/> over <see cref="IFactoryConfigurations"/>.</summary>
public sealed class SaveFactoryConfigurationHandler(IFactoryConfigurations configurations) : ICommandHandler<SaveFactoryConfiguration.Command, FactorySaveResult>
{
    public Task<FactorySaveResult> Handle(SaveFactoryConfiguration.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        return configurations.SaveAsync(command.RepositoryAlias, command.Configuration, command.By, cancellationToken);
    }
}
