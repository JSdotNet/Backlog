using Backlog.Modules.Inbox.Abstractions.DataTransferObjects;
using Backlog.Modules.Inbox.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Inbox.Features.GetInbox;

/// <summary>Everything the pane draws: every item but a journal, every list, every group.</summary>
public sealed record GetInboxQuery;

/// <summary>
/// The snapshot. A journal item is left out: it is never triaged and never shows in the
/// queue, its lines reaching the Brain's day file instead (local ADR 0092 §15).
/// </summary>
public sealed class GetInboxQueryHandler(
    IInboxItemRepository items,
    IInboxOrganizerRepository organizer)
    : IQueryHandler<GetInboxQuery, InboxSnapshotDto>
{
    public async Task<InboxSnapshotDto> Handle(GetInboxQuery query, CancellationToken cancellationToken = default)
    {
        var all = await items.ListAsync(cancellationToken).ConfigureAwait(false);
        var lists = await organizer.ListListsAsync(cancellationToken).ConfigureAwait(false);
        var groups = await organizer.ListGroupsAsync(cancellationToken).ConfigureAwait(false);

        return new InboxSnapshotDto(
            [.. all.Where(item => !item.IsJournal).Select(item => item.ToDto())],
            [.. lists.Select(list => list.ToDto())],
            [.. groups.Select(group => group.ToDto())]);
    }
}
