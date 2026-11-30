using Backlog.Modules.Work.UI.Roadmap;
using Backlog.SharedKernel.Results;
using Backlog.UI.Components.Roadmap;

using Bunit;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.Work.UI.UnitTests;

/// <summary>
/// Adding, editing and deleting planned work through the dialog, against the real
/// stored plan. The dialog's callbacks are raised directly rather than by typing into
/// every field: what these are about is what the band does with a submission, and the
/// fields themselves are asserted where they are populated.
/// </summary>
public class RoadmapBandEditingTests : RoadmapBandHarness
{
    private static RoadmapEditorSubmission Submission(
        Guid? itemId = null,
        string title = "Planned work",
        int startDay = 6,
        int endDay = 17,
        PlanningPriority priority = PlanningPriority.Medium,
        string[]? repositories = null,
        string? lane = null,
        string? notes = null,
        string? tag = null,
        string[]? knowledge = null) =>
        new(
            itemId,
            title,
            new DateOnly(2026, 4, startDay),
            new DateOnly(2026, 4, endDay),
            priority,
            repositories ?? [],
            lane,
            null,
            notes,
            tag,
            knowledge);

    private static RoadmapItemEditor Editor(IRenderedComponent<RoadmapBand> band) =>
        band.FindComponent<RoadmapItemEditor>().Instance;

    private static async Task Activate(IRenderedComponent<RoadmapBand> band, Guid itemId)
    {
        var timeline = band.FindComponent<RoadmapTimeline>();
        await band.InvokeAsync(() => timeline.Instance.OnBarSelected.InvokeAsync(itemId.ToString()));
    }

    [Fact]
    public void PlanWorkOpensAnEmptyEditor()
    {
        using var context = Context();
        var band = context.Render<RoadmapBand>();

        Open(band, "roadmap-band-add", "roadmap-editor");

        Assert.NotNull(band.Find("[data-testid=\"roadmap-editor\"]"));
        Assert.Equal(string.Empty, band.Find("[data-testid=\"roadmap-editor-title\"] input").GetAttribute("value"));
        Assert.Null(Editor(band).Item);
    }

    [Fact]
    public void ThereIsNoDialogUntilSomethingAsksForOne()
    {
        using var context = Context();

        var band = context.Render<RoadmapBand>();

        Assert.Empty(band.FindAll("[data-testid=\"roadmap-editor\"]"));
    }

    [Fact]
    public async Task AddingFromTheEditorStoresIt()
    {
        Configure("JSdotNet/Backlog");

        using var context = Context();
        var band = context.Render<RoadmapBand>();
        Open(band, "roadmap-band-add", "roadmap-editor");

        await band.InvokeAsync(() => Editor(band).OnSave.InvokeAsync(Submission(
            title: "Typed into the dialog",
            priority: PlanningPriority.High,
            repositories: ["backlog"],
            lane: "platform",
            notes: "A note",
            tag: "sync",
            knowledge: [".domain/tasks/domain.md#aggregate-backlog-entry"])));

        var item = Assert.Single((await Planning.GetPlanAsync(TestContext.Current.CancellationToken)).Items);

        Assert.Equal("Typed into the dialog", item.Title);
        Assert.Equal(new DateOnly(2026, 4, 6), item.Start);
        Assert.Equal(new DateOnly(2026, 4, 17), item.End);
        Assert.Equal(PlanningPriority.High, item.Priority);
        Assert.Equal(["backlog"], item.RepositoryAliases);
        Assert.Equal("platform", item.Lane);
        Assert.Equal("A note", item.Notes);
        Assert.Equal("sync", item.Tag);
        Assert.Equal([".domain/tasks/domain.md#aggregate-backlog-entry"], item.Knowledge);

        // Accepted, so the dialog is gone and the new work is on the chart.
        Assert.Empty(band.FindAll("[data-testid=\"roadmap-editor\"]"));
        Assert.Contains("Typed into the dialog", band.Markup);
    }

    [Fact]
    public async Task SavingNewWorkWithNoRepositoryPicked_StoresItUnderNoRepository()
    {
        // A project not started yet has no repository to pick. Leaving the picker empty
        // is an answer, not an omission: the work is saved and drawn in the
        // no-repository band.
        Configure("JSdotNet/Backlog");

        using var context = Context();
        var band = context.Render<RoadmapBand>();
        Open(band, "roadmap-band-add", "roadmap-editor");

        band.Find("[data-testid=\"roadmap-editor-title\"] input").Input("Not started yet");
        band.Find("[data-testid=\"roadmap-editor-save\"]").Click();

        band.WaitForAssertion(() => Assert.Empty(band.FindAll("[data-testid=\"roadmap-editor\"]")));
        var item = Assert.Single((await Planning.GetPlanAsync(TestContext.Current.CancellationToken)).Items);
        Assert.Equal("Not started yet", item.Title);
        Assert.Empty(item.RepositoryAliases);
        band.WaitForAssertion(() => Assert.StartsWith(
            $"{RoadmapPlanView.NoRepositoryGroupId}::",
            Assert.Single(band.FindComponent<RoadmapTimeline>().Instance.Bars).RowId,
            StringComparison.Ordinal));
    }

