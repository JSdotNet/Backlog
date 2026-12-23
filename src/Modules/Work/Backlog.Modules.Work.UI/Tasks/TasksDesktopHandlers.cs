using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.UI.Tasks;

/// <summary>
/// The Tasks handlers the quick-edit list sends its commands and queries to, injected together
/// so <see cref="TasksDesktopState"/> keeps one constructor parameter for them.
/// <para>
/// A parameter object, not a façade (local ADR 0085 §6): it maps nothing and answers nothing of
/// its own. Each member is the handler the host registered for that use case, pipeline and all,
/// and the list builds the command and reads the use case's own <c>Response</c>.
/// </para>
/// </summary>
public sealed class TasksDesktopHandlers(
    IQueryHandler<ListTasks.Query, IReadOnlyList<TaskView>> list,
    IQueryHandler<GetTask.Query, TaskView?> get,
    IQueryHandler<GetTaskVersion.Query, DateTimeOffset?> version,
    ICommandHandler<SaveTaskFromText.Command, Result<SaveTaskFromText.Response>> save,
    ICommandHandler<DeleteTask.Command, Result> delete,
    ICommandHandler<ReorderTasks.Command, Result> reorder,
    ICommandHandler<LinkTaskToIssue.Command, Result<LinkTaskToIssue.Response>> link,
    ICommandHandler<UnlinkTaskFromIssue.Command, Result<UnlinkTaskFromIssue.Response>> unlink,
    ICommandHandler<SetDevbookReferences.Command, Result<SetDevbookReferences.Response>> setDevbookReferences,
    ICommandHandler<SetPlannedHours.Command, Result<SetPlannedHours.Response>> setPlannedHours,
    ICommandHandler<RecordTaskUsage.Command> recordUsage,
    ICommandHandler<ReconcileRepositoryIds.Command, Result<ReconcileRepositoryIds.Response>> reconcileRepositoryIds,
    ICommandHandler<ImportPlan.Command, Result<ImportPlan.Response>> importPlan)
{
    /// <summary>The backlog in rank order.</summary>
    public IQueryHandler<ListTasks.Query, IReadOnlyList<TaskView>> List { get; } = list;

    /// <summary>One task by its id.</summary>
    public IQueryHandler<GetTask.Query, TaskView?> Get { get; } = get;

    /// <summary>The version the store holds of one task.</summary>
    public IQueryHandler<GetTaskVersion.Query, DateTimeOffset?> Version { get; } = version;

    /// <summary>Saves a task from its text.</summary>
    public ICommandHandler<SaveTaskFromText.Command, Result<SaveTaskFromText.Response>> Save { get; } = save;

    /// <summary>Deletes a task.</summary>
    public ICommandHandler<DeleteTask.Command, Result> Delete { get; } = delete;

    /// <summary>Writes the backlog's order.</summary>
    public ICommandHandler<ReorderTasks.Command, Result> Reorder { get; } = reorder;

    /// <summary>Links a task to an issue, pull request or session.</summary>
    public ICommandHandler<LinkTaskToIssue.Command, Result<LinkTaskToIssue.Response>> Link { get; } = link;

    /// <summary>Removes one of a task's links.</summary>
    public ICommandHandler<UnlinkTaskFromIssue.Command, Result<UnlinkTaskFromIssue.Response>> Unlink { get; } = unlink;

    /// <summary>Replaces a task's Devbook references.</summary>
    public ICommandHandler<SetDevbookReferences.Command, Result<SetDevbookReferences.Response>> SetDevbookReferences { get; } = setDevbookReferences;

    /// <summary>Replaces a task's planned hours.</summary>
    public ICommandHandler<SetPlannedHours.Command, Result<SetPlannedHours.Response>> SetPlannedHours { get; } = setPlannedHours;

    /// <summary>Records a usage event on a task.</summary>
    public ICommandHandler<RecordTaskUsage.Command> RecordUsage { get; } = recordUsage;

    /// <summary>Rewrites the repository ids tasks carry to the registered spellings.</summary>
    public ICommandHandler<ReconcileRepositoryIds.Command, Result<ReconcileRepositoryIds.Response>> ReconcileRepositoryIds { get; } = reconcileRepositoryIds;

    /// <summary>Imports a plan.</summary>
    public ICommandHandler<ImportPlan.Command, Result<ImportPlan.Response>> ImportPlan { get; } = importPlan;
}
