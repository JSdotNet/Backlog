using System.Runtime.CompilerServices;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using Backlog.Modules.Sync.DomainModels;
using Backlog.Modules.Sync.Ports;
using JSdotNet.Domain.Rules;
using Microsoft.Extensions.Logging;

namespace Backlog.Modules.Sync.Services;

/// <summary>
/// Deletes a capture's files once its acknowledgement tombstone is stored — the
/// one effect local ADR 0014 adds to local ADR 0009's tombstone.
/// <para>
/// <b>The list comes from the capture the service already held</b>, never from
/// the tombstone that replaced it. A tombstone is a device's payload, and one
/// that named files its capture never did would otherwise delete them; reading
/// the stored capture means a tombstone can only release what that capture
/// named.
/// </para>
/// <para>
/// <b>Best effort, and never the acknowledgement's problem.</b> The tombstone is
/// already written when this runs. A store that cannot be reached, or a delete
/// that fails, is logged and left to the 30-day lifecycle rule on the
/// container — failing the acknowledgement over it would leave the capture in
/// every inbox while its files were the only thing wrong.
/// </para>
/// </summary>
public sealed partial class CaptureAttachmentRelease(IAttachmentStore store, ILogger<CaptureAttachmentRelease> logger)
{
    /// <summary>
    /// Acknowledging a capture releases the attachments the held capture named (local ADR 0079;
    /// <c>.devbook/domain/capture/domain.invariants.md</c>): the effect picks the held
    /// document's files as the ones to delete. That the list is the held capture's and never its
    /// tombstone's is the callers' half: they hand <see cref="Release"/> the stored document.
    /// </summary>
    public static readonly Effect AcknowledgingReleasesHeldAttachments =
        Rule.Effect("capture.capture.acknowledging-releases-held-attachments");

    /// <summary>Deletes every file <paramref name="capture"/> named. Never
    /// throws for a store failure; cancellation still propagates.</summary>
    public async Task Release(OwnerId owner, TaskChange capture, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(capture);

        var released = new StrongBox<IReadOnlyList<AttachmentMetadata>>([]);
        AcknowledgingReleasesHeldAttachments.Apply(
            released, capture, static (files, held) => files.Value = held.Task.Attachments ?? []);

        foreach (var attachment in released.Value ?? [])
        {
            try
            {
                await store.Delete(owner, attachment.Id, cancellationToken);
            }
            catch (Exception failure) when (failure is not OperationCanceledException)
            {
                LogReleaseFailed(logger, failure, attachment.Id, capture.Id);
            }
        }
    }

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Could not release attachment {AttachmentId} of acknowledged capture {CaptureId}; the storage lifecycle rule will remove it.")]
    private static partial void LogReleaseFailed(ILogger logger, Exception exception, Guid attachmentId, Guid captureId);
}
