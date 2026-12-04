using System.Security.Claims;

using Backlog.Desktop.UI.Mcp;
using Backlog.Infrastructure.Mcp;
using Backlog.SharedKernel.Mcp;

using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// The Manager grant's reach for a project manager (local ADR 0079 §2–§3): a grant token holding
/// <c>sessions:dispatch</c> calls <c>list_needs_you</c>, <c>answer_question</c> and
/// <c>start_session</c>, and no other herdr-mods tool; the delivery grant, the shared-token escape
/// hatch and the tokenless caller still cannot, whatever scopes they hold.
/// </summary>
public sealed class McpManagerAccessTests : IDisposable
{
    private readonly TemporaryDirectory _root = new("mcp-manager-access-tests");

    public void Dispose() => _root.Dispose();

    private static readonly IAuthorizationService Authorization = new ServiceCollection()
        .AddLogging()
        .AddMcpScopePolicies()
        .BuildServiceProvider()
        .GetRequiredService<IAuthorizationService>();

    /// <summary>Written out rather than read off <see cref="McpManagerAccess"/>.</summary>
    public static TheoryData<string> ManagerTools => ["list_needs_you", "answer_question", "start_session"];

    /// <summary>The herdr-mods tools the Manager grant stays without.</summary>
    public static TheoryData<string> StillRefused => ["set_dispatch_paused", "get_agent_limits", "set_kill_switch", "resume_repository", "devbook_post_note"];

    [Fact]
    public void The_list_is_the_three_tools_pinned_here_and_each_is_served()
    {
        Assert.Equal(["answer_question", "list_needs_you", "start_session"], McpManagerAccess.Tools.Order(StringComparer.Ordinal));
        Assert.All(McpManagerAccess.Tools, tool => Assert.Contains(tool, McpToolScopes.All.Keys));
    }

    [Theory]
    [MemberData(nameof(ManagerTools))]
    public async Task A_manager_grant_token_calls_each_tool_on_the_list(string tool)
    {
        var manager = await ManagerGrantAsync();

        Assert.True(await McpScopePolicies.AuthorizeToolAsync(Authorization, manager, tool));
    }

    [Theory]
    [MemberData(nameof(StillRefused))]
    public async Task A_manager_grant_token_is_still_refused_the_other_herdr_mods_tools(string tool)
    {
        var manager = await ManagerGrantAsync();

        Assert.False(await McpScopePolicies.AuthorizeToolAsync(Authorization, manager, tool));
    }

    [Theory]
    [MemberData(nameof(ManagerTools))]
    public async Task No_caller_without_a_manager_grant_token_is_admitted(string tool)
    {
        Assert.False(await McpScopePolicies.AuthorizeToolAsync(Authorization, Static("Backlog delivery", McpTokenRetirement.DeliveryScopes), tool));
        Assert.False(await McpScopePolicies.AuthorizeToolAsync(Authorization, McpScopePolicies.SharedTokenCaller, tool));
        Assert.False(await McpScopePolicies.AuthorizeToolAsync(Authorization, McpScopePolicies.Unauthenticated(McpScopes.UnauthenticatedOfferable), tool));

        // A static principal holding sessions:dispatch is not a grant token.
        var staticManager = Static("Manager", McpTokenRetirement.ManagerScopes);
        Assert.False(McpManagerAccess.Admits(staticManager, tool));
        Assert.False(McpManagerAccess.Admits(McpScopePolicies.Static(McpAudit.UnauthenticatedCaller, [McpScopes.SessionsDispatch]), tool));
    }

    [Fact]
    public void A_principal_without_an_identity_or_a_tool_is_admitted_nothing()
    {
        var anonymous = new ClaimsPrincipal(new ClaimsIdentity([new Claim(McpGrantClaims.Scope, McpScopes.SessionsDispatch)]));

        Assert.False(McpManagerAccess.Admits(anonymous, "answer_question"));
        Assert.False(McpManagerAccess.Admits(null, "answer_question"));
    }

    [Fact]
    public async Task A_name_outside_the_list_or_spelled_otherwise_is_not_admitted()
    {
        var manager = await ManagerGrantAsync();

        Assert.False(McpManagerAccess.Admits(manager, null));
        Assert.False(McpManagerAccess.Admits(manager, "ANSWER_QUESTION"));
        Assert.False(McpManagerAccess.Admits(manager, "set_kill_switch"));
    }

    private static ClaimsPrincipal Static(string name, IEnumerable<string> scopes) =>
        McpScopePolicies.Static($"{name} (g_test0000000000000)", scopes);

    /// <summary>The principal the broker puts on a call carrying a token minted for the Manager
    /// grant, as <see cref="McpTokenRetirement"/> makes it.</summary>
    private async Task<ClaimsPrincipal> ManagerGrantAsync()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 4, 9, 0, 0, TimeSpan.Zero));
        var store = new FailableMcpGrantStore(new FileMcpGrantStore(_root.Combine(FileMcpGrantStore.FileName)));
        var grant = store.Create(McpTokenRetirement.ManagerGrantName, McpTokenRetirement.ManagerScopes, McpTokenRetirement.CreatedBy);
        var tokens = new McpGrantTokens(store, clock);

        var minted = tokens.Mint(grant.Id);
        var validated = await tokens.ValidateAsync(minted.Token!.Value, TestContext.Current.CancellationToken);

        return validated.Principal!;
    }
}
