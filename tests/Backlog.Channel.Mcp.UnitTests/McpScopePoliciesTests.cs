using System.Security.Claims;
using System.Text.Json;

using Backlog.Channel.Mcp;
using Backlog.Desktop.UI.Shell;
using Backlog.Infrastructure.Mcp;
using Backlog.SharedKernel.Mcp;

using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Microsoft.IdentityModel.JsonWebTokens;

namespace Backlog.Channel.Mcp.UnitTests;

/// <summary>
/// The named scope policies and the fallback-deny behind them (local ADR 0093 §11), asked
/// through the authorization service the hosts compose: one allowed and one refused caller
/// per scope, the routes' policies, the static callers' scopes, and <c>devbook:decide</c> in
/// no policy, no token and no grant. The call filter that asks these per tool is
/// McpScopeGateTests' over the harness's endpoint.
/// </summary>
public sealed class McpScopePoliciesTests
{
    private static readonly IAuthorizationService Authorization = new ServiceCollection()
        .AddLogging()
        .AddMcpScopePolicies()
        .BuildServiceProvider()
        .GetRequiredService<IAuthorizationService>();

    private static ClaimsPrincipal Holding(params string[] scopes) => McpScopePolicies.Static("Test (g_test)", scopes);

    public static TheoryData<string> GrantableScopes => [.. McpScopes.Grantable];

    /// <summary>A notify or ask that names images needs runs:write beside notify:ask (local ADR
    /// 0039 §8), so the Question hook's grant, which holds notify:ask alone, cannot attach.</summary>
    [Theory]
    [InlineData("notify")]
    [InlineData("ask")]
    public async Task A_call_naming_images_needs_runs_write_as_well_as_notify_ask(string tool)
    {
        var images = Arguments("""{ "title": "Look", "images": ["D:\\Repos\\Backlog\\shot.png"] }""");

        Assert.False(await McpScopePolicies.AuthorizeToolAsync(Authorization, Holding(McpScopes.NotifyAsk), tool, images));
        Assert.False(await McpScopePolicies.AuthorizeToolAsync(Authorization, Holding(McpScopes.RunsWrite), tool, images));
        Assert.True(await McpScopePolicies.AuthorizeToolAsync(Authorization, Holding(McpScopes.NotifyAsk, McpScopes.RunsWrite), tool, images));
    }

    [Theory]
    [InlineData("notify", """{ "title": "Look" }""")]
    [InlineData("ask", """{ "title": "Look", "images": null }""")]
    [InlineData("notify", """{ "title": "Look", "images": [] }""")]
    public async Task A_call_naming_no_images_needs_notify_ask_alone(string tool, string arguments)
    {
        Assert.True(await McpScopePolicies.AuthorizeToolAsync(Authorization, Holding(McpScopes.NotifyAsk), tool, Arguments(arguments)));
        Assert.True(await McpScopePolicies.AuthorizeToolAsync(Authorization, Holding(McpScopes.NotifyAsk), tool));
        Assert.Null(McpToolScopes.ArgumentScopeOf(tool, Arguments(arguments)));
    }

    [Fact]
    public void Only_images_on_notify_and_ask_need_a_scope_beyond_the_tools()
    {
        var images = Arguments("""{ "images": ["D:\\a.png"] }""");

        Assert.Equal(("images", McpScopes.RunsWrite), McpToolScopes.ArgumentScopeOf("notify", images));
        Assert.Equal(("images", McpScopes.RunsWrite), McpToolScopes.ArgumentScopeOf("ASK", images));
        Assert.Null(McpToolScopes.ArgumentScopeOf("get_answer", images));
        Assert.Null(McpToolScopes.ArgumentScopeOf("notify", null));
    }

    /// <summary>The argument is matched without regard to case, whatever the binder does with
    /// it: <c>Images</c> is refused without runs:write rather than trusted to bind to nothing.
    /// The answer names the argument as the caller spelled it.</summary>
    [Theory]
    [InlineData("Images")]
    [InlineData("IMAGES")]
    public async Task An_images_argument_in_any_case_needs_runs_write(string spelled)
    {
        var images = Arguments($$"""{ "title": "Look", "{{spelled}}": ["D:\\a.png"] }""");

        Assert.Equal((spelled, McpScopes.RunsWrite), McpToolScopes.ArgumentScopeOf("notify", images));
        Assert.False(await McpScopePolicies.AuthorizeToolAsync(Authorization, Holding(McpScopes.NotifyAsk), "notify", images));
        Assert.True(await McpScopePolicies.AuthorizeToolAsync(Authorization, Holding(McpScopes.NotifyAsk, McpScopes.RunsWrite), "notify", images));
    }

