using System.Security.Claims;
using System.Text.Json;

using Backlog.Desktop.UI.Mcp;
using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Notifications.Contracts;
using Backlog.SharedKernel;
using Backlog.SharedKernel.Mcp;
using JSdotNet.Results;

using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// The Manager grant's reach for a project manager (local ADR 0094 §16 and §17): a grant token holding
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
    public static TheoryData<string> ManagerTools => ["list_needs_you", "answer_question", "start_session", "list_sessions"];

    /// <summary>The herdr-mods tools the Manager grant stays without.</summary>
    public static TheoryData<string> StillRefused => ["set_dispatch_paused", "get_agent_limits", "set_kill_switch", "resume_repository", "devbook_post_note"];

    [Fact]
    public void The_list_is_the_four_tools_pinned_here_and_each_is_served()
    {
        Assert.Equal(["answer_question", "list_needs_you", "list_sessions", "start_session"], McpManagerAccess.Tools.Order(StringComparer.Ordinal));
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
        // This list admits none of them; a tool's own scope still may (list_sessions' runs:write is
        // the delivery grant's and offerable to an unauthenticated caller).
        Assert.False(McpManagerAccess.Admits(Static("Backlog delivery", McpTokenRetirement.DeliveryScopes), tool));
        Assert.False(McpManagerAccess.Admits(McpScopePolicies.SharedTokenCaller, tool));
        Assert.False(McpManagerAccess.Admits(McpScopePolicies.Unauthenticated(McpScopes.UnauthenticatedOfferable), tool));
        if (tool != "list_sessions")
        {
            Assert.False(await McpScopePolicies.AuthorizeToolAsync(Authorization, Static("Backlog delivery", McpTokenRetirement.DeliveryScopes), tool));
            Assert.False(await McpScopePolicies.AuthorizeToolAsync(Authorization, McpScopePolicies.SharedTokenCaller, tool));
            Assert.False(await McpScopePolicies.AuthorizeToolAsync(Authorization, McpScopePolicies.Unauthenticated(McpScopes.UnauthenticatedOfferable), tool));
        }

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

    /// <summary><c>sessions:dispatch</c> can be granted to any agent: a Manager-role grant the
    /// person made — named Manager or not — and one an agent delegated are not the app's.</summary>
    [Theory]
    [InlineData("Manager", "the person", null)]
    [InlineData("My dispatcher", "the person", null)]
    [InlineData("Manager", McpTokenRetirement.CreatedBy, "g_granter00000000000")]
    public async Task Only_the_grant_the_app_made_is_admitted(string name, string createdBy, string? grantedBy)
    {
        var other = await GrantTokenAsync(name, createdBy, grantedBy);

        Assert.False(McpManagerAccess.Admits(other, "answer_question"));
        Assert.False(await McpScopePolicies.AuthorizeToolAsync(Authorization, other, "answer_question"));
    }

    /// <summary>The Sessions invariant "Only the app creates a request": besides the app's own Start
    /// session action, a request is queued only through <c>start_session</c>, and only the two grants
    /// the app makes on start reach it — Herdr mods and Manager. A grant the person made, one an
    /// agent was delegated, the delivery grant, the shared token and the tokenless caller cannot.</summary>
    [Fact]
    public async Task Only_the_grants_the_app_makes_reach_start_session()
    {
        Assert.True(await StartsSessionAsync(await ManagerGrantAsync()));
        Assert.True(await StartsSessionAsync(await GrantTokenAsync(McpTokenRetirement.HerdrModsGrantName, McpTokenRetirement.CreatedBy, grantedBy: null, McpTokenRetirement.HerdrModsScopes)));

        Assert.False(await StartsSessionAsync(await GrantTokenAsync("Manager", "the person", grantedBy: null)));
        Assert.False(await StartsSessionAsync(await GrantTokenAsync("Manager", McpTokenRetirement.CreatedBy, "g_granter00000000000")));
        Assert.False(await StartsSessionAsync(await GrantTokenAsync("Backlog delivery", McpTokenRetirement.CreatedBy, grantedBy: null, McpTokenRetirement.DeliveryScopes)));
        Assert.False(await StartsSessionAsync(McpScopePolicies.SharedTokenCaller));
        Assert.False(await StartsSessionAsync(McpScopePolicies.Unauthenticated(McpScopes.UnauthenticatedOfferable)));

        static Task<bool> StartsSessionAsync(ClaimsPrincipal caller) =>
            McpScopePolicies.AuthorizeToolAsync(Authorization, caller, "start_session");
    }

    [Fact]
    public void Only_an_open_question_a_session_asked_about_itself_may_be_answered()
    {
        Assert.True(McpManagerAccess.MayAnswer(Question()));

        Assert.False(McpManagerAccess.MayAnswer(null));
        Assert.False(McpManagerAccess.MayAnswer(Question() with { State = NotificationState.Answered }));
        Assert.False(McpManagerAccess.MayAnswer(Question() with { AnswerSpec = null }));
        Assert.False(McpManagerAccess.MayAnswer(Question(source: "sync")));
        Assert.False(McpManagerAccess.MayAnswer(Question(subject: new NotificationSubject("sessions", "run", "run-1"))));
        Assert.False(McpManagerAccess.MayAnswer(Question(subject: new NotificationSubject("sync", "pairing", "d-1"))));
        Assert.False(McpManagerAccess.MayAnswer(Question(keepNull: true)));
    }

    [Fact]
    public async Task The_answer_call_is_checked_against_the_question_the_centre_holds()
    {
        var mine = Question();
        var gate = Question(subject: new NotificationSubject("sessions", "run", "run-1"));
        var centre = new ListedCentre([mine, gate]);
        var ct = TestContext.Current.CancellationToken;

        Assert.True(await McpManagerAccess.MayAnswerAsync(centre.AsScreen(), Arguments(mine.Id), ct));
        Assert.False(await McpManagerAccess.MayAnswerAsync(centre.AsScreen(), Arguments(gate.Id), ct));
        Assert.False(await McpManagerAccess.MayAnswerAsync(centre.AsScreen(), Arguments(Guid.NewGuid()), ct));
        Assert.False(await McpManagerAccess.MayAnswerAsync(null, Arguments(mine.Id), ct));
        Assert.False(await McpManagerAccess.MayAnswerAsync(centre.AsScreen(), new Dictionary<string, JsonElement>(), ct));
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
    private Task<ClaimsPrincipal> ManagerGrantAsync() =>
        GrantTokenAsync(McpTokenRetirement.ManagerGrantName, McpTokenRetirement.CreatedBy, grantedBy: null);

    /// <summary>A validated token's principal for a grant holding <paramref name="scopes"/> — the
    /// Manager scopes when not given — made by <paramref name="createdBy"/> and, when given, granted
    /// by another agent.</summary>
    private async Task<ClaimsPrincipal> GrantTokenAsync(string name, string createdBy, string? grantedBy, IReadOnlyList<string>? scopes = null)
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 4, 9, 0, 0, TimeSpan.Zero));
        var store = new FailableMcpGrantStore(new FileMcpGrantStore(_root.Combine(FileMcpGrantStore.FileName)));
        var grant = store.Create(name, scopes ?? McpTokenRetirement.ManagerScopes, createdBy);
        if (grantedBy is not null)
        {
            // A granter holding agents:grant, so the delegated grant still mints.
            var granter = store.Create("Granter", [.. McpTokenRetirement.ManagerScopes, McpScopes.AgentsGrant], "the person");
            grant = store.Delegate(grant.Id, McpTokenRetirement.ManagerScopes, granter.Id, clock.GetUtcNow().AddHours(1))!;
        }

        var tokens = new McpGrantTokens(store, clock);
        var minted = tokens.Mint(grant.Id);
        var validated = await tokens.ValidateAsync(minted.Token!.Value, TestContext.Current.CancellationToken);

        return validated.Principal!;
    }

    private static Dictionary<string, JsonElement> Arguments(Guid id) =>
        new() { ["notificationId"] = JsonSerializer.SerializeToElement(id.ToString()) };

    private static readonly NotificationSubject SessionSubject = new("sessions", "session", "11111111-1111-4111-8111-111111111111");

    private static NotificationView Question(string source = "sessions", NotificationSubject? subject = null, bool keepNull = false) =>
        new(
            Guid.NewGuid(), Guid.NewGuid(), new NotificationSource(source, "question-relay"),
            subject ?? (keepNull ? null : SessionSubject),
            NotificationKind.Question, NotificationSeverity.Info, "Which folder?", "", "",
            new AnswerSpec([new AnswerChoice("a", "A")]), null, false,
            new DateTimeOffset(2026, 12, 4, 9, 0, 0, TimeSpan.Zero), NotificationState.Open, null, null, null);

    /// <summary>A centre that lists what it was given and nothing else.</summary>
    private sealed class ListedCentre(IReadOnlyList<NotificationView> views) : IScreenDouble
    {
        public DeviceIdentity ThisDevice => throw new NotSupportedException();

        public event EventHandler<NotificationChanged>? Changed { add { } remove { } }

        public Task<IReadOnlyList<NotificationView>> ListAsync(CancellationToken cancellationToken = default) => Task.FromResult(views);

        public Task<Result<NotificationAnswer>> AnswerAsync(Guid notificationId, IReadOnlyList<string> choiceIds, string? text, string? note = null, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<Result> AcknowledgeAsync(Guid notificationId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }
}