    [Fact]
    public void ThePickerCarriesNoPlaceholder_BecauseLeavingItEmptyIsAnAnswer()
    {
        Configure("JSdotNet/Backlog");

        using var context = Context();
        var band = context.Render<RoadmapBand>();
        Open(band, "roadmap-band-add", "roadmap-editor");

        Assert.Null(band.Find("[data-testid=\"roadmap-editor-repositories\"] input").GetAttribute("placeholder"));
    }

    [Fact]
    public async Task SavingNewWorkWithNoRepositoryConfigured_StoresItUnderNoRepository()
    {
        using var context = Context();
        var band = context.Render<RoadmapBand>();
        Open(band, "roadmap-band-add", "roadmap-editor");

        band.Find("[data-testid=\"roadmap-editor-title\"] input").Input("Not started yet");
        band.Find("[data-testid=\"roadmap-editor-save\"]").Click();

        band.WaitForAssertion(() => Assert.Empty(band.FindAll("[data-testid=\"roadmap-editor\"]")));
        var item = Assert.Single((await Planning.GetPlanAsync(TestContext.Current.CancellationToken)).Items);
        Assert.Empty(item.RepositoryAliases);
        band.WaitForAssertion(() => Assert.Contains("Not started yet", band.Markup));
    }

    [Fact]
    public async Task AddingWithNoTag_DerivesOneFromTheTitle()
    {
        using var context = Context();
        var band = context.Render<RoadmapBand>();
        Open(band, "roadmap-band-add", "roadmap-editor");

        await band.InvokeAsync(() => Editor(band).OnSave.InvokeAsync(Submission(title: "Extract the sync service")));

        var item = Assert.Single((await Planning.GetPlanAsync(TestContext.Current.CancellationToken)).Items);
        Assert.Equal("extract-the-sync-service", item.Tag);
    }

    [Fact]
    public async Task TheEditorRoundTripsTagAndKnowledgeOnAnExistingItem()
    {
        Configure("JSdotNet/Backlog");
        var added = Assert.IsType<Ok<RoadmapItemDto>>((await Planning.AddItemAsync(
            "Before",
            new DateOnly(2026, 1, 5),
            new DateOnly(2026, 1, 9),
            repositoryAliases: ["backlog"],
            tag: "original",
            knowledgeRefs: ["a.md"], cancellationToken: TestContext.Current.CancellationToken)).Value).Value;

        using var context = Context();
        var band = Drawn(context);
        await Activate(band, added.Id);

        // The editor loaded the stored tag and knowledge, and hands them back on save.
        Assert.Equal("original", Editor(band).Item?.Tag);
        Assert.Equal(["a.md"], Editor(band).Item?.Knowledge);

        await band.InvokeAsync(() => Editor(band).OnSave.InvokeAsync(Submission(
            itemId: added.Id,
            title: "After",
            repositories: ["backlog"],
            tag: "retagged",
            knowledge: ["a.md", "b.md#section"])));

        var item = Assert.Single((await Planning.GetPlanAsync(TestContext.Current.CancellationToken)).Items);

        Assert.Equal(added.Id, item.Id);
        Assert.Equal("retagged", item.Tag);
        Assert.Equal(["a.md", "b.md#section"], item.Knowledge);
    }

    [Fact]
    public async Task OpeningABarEditsThatItem()
    {
        Configure("JSdotNet/Backlog");
        var added = Assert.IsType<Ok<RoadmapItemDto>>((await Planning.AddItemAsync("Already planned", new DateOnly(2026, 1, 5), new DateOnly(2026, 1, 9), repositoryAliases: ["backlog"], cancellationToken: TestContext.Current.CancellationToken)).Value).Value;

        using var context = Context();
        var band = Drawn(context);
        await Activate(band, added.Id);

        Assert.Equal(added.Id, Editor(band).Item?.Id);
        Assert.Equal(
            "Already planned",
            band.WaitForElement("[data-testid=\"roadmap-editor-title\"] input").GetAttribute("value"));
    }

