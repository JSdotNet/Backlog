using System.Security.Cryptography;
using System.Text;

using Backlog.Modules.Work.Tasks.DomainModels;
using Backlog.SharedKernel.Changes;

using JSdotNet.Domain.Rules;

namespace Backlog.Modules.Work.Tasks.Services;

/// <summary>
/// Occurrence Spawning (<c>.devbook/domain/work/domain.md#occurrence-spawning</c>):
/// the one place a ticked repeating task gets its next occurrence, whichever machine
/// saw the tick — the desktop's own save or the replica merge. The successor's id is
/// derived (<see cref="SuccessorId"/>), so every machine makes the same one, once; a
/// deleted successor stays deleted, as that is how the person stopped the repeat.
/// </summary>
/// <remarks>Rule: .devbook/domain/work/domain.invariants.md#invariant-an-occurrence-has-at-most-one-successor</remarks>
public static class OccurrenceSpawning
{
    /// <summary>Prefixed onto the occurrence's id before it is hashed, so the
    /// successor's id cannot collide with a hash any other rule takes of the
    /// same id.</summary>
    private const string Namespace = "backlog:occurrence-successor:";

    /// <summary>
    /// Each occurrence of a repeating task gets at most one successor, whichever device spawns
    /// it and however many ticks reach it (<c>.devbook/domain/work/domain.invariants.md#occurrence-spawning</c>,
    /// local ADR 0079). Asked by <see cref="SpawnAsync"/> of the task this machine already holds
    /// under the occurrence's <see cref="SuccessorId"/>, live or deleted: it allows a spawn only
    /// when there is none.
    /// </summary>
    public static readonly Guard<TaskItem?> AnOccurrenceHasAtMostOneSuccessor =
        Rule.Guard<TaskItem?>(
            "work.occurrence-spawning.an-occurrence-has-at-most-one-successor",
            existing => existing is null,
            existing => $"The occurrence already has its successor {existing!.Id}.");

    /// <summary>
    /// The id of the occurrence that follows <paramref name="occurrenceId"/>. The
    /// same input gives the same id on every machine: the first sixteen bytes of
    /// a SHA-256 over the namespace and the id, marked as an RFC 9562 version 8
    /// (custom) UUID so it never reads as a random or time-based one.
    /// </summary>
    public static Guid SuccessorId(Guid occurrenceId)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(Namespace + occurrenceId.ToString("D")));
        var bytes = hash.AsSpan(0, 16).ToArray();

        bytes[6] = (byte)((bytes[6] & 0x0F) | 0x80);
        bytes[8] = (byte)((bytes[8] & 0x3F) | 0x80);

        return new Guid(bytes, bigEndian: true);
    }

    /// <summary>
    /// Spawns the next occurrence of <paramref name="completed"/> and saves it, or
    /// answers null when none is owed: the task is not ticked, carries no repeat,
    /// is deleted, or its successor already exists here. The caller decides the tick
    /// is new, and saves the completion first so a failure here cannot lose it.
    /// </summary>
    public static async Task<TaskItem?> SpawnAsync(
        TaskItem completed,
        ITaskRepository tasks,
        TimeProvider? clock = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(completed);
        ArgumentNullException.ThrowIfNull(tasks);

        if (!completed.IsCompleted || completed.Recurrence is null || completed.DeletedAt is not null) return null;

        var existing = await tasks
            .GetIncludingDeletedAsync(SuccessorId(completed.Id), cancellationToken)
            .ConfigureAwait(false);

        if (AnOccurrenceHasAtMostOneSuccessor.Enforce(existing) is Failure) return null;

        var successor = RecurrencePolicy.NextOccurrence(completed, clock);

        // The successor is the system's change set, not the tick's (local ADR 0071
        // §2): taking back the tick a person made, or the page a sync applied, does
        // not decide whether the next occurrence stays.
        using (ChangeContext.Begin(ChangeActor.System, "spawning the next occurrence"))
        {
            await tasks.SaveAsync(successor, cancellationToken).ConfigureAwait(false);
        }

        return successor;
    }
}
