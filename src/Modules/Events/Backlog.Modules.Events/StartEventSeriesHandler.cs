using Backlog.Modules.Events.Contracts;
using Backlog.Modules.Events.Domain;
using Backlog.Modules.Events.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Events;

public sealed class StartEventSeriesHandler(IEventSeriesRepository series, TimeProvider clock)
    : ICommandHandler<StartEventSeries.Command, Result<EventSeriesDto>>
{
    public async Task<Result<EventSeriesDto>> Handle(StartEventSeries.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var created = EventSeries.Create(Guid.CreateVersion7(clock.GetUtcNow()), command);
        return created switch
        {
            Ok<EventSeries>(var started) => await SavedAsync(started).ConfigureAwait(false),
            Failure failure => failure,
        };

        async Task<Result<EventSeriesDto>> SavedAsync(EventSeries started)
        {
            await series.SaveAsync(started, cancellationToken).ConfigureAwait(false);
            return KnowledgeEventViews.SeriesDto(started);
        }
    }
}
