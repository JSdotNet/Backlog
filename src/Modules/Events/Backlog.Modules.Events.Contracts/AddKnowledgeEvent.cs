using Backlog.Modules.Events.Contracts.Rules;
using JSdotNet.Domain.Rules;
using JSdotNet.Validation;
using Microsoft.Extensions.Validation;

namespace Backlog.Modules.Events.Contracts;

/// <summary>The <c>AddKnowledgeEvent</c> use case's request, published so the Events pane's state sends it to
/// the handler it injects; its handler is the module's <c>AddKnowledgeEventHandler</c> (local ADR 0085 §6, §7).</summary>
public static class AddKnowledgeEvent
{
    /// <summary>Adds a Spotted event with <paramref name="Title"/> and, optionally, its series.
    /// Refused for a blank title (<c>events.knowledge-event.has-a-title</c>) and an unknown series.</summary>
    [ValidatableType]
    public sealed record Command([Rule<EventToAddHasATitle>] string Title, Guid? SeriesId = null);
}

/// <summary>
/// Asks <see cref="KnowledgeEventFieldRules.HasATitle"/> about the title a new event is given, trimmed as the
/// event keeps it.
/// </summary>
public sealed class EventToAddHasATitle : RuleAdapter<AddKnowledgeEvent.Command, string>
{
    /// <inheritdoc />
    protected override Guard<string> Guard => KnowledgeEventFieldRules.HasATitle;

    /// <inheritdoc />
    protected override bool TryMap(AddKnowledgeEvent.Command model, out string input)
    {
        ArgumentNullException.ThrowIfNull(model);
        input = model.Title?.Trim() ?? string.Empty;
        return true;
    }
}
