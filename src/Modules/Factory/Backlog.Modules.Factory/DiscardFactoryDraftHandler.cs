using Backlog.Modules.Factory.Contracts;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Factory;

/// <summary>Handles <see cref="DiscardFactoryDraft.Command"/> over <see cref="IFactoryConfigurations"/>.</summary>
public sealed class DiscardFactoryDraftHandler(IFactoryConfigurations configurations) : ICommandHandler<DiscardFactoryDraft.Command, FactoryConfigurationRead>
{
    public Task<FactoryConfigurationRead> Handle(DiscardFactoryDraft.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        return configurations.DiscardDraftAsync(command.RepositoryAlias, cancellationToken);
    }
}
