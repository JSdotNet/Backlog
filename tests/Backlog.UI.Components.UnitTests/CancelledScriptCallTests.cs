using Backlog.UI.Components.Goals;

namespace Backlog.UI.Components.UnitTests;

/// <summary>
/// A page that reloads while a component closes cancels the script call the component is
/// making. The call then ends as a failed one does: quietly, with the rest of the work done.
/// </summary>
/// <remarks>Each component is disposed directly, because <c>DisposeComponentsAsync</c> does
/// not surface a cancelled disposal.</remarks>
public sealed class CancelledScriptCallTests : IDisposable
{
    private readonly BunitContext _context = new();

    public CancelledScriptCallTests() => _context.JSInterop.Mode = JSRuntimeMode.Loose;

    public void Dispose() => _context.Dispose();

    [Theory]
    [InlineData(nameof(DemoView), "backlogDemos.dispose")]
    [InlineData(nameof(DiagramView), "backlogDiagrams.dispose")]
    [InlineData(nameof(GraphAtlas), "backlogDiagrams.dispose")]
    [InlineData(nameof(GraphExplorer), "backlogDiagrams.dispose")]
    [InlineData(nameof(GraphView), "backlogDiagrams.dispose")]
    [InlineData(nameof(TileMap), "backlogTileMap.dispose")]
    [InlineData(nameof(GoalsBoard), "backlogListReorder.unregister")]
    [InlineData(nameof(AudioPlayer), "backlogAudio.release")]
    [InlineData(nameof(SplitPane), "backlogPaneResizer.dispose")]
    [InlineData(nameof(MarkdownLiveEditor), "backlogMarkdownLive.unwatch")]
    [InlineData(nameof(MarkdownEditor), "backlogMarkdownEditor.unwatch")]
    [InlineData(nameof(DetailSheet), "backlogReleaseFocusTrap")]
    [InlineData(nameof(PopoverButton), "backlogPopoverOutside.unwatch")]
    [InlineData(nameof(RoadmapTimeline), "backlogRoadmapTimeline.dispose")]
    [InlineData(nameof(TaskBoard), "taskListDrag.unregister")]
    [InlineData(nameof(TaskListView), "taskListDrag.unregister")]
    public async Task A_cancelled_teardown_call_ends_the_disposal_quietly(string component, string teardown)
    {
        Cancel(teardown);

        await Render(component).DisposeAsync();

        Assert.Single(_context.JSInterop.Invocations[teardown]);
    }

    /// <summary>The reference handed to the script is the teardown step after the call; a
    /// disposed one refuses to give its component.</summary>
    [Theory]
    [InlineData(nameof(DemoView), "backlogDemos.load", "backlogDemos.dispose")]
    [InlineData(nameof(GraphAtlas), "backlogGraphAtlas.render", "backlogDiagrams.dispose")]
    [InlineData(nameof(TileMap), "backlogTileMap.initialize", "backlogTileMap.dispose")]
    [InlineData(nameof(GoalsBoard), "backlogListReorder.register", "backlogListReorder.unregister")]
    [InlineData(nameof(SplitPane), "backlogPaneResizer.initialize", "backlogPaneResizer.dispose")]
    [InlineData(nameof(MarkdownLiveEditor), "backlogMarkdownLive.watch", "backlogMarkdownLive.unwatch")]
    [InlineData(nameof(PopoverButton), "backlogPopoverOutside.watch", "backlogPopoverOutside.unwatch")]
    [InlineData(nameof(RoadmapTimeline), "backlogRoadmapTimeline.attach", "backlogRoadmapTimeline.dispose")]
    [InlineData(nameof(TaskBoard), "taskListDrag.register", "taskListDrag.unregister")]
    [InlineData(nameof(TaskListView), "taskListDrag.register", "taskListDrag.unregister")]
    public async Task A_cancelled_teardown_call_still_releases_the_reference_the_script_held(
        string component, string arming, string teardown)
    {
        Cancel(teardown);
        var instance = Render(component);
        dynamic reference = Assert.Single(
            Assert.Single(_context.JSInterop.Invocations[arming]).Arguments.OfType<IDisposable>());
        Assert.Same(instance, (object)reference.Value);

        await instance.DisposeAsync();

        Assert.Throws<ObjectDisposedException>(() => (object)reference.Value);
    }

    [Fact]
    public async Task A_dialog_torn_out_makes_each_teardown_call_although_the_one_before_was_cancelled()
    {
        string[] teardown = ["backlogReleaseFocusContainment", "backlogCloseModalLayer", "backlogRestoreFocus"];
        foreach (var call in teardown) Cancel(call);
        var dialog = _context.Render<Modal>(parameters => parameters.Add(m => m.Open, true)).Instance;

        await dialog.DisposeAsync();

        Assert.Equal(
            teardown,
            _context.JSInterop.Invocations.Select(call => call.Identifier).Where(teardown.Contains));
    }

    [Fact]
    public async Task An_editor_whose_watch_is_cancelled_finishes_its_render()
    {
        Cancel("backlogMarkdownEditor.watch");
        var editor = _context.Render<RenderedMarkdownEditor>(parameters => parameters.Add(e => e.Value, "Hello")).Instance;

        await editor.AfterFirstRenderAsync();

        // The render's own call and the one made here.
        Assert.Equal(2, _context.JSInterop.Invocations["backlogMarkdownEditor.watch"].Count);
    }

