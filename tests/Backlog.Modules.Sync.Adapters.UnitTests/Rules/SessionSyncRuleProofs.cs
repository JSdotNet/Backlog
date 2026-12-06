using Backlog.Modules.Sync.Adapters.Sessions;
using JSdotNet.Domain.Rules;
using JSdotNet.Domain.Testing;

namespace Backlog.Modules.Sync.Adapters.UnitTests.Rules;

/// <summary>
/// The proof of <c>sessions.session-log.only-the-gathering-environment-writes-a-session-record</c>
/// (<c>.devbook/domain/sessions/domain.invariants.md#session-log</c>, local ADR 0079), which
/// <see cref="SessionSyncSession"/> declares: run with the rule on and again knocked out, it
/// passes only when the knockout turns it red. The proof is the test the chapter already
/// names, run on a fresh instance of its own class, because that class drives the session
/// over a scripted wire and the rule is only honestly seen in the body that would have gone out.
/// </summary>
public sealed class SessionSyncRuleProofs
{
    [ProofFact("sessions.session-log.only-the-gathering-environment-writes-a-session-record")]
    public Task A_replicated_session_is_never_pushed() =>
        new SessionSyncSessionTests().A_replicated_session_is_never_pushed();
}

/// <summary>
/// The coverage gate (local ADR 0079 §4) for the Session Log rule the Sync adapters declare.
/// Scoped to the Sessions context's rules, so a Sync rule of a later step brings its own gate.
/// </summary>
public sealed class SessionSyncRulesAreProved() : RuleCoverageGate(typeof(SessionSyncSession).Assembly)
{
    /// <inheritdoc />
    protected override bool Covers(RuleDescriptor rule) =>
        rule.Id.StartsWith("sessions.session-log.", StringComparison.Ordinal);
}