    [Fact]
    public async Task EditingFromTheEditorStoresIt_AndKeepsTheSameItem()
    {
        Configure("JSdotNet/Backlog");
        var added = Assert.IsType<Ok<RoadmapItemDto>>((await Planning.AddItemAsync("Before", new DateOnly(2026, 1, 5), new DateOnly(2026, 1, 9), repositoryAliases: ["backlog"], cancellationToken: TestContext.Current.CancellationToken)).Value).Value;

        using var context = Context();
        var band = Drawn(context);
        await Activate(band, added.Id);

        await band.InvokeAsync(() => Editor(band).OnSave.InvokeAsync(Submission(
            itemId: added.Id,
            title: "After",
            priority: PlanningPriority.Critical,
            repositories: ["backlog"])));

        var item = Assert.Single((await Planning.GetPlanAsync(TestContext.Current.CancellationToken)).Items);

        Assert.Equal(added.Id, item.Id);
        Assert.Equal("After", item.Title);
        Assert.Equal(new DateOnly(2026, 4, 6), item.Start);
        Assert.Equal(PlanningPriority.Critical, item.Priority);
    }

    [Fact]
    public async Task ARefusedSaveKeepsTheEditorOpenAndSaysWhy()
    {
        using var context = Context();
        var band = context.Render<RoadmapBand>();
        Open(band, "roadmap-band-add", "roadmap-editor");

        // A window that ends before it starts. The dialog's own check catches this
        // first in normal use; going straight to the callback proves the band does not
        // rely on that, and shows the module's refusal reaching the dialog.
        await band.InvokeAsync(() => Editor(band).OnSave.InvokeAsync(
            Submission(title: "Backwards", startDay: 17, endDay: 6)));

        Assert.NotNull(band.Find("[data-testid=\"roadmap-editor\"]"));
        Assert.NotNull(band.Find("[data-testid=\"roadmap-editor-error\"]"));
        Assert.Empty((await Planning.GetPlanAsync(TestContext.Current.CancellationToken)).Items);
    }

    [Fact]
    public async Task DeletingFromTheEditorRemovesIt()
    {
        Configure("JSdotNet/Backlog");
        var added = Assert.IsType<Ok<RoadmapItemDto>>((await Planning.AddItemAsync("Doomed", new DateOnly(2026, 1, 5), new DateOnly(2026, 1, 9), repositoryAliases: ["backlog"], cancellationToken: TestContext.Current.CancellationToken)).Value).Value;

        using var context = Context();
        var band = Drawn(context);
        await Activate(band, added.Id);

        await band.InvokeAsync(() => Editor(band).OnDelete.InvokeAsync(added.Id));

        Assert.Empty((await Planning.GetPlanAsync(TestContext.Current.CancellationToken)).Items);
        Assert.Empty(band.FindAll("[data-testid=\"roadmap-editor\"]"));
        Assert.NotNull(band.Find("[data-testid=\"roadmap-band-empty-state\"]"));
    }

    [Fact]
    public async Task ADependencyAddedInTheEditorIsStored()
    {
        Configure("JSdotNet/Backlog");
        var design = Assert.IsType<Ok<RoadmapItemDto>>((await Planning.AddItemAsync("Design", new DateOnly(2026, 1, 5), new DateOnly(2026, 1, 9), repositoryAliases: ["backlog"], cancellationToken: TestContext.Current.CancellationToken)).Value).Value;
        var build = Assert.IsType<Ok<RoadmapItemDto>>((await Planning.AddItemAsync("Build", new DateOnly(2026, 1, 12), new DateOnly(2026, 1, 16), repositoryAliases: ["backlog"], cancellationToken: TestContext.Current.CancellationToken)).Value).Value;

        using var context = Context();
        var band = Drawn(context);
        await Activate(band, build.Id);

        await band.InvokeAsync(() => Editor(band).OnDependencyChanged.InvokeAsync(
            new RoadmapDependencyChange(build.Id, design.Id, Added: true)));

        var plan = await Planning.GetPlanAsync(TestContext.Current.CancellationToken);

        Assert.Equal([design.Id], plan.Items.Single(item => item.Id == build.Id).DependsOn);
    }

    [Fact]
    public async Task ADependencyTakenAwayInTheEditorIsRemoved()
    {
        Configure("JSdotNet/Backlog");
        var design = Assert.IsType<Ok<RoadmapItemDto>>((await Planning.AddItemAsync("Design", new DateOnly(2026, 1, 5), new DateOnly(2026, 1, 9), repositoryAliases: ["backlog"], cancellationToken: TestContext.Current.CancellationToken)).Value).Value;
        var build = Assert.IsType<Ok<RoadmapItemDto>>((await Planning.AddItemAsync("Build", new DateOnly(2026, 1, 12), new DateOnly(2026, 1, 16), repositoryAliases: ["backlog"], cancellationToken: TestContext.Current.CancellationToken)).Value).Value;
        Assert.IsNotType<Error>((await Planning.AddDependencyAsync(build.Id, design.Id, TestContext.Current.CancellationToken)).Value);

        using var context = Context();
        var band = Drawn(context);
        await Activate(band, build.Id);

        await band.InvokeAsync(() => Editor(band).OnDependencyChanged.InvokeAsync(
            new RoadmapDependencyChange(build.Id, design.Id, Added: false)));

        var plan = await Planning.GetPlanAsync(TestContext.Current.CancellationToken);

        Assert.Empty(plan.Items.Single(item => item.Id == build.Id).DependsOn);
    }

