using System.Diagnostics;
using Backlog.Modules.Sync.Contracts.DataTransferObjects;
using Backlog.Modules.Sync.Domain;
using Backlog.Modules.Sync.Observability;
using Backlog.Modules.Sync.Ports;
using Backlog.Modules.Sync.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Sync;

/// <summary>The <c>PushAnnotations</c> use case: its command, and its handler, the module's own (local ADR 0085 §6).</summary>
public static class PushAnnotations
{
    /// <summary>
    /// A device hands over every annotation it has changed since it last managed
    /// to. The scope comes from the token and the changes from the body, and the
    /// two never mix — nothing in an <see cref="AnnotationChange"/> can name an
    /// owner.
    /// </summary>
    public sealed record Command(OwnerScope Scope, IReadOnlyList<AnnotationChange> Changes);

    /// <summary>
    /// Writes the batch and says how much of it was taken, without per-change outcomes or a
    /// look inside a payload. <see cref="PushAnnotationsResponse.Accepted"/> is short of the
    /// batch by every change the replica already held a later version of
    /// (<see cref="AnnotationChangePrecedence"/>), such as a device's echo of what it pulled;
    /// that is a smaller count, not an error, because the device has nothing to do about it.
    /// Rule: .devbook/domain/sync/domain.invariants.md#invariant-the-later-stamp-wins-and-a-tombstone-wins-a-tie
    /// </summary>
    public sealed class Handler(IAnnotationReplica replica)
        : ICommandHandler<Command, Result<PushAnnotationsResponse>>
    {
        public async Task<Result<PushAnnotationsResponse>> Handle(
            Command command,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(command);

            using var activity = SyncTelemetry.Source.StartActivity("sync.push_annotations", ActivityKind.Internal);
            activity?.SetTag(SyncTelemetry.OwnerIdTag, command.Scope.OwnerId.ToString());
            activity?.SetTag(SyncTelemetry.DeviceIdTag, command.Scope.DeviceId.ToString());
            activity?.SetTag(SyncTelemetry.BatchSizeTag, command.Changes.Count);

            var accepted = await replica.Upsert(command.Scope, command.Changes, cancellationToken);

            return new PushAnnotationsResponse(accepted);
        }
    }
}
