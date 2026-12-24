using Backlog.Modules.Inbox.Contracts;
using Backlog.Modules.Inbox.Contracts.Services;
using Backlog.Modules.Inbox.Domain;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Inbox;

/// <summary>
/// Reads a file the item says is on this machine. A file that is not — still
/// waiting, failed, or deleted from the folder by hand since — answers
/// <c>inbox.attachment.not_downloaded</c>, and the pane draws the row without a
/// picture rather than a broken one.
/// </summary>
public sealed class ReadAttachmentHandler(IInboxReads reads, IInboxAttachmentFiles? attachmentFiles = null)
    : IQueryHandler<ReadAttachment.Query, Result<byte[]>>
{
    public async Task<Result<byte[]>> Handle(ReadAttachment.Query query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        var found = await reads.DownloadedAttachmentPathAsync(query.Id, query.AttachmentId, cancellationToken).ConfigureAwait(false);
        return found switch
        {
            Ok<string>(var localPath) => await ReadAsync(localPath).ConfigureAwait(false),
            Failure failure => failure,
        };

        async Task<Result<byte[]>> ReadAsync(string localPath)
        {
            if (attachmentFiles is null) return Result.Failure<byte[]>(InboxErrors.AttachmentsUnavailable);

            var bytes = await attachmentFiles.ReadAsync(localPath, cancellationToken).ConfigureAwait(false);

            return bytes is null
                ? Result.Failure<byte[]>(InboxErrors.AttachmentNotDownloaded)
                : Result.Success(bytes);
        }
    }
}

/// <summary>The look-up the read and the open share: the item, the file on it,
/// and that the file is on this machine.</summary>
internal static class DownloadedAttachment
{
    public static async Task<Result<InboxAttachment>> FindAsync(
        IInboxItemRepository items,
        Guid itemId,
        Guid attachmentId,
        CancellationToken cancellationToken)
    {
        var item = await items.GetAsync(itemId, cancellationToken).ConfigureAwait(false);
        if (item is null) return Result.Failure<InboxAttachment>(InboxErrors.ItemNotFound);

        var attachment = item.Attachments.FirstOrDefault(candidate => candidate.Id == attachmentId);
        if (attachment is null) return Result.Failure<InboxAttachment>(InboxErrors.AttachmentNotFound);
        if (!attachment.IsDownloaded) return Result.Failure<InboxAttachment>(InboxErrors.AttachmentNotDownloaded);

        return Result.Success(attachment);
    }
}
