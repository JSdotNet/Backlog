using Backlog.Modules.Inbox.Contracts;
using Backlog.Modules.Inbox.Domain;
using Backlog.Modules.Inbox.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Inbox;

public sealed class DeferItemHandler(IInboxItemRepository items, TimeProvider clock)
    : ICommandHandler<DeferItem.Command, Result>
{
    public async Task<Result> Handle(DeferItem.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var item = await items.GetAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (item is null) return Result.Failure(InboxErrors.ItemNotFound);

        using var change = TriageChangeSet.Begin(item.Title);

        var refused = item.Defer(command.Until, clock.GetUtcNow()).AsInvalidTransition();
        if (refused is Failure) return refused;

        await items.SaveAsync(item, cancellationToken).ConfigureAwait(false);

        return Result.Success();
    }
}
