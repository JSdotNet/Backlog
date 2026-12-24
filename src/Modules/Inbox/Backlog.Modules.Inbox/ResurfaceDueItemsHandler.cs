using Backlog.Modules.Inbox.Contracts;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Inbox;



public sealed class ResurfaceDueItemsHandler(IInboxItemRepository items, TimeProvider clock)
    : ICommandHandler<ResurfaceDueItems.Command, Result<ResurfaceDueItems.Response>>
{
    public async Task<Result<ResurfaceDueItems.Response>> Handle(ResurfaceDueItems.Command command, CancellationToken cancellationToken = default)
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

        return new ResurfaceDueItems.Response(resurfaced);
    }
}
