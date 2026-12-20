
namespace Backlog.Modules.Inbox.Abstractions.Services;

/// <summary>
/// Where a capture's files come from: the attachment store behind the sync service (local ADR 0087 §9), asked for one
/// file by the id the capture named. Bytes, not a stream, since the service caps an attachment at a size a desktop
/// holds in memory. Optional: without it a capture's files are recorded by name and left waiting.
/// </summary>
public interface IInboxAttachmentSource
{
    /// <summary>The bytes stored under <paramref name="attachmentId"/>, or a
    /// failure whose message says why in words a person can act on — the file is
    /// gone, the service did not answer. Never throws for an answer the service
    /// meant to give.</summary>
    Task<Result<byte[]>> FetchAsync(Guid attachmentId, CancellationToken cancellationToken = default);
}
