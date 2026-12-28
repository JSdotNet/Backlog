using Backlog.Modules.DevPc.UI;
using Bunit;
using static Backlog.Modules.DevPc.UnitTests.ToolsPaneTests;

namespace Backlog.Modules.DevPc.UnitTests;

/// <summary>
/// The pane before it has rows to draw: the two empty states with and without the right
/// to edit the catalog, and the loading placeholder in the tab layout.
/// </summary>
public sealed class ToolsPaneRunStatesTests
{
    [Fact]
    public void No_catalog_offers_two_option_cards_and_one_at_a_time()
    {
        using var context = Context(FakeDevToolService.WithoutCatalog());
        var pane = context.Render<ToolsPane>();

        Assert.Equal("No tool catalog on this machine yet", pane.Find("#installed-tools-title").TextContent.Trim());

        var create = pane.Find("[data-testid='tools-start-create']");
        Assert.Contains("Create from this machine", create.TextContent, StringComparison.Ordinal);
        Assert.Contains("Recommended", create.TextContent, StringComparison.Ordinal);
        Assert.Contains("btn--primary", create.QuerySelector("[data-testid='tools-create-catalog']")!.ClassName, StringComparison.Ordinal);

        // The card promises a catalog built from what is here, and says what that is.
        Assert.Contains(
            "starting from the plugins, marketplaces and MCP servers Claude and Copilot already have here",
            create.QuerySelector(".tools-start__option-body")!.TextContent,
            StringComparison.Ordinal);

        var import = pane.Find("[data-testid='tools-start-import']");
        Assert.Contains("Import a team catalog", import.TextContent, StringComparison.Ordinal);
        Assert.NotNull(import.QuerySelector("[data-testid='tools-import-open']"));

        Assert.Contains("add tools one at a time", pane.Find("[data-testid='tools-start-one-at-a-time']").TextContent, StringComparison.Ordinal);
    }

    /// <summary>The add form writes into a catalog, so one at a time creates the
    /// catalog first and then opens the form.</summary>
    [Fact]
    public void One_at_a_time_creates_the_catalog_then_opens_the_add_form()
    {
        var service = FakeDevToolService.WithoutCatalog();
        using var context = Context(service);
        var pane = context.Render<ToolsPane>();

        pane.Find("[data-testid='tools-start-one-at-a-time']").Click();

        Assert.Equal(1, service.Creates);
        pane.WaitForAssertion(() => Assert.NotNull(pane.Find("[data-testid='tools-add-kind']")));
    }

    [Fact]
    public void No_catalog_on_a_read_only_host_offers_no_cards()
    {
        using var context = Context(FakeDevToolService.WithoutCatalog() with { CanEdit = false });
        var pane = context.Render<ToolsPane>();

        Assert.Equal("No tool catalog on this machine yet", pane.Find("#installed-tools-title").TextContent.Trim());
        Assert.NotNull(pane.Find("[data-testid='tools-start-read-only']"));
        Assert.Empty(pane.FindAll("[data-testid='tools-start-create']"));
        Assert.Empty(pane.FindAll("[data-testid='tools-start-import']"));
        Assert.Empty(pane.FindAll("[data-testid='tools-start-one-at-a-time']"));
        Assert.Empty(pane.FindAll("[data-testid='tools-create-catalog']"));
    }

    [Fact]
    public void An_empty_catalog_offers_adding_or_importing_as_cards()
    {
        using var context = Context(FakeDevToolService.With());
        var pane = context.Render<ToolsPane>();

        Assert.Equal("The catalog is empty", pane.Find("#installed-tools-title").TextContent.Trim());
        var empty = pane.Find("[data-testid='tools-empty-no-entries']");
        Assert.NotNull(empty.QuerySelector("[data-testid='tools-start-add'] [data-testid='tools-add-open']"));
        Assert.NotNull(empty.QuerySelector("[data-testid='tools-start-import'] [data-testid='tools-import-open']"));
        Assert.Null(empty.QuerySelector("[data-testid='tools-start-read-only']"));
    }

    [Fact]
    public void An_empty_catalog_on_a_read_only_host_offers_no_cards()
    {
        using var context = Context(FakeDevToolService.With() with { CanEdit = false });
        var pane = context.Render<ToolsPane>();

        var empty = pane.Find("[data-testid='tools-empty-no-entries']");
        Assert.NotNull(empty.QuerySelector("[data-testid='tools-start-read-only']"));
        Assert.Empty(pane.FindAll("[data-testid='tools-start-add']"));
        Assert.Empty(pane.FindAll("[data-testid='tools-add-open']"));
        Assert.Empty(pane.FindAll("[data-testid='tools-import-open']"));
    }

    /// <summary>The placeholder is in the tab layout's shape: a strip of tab-wide
    /// bars over group cards.</summary>
    [Fact]
    public void The_loading_placeholder_has_the_tab_strip_and_group_cards()
    {
        var reading = new TaskCompletionSource();
        using var context = Context(FakeDevToolService.With() with { Reading = reading });
        var pane = context.Render<ToolsPane>();

        var loading = pane.Find("[data-testid='tools-loading']");
        Assert.Equal(7, loading.QuerySelectorAll("[data-testid='tools-loading-tabs'] .skeleton").Length);
        Assert.NotEmpty(loading.QuerySelectorAll(".tools-group .data-table__row"));

        reading.SetResult();
    }
}
