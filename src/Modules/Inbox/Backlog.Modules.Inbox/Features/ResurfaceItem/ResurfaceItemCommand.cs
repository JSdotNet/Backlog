using Backlog.Modules.Inbox.Abstractions;
using Backlog.Modules.Inbox.DomainModels;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Inbox.Features.ResurfaceItem;

/// <summary>Returns a deferred item to the queue now, whatever its review date —
/// the only way back for a deferral that has none.</summary>
public sealed record ResurfaceItemCommand(Guid Id);

public sealed class ResurfaceItemCommandHandler(IInboxItemRepository items, TimeProvider clock)
    : ICommandHandler<ResurfaceItemCommand, Result>
{
    public async Task<Result> Handle(ResurfaceItemCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var item = await items.GetAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (item is null) return Result.Failure(InboxErrors.ItemNotFound);

        var refused = item.Resurface(clock.GetUtcNow()).AsInvalidTransition();
        if (refused is Error or Failure) return refused;

        await items.SaveAsync(item, cancellationToken).ConfigureAwait(false);

        return Result.Success();
    }
}
