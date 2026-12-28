using Microsoft.AspNetCore.Components.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.UI.Components.UnitTests;

/// <summary>
/// The chrome a phone app wears: the tab bar along the bottom, and the line in
/// the title bar that says where sync stands.
/// </summary>
public sealed class ShellTests
{
    private static readonly IReadOnlyList<NavItem> Tabs =
    [
        new("", "Inbox", Match: true),
        new("note", "Note"),
        new("tasks", "Tasks")
    ];

    [Fact]
    public void The_tab_bar_is_a_labelled_nav_of_one_link_per_destination()
    {
        using var context = new BunitContext();

        var bar = context.Render<TabBar>(parameters => parameters
            .Add(p => p.Items, Tabs)
            .Add(p => p.AriaLabel, "Sections")
            .Add(p => p.TestId, "tab-bar"));

        var nav = bar.Find("nav[data-testid='tab-bar']");
        Assert.Equal("Sections", nav.GetAttribute("aria-label"));

        var links = bar.FindAll("a.tab-bar__tab");
        Assert.Equal(["Inbox", "Note", "Tasks"], links.Select(link => link.TextContent));
        Assert.NotNull(bar.Find("[data-testid='tab-bar-note']"));
    }

    [Fact]
    public void Only_the_tab_for_the_current_route_is_lit_and_the_root_does_not_light_everywhere()
    {
        using var context = new BunitContext();
        context.Services.GetRequiredService<NavigationManager>().NavigateTo("tasks");

        var bar = context.Render<TabBar>(parameters => parameters
            .Add(p => p.Items, Tabs)
            .Add(p => p.TestId, "tab-bar"));

        var active = bar.FindAll(".tab-bar__tab--active");
        Assert.Single(active);
        Assert.Equal("Tasks", active[0].TextContent);
        Assert.Equal("page", bar.Find("[data-testid='tab-bar-tasks']").GetAttribute("aria-current"));
        Assert.Null(bar.Find("[data-testid='tab-bar-inbox']").GetAttribute("aria-current"));
    }

    [Fact]
    public void A_tab_given_a_glyph_draws_it_above_its_word_hidden_so_the_word_stays_its_name()
    {
        using var context = new BunitContext();
        IReadOnlyList<NavItem> tabs =
        [
            new("", "Today", Match: true, Icon: Glyph<SunIcon>()),
            new("standup", "Stand-up", Icon: Glyph<TargetIcon>())
        ];

        var bar = context.Render<TabBar>(parameters => parameters
            .Add(p => p.Items, tabs)
            .Add(p => p.TestId, "tab-bar"));

        var standUp = bar.Find("[data-testid='tab-bar-stand-up']");
        var parts = standUp.Children.Select(child => child.ClassName).ToArray();
        Assert.Equal(["tab-bar__icon", "tab-bar__label"], parts);

        var glyph = standUp.QuerySelector(".tab-bar__icon svg.target-icon")!;
        Assert.Equal("true", glyph.GetAttribute("aria-hidden"));
        Assert.Equal("false", glyph.GetAttribute("focusable"));
        Assert.Equal("20", glyph.GetAttribute("width"));

        Assert.Equal("Stand-up", standUp.TextContent.Trim());
        Assert.Equal(["Today", "Stand-up"], bar.FindAll("a.tab-bar__tab").Select(link => link.TextContent.Trim()));
        Assert.NotNull(bar.Find("[data-testid='tab-bar-today'] .tab-bar__icon svg.sun-icon"));
    }

    private static RenderFragment Glyph<TIcon>() where TIcon : IComponent => builder =>
    {
        builder.OpenComponent<TIcon>(0);
        builder.AddAttribute(1, "Size", "20");
        builder.CloseComponent();
    };

    [Fact]
    public void A_tab_without_a_glyph_is_its_word_alone()
    {
        using var context = new BunitContext();

        var bar = context.Render<TabBar>(parameters => parameters
            .Add(p => p.Items, Tabs)
            .Add(p => p.TestId, "tab-bar"));

        Assert.Empty(bar.FindAll(".tab-bar__icon"));
        Assert.Empty(bar.FindAll(".tab-bar__label"));
        Assert.Empty(bar.Find("[data-testid='tab-bar-note']").Children);
    }

