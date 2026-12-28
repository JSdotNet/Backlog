using Backlog.Modules.Work.UI.Roadmap;
using Backlog.UI.Components.Roadmap;

using Bunit;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.Work.UnitTests.UI.Roadmap;

/// <summary>
/// Adding and editing dates, and choosing the colour a repository's band takes. Both
/// are stored with the plan, so both are asserted against the plan on disk rather than
/// against what the dialog happens to be showing.
/// </summary>
public class RoadmapBandDatesAndColoursTests : RoadmapBandHarness
{
    private static RoadmapMilestoneEditor DateEditor(IRenderedComponent<RoadmapBand> band) =>
        band.FindComponent<RoadmapMilestoneEditor>().Instance;

    private static async Task Activate(IRenderedComponent<RoadmapBand> band, Guid nodeId)
    {
        var timeline = band.FindComponent<RoadmapTimeline>();
        await band.InvokeAsync(() => timeline.Instance.OnBarSelected.InvokeAsync(nodeId.ToString()));
    }

    // --- Dates ----------------------------------------------------------------

    [Fact]
    public void AddADateOpensAnEmptyDateEditor()
    {
        using var context = Context();
        var band = context.Render<RoadmapBand>();

        Open(band, "roadmap-band-add-date", "roadmap-milestone-editor");

        Assert.NotNull(band.Find("[data-testid=\"roadmap-milestone-editor\"]"));
        Assert.Null(DateEditor(band).Milestone);

        // And not the item editor, which asks for a window and a priority a date has no
        // use for.
        Assert.Empty(band.FindAll("[data-testid=\"roadmap-editor\"]"));
    }

    /// <summary>A band given no Today takes it from the host's clock (app-defaults ADR 0007),
    /// and hands it to the dialogs it opens.</summary>
    [Fact]
    public void WithoutATodayTheBandAndItsDateEditorReadTheInjectedClock()
    {
        using var context = Context();
        context.Services.AddSingleton<TimeProvider>(new FakeTimeProvider(new DateTimeOffset(2026, 10, 5, 12, 0, 0, TimeSpan.Zero)));
        var band = context.Render<RoadmapBand>();

        Open(band, "roadmap-band-add-date", "roadmap-milestone-editor");

        Assert.Equal(new DateOnly(2026, 10, 5), DateEditor(band).Today);
    }

