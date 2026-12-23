namespace Backlog.Modules.Events.Contracts;

/// <summary>
/// The ways changing a knowledge event or an event series can be refused outside the domain's
/// own rules, named once. A rule the aggregates hold refuses with an <see cref="Error"/> coded by
/// its rule id (local ADR 0079), which <c>.devbook/domain/events/domain.invariants.md</c> gives
/// each invariant as its <c>rule:</c>, so a screen can match on that rather than on a message.
/// </summary>
public static partial class EventsErrors
{
    /// <summary>The code of the rule that holds a cost to an amount of zero or more with a
    /// currency: <see cref="Rules.KnowledgeEventFieldRules.CostNotNegativeWithCurrency"/>.</summary>
    public const string CostInvalidCode = "events.knowledge-event.cost-not-negative-with-currency";

    /// <summary>A cost a caller cannot hand to the module at all — a currency with no amount —
    /// refused under the cost rule's own code.</summary>
    public static Error CostInvalid(string reason) =>
        Error.Validation(CostInvalidCode, reason);
}
