using Backlog.Modules.Factory.Contracts;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Factory;

/// <summary>Handles <see cref="ReadFactoryConfiguration.Query"/> over <see cref="IFactoryConfigurations"/>.</summary>
public sealed class ReadFactoryConfigurationHandler(IFactoryConfigurations configurations) : IQueryHandler<ReadFactoryConfiguration.Query, FactoryConfigurationRead>
{
    public Task<FactoryConfigurationRead> Handle(ReadFactoryConfiguration.Query query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        return configurations.ReadAsync(query.RepositoryAlias, cancellationToken);
    }
}