    [Fact]
    public async Task A_cancelled_format_leaves_the_text_and_tells_the_host_nothing()
    {
        _context.JSInterop.Setup<string?>("backlogMarkdownEditor.apply", _ => true).SetException(Cancelled());
        var changes = new List<string>();
        var editor = _context.Render<MarkdownEditor>(parameters => parameters
            .Add(e => e.Value, "Hello")
            .Add(e => e.ValueChanged, (string text) => changes.Add(text)));

        await editor.InvokeAsync(() => editor.Instance.ApplyAsync("bold"));

        Assert.Single(_context.JSInterop.Invocations["backlogMarkdownEditor.apply"]);
        Assert.Equal("Hello", editor.Instance.Value);
        Assert.Empty(changes);
    }

    private static TaskCanceledException Cancelled() => new("The page is reloading.");

    private void Cancel(string call) =>
        _context.JSInterop.SetupVoid(call, _ => true).SetException(Cancelled());

    /// <summary>The component, drawn far enough that it owes the script a teardown call.</summary>
    private IAsyncDisposable Render(string component) => component switch
    {
        nameof(DemoView) => _context.Render<DemoView>(p => p.Add(c => c.Html, "<p>Demo</p>")).Instance,
        nameof(DiagramView) => _context.Render<DiagramView>(p => p.Add(c => c.Source, "graph TD").Add(c => c.Language, "mermaid")).Instance,
        nameof(GraphAtlas) => _context.Render<GraphAtlas>(p => p.Add(c => c.Data, new object())).Instance,
        nameof(GraphExplorer) => _context.Render<GraphExplorer>(p => p.Add(c => c.Data, new object())).Instance,
        nameof(GraphView) => _context.Render<GraphView>(p => p.Add(c => c.Data, new object())).Instance,
        nameof(TileMap) => _context.Render<TileMap>(p => p.Add(c => c.TileUrlTemplate, "https://tiles.test/{z}/{x}/{y}.png")).Instance,
        nameof(GoalsBoard) => ReorderableGoals(),
        nameof(AudioPlayer) => LoadedPlayer(),
        nameof(SplitPane) => _context.Render<SplitPane>().Instance,
        nameof(MarkdownLiveEditor) => WatchedLiveEditor(),
        nameof(MarkdownEditor) => _context.Render<MarkdownEditor>(p => p.Add(c => c.Value, "Hello")).Instance,
        nameof(DetailSheet) => _context.Render<DetailSheet>(p => p.Add(c => c.Open, true)).Instance,
        nameof(PopoverButton) => OpenPopover(),
        nameof(RoadmapTimeline) => _context.Render<RoadmapTimeline>(p => p
            .Add(c => c.Groups, [new RoadmapGroup("plans", "Plans", [new RoadmapRow("plans::1", string.Empty)])])
            .Add(c => c.Bars, [new RoadmapBar("a", "plans::1", "A", new DateOnly(2026, 10, 5), new DateOnly(2026, 10, 30))])
            .Add(c => c.Today, new DateOnly(2026, 10, 12))).Instance,
        nameof(TaskBoard) => _context.Render<TaskBoard>(p => p.Add(c => c.Columns, [new TaskBoardColumn("Draft", "Draft", [])])).Instance,
        nameof(TaskListView) => _context.Render<TaskListView>(p => p.Add(c => c.Tasks, [new TaskRow("a", "Write it")])).Instance,
        _ => throw new ArgumentOutOfRangeException(nameof(component), component, "No such case.")
    };

    private GoalsBoard ReorderableGoals()
    {
        var week = new GoalsWindow(new DateOnly(2026, 10, 12), new DateOnly(2026, 10, 16));

        return _context.Render<GoalsBoard>(p => p
            .Add(c => c.Model, new GoalsBoardModel(GoalsIteration.Week, week, week, [], [], StandUpModel.Empty, []))
            .Add(c => c.OnMoveGoal, (GoalMoveRequest _) => { })).Instance;
    }

    private AudioPlayer LoadedPlayer()
    {
        _context.JSInterop.Setup<string?>("backlogAudio.open", _ => true).SetResult("blob:recording");

        return _context.Render<AudioPlayer>(p => p
            .Add(c => c.Source, new AudioSource("audio/mp4", _ => Task.FromResult<Stream?>(new MemoryStream([1]))))
            .Add(c => c.AriaLabel, "Play Recording")).Instance;
    }

    private MarkdownLiveEditor WatchedLiveEditor()
    {
        _context.JSInterop.Setup<bool>("backlogMarkdownLive.watch", _ => true).SetResult(true);

        return _context.Render<MarkdownLiveEditor>(p => p.Add(c => c.Value, "Hello")).Instance;
    }

    private PopoverButton OpenPopover()
    {
        var popover = _context.Render<PopoverButton>(p => p.Add(c => c.AriaLabel, "Options").Add(c => c.TestId, "options"));
        popover.Find("[data-testid='options-button']").Click();

        return popover.Instance;
    }

    /// <summary>Lets a test await what the renderer ignores: a cancelled after-render step.</summary>
    private sealed class RenderedMarkdownEditor : MarkdownEditor
    {
        public Task AfterFirstRenderAsync() => OnAfterRenderAsync(firstRender: true);
    }
}
