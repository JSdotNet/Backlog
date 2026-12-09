using Backlog.Modules.Sessions.Abstractions;
using Backlog.Modules.Sessions.UI;
using JSdotNet.Domain.Rules;
using JSdotNet.Domain.Testing;

namespace Backlog.Modules.Sessions.UnitTests.Rules;

// The coverage gates (local ADR 0079 §4) for the Sessions rules this project proves. Every
// rule of .devbook/domain/sessions/domain.invariants.md and domain.session-log.invariants.md is answered for by exactly one gate:
// the Abstractions' rules on the types SessionsAdaptersHeldRules names are proved in
// Backlog.Modules.Sessions.Adapters.UnitTests, whose suites cover those types, and the gates
// here answer for every other Sessions rule the Abstractions, the module and the pane declare.

/// <summary>Every Sessions rule the Sessions Abstractions declare, but those proved in
/// <c>Backlog.Modules.Sessions.Adapters.UnitTests</c>, is proved.</summary>
public sealed class SessionsAbstractionsRulesAreProvedHere() : RuleCoverageGate(typeof(SessionRow).Assembly)
{
    /// <inheritdoc />
    protected override bool Covers(RuleDescriptor rule) =>
        SessionsRuleScope.IsSessions(rule) && !SessionsAdaptersHeldRules.Holders.Contains(rule.DeclaringType);
}

/// <summary>Every Sessions rule the Sessions module declares — the question relay's — is proved.</summary>
public sealed class SessionsModuleRulesAreProved() : RuleCoverageGate(typeof(QuestionRelay).Assembly)
{
    /// <inheritdoc />
    protected override bool Covers(RuleDescriptor rule) => SessionsRuleScope.IsSessions(rule);
}

/// <summary>Every Sessions rule the Sessions pane declares is proved.</summary>
public sealed class SessionsPaneRulesAreProved() : RuleCoverageGate(typeof(SessionsPane).Assembly)
{
    /// <inheritdoc />
    protected override bool Covers(RuleDescriptor rule) => SessionsRuleScope.IsSessions(rule);
}

internal static class SessionsRuleScope
{
    /// <summary>Whether the rule is one of the Sessions context's.</summary>
    public static bool IsSessions(RuleDescriptor rule) => rule.Id.StartsWith("sessions.", StringComparison.Ordinal);
}

/// <summary>
/// The Abstractions types whose rules <c>Backlog.Modules.Sessions.Adapters.UnitTests</c>
/// proves: its <c>SessionsAbstractionsRulesAreProved</c> gate holds the same list, so a rule
/// on one of these types is answered for there and on any other type here.
/// </summary>
internal static class SessionsAdaptersHeldRules
{
    public static readonly Type[] Holders =
    [
        typeof(AgentSessionCatalog), typeof(AgentSessionQuery), typeof(AgentSessionRecords),
        typeof(DeliveryRunStageResolution), typeof(DeliveryRunStageExecution),
        typeof(DeliveryRunCosts), typeof(ModelPriceTable), typeof(DeliveryRunBaselines),
        typeof(WeeklyUsage), typeof(DesktopSessionIds)
    ];
}
