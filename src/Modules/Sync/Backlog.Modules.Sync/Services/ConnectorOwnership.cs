using Backlog.Modules.Sync.Contracts;
using Backlog.Modules.Sync.Contracts.DataTransferObjects;
using Backlog.Modules.Sync.Domain;
using Backlog.Modules.Sync.Observability;
using Backlog.Modules.Sync.Ports;
using Backlog.SharedKernel.Handlers;
using Microsoft.Extensions.Logging;

namespace Backlog.Modules.Sync.Services;

/// <summary>Who may manage the connector: a device of the configured owner, and nobody when
/// no owner is configured.</summary>
internal static class ConnectorOwnership
{
    internal static bool IsOwner(OwnerEnrolment owner, OwnerScope scope) =>
        owner.Owner is { } configured && configured == scope.OwnerId;

    internal static Error NotOwner() => Error.Validation(
        SyncErrorCodes.ConnectorNotOwner,
        "Only the owner's devices manage the remote connector.");

    /// <summary>The handler's activity, tagged with the device's owner — on the trace only.</summary>
    internal static System.Diagnostics.Activity? Start(string name, OwnerScope scope)
    {
        var activity = ConnectorRefusals.Start(name);
        activity?.SetTag(SyncTelemetry.OwnerIdTag, scope.OwnerId.ToString());
        return activity;
    }
}
