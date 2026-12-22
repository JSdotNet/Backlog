using Backlog.Modules.DevPc.UI;
using Backlog.Modules.DevPc.UI.DevPcs;
using Backlog.Modules.DevPc.Adapters.FileSystem;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using static Backlog.Modules.DevPc.UnitTests.ToolsPaneTests;

namespace Backlog.Modules.DevPc.UnitTests;

/// <summary>
/// Dev PCs' Tool list page, the list alone, and the Overview that took over what the page no
/// longer checks or clears (.devbook/domain/dev-pc-management/features.md#tool-list-page).
/// </summary>
public sealed class DevPcsToolListTests
{
    [Fact]
    public void The_list_alone_offers_no_check_update_or_overview()
    {
        using var context = Context(FakeDevToolService.With(Behind("plugin:devbook")));
        var pane = context.Render<ToolsPane>(parameters => parameters.Add(p => p.ListOnly, true));

        Assert.Empty(pane.FindAll("[data-testid='tools-refresh']"));
        Assert.Empty(pane.FindAll("[data-testid='tools-update-all']"));
        Assert.Empty(pane.FindAll("[data-testid='tools-tab-overview']"));
        Assert.Empty(pane.FindAll("[data-testid='tools-transcript-link']"));
        Assert.Empty(pane.FindAll("[data-testid='tools-needs-filter']"));
        Assert.Empty(pane.FindAll("[data-testid='tools-tab-plugins-count']"));
    }

    [Fact]
    public void A_row_on_the_list_alone_has_its_switch_and_remove()
    {
        using var context = Context(FakeDevToolService.With(Tool("plugin:devbook", "devbook")));
        var pane = context.Render<ToolsPane>(parameters => parameters.Add(p => p.ListOnly, true));

        var row = pane.Find("[data-tool-key='plugin:devbook']");

        Assert.NotNull(row.QuerySelector("[data-testid='tools-row-enabled']"));
        Assert.NotNull(row.QuerySelector("[data-testid='tools-row-remove']"));
    }

