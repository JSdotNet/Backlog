using Backlog.Modules.Brain.Contracts;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Brain;

/// <summary>
/// Handles <see cref="WriteNote.Command"/> through the Brain's one <see cref="IBrainNoteWriter"/>: at once
/// when sent alone, as the pane's Capture sends it; after the unit of work of the command that sent it
/// commits, in order and tried again, when sent from inside one, as To Brain sends it
/// (<see cref="BrainNoteFiles.WriteNoteAsync"/>); at once and tried again when sent alone and asked to, as a
/// harvested Talk note is (<see cref="BrainNoteFiles.WriteNoteRetriedAsync"/>). A host without a writer refuses.
/// </summary>
/// <remarks>Rule: .devbook/domain/brain/features.md#capture-into-the-brain</remarks>
/// <param name="writer">The note writer; null in a host without Capture.</param>
/// <param name="clock">Times the pause between tries; the system's when null.</param>
public sealed class WriteNoteHandler(IBrainNoteWriter? writer = null, TimeProvider? clock = null) : ICommandHandler<WriteNote.Command, BrainNoteWrite>
{
    public Task<BrainNoteWrite> Handle(WriteNote.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (writer is null) return Task.FromResult(BrainNoteWrite.Refused(BrainRefusals.NoBrainHere));

        return command.Retried
            ? BrainNoteFiles.WriteNoteRetriedAsync(writer, command.Draft, clock, cancellationToken)
            : BrainNoteFiles.WriteNoteAsync(writer, command.Draft, cancellationToken);
    }
}
