using Backlog.Modules.Sync.Contracts;
using Backlog.Modules.Sync.Contracts.DataTransferObjects;
using Backlog.Modules.Sync.Domain;
using Backlog.Modules.Sync.Ports;
using Backlog.Modules.Sync.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Sync;

/// <summary>The <c>DescribeOwner</c> use case: its query, and its handler, the module's own (local ADR 0085 §6).</summary>
public static class DescribeOwner
{
    /// <summary>
    /// What the caller's own token says it is, plus how many devices share that
    /// owner. A settings screen shows this beside "paired devices"; there is no way
    /// to ask it about anybody else, because the scope is the answer.
    /// </summary>
    public sealed record Query(OwnerScope Scope);

    /// <summary>
    /// Reads the calling device back out of the registry so the response can carry
    /// its name, and counts the owner's devices.
    /// </summary>
    public sealed class Handler(IDeviceRegistry devices)
        : IQueryHandler<Query, Result<DeviceStatusResponse>>
    {
        public async Task<Result<DeviceStatusResponse>> Handle(
            Query query,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(query);

            var device = await devices.FindById(query.Scope.DeviceId, cancellationToken);

            // A validly signed token naming a device the registry has never heard
            // of is what a restart of the in-memory store looks like from outside.
            // Reported as a failed authentication rather than a missing resource,
            // because what the client has to do about it is register again.
            if (device is null || device.OwnerId != query.Scope.OwnerId)
            {
                return new Error(
                    SyncErrorCodes.DeviceCredentialInvalid,
                    "That device is no longer registered. Register or pair this device again.");
            }

            var count = await devices.CountByOwner(query.Scope.OwnerId, cancellationToken);

            return new DeviceStatusResponse(
                query.Scope.OwnerId.Value,
                query.Scope.DeviceId.Value,
                device.Name,
                count);
        }
    }
}
