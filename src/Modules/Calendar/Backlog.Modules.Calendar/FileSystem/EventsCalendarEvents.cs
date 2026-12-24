using Backlog.Modules.Calendar.Contracts.DataTransferObjects;
using Backlog.Modules.Events.Contracts;
using Backlog.Modules.Events.Contracts.DataTransferObjects;
using Backlog.SharedKernel;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Calendar.FileSystem;

/// <summary>
/// ADAPTER — answers <see cref="ICalendarEventReads"/> (local ADR 0099 §2) from
/// Events' published <see cref="ListDecidedEvents"/>, putting the decided events in the Calendar's words; an
/// event with no start keeps its key dates but draws no bar.
/// </summary>
/// <remarks>
/// With the <c>events</c> area off, or no feature settings to ask, nothing is read: the flag
/// starts off, so the fail-closed answer is the area's own default.
/// </remarks>
public sealed class EventsCalendarEvents : ICalendarEventReads
{
    private const string Online = "Online";

    private readonly IQueryHandler<ListDecidedEvents.Query, ListDecidedEvents.Response> _reader;
    private readonly IAppFeatureSettings? _features;

    public EventsCalendarEvents(IQueryHandler<ListDecidedEvents.Query, ListDecidedEvents.Response> reader, IAppFeatureSettings? features = null)
    {
        ArgumentNullException.ThrowIfNull(reader);

        _reader = reader;
        _features = features;
    }

    public async Task<CalendarEventsDto> ReadAsync(CancellationToken cancellationToken = default)
    {
        if (!EventsOn) return CalendarEventsDto.Off;

        var decided = (await _reader.Handle(new ListDecidedEvents.Query(), cancellationToken).ConfigureAwait(false)).Events;

        return new CalendarEventsDto(
            [
                .. decided
                    .Where(knowledgeEvent => knowledgeEvent.Start is not null)
                    .Select(knowledgeEvent => new CalendarEventDto(
                        knowledgeEvent.Title,
                        knowledgeEvent.State.ToString(),
                        PlaceOf(knowledgeEvent),
                        knowledgeEvent.Start!.Value,
                        knowledgeEvent.End ?? knowledgeEvent.Start.Value,
                        Tentative: knowledgeEvent.State == KnowledgeEventState.Considering))
            ],
            [
                .. decided.SelectMany(knowledgeEvent => knowledgeEvent.KeyDates.Select(keyDate =>
                    new CalendarKeyDateDto(keyDate.Label, knowledgeEvent.Title, keyDate.Date)))
            ]);
    }

    private bool EventsOn => _features?.IsEnabled(EventsFeatures.Events) ?? false;

    private static string? PlaceOf(DecidedEventDto knowledgeEvent) =>
        knowledgeEvent.Venue ?? knowledgeEvent.Address ?? (knowledgeEvent.Online ? Online : null);
}
