namespace Backlog.Modules.Events.Contracts;

/// <summary>The <c>StartEventSeries</c> use case's request, published so the Events pane's state sends it to
/// the handler it injects; its handler is the module's <c>StartEventSeriesHandler</c> (local ADR 0085 §6, §7).</summary>
public static class StartEventSeries
{
    /// <summary>Starts a series. Refused for a blank name (<c>events.event-series.has-a-name</c>).</summary>
    public sealed record Command(string Name, string? Organiser = null, string? Link = null) : IStartEventSeriesSpec;
}