    /// <summary>The band can redraw while its window closes, when the window's services can no longer
    /// be asked for anything. Its "now" line still moves to the next day.</summary>
    [Fact]
    public async Task WithoutATodayTheBandStillMovesOnOnceTheWindowsServicesAreGone()
    {
        using var context = Context();
        var window = new ClosingWindow();
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 10, 5, 12, 0, 0, TimeSpan.Zero));
        window.Add<TimeProvider>(context.Services, clock);
        var band = await PlannedAsync(context);
        Assert.Equal(new DateOnly(2026, 10, 5), band.FindComponent<RoadmapTimeline>().Instance.Today);

        window.Close();
        clock.Advance(TimeSpan.FromDays(1));
        band.Render();

        Assert.Equal(new DateOnly(2026, 10, 6), band.FindComponent<RoadmapTimeline>().Instance.Today);
        await ClosingWindow.AssertNoRedrawFailedAsync(context);
    }

    /// <summary>A date editor rendered on its own, with no Today, falls back to the same
    /// clock rather than the static one.</summary>
    [Fact]
    public void ADateEditorGivenNoTodayReadsTheInjectedClock()
    {
        using var context = Context();
        context.Services.AddSingleton<TimeProvider>(new FakeTimeProvider(new DateTimeOffset(2026, 10, 5, 12, 0, 0, TimeSpan.Zero)));

        var editor = context.Render<RoadmapMilestoneEditor>();

        Assert.Equal(new DateOnly(2026, 10, 5), editor.Instance.Today);
    }

    [Fact]
    public async Task AddingADateStoresIt()
    {
        Configure("JSdotNet/Backlog");

        using var context = Context();
        var band = context.Render<RoadmapBand>();
        Open(band, "roadmap-band-add-date", "roadmap-milestone-editor");

        await band.InvokeAsync(() => DateEditor(band).OnSave.InvokeAsync(new RoadmapMilestoneSubmission(
            null,
            "Feature freeze",
            new DateOnly(2026, 10, 16),
            MilestoneKind.Freeze,
            ["backlog"],
            IsPlanWide: true)));

        var milestone = Assert.Single((await Planning.GetPlanAsync(TestContext.Current.CancellationToken)).Milestones);

        Assert.Equal("Feature freeze", milestone.Title);
        Assert.Equal(new DateOnly(2026, 10, 16), milestone.On);
        Assert.Equal(MilestoneKind.Freeze, milestone.Kind);
        Assert.Equal(["backlog"], milestone.RepositoryAliases);
        Assert.True(milestone.IsPlanWide);

        Assert.Empty(band.FindAll("[data-testid=\"roadmap-milestone-editor\"]"));
        Assert.Contains("Feature freeze", band.Markup);
    }

    [Fact]
    public async Task OpeningADateEditsThatDate_NotAnItem()
    {
        await Planning.AddItemAsync("Work", new DateOnly(2026, 1, 5), new DateOnly(2026, 1, 9), cancellationToken: TestContext.Current.CancellationToken);
        var release = Assert.IsType<Ok<RoadmapMilestoneDto>>((await Planning.AddMilestoneAsync("1.0", new DateOnly(2026, 3, 31), cancellationToken: TestContext.Current.CancellationToken)).Value).Value;

        using var context = Context();
        var band = Drawn(context);
        await Activate(band, release.Id);

        Assert.Equal(release.Id, DateEditor(band).Milestone?.Id);
        Assert.Empty(band.FindAll("[data-testid=\"roadmap-editor\"]"));
        Assert.Equal(
            "1.0",
            band.WaitForElement("[data-testid=\"roadmap-milestone-editor-title\"] input").GetAttribute("value"));
    }

    [Fact]
    public async Task EditingADateStoresIt_AndKeepsTheSameDate()
    {
        var release = Assert.IsType<Ok<RoadmapMilestoneDto>>((await Planning.AddMilestoneAsync("1.0", new DateOnly(2026, 3, 31), cancellationToken: TestContext.Current.CancellationToken)).Value).Value;

        using var context = Context();
        var band = Drawn(context);
        await Activate(band, release.Id);

        await band.InvokeAsync(() => DateEditor(band).OnSave.InvokeAsync(new RoadmapMilestoneSubmission(
            release.Id,
            "1.1",
            new DateOnly(2026, 4, 30),
            MilestoneKind.Commitment,
            [],
            IsPlanWide: false)));

        var milestone = Assert.Single((await Planning.GetPlanAsync(TestContext.Current.CancellationToken)).Milestones);

        Assert.Equal(release.Id, milestone.Id);
        Assert.Equal("1.1", milestone.Title);
        Assert.Equal(new DateOnly(2026, 4, 30), milestone.On);
        Assert.Equal(MilestoneKind.Commitment, milestone.Kind);
    }

    [Fact]
    public async Task ARefusedDateKeepsTheEditorOpenAndSaysWhy()
    {
        using var context = Context();
        var band = context.Render<RoadmapBand>();
        Open(band, "roadmap-band-add-date", "roadmap-milestone-editor");

        await band.InvokeAsync(() => DateEditor(band).OnSave.InvokeAsync(new RoadmapMilestoneSubmission(
            null, "   ", new DateOnly(2026, 3, 31), MilestoneKind.Release, [], IsPlanWide: false)));

        Assert.NotNull(band.Find("[data-testid=\"roadmap-milestone-editor\"]"));
        Assert.NotNull(band.Find("[data-testid=\"roadmap-milestone-editor-error\"]"));
        Assert.Empty((await Planning.GetPlanAsync(TestContext.Current.CancellationToken)).Milestones);
    }

    [Fact]
    public async Task DeletingADateRemovesIt()
    {
        var release = Assert.IsType<Ok<RoadmapMilestoneDto>>((await Planning.AddMilestoneAsync("1.0", new DateOnly(2026, 3, 31), cancellationToken: TestContext.Current.CancellationToken)).Value).Value;

        using var context = Context();
        var band = Drawn(context);
        await Activate(band, release.Id);

        await band.InvokeAsync(() => DateEditor(band).OnDelete.InvokeAsync(release.Id));

        Assert.Empty((await Planning.GetPlanAsync(TestContext.Current.CancellationToken)).Milestones);
        Assert.Empty(band.FindAll("[data-testid=\"roadmap-milestone-editor\"]"));
    }

    [Fact]
    public async Task APlanWideDateDrawsARuleThroughEveryRow()
    {
        Configure("JSdotNet/Backlog");
        await Planning.AddItemAsync(
            "Work",
            new DateOnly(2026, 1, 5),
            new DateOnly(2026, 1, 9),
            repositoryAliases: ["backlog"], cancellationToken: TestContext.Current.CancellationToken);
        var freeze = Assert.IsType<Ok<RoadmapMilestoneDto>>((await Planning.AddMilestoneAsync(
            "Freeze",
            new DateOnly(2026, 2, 2),
            MilestoneKind.Freeze,
            isPlanWide: true, cancellationToken: TestContext.Current.CancellationToken)).Value).Value;

        using var context = Context();
        var band = Drawn(context);

        Assert.NotNull(band.Find($"[data-testid=\"roadmap-timeline-milestone-rule-{freeze.Id}\"]"));
    }

    [Fact]
    public async Task AnOrdinaryDateDrawsNoRule()
    {
        Configure("JSdotNet/Backlog");
        await Planning.AddItemAsync(
            "Work",
            new DateOnly(2026, 1, 5),
            new DateOnly(2026, 1, 9),
            repositoryAliases: ["backlog"], cancellationToken: TestContext.Current.CancellationToken);
        await Planning.AddMilestoneAsync("1.0", new DateOnly(2026, 2, 2), cancellationToken: TestContext.Current.CancellationToken);

        using var context = Context();
        var band = Drawn(context);

        Assert.Empty(band.FindAll("[class*=\"roadmap-timeline__milestone-rule\"]"));
    }

    [Fact]
    public async Task ARepositorysDateDrawsARuleThroughThatRepositorysBandOnly()
    {
        Configure("JSdotNet/Backlog", "JSdotNet/Website");
        await Planning.AddItemAsync(
            "Work",
            new DateOnly(2026, 1, 5),
            new DateOnly(2026, 1, 9),
            repositoryAliases: ["backlog"], cancellationToken: TestContext.Current.CancellationToken);
        await Planning.AddItemAsync(
            "Site",
            new DateOnly(2026, 1, 5),
            new DateOnly(2026, 1, 9),
            repositoryAliases: ["website"], cancellationToken: TestContext.Current.CancellationToken);
        var target = Assert.IsType<Ok<RoadmapMilestoneDto>>((await Planning.AddMilestoneAsync(
            "Heerlen Target",
            new DateOnly(2026, 2, 2),
            repositoryAliases: ["backlog"], cancellationToken: TestContext.Current.CancellationToken)).Value).Value;

        using var context = Context();
        var band = Drawn(context);

        // Down the band the date was filed under, and not down the whole chart: that is
        // what a plan-wide date is for.
        Assert.NotNull(band.Find($"[data-testid=\"roadmap-timeline-milestone-rule-{target.Id}-backlog\"]"));
        Assert.Empty(band.FindAll($"[data-testid=\"roadmap-timeline-milestone-rule-{target.Id}\"]"));
        Assert.Empty(band.FindAll($"[data-testid=\"roadmap-timeline-milestone-rule-{target.Id}-website\"]"));
    }

    [Fact]
    public async Task ADateWaitsForThingsJustAsWorkDoes()
    {
        var work = Assert.IsType<Ok<RoadmapItemDto>>((await Planning.AddItemAsync("Work", new DateOnly(2026, 1, 5), new DateOnly(2026, 1, 9), cancellationToken: TestContext.Current.CancellationToken)).Value).Value;
        var release = Assert.IsType<Ok<RoadmapMilestoneDto>>((await Planning.AddMilestoneAsync("1.0", new DateOnly(2026, 3, 31), cancellationToken: TestContext.Current.CancellationToken)).Value).Value;

        using var context = Context();
        var band = Drawn(context);
        await Activate(band, release.Id);

        await band.InvokeAsync(() => DateEditor(band).OnDependencyChanged.InvokeAsync(
            new RoadmapDependencyChange(release.Id, work.Id, Added: true)));

        var plan = await Planning.GetPlanAsync(TestContext.Current.CancellationToken);

        Assert.Equal([work.Id], plan.Milestones.Single().DependsOn);
    }

    // --- Band colours ---------------------------------------------------------
    //
    // Nothing here chooses a colour any more. A repository's hue is a fact about the
    // repository and is chosen once in Settings, so what these assert is that the band
    // reads that one answer — and that a plan written before the move does not lose the
    // choice somebody had already made.
    //
    // Whether the hue is drawn is a second question with the same one answer, and the
    // band asks it in the same place. So a test that wants a coloured band says the
    // visualization is on, and the two migration tests below deliberately do not — a
    // choice carried forward from an old plan file has to survive being invisible.

    [Fact]
    public async Task ABandTakesTheColourTheRepositoryWasGivenInSettings()
    {
        Configure("JSdotNet/Backlog");
        Assert.IsType<Ok>(RepositorySettings.SetShowRepositoryColours(true).Value);
        Assert.IsType<Ok>(RepositorySettings.SetRepositoryColour("backlog", 4).Value);

        using var context = Context();
        var band = await PlannedAsync(context);

        Assert.Equal(
            "var(--color-band-4)",
            band.FindComponent<RoadmapTimeline>().Instance.Groups.Single(group => group.Id == "backlog").Color);
    }

    [Fact]
    public async Task ARepositoryNobodyHasColouredStillGetsOne()
    {
        Configure("JSdotNet/Backlog");
        Assert.IsType<Ok>(RepositorySettings.SetShowRepositoryColours(true).Value);

        using var context = Context();
        var band = await PlannedAsync(context);

        // "Nobody chose" is not "no colour": the band is still one project's row and
        // still has to be told from the next one. What it must not be is neutral, which
        // is reserved for the dates band, which is not a repository.
        Assert.Equal(
            "var(--color-band-1)",
            band.FindComponent<RoadmapTimeline>().Instance.Groups.Single(group => group.Id == "backlog").Color);
    }

    [Fact]
    public async Task WithTheVisualizationOffABandTakesNoColourAtAll()
    {
        Configure("JSdotNet/Backlog");
        Assert.IsType<Ok>(RepositorySettings.SetRepositoryColour("backlog", 4).Value);

        using var context = Context();
        var band = await PlannedAsync(context);

        // Null rather than a neutral of the band's own invention: no colour is already
        // how this chart draws a group nobody gave a hue to, so the off state is the
        // presentation the timeline has always had for one.
        Assert.Null(band.FindComponent<RoadmapTimeline>().Instance.Groups
            .Single(group => group.Id == "backlog").Color);
    }

    [Fact]
    public async Task TheVisualizationCanBeTurnedOnWhileTheBandIsOnScreen()
    {
        Configure("JSdotNet/Backlog");
        Assert.IsType<Ok>(RepositorySettings.SetRepositoryColour("backlog", 4).Value);

        using var context = Context();
        var band = await PlannedAsync(context);

        Assert.IsType<Ok>(RepositorySettings.SetShowRepositoryColours(true).Value);

        // The band reads its repositories per load rather than per render, so it only
        // redraws because the store announced the change — which is why the setter
        // raises Changed like every other one.
        band.WaitForAssertion(() => Assert.Equal(
            "var(--color-band-4)",
            band.FindComponent<RoadmapTimeline>().Instance.Groups.Single(group => group.Id == "backlog").Color));
    }

    [Fact]
    public void TheBandOffersNoColourControlOfItsOwn()
    {
        Configure("JSdotNet/Backlog");

        using var context = Context();
        var band = context.Render<RoadmapBand>();

        // One choice, one place. A second editor here would be a second answer to which
        // colour this repository is, and the filter and the entry list would disagree
        // with whichever one was used last.
        Assert.Empty(band.FindAll("[data-testid=\"roadmap-band-colours\"]"));
    }

    [Fact]
    public async Task AColourChosenBeforeTheMoveIsCarriedOntoTheRepository()
    {
        Configure("JSdotNet/Backlog");
        await Planning.AddItemAsync(
            "Work",
            new DateOnly(2026, 1, 5),
            new DateOnly(2026, 1, 9),
            repositoryAliases: ["backlog"], cancellationToken: TestContext.Current.CancellationToken);
        await StoreLegacyBandColourAsync("backlog", 5);

        using var context = Context();
        var band = Drawn(context);

        // Losing it would be the upgrade quietly recolouring somebody's chart.
        band.WaitForAssertion(() => Assert.Equal(
            5,
            RepositorySettings.Current.Find("backlog")!.Colour));
    }

    [Fact]
    public async Task ASettingsChoiceIsNotOverwrittenByTheOldPlanFile()
    {
        Configure("JSdotNet/Backlog");
        await Planning.AddItemAsync(
            "Work",
            new DateOnly(2026, 1, 5),
            new DateOnly(2026, 1, 9),
            repositoryAliases: ["backlog"], cancellationToken: TestContext.Current.CancellationToken);
        await StoreLegacyBandColourAsync("backlog", 5);
        Assert.IsType<Ok>(RepositorySettings.SetRepositoryColour("backlog", 2).Value);

        using var context = Context();
        var band = Drawn(context);

        band.WaitForAssertion(() => Assert.NotNull(
            band.FindComponent<RoadmapTimeline>().Instance.Groups.SingleOrDefault(group => group.Id == "backlog")));

        // The newer answer wins. A file carried forward from before the move is a
        // starting point, never a correction to a choice made since.
        Assert.Equal(2, RepositorySettings.Current.Find("backlog")!.Colour);
    }
}
