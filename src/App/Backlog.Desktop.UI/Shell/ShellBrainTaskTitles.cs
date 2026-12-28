using Backlog.Modules.Work.UI.Tasks;
using Backlog.Modules.Devbook.Contracts;

namespace Backlog.Desktop.UI.Shell;

/// <summary>
/// A Brain note's task titles, answered from the window's own task list — what the
/// shell handed the Devbook pane as <c>TaskTitleFor</c> before the Devbook became a
/// registered surface (local ADR 0098 §2).
/// </summary>
public sealed class ShellBrainTaskTitles(TasksDesktopState state) : IDevbookTaskTitles
{
    public string? TitleFor(string taskId)
    {
        if (!Guid.TryParse(taskId, out var id)) return null;
        return state.FollowsTaskList ? state.Rows.FirstOrDefault(row => row.Id == id)?.PreviewTitle : taskId;
    }
}
