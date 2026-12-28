using Bunit;

using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>The Atlas button of the Devbook pane: the Brain's alone
/// (<c>.devbook/domain/brain/features.md#atlas-edges</c>). It asks the shell for the
/// atlas, whichever the flag picks (<c>.devbook/domain/brain/context.md#lobes-atlas</c>).</summary>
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

    /// <summary>Whichever atlas the flag picks, the shell opens it: the pane asks and draws
    /// none itself.</summary>
    [Theory]
    [InlineData(true, "Open the Brain in the atlas, beside every devbook")]
    [InlineData(false, "See how the Brain links together, and into your repositories")]
    public async Task On_the_brain_the_atlas_button_asks_the_shell_for_the_atlas(bool lobesAtlas, string title)
    {
        await using var harness = CreateHarness(lobesAtlas);
        var asked = 0;

        var component = RenderBrain(harness, () => asked++);
        Assert.Equal(title, component.Find(Toggle).GetAttribute("title"));

        await component.ClickAsync(Toggle);

        component.WaitForAssertion(() => Assert.Equal(1, asked));
        Assert.Equal("Atlas", component.Find(Toggle).TextContent.Trim());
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

    private static IRenderedComponent<DevbookPane> RenderBrain(DevbookPaneBrainHarness harness, Action? onOpenAtlas = null)
    {
        var component = Render(harness, string.Empty, onOpenAtlas);
        component.WaitForAssertion(() => Assert.Contains("Projects", DevbookPaneBrainHarness.Tabs(component)));
        return component;
    }

    private static IRenderedComponent<DevbookPane> Render(DevbookPaneBrainHarness harness, string alias, Action? onOpenAtlas) =>
        harness.Context.Render<DevbookPane>(parameters =>
        {
            parameters.Add(pane => pane.RepositoryAlias, alias);
            if (onOpenAtlas is not null) parameters.Add(pane => pane.OnOpenAtlas, onOpenAtlas);
        });
}
