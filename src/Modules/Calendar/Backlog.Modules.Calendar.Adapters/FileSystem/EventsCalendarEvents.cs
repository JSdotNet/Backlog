using Backlog.Modules.Calendar.Abstractions.DataTransferObjects;
using Backlog.Modules.Calendar.Abstractions.Services;
using Backlog.Modules.Events.Abstractions;
using Backlog.Modules.Events.Abstractions.DataTransferObjects;
using Backlog.Modules.Events.Abstractions.Services;
using Backlog.SharedKernel;

namespace Backlog.Modules.Calendar.Adapters.FileSystem;

/// <summary>
/// ADAPTER — answers <see cref="ICalendarEvents"/> (local ADR 0055 §2) from
/// <see cref="IKnowledgeEventReader"/>, putting the decided events in the Calendar's words; an
/// event with no start keeps its key dates but draws no bar.
/// </summary>
/// <remarks>
/// With the <c>events</c> area off, or no feature settings to ask, nothing is read: the flag
/// starts off, so the fail-closed answer is the area's own default.
/// </remarks>
public sealed class EventsCalendarEvents : ICalendarEvents
{
    private const string Online = "Online";

    private readonly IKnowledgeEventReader _reader;
    private readonly IAppFeatureSettings? _features;

    public EventsCalendarEvents(IKnowledgeEventReader reader, IAppFeatureSettings? features = null)
    {
        ArgumentNullException.ThrowIfNull(reader);

        _reader = reader;
        _features = features;
    }

    public async Task<CalendarEventsDto> ReadAsync(CancellationToken cancellationToken = default)
    {
        if (!EventsOn) return CalendarEventsDto.Off;

        var decided = await _reader.ListDecidedAsync(cancellationToken).ConfigureAwait(false);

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
