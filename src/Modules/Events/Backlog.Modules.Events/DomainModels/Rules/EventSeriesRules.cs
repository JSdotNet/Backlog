using JSdotNet.Domain.Rules;

namespace Backlog.Modules.Events.DomainModels.Rules;

/// <summary>
/// The rule the <see cref="EventSeries"/> enforces: the invariant of
/// <c>.devbook/domain/events/domain.invariants.md#event-series</c> (local ADR 0079). Its id is the
/// chapter's <c>rule:</c>, the <c>[ProofFact]</c> that proves it, and the code of the
/// <see cref="Error"/> it refuses with.
/// </summary>
public static class EventSeriesRules
{
    /// <summary>An event series has a name that is not empty, kept trimmed.</summary>
    public static readonly Guard<string> HasAName = Rule.Guard<string>(
        "events.event-series.has-a-name",
        name => name.Length > 0,
        "An event series needs a name.");
}
