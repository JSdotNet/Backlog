using Backlog.Modules.Inbox.Contracts.Services;

namespace Backlog.Modules.Inbox.Contracts;

/// <summary>The <c>ReadAttachment</c> use case's request, published so the screens and the other modules send it to the
/// handler they inject; its handler is the module's <c>ReadAttachmentHandler</c> (local ADR 0085 §6, §7).</summary>
public static class ReadAttachment
{
    /// <summary>The bytes of one downloaded file on an item — what the pane draws a
    /// thumbnail from.</summary>
    public sealed record Query(Guid Id, Guid AttachmentId);
}
