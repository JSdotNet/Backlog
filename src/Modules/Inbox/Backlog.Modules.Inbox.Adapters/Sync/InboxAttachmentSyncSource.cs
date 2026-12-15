using Backlog.Modules.Inbox.Abstractions.Services;
using Backlog.Modules.Sync.Abstractions.Services;

namespace Backlog.Modules.Inbox.Adapters.Sync;

/// <summary>
/// Answers the Inbox's <see cref="IInboxAttachmentSource"/> port over Sync's
/// <see cref="ISyncAttachmentDownloads"/> (local ADR 0014; local ADR 0078 §3): the bytes as the
/// sync service hands them out, and one translation. This answer lands on a file row in the
/// Inbox, read by a person rather than branched on by a screen, so the one failure with a cause
/// the person can understand — the blob is gone — is said in those terms.
/// </summary>
public sealed class InboxAttachmentSyncSource(ISyncAttachmentDownloads downloads) : IInboxAttachmentSource
{
    private readonly ISyncAttachmentDownloads _downloads = downloads ?? throw new ArgumentNullException(nameof(downloads));

    public async Task<Result<byte[]>> FetchAsync(Guid attachmentId, CancellationToken cancellationToken = default)
    {
        var fetched = await _downloads.FetchAsync(attachmentId, cancellationToken).ConfigureAwait(false);

        if (fetched is Failure { Error: { Type: ErrorType.NotFound } firstGone }) return NoLongerKept(firstGone);
        if (fetched is not Error { Type: ErrorType.NotFound } gone) return fetched;

        return NoLongerKept(gone);
    }

    // The store keeps a blob until the capture is acknowledged, or for thirty
    // days if nothing acknowledges it (ADR 0014 §Lifecycle). Either way it is
    // not coming back, and Retry will only repeat this.
    private static Result<byte[]> NoLongerKept(Error gone) => Result.Failure<byte[]>(gone with
    {
        Message = "The file is no longer on the sync service. It is kept for 30 days, "
            + "or until another device has dealt with the capture.",
    });
}
