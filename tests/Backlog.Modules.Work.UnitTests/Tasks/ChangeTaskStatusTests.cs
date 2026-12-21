using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.Modules.Work.Contracts.Tasks.DataTransferObjects;
using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.Modules.Work.Tasks;
using Backlog.Modules.Work.Tasks.Domain;
using Backlog.Modules.Work.UnitTests.Tasks.LinkedTasks;

using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.Work.UnitTests.Tasks;

/// <summary>
/// An agent's status change, through the task itself: the command is the spec the task takes,
/// and a move the lifecycle does not draw is refused with the rule's id and writes nothing
/// (<c>.devbook/domain/work/domain.task.invariants.md#invariant-status-changes-follow-the-lifecycle</c>).
/// </summary>
public sealed class ChangeTaskStatusTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 20, 9, 0, 0, TimeSpan.Zero);

    private readonly InMemoryTaskRepository _store = new();
    private readonly RecordingWriteBack _writeBack = new();

    [Fact]
    public async Task A_legal_move_is_saved_and_answered()
    {
        var task = await SeedAsync(EntryStatus.Ready);

        var result = await Handle(new ChangeTaskStatus.Command(task.Id, EntryStatus.InProgress));

        var moved = Assert.IsType<Ok<ChangeTaskStatus.Response>>(result.Value).Value.Entry;
        Assert.Equal(EntryStatus.InProgress, moved.Status);
        Assert.Equal(EntryStatus.InProgress, _store.Entries[task.Id].Status);
        Assert.Equal(new DateOnly(2026, 12, 20), _store.Entries[task.Id].StartedOn);
        Assert.Equal(1, _store.Writes);
    }

    [Fact]
    public async Task A_move_the_lifecycle_does_not_draw_is_refused_and_nothing_is_written()
    {
        var task = await SeedAsync(EntryStatus.Done);

        var result = await Handle(new ChangeTaskStatus.Command(task.Id, EntryStatus.Draft));

        var error = Assert.IsType<Failure>(result.Value).Error;
        Assert.Equal("work.task.status-lifecycle", error.Code);
        Assert.Equal(EntryStatus.Done, _store.Entries[task.Id].Status);
        Assert.Equal(0, _store.Writes);
    }

    /// <summary>Moving a task to the status it has is an answer, not a write: saving would
    /// restamp it and push an edit nobody made to every other device.</summary>
    [Fact]
    public async Task Moving_a_task_to_the_status_it_has_writes_nothing()
    {
        var task = await SeedAsync(EntryStatus.InProgress);
        var stamp = task.UpdatedAt;

        var result = await Handle(new ChangeTaskStatus.Command(task.Id, EntryStatus.InProgress));

        Assert.Equal(EntryStatus.InProgress, Assert.IsType<Ok<ChangeTaskStatus.Response>>(result.Value).Value.Entry.Status);
        Assert.Equal(0, _store.Writes);
        Assert.Equal(stamp, _store.Entries[task.Id].UpdatedAt);
    }

    [Fact]
    public async Task A_missing_task_is_not_found()
    {
        var result = await Handle(new ChangeTaskStatus.Command(Guid.NewGuid(), EntryStatus.Ready));

        Assert.Equal(ErrorType.NotFound, Assert.IsType<Failure>(result.Value).Error.Type);
        Assert.Equal(0, _store.Writes);
    }

    /// <summary>A move built on a version the store no longer holds is refused before the
    /// task is asked; the façade turns the throw into <c>tasks.stale_write</c>.</summary>
    [Fact]
    public async Task A_move_on_an_older_version_is_refused()
    {
        var task = await SeedAsync(EntryStatus.Ready);

        // The handler answers the store's refusal as the stale write the screens and tools read,
        // now that no façade stands between them and it.
        var result = await Handle(new ChangeTaskStatus.Command(task.Id, EntryStatus.InProgress, ExpectedUpdatedAt: Now.AddDays(-1)));

        Assert.Equal(StaleTaskWrites.StaleWrite, Assert.IsType<Failure>(result.Value).Error);

        Assert.Equal(EntryStatus.Ready, _store.Entries[task.Id].Status);
        Assert.Equal(0, _store.Writes);
    }

    /// <summary>As the text save does: finishing a linked task asks its source to finish the
    /// item too, after the save.</summary>
    [Fact]
    public async Task Finishing_a_linked_task_asks_the_source_to_finish_it()
    {
        var task = await SeedAsync(EntryStatus.InProgress, Linked());

        await Handle(new ChangeTaskStatus.Command(task.Id, EntryStatus.Done));

        Assert.Equal([task.Id], _writeBack.Requested);
    }

    /// <summary>Reopening a finished linked task takes back the refusal its last write-back
    /// carried, so finishing it again asks afresh.</summary>
    [Fact]
    public async Task Reopening_a_linked_task_clears_its_write_back_refusal()
    {
        var task = await SeedAsync(EntryStatus.Done, Linked() with { WriteBackRefusal = "GitHub refused (403)" });

        await Handle(new ChangeTaskStatus.Command(task.Id, EntryStatus.InProgress));

        Assert.Null(_store.Entries[task.Id].SourceRef!.WriteBackRefusal);
        Assert.Empty(_writeBack.Requested);
    }

    /// <summary>A refused move asks the source nothing and keeps the refusal the task carried.</summary>
    [Fact]
    public async Task A_refused_move_of_a_linked_task_asks_nothing_and_keeps_its_refusal()
    {
        var task = await SeedAsync(EntryStatus.Done, Linked() with { WriteBackRefusal = "GitHub refused (403)" });

        await Handle(new ChangeTaskStatus.Command(task.Id, EntryStatus.Draft));

        Assert.Equal("GitHub refused (403)", _store.Entries[task.Id].SourceRef!.WriteBackRefusal);
        Assert.Empty(_writeBack.Requested);
        Assert.Equal(0, _store.Writes);
    }

    /// <summary>The spec names the task it moves; handed to another task, it is a caller's
    /// mistake, not a refusal, and the task is left as it was.</summary>
    [Fact]
    public void A_spec_naming_another_task_is_a_mistake_the_task_will_not_act_on()
    {
        var task = new TaskItem("Write release notes", string.Empty, EntryType.Task);

        Assert.Throws<ArgumentException>(() =>
            task.ChangeStatus(new ChangeTaskStatus.Command(Guid.NewGuid(), EntryStatus.Ready), new DateOnly(2026, 12, 20)));
        Assert.Equal(EntryStatus.Draft, task.Status);
    }

    private static SourceRef Linked() =>
        new("github", "JSdotNet/Backlog", "I_1", "https://github.com/JSdotNet/Backlog/issues/1", "#1", null, "open", Now);

    private async Task<TaskItem> SeedAsync(EntryStatus status, SourceRef? source = null)
    {
        var task = new TaskItem("Write release notes", string.Empty, EntryType.Task);
        task.OverrideStatus(status, DateOnly.FromDateTime(Now.Date));
        if (source is not null) task.SetSourceRef(source);
        await _store.SaveAsync(task, TestContext.Current.CancellationToken);
        _store.Writes = 0;
        return task;
    }

    private Task<Result<ChangeTaskStatus.Response>> Handle(ChangeTaskStatus.Command command) =>
        new ChangeTaskStatusHandler(_store, _writeBack, new FakeTimeProvider(Now))
            .Handle(command, TestContext.Current.CancellationToken);
}
