using Backlog.Modules.Sessions.Abstractions;
using JSdotNet.Domain.Rules;
using JSdotNet.Domain.Testing;

namespace Backlog.Modules.Sessions.Adapters.UnitTests.Rules;

// The coverage gates (local ADR 0079 §4) for the Sessions rules this project proves. Every
// rule of .devbook/domain/sessions/domain.invariants.md and domain.session-log.invariants.md is answered for by exactly one gate:
// the adapters' own rules here, the Abstractions' rules on the types this project's suites
// cover here, and every other Abstractions rule in Backlog.Modules.Sessions.UnitTests, whose
// SessionsAdaptersHeldRules holds the same list of types.

/// <summary>Every Sessions rule the Sessions adapters declare is proved.</summary>
public sealed class SessionsAdaptersRulesAreProved() : RuleCoverageGate(typeof(LocalAgentSessionSource).Assembly)
{
    /// <inheritdoc />
    protected override bool Covers(RuleDescriptor rule) => SessionsRuleScope.IsSessions(rule);
}

/// <summary>The Sessions rules on the catalog, the query, the record, the stage execution, the
/// costs, the baselines, the weekly usage and the desktop session ids the Sessions
/// Abstractions declare are proved.</summary>
public sealed class SessionsAbstractionsRulesAreProved() : RuleCoverageGate(typeof(AgentSessionCatalog).Assembly)
{
    private static readonly Type[] Holders =
    [
        typeof(AgentSessionCatalog), typeof(AgentSessionQuery), typeof(AgentSessionRecords),
        typeof(DeliveryRunStageResolution), typeof(DeliveryRunStageExecution),
        typeof(DeliveryRunCosts), typeof(ModelPriceTable), typeof(DeliveryRunBaselines),
        typeof(WeeklyUsage), typeof(DesktopSessionIds)
    ];

    /// <inheritdoc />
    protected override bool Covers(RuleDescriptor rule) => SessionsRuleScope.IsSessions(rule) && Holders.Contains(rule.DeclaringType);
}

internal static class SessionsRuleScope
{
    /// <summary>Whether the rule is one of the Sessions context's.</summary>
    public static bool IsSessions(RuleDescriptor rule) => rule.Id.StartsWith("sessions.", StringComparison.Ordinal);
}
