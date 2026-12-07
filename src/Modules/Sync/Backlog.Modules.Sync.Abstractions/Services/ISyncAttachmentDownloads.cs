namespace Backlog.Modules.Sync.Abstractions.Services;

/// <summary>
/// Where a file a capture or a note names on the task feed is downloaded from: the sync
/// service's attachment store (local ADR 0014), under the owner in this device's token. Sync
/// answers it in its client adapters; an owner that fetches the files answers its own port over
/// it (local ADR 0078 §3), and says to its person what a failure means.
/// </summary>
public interface ISyncAttachmentDownloads
{
    /// <summary>The bytes of <paramref name="attachmentId"/>, or the transport's failure —
    /// <see cref="ErrorType.NotFound"/> when the store no longer holds it, or never did for this
    /// owner.</summary>
    Task<Result<byte[]>> FetchAsync(Guid attachmentId, CancellationToken cancellationToken = default);
}