    [Fact]
    public async Task ADependencyThatWouldCloseACycleIsRefusedAndExplained()
    {
        Configure("JSdotNet/Backlog");
        var design = Assert.IsType<Ok<RoadmapItemDto>>((await Planning.AddItemAsync("Design", new DateOnly(2026, 1, 5), new DateOnly(2026, 1, 9), repositoryAliases: ["backlog"], cancellationToken: TestContext.Current.CancellationToken)).Value).Value;
        var build = Assert.IsType<Ok<RoadmapItemDto>>((await Planning.AddItemAsync("Build", new DateOnly(2026, 1, 12), new DateOnly(2026, 1, 16), repositoryAliases: ["backlog"], cancellationToken: TestContext.Current.CancellationToken)).Value).Value;
        Assert.IsNotType<Error>((await Planning.AddDependencyAsync(build.Id, design.Id, TestContext.Current.CancellationToken)).Value);

        using var context = Context();
        var band = Drawn(context);
        await Activate(band, design.Id);

        await band.InvokeAsync(() => Editor(band).OnDependencyChanged.InvokeAsync(
            new RoadmapDependencyChange(design.Id, build.Id, Added: true)));

        // Reported in the dialog, and the stored plan is untouched.
        Assert.NotNull(band.Find("[data-testid=\"roadmap-editor-error\"]"));

        var plan = await Planning.GetPlanAsync(TestContext.Current.CancellationToken);
        Assert.Empty(plan.Items.Single(item => item.Id == design.Id).DependsOn);
    }

    [Fact]
    public async Task AnItemIsNeverOfferedAsItsOwnDependency()
    {
        Configure("JSdotNet/Backlog");
        var first = Assert.IsType<Ok<RoadmapItemDto>>((await Planning.AddItemAsync("First", new DateOnly(2026, 1, 5), new DateOnly(2026, 1, 9), repositoryAliases: ["backlog"], cancellationToken: TestContext.Current.CancellationToken)).Value).Value;
        await Planning.AddItemAsync("Second", new DateOnly(2026, 1, 12), new DateOnly(2026, 1, 16), repositoryAliases: ["backlog"], cancellationToken: TestContext.Current.CancellationToken);

        using var context = Context();
        var band = Drawn(context);
        await Activate(band, first.Id);

        var options = Editor(band).DependencyOptions;

        Assert.DoesNotContain(first.Id.ToString(), options.Select(option => option.Value));
        Assert.Contains("Second", options.Select(option => option.Label));
    }

    [Fact]
    public async Task AMilestoneCanBeWaitedFor_SoItIsOfferedToo()
    {
        Configure("JSdotNet/Backlog");
        var work = Assert.IsType<Ok<RoadmapItemDto>>((await Planning.AddItemAsync("Work", new DateOnly(2026, 1, 5), new DateOnly(2026, 1, 9), repositoryAliases: ["backlog"], cancellationToken: TestContext.Current.CancellationToken)).Value).Value;
        await Planning.AddMilestoneAsync("Code freeze", new DateOnly(2026, 2, 2), MilestoneKind.Freeze, cancellationToken: TestContext.Current.CancellationToken);

        using var context = Context();
        var band = Drawn(context);
        await Activate(band, work.Id);

        Assert.Contains("Code freeze", Editor(band).DependencyOptions.Select(option => option.Label));
    }

    [Fact]
    public async Task OpeningAMilestoneSelectsItWithoutOpeningAnItemEditor()
    {
        Configure("JSdotNet/Backlog");
        await Planning.AddItemAsync("Work", new DateOnly(2026, 1, 5), new DateOnly(2026, 1, 9), repositoryAliases: ["backlog"], cancellationToken: TestContext.Current.CancellationToken);
        var release = Assert.IsType<Ok<RoadmapMilestoneDto>>((await Planning.AddMilestoneAsync("1.0", new DateOnly(2026, 2, 2), cancellationToken: TestContext.Current.CancellationToken)).Value).Value;

        using var context = Context();
        var band = Drawn(context);

        // A milestone has no editor of its own yet. Showing the item dialog for one
        // would offer a start date, an end date and a lane for something that has none.
        await Activate(band, release.Id);

        Assert.Empty(band.FindAll("[data-testid=\"roadmap-editor\"]"));
    }

