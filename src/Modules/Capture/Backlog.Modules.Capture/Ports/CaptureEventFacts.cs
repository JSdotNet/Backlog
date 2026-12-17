namespace Backlog.Modules.Capture.Ports;

/// <summary>One end of an edition as the source wrote it: a date, plus a time and offset when given.</summary>
/// <remarks>
/// Not a <see cref="DateTimeOffset"/>: an invented midnight UTC would put a dated-only edition on the wrong day.
/// Term: .devbook/domain/capture/domain.md#event-facts
/// </remarks>
/// <param name="Date">The day, always known.</param>
/// <param name="Time">The time of day, or null when the source gave none.</param>
/// <param name="Offset">The time's UTC offset, or null when the source gave none (always null without a time).</param>
public sealed record CaptureEventDate(DateOnly Date, TimeOnly? Time = null, TimeSpan? Offset = null);

/// <summary>
/// What an event page capture read about the edition beyond its text: when, where, and the watched
/// page; each part optional. Carried on <see cref="CaptureFacts.Event"/> through the run untouched.
/// </summary>
/// <remarks>Term: .devbook/domain/capture/domain.md#event-facts</remarks>
/// <param name="Start">When the edition starts, or null when no date was found.</param>
/// <param name="End">When it ends, or null when the source gave no end or no date.</param>
/// <param name="Place">Where, as the page wrote it, or null when it said nothing.</param>
/// <param name="PageUrl">The watched page it was read from, not always the entry's own link.</param>
/// <param name="PageTitle">That page's title.</param>
public sealed record CaptureEventFacts(
    CaptureEventDate? Start,
    CaptureEventDate? End,
    string? Place,
    string? PageUrl,
    string? PageTitle);
