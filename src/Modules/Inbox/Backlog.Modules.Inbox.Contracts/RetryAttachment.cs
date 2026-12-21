using Backlog.Modules.Inbox.Contracts.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Inbox.Contracts;

/// <summary>The <c>RetryAttachment</c> use case's request, published so the screens and the other modules send it to the
/// handler they inject; its handler is the module's <c>RetryAttachmentHandler</c> (local ADR 0085 §6, §7).</summary>
public static class RetryAttachment
{
    /// <summary>Fetches one of an item's files again — Retry on a row whose
    /// download failed.</summary>
    [OutsideUnitOfWork("The download runs before the save, and the save keeps a failed download's reason although the command answers the failure.")]
    public sealed record Command(Guid Id, Guid AttachmentId);
}
