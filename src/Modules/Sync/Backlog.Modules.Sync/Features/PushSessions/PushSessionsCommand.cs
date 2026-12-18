using System.Diagnostics;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using Backlog.Modules.Sync.DomainModels;
using Backlog.Modules.Sync.Observability;
using Backlog.Modules.Sync.Ports;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Sync.Features.PushSessions;

/// <summary>
/// A machine hands over what its coding agents have been doing.
/// <para>
/// The scope comes from the token and the records come from the body, and the
/// two never mix: nothing in a <see cref="SessionRecord"/> can name a machine or
/// an owner, so there is no batch a client could compose that writes a record
/// attributed to somebody else's machine (local ADR 0005 §Session records).
/// </para>
/// </summary>
public sealed record PushSessionsCommand(OwnerScope Scope, IReadOnlyList<SessionRecord> Records);

/// <summary>
/// Writes the batch and says how much of it was taken, with no per-record outcome, no
/// merge, and no look inside a record beyond the validation above it: a session record
/// has one writer, so there is no conflict to resolve (local ADR 0005 §Session records).
/// </summary>
public sealed class PushSessionsCommandHandler(ISessionReplica replica)
    : ICommandHandler<PushSessionsCommand, Result<PushSessionsResponse>>
{
    public async Task<Result<PushSessionsResponse>> Handle(
        PushSessionsCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        using var activity = SyncTelemetry.Source.StartActivity("sync.push_sessions", ActivityKind.Internal);
        activity?.SetTag(SyncTelemetry.OwnerIdTag, command.Scope.OwnerId.ToString());
        activity?.SetTag(SyncTelemetry.DeviceIdTag, command.Scope.DeviceId.ToString());
        activity?.SetTag(SyncTelemetry.BatchSizeTag, command.Records.Count);

        var accepted = await replica.Append(command.Scope, command.Records, cancellationToken);

        return new PushSessionsResponse(accepted);
    }
}
