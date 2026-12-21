namespace Backlog.Modules.Events.Contracts;

/// <summary>The <c>SetEventSeries</c> use case's request, published so the Events pane's state sends it to
/// the handler it injects; its handler is the module's <c>SetEventSeriesHandler</c> (local ADR 0085 §6, §7).</summary>
public static class SetEventSeries
{
    /// <summary>Names the event's series, or clears it with null; refused for an unknown series.</summary>
    public sealed record Command(Guid Id, Guid? SeriesId);
}
