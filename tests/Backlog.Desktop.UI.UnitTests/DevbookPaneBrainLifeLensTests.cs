using Bunit;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// The life lens on the Brain mode of the Devbook pane (local ADR 0076 §1,
/// <c>.devbook/domain/brain/features.md#life-lens</c>): All / Work / Personal at the
/// right of the tab strip, in words, one choice; Work and Personal list only the
/// notes of that life in every tab, a note with no life only under All, and the
/// choice is kept through the device's port rather than in the Brain folder.
/// </summary>
public sealed class DevbookPaneBrainLifeLensTests
{
    private const string Areas = "## Areas\n\n- Projects — `projects`\n- Areas — `areas`\n";

    [Fact]
    public async Task The_lens_is_three_worded_radios_and_all_is_chosen_by_default()
    {
        await using var harness = Create();

        var component = harness.RenderBrain();

        component.WaitForAssertion(() => Assert.Equal(3, Files(component).Count));
        var lens = component.Find("[data-testid='brain-life-lens']");
        Assert.Equal("radiogroup", lens.GetAttribute("role"));
        Assert.Equal(
            ["All", "Work", "Personal"],
            lens.QuerySelectorAll("[role='radio']").Select(radio => radio.TextContent.Trim()));
        Assert.Equal("true", component.Find("[data-testid='brain-life-lens-all']").GetAttribute("aria-checked"));
    }

    [Fact]
    public async Task Work_lists_only_the_work_notes_in_every_tab_and_all_brings_the_rest_back()
    {
        await using var harness = Create();
        var component = harness.RenderBrain();
        component.WaitForAssertion(() => Assert.Equal(3, Files(component).Count));

        component.Find("[data-testid='brain-life-lens-work']").Click();

        component.WaitForAssertion(() =>
        {
            Assert.Equal(BrainLifeLens.Work, harness.LifeLens.Lens);
            Assert.Equal(["Launch"], Files(component));
            Assert.Equal("true", component.Find("[data-testid='brain-life-lens-work']").GetAttribute("aria-checked"));
        });

        // The other tab, under the same lens: its personal note is gone too.
        component.FindAll(".devbook-stack__nav-item").Single(tab => tab.TextContent.Trim() == "Areas").Click();
        component.WaitForAssertion(() => Assert.Empty(Files(component)));

        component.Find("[data-testid='brain-life-lens-all']").Click();
        component.WaitForAssertion(() => Assert.Equal(["Garden"], Files(component)));
    }

    [Fact]
    public async Task A_lens_moved_elsewhere_reloads_the_tree_and_a_note_with_no_life_is_under_all_only()
    {
        await using var harness = Create();
        var component = harness.RenderBrain();
        component.WaitForAssertion(() => Assert.Equal(3, Files(component).Count));

        // Another window, through the same device port.
        harness.LifeLens.SetLens(BrainLifeLens.Personal);

        component.WaitForAssertion(() =>
        {
            Assert.Empty(Files(component));
            Assert.Equal("true", component.Find("[data-testid='brain-life-lens-personal']").GetAttribute("aria-checked"));
        });
    }

    private static DevbookPaneBrainHarness Create()
    {
        var harness = DevbookPaneBrainHarness.Create();
        harness.WriteNote(BrainConventions.FileName, Areas);
        harness.WriteNote("projects/launch.md", "# Launch\n\nShip it.\n");
        harness.WriteNote("projects/plan.md", "# Plan\n\nNo life.\n");
        harness.WriteNote("projects/notes.md", "# Notes\n\nNo life either.\n");
        harness.WriteNote("areas/garden.md", "# Garden\n\nTomatoes.\n");
        // The lives the Brain's database would answer: one work note, one personal.
        harness.Context.Services.AddSingleton<IBrainLives>(new FixedLives(new Dictionary<string, string>
        {
            ["projects/launch.md"] = BrainLife.Work,
            ["areas/garden.md"] = BrainLife.Personal,
        }));
        return harness;
    }

    private sealed class FixedLives(IReadOnlyDictionary<string, string> lives) : IBrainLives
    {
        public string? LifeOf(string notePath) => lives.GetValueOrDefault(notePath);

        public event Action? Changed
        {
            add { }
            remove { }
        }
    }

    private static IReadOnlyList<string> Files(IRenderedComponent<DevbookPane> component) =>
        [.. component.FindAll(".devbook-menu__item--file").Select(item => item.TextContent.Trim())];
}
