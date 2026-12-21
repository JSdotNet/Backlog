using System.Diagnostics;
using Backlog.Modules.Sync.Contracts.DataTransferObjects;
using Backlog.Modules.Sync.Domain;
using Backlog.Modules.Sync.Observability;
using Backlog.Modules.Sync.Ports;
using Backlog.Modules.Sync.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Sync;

/// <summary>The <c>PushKnowledgeEvents</c> use case: its command, and its handler, the module's own (local ADR 0085 §6).</summary>
public static class PushKnowledgeEvents
{
    /// <summary>
    /// A desktop hands over every knowledge event and series it has changed since it last
    /// managed to. The scope comes from the token and the changes from the body, and nothing in
    /// a <see cref="KnowledgeEventChange"/> can name an owner.
    /// </summary>
    public sealed record Command(OwnerScope Scope, IReadOnlyList<KnowledgeEventChange> Changes);

    /// <summary>
    /// Writes the batch and says how much of it was taken, on
    /// <c>PushDevbookSubjects.Handler</c>'s terms: no per-change outcome, no look inside a
    /// document, and a count short of the batch by every change the replica already held a later
    /// version of (<see cref="KnowledgeEventChangePrecedence"/>).
    /// </summary>
    public sealed class Handler(IKnowledgeEventReplica replica)
        : ICommandHandler<Command, Result<PushKnowledgeEventsResponse>>
    {
        public async Task<Result<PushKnowledgeEventsResponse>> Handle(
            Command command,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(command);

            using var activity = SyncTelemetry.Source.StartActivity("sync.push_knowledge_events", ActivityKind.Internal);
            activity?.SetTag(SyncTelemetry.OwnerIdTag, command.Scope.OwnerId.ToString());
            activity?.SetTag(SyncTelemetry.DeviceIdTag, command.Scope.DeviceId.ToString());
            activity?.SetTag(SyncTelemetry.BatchSizeTag, command.Changes.Count);

            var accepted = await replica.Upsert(command.Scope, command.Changes, cancellationToken);

            return new PushKnowledgeEventsResponse(accepted);
        }
    }
}
