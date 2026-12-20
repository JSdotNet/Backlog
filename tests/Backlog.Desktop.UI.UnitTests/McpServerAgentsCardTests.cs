using Backlog.Infrastructure.Mcp;
using Backlog.SharedKernel;
using Backlog.SharedKernel.Mcp;
using Backlog.UI.Components.Buttons;
using Backlog.UI.Components.Settings;

using Bunit;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

using static Backlog.Desktop.UI.UnitTests.McpServerSettingsPageTests;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// The MCP server page's Agents card (local ADR 0093 §10): one row per grant not revoked, with
/// its role, source, last use and scopes; Edit scopes opening the switches in place, each
/// stored on change; Revoke confirmed in place; and Add agent in two steps - name, role and
/// switches, then the registration to copy. The grants are an in-memory stand-in at
/// <see cref="IMcpGrantStore"/>; the file store behind it is FileMcpGrantStoreTests'.
/// </summary>
public sealed class McpServerAgentsCardTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 12, 10, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(0, "No agent can reach Backlog yet.")]
    [InlineData(1, "1 agent can reach Backlog.")]
    [InlineData(3, "3 agents can reach Backlog.")]
    public void The_headline_counts_the_agents_that_can_reach_Backlog(int count, string headline)
    {
        var grants = new FakeGrantStore();
        for (var i = 0; i < count; i++) grants.Create($"agent {i}", ["work:read"], McpAgents.CreatedInSettings);
        grants.Revoke(grants.Create("gone", ["work:read"], McpAgents.CreatedInSettings).Id);
        using var context = Context(new FakeMcpServer { IsListening = true }, grants: grants);

        var frame = context.Render<SettingsFrame>(parameters => parameters
            .Add(f => f.Title, "MCP server")
            .AddChildContent<McpServerSettingsPage>());

        Assert.Equal(headline, frame.Find("[data-testid='settings-headline']").TextContent.Trim());
    }

    [Fact]
    public void A_listener_that_is_not_listening_keeps_the_headline_about_its_port()
    {
        var grants = new FakeGrantStore();
        grants.Create("Backlog delivery", ["work:read"], McpAgents.CreatedInSettings);
        using var context = Context(new FakeMcpServer { Unavailable = Collision }, grants: grants);

        var frame = context.Render<SettingsFrame>(parameters => parameters
            .Add(f => f.Title, "MCP server")
            .AddChildContent<McpServerSettingsPage>());

        Assert.Equal("The MCP server is not listening on port 5757.", frame.Find("[data-testid='settings-headline']").TextContent.Trim());
    }

    [Fact]
    public void A_row_says_the_agent_s_role_source_and_last_use_and_its_scopes_in_switch_order()
    {
        var grants = new FakeGrantStore();
        var delivery = grants.Create("Backlog delivery", ["runs:write", "notify:ask", "devbook:read", "work:write", "work:read"], McpAgents.CreatedInSettings);
        grants.Create("Hand-made", ["work:read", "agents:grant"], "setup");
        var audit = new FakeAuditLog(
            new McpAuditRecord(Now.AddMinutes(-30), $"Backlog delivery ({delivery.Id})", "read_item", "1", McpCallOutcome.Succeeded, "t-1"),
            new McpAuditRecord(Now.AddMinutes(-4), $"Backlog delivery ({delivery.Id})", "comment", "1", McpCallOutcome.Succeeded, "t-2"),
            new McpAuditRecord(Now.AddMinutes(-1), "Hand-made", "comment", "1", McpCallOutcome.Succeeded, "t-3"));
        using var context = Context(new FakeMcpServer { IsListening = true }, audit, grants);
        context.Services.AddSingleton<TimeProvider>(new FakeTimeProvider(Now));

        var page = context.Render<McpServerSettingsPage>();

        Assert.Equal(["Backlog delivery", "Hand-made"], Column(page, "agent-row-name"));
        Assert.Equal(
            ["Role: Delivery flow · added in Settings · last used 4 min ago", "Role: Custom · created by setup · not used yet"],
            Column(page, "agent-row-meta"));

        var rows = page.FindAll("[data-testid='mcp-server-agent']");
        Assert.Equal(
            ["work:read", "work:write", "devbook:read", "runs:write", "notify:ask"],
            rows[0].QuerySelectorAll("[data-testid='agent-row-scope']").Select(chip => chip.TextContent.Trim()));
        Assert.Contains("badge--tone-alert", rows[1].QuerySelectorAll("[data-testid='agent-row-scope']")[1].ClassName, StringComparison.Ordinal);
        Assert.Equal(delivery.Id, rows[0].GetAttribute("data-grant"));
    }

    [Fact]
    public void Revoke_asks_in_place_and_Keep_leaves_the_agent_alone()
    {
        var grants = new FakeGrantStore();
        grants.Create("Backlog delivery", ["work:read"], McpAgents.CreatedInSettings);
        using var context = Context(new FakeMcpServer { IsListening = true }, grants: grants);
        var page = context.Render<McpServerSettingsPage>();

        page.Find("[data-testid='agent-row-revoke']").Click();

        Assert.Equal("Revoke Backlog delivery? Its sessions lose access now.", Text(page, "agent-row-revoke-question"));
        Assert.Empty(page.FindAll("[data-testid='agent-row-revoke']"));
        Assert.Equal(0, grants.Revokes);

        page.Find("[data-testid='agent-row-revoke-keep']").Click();

        Assert.Empty(page.FindAll("[data-testid='agent-row-revoke-question']"));
        Assert.Single(page.FindAll("[data-testid='mcp-server-agent']"));
        Assert.Equal(0, grants.Revokes);
    }

    [Fact]
    public void The_second_Revoke_revokes_the_grant_and_its_row_leaves_the_list()
    {
        var grants = new FakeGrantStore();
        var delivery = grants.Create("Backlog delivery", ["work:read"], McpAgents.CreatedInSettings);
        grants.Create("Personal assistant", ["work:read"], McpAgents.CreatedInSettings);
        using var context = Context(new FakeMcpServer { IsListening = true }, grants: grants);
        var page = context.Render<McpServerSettingsPage>();

        page.FindAll("[data-testid='agent-row-revoke']")[0].Click();
        page.Find("[data-testid='agent-row-revoke-confirm']").Click();

        Assert.True(grants.Find(delivery.Id)?.Revoked);
        Assert.Equal(["Personal assistant"], Column(page, "agent-row-name"));
    }

    [Fact]
    public void Edit_scopes_opens_the_switches_under_the_row_and_reads_Done_while_open()
    {
        var grants = new FakeGrantStore();
        var delivery = grants.Create("Backlog delivery", ["work:read"], McpAgents.CreatedInSettings);
        grants.Create("Personal assistant", ["work:read"], McpAgents.CreatedInSettings);
        using var context = Context(new FakeMcpServer { IsListening = true }, grants: grants);
        var page = context.Render<McpServerSettingsPage>();

        Assert.Empty(page.FindAll("[data-testid='mcp-server-agent-scopes']"));

        page.FindAll("[data-testid='agent-row-edit']")[0].Click();

        var edit = page.FindAll("[data-testid='agent-row-edit']")[0];
        Assert.Equal("Done", edit.TextContent.Trim());
        Assert.Equal("true", edit.GetAttribute("aria-expanded"));
        Assert.Equal($"mcp-agent-editor-{delivery.Id}", edit.GetAttribute("aria-controls"));
        Assert.Single(page.FindAll("[data-testid='mcp-server-agent-scopes']"));

        // One open at a time: opening the second closes the first.
        page.FindAll("[data-testid='agent-row-edit']")[1].Click();

        Assert.Equal(["Edit scopes", "Done"], Column(page, "agent-row-edit"));
        Assert.Single(page.FindAll("[data-testid='mcp-server-agent-scopes']"));
    }

    [Fact]
    public void A_switch_stores_its_scope_at_once_and_raises_the_grant_s_version()
    {
        var grants = new FakeGrantStore();
        var delivery = grants.Create("Backlog delivery", ["work:read"], McpAgents.CreatedInSettings);
        using var context = Context(new FakeMcpServer { IsListening = true }, grants: grants);
        var page = context.Render<McpServerSettingsPage>();
        page.Find("[data-testid='agent-row-edit']").Click();

        Switch(page, "mcp-server-agent-scopes", "devbook:read").Click();

        Assert.Equal(["work:read", "devbook:read"], grants.Find(delivery.Id)?.Scopes);
        Assert.Equal(2, grants.Find(delivery.Id)?.Version);
        Assert.Equal(["work:read", "devbook:read"], Column(page, "agent-row-scope"));

        Switch(page, "mcp-server-agent-scopes", "work:read").Click();

        Assert.Equal(["devbook:read"], grants.Find(delivery.Id)?.Scopes);
        Assert.DoesNotContain(page.FindAll("button"), button => button.TextContent.Trim() is "Save" or "Apply" or "Cancel");
    }

    [Fact]
    public void The_switches_are_McpScopes_in_its_order_and_every_role_holds_only_grantable_unlocked_scopes()
    {
        Assert.Equal(McpScopes.All, McpAgents.Scopes.Select(option => option.Name));
        // devbook:decide, which no grant holds, and herdr:mods, which only the app's Herdr mods
        // grant holds (McpScopes.AppOnly).
        Assert.Equal([McpScopes.DevbookDecide, McpScopes.HerdrMods], McpAgents.Scopes.Where(option => option.Locked).Select(option => option.Name));
        Assert.All(McpAgents.Scopes, option => Assert.False(string.IsNullOrWhiteSpace(option.Description)));
        Assert.All(McpAgents.Roles.SelectMany(role => role.Scopes), scope =>
        {
            Assert.True(McpScopes.IsGrantable(scope), scope);
            Assert.DoesNotContain(scope, McpAgents.Locked);
        });
    }

    [Fact]
    public void A_scope_no_grant_may_hold_is_dropped_on_the_next_change_rather_than_refusing_it()
    {
        var grants = new FakeGrantStore();
        var old = grants.Create("Old hook", ["notify:ask"], "setup");
        grants.Smuggle(old.Id, ["questions", "notify:ask"]);
        using var context = Context(new FakeMcpServer { IsListening = true }, grants: grants);
        var page = context.Render<McpServerSettingsPage>();
        page.Find("[data-testid='agent-row-edit']").Click();

        Switch(page, "mcp-server-agent-scopes", "work:read").Click();

        Assert.Equal(["work:read", "notify:ask"], grants.Find(old.Id)?.Scopes);
        Assert.Empty(page.FindAll("[data-testid='mcp-server-agents-error']"));
    }

    [Fact]
    public void Devbook_decide_is_drawn_locked_and_agents_grant_is_switchable()
    {
        var grants = new FakeGrantStore();
        grants.Create("Manager session", ["work:read", "agents:grant"], "setup");
        using var context = Context(new FakeMcpServer { IsListening = true }, grants: grants);
        var page = context.Render<McpServerSettingsPage>();
        page.Find("[data-testid='agent-row-edit']").Click();

        var decide = Switch(page, "mcp-server-agent-scopes", "devbook:decide");
        var grant = Switch(page, "mcp-server-agent-scopes", "agents:grant");

        Assert.True(decide.HasAttribute("disabled"));
        Assert.Equal("false", decide.GetAttribute("aria-checked"));
        Assert.False(grant.HasAttribute("disabled"));
        Assert.Equal("true", grant.GetAttribute("aria-checked"));
    }

    [Theory]
    [InlineData(UserConsentOutcome.Verified, true)]
    [InlineData(UserConsentOutcome.Declined, false)]
    [InlineData(UserConsentOutcome.NotAvailable, false)]
    public void Switching_agents_grant_on_asks_Windows_Hello_first(UserConsentOutcome answer, bool granted)
    {
        var grants = new FakeGrantStore();
        var manager = grants.Create("Manager session", ["sessions:dispatch", "work:read"], McpAgents.CreatedInSettings);
        var consent = new FakeConsent { Answer = answer };
        using var context = Context(new FakeMcpServer { IsListening = true }, grants: grants);
        context.Services.AddSingleton<IUserConsent>(consent);
        var page = context.Render<McpServerSettingsPage>();
        page.Find("[data-testid='agent-row-edit']").Click();

        Switch(page, "mcp-server-agent-scopes", "agents:grant").Click();

        Assert.Equal([McpAgents.GranterConsent("Manager session")], consent.Asked);
        Assert.Equal(granted, grants.Find(manager.Id)!.Scopes.Contains(McpScopes.AgentsGrant));
        Assert.Equal(granted ? "true" : "false", Switch(page, "mcp-server-agent-scopes", "agents:grant").GetAttribute("aria-checked"));
        if (!granted) Assert.NotEmpty(page.FindAll("[data-testid='mcp-server-agents-error']"));

        // Any other switch asks nothing.
        Switch(page, "mcp-server-agent-scopes", "work:write").Click();
        Assert.Single(consent.Asked);
    }

    /// <summary><c>agents:grant</c> must be a prompt UI automation cannot pass (local ADR 0093
    /// §12), so a confirmation the person gave a moment ago does not answer it.</summary>
    [Fact]
    public async Task Switching_agents_grant_on_asks_Windows_Hello_even_within_a_remembered_confirmation()
    {
        var grants = new FakeGrantStore();
        var manager = grants.Create("Manager session", ["sessions:dispatch", "work:read"], McpAgents.CreatedInSettings);
        var consent = new FakeConsent();
        var remembered = new RememberedUserConsent(consent);
        Assert.Equal(UserConsentOutcome.Verified, await remembered.VerifyAsync("A setting a moment ago", TestContext.Current.CancellationToken));
        using var context = Context(new FakeMcpServer { IsListening = true }, grants: grants);
        context.Services.AddSingleton<IUserConsent>(remembered);
        var page = context.Render<McpServerSettingsPage>();
        page.Find("[data-testid='agent-row-edit']").Click();

        Switch(page, "mcp-server-agent-scopes", "agents:grant").Click();

        Assert.Equal(["A setting a moment ago", McpAgents.GranterConsent("Manager session")], consent.Asked);
        Assert.Contains(McpScopes.AgentsGrant, grants.Find(manager.Id)!.Scopes);
    }

    [Fact]
    public void Creating_an_agent_with_agents_grant_asks_Windows_Hello_and_a_decline_creates_nothing()
    {
        var grants = new FakeGrantStore();
        var consent = new FakeConsent { Answer = UserConsentOutcome.Declined };
        using var context = Context(new FakeMcpServer { IsListening = true }, grants: grants);
        context.Services.AddSingleton<IUserConsent>(consent);
        var page = context.Render<McpServerSettingsPage>();
        page.Find("[data-testid='mcp-agent-add-toggle']").Click();
        page.Find("[data-testid='mcp-agent-name-input']").Input("Manager session");
        Switch(page, "mcp-agent-new-scopes", "agents:grant").Click();

        page.Find("[data-testid='mcp-agent-create']").Click();

        Assert.Single(consent.Asked);
        Assert.Empty(grants.List());

        consent.Answer = UserConsentOutcome.Verified;
        page.Find("[data-testid='mcp-agent-create']").Click();

        Assert.Contains(McpScopes.AgentsGrant, Assert.Single(grants.List()).Scopes);
    }

    [Fact]
    public void A_delegated_agent_is_drawn_under_its_granter_with_who_granted_it_its_expiry_and_Revoke_only()
    {
        var grants = new FakeGrantStore();
        var manager = grants.Create("Manager session", ["sessions:dispatch", "work:read", "work:write", "agents:grant"], McpAgents.CreatedInSettings);
        grants.Create("Backlog delivery", ["work:read"], McpAgents.CreatedInSettings);
        var worker = grants.Create("Worker · Copilot", [], "self-registration");
        grants.Delegate(worker.Id, ["work:read", "work:write"], manager.Id, Now.AddDays(6).AddHours(2));
        using var context = Context(new FakeMcpServer { IsListening = true }, grants: grants);
        context.Services.AddSingleton<TimeProvider>(new FakeTimeProvider(Now));

        var page = context.Render<McpServerSettingsPage>();

        Assert.Equal(["Manager session", "Worker · Copilot", "Backlog delivery"], Column(page, "agent-row-name"));
        var row = page.Find("[data-testid='mcp-server-agent-delegated']");
        Assert.Contains("agent-row--delegated", row.ClassName, StringComparison.Ordinal);
        Assert.Equal(worker.Id, row.GetAttribute("data-grant"));
        Assert.Equal("Granted by Manager session · expires in 6 days · not used yet", row.QuerySelector("[data-testid='agent-row-meta']")!.TextContent.Trim());
        Assert.Null(row.QuerySelector("[data-testid='agent-row-edit']"));
        Assert.NotNull(row.QuerySelector("[data-testid='agent-row-revoke']"));
    }

    [Fact]
    public void Revoking_a_granter_on_the_card_takes_the_agents_it_granted_with_it()
    {
        var grants = new FakeGrantStore();
        var manager = grants.Create("Manager session", ["work:read", "agents:grant"], McpAgents.CreatedInSettings);
        var worker = grants.Create("Worker · Copilot", [], "self-registration");
        grants.Delegate(worker.Id, ["work:read"], manager.Id, Now.AddDays(7));
        using var context = Context(new FakeMcpServer { IsListening = true }, grants: grants);
        var page = context.Render<McpServerSettingsPage>();

        page.Find("[data-testid='mcp-server-agent'] [data-testid='agent-row-revoke']").Click();
        page.Find("[data-testid='mcp-server-agent'] [data-testid='agent-row-revoke-confirm']").Click();

        Assert.True(grants.Find(worker.Id)!.Revoked);
        Assert.Empty(page.FindAll("[data-testid='mcp-server-agent-delegated']"));
    }

    private sealed class FakeConsent : IUserConsent
    {
        public UserConsentOutcome Answer { get; set; } = UserConsentOutcome.Verified;

        public List<string> Asked { get; } = [];

        public Task<UserConsentOutcome> VerifyAsync(string message, CancellationToken cancellationToken = default)
        {
            Asked.Add(message);
            return Task.FromResult(Answer);
        }

        public Task<UserConsentOutcome> VerifyEveryTimeAsync(string message, CancellationToken cancellationToken = default) =>
            VerifyAsync(message, cancellationToken);
    }

    [Fact]
    public void Add_agent_fills_the_switches_from_the_role_and_a_switch_flipped_by_hand_makes_it_Custom()
    {
        using var context = Context(new FakeMcpServer { IsListening = true }, grants: new FakeGrantStore());
        var page = context.Render<McpServerSettingsPage>();

        page.Find("[data-testid='mcp-agent-add-toggle']").Click();

        Assert.Equal("Close", Text(page, "mcp-agent-add-toggle"));
        Assert.Equal("Coding agent", SelectedRole(page));
        Assert.Equal(McpAgents.PresetOf("Coding agent"), OnSwitches(page, "mcp-agent-new-scopes"));
        Assert.True(Switch(page, "mcp-agent-new-scopes", "devbook:decide").HasAttribute("disabled"));

        RoleSelect(page).Change("Read-only + capture");

        Assert.Equal(["work:read", "devbook:read", "inbox:capture"], OnSwitches(page, "mcp-agent-new-scopes"));

        Switch(page, "mcp-agent-new-scopes", "notify:ask").Click();

        Assert.Equal("Custom", SelectedRole(page));
        Assert.Equal(["work:read", "devbook:read", "notify:ask", "inbox:capture"], OnSwitches(page, "mcp-agent-new-scopes"));
    }

    [Fact]
    public void Create_agent_makes_the_grant_and_shows_the_registration_to_copy()
    {
        var grants = new FakeGrantStore();
        using var context = Context(new FakeMcpServer { IsListening = true }, grants: grants);
        var page = context.Render<McpServerSettingsPage>();
        page.Find("[data-testid='mcp-agent-add-toggle']").Click();
        RoleSelect(page).Change("Delivery flow");

        page.Find("[data-testid='mcp-agent-name-input']").Input("Copilot CLI · Backlog");
        page.Find("[data-testid='mcp-agent-create']").Click();

        var created = Assert.Single(grants.List());
        Assert.Equal("Copilot CLI · Backlog", created.Name);
        Assert.Equal(["work:read", "work:write", "devbook:read", "runs:write", "notify:ask"], created.Scopes);
        Assert.Equal(McpAgents.CreatedInSettings, created.CreatedBy);

        Assert.Empty(page.FindAll("[data-testid='mcp-server-agent-add']"));
        Assert.Equal("Register \"Copilot CLI · Backlog\"", Text(page, "agent-registration-title"));

        var endpoint = new Uri("http://127.0.0.1:5757/mcp");
        var claude = page.FindComponents<CopyButton>().Single(button => button.Instance.TestId == "agent-registration-copy-claude").Instance.Text;
        var copilot = page.FindComponents<CopyButton>().Single(button => button.Instance.TestId == "agent-registration-copy-copilot").Instance.Text;
        Assert.Equal(McpAgents.ClaudeCode(endpoint, created.Id, debug: IsDebug), claude);
        Assert.Equal(McpAgents.Copilot(endpoint, created.Id, debug: IsDebug), copilot);
        Assert.Contains($"--grant {created.Id}", claude, StringComparison.Ordinal);
        Assert.Contains($"--grant {created.Id}", Text(page, "agent-registration-snippet"), StringComparison.Ordinal);
        Assert.Equal(["Copilot CLI · Backlog"], Column(page, "agent-row-name"));

        page.Find("[data-testid='agent-registration-done']").Click();

        Assert.Empty(page.FindAll("[data-testid='mcp-server-agent-registration']"));
        Assert.Equal("Add agent", Text(page, "mcp-agent-add-toggle"));
    }

    [Theory]
    [InlineData("   ", "Give the agent a name.")]
    [InlineData("backlog DELIVERY", "An agent is already called backlog DELIVERY.")]
    public void A_blank_or_taken_name_is_refused_beside_the_field_and_nothing_is_made(string name, string refusal)
    {
        var grants = new FakeGrantStore();
        grants.Create("Backlog delivery", ["work:read"], McpAgents.CreatedInSettings);
        using var context = Context(new FakeMcpServer { IsListening = true }, grants: grants);
        var page = context.Render<McpServerSettingsPage>();
        page.Find("[data-testid='mcp-agent-add-toggle']").Click();

        page.Find("[data-testid='mcp-agent-name-input']").Input(name);
        page.Find("[data-testid='mcp-agent-create']").Click();

        Assert.Equal(refusal, Text(page, "mcp-agent-name-status"));
        Assert.Contains("setting__input--error", page.Find("[data-testid='mcp-agent-name-input']").ClassName, StringComparison.Ordinal);
        Assert.Single(grants.List());
        Assert.Single(page.FindAll("[data-testid='mcp-server-agent-add']"));
    }

    [Fact]
    public void A_store_that_cannot_be_written_says_so_on_the_card()
    {
        var grants = new FakeGrantStore();
        grants.Create("Backlog delivery", ["work:read"], McpAgents.CreatedInSettings);
        using var context = Context(new FakeMcpServer { IsListening = true }, grants: grants);
        var page = context.Render<McpServerSettingsPage>();
        grants.Failure = new IOException("mcp-grants.json does not parse");

        page.Find("[data-testid='agent-row-revoke']").Click();
        page.Find("[data-testid='agent-row-revoke-confirm']").Click();

        Assert.Equal(McpServerSettingsPage.AgentsUnreadable, Text(page, "mcp-server-agents-error"));
        Assert.Single(page.FindAll("[data-testid='mcp-server-agent']"));
    }

    /// <summary>The Unauthenticated row (local ADR 0093 §13): last on the card, saying it is
    /// what a call with no token gets, with Edit scopes and no Revoke - and it is no agent, so
    /// the headline does not count it.</summary>
    [Fact]
    public void The_unauthenticated_row_comes_last_with_no_Revoke_and_is_not_counted_as_an_agent()
    {
        using var temp = new TemporaryDirectory("mcp-agents-card-unauthenticated");
        var workspace = Workspace(temp);
        Assert.Null(workspace.SetMcpServerUnauthenticatedScopes([McpScopes.WorkRead]));
        var grants = new FakeGrantStore();
        grants.Create("Backlog delivery", ["work:read"], McpAgents.CreatedInSettings);
        using var context = Context(new FakeMcpServer { IsListening = true }, grants: grants);
        context.Services.AddSingleton(workspace);

        var frame = context.Render<SettingsFrame>(parameters => parameters
            .Add(f => f.Title, "MCP server")
            .AddChildContent<McpServerSettingsPage>());

        Assert.Equal("1 agent can reach Backlog.", frame.Find("[data-testid='settings-headline']").TextContent.Trim());
        // Last on the card: the last row drawn is the Unauthenticated one.
        Assert.Equal(
            ["Backlog delivery", McpAgents.UnauthenticatedName],
            frame.FindAll("[data-testid='agent-row-name']").Select(name => name.TextContent.Trim()));
        Assert.Equal(
            "mcp-server-agent-unauthenticated",
            frame.FindAll("[data-testid='agent-row-name']")[^1].Closest("li")!.GetAttribute("data-testid"));

        var row = frame.Find("[data-testid='mcp-server-agent-unauthenticated']");
        Assert.Equal(McpAgents.UnauthenticatedMeta, row.QuerySelector("[data-testid='agent-row-meta']")!.TextContent.Trim());
        Assert.Equal(["work:read"], row.QuerySelectorAll("[data-testid='agent-row-scope']").Select(chip => chip.TextContent.Trim()));
        Assert.Null(row.QuerySelector("[data-testid='agent-row-revoke']"));
        Assert.NotNull(row.QuerySelector("[data-testid='agent-row-edit']"));
    }

    /// <summary>With no agent at all the card still says so - the row is no agent - and still
    /// draws the row under the sentence.</summary>
    [Fact]
    public void With_no_agent_the_card_says_so_and_still_draws_the_unauthenticated_row()
    {
        using var temp = new TemporaryDirectory("mcp-agents-card-unauthenticated");
        using var context = Context(new FakeMcpServer { IsListening = true }, grants: new FakeGrantStore());
        context.Services.AddSingleton(Workspace(temp));

        var page = context.Render<McpServerSettingsPage>();

        Assert.Contains("No agent yet.", Text(page, "mcp-server-agents-none"), StringComparison.Ordinal);
        var row = page.Find("[data-testid='mcp-server-agent-unauthenticated']");
        Assert.Equal(["no scopes"], row.QuerySelectorAll(".badge").Select(chip => chip.TextContent.Trim()));
    }

    /// <summary>A host that keeps no grants - the web harness - shows no Unauthenticated row
    /// (local ADR 0093 §13).</summary>
    [Fact]
    public void A_host_that_keeps_no_grants_draws_no_unauthenticated_row()
    {
        using var temp = new TemporaryDirectory("mcp-agents-card-unauthenticated");
        using var context = Context(new FakeMcpServer { IsListening = true });
        context.Services.AddSingleton(Workspace(temp));

        var page = context.Render<McpServerSettingsPage>();

        Assert.Empty(page.FindAll("[data-testid='mcp-server-agent-unauthenticated']"));
    }

    /// <summary>Its switches draw every scope, the six it never offers locked and the rest -
    /// inbox:capture among them - switchable (local ADR 0093 §13).</summary>
    [Fact]
    public void The_unauthenticated_switches_lock_the_six_and_offer_the_rest_inbox_capture_included()
    {
        using var temp = new TemporaryDirectory("mcp-agents-card-unauthenticated");
        using var context = Context(new FakeMcpServer { IsListening = true }, grants: new FakeGrantStore());
        context.Services.AddSingleton(Workspace(temp));
        var page = context.Render<McpServerSettingsPage>();

        page.Find("[data-testid='mcp-server-agent-unauthenticated'] [data-testid='agent-row-edit']").Click();

        var drawn = page.FindAll("[data-testid='mcp-server-unauthenticated-scopes'] [data-scope]").Select(toggle => toggle.GetAttribute("data-scope")!).ToList();
        Assert.Equal(McpScopes.All, drawn);
        Assert.False(Switch(page, "mcp-server-unauthenticated-scopes", McpScopes.InboxCapture).HasAttribute("disabled"));

        foreach (var locked in McpScopes.NeverUnauthenticated)
        {
            Assert.True(Switch(page, "mcp-server-unauthenticated-scopes", locked).HasAttribute("disabled"), locked);
        }

        foreach (var offered in McpScopes.UnauthenticatedOfferable)
        {
            Assert.False(Switch(page, "mcp-server-unauthenticated-scopes", offered).HasAttribute("disabled"), offered);
        }
    }

    /// <summary>Switching a scope on asks Windows Hello first and stores it only on a yes; a
    /// cancelled or unavailable prompt leaves the row as it was. Switching one off asks
    /// nothing (local ADR 0093 §13).</summary>
    [Theory]
    [InlineData(UserConsentOutcome.Verified, true)]
    [InlineData(UserConsentOutcome.Declined, false)]
    [InlineData(UserConsentOutcome.NotAvailable, false)]
    public void Opening_an_unauthenticated_scope_asks_Windows_Hello_and_closing_one_does_not(UserConsentOutcome answer, bool opened)
    {
        using var temp = new TemporaryDirectory("mcp-agents-card-unauthenticated");
        var workspace = Workspace(temp);
        Assert.Null(workspace.SetMcpServerUnauthenticatedScopes([McpScopes.WorkRead]));
        var consent = new FakeConsent { Answer = answer };
        using var context = Context(new FakeMcpServer { IsListening = true }, grants: new FakeGrantStore());
        context.Services.AddSingleton(workspace);
        context.Services.AddSingleton<IUserConsent>(consent);
        var page = context.Render<McpServerSettingsPage>();
        page.Find("[data-testid='mcp-server-agent-unauthenticated'] [data-testid='agent-row-edit']").Click();

        Switch(page, "mcp-server-unauthenticated-scopes", McpScopes.DevbookRead).Click();

        Assert.Equal([McpAgents.UnauthenticatedConsent(McpScopes.DevbookRead)], consent.Asked);
        Assert.Equal(
            opened ? [McpScopes.WorkRead, McpScopes.DevbookRead] : [McpScopes.WorkRead],
            workspace.McpServerUnauthenticatedScopes);
        Assert.Equal(opened ? "true" : "false", Switch(page, "mcp-server-unauthenticated-scopes", McpScopes.DevbookRead).GetAttribute("aria-checked"));
        if (!opened) Assert.NotEmpty(page.FindAll("[data-testid='mcp-server-agents-error']"));

        // Closing one asks nothing and stores at once.
        Switch(page, "mcp-server-unauthenticated-scopes", McpScopes.WorkRead).Click();

        Assert.Single(consent.Asked);
        Assert.DoesNotContain(McpScopes.WorkRead, workspace.McpServerUnauthenticatedScopes);
    }

    /// <summary>Widening the Unauthenticated row must be a prompt UI automation cannot pass
    /// (local ADR 0093 §12), so a confirmation the person gave a moment ago does not answer it.</summary>
    [Fact]
    public async Task Opening_an_unauthenticated_scope_asks_Windows_Hello_even_within_a_remembered_confirmation()
    {
        using var temp = new TemporaryDirectory("mcp-agents-card-unauthenticated");
        var workspace = Workspace(temp);
        var consent = new FakeConsent();
        var remembered = new RememberedUserConsent(consent);
        Assert.Equal(UserConsentOutcome.Verified, await remembered.VerifyAsync("A setting a moment ago", TestContext.Current.CancellationToken));
        using var context = Context(new FakeMcpServer { IsListening = true }, grants: new FakeGrantStore());
        context.Services.AddSingleton(workspace);
        context.Services.AddSingleton<IUserConsent>(remembered);
        var page = context.Render<McpServerSettingsPage>();
        page.Find("[data-testid='mcp-server-agent-unauthenticated'] [data-testid='agent-row-edit']").Click();

        Switch(page, "mcp-server-unauthenticated-scopes", McpScopes.DevbookRead).Click();

        Assert.Equal(["A setting a moment ago", McpAgents.UnauthenticatedConsent(McpScopes.DevbookRead)], consent.Asked);
        Assert.Contains(McpScopes.DevbookRead, workspace.McpServerUnauthenticatedScopes);
    }

    /// <summary>inbox:capture opens like any offered scope: Windows Hello first, then stored.</summary>
    [Fact]
    public void Opening_inbox_capture_to_calls_with_no_token_asks_Windows_Hello_and_stores_it()
    {
        using var temp = new TemporaryDirectory("mcp-agents-card-unauthenticated");
        var workspace = Workspace(temp);
        var consent = new FakeConsent { Answer = UserConsentOutcome.Verified };
        using var context = Context(new FakeMcpServer { IsListening = true }, grants: new FakeGrantStore());
        context.Services.AddSingleton(workspace);
        context.Services.AddSingleton<IUserConsent>(consent);
        var page = context.Render<McpServerSettingsPage>();
        page.Find("[data-testid='mcp-server-agent-unauthenticated'] [data-testid='agent-row-edit']").Click();

        Switch(page, "mcp-server-unauthenticated-scopes", McpScopes.InboxCapture).Click();

        Assert.Equal([McpAgents.UnauthenticatedConsent(McpScopes.InboxCapture)], consent.Asked);
        Assert.Equal([McpScopes.InboxCapture], workspace.McpServerUnauthenticatedScopes);
    }

    /// <summary>The card follows the row when it changes from outside the page - another
    /// window, a test - since the workspace settings announce it.</summary>
    [Fact]
    public async Task The_unauthenticated_row_follows_a_change_made_elsewhere()
    {
        using var temp = new TemporaryDirectory("mcp-agents-card-unauthenticated");
        var workspace = Workspace(temp);
        using var context = Context(new FakeMcpServer { IsListening = true }, grants: new FakeGrantStore());
        context.Services.AddSingleton(workspace);
        var page = context.Render<McpServerSettingsPage>();

        await Task.Run(() => workspace.SetMcpServerUnauthenticatedScopes([McpScopes.NotifyAsk]), TestContext.Current.CancellationToken);

        page.WaitForAssertion(() => Assert.Equal(
            ["notify:ask"],
            page.Find("[data-testid='mcp-server-agent-unauthenticated']").QuerySelectorAll("[data-testid='agent-row-scope']").Select(chip => chip.TextContent.Trim())));
    }

    /// <summary>The workspace settings over a test's own folder.</summary>
    private static Backlog.Infrastructure.FileSystem.WorkspaceSettingsStore Workspace(TemporaryDirectory temp) =>
        new(temp.Path, Path.Combine(temp.Path, "settings.json"));

    [Fact]
    public void No_agent_yet_says_so_in_a_sentence()
    {
        using var context = Context(new FakeMcpServer { IsListening = true }, grants: new FakeGrantStore());

        var page = context.Render<McpServerSettingsPage>();

        Assert.Contains("No agent yet.", Text(page, "mcp-server-agents-none"), StringComparison.Ordinal);
        Assert.Equal("Add agent", Text(page, "mcp-agent-add-toggle"));
    }

    [Fact]
    public async Task The_card_follows_a_grant_made_on_another_thread()
    {
        var grants = new FakeGrantStore();
        using var context = Context(new FakeMcpServer { IsListening = true }, grants: grants);
        var page = context.Render<McpServerSettingsPage>();

        await Task.Run(() => grants.Create("Question hook", ["notify:ask"], "upgrade"), TestContext.Current.CancellationToken);

        page.WaitForAssertion(() => Assert.Equal(["Question hook"], Column(page, "agent-row-name")));
    }

    [Fact]
    public async Task Leaving_the_page_lets_go_of_the_grant_store_s_event()
    {
        var grants = new FakeGrantStore();
        using var context = Context(new FakeMcpServer { IsListening = true }, grants: grants);
        context.Render<McpServerSettingsPage>();
        Assert.Equal(1, grants.Subscribers);

        await context.DisposeComponentsAsync();

        Assert.Equal(0, grants.Subscribers);
    }

