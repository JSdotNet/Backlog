using Backlog.Modules.Brain.Contracts;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Brain;

/// <summary>Handles <see cref="JournalInboxNote.Command"/>: the write goes to the file through <see cref="IBrainInbox"/>, at once, since
/// the pane reads what it did (<see cref="BrainNoteFiles.WriteNowAsync"/>). A host that composes no
/// <see cref="IBrainInbox"/> answers the refusal it would have shown.</summary>
/// <param name="inbox">The Brain's store; null in a host without one.</param>
public sealed class JournalInboxNoteHandler(IBrainInbox? inbox = null) : ICommandHandler<JournalInboxNote.Command, BrainInboxMove>
{
    public Task<BrainInboxMove> Handle(JournalInboxNote.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (inbox is null) return Task.FromResult(BrainInboxMove.Refused(BrainRefusals.NoBrainHere));

        return BrainNoteFiles.WriteNowAsync(nameof(JournalInboxNote), token => inbox.JournalAsync(command.NotePath, token), cancellationToken);
    }
}
