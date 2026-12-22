using Backlog.Modules.Brain.Contracts;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Brain;

/// <summary>Handles <see cref="AddBook.Command"/>: the write goes to the file through <see cref="IBrainBookShelf"/>, at once, since
/// the pane reads what it did (<see cref="BrainNoteFiles.WriteNowAsync"/>). A host that composes no
/// <see cref="IBrainBookShelf"/> answers the refusal it would have shown.</summary>
/// <param name="shelf">The Brain's store; null in a host without one.</param>
public sealed class AddBookHandler(IBrainBookShelf? shelf = null) : ICommandHandler<AddBook.Command, BrainBookWrite>
{
    public Task<BrainBookWrite> Handle(AddBook.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (shelf is null) return Task.FromResult(BrainBookWrite.Refused(BrainRefusals.NoBrainHere));

        return BrainNoteFiles.WriteNowAsync(nameof(AddBook), token => shelf.AddAsync(command.Draft, token), cancellationToken);
    }
}
