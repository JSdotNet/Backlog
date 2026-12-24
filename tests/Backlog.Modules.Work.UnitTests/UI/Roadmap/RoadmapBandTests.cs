using Backlog.Infrastructure.GitHub;
using Backlog.Modules.Work.UI.Roadmap;
using Backlog.UI.Components.Roadmap;

using Bunit;

using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Work.UnitTests.UI.Roadmap;

/// <summary>
/// What the band draws from a stored plan, and what a gesture on the chart does to
/// it. Editing through the dialog is <see cref="RoadmapBandEditingTests"/>; the
/// fixture both share is <see cref="RoadmapBandHarness"/>.
/// </summary>
public class RoadmapBandTests : RoadmapBandHarness
{
    [Fact]
    public void WithNothingPlanned_TheBandShowsItsEmptyStateRatherThanAnEmptyChart()
    {
        using var context = Context();

        var band = context.Render<RoadmapBand>();

        // Waited for: the first render is the loading spinner until the plan is read.
        band.WaitForElement("[data-testid=\"roadmap-band-empty-state\"]");
        Assert.Empty(band.FindAll("[data-testid=\"roadmap-timeline\"]"));
    }

    [Fact]
    public async Task StoredWorkAppearsOnTheTimeline_UnderTheRepositoryItNames()
    {
        Configure("JSdotNet/Backlog");
        await Planning.AddItemAsync(
            "Extract the sync service",
            new DateOnly(2026, 1, 5),
            new DateOnly(2026, 2, 13),
            PlanningPriority.High,
            ["backlog"],
            "platform", cancellationToken: TestContext.Current.CancellationToken);

        using var context = Context();
        var band = Drawn(context);

        Assert.Empty(band.FindAll("[data-testid=\"roadmap-band-empty-state\"]"));

        var markup = band.Markup;
        Assert.Contains("Extract the sync service", markup);
        Assert.Contains("platform", markup);

        // The band is labelled with the repository's alias, because that label is
        // written down the side of the band and its length is a floor on the band's
        // height. The full name is what the Repository filter offers, so it is still
        // there to be found — in the filter's options rather than on the band.
        var timeline = band.FindComponent<RoadmapTimeline>().Instance;

        Assert.Equal("backlog", timeline.Groups[0].Title);
        Assert.Contains(
            new RoadmapFacet("Repository", "JSdotNet/Backlog"),
            timeline.Bars.Single().FacetList);
    }

    [Fact]
    public async Task TheHeadingSitsInTheChartsHeaderRow_WithNoFilterBar_AndNoSecondTitle()
    {
        Configure("JSdotNet/Backlog");
        await Planning.AddItemAsync(
            "Work",
            new DateOnly(2026, 1, 5),
            new DateOnly(2026, 2, 13),
            repositoryAliases: ["backlog"], cancellationToken: TestContext.Current.CancellationToken);

        using var context = Context();
        var band = Drawn(context);

        // Exactly one heading, and it is inside the chart's header row rather than
        // above the chart. The chart's facet filters are not offered: the Completed
        // switch is the roadmap's one narrowing.
        var heading = Assert.Single(band.FindAll("h2#roadmap-band-title"));
        Assert.Equal("Roadmap", heading.TextContent.Trim());

        var header = band.Find(".roadmap-timeline__header");
        Assert.Contains(heading, header.QuerySelectorAll("h2"));
        Assert.Empty(band.FindAll(".roadmap-timeline__filters"));

        // No chart title of its own, and no year: the axis carries the years.
        Assert.Empty(band.FindAll(".roadmap-timeline__title"));
        Assert.Empty(band.FindAll(".roadmap-band__header"));
    }