    private static Dictionary<string, JsonElement> Arguments(string json) =>
        JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(json)!;

    [Theory]
    [MemberData(nameof(GrantableScopes))]
    public async Task A_caller_holding_the_scope_passes_its_policy(string scope)
    {
        var result = await Authorization.AuthorizeAsync(Holding(scope), McpScopePolicies.PolicyName(scope));

        Assert.True(result.Succeeded);
    }

    [Theory]
    [MemberData(nameof(GrantableScopes))]
    public async Task A_caller_holding_every_other_scope_is_refused_by_its_policy(string scope)
    {
        var others = McpScopes.Grantable.Where(other => other != scope).ToArray();

        var result = await Authorization.AuthorizeAsync(Holding(others), McpScopePolicies.PolicyName(scope));

        Assert.False(result.Succeeded);
    }

    [Theory]
    [MemberData(nameof(GrantableScopes))]
    public async Task A_caller_with_no_identity_is_refused_by_every_scope(string scope)
    {
        var result = await Authorization.AuthorizeAsync(new ClaimsPrincipal(new ClaimsIdentity()), McpScopePolicies.PolicyName(scope));

        Assert.False(result.Succeeded);
    }

    [Fact]
    public async Task Devbook_decide_has_no_policy_and_no_caller_holds_it()
    {
        var policies = new ServiceCollection().AddLogging().AddMcpScopePolicies().BuildServiceProvider()
            .GetRequiredService<IAuthorizationPolicyProvider>();

        Assert.Null(await policies.GetPolicyAsync(McpScopePolicies.PolicyName(McpScopes.DevbookDecide)));
        Assert.DoesNotContain(McpScopes.DevbookDecide, McpScopes.Grantable);

        // A principal that claims it anyway carries it nowhere a policy reads.
        Assert.DoesNotContain(McpScopes.DevbookDecide, McpScopePolicies.ScopesOf(Holding(McpScopes.DevbookDecide)));
        Assert.DoesNotContain(McpScopes.DevbookDecide, McpScopePolicies.ScopesOf(McpScopePolicies.SharedTokenCaller));
        Assert.DoesNotContain(McpScopes.DevbookDecide, McpScopePolicies.ScopesOf(McpScopePolicies.HarnessCaller));
    }

    [Fact]
    public async Task The_fallback_policy_refuses_every_caller_the_harness_included()
    {
        Assert.False((await Authorization.AuthorizeAsync(McpScopePolicies.HarnessCaller, McpScopePolicies.Fallback)).Succeeded);
        Assert.False((await Authorization.AuthorizeAsync(McpScopePolicies.SharedTokenCaller, McpScopePolicies.Fallback)).Succeeded);
    }

    [Fact]
    public async Task A_tool_no_scope_serves_meets_the_fallback()
    {
        Assert.Equal(McpScopePolicies.Fallback, McpScopePolicies.ToolPolicy("no_such_tool"));
        Assert.Equal(McpScopePolicies.Fallback, McpScopePolicies.ToolPolicy(null));
        Assert.False(await McpScopePolicies.AuthorizeToolAsync(Authorization, McpScopePolicies.HarnessCaller, "no_such_tool"));
    }

    [Fact]
    public async Task Open_window_and_so_its_link_tokens_need_ui_open()
    {
        Assert.Equal(McpScopePolicies.PolicyName(McpScopes.UiOpen), McpScopePolicies.ToolPolicy("open_window"));
        Assert.True(await McpScopePolicies.AuthorizeToolAsync(Authorization, Holding(McpScopes.UiOpen), "open_window"));
        Assert.False(await McpScopePolicies.AuthorizeToolAsync(Authorization, Holding(McpScopes.WorkRead), "open_window"));
    }

