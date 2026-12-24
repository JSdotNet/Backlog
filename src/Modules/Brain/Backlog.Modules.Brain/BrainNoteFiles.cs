using Backlog.Modules.Brain.Contracts;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Brain;

/// <summary>
/// Writes a Brain use case's note, at once and outside any unit of work. A sender that acts on the note
/// being there asks for a failed write to be tried again (<see cref="WriteNoteRetriedAsync"/>).
/// </summary>
/// <remarks>Decision: local ADR 0086 §5, local ADR 0085 §6.</remarks>
internal static class BrainNoteFiles
{
    /// <summary>
    /// Writes through <paramref name="write"/> at once, answering what it answered. Inside a unit of
    /// work the note would outlive a rollback, so the command is refused.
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
    /// Writes <paramref name="draft"/> at once, a failed write tried again as
    /// <see cref="UnitOfWork.RetriedAsync"/> does. Only a folder that cannot be written is tried again: a
    /// refusal — no title, no Brain, no such area — is answered at once.
    /// </summary>
    /// <param name="useCase">The use case's name, for the refusal inside a unit of work.</param>
    /// <param name="writer">The Brain's note writer.</param>
    /// <param name="draft">The note.</param>
    /// <param name="clock">Times the pause between tries; the system's when null.</param>
    /// <param name="cancellationToken">Cancels the write; nothing is tried again after it.</param>
    /// <returns>What the write did.</returns>
    /// <exception cref="IOException">The folder could still not be written at the last try; the message
    /// says so in words for the person.</exception>
    /// <exception cref="InvalidOperationException">A unit of work is current.</exception>
    public static Task<BrainNoteWrite> WriteNoteRetriedAsync(
        string useCase, IBrainNotePlanner writer, BrainNoteDraft draft, TimeProvider? clock, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(draft);

        return WriteNowAsync(useCase, TriedAgainAsync, cancellationToken);

        async Task<BrainNoteWrite> TriedAgainAsync(CancellationToken cancellation)
        {
            // One plan for every try, so a later try finishes what an earlier one left at the name it chose.
            BrainNotePlan? plan = null;
            BrainNoteWrite? written = null;
            await UnitOfWork.RetriedAsync(async token =>
            {
                if (plan is null or { Unwritable: true }) plan = writer.Plan(draft);
                if (plan.Unwritable) throw new IOException(plan.Error);

                try
                {
                    written = await writer.WritePlannedAsync(plan, token).ConfigureAwait(false);
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    throw new IOException(CouldNotWrite(plan.Target!, exception), exception);
                }
            }, clock, cancellation).ConfigureAwait(false);

            return written!;
        }
    }

    /// <summary>What a write into <paramref name="target"/>, a folder from the Brain's root, says when the folder refused it.</summary>
    public static string CouldNotWrite(string target, Exception exception) => $"Could not write the note into {target}: {exception.Message}";
}

/// <summary>A note writer that can choose a note's name once and try its write more than once
/// (<see cref="BrainNoteFiles.WriteNoteRetriedAsync"/>).</summary>
internal interface IBrainNotePlanner
{
    /// <summary>Where the note would be written now, or why it would not.</summary>
    BrainNotePlan Plan(BrainNoteDraft draft);

    /// <summary>Writes the planned note; idempotent, since a failed try is made again.</summary>
    Task<BrainNoteWrite> WritePlannedAsync(BrainNotePlan plan, CancellationToken cancellationToken);
}

/// <summary>A planned note: its path from the Brain's root, its area, the file it will be and its
/// text; or, with <paramref name="Error"/>, why none will be written.</summary>
/// <param name="Target">The note's folder from the Brain's root, for the next free name.</param>
/// <param name="Stem">The note's file name before any <c>-2</c> and its extension.</param>
internal sealed record BrainNotePlan(
    string? RelativePath, string? Area, string? FullPath, string? Text, string? Error, string? Target = null, string? Stem = null)
{
    /// <summary>Whether <see cref="Error"/> is a folder that could not be made, which a later plan may find mended.</summary>
    public bool Unwritable { get; init; }

    /// <summary>The file a try made and did not see through, whole or part, unless it was deleted again; null when there is none.</summary>
    public (string Path, string Relative)? Left { get; set; }

    public static BrainNotePlan Refused(string error) => new(null, null, null, null, error);
}
