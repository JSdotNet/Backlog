using Backlog.Modules.Sessions.Abstractions;
using JSdotNet.Domain.Rules;
using JSdotNet.Domain.Testing;

namespace Backlog.Modules.Sessions.Adapters.UnitTests.Rules;

// The coverage gates (local ADR 0079 §4) for the Session Log, Delivery Run Recording and Stage
// Resolution rules this project proves. Each answers for its own share only: the rest of
// .devbook/domain/sessions/domain.invariants.md moves onto rules in a later step, and the
// Abstractions' row, title, waiting and merge rules are proved in
// Backlog.Modules.Sessions.UnitTests.

/// <summary>Every Session Log, Delivery Run Recording and Stage Resolution rule the Sessions adapters declare is proved.</summary>
public sealed class SessionsAdaptersRulesAreProved() : RuleCoverageGate(typeof(LocalAgentSessionSource).Assembly)
{
    /// <inheritdoc />
    protected override bool Covers(RuleDescriptor rule) => SessionsRuleScope.Chapters(rule);
}

/// <summary>The Session Log and Stage Resolution rules on the catalog, the query, the record and the stage execution the Sessions Abstractions declare are proved.</summary>
public sealed class SessionsAbstractionsRulesAreProved() : RuleCoverageGate(typeof(AgentSessionCatalog).Assembly)
{
    private static readonly Type[] Holders =
    [
        typeof(AgentSessionCatalog), typeof(AgentSessionQuery), typeof(AgentSessionRecords),
        typeof(DeliveryRunStageResolution), typeof(DeliveryRunStageExecution)
    ];

    /// <inheritdoc />
    protected override bool Covers(RuleDescriptor rule) => SessionsRuleScope.Chapters(rule) && Holders.Contains(rule.DeclaringType);
}

internal static class SessionsRuleScope
{
    private static readonly string[] Prefixes =
        ["sessions.session-log.", "sessions.delivery-run-recording.", "sessions.stage-resolution."];

    /// <summary>Whether the rule is one of the three chapters this step moved.</summary>
    public static bool Chapters(RuleDescriptor rule) =>
        Prefixes.Any(prefix => rule.Id.StartsWith(prefix, StringComparison.Ordinal));
}
