using Backlog.Modules.Factory.Contracts;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Factory;

/// <summary>Handles <see cref="ExportFactoryConfiguration.Command"/> over <see cref="IFactoryConfigurations"/>.</summary>
public sealed class ExportFactoryConfigurationHandler(IFactoryConfigurations configurations) : ICommandHandler<ExportFactoryConfiguration.Command, FactoryExportResult>
{
    public Task<FactoryExportResult> Handle(ExportFactoryConfiguration.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        return configurations.ExportAsync(command.RepositoryAlias, command.By, cancellationToken);
    }
}
