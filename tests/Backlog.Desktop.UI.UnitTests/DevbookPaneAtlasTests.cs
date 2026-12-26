using Bunit;

using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>The Atlas button of the Devbook pane: the Brain's alone
/// (<c>.devbook/domain/brain/features.md#atlas-edges</c>). It opens the Lobes atlas where the
/// host offers it (<c>.devbook/domain/brain/context.md#lobes-atlas</c>), else the pane's own
/// map.</summary>
public sealed class DevbookPaneAtlasTests
{
    private const string Toggle = "[data-testid='devbook-atlas-toggle']";

    /// <summary>With the Lobes flag on or off: the way to the atlas from a repository is the
    /// main window's header.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_repository_offers_no_atlas(bool lobesAtlas)
    {
        await using var harness = CreateHarness(lobesAtlas);

        var component = Render(harness, harness.RepositoryAlias, () => { });
        component.WaitForAssertion(() => Assert.NotEmpty(component.FindAll(".devbook-menu__item")));

        Assert.NotEmpty(component.FindAll("[data-testid='devbook-search-toggle']"));
        Assert.Empty(component.FindAll(Toggle));
    }

    /// <summary>No ✕ after the Atlas button: no surface draws a close of its own
    /// (interaction-guidelines.md#shell-header, "A surface draws no close of its own").
    /// The way out is the close of its own window.</summary>
    [Fact]
    public async Task The_pane_draws_no_close_of_its_own_after_the_atlas_button()
    {
        await using var harness = CreateHarness();

        var component = RenderBrain(harness);

        Assert.Empty(component.FindAll("[data-testid='devbook-close']"));
        Assert.Empty(component.FindAll("[aria-label='Close the Devbook']"));
        Assert.Empty(component.FindAll("[aria-label='Close the Brain']"));
    }

    [Fact]
    public async Task On_the_brain_the_atlas_button_opens_the_lobes_atlas()
    {
        await using var harness = CreateHarness(lobesAtlas: true);
        var asked = 0;

        var component = RenderBrain(harness, () => asked++);
        Assert.Equal("Open the Brain in the atlas, beside every devbook", component.Find(Toggle).GetAttribute("title"));

        component.Find(Toggle).Click();

        component.WaitForAssertion(() => Assert.Equal(1, asked));
        Assert.Empty(component.FindAll("[data-testid='devbook-atlas']"));
        Assert.Equal("Atlas", component.Find(Toggle).TextContent.Trim());
    }

    /// <summary>With the flag off, the same button opens the Brain's own map in the pane and
    /// asks the host for nothing, even when the host would answer; pressed again, it closes
    /// it.</summary>
    [Fact]
    public async Task With_the_lobes_flag_off_the_atlas_button_opens_the_map_in_the_pane()
    {
        await using var harness = CreateHarness();
        var asked = 0;

        var component = RenderBrain(harness, () => asked++);
        component.Find(Toggle).Click();

        component.WaitForAssertion(() => Assert.NotNull(component.Find("[data-testid='devbook-atlas']")));
        Assert.Equal("Hide atlas", component.Find(Toggle).TextContent.Trim());
        Assert.Equal(0, asked);

        component.Find(Toggle).Click();

        component.WaitForAssertion(() => Assert.Empty(component.FindAll("[data-testid='devbook-atlas']")));
    }

    /// <summary>A host that answers nothing keeps the pane's own atlas, flag or not: there is
    /// nowhere else for the button to go.</summary>
    [Fact]
    public async Task A_host_without_the_lobes_atlas_keeps_the_panes_own_atlas()
    {
        await using var harness = CreateHarness(lobesAtlas: true);

        var component = RenderBrain(harness);
        component.Find(Toggle).Click();

        component.WaitForAssertion(() => Assert.NotNull(component.Find("[data-testid='devbook-atlas']")));
    }

    /// <summary>The two readings of the same panel body are mutually exclusive: opening one
    /// puts the other away rather than stacking over it.</summary>
    [Fact]
    public async Task Opening_search_closes_the_atlas()
    {
        await using var harness = CreateHarness();

        var component = RenderBrain(harness);
        component.Find(Toggle).Click();
        component.WaitForAssertion(() => Assert.NotNull(component.Find("[data-testid='devbook-atlas']")));

        component.Find("[data-testid='devbook-search-toggle']").Click();

        component.WaitForAssertion(() => Assert.NotNull(component.Find("[data-testid='devbook-search']")));
        Assert.Empty(component.FindAll("[data-testid='devbook-atlas']"));
    }

    private static DevbookPaneBrainHarness CreateHarness(bool lobesAtlas = false)
    {
        var harness = DevbookPaneBrainHarness.Create();
        harness.WriteNote(BrainConventions.FileName, "# Conventions\n\n## Areas\n\n| Area | Folder |\n|---|---|\n| Projects | projects |\n");
        harness.WriteNote("projects/plan.md", "# Plan\n\nThe plan.\n");
        _ = ((AppFeatureSettingsStore)harness.Context.Services.GetRequiredService<IAppFeatureSettings>()).SetEnabled(DevbookFeatures.LobesAtlas, lobesAtlas);
        return harness;
    }

    private static IRenderedComponent<DevbookPane> RenderBrain(DevbookPaneBrainHarness harness, Action? onOpenLobesAtlas = null)
    {
        var component = Render(harness, string.Empty, onOpenLobesAtlas);
        component.WaitForAssertion(() => Assert.Contains("Projects", DevbookPaneBrainHarness.Tabs(component)));
        return component;
    }

    private static IRenderedComponent<DevbookPane> Render(DevbookPaneBrainHarness harness, string alias, Action? onOpenLobesAtlas) =>
        harness.Context.Render<DevbookPane>(parameters =>
        {
            parameters.Add(pane => pane.RepositoryAlias, alias);
            if (onOpenLobesAtlas is not null) parameters.Add(pane => pane.OnOpenLobesAtlas, onOpenLobesAtlas);
        });
}
