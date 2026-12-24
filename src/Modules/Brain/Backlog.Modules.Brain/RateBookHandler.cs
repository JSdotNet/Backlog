using Backlog.Modules.Brain.Contracts;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Brain;

/// <summary>Handles <see cref="RateBook.Command"/>: the write goes to the file through <see cref="IBrainBookShelf"/>, at once, since
/// the pane reads what it did (<see cref="BrainNoteFiles.WriteNowAsync"/>). A host that composes no
/// <see cref="IBrainBookShelf"/> answers the refusal it would have shown.</summary>
/// <param name="shelf">The Brain's store; null in a host without one.</param>
public sealed class RateBookHandler(IBrainBookShelf? shelf = null) : ICommandHandler<RateBook.Command, BrainBookWrite>
{
    public Task<BrainBookWrite> Handle(RateBook.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (shelf is null) return Task.FromResult(BrainBookWrite.Refused(BrainRefusals.NoBrainHere));

        return BrainNoteFiles.WriteNowAsync(nameof(RateBook), token => shelf.SetRatingAsync(command.Path, command.Rating, token), cancellationToken);
    }
}
