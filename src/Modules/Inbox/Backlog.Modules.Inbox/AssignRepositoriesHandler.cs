using Backlog.Modules.Inbox.Contracts;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Inbox;

public sealed class AssignRepositoriesHandler(IInboxItemRepository items)
    : ICommandHandler<AssignRepositories.Command, Result>
{
    public async Task<Result> Handle(AssignRepositories.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var item = await items.GetAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (item is null) return Result.Failure(InboxErrors.ItemNotFound);

        item.SetRepoIds(command.RepoIds);

        await items.SaveAsync(item, cancellationToken).ConfigureAwait(false);

        return Result.Success();
    }
}
