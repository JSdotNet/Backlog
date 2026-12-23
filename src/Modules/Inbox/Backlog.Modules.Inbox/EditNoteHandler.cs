using Backlog.Modules.Inbox.Contracts;
using Backlog.Modules.Inbox.Domain;
using Backlog.Modules.Inbox.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Inbox;

public sealed class EditNoteHandler(IInboxItemRepository items, TimeProvider clock)
    : ICommandHandler<EditNote.Command, Result>
{
    public async Task<Result> Handle(EditNote.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (string.IsNullOrWhiteSpace(command.Title)) return Result.Failure(InboxErrors.ItemNeedsTitle);

        var item = await items.GetAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (item is null) return Result.Failure(InboxErrors.ItemNotFound);
        if (!item.IsNote) return Result.Failure(InboxErrors.NotANote);

        // Labelled by the title before the edit: the note as the person found it.
        using var change = TriageChangeSet.BeginEdit(item.Title);

        var refused = item.EditNote(command, clock.GetUtcNow()).AsInvalidTransition();
        if (refused is Failure) return refused;

        await items.SaveAsync(item, cancellationToken).ConfigureAwait(false);

        return Result.Success();
    }
}
