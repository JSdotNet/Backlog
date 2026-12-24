using Backlog.Modules.Inbox.Contracts;
using Backlog.Modules.Inbox.Domain;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Inbox;

public sealed class ResurfaceItemHandler(IInboxItemRepository items, TimeProvider clock)
    : ICommandHandler<ResurfaceItem.Command, Result>
{
    public async Task<Result> Handle(ResurfaceItem.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var item = await items.GetAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (item is null) return Result.Failure(InboxErrors.ItemNotFound);

        var refused = item.Resurface(clock.GetUtcNow()).AsInvalidTransition();
        if (refused is Failure) return refused;

        await items.SaveAsync(item, cancellationToken).ConfigureAwait(false);

        return Result.Success();
    }
}
