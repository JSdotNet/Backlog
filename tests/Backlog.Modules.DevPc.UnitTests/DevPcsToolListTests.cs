using Backlog.Modules.DevPc.UI;
using Backlog.Modules.DevPc.UI.DevPcs;
using Backlog.Modules.DevPc.FileSystem;
using Backlog.Modules.DevPc.UnitTests.DevPcs;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using static Backlog.Modules.DevPc.UnitTests.ToolsPaneTests;

namespace Backlog.Modules.DevPc.UnitTests;

/// <summary>
/// Dev PCs' Tool list page, and the Overview that checks, updates and clears what the page lists
/// (.devbook/domain/dev-pc-management/features.md#tool-list-page).
/// </summary>
public sealed class DevPcsToolListTests
{
    [Fact]
    public void The_list_alone_offers_no_check_update_or_overview()
    {
        using var context = Context(FakeDevToolService.With(Behind("plugin:devbook")));
        var pane = context.Render<ToolsPane>();

        Assert.Empty(pane.FindAll("[data-testid='tools-header'] button"));
        Assert.Equal(
            ["Plugins", "Marketplaces", "MCP servers", "Applications", "PC settings", "Checklist", "Command lines"],
            pane.FindAll("[role='tab']").Select(tab => tab.TextContent.Trim()));
    }

    [Fact]
    public void A_row_on_the_list_alone_has_its_switch_and_remove()
    {
        using var context = Context(FakeDevToolService.With(Tool("plugin:devbook", "devbook")));
        var pane = context.Render<ToolsPane>();

        var row = pane.Find("[data-tool-key='plugin:devbook']");

        Assert.NotNull(row.QuerySelector("[data-testid='tools-row-enabled']"));
        Assert.NotNull(row.QuerySelector("[data-testid='tools-row-remove']"));
    }

