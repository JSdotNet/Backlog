using Backlog.Modules.Work.Contracts.Plans.DataTransferObjects;
using Backlog.Modules.Work.Contracts.Plans.Services;
using Backlog.Modules.Work.UI.Roadmap;
using Backlog.UI.Components.Roadmap;

using Bunit;

using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Work.UnitTests.UI.Roadmap;

/// <summary>
/// The shelf of imported plans no item carries the tag of, and the one action on it.
/// The imported plans are a fixed stand-in, because what the backlog adapter reads
/// is pinned beside the adapter; the plan behind the band is the real one, so
/// planning from the shelf is proved by what the store holds afterwards.
/// </summary>
public sealed class RoadmapBandShelfTests : RoadmapBandHarness
{
    private sealed class FixedImportedPlans(params ImportedPlanDto[] plans) : IImportedPlanSource
    {
        /// <summary>How many times the band asked. It asks last thing in a load, so a
        /// test that waits for this has waited for the load: the only honest way to
        /// assert that something is <em>not</em> on screen.</summary>
        public int Reads { get; private set; }

        public Task<IReadOnlyList<ImportedPlanDto>> ListAsync(CancellationToken cancellationToken = default)
        {
            Reads++;
            return Task.FromResult<IReadOnlyList<ImportedPlanDto>>(plans);
        }
    }

    private FixedImportedPlans _imported = new();

    private static readonly ImportedPlanDto Shelf = new("shelf", ["backlog"], 3, 8, 1);

    private static readonly ImportedPlanDto Release = new("release-q4", [], 2, 5, 0);

    private BunitContext ContextWith(params ImportedPlanDto[] imported)
    {
        var context = Context();
        _imported = new FixedImportedPlans(imported);
        context.Services.AddSingleton<IImportedPlanSource>(_imported);
        return context;
    }

    private IRenderedComponent<RoadmapBand> Loaded(BunitContext context)
    {
        var band = context.Render<RoadmapBand>();
        band.WaitForAssertion(() => Assert.True(_imported.Reads > 0));
        return band;
    }

    [Fact]
    public async Task The_shelf_lists_every_imported_plan_no_item_carries_the_tag_of()
    {
        await Planning.AddItemAsync(
            "Release",
            new DateOnly(2026, 1, 5),
            new DateOnly(2026, 1, 9),
            repositoryAliases: ["backlog"],
            tag: "release-q4",
            cancellationToken: TestContext.Current.CancellationToken);

        using var context = ContextWith(Shelf, Release);
        var band = Loaded(context);

        var shelf = band.WaitForElement("[data-testid=\"roadmap-shelf\"]");
        var row = Assert.Single(shelf.QuerySelectorAll(".roadmap-shelf__row"));

        Assert.Equal("roadmap-shelf-row-shelf", row.GetAttribute("data-testid"));
        Assert.Contains("+shelf", row.TextContent);
        Assert.Equal("3 tasks · 8 points · 1 unestimated", row.QuerySelector(".roadmap-shelf__summary")!.TextContent);
        Assert.Equal("backlog", row.QuerySelector(".roadmap-shelf__repository")!.TextContent);
    }

    [Fact]
    public void A_plan_across_repositories_lists_each_repositorys_share()
    {
        var spanning = new ImportedPlanDto(
            "conventions", ["budgetbeheer", "spec-manager"], 23, 125, 0,
            [new("budgetbeheer", 14, 78, 0), new("spec-manager", 9, 47, 0)]);

        using var context = ContextWith(spanning);
        var band = Loaded(context);

        var row = band.WaitForElement("[data-testid=\"roadmap-shelf-row-conventions\"]");

        Assert.Equal("23 tasks · 125 points", row.QuerySelector(".roadmap-shelf__summary")!.TextContent);
        Assert.Equal(
            ["budgetbeheer", "spec-manager"],
            row.QuerySelectorAll(".roadmap-shelf__repository").Select(part => part.TextContent));
        Assert.Equal(
            ["14 tasks · 78 points", "9 tasks · 47 points"],
            row.QuerySelectorAll(".roadmap-shelf__part-figures").Select(part => part.TextContent));
    }

    [Fact]
    public void The_shelf_lists_plans_even_when_nothing_is_planned_yet()
    {
        // Tasks first is exactly the case with no roadmap at all.
        using var context = ContextWith(Shelf, Release);
        var band = Loaded(context);

        band.WaitForAssertion(() => Assert.Equal(2, band.FindAll(".roadmap-shelf__row").Count));
        Assert.NotEmpty(band.FindAll("[data-testid=\"roadmap-band-empty-state\"]"));
    }

