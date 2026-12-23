using Backlog.Modules.DevPc.UI.DevPcs;
using Bunit;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.DevPc.UnitTests;

/// <summary>
/// The Guide page (.devbook/domain/dev-pc-management/features.md#setup-guide-in-the-app): the whole guide, its
/// parts split into what the person does and what the app does, opened at a heading or, when that heading is gone,
/// at the whole guide with a word saying so.
/// </summary>
public sealed class DevPcsGuideScreenTests
{
    private const string Guide = """
        # Setup

        Before anything else.

        ### Create a Dev Drive

        Open Disks & volumes.

        ### Install Git

        Install Git with winget.

        When it fails, see [Git cannot authenticate](#git-cannot-authenticate).

        ## Problems

        ### Git cannot authenticate

        Reset the credentials.
        """;

    [Fact]
    public void The_guide_page_splits_the_guide_into_what_you_do_and_what_the_app_does()
    {
        using var context = Context();
        var page = context.Render<DevPcsGuideScreen>();

        page.WaitForElement("[data-testid=devpcs-guide-contents]");

        Assert.Equal(["Create a Dev Drive"], Entries(page, "person"));
        Assert.Equal(["Install Git"], Entries(page, "app"));
        Assert.Equal(["Git cannot authenticate"], Entries(page, "problems"));
        Assert.Equal(["Setup"], Entries(page, "other"));
        Assert.Equal("Create a Dev Drive", page.Find("[data-testid=devpcs-guide-heading]").TextContent.Trim());
    }

    [Fact]
    public void The_guide_page_opens_at_the_heading_it_is_given()
    {
        using var context = Context();
        var page = context.Render<DevPcsGuideScreen>(parameters => parameters.Add(p => p.Heading, "Install Git"));

        page.WaitForElement("[data-testid=devpcs-guide-heading]");

        Assert.Equal("Install Git", page.Find("[data-testid=devpcs-guide-heading]").TextContent.Trim());
        Assert.Contains("Install Git with winget.", page.Find("[data-testid=devpcs-guide-text]").TextContent, StringComparison.Ordinal);
        Assert.NotNull(page.Find("[data-testid=devpcs-guide-fail-git-cannot-authenticate]"));
        Assert.Empty(page.FindAll("[data-testid=devpcs-guide-missing]"));
    }

    [Fact]
    public void A_heading_that_is_gone_opens_the_whole_guide_and_says_so()
    {
        using var context = Context();
        var page = context.Render<DevPcsGuideScreen>(parameters => parameters.Add(p => p.Heading, "Install Docker Compose"));

        var missing = page.WaitForElement("[data-testid=devpcs-guide-missing]");

        Assert.Contains("Install Docker Compose", missing.TextContent, StringComparison.Ordinal);
        Assert.NotEmpty(page.FindAll("[data-testid^=devpcs-guide-entry-]"));
    }

    private static BunitContext Context()
    {
        var tools = ToolsPaneTests.FakeDevToolService.With(
            Row("dev-drive", "Create a Dev Drive", byHand: true),
            Row("Git.Git", "Install Git", byHand: false));

        var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        context.Services.AddSingleton<IDevToolService>(tools);
        context.Services.AddDevPcUseCases();
        context.Services.AddSingleton<IDevPcsToolList>(new NoList());
        context.Services.AddSingleton<ISetupGuideSource>(new FixedGuide(SetupGuide.Parse(Guide)));
        return context;
    }

    private static IReadOnlyList<string> Entries(IRenderedComponent<DevPcsGuideScreen> page, string group) =>
        [.. page.FindAll($"[data-testid=devpcs-guide-group-{group}] li").Select(item => item.TextContent.Trim())];

    private static DevToolInfo Row(string id, string heading, bool byHand) =>
        new($"app:{id}", DevToolKind.Application, id, byHand ? "manual" : "winget", ConfiguredEnabled: true, Installed: false, "not installed", "1.0", "Not installed")
        {
            Hosts = DevToolHosts.None,
            Installable = !byHand,
            Setup = new DevToolSetupStep([], NeedsAdmin: false, NeedsRestart: false, null, null, heading)
        };

    /// <summary>No list read yet: the page names no source.</summary>
    private sealed class NoList : IDevPcsToolList
    {
        public ToolListReading? Current => null;

        public event Action? Reloaded
        {
            add { }
            remove { }
        }

        public Task<ToolListReading> ReloadAsync(CancellationToken ct = default) =>
            Task.FromResult(new ToolListReading(null, ToolListOrigin.None, CanEdit: false, null, 0, "No list."));

        public Task<DevToolCatalog> PeekAsync(CancellationToken ct = default) =>
            Task.FromResult(new DevToolCatalog([], "No list.", CatalogExists: false));
    }
}
