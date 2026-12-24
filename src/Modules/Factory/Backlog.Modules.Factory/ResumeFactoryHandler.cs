using Backlog.Modules.Factory.Contracts;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Factory;

/// <summary>Handles <see cref="ResumeFactory.Command"/> over <see cref="IFactoryPauses"/>.</summary>
public sealed class ResumeFactoryHandler(IFactoryPauses pauses) : ICommandHandler<ResumeFactory.Command, bool>
{
    public Task<bool> Handle(ResumeFactory.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        return pauses.ResumeAsync(command.RepositoryAlias, cancellationToken);
    }
}