    [Fact]
    public async Task The_shelf_is_not_rendered_when_every_imported_plan_is_already_planned()
    {
        Configure("JSdotNet/Backlog");
        await Planning.AddItemAsync(
            "Shelf",
            new DateOnly(2026, 1, 5),
            new DateOnly(2026, 1, 9),
            repositoryAliases: ["backlog"],
            tag: "shelf",
            cancellationToken: TestContext.Current.CancellationToken);

        using var context = ContextWith(Shelf);
        var band = Loaded(context);
        band.WaitForElement("[data-testid=\"roadmap-timeline\"]");

        Assert.Empty(band.FindAll("[data-testid=\"roadmap-shelf\"]"));
    }

    [Fact]
    public void The_shelf_is_not_rendered_when_the_backlog_holds_no_imported_plan()
    {
        using var context = ContextWith();
        var band = Loaded(context);

        Assert.Empty(band.FindAll("[data-testid=\"roadmap-shelf\"]"));
    }

    [Fact]
    public void The_action_is_a_labelled_button_in_a_named_region()
    {
        using var context = ContextWith(Shelf);
        var band = Loaded(context);

        var shelf = band.WaitForElement("[data-testid=\"roadmap-shelf\"]");
        var heading = shelf.QuerySelector("h3")!;
        Assert.Equal(heading.Id, shelf.GetAttribute("aria-labelledby"));
        Assert.Equal("Unplanned work", heading.TextContent);

        var action = band.Find("[data-testid=\"roadmap-shelf-plan-shelf\"]");
        Assert.Equal("BUTTON", action.TagName);
        Assert.Equal("button", action.GetAttribute("type"));
        Assert.Equal("Plan it: +shelf", action.GetAttribute("aria-label"));
    }

