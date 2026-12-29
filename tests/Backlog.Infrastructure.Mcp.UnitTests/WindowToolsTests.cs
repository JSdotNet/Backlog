using System.ComponentModel;
using System.Reflection;

using Backlog.SharedKernel;

using ModelContextProtocol;

namespace Backlog.Infrastructure.Mcp.UnitTests;

/// <summary>
/// <c>open_window</c> (local ADR 0098 §10): what it opens, what it links to, and what it
/// refuses before doing either.
/// </summary>
public class WindowToolsTests
{
    [Fact]
    public async Task Desktop_opens_one_native_window_and_answers_the_backlog_link()
    {
        var host = new FakeSurfaceWindows();
        var tools = new WindowTools(FakeSurfaceWindows.Catalog(), host);

        var answer = await tools.OpenAsync("tasks", "desktop", plan: "+shell-pop-out-windows");

        Assert.True(answer.Opened);
        Assert.Equal("tasks", answer.Surface);
        Assert.Equal("desktop", answer.Target);
        Assert.Null(answer.Url);
        Assert.Equal("backlog://window/tasks?plan=shell-pop-out-windows", answer.BacklogLink);

        var (surfaceId, query) = Assert.Single(host.Opened);
        Assert.Equal("tasks", surfaceId);
        Assert.Equal(new Dictionary<string, string> { ["plan"] = "shell-pop-out-windows" }, query);
        Assert.Empty(host.Linked);
    }

    [Fact]
    public async Task Every_desktop_call_opens_another_window()
    {
        var host = new FakeSurfaceWindows();
        var tools = new WindowTools(FakeSurfaceWindows.Catalog(), host);

        await tools.OpenAsync("devbook", "desktop");
        await tools.OpenAsync("devbook", "desktop");

        Assert.Equal(2, host.Opened.Count);
    }

    [Fact]
    public async Task Web_answers_the_tokenized_link_and_opens_nothing()
    {
        var host = new FakeSurfaceWindows();
        var tools = new WindowTools(FakeSurfaceWindows.Catalog(), host);

        var answer = await tools.OpenAsync("devbook", "web", chapter: ".devbook/arc42/adr/0043-a-surface-can-open-in-its-own-window.md", scope: "JSdotNet/Backlog");

        Assert.False(answer.Opened);
        Assert.Empty(host.Opened);
        Assert.Equal(
            "http://localhost:5757/window/devbook?chapter=.devbook%2Farc42%2Fadr%2F0043-a-surface-can-open-in-its-own-window.md&scope=JSdotNet%2FBacklog&t=token",
            answer.Url);
        Assert.Equal(
            "backlog://window/devbook?chapter=.devbook%2Farc42%2Fadr%2F0043-a-surface-can-open-in-its-own-window.md&scope=JSdotNet%2FBacklog",
            answer.BacklogLink);
    }

    /// <summary>The host logs every link it mints with the caller (local ADR 0093 §11); a
    /// call with no MCP client behind it names the generic caller.</summary>
    [Fact]
    public async Task Web_hands_the_host_the_caller_a_minted_link_is_logged_for()
    {
        var host = new FakeSurfaceWindows();
        var tools = new WindowTools(FakeSurfaceWindows.Catalog(), host);

        await tools.OpenAsync("tasks", "web");
        await tools.OpenAsync("tasks", "desktop");

        Assert.Equal([WindowTools.UnnamedCaller], host.Callers);
    }

    [Theory]
    [InlineData("claude-code", "2.1.0", "claude-code 2.1.0")]
    [InlineData("claude-code", null, "claude-code")]
    [InlineData("  claude-ai  ", " 1.0 ", "claude-ai 1.0")]
    [InlineData("", "", WindowTools.UnnamedCaller)]
    [InlineData("   ", null, WindowTools.UnnamedCaller)]
    [InlineData("evil\r\nINFO forged line", "1", "evilINFO forged line 1")]
    [InlineData("evil\u2028INFO\u2029forged", "1", "evilINFOforged 1")]
    public void The_caller_is_the_clients_own_name_and_version_with_no_line_of_its_own(string name, string? version, string expected)
    {
        Assert.Equal(expected, WindowTools.Caller(new ModelContextProtocol.Protocol.Implementation { Name = name, Version = version! }));
    }

