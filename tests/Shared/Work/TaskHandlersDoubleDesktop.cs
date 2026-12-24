using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.Modules.Work.UI.Tasks;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Tests;

/// <summary>The quick-edit list's handlers over a test double of the backlog.</summary>
internal static class TaskHandlersDoubleDesktop
{
    /// <summary>The module's own handlers when <paramref name="tasks"/> is the composed
    /// module; otherwise the double answering every one of them.</summary>
    public static TasksDesktopHandlers DesktopHandlers(this TaskHandlersDouble tasks) =>
        tasks is ModuleTasks module
            ? new(
                module.Handler<IQueryHandler<ListTasks.Query, IReadOnlyList<TaskView>>>(),
                module.Handler<IQueryHandler<GetTask.Query, TaskView?>>(),
                module.Handler<IQueryHandler<GetTaskVersion.Query, DateTimeOffset?>>(),
                module.Handler<ICommandHandler<SaveTaskFromText.Command, Result<SaveTaskFromText.Response>>>(),
                module.Handler<ICommandHandler<DeleteTask.Command, Result>>(),
                module.Handler<ICommandHandler<ReorderTasks.Command, Result>>(),
                module.Handler<ICommandHandler<LinkTaskToIssue.Command, Result<LinkTaskToIssue.Response>>>(),
                module.Handler<ICommandHandler<UnlinkTaskFromIssue.Command, Result<UnlinkTaskFromIssue.Response>>>(),
                module.Handler<ICommandHandler<SetDevbookReferences.Command, Result<SetDevbookReferences.Response>>>(),
                module.Handler<ICommandHandler<SetPlannedHours.Command, Result<SetPlannedHours.Response>>>(),
                module.Handler<ICommandHandler<RecordTaskUsage.Command>>(),
                module.Handler<ICommandHandler<ReconcileRepositoryIds.Command, Result<ReconcileRepositoryIds.Response>>>(),
                module.Handler<ICommandHandler<ImportPlan.Command, Result<ImportPlan.Response>>>())
            : new(tasks, tasks, tasks, tasks, tasks, tasks, tasks, tasks, tasks, tasks, tasks, tasks, tasks);
}