    [Fact]
    public async Task Plan_it_imports_one_item_placed_from_the_effort_its_tasks_registered()
    {
        Configure("JSdotNet/Backlog");

        // The shelf row's tasks, in the backlog the import gathers the item's work from:
        // eight points, and one task nobody sized.
        var written = await TasksTestHost.EntriesFor(Settings).ImportPlanAsync(
            "# One\n`prompt` `+shelf` `effort:5`\n\n# Two\n`prompt` `+shelf` `effort:3`\n\n# Three\n`prompt` `+shelf`\n",
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.IsNotType<Failure>(written.Value);

        using var context = ContextWith(Shelf, Release);
        var band = Loaded(context);

        band.WaitForElement("[data-testid=\"roadmap-shelf-plan-shelf\"]").Click();

        // The item is on the chart, the row it came from is gone, and the reader hears it.
        band.WaitForElement("[data-testid=\"roadmap-timeline\"]");
        band.WaitForAssertion(() =>
            Assert.Equal("Planned +shelf on the roadmap.", band.Find("[data-testid=\"roadmap-shelf-news\"]").TextContent));
        Assert.Equal("status", band.Find("[data-testid=\"roadmap-shelf-news\"]").GetAttribute("role"));
        Assert.Single(band.FindAll(".roadmap-shelf__row"));
        Assert.Empty(band.FindAll("[data-testid=\"roadmap-shelf-row-shelf\"]"));

        var item = Assert.Single((await Planning.GetPlanAsync(TestContext.Current.CancellationToken)).Items);
        Assert.Equal("shelf", item.Tag);
        Assert.Equal("Shelf", item.Title);
        Assert.Equal(new[] { "backlog" }, item.RepositoryAliases);

        // Eight points at the test host's seven a week, a point a day: the window an import draws.
        Assert.Equal(ImportPlacement.Effort, item.PlacedByImport);
        Assert.Equal(8, item.Days);
    }

    [Fact]
    public void Planning_the_last_row_takes_the_shelf_away_and_keeps_the_announcement()
    {
        using var context = ContextWith(Shelf);
        var band = Loaded(context);

        band.WaitForElement("[data-testid=\"roadmap-shelf-plan-shelf\"]").Click();

        band.WaitForAssertion(() => Assert.Empty(band.FindAll("[data-testid=\"roadmap-shelf\"]")));
        Assert.Equal("Planned +shelf on the roadmap.", band.Find("[data-testid=\"roadmap-shelf-news\"]").TextContent);
    }

    /// <summary>The shelf over the real backlog, counting its reads: a test that waits for
    /// a read has waited for the load, so it can say what is <em>not</em> on screen.</summary>
    private sealed class CountedImportedPlans(IImportedPlanSource inner) : IImportedPlanSource
    {
        public int Reads { get; private set; }

        public async Task<IReadOnlyList<ImportedPlanDto>> ListAsync(CancellationToken cancellationToken = default)
        {
            var plans = await inner.ListAsync(cancellationToken);
            Reads++;
            return plans;
        }
    }

    private async Task WrittenAsync(string text)
    {
        var written = await TasksTestHost.EntriesFor(Settings).ImportPlanAsync(text, cancellationToken: TestContext.Current.CancellationToken);
        Assert.IsNotType<Failure>(written.Value);
    }

    /// <summary>Requirement "The shelf lists the plan tags no item holds", scenario "A plan
    /// imported as tasks", over the real backlog and the real shelf source.</summary>
    [Fact]
    public async Task A_plan_imported_as_tasks()
    {
        // Given two 4-point tasks and one unsized task tagged +payments-export, and no item
        // tagged payments-export
        await WrittenAsync(
            "# One\n`task` `+payments-export` `effort:4`\n\n# Two\n`task` `+payments-export` `effort:4`\n\n# Three\n`task` `+payments-export`\n");
        Assert.Empty((await Planning.GetPlanAsync(TestContext.Current.CancellationToken)).Items);

        // When the roadmap opens
        using var context = Context();
        var band = context.Render<RoadmapBand>();

        // Then the shelf holds a card reading +payments-export, 3 tasks, 8 points, 1 unsized
        var shelf = band.WaitForElement("[data-testid=\"roadmap-shelf\"]");
        var card = Assert.Single(shelf.QuerySelectorAll(".roadmap-shelf__row"));
        Assert.Equal("roadmap-shelf-row-payments-export", card.GetAttribute("data-testid"));
        Assert.Contains("+payments-export", card.TextContent);
        Assert.Equal("3 tasks · 8 points · 1 unestimated", card.QuerySelector(".roadmap-shelf__summary")!.TextContent);
    }

    /// <summary>Requirement "The shelf lists the plan tags no item holds", scenario "A
    /// general tag": the same tasks under the general sigil put nothing on a shelf.</summary>
    [Fact]
    public async Task A_general_tag()
    {
        // Given tasks tagged #payments-export and no item tagged payments-export
        await WrittenAsync(
            "# One\n`task` `#payments-export` `effort:4`\n\n# Two\n`task` `#payments-export` `effort:4`\n");
        Assert.Empty((await Planning.GetPlanAsync(TestContext.Current.CancellationToken)).Items);

        using var context = Context();
        var source = new CountedImportedPlans(TasksTestHost.ImportedPlansFor(Settings));
        context.Services.AddSingleton<IImportedPlanSource>(source);

        // When the roadmap opens
        var band = context.Render<RoadmapBand>();
        band.WaitForAssertion(() => Assert.True(source.Reads > 0));
        band.WaitForElement("[data-testid=\"roadmap-band-empty-state\"]");

        // Then no shelf is drawn
        Assert.Empty(band.FindAll("[data-testid=\"roadmap-shelf\"]"));
    }

    /// <summary>Requirement "Plan it lays the plan out from its tasks' effort", scenario
    /// "Planning a shelved plan", over the real backlog, shelf source and plan, the
    /// backlog naming repositories through the configured ones as the host composes it.</summary>
    [Fact]
    public async Task Planning_a_shelved_plan()
    {
        // Given the shelf holds a card for +payments-export, whose tasks are filed under app
        Configure("JSdotNet/Backlog", "JSdotNet/App");
        var directory = new Backlog.Modules.Work.UI.Tasks.SettingsRepositoryDirectory(RepositorySettings);
        var entries = TasksTestHost.EntriesFor(TasksTestHost.RepositoryFor(Settings), directory);
        var written = await entries.ImportPlanAsync(
            "# One\n`task` `+payments-export` `repo:app` `effort:4`\n\n# Two\n`task` `+payments-export` `repo:app` `effort:4`\n",
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.IsNotType<Failure>(written.Value);
        using var context = Context();
        context.Services.AddSingleton<IImportedPlanSource>(new Backlog.Modules.Work.Services.ImportedPlanSource(entries, directory));
        var band = context.Render<RoadmapBand>();
        var planIt = band.WaitForElement("[data-testid=\"roadmap-shelf-plan-payments-export\"]");

        // When the person presses Plan it
        planIt.Click();

        // Then an item tagged payments-export is placed in app's band
        band.WaitForAssertion(() => Assert.Contains(
            band.FindComponent<RoadmapTimeline>().Instance.Bars,
            drawn => drawn.Title == "Payments export"));
        var item = Assert.Single((await Planning.GetPlanAsync(TestContext.Current.CancellationToken)).Items);
        Assert.Equal("payments-export", item.Tag);
        Assert.Equal(["app"], item.RepositoryAliases);
        var bar = Assert.Single(band.FindComponent<RoadmapTimeline>().Instance.Bars, drawn => drawn.Title == item.Title);
        Assert.StartsWith("app::", bar.RowId, StringComparison.Ordinal);

        // And the card leaves the shelf
        Assert.Empty(band.FindAll("[data-testid=\"roadmap-shelf-row-payments-export\"]"));
    }

    [Theory]
    [InlineData("release-q4", "Release q4")]
    [InlineData("shelf", "Shelf")]
    public void An_items_title_is_read_off_its_tag(string tag, string title) =>
        Assert.Equal(title, RoadmapBand.TitleOf(tag));
}