    [Fact]
    public void A_caller_with_no_client_and_an_overlong_name_are_both_bounded()
    {
        Assert.Equal(WindowTools.UnnamedCaller, WindowTools.Caller(null));
        Assert.Equal(120, WindowTools.Caller(new ModelContextProtocol.Protocol.Implementation { Name = new string('a', 500), Version = "1" }).Length);
    }

    [Fact]
    public async Task The_link_carries_the_keys_in_the_order_the_record_lists_them()
    {
        var tools = new WindowTools(FakeSurfaceWindows.Catalog(), new FakeSurfaceWindows());

        var answer = await tools.OpenAsync("tasks", "web", entry: "8cb393df-7bf7-4573-b1c1-ba09882ca70d", plan: "shell-pop-out-windows");

        Assert.Equal(
            "backlog://window/tasks?plan=shell-pop-out-windows&entry=8cb393df-7bf7-4573-b1c1-ba09882ca70d",
            answer.BacklogLink);
    }

    /// <summary>The Brain takes a note's path alone, and the older way of naming it — the
    /// Devbook with <c>scope</c> <c>brain</c> — opens the same window.</summary>
    [Theory]
    [InlineData("brain", "notes/today.md", null, "backlog://window/brain?chapter=notes%2Ftoday.md")]
    [InlineData("brain", null, null, "backlog://window/brain")]
    [InlineData("devbook", "notes/today.md", "brain", "backlog://window/brain?chapter=notes%2Ftoday.md")]
    [InlineData(" devbook ", " notes\\today.md ", " brain ", "backlog://window/brain?chapter=notes%2Ftoday.md")]
    [InlineData("devbook", null, "brain", "backlog://window/brain")]
    public async Task The_brain_opens_in_its_window_on_the_note_asked_for(string surface, string? chapter, string? scope, string link)
    {
        var host = new FakeSurfaceWindows();
        var tools = new WindowTools(FakeSurfaceWindows.Catalog(), host);

        var answer = await tools.OpenAsync(surface, "desktop", chapter: chapter, scope: scope);

        Assert.Equal("brain", answer.Surface);
        Assert.Equal(link, answer.BacklogLink);
        Assert.Equal("Brain is open in its window.", answer.Answer);
        Assert.Equal("brain", Assert.Single(host.Opened).SurfaceId);
    }

    [Fact]
    public async Task The_calendar_opens_in_its_one_window()
    {
        var host = new FakeSurfaceWindows();
        var tools = new WindowTools(FakeSurfaceWindows.Catalog(), host);

        var answer = await tools.OpenAsync("calendar", "desktop");

        Assert.True(answer.Opened);
        Assert.Equal("Calendar is open in its window.", answer.Answer);
        Assert.Equal("backlog://window/calendar", answer.BacklogLink);
        var (surfaceId, query) = Assert.Single(host.Opened);
        Assert.Equal("calendar", surfaceId);
        Assert.Empty(query);
    }

    [Fact]
    public async Task Insights_opens_in_its_one_window_on_the_tab_named()
    {
        var host = new FakeSurfaceWindows();
        var tools = new WindowTools(FakeSurfaceWindows.Catalog(), host);

        var answer = await tools.OpenAsync("insights", "desktop", tab: "sessions");

        Assert.True(answer.Opened);
        Assert.Equal("Insights is open in its window.", answer.Answer);
        Assert.Equal("backlog://window/insights?tab=sessions", answer.BacklogLink);
        var (surfaceId, query) = Assert.Single(host.Opened);
        Assert.Equal("insights", surfaceId);
        Assert.Equal(new Dictionary<string, string> { ["tab"] = "sessions" }, query);
    }

