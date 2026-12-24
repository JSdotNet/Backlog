using Backlog.Modules.Work.Tasks.Domain;
using Backlog.SharedKernel.Handlers;

using Microsoft.Extensions.DependencyInjection;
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
/// for one (local ADR 0085 §10). <see cref="ShouldApply"/> takes a copy strictly later by
/// <c>UpdatedAt</c> or a tombstone of the version held; an identical one saves nothing.
/// </summary>
/// <remarks>Rule: .devbook/domain/sync/domain.md#change-precedence
/// <para>The local side is read including deleted tasks, so an un-pushed deletion is no
/// absence; an unreadable copy is skipped, not thrown, so the pull never replays its page.
/// A remote tick spawns the successor as the desktop's save does (<see cref="OccurrenceSpawning"/>).</para></remarks>
public sealed partial class TaskReplicaMerge(
    ITaskRepository tasks,
    IServiceScopeFactory? scopes = null,
    TimeProvider? time = null,
    ILogger<TaskReplicaMerge>? log = null)
{
    private readonly ITaskRepository _tasks = tasks ?? throw new ArgumentNullException(nameof(tasks));

    /// <summary>Where the handlers of a spawned occurrence's events are resolved, since a merge runs
    /// in no command; null in a composition with none, which hands none on.</summary>
    private readonly IServiceScopeFactory? _scopes = scopes;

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
        // unconditionally. Whether it may replace the local copy was decided above. It
        // carries no event either (LoadStamps), so it is not heard as this machine's own edit:
        // a loop that heard it would start a cycle after every cycle that received anything.
        await _tasks.SaveAsync(task, cancellationToken).ConfigureAwait(false);

        await SpawnOccurrenceAsync(local, task, cancellationToken).ConfigureAwait(false);

        return new(TaskReplicaMergeOutcome.Written, task);
    }

    /// <summary>Runs Occurrence Spawning when the copy just written ticked off a repeating task
    /// this machine held unticked. A task never seen here arriving ticked is a record of
    /// something done, not an occurrence finishing now, so a fresh device pulling a whole
    /// history spawns nothing. The successor is this machine's own write and has to be pushed,
    /// so its events are handed on.</summary>
    private async Task SpawnOccurrenceAsync(TaskItem? local, TaskItem written, CancellationToken cancellationToken)
    {
        if (local is null || local.IsCompleted || local.DeletedAt is not null) return;

        Task<TaskItem?> Spawn() => OccurrenceSpawning.SpawnAsync(written, _tasks, _time, cancellationToken);
        var successor = await (_scopes is null ? Spawn() : WriteOutsideCommand.RunAsync(_scopes, Spawn)).ConfigureAwait(false);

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
