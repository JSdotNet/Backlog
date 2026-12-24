using Backlog.Modules.Inbox.Contracts;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Inbox;

public sealed class RenameListHandler(IInboxOrganizerRepository organizer)
    : ICommandHandler<RenameList.Command, Result>
{
    public async Task<Result> Handle(RenameList.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var name = (command.Name ?? string.Empty).Trim();
        if (name.Length == 0) return Result.Failure(InboxErrors.ListNeedsName);

        var lists = await organizer.ListListsAsync(cancellationToken).ConfigureAwait(false);
        var list = lists.FirstOrDefault(candidate => candidate.Id == command.ListId);
        if (list is null) return Result.Failure(InboxErrors.ListNotFound);

        var taken = lists.Any(sibling =>
            sibling.Id != list.Id
            && sibling.GroupId == list.GroupId
            && string.Equals(sibling.Name, name, StringComparison.OrdinalIgnoreCase));
        if (taken) return Result.Failure(InboxErrors.ListDuplicateName);

        if (list.Rename(name) is Failure) return Result.Failure(InboxErrors.ListNeedsName);

        await organizer.SaveListAsync(list, cancellationToken).ConfigureAwait(false);

        return Result.Success();
    }
}
