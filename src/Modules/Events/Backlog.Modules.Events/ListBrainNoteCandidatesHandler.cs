using Backlog.Modules.Events.Contracts;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Events;

public sealed class ListBrainNoteCandidatesHandler(IEventBrainNotes brain)
    : IQueryHandler<ListBrainNoteCandidates.Query, ListBrainNoteCandidates.Response>
{
    public async Task<ListBrainNoteCandidates.Response> Handle(ListBrainNoteCandidates.Query query, CancellationToken cancellationToken = default) =>
        new(await brain.CandidatesAsync(cancellationToken).ConfigureAwait(false));
}
