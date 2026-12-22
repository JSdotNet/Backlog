using Backlog.Modules.Events.Contracts.DataTransferObjects;

namespace Backlog.Modules.Events.Contracts;

/// <summary>
/// The <c>ListDecidedEvents</c> use case's request and answer, published so another context sends it to the
/// handler it injects; its handler is the module's <c>ListDecidedEventsHandler</c> (local ADR 0085 §6, §7).
/// The events read contract (local ADR 0101 §7, <c>.devbook/domain/events/context.md</c>): the decided events
/// and their key dates, for a context that shows them and never changes them — the Calendar, through a read
/// port of its own that its join answers over this one.
/// <para>
/// Read-only by design: a sender never reaches the aggregate or its repository, so the Events context's
/// rules hold wherever its events are shown.
/// </para>
/// </summary>
public static class ListDecidedEvents
{
    /// <summary>
    /// Every decided event — Considering, Going, Attended or Harvested — in the order the events were
    /// first saved. Spotted and Skipped are left out, so nothing the person has not weighed up reaches
    /// another context.
    /// </summary>
    public sealed record Query;

    /// <summary>The decided events, in the order they were first saved.</summary>
    public sealed record Response(IReadOnlyList<DecidedEventDto> Events);
}
