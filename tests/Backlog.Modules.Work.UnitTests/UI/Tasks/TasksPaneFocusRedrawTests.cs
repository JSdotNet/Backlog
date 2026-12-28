using Backlog.UI.Components.Tasks;
using Bunit;
using Microsoft.AspNetCore.Components.Web;

namespace Backlog.Modules.Work.UnitTests.UI.Tasks;

/// <summary>
/// What a focus move costs. Every one inside the pane bubbles a focusout to it, so only
/// the one that closes the open entry may draw the list again.
/// </summary>
[Collection(WorkspaceSettingsCollection.Name)]
public sealed class TasksPaneFocusRedrawTests
{
    private const string Entry = "# Provision the box\n`task`\n";

    [Fact]
    public async Task A_focus_move_that_keeps_the_entry_open_does_not_redraw_the_list()
    {
        using var host = await TasksPaneHost.CreateAsync();
        await host.WriteEntryAsync(Entry);
        host.Context.JSInterop.Setup<bool>("backlogFocusOutside", _ => true).SetResult(false);

        var pane = host.Render();
        var list = pane.FindComponent<TaskListView>();
        var before = list.RenderCount;

        await pane.Find("[data-testid='backlog-pane']").TriggerEventAsync("onfocusout", new FocusEventArgs());

        Assert.Equal(before, list.RenderCount);
        Assert.Single(pane.FindAll("[data-testid='entry-detail']"));
    }

    [Fact]
    public async Task Focus_leaving_the_pane_takes_the_open_entry_off_the_screen()
    {
        using var host = await TasksPaneHost.CreateAsync();
        await host.WriteEntryAsync(Entry);
        host.Context.JSInterop.Setup<bool>("backlogFocusOutside", _ => true).SetResult(true);

        var pane = host.Render();
        Assert.Single(pane.FindAll("[data-testid='entry-detail']"));

        await pane.Find("[data-testid='backlog-pane']").TriggerEventAsync("onfocusout", new FocusEventArgs());

        pane.WaitForAssertion(
            () => Assert.Empty(pane.FindAll("[data-testid='entry-detail']")),
            TimeSpan.FromSeconds(5));
    }
}
