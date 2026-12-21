using Backlog.Modules.Events.Contracts;
using Backlog.Modules.Events.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Events;

public sealed class GetKnowledgeEventHandler(IKnowledgeEventRepository events, KnowledgeEventViews views)
    : IQueryHandler<GetKnowledgeEvent.Query, Result<KnowledgeEventDto>>
{
    public async Task<Result<KnowledgeEventDto>> Handle(GetKnowledgeEvent.Query query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        if (await events.GetAsync(query.Id, cancellationToken).ConfigureAwait(false) is not { } found)
            return EventsErrors.KnowledgeEventNotFound(query.Id);

        return await views.ReadAsync(found, cancellationToken).ConfigureAwait(false);
    }
}
