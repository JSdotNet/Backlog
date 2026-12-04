using Backlog.Desktop.UI.Shell;
using Backlog.SharedKernel.Mcp;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// <c>herdr:mods</c> is held by the Herdr mods grant the app makes on start alone
/// (<see cref="McpScopes.AppOnly"/>): the Agents card draws it locked, never writes it onto a grant
/// that lacks it — through Add agent or Edit scopes — keeps it on the grant that holds it, and the
/// request window never shows it switched on.
/// </summary>
public sealed class McpAppOnlyScopeCardTests
{
    [Fact]
    public void The_app_only_scope_is_app_only_and_drawn_locked_with_whose_it_is()
    {
        Assert.Equal([McpScopes.HerdrMods], McpScopes.AppOnly);
        Assert.True(McpScopes.IsAppOnly(McpScopes.HerdrMods));
        Assert.False(McpScopes.IsAppOnly(McpScopes.WorkRead));
        Assert.False(McpScopes.IsAppOnly(null));

        Assert.Contains(McpScopes.HerdrMods, McpAgents.Locked);
        var option = Assert.Single(McpAgents.Scopes, scope => scope.Name == McpScopes.HerdrMods);
        Assert.True(option.Locked);
        Assert.Contains("Herdr mods grant", option.Description, StringComparison.Ordinal);
    }

    /// <summary>Add agent writes <c>Writable(switches)</c> with nothing held: the scope is dropped.</summary>
    [Fact]
    public void Add_agent_never_writes_the_app_only_scope()
    {
        Assert.Equal([McpScopes.WorkRead], McpAgents.Writable([McpScopes.WorkRead, McpScopes.HerdrMods]));
    }

    /// <summary>Edit scopes writes <c>Writable(switches, held)</c>: switching it on for a grant that
    /// lacks it writes nothing new, and another switch on the Herdr mods grant keeps it.</summary>
    [Fact]
    public void Edit_scopes_never_adds_the_app_only_scope_and_keeps_it_where_it_is_held()
    {
        string[] coding = [McpScopes.WorkRead];
        Assert.Equal(coding, McpAgents.Writable([.. coding, McpScopes.HerdrMods], coding));

        string[] mods = [McpScopes.HerdrMods];
        Assert.Equal(
            McpAgents.Ordered([McpScopes.WorkRead, McpScopes.HerdrMods]),
            McpAgents.Writable([.. mods, McpScopes.WorkRead], mods));
    }

    [Fact]
    public void The_request_window_never_shows_the_app_only_scope_switched_on()
    {
        var request = new McpAccessRequest(
            "r_1", "g_1", McpAccessRequestKind.Register, "Coding agent",
            [McpScopes.WorkRead, McpScopes.HerdrMods, McpScopes.AgentsGrant],
            null, null, DateTimeOffset.UnixEpoch, McpAccessRequestState.Open, null, []);

        Assert.Equal([McpScopes.WorkRead], McpAgentRequests.Initial(request));
    }
}
