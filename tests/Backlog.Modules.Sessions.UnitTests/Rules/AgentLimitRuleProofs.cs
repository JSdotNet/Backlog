using JSdotNet.Domain.Testing;

namespace Backlog.Modules.Sessions.UnitTests.Rules;

/// <summary>
/// The proving tests for the Agent Limits invariants a rule on <c>AgentLimits</c> enforces
/// (<c>.devbook/domain/sessions/domain.invariants.md#agent-limits</c>, local ADR 0079): each runs
/// with its rule on and again knocked out, and passes only when the knockout turns it red. Each
/// proof is the test the chapter already names, run on a fresh instance of its own class.
/// </summary>
public sealed class AgentLimitRuleProofs
{
    [ProofFact("sessions.agent-limits.a-held-request-is-not-started")]
    public void The_kill_switch_holds_every_request_before_any_other_limit() =>
        new AgentLimitsTests().The_kill_switch_holds_every_request_before_any_other_limit();

    [ProofFact("sessions.agent-limits.three-failures-in-a-row-pause-a-repository")]
    public void Three_failed_sessions_in_a_row_pause_the_repository() =>
        new AgentLimitsTests().Three_failed_sessions_in_a_row_pause_the_repository();
}