    /// <summary>.devbook/domain/events/requirements.md#requirement-an-assistant-opens-the-events-window-on-an-event</summary>
    [Fact]
    public async Task An_event_is_named()
    {
        var host = new FakeSurfaceWindows();
        var tools = new WindowTools(FakeSurfaceWindows.Catalog(), host);

        var answer = await tools.OpenAsync("events", "desktop", @event: $" {NdcOslo} ");

        Assert.True(answer.Opened);
        Assert.Equal("Events is open in its window.", answer.Answer);
        Assert.Equal($"backlog://window/events?event={NdcOslo}", answer.BacklogLink);
        var (surfaceId, query) = Assert.Single(host.Opened);
        Assert.Equal("events", surfaceId);
        Assert.Equal(new Dictionary<string, string> { ["event"] = NdcOslo }, query);
    }

    /// <summary>.devbook/domain/events/requirements.md#requirement-an-assistant-opens-the-events-window-on-an-event</summary>
    [Theory]
    [InlineData("tasks", "desktop")]
    [InlineData("tasks", "web")]
    [InlineData("board", "desktop")]
    [InlineData("devbook", "desktop")]
    [InlineData("brain", "desktop")]
    public async Task An_event_is_named_for_another_surface(string surface, string target)
    {
        var host = new FakeSurfaceWindows();
        var tools = new WindowTools(FakeSurfaceWindows.Catalog(), host);

        var refusal = await Assert.ThrowsAsync<McpException>(() => tools.OpenAsync(surface, target, @event: NdcOslo));

        Assert.Contains("window.event_not_accepted", refusal.Message, StringComparison.Ordinal);
        Assert.Contains("does not take event", refusal.Message, StringComparison.Ordinal);
        Assert.Empty(host.Opened);
        Assert.Empty(host.Linked);
    }

    private const string NdcOslo = "5b0f8f0e-7d5c-4a3e-9a55-0d0f3e3c2b11";

    /// <summary>local ADR 0098 §4: the tab the older id adds is dropped, one the caller gave
    /// is refused.</summary>
    [Fact]
    public async Task An_older_factory_link_on_the_Brain_opens_the_Brain()
    {
        var host = new FakeSurfaceWindows();
        var tools = new WindowTools(FakeSurfaceWindows.Catalog(), host);

        var answer = await tools.OpenAsync("factory", "desktop", scope: "brain");
        await Assert.ThrowsAsync<McpException>(() => tools.OpenAsync("devbook", "desktop", tab: "factory", scope: "brain"));

        Assert.Equal("backlog://window/brain", answer.BacklogLink);
        Assert.Equal("brain", Assert.Single(host.Opened).SurfaceId);
    }

    [Theory]
    [InlineData("brain", "notes/today.md")]
    [InlineData("brain", null)]
    [InlineData("JSdotNet/Backlog", "notes/today.md")]
    public async Task The_brain_takes_no_scope(string scope, string? chapter)
    {
        var host = new FakeSurfaceWindows();
        var tools = new WindowTools(FakeSurfaceWindows.Catalog(), host);

        var refusal = await Assert.ThrowsAsync<McpException>(() => tools.OpenAsync("brain", "desktop", chapter: chapter, scope: scope));

        Assert.Contains("Brain does not take scope", refusal.Message, StringComparison.Ordinal);
        Assert.Empty(host.Opened);
    }

    [Fact]
    public async Task A_host_without_native_windows_says_so_and_still_answers_the_link()
    {
        var tools = new WindowTools(FakeSurfaceWindows.Catalog(), new FakeSurfaceWindows(nativeWindows: false));

        var answer = await tools.OpenAsync("board", "desktop");

        Assert.False(answer.Opened);
        Assert.Contains("No window was opened for Board", answer.Answer, StringComparison.Ordinal);
        Assert.Equal("backlog://window/board", answer.BacklogLink);
    }

