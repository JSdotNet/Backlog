using Backlog.Modules.Inbox.Abstractions;
using Backlog.Modules.Inbox.Abstractions.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Inbox.Features.DeleteItem;

/// <summary>Deletes an item for good — the triage outcome that, unlike
/// archiving, keeps nothing. The app confirms before it gets here.</summary>
[OutsideUnitOfWork("The item's attachment folder is removed from disk after its row is deleted.")]
public sealed record DeleteItemCommand(Guid Id);

/// <summary>
/// Deletes an item (.devbook/domain/inbox/features.md#delete): a replica item the phone may still offer keeps
/// its acknowledgement for the outbox, any other leaves its id behind so a feed or import does not bring it back.
/// The file folder goes too unless the item was routed (the task still points there); it is removed after
/// the row, so a run that dies half way leaves stray files rather than an item whose files are gone.
/// </summary>
public sealed class DeleteItemCommandHandler(
    IInboxItemRepository items,
    TimeProvider clock,
    IInboxAttachmentFiles? attachmentFiles = null)
    : ICommandHandler<DeleteItemCommand, Result>
{
    public async Task<Result> Handle(DeleteItemCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var item = await items.GetAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (item is null) return Result.Failure(InboxErrors.ItemNotFound);

        // The delete leaves its before-image in the journal (local ADR 0086 §7), so
        // restoring this change set brings the item back.
        using var change = TriageChangeSet.Begin(item.Title);

        var refused = item.Delete(clock.GetUtcNow()).AsInvalidTransition();
        if (refused is Failure) return refused;

        await items.DeleteAsync(item, cancellationToken).ConfigureAwait(false);

        if (attachmentFiles is not null && !item.IsRouted && item.Attachments.Count > 0)
        {
            await attachmentFiles.RemoveFolderAsync(item.Id, cancellationToken).ConfigureAwait(false);
        }

        return Result.Success();
    }
}
