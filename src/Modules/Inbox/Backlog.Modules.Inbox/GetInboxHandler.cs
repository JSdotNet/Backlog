using Backlog.Modules.Inbox.Contracts;
using Backlog.Modules.Inbox.Contracts.DataTransferObjects;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Inbox;

/// <summary>
/// The snapshot, read through <see cref="IInboxReads"/>. A journal item is left out: it is never
/// triaged and never shows in the queue, its lines reaching the Brain's day file instead
/// (local ADR 0092 §15).
/// </summary>
public sealed class GetInboxHandler(IInboxReads reads) : IQueryHandler<GetInbox.Query, InboxSnapshotDto>
{
    public async Task<InboxSnapshotDto> Handle(GetInbox.Query query, CancellationToken cancellationToken = default)
    {
        var items = await reads.ListItemsAsync(cancellationToken).ConfigureAwait(false);
        var lists = await reads.ListListsAsync(cancellationToken).ConfigureAwait(false);
        var groups = await reads.ListGroupsAsync(cancellationToken).ConfigureAwait(false);

        return new InboxSnapshotDto(items, lists, groups);
    }
}