    [Fact]
    public async Task TheCompletedSwitch_IsOnUntilTurnedOff_AndOffIsKeptOnThisDevice()
    {
        Configure("JSdotNet/Backlog");
        await Planning.AddItemAsync(
            "Work",
            new DateOnly(2026, 1, 5),
            new DateOnly(2026, 2, 13),
            repositoryAliases: ["backlog"], cancellationToken: TestContext.Current.CancellationToken);

        using var context = Context();
        var band = Drawn(context);

        var completed = band.Find("[data-testid='roadmap-band-completed'] button[role='switch']");
        Assert.Equal("true", completed.GetAttribute("aria-checked"));

        completed.Click();

        band.WaitForAssertion(() => Assert.Equal(
            "false",
            band.Find("[data-testid='roadmap-band-completed'] button[role='switch']").GetAttribute("aria-checked")));
        Assert.False(new ShellNavigationStore(ShellNavigationFile).RoadmapCompletedShown);

        // The open work is still drawn: only finished plans leave the chart.
        Assert.Single(band.FindComponent<RoadmapTimeline>().Instance.Bars);
    }

    [Fact]
    public void WithNothingPlanned_TheBandKeepsItsOwnHeaderAboveTheEmptyState()
    {
        using var context = Context();

        var band = context.Render<RoadmapBand>();

        // No chart to head, so the heading has nowhere else to live.
        Assert.NotNull(band.Find(".roadmap-band__header"));
        Assert.Single(band.FindAll("h2#roadmap-band-title"));
    }

    [Fact]
    public async Task AMilestoneIsDrawnOnItsOwnRow()
    {
        Configure("JSdotNet/Backlog");
        await Planning.AddMilestoneAsync("1.0", new DateOnly(2026, 3, 31), MilestoneKind.Release, ["backlog"], cancellationToken: TestContext.Current.CancellationToken);

        using var context = Context();
        var band = Drawn(context);

        Assert.Contains("Milestones", band.Markup);
        Assert.Contains("1.0", band.Markup);
    }

    [Fact]
    public async Task RescheduleFromTheTimeline_IsStored()
    {
        Configure("JSdotNet/Backlog");
        var added = Assert.IsType<Ok<RoadmapItemDto>>((await Planning.AddItemAsync("Work", new DateOnly(2026, 1, 5), new DateOnly(2026, 1, 9), repositoryAliases: ["backlog"], cancellationToken: TestContext.Current.CancellationToken)).Value).Value;
        var itemId = added.Id;

        using var context = Context();
        var band = Drawn(context);
        var timeline = band.FindComponent<RoadmapTimeline>();
        var bar = timeline.Instance.Bars.Single();

        await band.InvokeAsync(() => timeline.Instance.OnBarChanged.InvokeAsync(
            new RoadmapChange(bar.Id, bar.RowId, new DateOnly(2026, 2, 2), new DateOnly(2026, 2, 6), RoadmapDrag.Move)));

        var plan = await Planning.GetPlanAsync(TestContext.Current.CancellationToken);
        var stored = plan.Items.Single(item => item.Id == itemId);

        Assert.Equal(new DateOnly(2026, 2, 2), stored.Start);
        Assert.Equal(new DateOnly(2026, 2, 6), stored.End);
    }

    [Fact]
    public async Task DroppingSomethingOnAnotherLane_RefilesIt()
    {
        Configure("JSdotNet/Backlog");
        var added = Assert.IsType<Ok<RoadmapItemDto>>((await Planning.AddItemAsync(
            "Work",
            new DateOnly(2026, 1, 5),
            new DateOnly(2026, 1, 9),
            repositoryAliases: ["backlog"],
            lane: "platform", cancellationToken: TestContext.Current.CancellationToken)).Value).Value;
        await Planning.AddItemAsync(
            "Other work",
            new DateOnly(2026, 1, 12),
            new DateOnly(2026, 1, 16),
            repositoryAliases: ["backlog"],
            lane: "migration", cancellationToken: TestContext.Current.CancellationToken);

        using var context = Context();
        var band = Drawn(context);
        var timeline = band.FindComponent<RoadmapTimeline>();
        var bar = timeline.Instance.Bars.Single(candidate => candidate.Id == added.Id.ToString());
        var migrationRow = timeline.Instance.Groups
            .SelectMany(group => group.RowList)
            .Single(row => row.Title == "migration");

        await band.InvokeAsync(() => timeline.Instance.OnBarChanged.InvokeAsync(
            new RoadmapChange(bar.Id, migrationRow.Id, bar.Start, bar.End, RoadmapDrag.Move)));

        var plan = await Planning.GetPlanAsync(TestContext.Current.CancellationToken);
        Assert.Equal("migration", plan.Items.Single(item => item.Id == added.Id).Lane);
    }

