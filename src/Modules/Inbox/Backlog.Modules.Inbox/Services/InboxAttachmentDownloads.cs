using System.Security.Cryptography;

using Backlog.Modules.Inbox.Abstractions.Services;
using Backlog.Modules.Inbox.DomainModels;

using Microsoft.Extensions.Logging;

namespace Backlog.Modules.Inbox.Services;

/// <summary>
/// Brings one of an item's files onto this machine: the intake's step for each recorded file, and Retry's.
/// Never throws for a file — a throw would replay the sync page for ever (see <c>TaskFeedMerge</c>) — so every
/// failure ends as <see cref="InboxAttachment.LastError"/>; only the caller's cancellation escapes. Bytes already
/// on disk with the capture's digest are marked downloaded without a fetch
/// (.devbook/domain/inbox/requirements.md#requirement-a-replayed-sync-page-downloads-nothing-twice). Each failure
/// is logged once here, with ids and reason, never the file's name or bytes.
/// </summary>
internal static partial class InboxAttachmentDownloads
{
    /// <summary>Fetches <paramref name="attachmentId"/> into the item's folder
    /// and records the outcome on the item. Answers the error recorded, or null
    /// when the file is on this machine. The caller saves the item.</summary>
    public static async Task<string?> DownloadAsync(
        InboxItem item,
        Guid attachmentId,
        IInboxAttachmentSource source,
        IInboxAttachmentFiles files,
        TimeProvider clock,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        var attachment = item.Attachments.First(candidate => candidate.Id == attachmentId);

        try
        {
            if (attachment.LocalPath is { } recorded
                && await files.HoldsAsync(recorded, attachment.Sha256, cancellationToken).ConfigureAwait(false))
            {
                if (!attachment.IsDownloaded) item.MarkAttachmentDownloaded(attachmentId, recorded, clock.GetUtcNow());
                return null;
            }

            var fileName = item.AttachmentFileName(attachmentId);
            var target = files.PathFor(item.Id, fileName);

            if (await files.HoldsAsync(target, attachment.Sha256, cancellationToken).ConfigureAwait(false))
            {
                item.MarkAttachmentDownloaded(attachmentId, target, clock.GetUtcNow());
                return null;
            }

            var fetched = await source.FetchAsync(attachmentId, cancellationToken).ConfigureAwait(false);
            return fetched switch
            {
                Ok<byte[]>(var content) => await KeptAsync(content).ConfigureAwait(false),
                Failure { Error: var error } => Fail(item, attachmentId, error.Message, clock, logger),
            };

            // Declared in this block to read fileName; awaited inside the try, so a throw is caught below.
            async Task<string?> KeptAsync(byte[] content)
            {
                var digest = Convert.ToHexStringLower(SHA256.HashData(content));
                if (!string.Equals(digest, attachment.Sha256, StringComparison.Ordinal))
                {
                    return Fail(
                        item,
                        attachmentId,
                        "The downloaded file does not match the one that was captured, so it was not kept.",
                        clock,
                        logger);
                }

                string written;
                try
                {
                    written = await files.WriteAsync(item.Id, fileName, content, cancellationToken).ConfigureAwait(false);
                }
                catch (Exception failure) when (failure is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
                {
                    // Fetched fine; this machine could not keep it. Said as such, so
                    // the person looks at their disk rather than at the sync service.
                    return Fail(item, attachmentId, $"The file could not be saved on this machine: {failure.Message}", clock, logger, failure);
                }

                item.MarkAttachmentDownloaded(attachmentId, written, clock.GetUtcNow());

                return null;
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception failure)
        {
            // Deliberately broad: see the class remarks. The message is the
            // adapter's, which for IO is the operating system's own sentence.
            return Fail(item, attachmentId, $"The file could not be downloaded: {failure.Message}", clock, logger, failure);
        }
    }

    private static string Fail(
        InboxItem item,
        Guid attachmentId,
        string error,
        TimeProvider clock,
        ILogger logger,
        Exception? failure = null)
    {
        item.MarkAttachmentFailed(attachmentId, error, clock.GetUtcNow());
        var recorded = item.Attachments.First(candidate => candidate.Id == attachmentId).LastError!;

        LogDownloadFailed(logger, failure, attachmentId, item.Id, recorded);

        return recorded;
    }

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Could not download attachment {AttachmentId} of inbox item {ItemId}: {Reason}")]
    private static partial void LogDownloadFailed(ILogger logger, Exception? exception, Guid attachmentId, Guid itemId, string reason);
}
