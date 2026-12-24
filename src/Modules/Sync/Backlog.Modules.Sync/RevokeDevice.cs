using Backlog.Modules.Sync.Contracts;
using Backlog.Modules.Sync.Domain;
using Backlog.Modules.Sync.Observability;
using Backlog.Modules.Sync.Ports;
using Backlog.Modules.Sync.Services;
using Backlog.SharedKernel.Handlers;
using Microsoft.Extensions.Logging;

namespace Backlog.Modules.Sync;

/// <summary>The <c>RevokeDevice</c> use case: its command, and its handler, the module's own (local ADR 0085 §6).</summary>
public static partial class RevokeDevice
{
    /// <summary>One device of the caller's owner revokes another.</summary>
    public sealed record Command(OwnerScope Scope, Guid DeviceId);

    /// <summary>
    /// Forgets a device the caller paired, so it gets no further token; one it already holds lasts
    /// until it expires. The caller itself (<see cref="SyncErrorCodes.DeviceRevokeSelf"/>) and a device
    /// it did not pair (<see cref="SyncErrorCodes.DeviceRevokeNotPairer"/>) are refused. A device that
    /// is gone, or under another owner, answers <see cref="SyncErrorCodes.DeviceNotFound"/>, so a
    /// guessed id confirms nothing. A revoked phone's push installation is deleted best effort: a hub
    /// that fails is logged and counted and never fails the revoke.
    /// </summary>
    /// <remarks>Rule: .devbook/domain/sync/requirements.md#requirement-a-refused-device-is-revoked</remarks>
    /// <remarks>Decision: local ADR 0039 §4</remarks>
    public sealed partial class Handler(
        IDeviceRegistry devices,
        INotificationPushChannel pushes,
        ILogger<Handler> log)
        : ICommandHandler<Command, Result>
    {
        public async Task<Result> Handle(Command command, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(command);

            if (command.DeviceId == command.Scope.DeviceId.Value)
            {
                return Result.Failure(Error.Validation(
                    SyncErrorCodes.DeviceRevokeSelf,
                    "A device cannot revoke itself. Revoke it from the device that paired it."));
            }

            var target = await devices.FindById(new DeviceId(command.DeviceId), cancellationToken);

            if (target is null || target.OwnerId != command.Scope.OwnerId)
            {
                return NotFound();
            }

            if (target.PairedBy != command.Scope.DeviceId)
            {
                return Result.Failure(Error.Validation(
                    SyncErrorCodes.DeviceRevokeNotPairer,
                    "Only the device whose pairing code paired this device can revoke it."));
            }

            if (!await devices.Remove(command.Scope.OwnerId, target.Id, cancellationToken))
            {
                return NotFound();
            }

            try
            {
                await pushes.RemoveAsync(target.Id, cancellationToken);
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
            {
                SyncTelemetry.PushFailed.Add(1, new KeyValuePair<string, object?>(
                    SyncTelemetry.PushOperationTag, SyncTelemetry.PushOperations.Remove));
                LogRemoveFailed(log, target.Id.Value, ex);
            }

            return Result.Success();
        }

        [LoggerMessage(Level = LogLevel.Warning, Message = "The push hub did not delete the installation of revoked device {DeviceId}; it may still be pushed until its installation is replaced.")]
        private static partial void LogRemoveFailed(ILogger logger, Guid deviceId, Exception exception);

        private static Result NotFound() =>
            Result.Failure(Error.NotFound(SyncErrorCodes.DeviceNotFound, "There is no such device for this owner."));
    }
}
