using Backlog.Modules.Inbox.Contracts;
using Backlog.Modules.Inbox.Contracts.Services;
using Backlog.Modules.Inbox.Domain;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Inbox;

/// <summary>Hands the file to the operating system. Nothing about the item
/// changes; the command exists so the pane never learns where the file is.</summary>
public sealed class OpenAttachmentHandler(IInboxItemRepository items, IInboxAttachmentFiles? attachmentFiles = null)
    : ICommandHandler<OpenAttachment.Command, Result>
{
    public async Task<Result> Handle(OpenAttachment.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var found = await DownloadedAttachment.FindAsync(items, command.Id, command.AttachmentId, cancellationToken).ConfigureAwait(false);
        return found switch
        {
            Ok<InboxAttachment>(var attachment) => Opened(attachment),
            Failure failure => failure,
        };

        Result Opened(InboxAttachment attachment)
        {
            if (attachmentFiles is null) return Result.Failure(InboxErrors.AttachmentsUnavailable);

            return attachmentFiles.Open(attachment.LocalPath!);
        }
    }
}
