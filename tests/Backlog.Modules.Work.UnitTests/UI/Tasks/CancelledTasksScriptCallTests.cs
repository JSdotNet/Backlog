using Backlog.Modules.Work.UI.Tasks;

using Bunit;

namespace Backlog.Modules.Work.UnitTests.UI.Tasks;

/// <summary>A page that reloads while the Tasks pane closes cancels the script calls that
/// take its listeners down. The rest of the disposal still runs.</summary>
/// <remarks>Each component is disposed directly, because <c>DisposeComponentsAsync</c> does
/// not surface a cancelled disposal.</remarks>
[Collection(WorkspaceSettingsCollection.Name)]
public sealed class CancelledTasksScriptCallTests
{
    [Fact]
    public async Task A_tasks_pane_takes_both_listeners_down_although_each_call_is_cancelled()
    {
        using var host = await TasksPaneHost.CreateAsync();
        Cancel(host.Context, "backlogWidthWatch.unwatch");
        Cancel(host.Context, "backlogUndoKeys.unregister");
        var pane = host.Render();
        dynamic width = Reference(host.Context, "backlogWidthWatch.watch");
        dynamic undo = Reference(host.Context, "backlogUndoKeys.register");

        await pane.InvokeAsync(() => pane.Instance.DisposeAsync().AsTask());

        Assert.Single(host.Context.JSInterop.Invocations["backlogWidthWatch.unwatch"]);
        Assert.Single(host.Context.JSInterop.Invocations["backlogUndoKeys.unregister"]);
        Assert.Throws<ObjectDisposedException>(() => (object)width.Value);
        Assert.Throws<ObjectDisposedException>(() => (object)undo.Value);
    }

    [Fact]
    public async Task A_plan_rail_whose_reorder_teardown_is_cancelled_releases_its_reference()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        Cancel(context, "backlogListReorder.unregister");
        var rail = context.Render<PlanRailPlans>();
        dynamic reference = Reference(context, "backlogListReorder.register");

        await rail.InvokeAsync(() => rail.Instance.DisposeAsync().AsTask());

        Assert.Single(context.JSInterop.Invocations["backlogListReorder.unregister"]);
        Assert.Throws<ObjectDisposedException>(() => (object)reference.Value);
    }

    private static void Cancel(BunitContext context, string call) =>
        context.JSInterop.SetupVoid(call, _ => true).SetException(new TaskCanceledException("The page is reloading."));

    /// <summary>What the component handed the script to call it back by; once disposed it
    /// refuses to give its component.</summary>
    private static IDisposable Reference(BunitContext context, string call) =>
        Assert.Single(Assert.Single(context.JSInterop.Invocations[call]).Arguments.OfType<IDisposable>());
}
