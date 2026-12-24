using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.Validation;

namespace Backlog.Modules.Events.Contracts;

/// <summary>The <c>AddDetailedKnowledgeEvent</c> use case's request, published so the Events pane's state and the agent's add_knowledge_event send it to
/// the handler they inject; its handler is the module's <c>AddDetailedKnowledgeEventHandler</c> (local ADR 0085 §6, §7).</summary>
public static class AddDetailedKnowledgeEvent
{
    /// <summary>Adds a Spotted event with every field <paramref name="Event"/> carries, in one save, its dates
    /// with date source Typed. A refusal writes nothing and carries the rule's code. The address is not
    /// looked up here: the pane's state sends it on once the save is answered, as after <c>SetEventPlace</c>.
    /// </summary>
    /// <remarks>Rule: .devbook/domain/events/requirements.md#requirement-an-assistant-adds-an-event-in-one-write</remarks>
    [ValidatableType]
    public sealed record Command([Required] NewKnowledgeEventDto Event);
}
