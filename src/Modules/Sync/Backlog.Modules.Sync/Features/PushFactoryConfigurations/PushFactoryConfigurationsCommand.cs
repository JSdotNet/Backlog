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
/// Writes the batch and says how much of it was taken, on
/// <c>PushDevbookSubjectsCommandHandler</c>'s terms: no per-change outcome, no look inside a
/// payload, and a count short of the batch by every change the replica already held a later
/// version of (<see cref="FactoryConfigurationChangePrecedence"/>).
/// <para>
/// A change of the retired <see cref="FactoryRecordKinds.Configuration"/> kind is refused here,
/// never written and never counted: a repository's lanes live in its own
/// <c>.devbook/factory.json</c> now. The rest of the batch is still written, so a desktop that
/// predates the move keeps replicating its autonomy record.
/// </para>
/// </summary>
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
