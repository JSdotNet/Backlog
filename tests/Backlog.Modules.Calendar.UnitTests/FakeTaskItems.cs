using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.Modules.Work.Contracts.Tasks.DataTransferObjects;

namespace Backlog.Modules.Calendar.UnitTests;

/// <summary>Work's task handlers as the Calendar's join and its write handlers see them: a list
/// to read, and the two writes they make, recorded. A refusal, when set, answers both writes. A
/// saved list of blocks is kept, so the next read sees it; a read gate, when set, holds every
/// read until it opens.</summary>
// Differs from RecordingTaskItems: holds a task list, records the due and planned-hours writes, and can refuse them or gate every read.
internal sealed class FakeTaskItems(params TaskView[] tasks) : TaskHandlersDouble
{
    private readonly List<TaskView> _tasks = [.. tasks];

    public Error? Refusal { get; init; }

    /// <summary>A task as Work's handlers answer it.</summary>
    public static TaskView Entry(
        string title,
        DateOnly? dueOn = null,
        EntryStatus status = EntryStatus.Ready,
        DateOnly? completedOn = null,
        Recurrence? recurrence = null,
        IReadOnlyList<string>? repoIds = null,
        IReadOnlyList<PlannedHoursDto>? hours = null) =>
        new(
            Guid.NewGuid(), title, string.Empty, EntryType.Task, Priority.Medium, status, null, [], 0, 0, 0, [],
            DueOn: dueOn,
            Recurrence: recurrence,
            CompletedOn: completedOn,
            RepoIds: repoIds,
            PlannedHours: hours);

    public Task? ReadGate { get; init; }

    public List<(Guid Id, DateOnly? DueOn)> DueWrites { get; } = [];

    public List<(Guid Id, IReadOnlyList<PlannedHoursDto> Blocks)> HoursWrites { get; } = [];

    public override async Task<IReadOnlyList<TaskView>> ListAsync(CancellationToken cancellationToken = default)
    {
        if (ReadGate is { } gate) await gate;
        lock (_tasks) return [.. _tasks];
    }

    public override Task<Result<TaskView>> SetDueAsync(Guid id, DateOnly? dueOn, CancellationToken cancellationToken = default)
    {
        DueWrites.Add((id, dueOn));
        return Answer(id);
    }

    public override Task<Result<TaskView>> SetPlannedHoursAsync(Guid id, IReadOnlyList<PlannedHoursDto> blocks, CancellationToken cancellationToken = default)
    {
        lock (_tasks)
        {
            HoursWrites.Add((id, blocks));
            if (Refusal is null && _tasks.FindIndex(task => task.Id == id) is var at and >= 0)
                _tasks[at] = _tasks[at] with { PlannedHours = blocks };
        }

        return Answer(id);
    }

    private Task<Result<TaskView>> Answer(Guid id)
    {
        lock (_tasks)
        {
            return Task.FromResult<Result<TaskView>>(
                Refusal is { } refusal ? (Result<TaskView>)refusal : (_tasks.FirstOrDefault(task => task.Id == id) ?? Entry("Answered")));
        }
    }

    public override Task<Result<SaveTaskFromText.Response>> SaveFromTextAsync(Guid? id, string rawText, int order, string? sourceInboxId = null, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public override Task<Result> DeleteAsync(Guid id, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public override Task<Result> ReorderAsync(IReadOnlyList<Guid> idsInOrder, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public override Task<Result<TaskView>> LinkToIssueAsync(Guid id, string repoId, string externalId, string targetType, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public override Task<Result<TaskView>> UnlinkFromIssueAsync(Guid id, string repoId, string externalId, string targetType, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public override Task<Result<TaskView>> SetDevbookReferencesAsync(Guid id, IReadOnlyList<string> references, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public override Task RecordUsageAsync(Guid id, string action, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public override Task<Result<int>> ReconcileRepositoryIdsAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public override Task<Result<int>> RenameRepositoryAsync(string oldId, string newId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public override Task<Result<int>> RefileRepositoryTasksAsync(string repositoryId, string? moveToId, bool drop, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public override Task<Result<ImportPlan.Response>> ImportPlanAsync(
        string rawText,
        string? defaultRepo = null,
        IReadOnlyDictionary<string, string>? repoMatches = null,
        string? sourceInboxId = null,
        IReadOnlyDictionary<string, string>? sourceInboxIds = null,
        bool layOutOnRoadmap = false,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();
}
