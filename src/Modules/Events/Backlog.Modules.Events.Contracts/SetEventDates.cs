namespace Backlog.Modules.Events.Contracts;

/// <summary>The <c>SetEventDates</c> use case's request, published so the Events pane's state sends it to
/// the handler it injects; its handler is the module's <c>SetEventDatesHandler</c> (local ADR 0085 §6, §7).</summary>
public static class SetEventDates
{
    /// <summary>Sets the dates the person typed, with date source Typed, or clears them with a
    /// null start and end.</summary>
    public sealed record Command(Guid Id, EventDateDto? Start, EventDateDto? End) : IEventDatesSpec
    {
        /// <summary>Typed, as every date the pane takes is; none without a start.</summary>
        public DateSource? Source => Start is null ? null : DateSource.Typed;
    }
}
