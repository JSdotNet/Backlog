using Backlog.Modules.Work.Tasks.DomainModels;
using Backlog.Modules.Work.Tasks.Services;

namespace Backlog.Modules.Work.Tasks.UnitTests;

/// <summary>
/// Work's rule for a task copy from another device, read on its own (local ADR 0085 §10). The
/// exchange that routes copies to it is covered end to end in the Sync adapters' suite.
/// </summary>
public sealed class TaskReplicaPrecedenceTests
{
    private static readonly DateTimeOffset Stamp = new(2026, 12, 2, 9, 0, 0, TimeSpan.Zero);

    private static TaskItem Local(DateTimeOffset updatedAt, DateTimeOffset? deletedAt = null)
    {
        var task = new TaskItem("Held here", string.Empty, EntryType.Task);
        task.LoadStamps(updatedAt, deletedAt);
        return task;
    }

    [Fact]
    public void A_copy_of_a_task_this_device_never_held_is_taken()
    {
        Assert.True(TaskReplicaMerge.ShouldApply(Stamp, null, local: null));
    }

    [Fact]
    public void A_later_copy_is_taken_and_an_older_one_refused()
    {
        Assert.True(TaskReplicaMerge.ShouldApply(Stamp.AddSeconds(1), null, Local(Stamp)));
        Assert.False(TaskReplicaMerge.ShouldApply(Stamp.AddSeconds(-1), null, Local(Stamp)));
    }

    [Fact]
    public void The_same_version_is_an_echo_and_writes_nothing()
    {
        Assert.False(TaskReplicaMerge.ShouldApply(Stamp, null, Local(Stamp)));
        Assert.False(TaskReplicaMerge.ShouldApply(Stamp, Stamp, Local(Stamp, Stamp)));
    }

    [Fact]
    public void A_tombstone_of_the_very_version_held_is_taken()
    {
        Assert.True(TaskReplicaMerge.ShouldApply(Stamp, Stamp, Local(Stamp)));
    }
}
