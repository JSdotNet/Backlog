using Backlog.Modules.Events.Contracts;
using Backlog.Modules.Events.Domain;

namespace Backlog.Modules.Events.UnitTests;

/// <summary>
/// The specs the aggregates' behaviours take (<see cref="IEventDatesSpec"/>, <see cref="IStartEventSeriesSpec"/>),
/// built from the values a test has at hand, so a test that sets dates or starts a series reads as it
/// always did. The module's own commands implement the same specs.
/// </summary>
internal static class DomainSpecs
{
    extension(KnowledgeEvent knowledgeEvent)
    {
        /// <summary>Sets the dates and where they came from, as the dates spec carries them.</summary>
        public Result SetDates(EventDate? start, EventDate? end, DateSource? source) =>
            knowledgeEvent.SetDates(new Dates(Dto(start), Dto(end), source));
    }

    extension(EventSeries)
    {
        /// <summary>Starts a series, as the start spec carries it.</summary>
        public static Result<EventSeries> Create(Guid id, string name, string? organiser, string? link) =>
            EventSeries.Create(id, new Series(name, organiser, link));
    }

    private static EventDateDto? Dto(EventDate? date) =>
        date is null ? null : new EventDateDto(date.Date, date.Time, date.UtcOffset);

    private sealed record Dates(EventDateDto? Start, EventDateDto? End, DateSource? Source) : IEventDatesSpec;

    private sealed record Series(string Name, string? Organiser, string? Link) : IStartEventSeriesSpec;
}
