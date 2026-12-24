using System.Diagnostics;
using Backlog.Modules.Sync.Contracts;
using Backlog.Modules.Sync.Domain;
using Backlog.Modules.Sync.Observability;
using Backlog.Modules.Sync.Ports;
using Backlog.Modules.Sync.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Sync;

/// <summary>The <c>DeleteNotificationReply</c> use case: its command, and its handler, the module's own (local ADR 0085 §6).</summary>
public static class DeleteNotificationReply
{
    /// <summary>An owner instance removes a reply it has processed (local ADR 0039 §2).</summary>
    public sealed record Command(OwnerScope Scope, Guid ReplyId);

    /// <summary>
    /// Deletes the reply when the calling device speaks for the owner instance it is addressed
    /// to, and answers
    /// <see cref="SyncErrorCodes.NotificationReplyNotFound"/> otherwise — for a reply that is gone
    /// already as much as for one addressed elsewhere, so a guessed id confirms nothing.
    /// </summary>
    public sealed class Handler(INotificationReplica replica)
        : ICommandHandler<Command, Result>
    {
        public async Task<Result> Handle(Command command, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(command);

            using var activity = SyncTelemetry.Source.StartActivity("sync.delete_notification_reply", ActivityKind.Internal);
            activity?.SetTag(SyncTelemetry.OwnerIdTag, command.Scope.OwnerId.ToString());
            activity?.SetTag(SyncTelemetry.DeviceIdTag, command.Scope.DeviceId.ToString());

            return await replica.DeleteReply(command.Scope, command.ReplyId, cancellationToken)
                ? Result.Success()
                : Result.Failure(Error.NotFound(SyncErrorCodes.NotificationReplyNotFound, "There is no such reply for this device."));
        }
    }
}