    [Fact]
    public async Task TheEditorOffersTheConfiguredRepositories()
    {
        Configure("JSdotNet/Backlog", "fincent = JSdotNet/Fincent");
        var added = Assert.IsType<Ok<RoadmapItemDto>>((await Planning.AddItemAsync("Work", new DateOnly(2026, 1, 5), new DateOnly(2026, 1, 9), repositoryAliases: ["backlog"], cancellationToken: TestContext.Current.CancellationToken)).Value).Value;

        using var context = Context();
        var band = Drawn(context);
        await Activate(band, added.Id);

        Assert.Equal(
            ["backlog", "fincent"],
            Editor(band).Repositories.Select(repository => repository.Alias));
    }

    /// <summary>
    /// Space picks a bar up; it does not open it. The bar is a real button, so a Space
    /// the browser is left to handle also becomes a click on keyup, and that click
    /// used to open the editor on top of the grab and take the keyboard away from it.
    /// The keydown and the click are raised in the order the browser raises them.
    /// </summary>
    [Fact]
    public async Task SpaceGrabsABarWithoutOpeningTheEditor()
    {
        using var context = Context();
        var band = await PlannedAsync(context);

        var bar = band.Find(".roadmap-bar__body");
        bar.KeyDown(new Microsoft.AspNetCore.Components.Web.KeyboardEventArgs { Key = " " });
        band.Find(".roadmap-bar__body").Click();

        band.WaitForAssertion(() => Assert.NotNull(band.Find(".roadmap-bar--grabbed")));
        Assert.Empty(band.FindAll("[data-testid=\"roadmap-editor\"]"));
    }

    [Fact]
    public async Task ClickingALooseBarStillOpensTheEditor()
    {
        using var context = Context();
        var band = await PlannedAsync(context);

        band.Find(".roadmap-bar__body").Click();

        band.WaitForElement("[data-testid=\"roadmap-editor\"]");
    }

    // --- Open in Tasks ------------------------------------------------------------

    private const string OpenInTasks = "[data-testid=\"roadmap-editor-open-tasks\"]";

    [Fact]
    public async Task OpenInTasksIsOfferedForAnExistingItemWithATag_WhenTheShellCanOpenIt()
    {
        Configure("JSdotNet/Backlog");
        var added = Assert.IsType<Ok<RoadmapItemDto>>((await Planning.AddItemAsync("Work", new DateOnly(2026, 1, 5), new DateOnly(2026, 1, 9), repositoryAliases: ["backlog"], cancellationToken: TestContext.Current.CancellationToken)).Value).Value;
        Assert.False(string.IsNullOrEmpty(added.Tag));
        await CarriedByATaskAsync(added.Tag);

        using var context = Context();
        var band = context.Render<RoadmapBand>(parameters => parameters
            .Add(component => component.OnOpenTasks, (RoadmapTasksRequest _) => { }));
        band.WaitForElement("[data-testid=\"roadmap-timeline\"]");

        await Activate(band, added.Id);

        var button = band.WaitForElement(OpenInTasks);
        Assert.Equal("Open in Tasks", button.TextContent.Trim());
    }

    /// <summary>Nothing to go to when the host has no task list to open it in.</summary>
    [Fact]
    public async Task OpenInTasksIsNotOffered_WhenNothingAnswersIt()
    {
        Configure("JSdotNet/Backlog");
        var added = Assert.IsType<Ok<RoadmapItemDto>>((await Planning.AddItemAsync("Work", new DateOnly(2026, 1, 5), new DateOnly(2026, 1, 9), repositoryAliases: ["backlog"], cancellationToken: TestContext.Current.CancellationToken)).Value).Value;

        using var context = Context();
        var band = Drawn(context);

        await Activate(band, added.Id);

        band.WaitForElement("[data-testid=\"roadmap-editor\"]");
        Assert.Empty(band.FindAll(OpenInTasks));
    }

    [Fact]
    public void OpenInTasksIsNotOfferedForNewWork()
    {
        using var context = Context();
        var band = context.Render<RoadmapBand>(parameters => parameters
            .Add(component => component.OnOpenTasks, (RoadmapTasksRequest _) => { }));

        Open(band, "roadmap-band-add", "roadmap-editor");

        Assert.Empty(band.FindAll(OpenInTasks));
    }

