using JSdotNet.Domain.Testing;

namespace Backlog.Desktop.UI.UnitTests.Rules;

/// <summary>
/// The proof of the Session Request Queue rule the desktop shell declares on
/// <see cref="Backlog.Desktop.UI.Mcp.McpManagerAccess"/>
/// (<c>.devbook/domain/sessions/domain.invariants.md#session-request-queue</c>, local ADR 0079):
/// it runs with the rule on and again knocked out, and passes only when the knockout turns it
/// red. It is the test the chapter already names, run on a fresh instance of its own class;
/// <see cref="SessionsDesktopRulesAreProved"/> holds it to the gate.
/// </summary>
public sealed class SessionRequestAccessRuleProofs
{
    [ProofFact("sessions.session-request-queue.only-the-app-creates-a-request")]
    public async Task Only_the_grants_the_app_makes_reach_start_session()
    {
        using var tests = new McpManagerAccessTests();
        await tests.Only_the_grants_the_app_makes_reach_start_session();
    }
}
