using Backlog.Modules.Brain.Contracts;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Brain;

/// <summary>
/// Handles <see cref="WriteNote.Command"/> through the Brain's one <see cref="IBrainNoteWriter"/>, at once,
/// and tried again when asked to and the writer can plan (<see cref="BrainNoteFiles.WriteNoteRetriedAsync"/>). A host without a writer refuses.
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

        return command.Retried && writer is IBrainNotePlanner planner
            ? BrainNoteFiles.WriteNoteRetriedAsync(nameof(WriteNote), planner, command.Draft, clock, cancellationToken)
            : BrainNoteFiles.WriteNowAsync(nameof(WriteNote), token => writer.WriteAsync(command.Draft, token), cancellationToken);
    }
}
