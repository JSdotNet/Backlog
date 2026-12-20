using System.Security.Claims;

using Backlog.Desktop.UI.Mcp;
using Backlog.Infrastructure.Mcp;
using Backlog.SharedKernel.Mcp;

using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// The herdr mods' grant on the MCP listener (local ADR 0093 §11): a grant holding
/// <c>herdr:mods</c> alone calls the fixed tool list <see cref="McpModAccess"/> names and nothing
/// else — every other tool the catalog serves, <c>request_access</c> and every route but
/// <c>/mcp</c> are refused — and the seven tools it brought are refused to every other grant the
/// app makes, to the shared-token escape hatch and to the tokenless caller.
/// </summary>
public sealed class McpModAccessTests : IDisposable
{
    private readonly TemporaryDirectory _root = new("mcp-mod-access-tests");

    public void Dispose() => _root.Dispose();

    private static readonly IAuthorizationService Authorization = new ServiceCollection()
        .AddLogging()
        .AddMcpScopePolicies()
        .BuildServiceProvider()
        .GetRequiredService<IAuthorizationService>();

    /// <summary>The 27 tools the grant may call, written out rather than read off
    /// <see cref="McpModAccess"/>: a test that compared the list with itself would assert nothing.</summary>
    private static readonly string[] Allowed =
    [
        "find_item", "read_item", "list_entries",
        "get_plan_items", "get_planned_work", "get_roadmap",
        "list_goals",
        "list_session_requests", "list_deliveries",
        "list_sessions",
        "list_runs", "get_run",
        "read_knowledge_chapter", "list_knowledge_contexts", "list_knowledge_chapters", "devbook_list_notes", "list_annotations",
        "devbook_get_state",
        "list_needs_you",
        "list_repositories",
        "devbook_post_note", "answer_question", "start_session", "set_dispatch_paused",
        "get_agent_limits", "set_kill_switch", "resume_repository",
    ];

    /// <summary>The seven tools the grant brought, each under its own scope.</summary>
    private static readonly string[] HerdrModsTools = ["list_needs_you", "answer_question", "start_session", "set_dispatch_paused", "get_agent_limits", "set_kill_switch", "resume_repository"];

    public static TheoryData<string> AllowedTools => [.. Allowed];

    /// <summary>Every other tool the catalog serves, and <c>request_access</c>: computed, so a tool
    /// added later is refused to the grant until somebody adds it to the list.</summary>
    public static TheoryData<string> RefusedTools =>
    [
        .. McpToolScopes.All.Keys
            .Concat(McpToolScopes.RequesterTools)
            .Append("request_access")
            .Distinct(StringComparer.Ordinal)
            .Where(tool => !Allowed.Contains(tool, StringComparer.Ordinal))
            .Order(StringComparer.Ordinal)
    ];

    public static TheoryData<string> NewTools => [.. HerdrModsTools];

    [Fact]
    public void The_list_is_the_one_pinned_here_and_every_name_is_served()
    {
        Assert.Equal(Allowed.Order(StringComparer.Ordinal), McpModAccess.Tools.Order(StringComparer.Ordinal));
        Assert.Equal(27, McpModAccess.Tools.Count);
        Assert.Empty(McpModAccess.ReadTools.Intersect(McpModAccess.WriteTools));
        Assert.All(Allowed, tool => Assert.Contains(tool, McpToolScopes.All.Keys));
    }

    /// <summary>The list passes a tool's own policy and nothing more: an argument that needs a
    /// scope beyond its tool's is still asked. No listed tool has one today; one added later is a
    /// failing test here, so its scope is decided rather than skipped.</summary>
    [Fact]
    public void No_listed_tool_has_an_argument_scope()
    {
        Assert.DoesNotContain(McpToolScopes.ArgumentScopes, argument => Allowed.Contains(argument.Tool, StringComparer.OrdinalIgnoreCase));
    }

    [Theory]
    [MemberData(nameof(AllowedTools))]
    public async Task A_herdr_mods_grant_calls_each_tool_on_its_list(string tool)
    {
        var mods = await HerdrModsGrantAsync();

        Assert.True(await McpScopePolicies.AuthorizeToolAsync(Authorization, mods, tool));
    }

    [Theory]
    [MemberData(nameof(RefusedTools))]
    public async Task A_herdr_mods_grant_is_refused_every_other_tool(string tool)
    {
        var mods = await HerdrModsGrantAsync();

        Assert.False(await McpScopePolicies.AuthorizeToolAsync(Authorization, mods, tool));
    }

