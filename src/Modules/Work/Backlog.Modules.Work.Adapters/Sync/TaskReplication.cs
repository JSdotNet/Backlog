using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using Backlog.Modules.Sync.Abstractions.Services;
using Backlog.Modules.Work.Abstractions.Tasks.Services;
using Backlog.Modules.Work.Tasks;
using Backlog.Modules.Work.Tasks.Services;

using Microsoft.Extensions.Logging;

namespace Backlog.Modules.Work.Adapters.Sync;

/// <summary>
/// Work's answer to the task exchange's port (local ADR 0074 §2): the push reads the tasks
/// changed here through <see cref="ITaskRepository"/> as wire documents, and a pulled
/// document is read by <see cref="TaskReplicaDocuments"/> and offered to
/// <see cref="TaskReplicaMerge"/>, which decides whether it replaces the local task.
/// </summary>
public sealed class TaskReplication : ITaskReplication
{
    private readonly ITaskRepository _tasks;
    private readonly TaskReplicaMerge _merge;

    public TaskReplication(
        ITaskRepository tasks,
        ITaskChangeSignal? changes = null,
        TimeProvider? time = null,
        ILogger<TaskReplicaMerge>? log = null)
    {
        ArgumentNullException.ThrowIfNull(tasks);

        _tasks = tasks;
        _merge = new TaskReplicaMerge(tasks, changes, time, log);
    }

    /// <inheritdoc />
    /// <remarks><see cref="ITaskRepository.ListChangedSinceAsync"/> rather than
    /// <c>ListAsync</c>, because a tombstone has to travel too.</remarks>
    public async Task<IReadOnlyList<TaskChange>> ListChangedSinceAsync(
        DateTimeOffset watermark,
        CancellationToken cancellationToken = default)
    {
        var changed = await _tasks.ListChangedSinceAsync(watermark, cancellationToken).ConfigureAwait(false);

        return [.. changed.Select(TaskReplicaDocuments.ToChange)];
    }

    /// <inheritdoc />
    public async Task<TaskReplicaResult> ApplyAsync(TaskChange change, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(change);

        // Mapped inside the merge, after its decision: an echo about to be discarded costs no
        // parsing, and an unreadable document is reported only when it was going to be written.
        var result = await _merge
            .ApplyAsync(change.Id, change.UpdatedAt, change.DeletedAt, () => TaskReplicaDocuments.ToTaskItem(change), cancellationToken)
            .ConfigureAwait(false);

        return result.Outcome switch
        {
            TaskReplicaMergeOutcome.Written when result.Written is { } task =>
                new TaskReplicaResult(TaskReplicaOutcome.Written, task.Title, task.DeletedAt is not null),
            TaskReplicaMergeOutcome.Unreadable => TaskReplicaResult.Unreadable(change),
            _ => TaskReplicaResult.Held(change),
        };
    }
}
