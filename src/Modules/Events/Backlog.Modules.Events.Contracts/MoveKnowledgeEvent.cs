using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Events.Contracts;

/// <summary>The <c>MoveKnowledgeEvent</c> use case's request, published so the Events pane's state sends it to
/// the handler it injects; its handler is the module's <c>MoveKnowledgeEventHandler</c> (local ADR 0085 §6, §7).</summary>
public static class MoveKnowledgeEvent
{
    /// <summary>Moves the event forward, skipping states if need be. Into Harvested, the harvest task is
    /// completed and the Talk notes are filed into the Brain after the move is saved and before the event
    /// is read back; that is best effort, so a completion that fails is not the move's failure.</summary>
    [OutsideUnitOfWork("Into Harvested, completes the harvest task through the Tasks port and files the Talk notes into the Brain folder, neither of which may run inside the transaction.")]
    public sealed record Command(Guid Id, KnowledgeEventState Target);
}
