using Backlog.Modules.Brain.Contracts;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Brain;

/// <summary>Handles <see cref="AppendJournalEntry.Command"/>: the write goes to the file through <see cref="IBrainJournal"/>, at once, since
/// the pane reads what it did (<see cref="BrainNoteFiles.WriteNowAsync"/>). A host that composes no
/// <see cref="IBrainJournal"/> answers the refusal it would have shown.</summary>
/// <param name="journal">The Brain's store; null in a host without one.</param>
public sealed class AppendJournalEntryHandler(IBrainJournal? journal = null) : ICommandHandler<AppendJournalEntry.Command, BrainJournalAppend>
{
    public Task<BrainJournalAppend> Handle(AppendJournalEntry.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (journal is null) return Task.FromResult(new BrainJournalAppend(null, false, BrainRefusals.NoBrainHere));

        return BrainNoteFiles.WriteNowAsync(nameof(AppendJournalEntry), token => journal.AppendAsync(command.Entry, token), cancellationToken);
    }
}
