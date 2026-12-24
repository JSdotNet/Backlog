using Backlog.Modules.Calendar.Contracts.DataTransferObjects;
using Backlog.Modules.Calendar.Contracts.Services;
using Backlog.SharedKernel;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Calendar.Services;

/// <summary>
/// The Events layer's read policy (local ADR 0099 §4): the last read, through
/// <see cref="GetCalendarEvents"/>, of <see cref="ICalendarEventReads"/>, and when the next one
/// is owed. Without a port nothing is offered or read.
/// </summary>
/// <remarks>
/// Read on arriving, after a feature switch and on a new day, never per render. Each arrival
/// starts <see cref="CalendarEventsDto.Off"/> so no Show events box is offered before its own
/// read says whether the Events area is on.
/// </remarks>
internal sealed class CalendarEventsLayer : ICalendarEventsLayer, IDisposable
{
    private readonly ICalendarEventReads? _events;
    private readonly IQueryHandler<GetCalendarEvents.Query, CalendarEventsDto>? _read;
    private readonly IAppFeatureSettings? _features;
    private bool _owed = true;
    private DateOnly? _readOn;

    /// <param name="events">The read port; null in a host composed without one.</param>
    /// <param name="read">The query a read is sent as; given with <paramref name="events"/>.</param>
    /// <param name="features">The feature switches, whose change owes a read.</param>
    public CalendarEventsLayer(
        ICalendarEventReads? events,
        IQueryHandler<GetCalendarEvents.Query, CalendarEventsDto>? read,
        IAppFeatureSettings? features)
    {
        if (events is not null) ArgumentNullException.ThrowIfNull(read);

        _events = events;
        _read = read;
        _features = features;
        if (_features is not null) _features.Changed += OnOwed;
    }

    public event Action? Changed;

    public bool Offered => _events is not null;

    public CalendarEventsDto Events { get; private set; } = CalendarEventsDto.Off;

    public bool Available => Offered && Events.Available;

    /// <summary>Owes a read, and is Off again until it lands: the layer outlives the
    /// surface, and the Events area may have been switched off while the Calendar was
    /// away, so the read it left with must not offer the box.</summary>
    public void Arrive()
    {
        _owed = true;
        Events = CalendarEventsDto.Off;
    }

    public Task ReadIfOwedAsync(DateOnly today, CancellationToken cancellationToken = default) =>
        _events is null || (!_owed && _readOn == today) ? Task.CompletedTask : ReadAsync(today, cancellationToken);

    public async Task ReadAsync(DateOnly today, CancellationToken cancellationToken = default)
    {
        if (_events is null || _read is null) return;

        // Settled before the await, so a second caller arriving while this read is out
        // does not read again.
        _owed = false;
        _readOn = today;

        try
        {
            Events = await _read.Handle(new GetCalendarEvents.Query(), cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // Events that cannot be read leave the tasks on the Calendar; the bars and
            // diamonds are what goes missing, not the month.
            Events = CalendarEventsDto.Empty;
        }
    }

    private void OnOwed()
    {
        _owed = true;
        Changed?.Invoke();
    }

    public void Dispose()
    {
        if (_features is not null) _features.Changed -= OnOwed;
    }
}
