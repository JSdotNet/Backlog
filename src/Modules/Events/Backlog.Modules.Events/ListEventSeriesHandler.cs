using Backlog.Modules.Events.Contracts;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Events;

/// <summary>The series, by name, projected through <see cref="IEventSeriesReads"/>.</summary>
public sealed class ListEventSeriesHandler(IEventSeriesReads series)
    : IQueryHandler<ListEventSeries.Query, ListEventSeries.Response>
{
    public async Task<ListEventSeries.Response> Handle(ListEventSeries.Query query, CancellationToken cancellationToken = default) =>
        new(
        [
            .. (await series.ListSeriesAsync(cancellationToken).ConfigureAwait(false))
                .OrderBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase)
        ]);
}