    /// <summary>An icon-only tab (<c>.devbook/design/interaction-guidelines.md#phone-tab-bar</c>)
    /// shows its glyph alone, still hidden; its word stays its name as visually hidden text and
    /// its tooltip, and the tab keeps its test id. Its siblings are drawn as before.</summary>
    [Fact]
    public void An_icon_only_tab_shows_its_glyph_alone_and_is_still_named_by_its_word()
    {
        using var context = new BunitContext();
        IReadOnlyList<NavItem> tabs =
        [
            new("", "Today", Match: true, Icon: Glyph<SunIcon>()),
            new("notifications", "Notifications", Icon: Glyph<BellIcon>(), IconOnly: true)
        ];

        var bar = context.Render<TabBar>(parameters => parameters
            .Add(p => p.Items, tabs)
            .Add(p => p.TestId, "tab-bar"));

        var tab = bar.Find("[data-testid='tab-bar-notifications']");
        Assert.Equal(["tab-bar__icon", "sr-only"], tab.Children.Select(child => child.ClassName));
        Assert.Equal("true", tab.QuerySelector(".tab-bar__icon svg.bell-icon")!.GetAttribute("aria-hidden"));
        Assert.Null(tab.QuerySelector(".tab-bar__label"));
        Assert.Equal("Notifications", tab.QuerySelector(".sr-only")!.TextContent);
        Assert.Equal("Notifications", tab.TextContent.Trim());
        Assert.Equal("Notifications", tab.GetAttribute("title"));
        Assert.Contains("tab-bar__tab--icon", tab.ClassList);

        var today = bar.Find("[data-testid='tab-bar-today']");
        Assert.Null(today.GetAttribute("title"));
        Assert.DoesNotContain("tab-bar__tab--icon", today.ClassList);
        Assert.Equal(["tab-bar__icon", "tab-bar__label"], today.Children.Select(child => child.ClassName));
    }

    [Fact]
    public void An_icon_only_tab_is_lit_on_its_route_like_any_other()
    {
        using var context = new BunitContext();
        context.Services.GetRequiredService<NavigationManager>().NavigateTo("notifications/42");
        IReadOnlyList<NavItem> tabs =
        [
            new("", "Today", Match: true, Icon: Glyph<SunIcon>()),
            new("notifications", "Notifications", Icon: Glyph<BellIcon>(), IconOnly: true)
        ];

        var bar = context.Render<TabBar>(parameters => parameters
            .Add(p => p.Items, tabs)
            .Add(p => p.TestId, "tab-bar"));

        var active = Assert.Single(bar.FindAll(".tab-bar__tab--active"));
        Assert.Equal("tab-bar-notifications", active.GetAttribute("data-testid"));
        Assert.Equal("page", active.GetAttribute("aria-current"));
    }

    /// <summary>Icon-only needs a glyph to show; without one the word is all there is, so it shows.</summary>
    [Fact]
    public void An_icon_only_tab_without_a_glyph_falls_back_to_its_word()
    {
        using var context = new BunitContext();

        var bar = context.Render<TabBar>(parameters => parameters
            .Add(p => p.Items, [new NavItem("notifications", "Notifications", IconOnly: true)])
            .Add(p => p.TestId, "tab-bar"));

        var tab = bar.Find("[data-testid='tab-bar-notifications']");
        Assert.Empty(tab.Children);
        Assert.Equal("Notifications", tab.TextContent);
        Assert.Null(tab.GetAttribute("title"));
    }

    [Theory]
    [InlineData(0, "just now")]
    [InlineData(-30, "just now")]
    [InlineData(59, "just now")]
    [InlineData(3 * 60, "3m ago")]
    [InlineData(2 * 3600 + 5, "2h ago")]
    [InlineData(4 * 86400, "4d ago")]
    public void Elapsed_time_is_said_in_the_unit_a_glance_wants(int seconds, string expected) =>
        Assert.Equal(expected, SyncStatusLine.Relative(TimeSpan.FromSeconds(seconds)));