    [Fact]
    public void A_row_on_the_list_alone_shows_no_version_or_action()
    {
        using var context = Context(FakeDevToolService.With(Behind("plugin:devbook")));
        var pane = context.Render<ToolsPane>();

        var row = pane.Find("[data-tool-key='plugin:devbook']");

        Assert.Equal(2, row.QuerySelectorAll("td").Length);
        Assert.Single(row.QuerySelectorAll("button"), button => button.GetAttribute("data-testid") == "tools-row-remove");
        Assert.DoesNotContain("Update", row.TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void The_list_alone_opens_on_the_first_kind_with_every_group_open_and_counts_the_list()
    {
        using var context = Context(FakeDevToolService.With(
            Behind("plugin:devbook"),
            Tool("plugin:delivery", "delivery"),
            Tool("plugin:qa", "qa") with { ConfiguredEnabled = false }));
        var pane = context.Render<ToolsPane>();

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

        var pane = context.Render<ToolsPane>();

        Assert.Equal("true", pane.Find("[data-testid='tools-tab-plugins']").GetAttribute("aria-selected"));
    }

    [Fact]
    public void Switching_a_row_off_on_the_list_alone_reaches_the_port()
    {
        var service = FakeDevToolService.With(Tool("plugin:devbook", "devbook"));
        using var context = Context(service);
        var pane = context.Render<ToolsPane>();

        pane.Find("[data-tool-key='plugin:devbook'] [role='switch']").Click();

        pane.WaitForAssertion(() => Assert.Equal(["plugin:devbook"], service.Disabled));
    }

    /// <summary>Escape pressed in the Add tool dialog closes the dialog and goes no further: what
    /// hosts the page never hears the key, so the page stays.</summary>
    /// <remarks>Requirement: .devbook/domain/dev-pc-management/requirements.md#requirement-escape-closes-a-dialog-before-the-pane</remarks>
    [Fact]
    public async Task Dialog_open()
    {
        using var context = Context(FakeDevToolService.With(Tool("plugin:devbook", "devbook")));
        var heardByTheHost = 0;
        var host = context.Render(builder =>
        {
            builder.OpenElement(0, "div");
            builder.AddAttribute(1, "onkeydown", EventCallback.Factory.Create<KeyboardEventArgs>(this, () => heardByTheHost++));
            builder.OpenComponent<ToolsPane>(2);
            builder.CloseComponent();
            builder.CloseElement();
        });
        host.FindAll("[data-testid='tools-add-open']")[0].Click();
        host.WaitForAssertion(() => Assert.NotEmpty(host.FindAll("[data-testid='tools-add-dialog']")));

        await host.Find("[data-testid='tools-add-dialog']").KeyDownAsync(new KeyboardEventArgs { Key = "Escape" });

        host.WaitForAssertion(() => Assert.Empty(host.FindAll("[data-testid='tools-add-dialog']")));
        Assert.Equal(0, heardByTheHost);
        Assert.NotEmpty(host.FindAll("[data-tool-key='plugin:devbook']"));
    }

    [Fact]
    public void The_list_alone_leaves_the_stale_cache_to_the_overview()
    {
        using var context = Context(FakeDevToolService.With(WithStaleCache("plugin:devbook")));
        var pane = context.Render<ToolsPane>();

        Assert.DoesNotContain("cache", pane.Find("[data-testid='tools-panel']").TextContent, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("plugins", true)]
    [InlineData("marketplaces", false)]
    [InlineData("mcp-servers", true)]
    [InlineData("applications", false)]
    [InlineData("pc-settings", false)]
    [InlineData("checklist", false)]
    [InlineData("cli-tools", false)]
    public void The_list_alone_offers_the_host_filter_only_where_entries_name_hosts(string tab, bool offered)
    {
        using var context = Context(FakeDevToolService.With(Tool("plugin:devbook", "devbook")));
        var pane = context.Render<ToolsPane>();

        pane.Find($"[data-testid='tools-tab-{tab}']").Click();

        Assert.Equal(offered ? 1 : 0, pane.FindAll("[data-testid='tools-host-filter']").Count);
    }

    [Fact]
    public void A_remembered_host_leaves_the_applications_on_the_list_alone()
    {
        using var context = Context(FakeDevToolService.With(Program("herdr")));
        var preferences = new ToolsViewPreferences(null);
        preferences.SetTab("applications");
        preferences.SetHostFilter("copilot");
        context.Services.AddSingleton<IToolsViewPreferences>(preferences);

        var pane = context.Render<ToolsPane>();

        Assert.Single(pane.FindAll("[data-testid='tools-applications'] [data-tool-key='app:herdr']"));
        Assert.Equal("One application in the list", pane.Find("#installed-tools-title").TextContent.Trim());
    }

    [Fact]
    public void A_row_that_sets_up_the_pc_is_a_pc_setting_and_not_an_application()
    {
        using var context = Context(FakeDevToolService.With(Program("herdr"), Program("dev-drive") with { IsSetting = true }));
        var pane = context.Render<ToolsPane>();

        Assert.Empty(pane.FindAll("[data-testid='tools-applications'] [data-tool-key='app:dev-drive']"));
        Assert.Single(pane.FindAll("[data-testid='tools-pc-settings'] [data-tool-key='app:dev-drive']"));
        Assert.Empty(pane.FindAll("[data-testid='tools-pc-settings'] [data-tool-key='app:herdr']"));
    }

    /// <remarks>Requirement: .devbook/domain/dev-pc-management/requirements.md#requirement-a-checkout-without-a-list-can-be-given-one</remarks>
    [Fact]
    public void A_checkout_without_a_list()
    {
        using var checkout = new CheckoutOnThisPc();
        checkout.Choose();
        checkout.InstallProjectPlugin();
        using var context = Context(checkout.Tools);
        var pane = context.Render<ToolsPane>();

        pane.WaitForElement("[data-testid='tools-create-catalog']").Click();

        pane.WaitForAssertion(() =>
        {
            Assert.NotEmpty(pane.FindAll("[data-testid='tools-add-open']"));
            Assert.Contains("1 Claude plugin installed only for a project", pane.Find(".tools-panel__message").TextContent, StringComparison.Ordinal);
        });
        Assert.True(File.Exists(checkout.ListPath));
    }

    [Fact]
    public void A_checkout_without_a_list_starts_with_tools_added_one_at_a_time()
    {
        using var checkout = new CheckoutOnThisPc();
        checkout.Choose();
        using var context = Context(checkout.Tools);
        var pane = context.Render<ToolsPane>();

        pane.WaitForElement("[data-testid='tools-start-one-at-a-time']").Click();

        pane.WaitForElement("[data-testid='tools-add-dialog']");
        Assert.True(checkout.Tools.Current is { Origin: ToolListOrigin.Checkout, CanEdit: true });
    }

    [Fact]
    public void A_checkout_without_a_list_takes_an_imported_one()
    {
        using var checkout = new CheckoutOnThisPc();
        checkout.Choose();
        using var context = Context(checkout.Tools);
        var pane = context.Render<ToolsPane>();

        pane.WaitForElement("[data-testid='tools-import-open']").Click();
        pane.WaitForElement("[data-testid='tools-import-json'] textarea").Input("""{ "format": 2, "plugins": [ { "name": "qa", "enabled": true } ] }""");
        pane.Find("[data-testid='tools-import-submit']").Click();

        pane.WaitForElement("[data-tool-key='plugin:qa'] [data-testid='tools-row-remove']");
    }

    [Fact]
    public void A_create_refused_for_a_list_that_appeared_shows_that_list()
    {
        using var checkout = new CheckoutOnThisPc();
        checkout.Choose();
        using var context = Context(checkout.Tools);
        var pane = context.Render<ToolsPane>();
        pane.WaitForElement("[data-testid='tools-create-catalog']");
        checkout.WriteList("""{ "format": 2, "plugins": [ { "name": "qa", "enabled": true } ] }""");

        pane.Find("[data-testid='tools-create-catalog']").Click();

        pane.WaitForElement("[data-tool-key='plugin:qa']");
        Assert.Empty(pane.FindAll("[data-testid='tools-create-catalog']"));
        Assert.Contains("already exists", pane.Find(".tools-panel__message").TextContent, StringComparison.Ordinal);
    }

    /// <summary>The dialog covers the pane's message, and its button would replace the list the second time.</summary>
    [Fact]
    public void An_import_refused_for_a_list_that_appeared_says_so_in_the_dialog()
    {
        const string appeared = """{ "format": 2, "plugins": [ { "name": "qa", "enabled": true } ] }""";
        using var checkout = new CheckoutOnThisPc();
        checkout.Choose();
        using var context = Context(checkout.Tools);
        var pane = context.Render<ToolsPane>();
        pane.WaitForElement("[data-testid='tools-import-open']").Click();
        checkout.WriteList(appeared);

        pane.WaitForElement("[data-testid='tools-import-json'] textarea").Input("""{ "format": 2, "plugins": [] }""");
        pane.Find("[data-testid='tools-import-submit']").Click();

        pane.WaitForElement("[data-tool-key='plugin:qa']");
        Assert.Contains("changed since it was loaded", pane.Find("[data-testid='tools-import-dialog']").TextContent, StringComparison.Ordinal);
        Assert.Equal(appeared, File.ReadAllText(checkout.ListPath));
    }

    [Fact]
    public void A_checkout_folder_that_does_not_exist()
    {
        using var checkout = new CheckoutOnThisPc();
        checkout.Choose();
        Directory.Delete(checkout.Folder);
        using var context = Context(checkout.Tools);

        var pane = context.Render<ToolsPane>();

        pane.WaitForElement("[data-testid='tools-start-read-only']");
        Assert.Empty(pane.FindAll("[data-testid='tools-create-catalog']"));
    }

    [Fact]
    public void Settings_opens_the_tool_list_on_a_page_of_its_own()
    {
        using var context = OverviewContext(FakeDevToolService.With(Tool("plugin:devbook", "devbook")));

        var settings = context.Render<DevPcsSettingsScreen>(parameters => parameters.Add(p => p.Page, DevPcsSettingsPage.ToolList));

        Assert.Equal("page", settings.Find("[data-testid='devpcs-settings-page-toollist']").GetAttribute("aria-current"));
        Assert.Single(settings.FindAll("[data-tool-key='plugin:devbook']"));
        Assert.Empty(settings.FindAll("[data-testid='devpcs-source']"));
    }

    [Fact]
    public void The_overview_counts_a_pc_setting_apart_from_the_programs()
    {
        using var context = OverviewContext(FakeDevToolService.With(Program("herdr"), Program("dev-drive") with { IsSetting = true }));

        var overview = context.Render<DevPcsOverviewScreen>();

        Assert.Equal("1", CountOf(overview, "applications"));
        Assert.Equal("1", CountOf(overview, "pc-settings"));
    }

    [Fact]
    public void The_overviews_link_opens_the_tool_list_in_settings()
    {
        using var context = OverviewContext(FakeDevToolService.With(Tool("plugin:devbook", "devbook")));
        context.Services.AddSingleton<IDevPcsSettingsStore>(new NoSettings(new DevPcsSettings { FirstStartDone = true }));
        context.Services.AddSingleton<ISetupRun>(new NoSetupRun());
        var app = context.Render<DevPcsApp>();

        app.Find("[data-testid='devpcs-kind-plugins']").Click();

        app.WaitForAssertion(() => Assert.Single(app.FindAll("[data-tool-key='plugin:devbook']")));
        Assert.Equal("page", app.Find("[data-testid='devpcs-nav-settings']").GetAttribute("aria-current"));
        Assert.Equal("page", app.Find("[data-testid='devpcs-settings-page-toollist']").GetAttribute("aria-current"));
    }

    [Fact]
    public void The_overviews_count_of_vs_code_extensions_opens_the_applications_tab()
    {
        using var context = OverviewContext(FakeDevToolService.With(Program("ms-dotnettools.csharp") with { Source = "vscode-extension" }));
        context.Services.AddSingleton<IDevPcsSettingsStore>(new NoSettings(new DevPcsSettings { FirstStartDone = true }));
        context.Services.AddSingleton<ISetupRun>(new NoSetupRun());
        context.Services.AddSingleton<IToolsViewPreferences>(new ToolsViewPreferences(null));
        var app = context.Render<DevPcsApp>();

        app.Find("[data-testid='devpcs-kind-extensions']").Click();

        app.WaitForAssertion(() => Assert.Equal("true", app.Find("[data-testid='tools-tab-applications']").GetAttribute("aria-selected")));
    }

    [Fact]
    public void A_refused_switch_says_why()
    {
        using var context = Context(FakeDevToolService.With(Tool("plugin:devbook", "devbook")) with { Succeeds = false });
        var pane = context.Render<ToolsPane>();

        pane.Find("[data-tool-key='plugin:devbook'] [role='switch']").Click();

        pane.WaitForAssertion(() => Assert.Contains(
            FakeDevToolService.RefusalMessage,
            pane.Find(".tools-panel__message").TextContent,
            StringComparison.Ordinal));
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

    private static string? CountOf(IRenderedComponent<DevPcsOverviewScreen> overview, string kind) =>
        overview.Find($"[data-testid='devpcs-kind-{kind}']").Closest("tr")?.QuerySelector("td")?.TextContent.Trim();

    private static DevToolInfo Program(string id) =>
        Tool($"app:{id}", id) with { Kind = DevToolKind.Application, Hosts = DevToolHosts.None };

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

    internal static BunitContext OverviewContext(IDevToolService service)
    {
        var context = Context(service);
        context.Services.AddSingleton<IDiskSpace>(new NoDisk());
        context.Services.AddSingleton<IDevPcsToolList>(new NoToolList());
        context.Services.AddSingleton<IDevPcsSettingsStore>(new NoSettings());
        context.Services.AddSingleton(new DevPcsFolders(Path.Combine(Path.GetTempPath(), "devpcs-tool-list-tests")));
        return context;
    }

    /// <summary>The settings given, or the defaults; never written.</summary>
    private sealed class NoSettings(DevPcsSettings? settings = null) : IDevPcsSettingsStore
    {
        public DevPcsSettings Load() => settings ?? new();

        public bool Save(DevPcsSettings settings) => false;
    }

    /// <summary>No setup run saved, and none may start.</summary>
    private sealed class NoSetupRun : ISetupRun
    {
        public SetupRunState? Current => null;

        public bool IsRunning => false;

        public event Action? Changed
        {
            add { }
            remove { }
        }

        public Task<bool> ResumeAsync(CancellationToken ct = default) => Task.FromResult(false);

        public Task<SetupReview> ReviewAsync(CancellationToken ct = default) => throw new NotSupportedException();

        public Task StartAsync(SetupReview review, IReadOnlyCollection<string> leftOut, CancellationToken ct = default) => throw new NotSupportedException();

        public Task RetryAsync(string key, CancellationToken ct = default) => throw new NotSupportedException();

        public void RequestStop() => throw new NotSupportedException();

        public Task<(bool Restarting, string Message)> RestartNowAsync(CancellationToken ct = default) => throw new NotSupportedException();

        public Task RestartLaterAsync(CancellationToken ct = default) => throw new NotSupportedException();

        public Task SetHandDoneAsync(string key, bool done, CancellationToken ct = default) => throw new NotSupportedException();

        public Task DiscardAsync(CancellationToken ct = default) => throw new NotSupportedException();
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
