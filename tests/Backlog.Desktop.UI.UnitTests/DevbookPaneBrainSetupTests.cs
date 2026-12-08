using Bunit;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// The Brain setup popover on the Brain mode of the Devbook pane
/// (<c>.devbook/domain/brain/features.md#brain-mode-of-the-devbook-pane</c>,
/// <c>.devbook/domain/brain/requirements.md#requirement-setup-lists-the-brains-note-templates</c>,
/// <c>#requirement-setup-offers-create-conventions-when-the-brain-has-none</c>):
/// <b>Setup</b> at the right end of the tab row, the templates first, then the
/// conventions, collections and hidden folders; a template or the conventions
/// opened in the pane's own reader and editor outside the tabs, and Create
/// conventions the one press that writes.
/// </summary>
public sealed class DevbookPaneBrainSetupTests
{
    private const string Areas = "## Areas\n\n- Projects — `projects`\n";

    [Fact]
    public async Task Setup_sits_at_the_right_end_of_the_tab_row_after_the_life_lens()
    {
        await using var harness = Create();
        harness.WriteNote(BrainConventions.FileName, Areas);

        var component = harness.RenderBrain();

        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='brain-setup-button']")));
        // In document order: the lens, then Setup, and nothing after it in the row.
        Assert.Equal(
            ["brain-life-lens", "brain-setup"],
            component.FindAll("[data-testid='brain-life-lens'], [data-testid='brain-setup']").Select(element => element.GetAttribute("data-testid")));
        var setup = component.Find("[data-testid='brain-setup']");
        Assert.Null(setup.NextElementSibling);
        Assert.Equal("Setup", component.Find("[data-testid='brain-setup-button']").TextContent.Trim());
    }

    /// <summary>The first requirement's first scenario: the shipped templates.</summary>
    [Fact]
    public async Task The_shipped_templates_are_listed_first_with_their_collection_and_file_and_no_tab_is_theirs()
    {
        await using var harness = Create();
        Assert.Null(new BrainFolderSetup(_ => null).CreateConventions(harness.BrainFolder).Error);
        var component = harness.RenderBrain();
        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='brain-setup-button']")));

        await OpenSetupAsync(component);

        var panel = component.Find("[data-testid='brain-setup-panel']");
        Assert.Equal("Brain setup", component.Find("[data-testid='brain-setup-title']").TextContent.Trim());
        Assert.Equal(
            ["brain-setup-templates", "brain-setup-conventions", "brain-setup-collections", "brain-setup-hidden"],
            panel.QuerySelectorAll("section").Select(section => section.GetAttribute("data-testid")));
        var rows = panel.QuerySelectorAll("[data-testid^='brain-setup-template-']:not([data-testid='brain-setup-template-used-by'])");
        Assert.Equal(["book.md", "journal.md", "meeting-note.md"], rows.Select(row => row.QuerySelector(".brain-setup__file")!.TextContent.Trim()));
        Assert.Equal(["Books", "Journal", "Meetings"], rows.Select(row => row.QuerySelector(".brain-setup__used-by")!.TextContent.Trim()));
        Assert.Equal("Meeting title", rows[2].QuerySelector(".brain-setup__name")!.TextContent.Trim());
        Assert.DoesNotContain("Templates", DevbookPaneBrainHarness.Tabs(component));
        Assert.DoesNotContain("_templates", DevbookPaneBrainHarness.Tabs(component));
        Assert.Contains("4 collections, declared", component.Find("[data-testid='brain-setup-collections-line']").TextContent, StringComparison.Ordinal);
        Assert.Equal("_templates", component.Find("[data-testid='brain-setup-hidden-line']").TextContent.Trim());
    }

    /// <summary>The first requirement's second scenario: picking a template opens
    /// it in the pane's editor, and no file in the Brain changes.</summary>
    [Fact]
    public async Task Picking_a_template_opens_it_in_the_pane_and_changes_no_file()
    {
        await using var harness = Create();
        Assert.Null(new BrainFolderSetup(_ => null).CreateConventions(harness.BrainFolder).Error);
        var before = Snapshot(harness.BrainFolder);
        var component = harness.RenderBrain();
        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='brain-setup-button']")));

        await OpenSetupAsync(component);
        await component.ClickAsync("[data-testid='brain-setup-template-meeting-note.md']");

        component.WaitForAssertion(() =>
        {
            Assert.Equal("_templates/meeting-note.md", component.Find("[data-testid='brain-note-file'] .file-view__path").TextContent.Trim());
            Assert.Empty(component.FindAll("[data-testid='brain-setup-panel']"));
            Assert.Empty(component.FindAll(".devbook-menu__item--active"));
        }, TimeSpan.FromSeconds(5));
        Assert.Equal(before, Snapshot(harness.BrainFolder));

        // The editor is the one every note is written through.
        await component.InvokeAsync(() => component.Find("[data-testid='brain-note-file-edit']").Click());
        var editor = component.WaitForElement(Editor);
        Assert.StartsWith("# Meeting title", editor.GetAttribute("value"), StringComparison.Ordinal);
    }

    /// <summary>A template opened outside the tabs saves through the same write a
    /// note does.</summary>
    [Fact]
    public async Task An_edit_to_a_template_opened_from_setup_lands_in_its_file()
    {
        await using var harness = Create();
        harness.WriteNote(BrainConventions.FileName, Areas);
        var template = harness.WriteNote("_templates/recipe.md", "# Recipe\n\n```meta\ntype: recipe\n```\n");
        var component = harness.RenderBrain();
        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='brain-setup-button']")));

        await OpenSetupAsync(component);
        await component.ClickAsync("[data-testid='brain-setup-template-recipe.md']");
        component.WaitForAssertion(() =>
            Assert.Equal("_templates/recipe.md", component.Find("[data-testid='brain-note-file'] .file-view__path").TextContent.Trim()));

        await component.InvokeAsync(() => component.Find("[data-testid='brain-note-file-edit']").Click());
        component.WaitForElement(Editor);
        await component.InputAsync(Editor, "# Recipe\n\nIngredients.\n");
        await component.BlurAsync(Editor);

        await Polling.WaitUntilAsync(
            () => Task.FromResult(RaceSafeTestHelpers.ReadOrNull(template) == "# Recipe\n\nIngredients.\n"),
            () => $"{template} never read the typed body; it reads:\n{RaceSafeTestHelpers.ReadOrNull(template)}");
    }

    /// <summary>A row of the tree after a file opened from setup goes back to the
    /// tab's own note.</summary>
    [Fact]
    public async Task A_tree_row_pressed_after_a_file_opened_from_setup_shows_that_note()
    {
        await using var harness = Create();
        harness.WriteNote(BrainConventions.FileName, Areas);
        harness.WriteNote("_templates/recipe.md", "# Recipe\n");
        harness.WriteNote("projects/plan.md", "# Plan\n\nThe plan.\n");
        var component = harness.RenderBrain();
        component.WaitForAssertion(() => Assert.Single(component.FindAll(".devbook-menu__item--file")));

        await OpenSetupAsync(component);
        await component.ClickAsync("[data-testid='brain-setup-template-recipe.md']");
        component.WaitForAssertion(() =>
            Assert.Equal("_templates/recipe.md", component.Find("[data-testid='brain-note-file'] .file-view__path").TextContent.Trim()));

        await component.InvokeAsync(() => component.Find(".devbook-menu__item--file").Click());

        component.WaitForAssertion(() =>
        {
            Assert.Equal("projects/plan.md", component.Find("[data-testid='brain-note-file'] .file-view__path").TextContent.Trim());
            Assert.Single(component.FindAll(".devbook-menu__item--active"));
        });
    }

    /// <summary>The second requirement's first scenario, and the press it offers:
    /// the convention is written and the popover reads it again.</summary>
    [Fact]
    public async Task With_no_conventions_the_entry_offers_create_conventions_which_writes_them_and_refreshes()
    {
        await using var harness = Create();
        var component = harness.RenderBrain();
        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='brain-setup-button']")));

        await OpenSetupAsync(component);

        Assert.Single(component.FindAll("[data-testid='brain-setup-create-conventions']"));
        Assert.Empty(component.FindAll("[data-testid='brain-setup-open-conventions']"));
        Assert.Contains("4 collections, the defaults", component.Find("[data-testid='brain-setup-collections-line']").TextContent, StringComparison.Ordinal);

        await component.ClickAsync("[data-testid='brain-setup-create-conventions']");

        component.WaitForAssertion(() =>
        {
            Assert.Single(component.FindAll("[data-testid='brain-setup-open-conventions']"));
            Assert.Equal(3, component.FindAll("[data-testid='brain-setup-templates'] li").Count);
        }, TimeSpan.FromSeconds(5));
        Assert.True(File.Exists(Path.Combine(harness.BrainFolder, BrainConventions.FileName)));
    }

    /// <summary>The second requirement's second scenario.</summary>
    [Fact]
    public async Task With_conventions_picking_the_entry_opens_conventions_in_the_pane()
    {
        await using var harness = Create();
        harness.WriteNote(BrainConventions.FileName, "# Conventions\n\n" + Areas);
        var component = harness.RenderBrain();
        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='brain-setup-button']")));

        await OpenSetupAsync(component);
        Assert.Empty(component.FindAll("[data-testid='brain-setup-create-conventions']"));
        await component.ClickAsync("[data-testid='brain-setup-open-conventions']");

        component.WaitForAssertion(() =>
            Assert.Equal(BrainConventions.FileName, component.Find("[data-testid='brain-note-file'] .file-view__path").TextContent.Trim()),
            TimeSpan.FromSeconds(5));
    }

    /// <summary>A Brain declaring its own areas and no collections has none, and
    /// the popover says so rather than calling none the defaults.</summary>
    [Fact]
    public async Task Declared_areas_without_collections_read_as_none_declared()
    {
        await using var harness = Create();
        harness.WriteNote(BrainConventions.FileName, "# Conventions\n\n" + Areas);
        var component = harness.RenderBrain();
        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='brain-setup-button']")));

        await OpenSetupAsync(component);

        Assert.Equal("No collections declared", component.Find("[data-testid='brain-setup-collections-line']").TextContent.Trim());
    }

    /// <summary>A write that fails says why in the popover rather than escaping
    /// the press.</summary>
    [Fact]
    public async Task A_create_conventions_that_throws_shows_the_error()
    {
        await using var harness = DevbookPaneBrainHarness.Create();
        harness.Context.Services.AddSingleton<IBrainSetup>(new ThrowingSetup());
        harness.WriteNote("projects/plan.md", "# Plan\n");
        var component = harness.RenderBrain();
        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='brain-setup-button']")));

        await OpenSetupAsync(component);
        await component.ClickAsync("[data-testid='brain-setup-create-conventions']");

        component.WaitForAssertion(() =>
            Assert.Contains("The disk is full.", component.Find("[data-testid='brain-setup-error']").TextContent, StringComparison.Ordinal));
        Assert.Single(component.FindAll("[data-testid='brain-setup-create-conventions']"));
    }

    /// <summary>The pane flipped to the repository and back shows the tab's own
    /// note, not the file opened from setup before it left.</summary>
    [Fact]
    public async Task Leaving_the_brain_and_back_drops_a_file_opened_from_setup()
    {
        await using var harness = Create();
        await OpenRecipeAsync(harness);
        var component = _component!;

        component.Render(parameters => parameters.Add(pane => pane.RepositoryAlias, harness.RepositoryAlias));
        component.WaitForAssertion(() =>
        {
            Assert.Empty(component.FindAll("[data-testid='devbook-brain-badge']"));
            Assert.NotEmpty(component.FindAll(".devbook-menu__item"));
        });

        component.Render(parameters => parameters.Add(pane => pane.RepositoryAlias, string.Empty));
        component.WaitForAssertion(() =>
            Assert.Equal("projects/plan.md", component.Find("[data-testid='brain-note-file'] .file-view__path").TextContent.Trim()));
    }

    /// <summary>Another Brain folder chosen drops the file opened from the last
    /// one: its path names a file of a folder no longer shown.</summary>
    [Fact]
    public async Task Another_brain_folder_drops_a_file_opened_from_setup()
    {
        await using var harness = Create();
        await OpenRecipeAsync(harness);
        var component = _component!;
        var other = Path.Combine(harness.Root, "Other");
        Directory.CreateDirectory(Path.Combine(other, "work"));
        await File.WriteAllTextAsync(Path.Combine(other, BrainConventions.FileName), "## Areas\n\n- Work — `work`\n", TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Combine(other, "work", "standup.md"), "# Standup\n\nToday.\n", TestContext.Current.CancellationToken);

        harness.Settings.TrySetBrainFolder(other);
        await Task.Run(harness.Brain.NotifyContentChanged, TestContext.Current.CancellationToken);

        component.WaitForAssertion(() =>
            Assert.Equal("work/standup.md", component.Find("[data-testid='brain-note-file'] .file-view__path").TextContent.Trim()),
            TimeSpan.FromSeconds(5));
    }

    /// <summary>A Brain that can no longer be read says so, over the file opened
    /// from setup.</summary>
    [Fact]
    public async Task A_brain_that_cannot_be_read_says_so_over_a_file_opened_from_setup()
    {
        await using var harness = Create();
        await OpenRecipeAsync(harness);
        var component = _component!;

        harness.DeleteBrainFolder();
        component.Render(parameters => parameters.Add(pane => pane.RepositoryAlias, string.Empty));

        component.WaitForElement("[data-testid='devbook-brain-unavailable']");
        Assert.Empty(component.FindAll("[data-testid='brain-note-file']"));
    }

    private IRenderedComponent<DevbookPane>? _component;

    /// <summary>A Brain with one area note and a recipe template, the template
    /// opened from setup.</summary>
    private async Task OpenRecipeAsync(DevbookPaneBrainHarness harness)
    {
        harness.WriteNote(BrainConventions.FileName, Areas);
        harness.WriteNote("_templates/recipe.md", "# Recipe\n");
        harness.WriteNote("projects/plan.md", "# Plan\n\nThe plan.\n");
        var component = _component = harness.RenderBrain(harness.RepositoryAlias);
        component.WaitForAssertion(() =>
            Assert.Equal("projects/plan.md", component.Find("[data-testid='brain-note-file'] .file-view__path").TextContent.Trim()));

        await OpenSetupAsync(component);
        await component.ClickAsync("[data-testid='brain-setup-template-recipe.md']");
        component.WaitForAssertion(() =>
            Assert.Equal("_templates/recipe.md", component.Find("[data-testid='brain-note-file'] .file-view__path").TextContent.Trim()));
    }

    /// <summary>A Brain with no conventions whose one write fails.</summary>
    private sealed class ThrowingSetup : IBrainSetup
    {
        public Task<BrainSetupSummary> ReadAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new BrainSetupSummary([], false, BrainConventions.DefaultCollections, true, ["_templates"]));

        public Task<string?> CreateConventionsAsync(CancellationToken cancellationToken = default) =>
            Task.FromException<string?>(new IOException("The disk is full."));
    }

    private const string Editor = "[data-testid='devbook-chapter-surface'] textarea";

    private static DevbookPaneBrainHarness Create()
    {
        var harness = DevbookPaneBrainHarness.Create();
        harness.Context.Services.AddSingleton<IBrainSetup>(new BrainSetupReader(harness.Brain, new BrainFolderSetup(_ => null)));
        return harness;
    }

    private static async Task OpenSetupAsync(IRenderedComponent<DevbookPane> component)
    {
        await component.ClickAsync("[data-testid='brain-setup-button']");
        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='brain-setup-templates']")), TimeSpan.FromSeconds(5));
    }

    /// <summary>Every file in the Brain, by path, with its bytes.</summary>
    private static IReadOnlyDictionary<string, string> Snapshot(string folder) =>
        Directory.GetFiles(folder, "*", SearchOption.AllDirectories)
            .ToDictionary(file => Path.GetRelativePath(folder, file), file => Convert.ToBase64String(File.ReadAllBytes(file)), StringComparer.Ordinal);
}
