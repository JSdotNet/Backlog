namespace Backlog.Modules.Events.Contracts;

/// <summary>The <c>SetEventTicket</c> use case's request, published so the Events pane's state sends it to
/// the handler it injects; its handler is the module's <c>SetEventTicketHandler</c> (local ADR 0085 §6, §7).</summary>
public static class SetEventTicket
{
    /// <summary>Sets whether the person holds a ticket, or clears it.</summary>
    public sealed record Command(Guid Id, TicketState? Ticket);
}