    [Fact]
    public async Task Web_while_nothing_serves_the_pages_answers_no_url()
    {
        var host = new FakeSurfaceWindows(listenerPort: null);
        var tools = new WindowTools(FakeSurfaceWindows.Catalog(), host);

        var answer = await tools.OpenAsync("tasks", "web");

        Assert.Null(answer.Url);
        Assert.Equal("backlog://window/tasks", answer.BacklogLink);
        Assert.Empty(host.Linked);
    }

    [Theory]
    [InlineData("nope")]
    [InlineData(ShellSurface.ProposalsId)]
    [InlineData("roadmap")]
    [InlineData("")]
    public async Task A_surface_the_catalog_does_not_offer_is_not_available_and_lists_what_is(string surface)
    {
        var features = new FakeAppFeatureSettings(FakeSurfaceWindows.RoadmapFeature);
        features.SetEnabled(FakeSurfaceWindows.RoadmapFeature, enabled: false);
        var host = new FakeSurfaceWindows();
        var tools = new WindowTools(FakeSurfaceWindows.Catalog(features), host);

        foreach (var target in new[] { "desktop", "web" })
        {
            var refusal = await Assert.ThrowsAsync<McpException>(() => tools.OpenAsync(surface, target));

            Assert.Contains("not available", refusal.Message, StringComparison.Ordinal);
            Assert.Contains("Available: tasks, board, devbook, brain, calendar, events, insights", refusal.Message, StringComparison.Ordinal);
        }

        Assert.Empty(host.Opened);
        Assert.Empty(host.Linked);
    }

    [Fact]
    public async Task A_key_the_surface_did_not_register_is_refused_before_anything_opens()
    {
        var host = new FakeSurfaceWindows();
        var tools = new WindowTools(FakeSurfaceWindows.Catalog(), host);

        var refusal = await Assert.ThrowsAsync<McpException>(() => tools.OpenAsync("board", "web", entry: "8cb393df-7bf7-4573-b1c1-ba09882ca70d"));

        Assert.Contains("Board does not take entry", refusal.Message, StringComparison.Ordinal);
        Assert.Empty(host.Linked);
    }

    [Theory]
    [InlineData("JSdotNet/Backlog", null)]
    [InlineData("not a repo", "chapter.md")]
    [InlineData("a/b/c", "chapter.md")]
    public async Task A_scope_without_its_chapter_or_out_of_shape_is_refused(string scope, string? chapter)
    {
        var host = new FakeSurfaceWindows();
        var tools = new WindowTools(FakeSurfaceWindows.Catalog(), host);

        await Assert.ThrowsAsync<McpException>(() => tools.OpenAsync("devbook", "desktop", chapter: chapter, scope: scope));
        Assert.Empty(host.Opened);
    }

    [Theory]
    [InlineData(null, "backlog://window/devbook?tab=factory")]
    [InlineData("JSdotNet/Backlog", "backlog://window/devbook?tab=factory&scope=JSdotNet%2FBacklog")]
    public async Task A_tab_travels_with_an_optional_scope(string? scope, string link)
    {
        var host = new FakeSurfaceWindows();
        var tools = new WindowTools(FakeSurfaceWindows.Catalog(), host);

        var answer = await tools.OpenAsync("devbook", "desktop", tab: " factory ", scope: scope);

        Assert.Equal(link, answer.BacklogLink);
        Assert.Equal("factory", Assert.Single(host.Opened).Query["tab"]);
    }

    [Fact]
    public async Task A_chapter_with_a_tab_is_refused()
    {
        var host = new FakeSurfaceWindows();
        var tools = new WindowTools(FakeSurfaceWindows.Catalog(), host);

        var refusal = await Assert.ThrowsAsync<McpException>(() => tools.OpenAsync("devbook", "desktop", chapter: "a.md", tab: "factory"));

        Assert.Contains("chapter or tab", refusal.Message, StringComparison.Ordinal);
        Assert.Empty(host.Opened);
    }

