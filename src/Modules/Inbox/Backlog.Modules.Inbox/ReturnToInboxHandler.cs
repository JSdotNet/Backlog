using Backlog.Modules.Inbox.Contracts;
using Backlog.Modules.Inbox.Contracts.DataTransferObjects;
using Backlog.Modules.Inbox.Contracts.Services;
using Backlog.Modules.Inbox.Domain;
using Backlog.Modules.Inbox.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Inbox;

/// <summary>
/// Settles the backlog first and the item second, so a refusal changes
/// nothing: the backlog refuses the whole deletion when any entry the route
/// made has been started — it is past draft or ready — and the item stays
/// routed to all of them. An entry already gone is no reason to refuse.
/// </summary>
public sealed class ReturnToInboxHandler(
    IInboxItemRepository items,
    IInboxBacklogTarget target,
    TimeProvider clock)
    : ICommandHandler<ReturnToInbox.Command, Result>
{
    public async Task<Result> Handle(ReturnToInbox.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var item = await items.GetAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (item is null) return Result.Failure(InboxErrors.ItemNotFound);

        if (item.Routing is not { } routing)
        {
            return Result.Failure(InboxErrors.InvalidTransition(
                $"An item that is {item.Status.ToString().ToLowerInvariant()} cannot be returned from the backlog."));
        }

        // The entries taken back and the item reopened are one change set.
        using var change = TriageChangeSet.Begin(item.Title);

        if (command.DeleteTasks && routing.TaskIds.Count > 0)
        {
            var deleted = await target.DeleteRoutedTasksAsync(routing.TaskIds, command.MadeDone, cancellationToken).ConfigureAwait(false);
            if (deleted is Failure) return deleted;
        }

        item.ReturnFromBacklog(clock.GetUtcNow()).Expect("the return of a routed item");
        await items.SaveAsync(item, cancellationToken).ConfigureAwait(false);

        return Result.Success();
    }
}
