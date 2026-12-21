namespace Backlog.Modules.Inbox.Contracts;

/// <summary>The <c>ResurfaceDueItems</c> use case's request, published so the screens and the other modules send it to the
/// handler they inject; its handler is the module's <c>ResurfaceDueItemsHandler</c> (local ADR 0085 §6, §7).</summary>
public static class ResurfaceDueItems
{
    /// <summary>
    /// The resurface sweep (.devbook/domain/inbox/domain.md#resurface-sweep): every deferred item whose review
    /// date is today or earlier returns to the queue as unprocessed. Answers how many moved. "Today" is the
    /// local date of the injected clock, since a review date is a day on the reader's calendar.
    /// </summary>
    public sealed record Command;

    /// <summary>How many deferred items came back to the queue.</summary>
    public sealed record Response(int Resurfaced);
}
