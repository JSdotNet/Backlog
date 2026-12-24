using Backlog.Modules.Inbox.Contracts;
using Backlog.Modules.Inbox.Domain;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Inbox;

public sealed class RestoreItemHandler(IInboxItemRepository items, TimeProvider clock)
    : ICommandHandler<RestoreItem.Command, Result>
{
    public async Task<Result> Handle(RestoreItem.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var item = await items.GetAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (item is null) return Result.Failure(InboxErrors.ItemNotFound);

        var refused = item.Restore(clock.GetUtcNow()).AsInvalidTransition();
        if (refused is Failure) return refused;

        await items.SaveAsync(item, cancellationToken).ConfigureAwait(false);

        return Result.Success();
    }
}