    /// <summary>An item with no tag carries no plan a task could be filed under, so there
    /// is nothing to filter the list by. Rendered on its own, because the plan derives a
    /// tag for every item it stores.</summary>
    [Fact]
    public void OpenInTasksIsNotOfferedForAnItemWithNoTag()
    {
        using var context = Context();
        var item = new RoadmapItemDto(
            Guid.NewGuid(), "Work", new DateOnly(2026, 1, 5), new DateOnly(2026, 1, 9),
            PlanningPriority.Medium, [], Lane: null, TaskId: null, DependsOn: [], Tag: "");

        var editor = context.Render<RoadmapItemEditor>(parameters => parameters
            .Add(component => component.Open, true)
            .Add(component => component.Item, item)
            .Add(component => component.CanOpenTasks, true));

        Assert.Empty(editor.FindAll(OpenInTasks));
    }

    /// <summary>An editor its host passes no Today takes the date the injected clock
    /// says (app-defaults ADR 0005), not the machine's.</summary>
    [Fact]
    public void AnItemEditorGivenNoTodayReadsTheInjectedClock()
    {
        using var context = Context();
        context.Services.AddSingleton<TimeProvider>(new FakeTimeProvider(new DateTimeOffset(2026, 10, 5, 12, 0, 0, TimeSpan.Zero)));

        var editor = context.Render<RoadmapItemEditor>(parameters => parameters
            .Add(component => component.Open, true));

        Assert.Equal(new DateOnly(2026, 10, 5), editor.Instance.Today);
    }

    /// <summary>What the item gathered when a task carries it.</summary>
    private static readonly RoadmapItemRollupDto Carried =
        new([new RoadmapGatheredLink("step", "Step", 1, RollupOrigin.Tag, RoadmapProgress.Ready)], []);

    /// <summary>Work no task carries has nothing to show in Tasks, so it is not offered —
    /// Complete is, instead.</summary>
    [Fact]
    public void OpenInTasksIsNotOfferedForAnItemNoTaskCarries()
    {
        using var context = Context();
        var item = new RoadmapItemDto(
            Guid.NewGuid(), "Work", new DateOnly(2026, 1, 5), new DateOnly(2026, 1, 9),
            PlanningPriority.Medium, [], Lane: null, TaskId: null, DependsOn: [], Tag: "work");

        var editor = context.Render<RoadmapItemEditor>(parameters => parameters
            .Add(component => component.Open, true)
            .Add(component => component.Item, item)
            .Add(component => component.Rollup, RoadmapItemRollupDto.Empty)
            .Add(component => component.CanOpenTasks, true)
            .Add(component => component.OnComplete, (Guid _) => { }));

        Assert.Empty(editor.FindAll(OpenInTasks));
        Assert.Equal("Complete", editor.Find(Complete).TextContent.Trim());
    }

    [Fact]
    public void OpenInTasksRaisesTheItemsId()
    {
        using var context = Context();
        var item = new RoadmapItemDto(
            Guid.NewGuid(), "Work", new DateOnly(2026, 1, 5), new DateOnly(2026, 1, 9),
            PlanningPriority.Medium, [], Lane: null, TaskId: null, DependsOn: [], Tag: "work");
        Guid? raised = null;

        var editor = context.Render<RoadmapItemEditor>(parameters => parameters
            .Add(component => component.Open, true)
            .Add(component => component.Item, item)
            .Add(component => component.Rollup, Carried)
            .Add(component => component.CanOpenTasks, true)
            .Add(component => component.OnOpenTasks, (Guid id) => raised = id));

        editor.Find(OpenInTasks).Click();

        Assert.Equal(item.Id, raised);
    }

    /// <summary>Going to the task list closes the dialog, so with an edit not yet saved
    /// the button waits — disabled, and saying why — rather than throwing the edit away.
    /// Putting the field back as it was enables it again.</summary>
    [Fact]
    public void OpenInTasksWaitsWhileTheEditorHoldsAnUnsavedChange()
    {
        using var context = Context();
        var item = new RoadmapItemDto(
            Guid.NewGuid(), "Work", new DateOnly(2026, 1, 5), new DateOnly(2026, 1, 9),
            PlanningPriority.Medium, [], Lane: null, TaskId: null, DependsOn: [], Tag: "work");
        var raised = 0;

        var editor = context.Render<RoadmapItemEditor>(parameters => parameters
            .Add(component => component.Open, true)
            .Add(component => component.Item, item)
            .Add(component => component.Rollup, Carried)
            .Add(component => component.CanOpenTasks, true)
            .Add(component => component.OnOpenTasks, (Guid _) => raised++));

        Assert.False(editor.Find(OpenInTasks).HasAttribute("disabled"));

        editor.Find("[data-testid=\"roadmap-editor-title\"] input").Input("Work, renamed");

        editor.WaitForAssertion(() =>
        {
            var button = editor.Find(OpenInTasks);
            Assert.True(button.HasAttribute("disabled"));
            Assert.Equal("Save or cancel your changes first", button.GetAttribute("title"));

            // A disabled button leaves the tab order and a title is not announced
            // reliably, so the reason is also text the button is described by.
            var describedBy = button.GetAttribute("aria-describedby");
            Assert.False(string.IsNullOrEmpty(describedBy));
            var reason = editor.Find($"#{describedBy}");
            Assert.Equal("Save or cancel your changes first", reason.TextContent.Trim());
            Assert.Equal("roadmap-editor-open-tasks-reason", reason.GetAttribute("data-testid"));
        });

        editor.Find("[data-testid=\"roadmap-editor-title\"] input").Input("Work");

        editor.WaitForAssertion(() =>
        {
            var button = editor.Find(OpenInTasks);
            Assert.False(button.HasAttribute("disabled"));
            Assert.Null(button.GetAttribute("title"));
            Assert.Null(button.GetAttribute("aria-describedby"));
            Assert.Empty(editor.FindAll("[data-testid=\"roadmap-editor-open-tasks-reason\"]"));
        });

        editor.Find(OpenInTasks).Click();
        Assert.Equal(1, raised);
    }

