using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Inbox.Features.ResurfaceDueItems;

/// <summary>
/// The resurface sweep (.devbook/domain/inbox/domain.md#resurface-sweep): every deferred item whose review
/// date is today or earlier returns to the queue as unprocessed. Answers how many moved. "Today" is the
/// local date of the injected clock, since a review date is a day on the reader's calendar.
/// </summary>
public sealed record ResurfaceDueItemsCommand;

public sealed class ResurfaceDueItemsCommandHandler(IInboxItemRepository items, TimeProvider clock)
    : ICommandHandler<ResurfaceDueItemsCommand, Result<int>>
{
    public async Task<Result<int>> Handle(ResurfaceDueItemsCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var now = clock.GetUtcNow();
        var today = DateOnly.FromDateTime(clock.GetLocalNow().DateTime);
        var resurfaced = 0;

        foreach (var item in await items.ListAsync(cancellationToken).ConfigureAwait(false))
        {
            if (!item.ResurfaceIfDue(today, now)) continue;

            await items.SaveAsync(item, cancellationToken).ConfigureAwait(false);
            resurfaced++;
        }

        return Result.Success(resurfaced);
    }
}
