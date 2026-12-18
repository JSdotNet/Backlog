using System.Diagnostics;
using Backlog.Modules.Sync.Abstractions;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using Backlog.Modules.Sync.DomainModels;
using Backlog.Modules.Sync.Observability;
using Backlog.Modules.Sync.Ports;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Sync.Features.PostNotificationReply;

/// <summary>A device of the owner — the phone, another desktop — replies to a question.</summary>
public sealed record PostNotificationReplyCommand(OwnerScope Scope, NotificationReplyPost Reply);

/// <summary>
/// Stores the reply against a notification the caller's own owner holds, or refuses it with
/// <see cref="SyncErrorCodes.NotificationNotFound"/>. Whether the reply fits the question is the
/// owner instance's to decide; nothing here reads it. The same reply id posted twice is stored
/// once, so a phone's outbox may send it again, and only the first one nudges the owner's desktops.
/// </summary>
/// <remarks>Rule: .devbook/domain/notifications/domain.invariants.md#invariant-a-reply-comes-from-the-same-owner</remarks>
/// <remarks>Decision: local ADR 0039 §4</remarks>
public sealed class PostNotificationReplyCommandHandler(INotificationReplica replica, INotificationNudgeChannel nudges)
    : ICommandHandler<PostNotificationReplyCommand, Result<PostNotificationReplyResponse>>
{
    public async Task<Result<PostNotificationReplyResponse>> Handle(PostNotificationReplyCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        using var activity = SyncTelemetry.Source.StartActivity("sync.post_notification_reply", ActivityKind.Internal);
        activity?.SetTag(SyncTelemetry.OwnerIdTag, command.Scope.OwnerId.ToString());
        activity?.SetTag(SyncTelemetry.DeviceIdTag, command.Scope.DeviceId.ToString());

        var outcome = await replica.StoreReply(command.Scope, command.Reply, cancellationToken);

        if (outcome == NotificationReplyStoreOutcome.Stored)
        {
            await nudges.PublishAsync(command.Scope.OwnerId, NotificationNudgeKinds.Reply, cancellationToken);
        }

        return outcome switch
        {
            NotificationReplyStoreOutcome.Stored => new PostNotificationReplyResponse(command.Reply.Id, Stored: true),
            NotificationReplyStoreOutcome.AlreadyStored => new PostNotificationReplyResponse(command.Reply.Id, Stored: false),
            _ => Error.NotFound(
                SyncErrorCodes.NotificationNotFound,
                "There is no such notification for this owner instance here."),
        };
    }
}
