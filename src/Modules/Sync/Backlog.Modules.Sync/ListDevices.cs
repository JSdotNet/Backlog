using Backlog.Modules.Sync.Contracts.DataTransferObjects;
using Backlog.Modules.Sync.Domain;
using Backlog.Modules.Sync.Ports;
using Backlog.Modules.Sync.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Sync;

/// <summary>The <c>ListDevices</c> use case: its query, and its handler, the module's own (local ADR 0085 §6).</summary>
public static class ListDevices
{
    /// <summary>
    /// Every device of the caller's owner. The scope is the whole question: there is
    /// no way to ask about anybody else's devices.
    /// </summary>
    public sealed record Query(OwnerScope Scope);

    /// <summary>
    /// Lists the owner's devices, oldest first, each with the device that paired it.
    /// A desktop that issued a pairing code reads this while the code is open, to see
    /// the device that redeemed it and ask its person whether to keep it
    /// (<c>.devbook/domain/sync/context.md</c>).
    /// </summary>
    public sealed class Handler(IDeviceRegistry devices)
        : IQueryHandler<Query, Result<DeviceListResponse>>
    {
        public async Task<Result<DeviceListResponse>> Handle(Query query, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(query);

            var owned = await devices.ListByOwner(query.Scope.OwnerId, cancellationToken);

            return new DeviceListResponse(
                query.Scope.DeviceId.Value,
                [
                    .. owned
                        .OrderBy(device => device.RegisteredAt)
                        .Select(device => new DeviceSummary(device.Id.Value, device.Name, device.RegisteredAt, device.PairedBy?.Value))
                ]);
        }
    }
}