#if DEBUG
    private const bool IsDebug = true;
#else
    private const bool IsDebug = false;
#endif

    private static AngleSharp.Dom.IElement RoleSelect(IRenderedComponent<McpServerSettingsPage> page) =>
        page.Find("[data-testid='mcp-agent-role-select'] select");

    private static string? SelectedRole(IRenderedComponent<McpServerSettingsPage> page) =>
        RoleSelect(page).GetAttribute("value")
        ?? RoleSelect(page).QuerySelectorAll("option").FirstOrDefault(option => option.HasAttribute("selected"))?.GetAttribute("value");

    private static AngleSharp.Dom.IElement Switch(IRenderedComponent<McpServerSettingsPage> page, string group, string scope) =>
        page.Find($"[data-testid='{group}'] [data-scope='{scope}'] button[role='switch']");

    private static string[] OnSwitches(IRenderedComponent<McpServerSettingsPage> page, string group) =>
        [.. page.FindAll($"[data-testid='{group}'] [data-scope]")
            .Where(toggle => toggle.QuerySelector("button[role='switch']")?.GetAttribute("aria-checked") == "true")
            .Select(toggle => toggle.GetAttribute("data-scope")!)];

    /// <summary>The grants in memory, numbered ids, versions raised the way the file store
    /// raises them, and every call throwing <see cref="Failure"/> while it is set.</summary>
    // Differs from FailableMcpGrantStore: keeps its own grants in memory with numbered ids, counts revokes and subscribers, and wraps no inner store.
    private sealed class FakeGrantStore : IMcpGrantStore
    {
        private readonly List<McpGrant> _grants = [];
        private readonly Lock _gate = new();
        private Action? _changed;

        public Exception? Failure { get; set; }

        public int Revokes { get; private set; }

        public int Subscribers => _changed?.GetInvocationList().Length ?? 0;

        public event Action? Changed
        {
            add => _changed += value;
            remove => _changed -= value;
        }

        public IReadOnlyList<McpGrant> List()
        {
            Fail();
            lock (_gate) return [.. _grants];
        }

        public McpGrant? Find(string id)
        {
            Fail();
            lock (_gate) return _grants.FirstOrDefault(grant => grant.Id == id);
        }

        public McpGrant Create(string name, IReadOnlyList<string> scopes, string createdBy, string? repository = null)
        {
            Fail();
            Grantable(scopes);
            McpGrant grant;
            lock (_gate)
            {
                grant = new McpGrant($"g_{_grants.Count + 1:D16}", name, [.. scopes], 1, createdBy, Now, false, Repository: repository);
                _grants.Add(grant);
            }

            _changed?.Invoke();
            return grant;
        }

        public McpGrant? SetScopes(string id, IReadOnlyList<string> scopes)
        {
            Grantable(scopes);
            return Replace(id, grant => grant.Revoked ? null : grant with { Scopes = [.. scopes], Version = grant.Version + 1 });
        }

        /// <summary>The file store's refusal: a scope no grant may hold.</summary>
        private static void Grantable(IReadOnlyList<string> scopes)
        {
            if (scopes.FirstOrDefault(scope => !McpScopes.IsGrantable(scope)) is { } refused)
            {
                throw new ArgumentException($"No grant may hold '{refused}'.", nameof(scopes));
            }
        }

        public McpGrant? Delegate(string id, IReadOnlyList<string> scopes, string grantedBy, DateTimeOffset expiresAt)
        {
            Grantable(scopes);
            return Replace(id, grant => grant.Revoked ? null : grant with { Scopes = [.. scopes], GrantedBy = grantedBy, ExpiresAt = expiresAt, Version = grant.Version + 1 });
        }

        public McpGrant? Revoke(string id)
        {
            var revoked = Replace(id, grant => grant with { Revoked = true, Version = grant.Version + 1 });
            if (revoked is null) return null;

            Revokes++;
            foreach (var delegated in List().Where(grant => !grant.Revoked && grant.GrantedBy == id).ToList())
            {
                Replace(delegated.Id, grant => grant with { Revoked = true, Version = grant.Version + 1 });
            }

            return revoked;
        }

        private McpGrant? Replace(string id, Func<McpGrant, McpGrant?> change)
        {
            Fail();
            McpGrant? changed;
            lock (_gate)
            {
                var index = _grants.FindIndex(grant => grant.Id == id);
                if (index < 0 || change(_grants[index]) is not { } next) return null;

                _grants[index] = changed = next;
            }

            _changed?.Invoke();
            return changed;
        }

        /// <summary>Writes scopes past the refusal, the way a hand-edited file holds them.</summary>
        public void Smuggle(string id, IReadOnlyList<string> scopes)
        {
            lock (_gate)
            {
                var index = _grants.FindIndex(grant => grant.Id == id);
                _grants[index] = _grants[index] with { Scopes = [.. scopes] };
            }
        }

        private void Fail()
        {
            if (Failure is { } failure) throw failure;
        }
    }
}
