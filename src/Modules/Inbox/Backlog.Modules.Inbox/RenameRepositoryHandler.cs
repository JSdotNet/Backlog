using Backlog.Modules.Inbox.Contracts;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Inbox;



/// <summary>Runs the rewrite and answers how many items it changed, so the
/// settings screen that asked has a number for its status line.</summary>
public sealed class RenameRepositoryHandler(IInboxItemRepository items)
    : ICommandHandler<RenameRepository.Command, Result<RenameRepository.Response>>
{
    public async Task<Result<RenameRepository.Response>> Handle(RenameRepository.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (string.IsNullOrWhiteSpace(command.OldId) || string.IsNullOrWhiteSpace(command.NewId))
        {
            return RenameRepository.Command.BlankId;
        }

        if (string.Equals(command.OldId.Trim(), command.NewId.Trim(), StringComparison.OrdinalIgnoreCase)) return new RenameRepository.Response(0);

        // Snapshotted before the loop saves into the store it read from.
        var stored = (await items.ListAsync(cancellationToken).ConfigureAwait(false)).ToList();
        var changed = 0;

        foreach (var item in stored)
        {
            if (!item.RenameRepository(command.OldId.Trim(), command.NewId.Trim())) continue;

            await items.SaveAsync(item, cancellationToken).ConfigureAwait(false);
            changed++;
        }

        return new RenameRepository.Response(changed);
    }
}
