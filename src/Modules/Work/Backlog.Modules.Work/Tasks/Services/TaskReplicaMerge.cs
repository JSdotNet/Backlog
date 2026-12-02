using Backlog.Modules.Work.Abstractions.Tasks.Services;
using Backlog.Modules.Work.Tasks.DomainModels;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Backlog.Modules.Work.Tasks.Services;

/// <summary>What <see cref="TaskReplicaMerge.ApplyAsync"/> did with one copy.</summary>
public enum TaskReplicaMergeOutcome
{
    /// <summary>The copy was a later version, or this device held none, and it was saved.</summary>
    Written,

    /// <summary>This device holds that version or a later one; nothing was saved.</summary>
    Held,

    /// <summary>The copy does not read as a task; nothing was saved.</summary>
    Unreadable,
}

/// <summary>What one copy came to, and the task that was saved when it was.</summary>
public readonly record struct TaskReplicaMergeResult(TaskReplicaMergeOutcome Outcome, TaskItem? Written);

/// <summary>
/// Work's rule for a task that arrived from another device: the one place a remote copy
/// overwrites the local task, and the only caller of <see cref="ITaskRepository.SaveAsync"/>
/// for one (local ADR 0074 §3). The wire shape is its adapters'; which copy wins is decided
/// here.
/// <para>
/// <b>A pull may never move a task backwards</b> — the rule the replica applies to a push
/// (<c>TaskChangePrecedence</c> in the Sync module), restated in <see cref="ShouldApply"/>
/// over the local aggregate. The copy is taken when it is strictly later by
/// <c>UpdatedAt</c>, or is a tombstone of the very version held; an identical version is
/// this device's own echo or a replayed page and saves nothing, which is what keeps a pull
/// idempotent. An older copy is refused whatever the push watermark says about the local
/// task: since the replica refuses a push that is not a later version, the feed can hand a
/// device an older copy of a task it pushed only when something has gone wrong, and taking
/// it un-completed a task on the very machine that completed it (.devbook/arc42/adr/0005,
/// amendment of 2026-09-18).
/// </para>
/// <para>
/// <b>Tombstones.</b> The local side is read through
/// <see cref="ITaskRepository.GetIncludingDeletedAsync"/>, never <c>GetAsync</c>, which
/// answers null for a task deleted here and a task never seen here alike: a merge that could
/// not tell them apart would read an un-pushed local deletion as an absence.
/// </para>
/// <para>
/// <b>A copy this build cannot read is skipped, never thrown.</b> The copy is read after the
/// decision, so an echo costs no parsing, and a token this build has no member for throws
/// <see cref="FormatException"/> or <see cref="ArgumentException"/>, answered as
/// <see cref="TaskReplicaMergeOutcome.Unreadable"/>: a throw would leave the pull cursor on
/// that page and replay it for ever.
/// </para>
/// <para>
/// <b>An occurrence a remote tick finished spawns its successor</b>, exactly as the desktop's
/// own save does (<c>.devbook/arc42/06-runtime-view.md#mobile-my-day-and-task-push</c>): only
/// the step from unticked to ticked, read against the local copy from before the write, and
/// once by the successor's id (<see cref="OccurrenceSpawning.SuccessorId"/>).
/// </para>
/// </summary>
public sealed partial class TaskReplicaMerge(
    ITaskRepository tasks,
    ITaskChangeSignal? changes = null,
    TimeProvider? time = null,
    ILogger<TaskReplicaMerge>? log = null)
{
    private readonly ITaskRepository _tasks = tasks ?? throw new ArgumentNullException(nameof(tasks));

    /// <summary>The signal the repository raises on every write, held only to be silenced: a
    /// copy from the replica is not a local change, and a loop that heard it as one would start
    /// a cycle on the heels of every cycle that received anything.</summary>
    private readonly ITaskChangeSignal? _changes = changes;

    private readonly TimeProvider _time = time ?? TimeProvider.System;

    private readonly ILogger _log = log ?? NullLogger<TaskReplicaMerge>.Instance;

    /// <summary>
    /// Whether a copy stamped <paramref name="updatedAt"/> and <paramref name="deletedAt"/>
    /// replaces <paramref name="local"/>. Word for word the replica's
    /// <c>TaskChangePrecedence.Supersedes</c>, over the local aggregate: a version the service
    /// would refuse to take from this device is one this device refuses to take from it.
    /// </summary>
    public static bool ShouldApply(DateTimeOffset updatedAt, DateTimeOffset? deletedAt, TaskItem? local)
    {
        if (local is null) return true;

        if (updatedAt != local.UpdatedAt)
        {
            return updatedAt > local.UpdatedAt;
        }

        // Same stamp: only a deletion of the very version held says anything new. A
        // tombstone and the live task it replaced can share an UpdatedAt only if one of
        // them never happened, so the pair is read together.
        return deletedAt is not null && local.DeletedAt is null;
    }

    /// <summary>
    /// Saves the copy of task <paramref name="id"/> when <see cref="ShouldApply"/> takes it.
    /// <paramref name="read"/> builds the aggregate and is called only then; a
    /// <see cref="FormatException"/> or <see cref="ArgumentException"/> it throws is the copy
    /// being unreadable.
    /// </summary>
    public async Task<TaskReplicaMergeResult> ApplyAsync(
        Guid id,
        DateTimeOffset updatedAt,
        DateTimeOffset? deletedAt,
        Func<TaskItem> read,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(read);

        var local = await _tasks.GetIncludingDeletedAsync(id, cancellationToken).ConfigureAwait(false);

        if (!ShouldApply(updatedAt, deletedAt, local)) return new(TaskReplicaMergeOutcome.Held, null);

        TaskItem task;

        try
        {
            task = read();
        }
        catch (Exception failure) when (failure is FormatException or ArgumentException)
        {
            LogTaskSkipped(_log, failure, id);

            return new(TaskReplicaMergeOutcome.Unreadable, null);
        }

        // Not subject to the store's stale-write check: the aggregate was built here, no
        // store handed it out, so it carries no LoadedUpdatedAt and is written
        // unconditionally. Whether it may replace the local copy was decided above. Inside a
        // suppression, so the write is not announced as this machine's own edit.
        using (_changes?.Suppress())
        {
            await _tasks.SaveAsync(task, cancellationToken).ConfigureAwait(false);
        }

        await SpawnOccurrenceAsync(local, task, cancellationToken).ConfigureAwait(false);

        return new(TaskReplicaMergeOutcome.Written, task);
    }

    /// <summary>Runs Occurrence Spawning when the copy just written ticked off a repeating task
    /// this machine held unticked. A task never seen here arriving ticked is a record of
    /// something done, not an occurrence finishing now, so a fresh device pulling a whole
    /// history spawns nothing. The successor is saved outside the suppression: it is this
    /// machine's own write and has to be pushed.</summary>
    private async Task SpawnOccurrenceAsync(TaskItem? local, TaskItem written, CancellationToken cancellationToken)
    {
        if (local is null || local.IsCompleted || local.DeletedAt is not null) return;

        var successor = await OccurrenceSpawning.SpawnAsync(written, _tasks, _time, cancellationToken).ConfigureAwait(false);

        if (successor is not null)
        {
            LogOccurrenceSpawned(_log, successor.Id, written.Id);
        }
    }

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Skipping task {TaskId} from the replica: this build cannot read the document. "
            + "It will be offered again the next time the replica hands it out.")]
    private static partial void LogTaskSkipped(ILogger logger, Exception exception, Guid taskId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Spawned occurrence {SuccessorId} of repeating task {TaskId}, ticked off on another device.")]
    private static partial void LogOccurrenceSpawned(ILogger logger, Guid successorId, Guid taskId);
}
