using Backlog.Infrastructure.Cosmos;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using Backlog.Modules.Sync.DomainModels;

namespace Backlog.Modules.Sync.Api.Adapters.Cosmos.Sessions;

/// <summary>
/// Between the wire contract and the stored document, in both directions.
/// <para>
/// Separate from <see cref="CosmosSessionReplica"/> so the mapping can be tested
/// without a store. The two things that are easy to get silently wrong here need
/// no emulator to pin: the property names the container's indexing policy
/// depends on, and the composition of the document id that makes one machine
/// unable to address another's record.
/// </para>
/// </summary>
internal static class SessionDocumentFactory
{
    /// <summary>
    /// The document to write for one record.
    /// <para>
    /// The machine id comes from the scope, never the record — a <see cref="SessionRecord"/> has none —
    /// and leads the document key, so a machine can only address its own documents
    /// (local ADR 0005 §Session records).
    /// </para>
    /// <para>
    /// No <c>ttl</c> is written: the sessions container expires whole records through its
    /// <c>defaultTtl</c>, which a per-document <c>ttl</c> would override.
    /// </para>
    /// </summary>
    public static SessionDocument From(OwnerScope scope, SessionRecord record) =>
        new()
        {
            Id = SessionRecordKey.For(scope.DeviceId.Value, record),
            OwnerId = ReplicaDocumentSerialization.Key(scope.OwnerId.Value),
            MachineId = ReplicaDocumentSerialization.Key(scope.DeviceId.Value),
            SessionId = record.SessionId,
            AgentKind = record.AgentKind,
            MachineName = record.MachineName,
            RepositoryAlias = record.RepositoryAlias,
            Branch = record.Branch,
            StartedAt = record.StartedAt,
            LastActivityAt = record.LastActivityAt,
            TurnCount = record.TurnCount,
            DurationSeconds = record.DurationSeconds,
            ResolvedRepositoryAlias = record.ResolvedRepositoryAlias,
            // Passed through, never copied or reshaped: null stays null so the
            // serializer drops it, and an empty list stays an empty list so it
            // writes `[]`. A mapping that built a new list here would turn the
            // first into the second.
            Runs = record.Runs,
            Waits = record.Waits,
            Title = record.Title,
            WorktreeKey = record.WorktreeKey,
            LimitHits = record.LimitHits,
            Entrypoint = record.Entrypoint,
            PullRequests = record.PullRequests,
            ModelUsage = record.ModelUsage,
            HumanTurns = record.HumanTurns,
        };

    /// <summary>
    /// The entry to hand back for one stored document.
    /// <para>
    /// A document whose machine id is not a GUID, or which is missing the two
    /// halves of a session's identity, is not a document this service wrote. It
    /// comes back as null and the caller drops it, rather than throwing: one
    /// unreadable document must not be able to stop an owner from ever syncing
    /// session records again.
    /// </para>
    /// </summary>
    public static SessionRecordEntry? ToEntry(SessionDocument document)
    {
        if (!Guid.TryParse(document.MachineId, out var machineId)
            || string.IsNullOrEmpty(document.SessionId)
            || string.IsNullOrEmpty(document.AgentKind))
        {
            return null;
        }

        return new SessionRecordEntry(
            new SessionRecord(
                document.SessionId,
                document.AgentKind,
                document.MachineName,
                document.RepositoryAlias,
                document.Branch,
                document.StartedAt,
                document.LastActivityAt,
                document.TurnCount,
                document.DurationSeconds,
                document.ResolvedRepositoryAlias,
                document.Runs,
                document.Waits,
                document.Title,
                document.WorktreeKey,
                document.LimitHits,
                document.Entrypoint,
                document.PullRequests,
                document.ModelUsage,
                document.HumanTurns),
            machineId,
            document.Timestamp);
    }
}