    // --- Complete and Reopen ----------------------------------------------------

    private const string Complete = "[data-testid=\"roadmap-editor-complete\"]";

    private const string Reopen = "[data-testid=\"roadmap-editor-reopen\"]";

    private static RoadmapItemDto Stored(DateOnly? completedOn = null) => new(
        Guid.NewGuid(), "Work", new DateOnly(2026, 1, 5), new DateOnly(2026, 1, 9),
        PlanningPriority.Medium, [], Lane: null, TaskId: null, DependsOn: [], Tag: "work", CompletedOn: completedOn);

    private static IRenderedComponent<RoadmapItemEditor> Editing(
        BunitContext context,
        RoadmapItemDto item,
        RoadmapItemRollupDto rollup,
        Action<Guid>? complete = null,
        Action<Guid>? reopen = null) =>
        context.Render<RoadmapItemEditor>(parameters => parameters
            .Add(component => component.Open, true)
            .Add(component => component.Item, item)
            .Add(component => component.Rollup, rollup)
            .Add(component => component.CanOpenTasks, true)
            .Add(component => component.OnComplete, complete ?? (_ => { }))
            .Add(component => component.OnReopen, reopen ?? (_ => { })));

    [Fact]
    public void CompleteRaisesTheItemsId_ForWorkNoTaskCarries()
    {
        using var context = Context();
        var item = Stored();
        Guid? raised = null;

        var editor = Editing(context, item, RoadmapItemRollupDto.Empty, complete: id => raised = id);
        editor.Find(Complete).Click();

        editor.WaitForAssertion(() => Assert.Equal(item.Id, raised));
        Assert.Empty(editor.FindAll(Reopen));
    }

    [Fact]
    public void ReopenIsOfferedInsteadOfComplete_OnceTheWorkWasCompleted()
    {
        using var context = Context();
        var item = Stored(new DateOnly(2026, 1, 8));
        Guid? raised = null;

        var editor = Editing(context, item, RoadmapItemRollupDto.Empty, reopen: id => raised = id);

        Assert.Empty(editor.FindAll(Complete));
        editor.Find(Reopen).Click();

        editor.WaitForAssertion(() => Assert.Equal(item.Id, raised));
    }

    /// <summary>Tasks carry it, so their progress decides: neither is offered, whatever day
    /// was set by hand before they arrived.</summary>
    [Fact]
    public void NeitherIsOffered_WhileTasksCarryTheItem()
    {
        using var context = Context();

        var editor = Editing(context, Stored(new DateOnly(2026, 1, 8)), Carried);

        Assert.Empty(editor.FindAll(Complete));
        Assert.Empty(editor.FindAll(Reopen));
        Assert.NotEmpty(editor.FindAll(OpenInTasks));
    }

