using System.Runtime.CompilerServices;

using Backlog.Modules.Brain.Contracts;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Brain;

/// <summary>
/// How a Brain use case writes its note. A note is a file, which no transaction holds, so a Brain
/// command runs in no unit of work of its own: sent alone — by the pane, or an agent's tool — it
/// writes at once and answers what the write did, as before it was a use case. Sent from inside
/// another command's unit of work — To Brain, a harvested Talk note — the write waits until that
/// unit of work commits, runs in the order it was asked, and is tried again
/// (<see cref="UnitOfWork.AfterCommitAsync"/>); the use case answers what it planned, so only a
/// write that can be planned is sent that way.
/// </summary>
/// <remarks>Decision: local ADR 0086 §5, local ADR 0085 §6.</remarks>
internal static class BrainNoteFiles
{
    // The names the plans of each open unit of work took, so two notes of one command with the same
    // title get two names although neither is on the disk yet.
    private static readonly ConditionalWeakTable<UnitOfWork, HashSet<string>> s_reserved = [];

    /// <summary>
    /// Writes through <paramref name="write"/> at once when no unit of work is current, answering
    /// what it answered. Inside one, a use case whose answer is read from the write cannot wait for
    /// the commit, and is refused.
    /// </summary>
    /// <param name="useCase">The use case's name, for the refusal.</param>
    /// <param name="write">The write.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <exception cref="InvalidOperationException">A unit of work is current.</exception>
    public static Task<T> WriteNowAsync<T>(string useCase, Func<CancellationToken, Task<T>> write, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(write);

        if (UnitOfWork.Current is not null)
        {
            throw new InvalidOperationException(
                $"{useCase} answers what its write did, so it is sent alone, never from inside another command's unit of work.");
        }

        return write(cancellationToken);
    }

    /// <summary>
    /// Writes <paramref name="draft"/>: at once through <paramref name="writer"/> when no unit of work
    /// is current; otherwise planned now — every refusal said now — and written once the unit of work
    /// commits, in order, tried again, through the writer's planned write.
    /// </summary>
    /// <param name="writer">The Brain's note writer.</param>
    /// <param name="draft">The note.</param>
    /// <param name="cancellationToken">Cancels a write made at once.</param>
    /// <returns>What the write did, or, after a commit, what it will do.</returns>
    public static async Task<BrainNoteWrite> WriteNoteAsync(IBrainNoteWriter writer, BrainNoteDraft draft, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(draft);

        if (UnitOfWork.Current is not { } work) return await writer.WriteAsync(draft, cancellationToken).ConfigureAwait(false);

        if (writer is not IBrainNotePlanner planner)
        {
            return BrainNoteWrite.Refused("This Brain cannot write a note after the change that asks for it is saved.");
        }

        var reserved = s_reserved.GetValue(work, _ => new HashSet<string>(StringComparer.OrdinalIgnoreCase));
        BrainNotePlan plan;
        lock (reserved)
        {
            plan = planner.Plan(draft, reserved);
            if (plan.FullPath is { } path) reserved.Add(path);
        }

        if (plan.Error is { } error) return BrainNoteWrite.Refused(error);

        await UnitOfWork.AfterCommitAsync(async token =>
        {
            var written = await planner.WritePlannedAsync(plan, token).ConfigureAwait(false);
            if (written.Error is { } refused) throw new IOException(refused);
        }, cancellationToken).ConfigureAwait(false);

        return BrainNoteWrite.To(plan.RelativePath!, plan.Area);
    }
}

/// <summary>A note writer that can plan a write now and make it later, after a commit
/// (<see cref="BrainNoteFiles.WriteNoteAsync"/>).</summary>
internal interface IBrainNotePlanner
{
    /// <summary>Where the note would be written now, every name in <paramref name="reserved"/> taken, or why it would not.</summary>
    BrainNotePlan Plan(BrainNoteDraft draft, ISet<string> reserved);

    /// <summary>Writes the planned note; idempotent, since a failed try is made again.</summary>
    Task<BrainNoteWrite> WritePlannedAsync(BrainNotePlan plan, CancellationToken cancellationToken);
}

/// <summary>A planned note: its path from the Brain's root, its area, the file it will be and its
/// text; or, with <paramref name="Error"/>, why none will be written.</summary>
internal sealed record BrainNotePlan(string? RelativePath, string? Area, string? FullPath, string? Text, string? Error)
{
    public static BrainNotePlan Refused(string error) => new(null, null, null, null, error);
}
