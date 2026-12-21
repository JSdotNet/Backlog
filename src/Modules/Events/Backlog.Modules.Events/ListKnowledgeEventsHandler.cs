using Backlog.Modules.Events.Contracts;
using Backlog.Modules.Events.Domain;
using Backlog.Modules.Events.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Events;

public sealed class ListKnowledgeEventsHandler(IKnowledgeEventRepository events, IEventSeriesRepository series, TimeProvider clock)
    : IQueryHandler<ListKnowledgeEvents.Query, ListKnowledgeEvents.Response>
{
    public async Task<ListKnowledgeEvents.Response> Handle(ListKnowledgeEvents.Query query, CancellationToken cancellationToken = default)
    {
        var all = await events.ListAsync(cancellationToken).ConfigureAwait(false);
        var names = (await series.ListAsync(cancellationToken).ConfigureAwait(false)).ToDictionary(s => s.Id, s => s.Name);
        var today = DateOnly.FromDateTime(clock.GetLocalNow().DateTime);

        var upcoming = all.Where(e => !IsPast(e, today))
            .OrderBy(e => e.Start is null)
            .ThenBy(e => e.Start?.Date)
            .ThenBy(e => e.Start?.Time ?? TimeOnly.MinValue)
            .ThenBy(e => e.Title, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        var past = all.Where(e => IsPast(e, today))
            .OrderByDescending(e => (e.End ?? e.Start)?.Date)
            .ThenByDescending(e => e.Start?.Date)
            .ThenBy(e => e.Title, StringComparer.CurrentCultureIgnoreCase);

        KnowledgeEventSectionDto[] sections =
        [
            new(EventListSection.Upcoming, [.. upcoming.Zip(MapNumbers(upcoming), (e, number) => KnowledgeEventViews.Summary(e, names, number))]),
            new(EventListSection.Past, [.. past.Select(e => KnowledgeEventViews.Summary(e, names, mapNumber: null))])
        ];

        return new ListKnowledgeEvents.Response([.. sections.Where(section => section.Events.Count > 0)]);
    }

    /// <summary>Whether an event is over: its last day, the end or else the start, is before
    /// today. One still running today is not; an undated one never is.</summary>
    private static bool IsPast(KnowledgeEvent e, DateOnly today) =>
        (e.End ?? e.Start) is { } last && last.Date < today;

    /// <summary>The map number of each upcoming event, in list order: 1..n over those on the
    /// map, null for the rest (<c>domain.md#map-number</c>).</summary>
    private static IEnumerable<int?> MapNumbers(IEnumerable<KnowledgeEvent> upcoming)
    {
        var number = 0;
        foreach (var e in upcoming)
            yield return OnTheMap(e) ? ++number : null;
    }

    /// <summary>Whether an upcoming event takes a map number: it has a map point and is not
    /// Skipped (scope Q5). One already Attended or Harvested keeps its number (scope Q7).</summary>
    private static bool OnTheMap(KnowledgeEvent e) =>
        e.Place?.Point is not null && e.State != KnowledgeEventState.Skipped;
}