    [Theory]
    [InlineData("/mcp", McpScopePolicies.Caller)]
    [InlineData("/MCP/", McpScopePolicies.Caller)]
    [InlineData("/v1/logs", "mcp:" + McpScopes.TelemetryWrite)]
    [InlineData("/telemetry", "mcp:" + McpScopes.TelemetryWrite)]
    [InlineData("/session-requests/wait", "mcp:" + McpScopes.SessionsDispatch)]
    [InlineData("/hooks/ask-backlog.mjs", "mcp:" + McpScopes.NotifyAsk)]
    [InlineData("/change-notes", "mcp:" + McpScopes.HerdrMods)]
    [InlineData("/mcp/other", McpScopePolicies.Fallback)]
    [InlineData("/anything", McpScopePolicies.Fallback)]
    [InlineData(null, McpScopePolicies.Fallback)]
    public void Each_route_names_its_policy_and_any_other_meets_the_fallback(string? path, string policy) =>
        Assert.Equal(policy, McpScopePolicies.RoutePolicy(path));

    [Theory]
    [InlineData("/v1/logs")]
    [InlineData("/telemetry")]
    public async Task The_telemetry_routes_admit_telemetry_write_and_refuse_the_rest(string path)
    {
        Assert.True(await McpScopePolicies.AuthorizeRouteAsync(Authorization, Holding(McpScopes.TelemetryWrite), path));
        Assert.False(await McpScopePolicies.AuthorizeRouteAsync(
            Authorization, Holding([.. McpScopes.Grantable.Where(scope => scope != McpScopes.TelemetryWrite)]), path));
    }

    [Fact]
    public async Task The_wait_route_admits_sessions_dispatch_and_refuses_the_rest()
    {
        Assert.True(await McpScopePolicies.AuthorizeRouteAsync(Authorization, Holding(McpScopes.SessionsDispatch), "/session-requests/wait"));
        Assert.False(await McpScopePolicies.AuthorizeRouteAsync(Authorization, Holding(McpScopes.WorkRead), "/session-requests/wait"));
    }

    /// <summary>The Changes mod's note route is the Herdr mods grant's alone: not the shared
    /// token's, not a grant holding every other scope.</summary>
    [Fact]
    public async Task The_change_notes_route_admits_herdr_mods_and_refuses_the_rest()
    {
        Assert.True(await McpScopePolicies.AuthorizeRouteAsync(Authorization, Holding(McpScopes.HerdrMods), "/change-notes"));
        Assert.False(await McpScopePolicies.AuthorizeRouteAsync(
            Authorization, Holding([.. McpScopes.Grantable.Where(scope => scope != McpScopes.HerdrMods)]), "/change-notes"));
        Assert.False(await McpScopePolicies.AuthorizeRouteAsync(Authorization, McpScopePolicies.SharedTokenCaller, "/change-notes"));
    }

    [Fact]
    public async Task Mcp_itself_admits_any_caller_and_refuses_no_identity()
    {
        Assert.True(await McpScopePolicies.AuthorizeRouteAsync(Authorization, Holding(), "/mcp"));
        Assert.False(await McpScopePolicies.AuthorizeRouteAsync(Authorization, null, "/mcp"));
    }

    [Fact]
    public async Task Agents_grant_admits_its_holder_and_refuses_the_rest()
    {
        Assert.True((await Authorization.AuthorizeAsync(Holding(McpScopes.AgentsGrant), McpScopePolicies.PolicyName(McpScopes.AgentsGrant))).Succeeded);
        Assert.False((await Authorization.AuthorizeAsync(Holding(McpScopes.WorkWrite), McpScopePolicies.PolicyName(McpScopes.AgentsGrant))).Succeeded);
    }

