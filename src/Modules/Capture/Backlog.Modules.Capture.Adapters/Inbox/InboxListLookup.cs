using Backlog.Modules.Inbox.Contracts;
using Backlog.Modules.Inbox.Contracts.DataTransferObjects;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Capture.Adapters.Inbox;

/// <summary>The Inbox's lists, as the delivery needs them to file a capture by
/// name. Its own seam rather than the Inbox's <see cref="GetInbox"/> handler itself,
/// so the delivery's tests say which lists exist without standing up the snapshot.</summary>
internal interface IInboxListLookup
{
    Task<IReadOnlyList<InboxListDto>> ListsAsync(CancellationToken cancellationToken = default);
}

/// <summary>Answers <see cref="IInboxListLookup"/> from the Inbox's published
/// snapshot — the lists the side menu shows.</summary>
internal sealed class InboxListLookup(IQueryHandler<GetInbox.Query, InboxSnapshotDto> snapshot) : IInboxListLookup
{
    public async Task<IReadOnlyList<InboxListDto>> ListsAsync(CancellationToken cancellationToken = default) =>
        (await snapshot.Handle(new GetInbox.Query(), cancellationToken).ConfigureAwait(false)).Lists;
}
