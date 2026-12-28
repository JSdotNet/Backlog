using Backlog.Modules.Work.Contracts.Goals.DataTransferObjects;
using Backlog.Modules.Work.Contracts.Goals.Services;
using Backlog.UI.Components.Goals;
using Bunit;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// The Tasks pane's side panel and its goal control
/// (<c>.devbook/domain/work/features.goals.md#attaching-work-to-a-goal</c>): a goal is
/// Work's own, so a stored entry's panel draws the goal control in process, for that task
/// by its id, in the panel's Goal line (local ADR 0097 §1); with no goal port composed the
/// panel draws no goal line at all. The hook cascaded for the screens outside Work is not
/// what the panel draws.
/// </summary>
[Collection(WorkspaceSettingsCollection.Name)]
public sealed class TaskPanelGoalTests
{
    private const string Entry = "# Record the adoption decision\n`prompt` `!in-progress`\n\nWrite the ADR.\n";

    [Fact]
    public async Task A_stored_entrys_panel_draws_the_goal_for_that_task()
    {
        using var host = await TasksPaneHost.CreateAsync();
        var row = await host.WriteEntryAsync(Entry);
        new GoalAttachTests.FakeGoals(
            GoalAttachTests.Goal("Launch the desktop app", holds: GoalItemDto.ForTask(row.Id!.Value))).AddTo(host.Context.Services);
        var hooked = 0;
        var slot = new GoalControlSlot(_ => builder => { hooked++; builder.AddContent(0, "goal"); });

        var pane = host.Context.Render<TasksPane>(parameters => parameters.AddCascadingValue(slot));

        pane.WaitForAssertion(() => Assert.Equal(
            "Launch the desktop app",
            pane.Find("[data-testid=entry-panel-goal] [data-testid=goal-control-open]").TextContent.Trim()));
        Assert.Equal(0, hooked);
    }

    /// <summary>The pane can redraw while its window closes, when the window's services can no longer
    /// be asked for anything. The open entry's panel keeps its goal line.</summary>
    [Fact]
    public async Task The_panel_still_draws_the_goal_once_the_windows_services_are_gone()
    {
        using var host = await TasksPaneHost.CreateAsync();
        var window = new ClosingWindow();
        window.AddServiceCheck(host.Context.Services);
        var row = await host.WriteEntryAsync(Entry);
        new GoalAttachTests.FakeGoals(
            GoalAttachTests.Goal("Launch the desktop app", holds: GoalItemDto.ForTask(row.Id!.Value))).AddTo(host.Context.Services);
        var pane = host.Render();
        pane.WaitForElement("[data-testid=entry-panel-goal] [data-testid=goal-control-open]");

        window.Close();
        pane.Render();

        Assert.Equal(
            "Launch the desktop app",
            pane.Find("[data-testid=entry-panel-goal] [data-testid=goal-control-open]").TextContent.Trim());
        await ClosingWindow.AssertNoRedrawFailedAsync(host.Context);
    }

    [Fact]
    public async Task Without_a_goal_port_the_panel_draws_no_goal_line()
    {
        using var host = await TasksPaneHost.CreateAsync();
        await host.WriteEntryAsync(Entry);

        var pane = host.Render();

        pane.WaitForAssertion(() => pane.Find("[data-testid=entry-panel]"));
        Assert.Empty(pane.FindAll("[data-testid=entry-panel-goal]"));
        Assert.Empty(pane.FindAll(".task-panel__goal"));
    }
}
