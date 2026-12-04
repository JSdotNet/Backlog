using Backlog.Modules.Sessions.Abstractions;
using JSdotNet.Domain.Rules;
using JSdotNet.Domain.Testing;

namespace Backlog.Modules.Sessions.UnitTests.Rules;

/// <summary>
/// The coverage gate (local ADR 0079 §4) for the Session Log rules the Sessions Abstractions
/// declare on the row, its title, the waiting reading, the run and the merge. The assembly's
/// other rules are proved in <c>Backlog.Modules.Sessions.Adapters.UnitTests</c>, and the rest
/// of <c>.devbook/domain/sessions/domain.invariants.md</c> moves onto rules in a later step,
/// so this gate answers for its own share only.
/// </summary>
public sealed class SessionLogRulesAreProved() : RuleCoverageGate(typeof(SessionRow).Assembly)
{
    private static readonly Type[] Holders =
        [typeof(WaitingQuestions), typeof(SessionRow), typeof(SessionTitles), typeof(DeliveryRunMerging), typeof(DeliveryRun)];

    /// <inheritdoc />
    protected override bool Covers(RuleDescriptor rule) =>
        rule.Id.StartsWith("sessions.session-log.", StringComparison.Ordinal) && Holders.Contains(rule.DeclaringType);
}