    /// <summary>From the press until the band answers, Complete is busy — a spinner, still
    /// in the tab order — Save and Delete say they are unavailable, and a second press of
    /// Complete is dropped rather than completing twice.</summary>
    [Fact]
    public async Task CompleteIsBusyUntilTheBandAnswers_AndASecondPressIsDropped()
    {
        using var context = Context();
        var answered = new TaskCompletionSource();
        var raised = 0;

        var editor = context.Render<RoadmapItemEditor>(parameters => parameters
            .Add(component => component.Open, true)
            .Add(component => component.Item, Stored())
            .Add(component => component.Rollup, RoadmapItemRollupDto.Empty)
            .Add(component => component.OnDelete, (Guid _) => { })
            .Add(component => component.OnComplete, async (Guid _) =>
            {
                raised++;
                await answered.Task;
            }));

        editor.Find(Complete).Click();

        editor.WaitForAssertion(() =>
        {
            var complete = editor.Find(Complete);
            Assert.Equal("true", complete.GetAttribute("aria-busy"));
            Assert.False(complete.HasAttribute("disabled"));
            Assert.NotNull(complete.QuerySelector(".spinner__ring"));
            Assert.Equal("true", editor.Find("[data-testid=\"roadmap-editor-save\"]").GetAttribute("aria-disabled"));
            Assert.Equal("true", editor.Find("[data-testid=\"roadmap-editor-delete\"]").GetAttribute("aria-disabled"));
        });

        editor.Find(Complete).Click();
        Assert.Equal(1, raised);

        answered.SetResult();
        await editor.InvokeAsync(() => { });

        editor.WaitForAssertion(() => Assert.Null(editor.Find(Complete).GetAttribute("aria-busy")));
        Assert.Equal(1, raised);
    }

    [Fact]
    public void CompleteIsNotOfferedForNewWork()
    {
        using var context = Context();
        var editor = context.Render<RoadmapItemEditor>(parameters => parameters
            .Add(component => component.Open, true)
            .Add(component => component.OnComplete, (Guid _) => { }));

        Assert.Empty(editor.FindAll(Complete));
    }

    [Fact]
    public void CompleteWaitsWhileTheEditorHoldsAnUnsavedChange()
    {
        using var context = Context();
        var raised = 0;

        var editor = Editing(context, Stored(), RoadmapItemRollupDto.Empty, complete: _ => raised++);
        editor.Find("[data-testid=\"roadmap-editor-title\"] input").Input("Work, renamed");

        editor.WaitForAssertion(() =>
        {
            var button = editor.Find(Complete);
            Assert.True(button.HasAttribute("disabled"));
            var reason = editor.Find($"#{button.GetAttribute("aria-describedby")}");
            Assert.Equal("Save or cancel your changes first", reason.TextContent.Trim());
        });

        Assert.Equal(0, raised);
    }

    /// <summary>Over the real plan: Complete stores today as the day, closes the dialog,
    /// and the bar is redrawn done and offers nothing more.</summary>
    [Fact]
    public async Task CompletingFromTheEditor_StoresTheDay_AndDrawsTheBarDone()
    {
        Configure("JSdotNet/Backlog");
        var added = Assert.IsType<Ok<RoadmapItemDto>>((await Planning.AddItemAsync("Work", new DateOnly(2026, 9, 1), new DateOnly(2026, 9, 5), repositoryAliases: ["backlog"], cancellationToken: TestContext.Current.CancellationToken)).Value).Value;

        using var context = Context();
        var band = context.Render<RoadmapBand>(parameters => parameters.Add(component => component.Today, PaceToday));
        band.WaitForElement("[data-testid=\"roadmap-timeline\"]");

        await Activate(band, added.Id);
        band.WaitForElement(Complete).Click();

        band.WaitForAssertion(() =>
        {
            Assert.Empty(band.FindAll("[data-testid=\"roadmap-editor\"]"));
            var bar = Assert.Single(band.FindComponent<RoadmapTimeline>().Instance.Bars);
            Assert.True(bar.Done);
            Assert.False(bar.Overdue);
            Assert.Null(bar.Action);
        });

        var stored = Assert.Single((await Planning.GetPlanAsync(TestContext.Current.CancellationToken)).Items);
        Assert.Equal(PaceToday, stored.CompletedOn);
    }

    [Fact]
    public async Task ReopeningFromTheEditor_ClearsTheDay()
    {
        Configure("JSdotNet/Backlog");
        var added = Assert.IsType<Ok<RoadmapItemDto>>((await Planning.AddItemAsync("Work", new DateOnly(2026, 9, 1), new DateOnly(2026, 9, 5), repositoryAliases: ["backlog"], cancellationToken: TestContext.Current.CancellationToken)).Value).Value;
        Assert.IsNotType<Error>((await Planning.CompleteItemAsync(added.Id, new DateOnly(2026, 9, 4), TestContext.Current.CancellationToken)).Value);

        using var context = Context();
        var band = context.Render<RoadmapBand>(parameters => parameters.Add(component => component.Today, PaceToday));
        band.WaitForElement("[data-testid=\"roadmap-timeline\"]");

        await Activate(band, added.Id);
        band.WaitForElement(Reopen).Click();

        band.WaitForAssertion(() => Assert.Empty(band.FindAll("[data-testid=\"roadmap-editor\"]")));
        Assert.Null(Assert.Single((await Planning.GetPlanAsync(TestContext.Current.CancellationToken)).Items).CompletedOn);
    }
}