    [Fact]
    public void Each_reading_has_its_own_words()
    {
        var now = new DateTimeOffset(2026, 9, 25, 9, 30, 0, TimeSpan.Zero);

        Assert.Equal("Not paired", SyncStatusLine.Describe(SyncStatusReading.NotPaired, now));
        Assert.Equal("Synced 3m ago", SyncStatusLine.Describe(SyncStatusReading.Synced(now.AddMinutes(-3)), now));
        Assert.Equal("Not synced yet", SyncStatusLine.Describe(SyncStatusReading.Synced(null), now));
        Assert.Equal("Offline — 2 waiting", SyncStatusLine.Describe(SyncStatusReading.Offline(2), now));
    }

    [Fact]
    public void The_status_line_is_a_polite_status_region_whose_words_carry_the_state()
    {
        using var context = new BunitContext();

        var line = context.Render<SyncStatusLine>(parameters => parameters
            .Add(p => p.Reading, SyncStatusReading.Offline(1))
            .Add(p => p.TestId, "sync-status"));

        var region = line.Find("[data-testid='sync-status']");
        Assert.Equal("status", region.GetAttribute("role"));
        Assert.Equal("polite", region.GetAttribute("aria-live"));
        Assert.Equal("offline", region.GetAttribute("data-sync-state"));
        Assert.Contains("sync-status--offline", region.ClassList);
        Assert.Equal("Offline — 1 waiting", line.Find(".sync-status__text").TextContent);
        Assert.Equal("true", line.Find(".sync-status__dot").GetAttribute("aria-hidden"));
    }

    /// <summary>With no <c>Now</c> given, "ago" is measured from the host's clock
    /// (app-defaults ADR 0007), so a test pins it with a FakeTimeProvider.</summary>
    [Fact]
    public void Without_a_fixed_instant_the_line_measures_from_the_injected_clock()
    {
        using var context = new BunitContext();
        var time = new FakeTimeProvider(new DateTimeOffset(2026, 9, 25, 9, 30, 0, TimeSpan.Zero));
        context.Services.AddSingleton<TimeProvider>(time);

        var line = context.Render<SyncStatusLine>(parameters => parameters
            .Add(p => p.Reading, SyncStatusReading.Synced(time.GetUtcNow().AddMinutes(-3))));

        Assert.Equal("Synced 3m ago", line.Find(".sync-status__text").TextContent);
    }

    /// <summary>A reading can move while the window closes, when the window's services can no longer
    /// be asked for anything. The line already on screen still says the new state.</summary>
    [Fact]
    public async Task The_line_still_says_a_new_reading_once_the_windows_services_are_gone()
    {
        using var context = new BunitContext();
        var time = new FakeTimeProvider(new DateTimeOffset(2026, 9, 25, 9, 30, 0, TimeSpan.Zero));
        context.Services.AddSingleton<TimeProvider>(time);

        var line = context.Render<SyncStatusLine>(parameters => parameters
            .Add(p => p.Reading, SyncStatusReading.Synced(time.GetUtcNow().AddMinutes(-3))));

        await context.Services.DisposeAsync();

        // Not line.Render or line.InvokeAsync: both ask the services this test closed.
        await context.Renderer.Dispatcher.InvokeAsync(() => line.Instance.SetParametersAsync(ParameterView.FromDictionary(
            new Dictionary<string, object?> { [nameof(SyncStatusLine.Reading)] = SyncStatusReading.Synced(time.GetUtcNow().AddMinutes(-5)) })));

        var failure = context.Renderer.UnhandledException;
        Assert.False(failure.IsCompleted, failure.IsCompleted ? $"The redraw failed: {await failure}" : null);
        Assert.Contains("Synced 5m ago", line.Markup, StringComparison.Ordinal);
    }
}
