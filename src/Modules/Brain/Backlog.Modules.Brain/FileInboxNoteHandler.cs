using Backlog.Modules.Brain.Contracts;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Brain;

/// <summary>Handles <see cref="FileInboxNote.Command"/>: the write goes to the file through <see cref="IBrainInbox"/>, at once, since
/// the pane reads what it did (<see cref="BrainNoteFiles.WriteNowAsync"/>). A host that composes no
/// <see cref="IBrainInbox"/> answers the refusal it would have shown.</summary>
/// <param name="inbox">The Brain's store; null in a host without one.</param>
public sealed class FileInboxNoteHandler(IBrainInbox? inbox = null) : ICommandHandler<FileInboxNote.Command, BrainInboxMove>
{
    public Task<BrainInboxMove> Handle(FileInboxNote.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (inbox is null) return Task.FromResult(BrainInboxMove.Refused(BrainRefusals.NoBrainHere));

        return BrainNoteFiles.WriteNowAsync(nameof(FileInboxNote), token => inbox.FileAsync(command.NotePath, command.Folder, token), cancellationToken);
    }
}
