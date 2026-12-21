using Backlog.Modules.Events.Contracts;
using Backlog.Modules.Events.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Events;

public sealed class ListPendingAddressLookupsHandler(IKnowledgeEventRepository events)
    : IQueryHandler<ListPendingAddressLookups.Query, ListPendingAddressLookups.Response>
{
    public async Task<ListPendingAddressLookups.Response> Handle(ListPendingAddressLookups.Query query, CancellationToken cancellationToken = default) =>
        new(
        [
            .. (await events.ListAsync(cancellationToken).ConfigureAwait(false))
                .Where(e => EventInput.LookupDue(e) is not null)
                .Select(e => e.Id)
        ]);
}
