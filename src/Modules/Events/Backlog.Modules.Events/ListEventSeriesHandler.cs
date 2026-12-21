using Backlog.Modules.Events.Contracts;
using Backlog.Modules.Events.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Events;

public sealed class ListEventSeriesHandler(IEventSeriesRepository series)
    : IQueryHandler<ListEventSeries.Query, ListEventSeries.Response>
{
    public async Task<ListEventSeries.Response> Handle(ListEventSeries.Query query, CancellationToken cancellationToken = default) =>
        new(
        [
            .. (await series.ListAsync(cancellationToken).ConfigureAwait(false))
                .OrderBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase)
                .Select(KnowledgeEventViews.SeriesDto)
        ]);
}
