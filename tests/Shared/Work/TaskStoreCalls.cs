using Backlog.Modules.Work.Contracts.Tasks.DataTransferObjects;
using Backlog.Modules.Work.Contracts.Tasks;

namespace Backlog.Tests;

/// <summary>
/// Counts every call the list state makes into the Tasks use cases, at the
/// moment the call is made rather than when it finishes.
/// <para>
/// That timing is the point. A debounce that fires when it should not starts
/// its save on the thread that moved the clock, but the save's store I/O comes
/// back on its own: a test that looked for the saved row right after moving the
/// clock would pass whether the save had been wrongly started or not. The call
/// into the use cases is made synchronously inside the timer callback, so a
/// count read straight after <c>Advance</c> already includes it.
/// </para>
/// </summary>
internal sealed class TaskStoreCalls
{
    private int _count;

    /// <summary>Calls made so far, of any kind — a save, and the read a save
    /// rebasing on the store makes first.</summary>
    public int Count => Volatile.Read(ref _count);

    /// <summary>Run with the use case's name the moment a call is made, before the
    /// call itself: for a test that has to look at the list while one of the
    /// state's writes is still on its way to the store.</summary>
    public Action<string>? Before { get; set; }

    /// <summary>While set, every save waits for it before it reaches the store: for a
    /// test that has to look at the pane while a batch is still being written.</summary>
    public TaskCompletionSource? HoldSaves { get; set; }

    /// <summary>While set, every read of the list is answered only once it completes, with
    /// what the store held when the read was made: for a test about a read still out.</summary>
    public TaskCompletionSource? HoldLists { get; set; }

    /// <summary>How many reads of the list have been made and held by <see cref="HoldLists"/>.</summary>
    public int ListsHeld => Volatile.Read(ref _listsHeld);

    private int _listsHeld;

    /// <summary>The same use cases, with every call through them counted.</summary>
    public TaskHandlersDouble Watch(TaskHandlersDouble inner) => new Counting(inner, this);

    private void Record(string name)
    {
        Interlocked.Increment(ref _count);
        Before?.Invoke(name);
    }

    private Task<Result<SaveTaskFromText.Response>> Saving(Func<Task<Result<SaveTaskFromText.Response>>> save) =>
        HoldSaves is { } hold ? HeldAsync(hold.Task, save) : save();

    private static async Task<Result<SaveTaskFromText.Response>> HeldAsync(Task hold, Func<Task<Result<SaveTaskFromText.Response>>> save)
    {
        await hold;
        return await save();
    }

    /// <summary>Forwards every call to the use cases it wraps, counting it first.</summary>
    private sealed class Counting(TaskHandlersDouble inner, TaskStoreCalls calls) : TaskHandlersDouble
    {
        private TaskStoreCalls Calls { get; } = calls;

        public override async Task<IReadOnlyList<TaskView>> ListAsync(CancellationToken cancellationToken = default)
        {
            Calls.Record(nameof(ListAsync));
            var hold = Calls.HoldLists;
            var read = await inner.ListAsync(cancellationToken);
            if (hold is null) return read;

            Interlocked.Increment(ref Calls._listsHeld);
            await hold.Task;
            return read;
        }

        public override Task<TaskView?> GetAsync(Guid id, CancellationToken cancellationToken = default)
        {
            Calls.Record(nameof(GetAsync));
            return inner.GetAsync(id, cancellationToken);
        }

        public override Task<int> CountAsync(CancellationToken cancellationToken = default)
        {
            Calls.Record(nameof(CountAsync));
            return inner.CountAsync(cancellationToken);
        }

        public override Task<DateTimeOffset?> GetUpdatedAtAsync(Guid id, CancellationToken cancellationToken = default)
        {
            Calls.Record(nameof(GetUpdatedAtAsync));
            return inner.GetUpdatedAtAsync(id, cancellationToken);
        }

        public override Task<Result<SaveTaskFromText.Response>> SaveFromTextAsync(Guid? id, string rawText, int order, string? sourceInboxId = null, CancellationToken cancellationToken = default)
        {
            Calls.Record(nameof(SaveFromTextAsync));
            return Calls.Saving(() => inner.SaveFromTextAsync(id, rawText, order, sourceInboxId, cancellationToken));
        }

        public override Task<Result<SaveTaskFromText.Response>> SaveFromTextAsync(Guid id, string rawText, int order, DateTimeOffset expectedUpdatedAt, CancellationToken cancellationToken = default)
        {
            Calls.Record(nameof(SaveFromTextAsync));
            return Calls.Saving(() => inner.SaveFromTextAsync(id, rawText, order, expectedUpdatedAt, cancellationToken));
        }

        public override Task<Result<bool>> CreateFromTextIfAbsentAsync(Guid id, string rawText, int order, CancellationToken cancellationToken = default)
        {
            Calls.Record(nameof(CreateFromTextIfAbsentAsync));
            return inner.CreateFromTextIfAbsentAsync(id, rawText, order, cancellationToken);
        }

