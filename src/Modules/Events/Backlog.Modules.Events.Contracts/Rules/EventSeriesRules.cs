using JSdotNet.Domain.Rules;

namespace Backlog.Modules.Events.Contracts.Rules;

/// <summary>
/// The rule an event series enforces (local ADR 0079), and the command that starts one asks before
/// its handler runs, published for the reason <see cref="KnowledgeEventFieldRules"/> is. Its id is the
/// chapter's <c>rule:</c>, the <c>[ProofFact]</c> that proves it, and the code of the
/// <see cref="Error"/> it refuses with.
/// </summary>
/// <remarks>Rule: .devbook/domain/events/domain.invariants.md#event-series</remarks>
public static class EventSeriesRules
{
    /// <summary>An event series has a name that is not empty, kept trimmed.</summary>
    public static readonly Guard<string> HasAName = Rule.Guard<string>(
        "events.event-series.has-a-name",
        name => name.Length > 0,
        "An event series needs a name.");
}
