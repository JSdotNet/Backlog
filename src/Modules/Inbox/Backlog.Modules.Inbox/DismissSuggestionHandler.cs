using Backlog.Modules.Inbox.Contracts;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Inbox;

/// <summary>Records the refusal on the item, so Classification never offers that
/// suggestion for it again. Idempotent: a refusal already recorded writes
/// nothing.</summary>
public sealed class DismissSuggestionHandler(IInboxItemRepository items)
    : ICommandHandler<DismissSuggestion.Command, Result>
{
    public async Task<Result> Handle(DismissSuggestion.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (string.IsNullOrWhiteSpace(command.Key)) return Result.Failure(InboxErrors.SuggestionKeyRequired);

        var item = await items.GetAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (item is null) return Result.Failure(InboxErrors.ItemNotFound);

        if (item.DismissSuggestion(command.Key))
        {
            await items.SaveAsync(item, cancellationToken).ConfigureAwait(false);
        }

        return Result.Success();
    }
}
