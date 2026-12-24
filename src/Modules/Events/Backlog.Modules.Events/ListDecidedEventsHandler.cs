using Backlog.Modules.Events.Contracts;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Events;

/// <summary>The events read contract, projected through <see cref="IKnowledgeEventReads"/> so no aggregate is
/// loaded to be read and none leaves the module. Transient: the Calendar's join is a singleton that sends it
/// from the root provider.</summary>
public sealed class ListDecidedEventsHandler(IKnowledgeEventReads reads)
    : IQueryHandler<ListDecidedEvents.Query, ListDecidedEvents.Response>
{
    public async Task<ListDecidedEvents.Response> Handle(ListDecidedEvents.Query query, CancellationToken cancellationToken = default) =>
        new(await reads.ListDecidedAsync(cancellationToken).ConfigureAwait(false));
}
