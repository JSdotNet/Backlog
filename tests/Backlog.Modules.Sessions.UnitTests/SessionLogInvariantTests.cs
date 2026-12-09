using Backlog.Modules.Sessions.Abstractions;

namespace Backlog.Modules.Sessions.UnitTests;

/// <summary>
/// The Session Log invariants that are a type's shape, with no branch a knockout could
/// switch off (<c>.devbook/domain/sessions/domain.invariants.md</c>, decision 31 of plan
/// <c>proven-domain-rules</c>): each claim is held by what the type can and cannot carry.
/// </summary>
public sealed class SessionLogInvariantTests
{
    /// <summary>A record that stops says nothing about why, so no state may claim the
    /// session failed. Waiting is read from the question relay, not from a file, and is
    /// the one member beyond what a session leaves on disk supports.</summary>
    [Fact]
    public void A_session_state_is_running_stalled_finished_or_waiting_and_never_failed()
    {
        var names = Enum.GetNames<AgentSessionState>();

        Assert.Equal(["Running", "Stalled", "Finished", "Waiting"], names);
        Assert.DoesNotContain(names, name => name.Contains("Fail", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Some evidence is only a file with a timestamp on it: that timestamp is
    /// the last activity, which every session therefore carries, while its start may be
    /// unknown.</summary>
    [Fact]
    public void A_session_always_carries_its_last_activity_while_its_start_may_be_unknown()
    {
        Assert.Equal(typeof(DateTimeOffset), typeof(AgentSession).GetProperty(nameof(AgentSession.LastActivityAt))!.PropertyType);
        Assert.Equal(typeof(DateTimeOffset?), typeof(AgentSession).GetProperty(nameof(AgentSession.StartedAt))!.PropertyType);
    }
}