    [Theory]
    [InlineData("/mcp", true)]
    [InlineData("/v1/logs", false)]
    [InlineData("/telemetry", false)]
    [InlineData("/schedule-runs", false)]
    [InlineData("/session-requests/wait", false)]
    [InlineData("/hooks/ask-backlog.mjs", false)]
    [InlineData("/anything", false)]
    public async Task A_herdr_mods_grant_reaches_mcp_and_no_other_route(string path, bool allowed)
    {
        var mods = await HerdrModsGrantAsync();

        Assert.Equal(allowed, await McpScopePolicies.AuthorizeRouteAsync(Authorization, mods, path));
    }

    [Theory]
    [MemberData(nameof(NewTools))]
    public async Task The_new_tools_are_refused_to_every_other_grant_the_app_makes(string tool)
    {
        Assert.Equal(McpScopes.HerdrMods, McpToolScopes.ScopeOf(tool));

        Assert.False(await McpScopePolicies.AuthorizeToolAsync(Authorization, Grant("Backlog delivery", McpTokenRetirement.DeliveryScopes), tool));
        // The Manager grant reaches three of them through McpManagerAccess (McpManagerAccessTests).
        Assert.False(await McpScopePolicies.AuthorizeToolAsync(Authorization, Grant("Question hook", [McpScopes.NotifyAsk]), tool));
        Assert.False(await McpScopePolicies.AuthorizeToolAsync(Authorization, Grant("Telemetry", [McpScopes.TelemetryWrite]), tool));
    }

    [Theory]
    [MemberData(nameof(NewTools))]
    public async Task The_new_tools_are_refused_to_the_shared_token(string tool) =>
        Assert.False(await McpScopePolicies.AuthorizeToolAsync(Authorization, McpScopePolicies.SharedTokenCaller, tool));

    /// <summary>The tokenless caller of local ADR 0093 §13 is refused them even holding every scope
    /// the Unauthenticated row offers, and even where a hand edit claims <c>herdr:mods</c>.</summary>
    [Theory]
    [MemberData(nameof(NewTools))]
    public async Task The_new_tools_are_refused_to_the_tokenless_caller(string tool)
    {
        Assert.False(await McpScopePolicies.AuthorizeToolAsync(Authorization, McpScopePolicies.Unauthenticated(McpScopes.UnauthenticatedOfferable), tool));

        var handEdited = McpScopePolicies.Static(McpAudit.UnauthenticatedCaller, [McpScopes.HerdrMods]);
        Assert.False(await McpScopePolicies.AuthorizeToolAsync(Authorization, handEdited, tool));
        Assert.False(McpModAccess.Admits(handEdited, tool));
    }

    [Fact]
    public void A_principal_without_an_identity_is_admitted_nothing()
    {
        var anonymous = new ClaimsPrincipal(new ClaimsIdentity([new Claim(McpGrantClaims.Scope, McpScopes.HerdrMods)]));

        Assert.False(McpModAccess.Admits(anonymous, "find_item"));
        Assert.False(McpModAccess.Admits(null, "find_item"));
        Assert.False(McpModAccess.Admits(Grant("Herdr mods", [McpScopes.HerdrMods]), null));
    }

    /// <summary>A static principal holding <paramref name="scopes"/>, named as a grant is.</summary>
    private static ClaimsPrincipal Grant(string name, IEnumerable<string> scopes) =>
        McpScopePolicies.Static($"{name} (g_test0000000000000)", scopes);

    /// <summary>The principal the broker puts on a call carrying a token minted for a grant
    /// holding <c>herdr:mods</c> alone, as <see cref="McpTokenRetirement"/> makes it.</summary>
    private async Task<ClaimsPrincipal> HerdrModsGrantAsync()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 3, 9, 0, 0, TimeSpan.Zero));
        var store = new FailableMcpGrantStore(new FileMcpGrantStore(_root.Combine(FileMcpGrantStore.FileName)));
        var grant = store.Create(McpTokenRetirement.HerdrModsGrantName, McpTokenRetirement.HerdrModsScopes, McpTokenRetirement.CreatedBy);
        var tokens = new McpGrantTokens(store, clock);

        var minted = tokens.Mint(grant.Id);
        var validated = await tokens.ValidateAsync(minted.Token!.Value, TestContext.Current.CancellationToken);

        return validated.Principal!;
    }
}
