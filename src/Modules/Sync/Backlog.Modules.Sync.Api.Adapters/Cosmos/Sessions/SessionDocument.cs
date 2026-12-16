using System.Text.Json.Serialization;
using Backlog.Infrastructure.Cosmos;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects;

namespace Backlog.Modules.Sync.Api.Adapters.Cosmos.Sessions;

/// <summary>
/// One session record as it sits in the <c>sessions</c> container: the twenty whitelisted fields
/// of local ADR 0005 §Session records, the owner, and the two Cosmos maintains. A field
/// here that is not in that table is a defect.
/// <para>
/// Flat because the index is: <c>infra/sync/main.bicep</c> includes root paths only, and Cosmos
/// does not object to an included path no document has. <c>SessionDocumentTests</c> pins that the
/// camelCase policy in <see cref="ReplicaDocumentSerialization"/> still produces those paths.
/// </para>
/// <para>
/// The <c>runs</c> and <c>waits</c> activity lists are the one nesting: excluded from the index,
/// stored and handed back whole, like a task payload.
/// </para>
/// <para>
/// No <c>ttl</c> property: the container's twelve-month <c>defaultTtl</c> expires whole records, and
/// a per-document one would override it (local ADR 0005 §Retention is Cosmos TTL, not code).
/// Nothing is tombstoned; a session that moves gets a later record under the same id.
/// </para>
/// </summary>
internal sealed class SessionDocument
{
    /// <summary>
    /// <c>{machineId}:{agentKind}:{sessionId}</c>, built by <c>SessionRecordKey</c>. Cosmos requires
    /// the property to be called exactly <c>id</c>.
    /// </summary>
    /// <remarks>Term: .devbook/domain/sync/domain.md#session-record-key</remarks>
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    /// <summary>Whose session log this belongs to, and the partition key. <c>"D"</c>
    /// format: a partition key is a string here rather than a GUID, because Cosmos
    /// partition keys are strings and a client that formatted the same GUID
    /// differently would write into a second partition for one person.</summary>
    public string OwnerId { get; set; } = string.Empty;

    /// <summary>Which of the owner's machines ran the session — stamped from the
    /// caller's validated token, never from the request. Indexed, because it is
    /// what a reading device groups by.</summary>
    public string MachineId { get; set; } = string.Empty;

    /// <summary>The identifier the agent gave the session. Unique only within its
    /// own agent, which is why <see cref="AgentKind"/> is part of the id
    /// above.</summary>
    public string SessionId { get; set; } = string.Empty;

    /// <summary>Which assistant ran it, as the opaque token the device wrote.
    /// Never parsed here: local ADR 0005 §Storage says no domain logic runs
    /// against the replica, so a third assistant needs no redeployment.</summary>
    public string AgentKind { get; set; } = string.Empty;

    /// <summary>What the operating system calls the machine. A display label, and
    /// deliberately not indexed — a section is keyed on
    /// <see cref="MachineId"/>, because a name can be shared by two machines and
    /// changed on one.</summary>
    public string MachineName { get; set; } = string.Empty;

    /// <summary>The repository's alias, never its path. Absent when the session
    /// ran outside a repository.</summary>
    public string? RepositoryAlias { get; set; }

    /// <summary>The branch the session worked on. Absent on a detached head, or
    /// when there was no repository to have one.</summary>
    public string? Branch { get; set; }

    /// <summary>When the session began, if the agent recorded it.</summary>
    public DateTimeOffset? StartedAt { get; set; }

    /// <summary>When it was last seen alive. Indexed, because recency is the one
    /// ordering a session log cares about.</summary>
    public DateTimeOffset LastActivityAt { get; set; }

    /// <summary>How many turns it has taken, or absent where the agent recorded
    /// nothing to count from. Absent rather than <c>0</c>, and the nulls-dropped
    /// policy in <see cref="ReplicaDocumentSerialization"/> is what makes it
    /// absent: <c>0</c> is a count, not a gap, and a session log may not fill a
    /// gap its agent left.</summary>
    public int? TurnCount { get; set; }

    /// <summary>How long it has been running, in seconds.</summary>
    public long DurationSeconds { get; set; }

    /// <summary>The eleventh whitelisted field (local ADR 0005 §Session records,
    /// 2026-09-22): the repository the pushing machine placed the session in from
    /// its working folder. Absent on every document written before it existed,
    /// and read back as null from those.</summary>
    public string? ResolvedRepositoryAlias { get; set; }

    /// <summary>
    /// The stretches in which the agent was producing: absent where the machine had no activity record
    /// for the session (the nulls-dropped policy in <see cref="ReplicaDocumentSerialization"/>), and
    /// <c>[]</c> where the record held nothing.
    /// <para>
    /// The reading device counts those two apart, as it does for <see cref="TurnCount"/>. The wire
    /// contract's own type, stored whole and never read, so no second shape can drift from the client's.
    /// </para>
    /// </summary>
    public IReadOnlyList<ActivityInterval>? Runs { get; set; }

    /// <summary>The stretches in which the agent had stopped and nothing had
    /// prompted it yet, on the same terms as <see cref="Runs"/>.</summary>
    public IReadOnlyList<ActivityInterval>? Waits { get; set; }

    /// <summary>What the session is called in a list (local ADR 0005 §Session
    /// records, 2026-09-23). Absent on every document written before it existed.</summary>
    public string? Title { get; set; }

    /// <summary>The delivery dashboards' key for the session's working folder
    /// (2026-09-23), or absent.</summary>
    public string? WorktreeKey { get; set; }

    /// <summary>The moments the agent was refused for a usage limit (2026-09-23),
    /// on the terms <see cref="Runs"/> is stored: the wire's own type, absent where
    /// the machine had no activity record, <c>[]</c> where it had one and was never
    /// refused.</summary>
    public IReadOnlyList<LimitHitRecord>? LimitHits { get; set; }

    /// <summary>Where the agent was run from (2026-09-23), or absent.</summary>
    public string? Entrypoint { get; set; }

    /// <summary>The pull requests the session linked (2026-09-23), the wire's own type.</summary>
    public IReadOnlyList<PullRequestRecord>? PullRequests { get; set; }

    /// <summary>What the session spent per model (2026-09-23), the wire's own type.</summary>
    public IReadOnlyList<ModelUsageRecord>? ModelUsage { get; set; }

    /// <summary>The instants of the person's human turns (2026-10-03, local ADR 0019),
    /// on the terms <see cref="Runs"/> is stored: absent where the machine had no
    /// activity record or predates the field, <c>[]</c> where it had one and the person
    /// made no turn in it. Instants only, never the turn.</summary>
    public IReadOnlyList<DateTimeOffset>? HumanTurns { get; set; }

    /// <summary>Cosmos's own write stamp, in unix seconds. Read-only and set by
    /// the store, which is what makes it usable as an ordering two machines with
    /// skewed clocks still agree on.</summary>
    [JsonPropertyName("_ts")]
    public long Timestamp { get; set; }

    /// <summary>Cosmos's version tag. Not used for concurrency — a session record
    /// has exactly one writer, so there is no race for an etag to lose. Mapped so
    /// it round-trips rather than being dropped and rewritten as null, and
    /// excluded from the index by the bicep for the same reason it is on the
    /// tasks container.</summary>
    [JsonPropertyName("_etag")]
    public string? ETag { get; set; }
}
