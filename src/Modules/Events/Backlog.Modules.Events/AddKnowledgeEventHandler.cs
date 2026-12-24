using Backlog.Modules.Events.Contracts;
using Backlog.Modules.Events.Domain;
using Backlog.Modules.Events.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Events;

public sealed class AddKnowledgeEventHandler(
    IKnowledgeEventRepository events,
    IEventSeriesRepository series,
    KnowledgeEventViews views,
    TimeProvider clock)
    : ICommandHandler<AddKnowledgeEvent.Command, Result<KnowledgeEventDto>>
{
    public async Task<Result<KnowledgeEventDto>> Handle(AddKnowledgeEvent.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (command.SeriesId is { } named && await series.GetAsync(named, cancellationToken).ConfigureAwait(false) is null)
            return EventsErrors.SeriesNotFound(named);

        var created = KnowledgeEvent.Create(Guid.CreateVersion7(clock.GetUtcNow()), command.Title);
        return created switch
        {
            Ok<KnowledgeEvent>(var added) => await SavedAsync(added).ConfigureAwait(false),
            Failure failure => failure,
        };

        async Task<Result<KnowledgeEventDto>> SavedAsync(KnowledgeEvent added)
        {
            var refusedVerdict = added.SetSeries(command.SeriesId);
            if (refusedVerdict is Failure refusedFailure) return refusedFailure;

            await events.SaveAsync(added, cancellationToken).ConfigureAwait(false);
            return await views.ReadAsync(added, cancellationToken).ConfigureAwait(false);
        }
    }
}
