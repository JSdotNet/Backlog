using Backlog.Modules.Inbox.Contracts;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Inbox;

public sealed class RenameGroupHandler(IInboxOrganizerRepository organizer)
    : ICommandHandler<RenameGroup.Command, Result>
{
    public async Task<Result> Handle(RenameGroup.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var name = (command.Name ?? string.Empty).Trim();
        if (name.Length == 0) return Result.Failure(InboxErrors.GroupNeedsName);

        var groups = await organizer.ListGroupsAsync(cancellationToken).ConfigureAwait(false);
        var group = groups.FirstOrDefault(candidate => candidate.Id == command.GroupId);
        if (group is null) return Result.Failure(InboxErrors.GroupNotFound);

        var taken = groups.Any(other =>
            other.Id != group.Id && string.Equals(other.Name, name, StringComparison.OrdinalIgnoreCase));
        if (taken) return Result.Failure(InboxErrors.GroupDuplicateName);

        if (group.Rename(name) is Failure) return Result.Failure(InboxErrors.GroupNeedsName);

        await organizer.SaveGroupAsync(group, cancellationToken).ConfigureAwait(false);

        return Result.Success();
    }
}
