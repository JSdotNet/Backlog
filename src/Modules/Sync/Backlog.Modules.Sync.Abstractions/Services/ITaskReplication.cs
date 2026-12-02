using Backlog.Modules.Sync.Abstractions.DataTransferObjects;

namespace Backlog.Modules.Sync.Abstractions.Services;

/// <summary>What <see cref="ITaskReplication.ApplyAsync"/> did with one task document.</summary>
public enum TaskReplicaOutcome
{
    /// <summary>The copy was a later version than this device's, or this device held none,
    /// and it was written.</summary>
    Written,

    /// <summary>This device already holds that version or a later one. Nothing was written:
    /// the document is this device's own echo, a replayed page, or older.</summary>
    Held,

    /// <summary>The document does not read as a task — a token this build does not know,
    /// a value the aggregate refuses. Nothing was written.</summary>
    Unreadable,
}

/// <summary>What one task document came to: the outcome, and the title and deletion the
/// activity log names it by when it was written.</summary>
public sealed record TaskReplicaResult(TaskReplicaOutcome Outcome, string Title, bool Deleted)
{
    /// <summary>Nothing written: an echo, a replay, or an older copy.</summary>
    public static TaskReplicaResult Held(TaskChange change) =>
        new(TaskReplicaOutcome.Held, change?.Task.Title ?? string.Empty, change?.DeletedAt is not null);

    /// <summary>Nothing written: the document does not read as a task.</summary>
    public static TaskReplicaResult Unreadable(TaskChange change) =>
        new(TaskReplicaOutcome.Unreadable, change?.Task.Title ?? string.Empty, change?.DeletedAt is not null);
}

/// <summary>
/// The port the task exchange reads this device's tasks from and hands other devices' task
/// documents to (local ADR 0074 §2). Work answers it in its adapters: the wire shape is
/// mapped there, and which copy wins is Work's rule (<c>TaskReplicaMerge</c> in
/// <c>Backlog.Modules.Work</c>). The exchange routes the task feed by kind and never looks
/// inside a task.
/// </summary>
public interface ITaskReplication
{
    /// <summary>Every task changed on this device after <paramref name="watermark"/>,
    /// tombstones included, as the documents the push sends, in the order the store lists
    /// them.</summary>
    Task<IReadOnlyList<TaskChange>> ListChangedSinceAsync(
        DateTimeOffset watermark,
        CancellationToken cancellationToken = default);

    /// <summary>Offers a task document that arrived from another device. Written when it is
    /// a later version than this device's copy, or this device holds none; never moves a
    /// task backwards.</summary>
    Task<TaskReplicaResult> ApplyAsync(TaskChange change, CancellationToken cancellationToken = default);
}