    /// <summary>local ADR 0098 §4</summary>
    [Fact]
    public async Task The_older_factory_id_answers_the_devbook_link()
    {
        var host = new FakeSurfaceWindows();
        var tools = new WindowTools(FakeSurfaceWindows.Catalog(), host);

        var answer = await tools.OpenAsync("factory", "desktop", scope: "JSdotNet/Backlog");

        Assert.Equal("devbook", answer.Surface);
        Assert.Equal("backlog://window/devbook?tab=factory&scope=JSdotNet%2FBacklog", answer.BacklogLink);
        Assert.Equal("devbook", Assert.Single(host.Opened).SurfaceId);
    }

    [Fact]
    public async Task The_older_factory_id_is_not_available_while_its_flag_is_off()
    {
        var features = new FakeAppFeatureSettings(FakeSurfaceWindows.RoadmapFeature, FakeSurfaceWindows.FactoryFeature);
        features.SetEnabled(FakeSurfaceWindows.FactoryFeature, enabled: false);
        var host = new FakeSurfaceWindows();
        var tools = new WindowTools(FakeSurfaceWindows.Catalog(features), host);

        var refusal = await Assert.ThrowsAsync<McpException>(() => tools.OpenAsync("factory", "desktop"));

        Assert.Contains("The surface 'factory' is not available. Available: tasks, roadmap, board, devbook", refusal.Message, StringComparison.Ordinal);
        Assert.Empty(host.Opened);
    }

    [Fact]
    public async Task A_plan_that_is_only_its_sigil_is_refused()
    {
        var host = new FakeSurfaceWindows();
        var tools = new WindowTools(FakeSurfaceWindows.Catalog(), host);

        await Assert.ThrowsAsync<McpException>(() => tools.OpenAsync("tasks", "desktop", plan: "+"));
        Assert.Empty(host.Opened);
    }

    [Theory]
    [InlineData("window")]
    [InlineData("")]
    public async Task A_target_that_is_neither_desktop_nor_web_is_refused(string target)
    {
        var host = new FakeSurfaceWindows();
        var tools = new WindowTools(FakeSurfaceWindows.Catalog(), host);

        await Assert.ThrowsAsync<McpException>(() => tools.OpenAsync("tasks", target));
        Assert.Empty(host.Opened);
        Assert.Empty(host.Linked);
    }

    /// <summary>A model reads the description to decide how to call the tool, so it has
    /// to say that only <c>desktop</c> opens a window — or every call opens one.</summary>
    [Fact]
    public void The_description_says_only_desktop_opens_a_window()
    {
        var description = typeof(WindowTools)
            .GetMethod(nameof(WindowTools.OpenAsync), BindingFlags.Public | BindingFlags.Instance)!
            .GetCustomAttribute<DescriptionAttribute>()!
            .Description;

        Assert.Contains("With target \"web\" it opens nothing", description, StringComparison.Ordinal);
        Assert.Contains("Only with target \"desktop\" does it open a window", description, StringComparison.Ordinal);
    }

    /// <summary>No flag gates the tool (local ADR 0098 §10): it is listed with every
    /// feature off.</summary>
    [Fact]
    public void Open_window_is_exposed_with_every_feature_off()
    {
        var everythingOff = new FakeAppFeatureSettings([.. BacklogMcpTools.Groups.Select(group => group.FeatureKey).OfType<string>()]);
        foreach (var key in everythingOff.Enabled.ToList()) everythingOff.SetEnabled(key, enabled: false);

        Assert.True(BacklogMcpTools.IsExposed(WindowTools.OpenWindow, everythingOff));
        Assert.True(BacklogMcpTools.IsCallable(WindowTools.OpenWindow, everythingOff));
    }
}
