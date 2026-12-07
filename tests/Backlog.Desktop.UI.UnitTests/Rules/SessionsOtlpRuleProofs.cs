using Backlog.Desktop.UI.Mcp;
using JSdotNet.Domain.Rules;
using JSdotNet.Domain.Testing;

namespace Backlog.Desktop.UI.UnitTests.Rules;

/// <summary>
/// The proofs of the two Claude API Request Log rules <see cref="ClaudeCodeOtlpLogs"/>
/// declares (<c>.devbook/domain/sessions/domain.invariants.md#claude-api-request-log</c>,
/// local ADR 0079): each runs with its rule on and again knocked out, and passes only when the
/// knockout turns it red. Each is the test the chapter already names, run on a fresh instance
/// of its own class.
/// </summary>
public sealed class SessionsOtlpRuleProofs
{
    [ProofFact("sessions.claude-api-request-log.a-request-without-a-request-id-is-not-kept")]
    public void A_request_without_a_request_id_is_dropped() =>
        new ClaudeCodeOtlpLogsTests().A_request_without_a_request_id_is_dropped_because_it_could_not_be_stored_once();

    [ProofFact("sessions.claude-api-request-log.only-the-api-request-event-is-kept")]
    public void Another_event_with_a_request_id_is_dropped() =>
        new ClaudeCodeOtlpLogsTests().Another_event_with_a_request_id_is_still_dropped();
}

/// <summary>
/// The coverage gate (local ADR 0079 §4) for the Sessions rules the desktop shell declares.
/// Scoped to the Sessions context's rules, so a rule of another context the shell declares
/// later brings its own gate.
/// </summary>
public sealed class SessionsDesktopRulesAreProved() : RuleCoverageGate(typeof(ClaudeCodeOtlpLogs).Assembly)
{
    /// <inheritdoc />
    protected override bool Covers(RuleDescriptor rule) =>
        rule.Id.StartsWith("sessions.", StringComparison.Ordinal);
}
