using Backlog.Modules.Devbook.Contracts;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Devbook;

/// <summary>Handles <see cref="SetSyncDirection.Command"/> over the direction map.</summary>
public sealed class SetSyncDirectionHandler(IDevbookSyncDirectionStore directions) : ICommandHandler<SetSyncDirection.Command, DevbookSyncStatement?>
{
    public Task<DevbookSyncStatement?> Handle(SetSyncDirection.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        return Task.FromResult(directions.Set(command.RepositoryAlias, command.Address, command.Direction, command.By));
    }
}
