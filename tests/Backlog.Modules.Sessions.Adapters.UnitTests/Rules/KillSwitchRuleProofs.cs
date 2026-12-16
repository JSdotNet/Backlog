using Backlog.Modules.Sessions.Adapters.UnitTests.Mcp;
using JSdotNet.Domain.Testing;

namespace Backlog.Modules.Sessions.Adapters.UnitTests.Rules;

/// <summary>
/// The proving test for the kill switch's check-in answer
/// (<c>.devbook/domain/sessions/domain.invariants.md#agent-limits</c>, local ADR 0079): it runs
/// with the rule on and again knocked out, and passes only when the knockout turns it red. It is
/// the test the chapter already names, run on a fresh instance of its own class.
/// </summary>
public sealed class KillSwitchRuleProofs
{
    [ProofFact("sessions.agent-limits.the-kill-switch-answers-stop")]
    public Task A_dispatcher_check_in_is_answered_stop_while_the_kill_switch_is_on() =>
        new AgentLimitToolsTests().A_dispatcher_check_in_carries_the_limits_and_the_kill_switch_answers_stop();
}