    [Fact]
    public async Task DroppingSomethingOnAStackedRowOfItsOwnLane_KeepsTheLane()
    {
        Configure("JSdotNet/Backlog");
        var added = Assert.IsType<Ok<RoadmapItemDto>>((await Planning.AddItemAsync(
            "Work",
            new DateOnly(2026, 1, 5),
            new DateOnly(2026, 1, 9),
            repositoryAliases: ["backlog"],
            lane: "platform", cancellationToken: TestContext.Current.CancellationToken)).Value).Value;
        await Planning.AddItemAsync(
            "Overlapping work",
            new DateOnly(2026, 1, 5),
            new DateOnly(2026, 1, 9),
            repositoryAliases: ["backlog"],
            lane: "platform", cancellationToken: TestContext.Current.CancellationToken);

        using var context = Context();
        var band = Drawn(context);
        var timeline = band.FindComponent<RoadmapTimeline>();
        var bar = timeline.Instance.Bars.Single(candidate => candidate.Id == added.Id.ToString());
        var otherRow = timeline.Instance.Groups
            .SelectMany(group => group.RowList)
            .First(row => row.Id != bar.RowId);

        await band.InvokeAsync(() => timeline.Instance.OnBarChanged.InvokeAsync(
            new RoadmapChange(bar.Id, otherRow.Id, bar.Start, bar.End, RoadmapDrag.Move)));

        var plan = await Planning.GetPlanAsync(TestContext.Current.CancellationToken);
        Assert.Equal("platform", plan.Items.Single(item => item.Id == added.Id).Lane);
    }

