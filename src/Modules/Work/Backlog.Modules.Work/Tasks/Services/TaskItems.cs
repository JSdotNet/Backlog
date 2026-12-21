using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.Modules.Work.Contracts.Tasks.DataTransferObjects;
using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.Modules.Work.Tasks;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Tasks.Services;

/// <summary>
/// The published <see cref="ITaskItems"/> port, wired to the feature slices
/// behind it. Deliberately nothing but mapping: every rule lives in a handler or
/// in the aggregate, so there is no third place to look.
/// </summary>
internal sealed class TaskItems(
    IQueryHandler<ListTasks.Query, IReadOnlyList<TaskItemDto>> list,
    ICommandHandler<SaveTaskFromText.Command, Result<SavedTaskDto>> save,
    ICommandHandler<LinkTaskToIssue.Command, Result<TaskItemDto>> link,
    ICommandHandler<UnlinkTaskFromIssue.Command, Result<TaskItemDto>> unlink,
    ICommandHandler<SetDevbookReferences.Command, Result<TaskItemDto>> setDevbookReferences,
    ICommandHandler<SetPlannedHours.Command, Result<TaskItemDto>> setPlannedHours,
    ICommandHandler<DeleteTask.Command> delete,
    ICommandHandler<ReorderTasks.Command> reorder,
    ICommandHandler<RecordTaskUsage.Command> recordUsage,
    ICommandHandler<ImportPlan.Command, Result<ImportPlanResultDto>> importPlan,
    ICommandHandler<ReconcileRepositoryIds.Command, Result<int>> reconcileRepositoryIds,
    ICommandHandler<RenameRepository.Command, Result<int>> renameRepository,
    ICommandHandler<RefileRepositoryTasks.Command, Result<int>> refileRepositoryTasks,
    IQueryHandler<GetTask.Query, TaskItemDto?> get,
    IQueryHandler<CountTasks.Query, int> count,
    ICommandHandler<CreateTaskIfAbsent.Command, Result<bool>> createIfAbsent,
    ICommandHandler<SetTaskDue.Command, Result<TaskItemDto>> setDue,
    ICommandHandler<ChangeTaskStatus.Command, Result<TaskItemDto>> changeStatus,
    IQueryHandler<GetTaskVersion.Query, DateTimeOffset?> getVersion) : ITaskItems
{
    public Task<IReadOnlyList<TaskItemDto>> ListAsync(CancellationToken cancellationToken = default) =>
        list.Handle(new ListTasks.Query(), cancellationToken);

    public Task<TaskItemDto?> GetAsync(Guid id, CancellationToken cancellationToken = default) =>
        get.Handle(new GetTask.Query(id), cancellationToken);

    public Task<int> CountAsync(CancellationToken cancellationToken = default) =>
        count.Handle(new CountTasks.Query(), cancellationToken);

    public Task<DateTimeOffset?> GetUpdatedAtAsync(Guid id, CancellationToken cancellationToken = default) =>
        getVersion.Handle(new GetTaskVersion.Query(id), cancellationToken);

    // The versioned writes hand the version to the handler, which checks it against
    // the entry it loads and saves conditionally on that same load - one atomic step,
    // where the port's defaults compare first and write after.
    public Task<Result<SavedTaskDto>> SaveFromTextAsync(
        Guid id,
        string rawText,
        int order,
        DateTimeOffset expectedUpdatedAt,
        CancellationToken cancellationToken = default) =>
        RefuseStale(() => save.Handle(
            new SaveTaskFromText.Command(id, rawText, order, ExpectedUpdatedAt: expectedUpdatedAt),
            cancellationToken));

    public Task<Result<TaskItemDto>> LinkToIssueAsync(
        Guid id,
        string repoId,
        string externalId,
        string targetType,
        DateTimeOffset expectedUpdatedAt,
        CancellationToken cancellationToken = default) =>
        RefuseStale(() => link.Handle(
            new LinkTaskToIssue.Command(id, repoId, externalId, targetType, expectedUpdatedAt),
            cancellationToken));

    public Task<Result<TaskItemDto>> SetDevbookReferencesAsync(
        Guid id,
        IReadOnlyList<string> references,
        DateTimeOffset expectedUpdatedAt,
        CancellationToken cancellationToken = default) =>
        RefuseStale(() => setDevbookReferences.Handle(
            new SetDevbookReferences.Command(id, references, expectedUpdatedAt),
            cancellationToken));

    public Task<Result<SavedTaskDto>> SaveFromTextAsync(
        Guid? id,
        string rawText,
        int order,
        string? sourceInboxId = null,
        CancellationToken cancellationToken = default) =>
        RefuseStale(() => save.Handle(new SaveTaskFromText.Command(id, rawText, order, sourceInboxId), cancellationToken));

    public Task<Result<bool>> CreateFromTextIfAbsentAsync(
        Guid id,
        string rawText,
        int order,
        CancellationToken cancellationToken = default) =>
        RefuseStale(() => createIfAbsent.Handle(new CreateTaskIfAbsent.Command(id, rawText, order), cancellationToken));

    public Task<Result> DeleteAsync(Guid id, CancellationToken cancellationToken = default) =>
        RefuseStale(() => delete.Handle(new DeleteTask.Command(id), cancellationToken));

    public Task<Result> ReorderAsync(IReadOnlyList<Guid> idsInOrder, CancellationToken cancellationToken = default) =>
        RefuseStale(() => reorder.Handle(new ReorderTasks.Command(idsInOrder), cancellationToken));

    public Task<Result<TaskItemDto>> LinkToIssueAsync(
        Guid id,
        string repoId,
        string externalId,
        string targetType,
        CancellationToken cancellationToken = default) =>
        RefuseStale(() => link.Handle(new LinkTaskToIssue.Command(id, repoId, externalId, targetType), cancellationToken));

    public Task<Result<TaskItemDto>> UnlinkFromIssueAsync(
        Guid id,
        string repoId,
        string externalId,
        string targetType,
        CancellationToken cancellationToken = default) =>
        RefuseStale(() => unlink.Handle(new UnlinkTaskFromIssue.Command(id, repoId, externalId, targetType), cancellationToken));

    public Task<Result<TaskItemDto>> SetDevbookReferencesAsync(
        Guid id,
        IReadOnlyList<string> references,
        CancellationToken cancellationToken = default) =>
        RefuseStale(() => setDevbookReferences.Handle(new SetDevbookReferences.Command(id, references), cancellationToken));

    public Task<Result<TaskItemDto>> SetPlannedHoursAsync(
        Guid id,
        IReadOnlyList<PlannedHoursDto> blocks,
        CancellationToken cancellationToken = default) =>
        RefuseStale(() => setPlannedHours.Handle(new SetPlannedHours.Command(id, blocks), cancellationToken));

    public Task<Result<TaskItemDto>> SetDueAsync(
        Guid id,
        DateOnly? dueOn,
        CancellationToken cancellationToken = default) =>
        RefuseStale(() => setDue.Handle(new SetTaskDue.Command(id, dueOn), cancellationToken));

    public Task<Result<TaskItemDto>> ChangeStatusAsync(
        Guid id,
        EntryStatus to,
        DateTimeOffset? expectedUpdatedAt = null,
        CancellationToken cancellationToken = default) =>
        RefuseStale(() => changeStatus.Handle(new ChangeTaskStatus.Command(id, to, expectedUpdatedAt), cancellationToken));

    /// <summary>Records a usage event. A usage event is no edit and restamps
    /// nothing, so a refusal only means somebody saved the entry in between: the
    /// handler reads it again and records the event on that version, once. A
    /// caller recording usage after a write that landed — a comment — must not be
    /// told the write failed.</summary>
    public async Task RecordUsageAsync(Guid id, string action, CancellationToken cancellationToken = default)
    {
        try
        {
            await recordUsage.Handle(new RecordTaskUsage.Command(id, action), cancellationToken).ConfigureAwait(false);
        }
        catch (StaleTaskWriteException)
        {
            await recordUsage.Handle(new RecordTaskUsage.Command(id, action), cancellationToken).ConfigureAwait(false);
        }
    }

    public Task<Result<int>> ReconcileRepositoryIdsAsync(CancellationToken cancellationToken = default) =>
        RefuseStale(() => reconcileRepositoryIds.Handle(new ReconcileRepositoryIds.Command(), cancellationToken));

    public Task<Result<int>> RenameRepositoryAsync(string oldId, string newId, CancellationToken cancellationToken = default) =>
        RefuseStale(() => renameRepository.Handle(new RenameRepository.Command(oldId, newId), cancellationToken));

    public Task<Result<int>> RefileRepositoryTasksAsync(string repositoryId, string? moveToId, bool drop, CancellationToken cancellationToken = default) =>
        RefuseStale(() => refileRepositoryTasks.Handle(new RefileRepositoryTasks.Command(repositoryId, moveToId, drop), cancellationToken));

    public Task<Result<ImportPlanResultDto>> ImportPlanAsync(
        string rawText,
        string? defaultRepo = null,
        IReadOnlyDictionary<string, string>? repoMatches = null,
        string? sourceInboxId = null,
        IReadOnlyDictionary<string, string>? sourceInboxIds = null,
        bool layOutOnRoadmap = false,
        CancellationToken cancellationToken = default) =>
        RefuseStale(() => importPlan.Handle(new ImportPlan.Command(rawText, defaultRepo, repoMatches, sourceInboxId, layOutOnRoadmap, sourceInboxIds), cancellationToken));

    /// <summary>The refusal every write answering a <see cref="Result"/> gives
    /// when the store holds a later version of an entry than the one the write was
    /// made on: <see cref="StaleTaskWrites.StaleWrite"/>.</summary>
    public static Error StaleWrite => StaleTaskWrites.StaleWrite;

    /// <summary>
    /// Runs one write and answers a refused save as
    /// <see cref="StaleWrite"/>. The repository refuses by throwing, so a writer that
    /// does not expect it fails loudly; this port's callers — the editor, the MCP
    /// tools — each act on the refusal, so for them it is an ordinary result.
    /// </summary>
    private static async Task<Result<T>> RefuseStale<T>(Func<Task<Result<T>>> write)
    {
        try
        {
            return await write().ConfigureAwait(false);
        }
        catch (StaleTaskWriteException)
        {
            return StaleWrite;
        }
    }

    /// <summary>The same, for a write whose handler answers nothing — delete and
    /// reorder: landing is <see cref="Result.Success()"/>.</summary>
    private static async Task<Result> RefuseStale(Func<Task> write)
    {
        try
        {
            await write().ConfigureAwait(false);
            return Result.Success();
        }
        catch (StaleTaskWriteException)
        {
            return StaleWrite;
        }
    }
}
