using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.Modules.Work.Contracts.Tasks.DataTransferObjects;
using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.Modules.Work.Tasks.Domain;
using Backlog.Modules.Work.Tasks;
using Backlog.Modules.Work.Tasks.Services;

namespace Backlog.Modules.Work.UnitTests.Tasks;

/// <summary>
/// Setting or clearing a task's due date as a use case of its own (local ADR 0099 §2): the
/// write a day dragged on the Calendar asks for, without the Calendar saving the task's
/// text. Only the due date moves.
/// </summary>
public sealed class SetTaskDueTests
{
    private static readonly DateOnly Monday = new(2026, 11, 16);

    [Fact]
    public async Task The_due_date_is_set_and_answered()
    {
        var store = new InMemoryTaskRepository();
        var entry = new TaskItem("Refactor sync", string.Empty, EntryType.Task);
        await store.SaveAsync(entry, TestContext.Current.CancellationToken);
        store.Writes = 0;

        var result = await Handle(store, entry.Id, Monday);

        var ok = Assert.IsType<Ok<SetTaskDue.Response>>(result.Value);
        Assert.Equal(Monday, ok.Value.Entry.DueOn);
        Assert.Equal(Monday, store.Entries[entry.Id].DueOn);
        Assert.Equal(1, store.Writes);
    }

    [Fact]
    public async Task No_day_clears_the_due_date()
    {
        var store = new InMemoryTaskRepository();
        var entry = new TaskItem("Refactor sync", string.Empty, EntryType.Task);
        entry.SetDueOn(Monday);
        await store.SaveAsync(entry, TestContext.Current.CancellationToken);

        var result = await Handle(store, entry.Id, null);

        var ok = Assert.IsType<Ok<SetTaskDue.Response>>(result.Value);
        Assert.Null(ok.Value.Entry.DueOn);
        Assert.Null(store.Entries[entry.Id].DueOn);
    }

    [Fact]
    public async Task A_missing_task_is_not_found_and_nothing_is_written()
    {
        var store = new InMemoryTaskRepository();

        var result = await Handle(store, Guid.NewGuid(), Monday);

        var error = Assert.IsType<Failure>(result.Value).Error;
        Assert.Equal(ErrorType.NotFound, error.Type);
        Assert.Equal(0, store.Writes);
    }

    /// <summary>A drag moves the day and nothing else: the title, the status, the repeat,
    /// the planned hours, the repositories and the Devbook references are as they were.</summary>
    [Fact]
    public async Task Every_other_field_is_left_as_it_was()
    {
        var store = new InMemoryTaskRepository();
        var entry = new TaskItem("Weekly report", "The body.", EntryType.Task, repoIds: ["acme/app"]);
        entry.OverrideStatus(EntryStatus.InProgress, Monday);
        entry.SetRecurrence(new Recurrence(1, RecurrenceUnit.Week));
        entry.SetDueOn(Monday);
        entry.SetPlannedHours([PlannedHoursBlock.Create(Monday, 3m)]);
        entry.SetDevbookReferences([".devbook/domain/calendar/context.md"]);
        await store.SaveAsync(entry, TestContext.Current.CancellationToken);
        var before = entry.ToView();

        var result = await Handle(store, entry.Id, Monday.AddDays(3));

        Assert.Equal(before with { DueOn = Monday.AddDays(3) }, Assert.IsType<Ok<SetTaskDue.Response>>(result.Value).Value.Entry, new SameEntry());
    }

    /// <summary>A host or a double that keeps no due-date command still composes, and
    /// refuses the write in words rather than throwing.</summary>
    [Fact]
    public async Task A_port_with_no_due_date_command_refuses_without_throwing()
    {
        TaskHandlersDouble port = new ListOnlyTaskItems();

        var result = await port.SetDueAsync(Guid.NewGuid(), Monday, TestContext.Current.CancellationToken);

        var error = Assert.IsType<Failure>(result.Value).Error;
        Assert.Equal("entry.due_unavailable", error.Code);
    }

    private static Task<Result<SetTaskDue.Response>> Handle(InMemoryTaskRepository store, Guid id, DateOnly? dueOn) =>
        new SetTaskDueHandler(store)
            .Handle(new SetTaskDue.Command(id, dueOn), TestContext.Current.CancellationToken);

    /// <summary>Record equality compares the list members by reference, so the lists are
    /// compared by their items here.</summary>
    private sealed class SameEntry : IEqualityComparer<TaskView>
    {
        public bool Equals(TaskView? x, TaskView? y) =>
            x is not null && y is not null
            && x.Title == y.Title
            && x.Body == y.Body
            && x.Status == y.Status
            && x.DueOn == y.DueOn
            && Equals(x.Recurrence, y.Recurrence)
            && x.CompletedOn == y.CompletedOn
            && (x.RepoIds ?? []).SequenceEqual(y.RepoIds ?? [])
            && x.PlannedHours.SequenceEqual(y.PlannedHours)
            && x.DevbookReferences.SequenceEqual(y.DevbookReferences)
            && x.Tags.SequenceEqual(y.Tags);

        public int GetHashCode(TaskView obj) => obj.Id.GetHashCode();
    }

    // Differs from RecordingTaskItems: answers an empty list and throws on every write.
    private sealed class ListOnlyTaskItems : TaskHandlersDouble
    {
        public override Task<IReadOnlyList<TaskView>> ListAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<TaskView>>([]);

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
}
