using Backlog.Modules.Inbox.Contracts.Services;

namespace Backlog.Modules.Inbox.Contracts;

/// <summary>The <c>OpenAttachment</c> use case's request, published so the screens and the other modules send it to the
/// handler they inject; its handler is the module's <c>OpenAttachmentHandler</c> (local ADR 0085 §6, §7).</summary>
public static class OpenAttachment
{
    /// <summary>Opens one downloaded file on an item with the machine's own
    /// application for it.</summary>
    public sealed record Command(Guid Id, Guid AttachmentId);
}
