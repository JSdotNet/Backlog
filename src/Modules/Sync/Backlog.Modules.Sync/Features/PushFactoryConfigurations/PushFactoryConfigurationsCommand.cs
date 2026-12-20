using System.Diagnostics;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using Backlog.Modules.Sync.DomainModels;
using Backlog.Modules.Sync.Observability;
using Backlog.Modules.Sync.Ports;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Sync.Features.PushFactoryConfigurations;

/// <summary>
/// A device hands over every factory record it has changed since it last managed to. The
/// scope comes from the token and the changes from the body, and nothing in a
/// <see cref="FactoryConfigurationChange"/> can name an owner.
/// </summary>
public sealed record PushFactoryConfigurationsCommand(OwnerScope Scope, IReadOnlyList<FactoryConfigurationChange> Changes);

/// <summary>
/// Writes the batch and answers how much of it was taken: the count is short by every change the
/// replica already held the same or a later version of
/// (<see cref="FactoryConfigurationChangePrecedence"/>). A change of the retired
/// <see cref="FactoryRecordKinds.Configuration"/> kind is never written and never counted, while
/// the rest of the batch is still written.
/// </summary>
/// <remarks>Decision: local ADR 0094 §22</remarks>
public sealed class PushFactoryConfigurationsCommandHandler(IFactoryConfigurationReplica replica)
    : ICommandHandler<PushFactoryConfigurationsCommand, Result<PushFactoryConfigurationsResponse>>
{
    public async Task<Result<PushFactoryConfigurationsResponse>> Handle(
        PushFactoryConfigurationsCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        using var activity = SyncTelemetry.Source.StartActivity("sync.push_factory_configurations", ActivityKind.Internal);
        activity?.SetTag(SyncTelemetry.OwnerIdTag, command.Scope.OwnerId.ToString());
        activity?.SetTag(SyncTelemetry.DeviceIdTag, command.Scope.DeviceId.ToString());
        activity?.SetTag(SyncTelemetry.BatchSizeTag, command.Changes.Count);

        var replicated = command.Changes.Where(FactoryRecordKinds.Replicates).ToList();
        var accepted = replicated.Count == 0 ? 0 : await replica.Upsert(command.Scope, replicated, cancellationToken);

        return new PushFactoryConfigurationsResponse(accepted);
    }
}