    [Fact]
    public async Task WorkPlannedFromOutsideTheBand_AppearsWithoutReopeningIt()
    {
        // The Tasks pane's Import writes through Roadmap's own import command while the
        // band is on screen; nothing the band did asked for the change.
        Configure("JSdotNet/Backlog");
        await Planning.AddItemAsync(
            "Work",
            new DateOnly(2026, 1, 5),
            new DateOnly(2026, 1, 9),
            repositoryAliases: ["backlog"], cancellationToken: TestContext.Current.CancellationToken);

        using var context = Context();
        var band = Drawn(context);

        var imported = await Planning.ImportPlanItemsAsync(
            [new PlanImportEntryDto("Imported", "imported", RepositoryAliases: ["backlog"])],
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.IsNotType<Failure>(imported.Value);

        band.WaitForAssertion(() =>
            Assert.Equal(2, band.FindComponent<RoadmapTimeline>().Instance.Bars.Count));
        Assert.Contains("Imported", band.Markup);
    }

    [Fact]
    public async Task ARefusedRescheduleIsExplained_AndTheChartGoesBackToWhatWasStored()
    {
        Configure("JSdotNet/Backlog");
        var added = Assert.IsType<Ok<RoadmapItemDto>>((await Planning.AddItemAsync("Work", new DateOnly(2026, 1, 5), new DateOnly(2026, 1, 9), repositoryAliases: ["backlog"], cancellationToken: TestContext.Current.CancellationToken)).Value).Value;

        using var context = Context();
        var band = Drawn(context);
        var timeline = band.FindComponent<RoadmapTimeline>();
        var bar = timeline.Instance.Bars.Single();

        // A window that ends before it starts. The chart cannot produce one by
        // dragging, but the band must not assume that: the plan is what decides.
        await band.InvokeAsync(() => timeline.Instance.OnBarChanged.InvokeAsync(
            new RoadmapChange(bar.Id, bar.RowId, new DateOnly(2026, 2, 6), new DateOnly(2026, 2, 2), RoadmapDrag.Move)));

        Assert.NotNull(band.Find("[data-testid=\"roadmap-band-error\"]"));

        var plan = await Planning.GetPlanAsync(TestContext.Current.CancellationToken);
        var stored = plan.Items.Single(item => item.Id == added.Id);
        Assert.Equal(new DateOnly(2026, 1, 5), stored.Start);
        Assert.Equal(new DateOnly(2026, 1, 9), stored.End);
    }

    [Fact]
    public async Task WorkNamingARepositoryNobodyConfigured_IsDrawnUnderNoRepository()
    {
        Configure("JSdotNet/Backlog");
        await Planning.AddItemAsync(
            "Old work",
            new DateOnly(2026, 1, 5),
            new DateOnly(2026, 1, 9),
            repositoryAliases: ["retired"], cancellationToken: TestContext.Current.CancellationToken);
        await Planning.AddItemAsync(
            "Current work",
            new DateOnly(2026, 1, 5),
            new DateOnly(2026, 1, 9),
            repositoryAliases: ["backlog"], cancellationToken: TestContext.Current.CancellationToken);

        using var context = Context();
        var band = Drawn(context);

        // Still drawn, not in a band of its own: under no repository, beside the work
        // filed under one that is configured.
        var bars = band.FindComponent<RoadmapTimeline>().Instance.Bars;
        Assert.StartsWith("backlog::", bars.Single(bar => bar.Title == "Current work").RowId, StringComparison.Ordinal);
        Assert.StartsWith(
            $"{RoadmapPlanView.NoRepositoryGroupId}::",
            bars.Single(bar => bar.Title == "Old work").RowId,
            StringComparison.Ordinal);
        Assert.Contains("Old work", band.Markup);
    }

    [Fact]
    public async Task ADependencyIsDrawnAsAnArrow()
    {
        Configure("JSdotNet/Backlog");
        var design = Assert.IsType<Ok<RoadmapItemDto>>((await Planning.AddItemAsync("Design", new DateOnly(2026, 1, 5), new DateOnly(2026, 1, 9), repositoryAliases: ["backlog"], cancellationToken: TestContext.Current.CancellationToken)).Value).Value;
        var build = Assert.IsType<Ok<RoadmapItemDto>>((await Planning.AddItemAsync("Build", new DateOnly(2026, 1, 12), new DateOnly(2026, 1, 16), repositoryAliases: ["backlog"], cancellationToken: TestContext.Current.CancellationToken)).Value).Value;
        Assert.IsNotType<Failure>((await Planning.AddDependencyAsync(build.Id, design.Id, TestContext.Current.CancellationToken)).Value);

        using var context = Context();
        var band = Drawn(context);
        var timeline = band.FindComponent<RoadmapTimeline>();

        var link = Assert.Single(timeline.Instance.Links);
        Assert.Equal(design.Id.ToString(), link.FromId);
        Assert.Equal(build.Id.ToString(), link.ToId);
    }

    /// <summary>Requirement "The band for work under no repository is always drawn",
    /// scenario "Every item has a repository".</summary>
    [Fact]
    public async Task Every_item_has_a_repository()
    {
        // Given a plan whose items are all filed under configured repositories
        Configure("JSdotNet/Backlog", "JSdotNet/Site");
        await Planning.AddItemAsync("Design", new DateOnly(2026, 1, 5), new DateOnly(2026, 1, 9), repositoryAliases: ["backlog"], cancellationToken: TestContext.Current.CancellationToken);
        await Planning.AddItemAsync("Publish", new DateOnly(2026, 1, 12), new DateOnly(2026, 1, 16), repositoryAliases: ["site"], cancellationToken: TestContext.Current.CancellationToken);
        using var context = Context();

        // When the roadmap draws it
        var band = Drawn(context);

        // Then a last band with one empty "Planned" lane is drawn
        var rows = band.FindAll("[data-roadmap-row]");
        var last = rows[^1];
        Assert.Equal($"{RoadmapPlanView.NoRepositoryGroupId}::Planned", last.GetAttribute("data-roadmap-row"));
        Assert.Single(rows, row => row.GetAttribute("data-roadmap-row")!.StartsWith($"{RoadmapPlanView.NoRepositoryGroupId}::", StringComparison.Ordinal));
        Assert.Empty(last.QuerySelectorAll(".roadmap-bar"));

        // And a screen reader calls it "No repository"
        Assert.Equal("No repository", last.GetAttribute("aria-label"));
    }
}