    /// <summary>The <c>BACKLOG_MCP_TOKEN</c> escape hatch stands in for no particular agent
    /// (local ADR 0093 §10), yet it is a static secret: it holds every grantable scope but
    /// the telemetry route's, granting and the herdr mods', so a leaked one neither feeds the
    /// logs route, makes grants nor answers the person's questions.</summary>
    [Fact]
    public async Task The_escape_hatch_holds_every_grantable_scope_but_telemetry_granting_and_herdr_mods()
    {
        var held = McpScopePolicies.ScopesOf(McpScopePolicies.SharedTokenCaller);

        Assert.DoesNotContain(McpScopes.TelemetryWrite, held);
        Assert.DoesNotContain(McpScopes.AgentsGrant, held);
        Assert.DoesNotContain(McpScopes.HerdrMods, held);
        Assert.All(held, scope => Assert.True(McpScopes.IsGrantable(scope), scope));
        Assert.Equal(McpScopes.Grantable.Count - 3, held.Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(McpAudit.SharedTokenCaller, McpScopePolicies.CallerOf(McpScopePolicies.SharedTokenCaller));

        Assert.False(await McpScopePolicies.AuthorizeRouteAsync(Authorization, McpScopePolicies.SharedTokenCaller, "/v1/logs"));
        Assert.False(await McpScopePolicies.AuthorizeToolAsync(Authorization, McpScopePolicies.SharedTokenCaller, "grant_agent"));
    }

    /// <summary>The web harness keeps no auth (local ADR 0093 §20) and its tools are QA's, the
    /// granting ones included: its caller holds every grantable scope.</summary>
    [Fact]
    public void The_harness_holds_every_grantable_scope()
    {
        Assert.Equal(McpScopes.Grantable.Count, McpScopePolicies.ScopesOf(McpScopePolicies.HarnessCaller).Count);

        Assert.Equal(McpAudit.HarnessCaller, McpScopePolicies.CallerOf(McpScopePolicies.HarnessCaller));
        Assert.Null(McpScopePolicies.CallerOf(new ClaimsPrincipal(new ClaimsIdentity())));
    }

    [Fact]
    public async Task A_grant_token_carries_its_scopes_but_never_devbook_decide_and_names_the_grant()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 11, 12, 9, 0, 0, TimeSpan.Zero));
        var grant = new McpGrant(
            "g_abcdefghijklmnop", "Backlog delivery",
            [McpScopes.WorkRead, McpScopes.DevbookDecide, "made:up", McpScopes.RunsWrite],
            1, "jobsc", clock.GetUtcNow(), Revoked: false);
        var tokens = new McpGrantTokens(new OneGrant(grant), clock);

        var minted = tokens.Mint(grant.Id);
        Assert.Equal("work:read runs:write", new JsonWebToken(minted.Token!.Value).GetClaim("scope").Value);

        var validated = await tokens.ValidateAsync(minted.Token.Value, TestContext.Current.CancellationToken);

        Assert.Equal("Backlog delivery (g_abcdefghijklmnop)", McpScopePolicies.CallerOf(validated.Principal));
        Assert.True(await McpScopePolicies.AuthorizeToolAsync(Authorization, validated.Principal, "read_item"));
        Assert.False(await McpScopePolicies.AuthorizeToolAsync(Authorization, validated.Principal, "comment"));
    }

    /// <summary>The Unauthenticated row's offer (local ADR 0093 §13): every grantable scope but
    /// the eight it draws locked. <c>inbox:capture</c> is offered: <c>capture_to_inbox</c> is
    /// served on the desktop listener.</summary>
    [Fact]
    public void The_unauthenticated_row_offers_every_grantable_scope_but_the_eight_locked()
    {
        Assert.Equal(
            [McpScopes.WorkAdmin, McpScopes.DevbookDecide, McpScopes.FactorySequence, McpScopes.UiOpen, McpScopes.SessionsDispatch, McpScopes.TelemetryWrite, McpScopes.AgentsGrant, McpScopes.HerdrMods],
            McpScopes.NeverUnauthenticated);

        Assert.Equal(
            [McpScopes.WorkRead, McpScopes.WorkWrite, McpScopes.DevbookRead, McpScopes.DevbookWrite, McpScopes.RunsWrite, McpScopes.NotifyAsk, McpScopes.InboxCapture],
            McpScopes.UnauthenticatedOfferable);

        Assert.Empty(McpScopes.UnauthenticatedOfferable.Intersect(McpScopes.NeverUnauthenticated));
        Assert.Equal(
            McpScopes.Grantable.Order(StringComparer.Ordinal),
            McpScopes.UnauthenticatedOfferable.Concat(McpScopes.NeverUnauthenticated.Where(McpScopes.IsGrantable)).Order(StringComparer.Ordinal));
    }

    /// <summary>A token minted before the Work scopes were renamed (local ADR 0085 §4) claims
    /// the old names, and passes the new scopes' policies until it expires.</summary>
    [Fact]
    public async Task A_token_claiming_the_old_scope_names_passes_the_new_scopes_policies()
    {
        var minted = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(McpScopePolicies.CallerClaim, "Old helper (g_test)"), new Claim(McpGrantClaims.Scope, "tasks:read tasks:write")],
            "Test"));

        Assert.True((await Authorization.AuthorizeAsync(minted, McpScopePolicies.PolicyName(McpScopes.WorkRead))).Succeeded);
        Assert.True((await Authorization.AuthorizeAsync(minted, McpScopePolicies.PolicyName(McpScopes.WorkWrite))).Succeeded);
        Assert.False((await Authorization.AuthorizeAsync(minted, McpScopePolicies.PolicyName(McpScopes.WorkAdmin))).Succeeded);
        Assert.Equal([McpScopes.WorkRead, McpScopes.WorkWrite], McpScopePolicies.ScopesOf(minted).Order(StringComparer.Ordinal));
    }

    /// <summary>An old token claiming <c>tasks:admin</c> may delete a goal, and Windows Hello is
    /// still asked first: the step-up keys on the tool's scope, not the token's spelling.</summary>
    [Fact]
    public async Task A_token_claiming_the_old_admin_name_passes_the_admin_policy_and_still_steps_up()
    {
        var minted = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(McpScopePolicies.CallerClaim, "Old helper (g_test)"), new Claim(McpGrantClaims.Scope, "tasks:admin")],
            "Test"));

        Assert.True((await Authorization.AuthorizeAsync(minted, McpScopePolicies.ToolPolicy("delete_goal"))).Succeeded);
        Assert.True(McpStepUp.Requires("delete_goal", minted));
    }

    public static TheoryData<string> NeverUnauthenticatedScopes => [.. McpScopes.NeverUnauthenticated.Where(McpScopes.IsGrantable)];

    /// <summary>The second guard (local ADR 0093 §13): even a principal named
    /// <c>unauthenticated</c> that claims a locked scope — a hand edit, a bug upstream — is
    /// refused by that scope's policy, and the same principal holding an offered one passes.</summary>
    [Theory]
    [MemberData(nameof(NeverUnauthenticatedScopes))]
    public async Task The_unauthenticated_caller_is_refused_a_scope_the_row_never_offers_even_when_it_claims_it(string scope)
    {
        var claiming = McpScopePolicies.Static(McpAudit.UnauthenticatedCaller, [scope, McpScopes.WorkRead]);

        Assert.False((await Authorization.AuthorizeAsync(claiming, McpScopePolicies.PolicyName(scope))).Succeeded);
        Assert.True((await Authorization.AuthorizeAsync(claiming, McpScopePolicies.PolicyName(McpScopes.WorkRead))).Succeeded);

        // A grant holding the same scope is not touched by the guard.
        Assert.True((await Authorization.AuthorizeAsync(Holding(scope), McpScopePolicies.PolicyName(scope))).Succeeded);
    }

    /// <summary><c>request_access</c> is refused to the tokenless caller, which has no grant to
    /// ask on behalf of, whatever the row opened to it.</summary>
    [Fact]
    public async Task Request_access_is_refused_to_the_unauthenticated_caller()
    {
        var everything = McpScopePolicies.Unauthenticated(McpScopes.UnauthenticatedOfferable);

        Assert.False(await McpScopePolicies.AuthorizeToolAsync(Authorization, everything, "request_access"));
    }

    public static TheoryData<string[]> SinglePurposeHoldings => new()
    {
        Array.Empty<string>(),
        new[] { McpScopes.TelemetryWrite },
        new[] { McpScopes.NotifyAsk },
        new[] { McpScopes.TelemetryWrite, McpScopes.NotifyAsk },
    };

    /// <summary>A grant holding no tool scope - nothing, or only the single-purpose scopes the
    /// Telemetry and Question hook grants hold - calls no tool, <c>request_access</c> included,
    /// so a leaked block of either cannot ask for more (local ADR 0093 §12).</summary>
    [Theory]
    [MemberData(nameof(SinglePurposeHoldings))]
    public async Task Request_access_is_refused_to_a_grant_holding_no_tool_scope(string[] scopes)
    {
        Assert.False(await McpScopePolicies.AuthorizeToolAsync(Authorization, Holding(scopes), "request_access"));
    }

    public static TheoryData<string> Requesters => new()
    {
        "work:read",
        "delivery preset",
        "manager preset",
        "read-only + capture preset",
        "escape hatch",
        "harness",
    };

    /// <summary>A caller holding any scope beyond the single-purpose ones may ask for more:
    /// one tool scope, the Delivery flow, Manager and Read-only + capture presets, the escape
    /// hatch and the harness.</summary>
    [Theory]
    [MemberData(nameof(Requesters))]
    public async Task Request_access_admits_a_caller_holding_a_tool_scope(string requester)
    {
        var user = requester switch
        {
            "work:read" => Holding(McpScopes.WorkRead),
            "delivery preset" => Holding([.. McpTokenRetirement.DeliveryScopes]),
            "manager preset" => Holding([.. McpTokenRetirement.ManagerScopes]),
            "read-only + capture preset" => Holding([.. McpAgents.PresetOf("Read-only + capture") ?? throw new InvalidOperationException("McpAgents has no Read-only + capture role.")]),
            "escape hatch" => McpScopePolicies.SharedTokenCaller,
            "harness" => McpScopePolicies.HarnessCaller,
            _ => throw new ArgumentOutOfRangeException(nameof(requester), requester, null)
        };

        Assert.True(await McpScopePolicies.AuthorizeToolAsync(Authorization, user, "request_access"));
    }

    /// <summary>A tokenless call is audited as <c>unauthenticated</c>, the principal's own name
    /// (local ADR 0093 §13).</summary>
    [Fact]
    public void A_tokenless_call_is_audited_as_unauthenticated()
    {
        Assert.Equal("unauthenticated", McpAudit.UnauthenticatedCaller);
        Assert.Equal(
            McpAudit.UnauthenticatedCaller,
            McpScopePolicies.CallerOf(McpScopePolicies.Unauthenticated([McpScopes.WorkRead])));
    }

    /// <summary>The principal the listener admits a tokenless call as holds only what the row
    /// offers, whatever it is handed.</summary>
    [Fact]
    public void The_unauthenticated_principal_holds_only_offered_scopes()
    {
        var principal = McpScopePolicies.Unauthenticated([McpScopes.WorkRead, McpScopes.UiOpen, McpScopes.InboxCapture, McpScopes.AgentsGrant, "made:up"]);

        Assert.Equal(
            [McpScopes.InboxCapture, McpScopes.WorkRead],
            McpScopePolicies.ScopesOf(principal).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void The_grant_store_refuses_devbook_decide_and_any_scope_it_does_not_know()
    {
        using var root = new TemporaryDirectory("mcp-scope-policies-tests");
        var store = new FileMcpGrantStore(root.Combine(FileMcpGrantStore.FileName), TimeProvider.System);

        Assert.Throws<ArgumentException>(() => store.Create("Agent", [McpScopes.WorkRead, McpScopes.DevbookDecide], "jobsc"));
        Assert.Throws<ArgumentException>(() => store.Create("Agent", ["Tasks:Write"], "jobsc"));
        Assert.Empty(store.List());
    }

    // Differs from FailableMcpGrantStore: answers one fixed grant and throws on every write.
    private sealed class OneGrant(McpGrant grant) : IMcpGrantStore
    {
        public event Action? Changed { add { } remove { } }

        public IReadOnlyList<McpGrant> List() => [grant];

        public McpGrant? Find(string id) => id == grant.Id ? grant : null;

        public McpGrant Create(string name, IReadOnlyList<string> scopes, string createdBy, string? repository = null) => throw new NotSupportedException();

        public McpGrant? SetScopes(string id, IReadOnlyList<string> scopes) => throw new NotSupportedException();

        public McpGrant? Delegate(string id, IReadOnlyList<string> scopes, string grantedBy, DateTimeOffset expiresAt) => throw new NotSupportedException();

        public McpGrant? Revoke(string id) => throw new NotSupportedException();
    }
}