        public override Task<Result> DeleteAsync(Guid id, CancellationToken cancellationToken = default)
        {
            Calls.Record(nameof(DeleteAsync));
            return inner.DeleteAsync(id, cancellationToken);
        }

        public override Task<Result> ReorderAsync(IReadOnlyList<Guid> idsInOrder, CancellationToken cancellationToken = default)
        {
            Calls.Record(nameof(ReorderAsync));
            return inner.ReorderAsync(idsInOrder, cancellationToken);
        }

        public override Task<Result<TaskView>> LinkToIssueAsync(Guid id, string repoId, string externalId, string targetType, CancellationToken cancellationToken = default)
        {
            Calls.Record(nameof(LinkToIssueAsync));
            return inner.LinkToIssueAsync(id, repoId, externalId, targetType, cancellationToken);
        }

        public override Task<Result<TaskView>> LinkToIssueAsync(Guid id, string repoId, string externalId, string targetType, DateTimeOffset expectedUpdatedAt, CancellationToken cancellationToken = default)
        {
            Calls.Record(nameof(LinkToIssueAsync));
            return inner.LinkToIssueAsync(id, repoId, externalId, targetType, expectedUpdatedAt, cancellationToken);
        }

        public override Task<Result<TaskView>> UnlinkFromIssueAsync(Guid id, string repoId, string externalId, string targetType, CancellationToken cancellationToken = default)
        {
            Calls.Record(nameof(UnlinkFromIssueAsync));
            return inner.UnlinkFromIssueAsync(id, repoId, externalId, targetType, cancellationToken);
        }

        public override Task<Result<TaskView>> SetDevbookReferencesAsync(Guid id, IReadOnlyList<string> references, CancellationToken cancellationToken = default)
        {
            Calls.Record(nameof(SetDevbookReferencesAsync));
            return inner.SetDevbookReferencesAsync(id, references, cancellationToken);
        }

        public override Task<Result<TaskView>> SetDevbookReferencesAsync(Guid id, IReadOnlyList<string> references, DateTimeOffset expectedUpdatedAt, CancellationToken cancellationToken = default)
        {
            Calls.Record(nameof(SetDevbookReferencesAsync));
            return inner.SetDevbookReferencesAsync(id, references, expectedUpdatedAt, cancellationToken);
        }

        public override Task<Result<TaskView>> SetPlannedHoursAsync(Guid id, IReadOnlyList<PlannedHoursDto> blocks, CancellationToken cancellationToken = default)
        {
            Calls.Record(nameof(SetPlannedHoursAsync));
            return inner.SetPlannedHoursAsync(id, blocks, cancellationToken);
        }

        public override Task<Result<TaskView>> SetDueAsync(Guid id, DateOnly? dueOn, CancellationToken cancellationToken = default)
        {
            Calls.Record(nameof(SetDueAsync));
            return inner.SetDueAsync(id, dueOn, cancellationToken);
        }

        public override Task<Result<TaskView>> ChangeStatusAsync(Guid id, EntryStatus to, DateTimeOffset? expectedUpdatedAt = null, CancellationToken cancellationToken = default)
        {
            Calls.Record(nameof(ChangeStatusAsync));
            return inner.ChangeStatusAsync(id, to, expectedUpdatedAt, cancellationToken);
        }

        public override Task RecordUsageAsync(Guid id, string action, CancellationToken cancellationToken = default)
        {
            Calls.Record(nameof(RecordUsageAsync));
            return inner.RecordUsageAsync(id, action, cancellationToken);
        }

        public override Task<Result<int>> ReconcileRepositoryIdsAsync(CancellationToken cancellationToken = default)
        {
            Calls.Record(nameof(ReconcileRepositoryIdsAsync));
            return inner.ReconcileRepositoryIdsAsync(cancellationToken);
        }

        public override Task<Result<int>> RenameRepositoryAsync(string oldId, string newId, CancellationToken cancellationToken = default)
        {
            Calls.Record(nameof(RenameRepositoryAsync));
            return inner.RenameRepositoryAsync(oldId, newId, cancellationToken);
        }

        public override Task<Result<int>> RefileRepositoryTasksAsync(string repositoryId, string? moveToId, bool drop, CancellationToken cancellationToken = default)
        {
            Calls.Record(nameof(RefileRepositoryTasksAsync));
            return inner.RefileRepositoryTasksAsync(repositoryId, moveToId, drop, cancellationToken);
        }

        public override Task<Result<ImportPlan.Response>> ImportPlanAsync(string rawText, string? defaultRepo = null, IReadOnlyDictionary<string, string>? repoMatches = null, string? sourceInboxId = null, IReadOnlyDictionary<string, string>? sourceInboxIds = null, bool layOutOnRoadmap = false, CancellationToken cancellationToken = default)
        {
            Calls.Record(nameof(ImportPlanAsync));
            return inner.ImportPlanAsync(rawText, defaultRepo, repoMatches, sourceInboxId, sourceInboxIds, layOutOnRoadmap, cancellationToken);
        }
    }
}
