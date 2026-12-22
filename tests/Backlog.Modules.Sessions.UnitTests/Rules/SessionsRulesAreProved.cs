using Backlog.Modules.Sessions.Contracts;
using Backlog.Modules.Sessions.UI;
using JSdotNet.Domain.Rules;
using JSdotNet.Domain.Testing;

namespace Backlog.Modules.Sessions.UnitTests.Rules;

// The coverage gates (local ADR 0079 §4) for the Sessions rules this project proves. Every
// rule of .devbook/domain/sessions/domain.invariants.md and domain.session-log.invariants.md is
// answered for by exactly one gate: one per assembly that declares Sessions rules — the
// contracts, the module (its rules and its folded adapters, local ADR 0085 §8) and the pane.

/// <summary>Every Sessions rule the Sessions contracts declare is proved.</summary>
public sealed class SessionsContractsRulesAreProved() : RuleCoverageGate(typeof(SessionRow).Assembly)
{
    /// <inheritdoc />
    protected override bool Covers(RuleDescriptor rule) => SessionsRuleScope.IsSessions(rule);
}

/// <summary>Every Sessions rule the Sessions module declares — the question relay's and its
/// readers' and stores' — is proved.</summary>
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
