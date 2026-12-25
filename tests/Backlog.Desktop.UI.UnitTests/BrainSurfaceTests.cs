using Backlog.Desktop.UI.Devbook.Extensions;
using Bunit;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// The Brain's own surface (local ADR 0098 §9): the Devbook pane fixed to the Brain, whatever
/// the window is scoped to, on the note <c>chapter</c> names.
/// </summary>
public sealed class BrainSurfaceTests
{
    [Fact]
    public async Task The_brain_shows_whatever_repository_the_window_is_scoped_to_and_offers_no_switch()
    {
        await using var harness = CreateHarness();
        harness.Context.Services.AddSingleton<IDevbookWindowScope>(new RepositoryWindowScope(harness.RepositoryAlias));

        var surface = Render(harness, chapter: null);

        surface.WaitForAssertion(() =>
        {
            Assert.NotEmpty(surface.FindAll("[data-testid='devbook-brain-badge']"));
            Assert.Contains("First note.", NoteOf(surface), StringComparison.Ordinal);
        });
        Assert.Empty(surface.FindAll("[data-testid='devbook-brain-switch-repository']"));
        Assert.Empty(surface.FindAll("[data-testid='devbook-brain-switch-brain']"));
    }

    [Fact]
    public async Task A_chapter_opens_the_note_at_that_path()
    {
        await using var harness = CreateHarness();
        harness.Context.Services.AddSingleton<IDevbookWindowScope>(new RepositoryWindowScope(harness.RepositoryAlias));

        var surface = Render(harness, "work/beta.md");

        surface.WaitForAssertion(() => Assert.Contains("Second note.", NoteOf(surface), StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_same_note_asked_again_shows_again_after_the_reader_moved_on()
    {
        await using var harness = CreateHarness();
        var surface = Render(harness, "work/beta.md");
        surface.WaitForAssertion(() => Assert.Contains("Second note.", NoteOf(surface), StringComparison.Ordinal));
        MoveToAlpha(surface);

        surface.Render(parameters => parameters.Add(brain => brain.Query, Query("work/beta.md")));

        surface.WaitForAssertion(() => Assert.Contains("Second note.", NoteOf(surface), StringComparison.Ordinal));
    }

    [Fact]
    public async Task Another_render_or_a_request_for_no_note_keeps_the_note_the_reader_is_on()
    {
        await using var harness = CreateHarness();
        var asked = Query("work/beta.md");
        var surface = harness.Context.Render<BrainSurface>(parameters => parameters.Add(brain => brain.Query, asked));
        surface.WaitForAssertion(() => Assert.Contains("Second note.", NoteOf(surface), StringComparison.Ordinal));
        MoveToAlpha(surface);

        surface.Render(parameters => parameters.Add(brain => brain.Query, asked));
        Assert.Contains("First note.", NoteOf(surface), StringComparison.Ordinal);

        surface.Render(parameters => parameters.Add(brain => brain.Query, Query(null)));
        Assert.Contains("First note.", NoteOf(surface), StringComparison.Ordinal);
    }

    [Fact]
    public async Task With_no_folder_set_the_brain_asks_for_one()
    {
        await using var harness = AddSurface(DevbookPaneBrainHarness.Create(brainFolder: null));

        var surface = Render(harness, "work/beta.md");

        surface.WaitForElement("[data-testid='devbook-brain-first-use']");
        Assert.NotEmpty(surface.FindAll("[data-testid='devbook-brain-set-up']"));
        Assert.Empty(surface.FindAll("[data-testid='brain-note']"));
    }

    private static void MoveToAlpha(IRenderedComponent<BrainSurface> surface)
    {
        surface.FindAll(".devbook-menu__item").Single(item => item.TextContent.Contains("Alpha", StringComparison.Ordinal)).Click();
        surface.WaitForAssertion(() => Assert.Contains("First note.", NoteOf(surface), StringComparison.Ordinal));
    }

    private static string NoteOf(IRenderedComponent<BrainSurface> surface) => surface.Find("[data-testid='brain-note']").TextContent;

    private static DevbookPaneBrainHarness CreateHarness()
    {
        var harness = AddSurface(DevbookPaneBrainHarness.Create());
        harness.WriteNote(BrainConventions.FileName, "## Areas\n\n- Work — `work`\n");
        harness.WriteNote("work/alpha.md", "# Alpha\n\nFirst note.\n");
        harness.WriteNote("work/beta.md", "# Beta\n\nSecond note.\n");
        return harness;
    }

    private static DevbookPaneBrainHarness AddSurface(DevbookPaneBrainHarness harness)
    {
        harness.Context.Services.AddDevbookSurface();
        harness.Context.Services.AddSingleton<ISurfaceCatalog, SurfaceCatalog>();
        harness.Context.Services.AddScoped<ISurfaceNavigator, SurfaceNavigator>();
        return harness;
    }

    private static IRenderedComponent<BrainSurface> Render(DevbookPaneBrainHarness harness, string? chapter) =>
        harness.Context.Render<BrainSurface>(parameters => parameters.Add(brain => brain.Query, Query(chapter)));

    private static IReadOnlyDictionary<string, string> Query(string? chapter) =>
        chapter is null ? new Dictionary<string, string>() : new Dictionary<string, string> { [DevbookSurfaceQuery.Chapter] = chapter };

    private sealed class RepositoryWindowScope(string repositoryAlias) : IDevbookWindowScope
    {
        public string RepositoryAlias { get; } = repositoryAlias;
    }
}