    [Fact]
    public void A_row_on_the_list_alone_shows_no_version_or_action()
    {
        using var context = Context(FakeDevToolService.With(Behind("plugin:devbook")));
        var pane = context.Render<ToolsPane>(parameters => parameters.Add(p => p.ListOnly, true));

        var row = pane.Find("[data-tool-key='plugin:devbook']");

        Assert.Null(row.QuerySelector("[data-testid='tools-row-installed']"));
        Assert.Null(row.QuerySelector("[data-testid='tools-row-status']"));
        Assert.Null(row.QuerySelector(".tools-inventory__action"));
        Assert.DoesNotContain("Update", row.TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void The_list_alone_opens_on_the_first_kind_with_every_group_open_and_counts_the_list()
    {
        using var context = Context(FakeDevToolService.With(
            Behind("plugin:devbook"),
            Tool("plugin:delivery", "delivery"),
            Tool("plugin:qa", "qa") with { ConfiguredEnabled = false }));
        var pane = context.Render<ToolsPane>(parameters => parameters.Add(p => p.ListOnly, true));

        Assert.Equal("true", pane.Find("[data-testid='tools-tab-plugins']").GetAttribute("aria-selected"));
        Assert.Equal("Three plugins in the list", pane.Find("#installed-tools-title").TextContent.Trim());
        Assert.Equal("2 on for this PC · 1 switched off here", pane.Find("[data-testid='tools-checked']").TextContent.Trim());
        Assert.Equal(3, pane.FindAll("[data-tool-key]").Count(row => row.Closest("[hidden]") is null));
    }

    [Fact]
    public void A_remembered_overview_opens_the_list_alone_on_the_first_kind()
    {
        using var context = Context(FakeDevToolService.With(Tool("plugin:devbook", "devbook")));
        var preferences = new ToolsViewPreferences(null);
        preferences.SetTab("overview");
        context.Services.AddSingleton<IToolsViewPreferences>(preferences);

        var pane = context.Render<ToolsPane>(parameters => parameters.Add(p => p.ListOnly, true));

        Assert.Equal("true", pane.Find("[data-testid='tools-tab-plugins']").GetAttribute("aria-selected"));
    }

    [Fact]
    public void Switching_a_row_off_on_the_list_alone_reaches_the_port()
    {
        var service = FakeDevToolService.With(Tool("plugin:devbook", "devbook"));
        using var context = Context(service);
        var pane = context.Render<ToolsPane>(parameters => parameters.Add(p => p.ListOnly, true));

        pane.Find("[data-tool-key='plugin:devbook'] [role='switch']").Click();

        pane.WaitForAssertion(() => Assert.Equal(["plugin:devbook"], service.Disabled));
    }

    [Fact]
    public void The_list_alone_leaves_the_stale_cache_to_the_overview()
    {
        using var context = Context(FakeDevToolService.With(WithStaleCache("plugin:devbook")));
        var pane = context.Render<ToolsPane>(parameters => parameters.Add(p => p.ListOnly, true));

        Assert.Empty(pane.FindAll("[data-testid='tools-cache-clear']"));
        Assert.Empty(pane.FindAll("[data-testid='tools-row-cache']"));
    }

    [Fact]
    public void Clear_asks_first()
    {
        var service = FakeDevToolService.With(WithStaleCache("plugin:devbook"));
        using var context = OverviewContext(service);
        var overview = context.Render<DevPcsOverviewScreen>();

        Assert.Contains("1 cached version nothing loads.", overview.Find("[data-testid='devpcs-need-stale-cache']").TextContent, StringComparison.Ordinal);

        overview.Find("[data-testid='devpcs-need-stale-cache-act']").Click();

        Assert.NotNull(overview.Find("[data-testid='devpcs-overview-cache-confirm']"));
        Assert.Equal(0, service.StaleCacheClears);
    }

    [Fact]
    public void Confirming_clears_the_stale_cache_as_the_last_run()
    {
        var service = FakeDevToolService.With(WithStaleCache("plugin:devbook"));
        using var context = OverviewContext(service);
        var overview = context.Render<DevPcsOverviewScreen>();
        overview.Find("[data-testid='devpcs-need-stale-cache-act']").Click();

        overview.Find("[data-testid='devpcs-overview-cache-confirm']").Click();

        overview.WaitForAssertion(() => Assert.Equal(1, service.StaleCacheClears));
        Assert.Equal(DevToolRunKind.ClearStaleCache, Assert.Single(service.SavedRuns).Kind);
    }

    [Fact]
    public void Undo_takes_back_a_done_here()
    {
        var service = FakeDevToolService.With(ManualApplication(acknowledged: false));
        using var context = OverviewContext(service);
        var overview = context.Render<DevPcsOverviewScreen>();

        overview.Find("[data-testid='devpcs-need-app:office-signed-in-act']").Click();
        overview.WaitForElement("[data-testid='devpcs-overview-undo']").Click();

        overview.WaitForAssertion(() => Assert.Equal(
            [("app:office-signed-in", true), ("app:office-signed-in", false)],
            service.Acknowledgements));
        Assert.Empty(overview.FindAll("[data-testid='devpcs-overview-undo']"));
    }

    [Fact]
    public void Show_output_opens_the_last_run_on_the_overview()
    {
        var service = FakeDevToolService.With(Tool("plugin:devbook", "devbook"));
        var at = new DateTimeOffset(2026, 12, 21, 12, 0, 0, TimeSpan.Zero);
        service.SavedRuns.Add(new DevToolLastRun(DevToolRunKind.UpdateAll, at, at.AddSeconds(5), DevToolRunOutcome.Succeeded, [], "> claude plugin update devbook"));
        var opened = 0;
        using var context = OverviewContext(service);
        var overview = context.Render<DevPcsOverviewScreen>(parameters => parameters.Add(p => p.OpenTools, _ => opened++));

        overview.Find("[data-testid='devpcs-overview-last-run-output']").Click();

        Assert.Contains("claude plugin update devbook", overview.Find("[data-testid='devpcs-overview-output-dialog']").TextContent, StringComparison.Ordinal);
        Assert.Equal(0, opened);
    }

    private static DevToolInfo Behind(string key) =>
        Tool(key, key["plugin:".Length..]) with { AvailableVersion = "1.1.0" };

    private static DevToolInfo WithStaleCache(string key) =>
        Tool(key, key["plugin:".Length..]) with
        {
            CachedVersions =
            [
                new DevToolCachedVersion("1.0.0", @"C:\cache\1.0.0", Installs: 1),
                new DevToolCachedVersion("0.9.0", @"C:\cache\0.9.0", Installs: 0)
            ]
        };

    private static BunitContext OverviewContext(FakeDevToolService service)
    {
        var context = Context(service);
        context.Services.AddSingleton<IDiskSpace>(new NoDisk());
        context.Services.AddSingleton<IDevPcsToolList>(new NoToolList());
        return context;
    }

    /// <summary>No drive watched, so Needs you holds the tools alone.</summary>
    private sealed class NoDisk : IDiskSpace
    {
        public DiskSpaceReading Current => DiskSpaceReading.None;

        public event Action? Changed
        {
            add { }
            remove { }
        }

        public void Start()
        {
        }

        public Task<DiskSpaceReading> CheckAsync(CancellationToken ct = default) => Task.FromResult(DiskSpaceReading.None);

        public Task<DiskSpaceReading> ListAsync(CancellationToken ct = default) => Task.FromResult(DiskSpaceReading.None);

        public Task<DiskCleanup> RemoveAsync(IReadOnlyCollection<string> worktrees, CancellationToken ct = default) =>
            throw new NotSupportedException();
    }

    /// <summary>A tool list never read; the overview asks it only for a line before the first listing.</summary>
    private sealed class NoToolList : IDevPcsToolList
    {
        public ToolListReading? Current => null;

        public event Action? Reloaded
        {
            add { }
            remove { }
        }

        public Task<ToolListReading> ReloadAsync(CancellationToken ct = default) => throw new NotSupportedException();

        public Task<DevToolCatalog> PeekAsync(CancellationToken ct = default) => throw new NotSupportedException();
    }
}
