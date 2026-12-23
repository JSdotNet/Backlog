using Backlog.Modules.Events.Contracts.Rules;
using JSdotNet.Domain.Rules;
using JSdotNet.Validation;
using Microsoft.Extensions.Validation;

namespace Backlog.Modules.Events.Contracts;

/// <summary>The <c>RenameKnowledgeEvent</c> use case's request, published so the Events pane's state sends it to
/// the handler it injects; its handler is the module's <c>RenameKnowledgeEventHandler</c> (local ADR 0085 §6, §7).</summary>
public static class RenameKnowledgeEvent
{
    /// <summary>Renames the event; refused for a blank title (<c>events.knowledge-event.has-a-title</c>).</summary>
    [ValidatableType]
    public sealed record Command(Guid Id, [Rule<EventToRenameHasATitle>] string Title);
}

/// <summary>
/// Asks <see cref="KnowledgeEventFieldRules.HasATitle"/> about the title an event is renamed to, trimmed as the
/// event keeps it.
/// </summary>
public sealed class EventToRenameHasATitle : RuleAdapter<RenameKnowledgeEvent.Command, string>
{
    /// <inheritdoc />
    protected override Guard<string> Guard => KnowledgeEventFieldRules.HasATitle;

    /// <inheritdoc />
    protected override bool TryMap(RenameKnowledgeEvent.Command model, out string input)
    {
        ArgumentNullException.ThrowIfNull(model);
        input = model.Title?.Trim() ?? string.Empty;
        return true;
    }
}
