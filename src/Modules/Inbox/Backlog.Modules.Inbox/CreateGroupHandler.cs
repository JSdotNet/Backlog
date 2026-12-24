using Backlog.Modules.Inbox.Contracts;
using Backlog.Modules.Inbox.Contracts.DataTransferObjects;
using Backlog.Modules.Inbox.Domain;
using Backlog.Modules.Inbox.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Inbox;

public sealed class CreateGroupHandler(IInboxOrganizerRepository organizer, TimeProvider clock)
    : ICommandHandler<CreateGroup.Command, Result<InboxGroupDto>>
{
    public async Task<Result<InboxGroupDto>> Handle(CreateGroup.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var name = (command.Name ?? string.Empty).Trim();
        if (name.Length == 0) return InboxErrors.GroupNeedsName;

        var groups = await organizer.ListGroupsAsync(cancellationToken).ConfigureAwait(false);
        if (groups.Any(group => string.Equals(group.Name, name, StringComparison.OrdinalIgnoreCase)))
            return InboxErrors.GroupDuplicateName;

        var created = InboxGroup.Create(
            name,
            groups.Count == 0 ? 0 : groups.Max(group => group.Order) + 1,
            clock.GetUtcNow());

        await organizer.SaveGroupAsync(created, cancellationToken).ConfigureAwait(false);

        return created.ToDto();
    }
}
