namespace Backlog.Modules.Events.Contracts;

/// <summary>The <c>ListEventSeries</c> use case's request and answer, published so the Events pane's state sends it to
/// the handler it injects; its handler is the module's <c>ListEventSeriesHandler</c> (local ADR 0085 §6, §7).</summary>
public static class ListEventSeries
{
    /// <summary>Every series, in name order.</summary>
    public sealed record Query();

    /// <summary>The series, in name order.</summary>
    public sealed record Response(IReadOnlyList<EventSeriesDto> Series);
}
