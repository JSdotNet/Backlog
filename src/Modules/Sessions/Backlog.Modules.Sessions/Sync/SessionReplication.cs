using Backlog.Modules.Sessions.DeliveryRuns;
using Backlog.Modules.Sessions.Extensions;
using Backlog.Modules.Sessions.FileSystem;
using Backlog.Modules.Sessions.GitHub;
using Backlog.Modules.Sessions.Mcp;
using Backlog.Modules.Sessions.Storage;
using Backlog.Modules.Sessions.Subjects;
using Backlog.Modules.Sessions.Sync;
using Backlog.Modules.Sessions.Transcripts;
using Backlog.Modules.Sessions.Contracts;
using Backlog.Modules.Sync.Contracts.DataTransferObjects;
using Backlog.Modules.Sync.Contracts.Services;

using JSdotNet.Domain.Rules;

namespace Backlog.Modules.Sessions.Sync;

/// <summary>
/// The Sessions context's half of the session exchange (local ADR 0085 §11): which of this
/// machine's sessions go, the record each goes as, and where the pulled records are kept.
/// Sync's exchange batches what this answers, keeps the watermark and the cursor, and logs
/// what moved. Only this machine's own records are pushed.
/// </summary>
/// <remarks>Rule: .devbook/domain/sessions/domain.session-log.invariants.md#invariant-only-the-gathering-environment-writes-a-session-record</remarks>
public sealed class SessionReplication : ISessionReplication
{
    /// <summary>
    /// A session record is written only by the environment that gathered it, and a record
    /// that arrived through sync is never pushed again
    /// (<c>.devbook/domain/sessions/domain.session-log.invariants.md#session-log</c>, local ADR 0079). The
    /// guard is asked of every session and activity record before it is pushed: only one of
    /// <see cref="AgentSessionOrigin.Local"/> or <see cref="AgentSessionOrigin.Recorded"/> origin
    /// passes.
    /// </summary>
    public static readonly Guard<AgentSessionOrigin> OnlyTheGatheringEnvironmentWritesASessionRecord =
        Rule.Guard<AgentSessionOrigin>(
            "sessions.session-log.only-the-gathering-environment-writes-a-session-record",
            origin => origin is AgentSessionOrigin.Local or AgentSessionOrigin.Recorded,
            origin => $"A session of {origin} origin arrived through sync, so this machine does not push it.");

    private readonly IAgentSessionSource _sessions;
    private readonly ISessionRepositoryAliases _aliases;
    private readonly IReplicatedSessionStore _replica;
    private readonly IAgentActivitySource? _agentActivity;

    /// <param name="sessions">The merged port every screen reads, which the push filters to
    /// this machine's own sessions.</param>
    /// <param name="aliases">Where a recorded <c>owner/name</c> becomes the alias this machine
    /// calls it.</param>
    /// <param name="replica">Where the pulled records are kept.</param>
    /// <param name="agentActivity">
    /// Where the runs and waits a record carries come from, or null on a head that
    /// composed no activity source, which then pushes null in both lists. The merged
    /// port, so the push filters it on <see cref="AgentSessionActivity.Origin"/>.
    /// </param>
    public SessionReplication(
        IAgentSessionSource sessions,
        ISessionRepositoryAliases aliases,
        IReplicatedSessionStore replica,
        IAgentActivitySource? agentActivity = null)
    {
        ArgumentNullException.ThrowIfNull(sessions);
        ArgumentNullException.ThrowIfNull(aliases);
        ArgumentNullException.ThrowIfNull(replica);

        _sessions = sessions;
        _aliases = aliases;
        _replica = replica;
        _agentActivity = agentActivity;
    }

    /// <summary>
    /// This machine's own sessions that moved after the watermark, as records, oldest activity
    /// first. Read <see cref="AgentSessionQuery.Since"/> the watermark, which is never
    /// capped, so every session that moved goes; the strict filter below decides the edge.
    /// </summary>
    /// <remarks>Rule: .devbook/domain/sessions/domain.session-log.invariants.md#invariant-a-reading-since-a-horizon-is-never-capped-by-the-session-limit</remarks>
    public async Task<IReadOnlyList<OutgoingSessionRecord>> ListChangedSinceAsync(
        DateTimeOffset watermark,
        CancellationToken cancellationToken = default)
    {
        var catalog = await _sessions
            .GetSessionsAsync(AgentSessionQuery.Since(watermark), cancellationToken)
            .ConfigureAwait(false);

        var pending = catalog.Sessions
            .Where(session => IsOwn(session.Origin))
            .Where(session => session.LastActivityAt > watermark)
            .OrderBy(session => session.LastActivityAt)
            .ToList();

        if (pending.Count == 0) return [];

        var activity = await ActivityFor(pending, cancellationToken).ConfigureAwait(false);

        // The one place a record is built, so "what leaves this machine" has one
        // place to be audited. See SessionRecordMapping.
        return
        [
            .. pending.Select(session => new OutgoingSessionRecord(
                session.Id,
                session.Title,
                session.LastActivityAt,
                SessionRecordMapping.ToRecord(
                    session,
                    _aliases,
                    activity.TryGetValue((session.Kind, session.Id), out var found) ? found : null)))
        ];
    }

    /// <summary>Every record a pull brought, this machine's own included, in one write. See
    /// <see cref="IReplicatedSessionStore.Save"/>.</summary>
    public void Keep(IReadOnlyList<SessionRecordEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);

        _replica.Save(entries);
    }

    /// <summary>
    /// Whether this machine may push a session: one it read from its own files, or its
    /// own record of one whose files are gone. Never one that arrived over sync — that
    /// would go out again under this machine's token, attributed to this box.
    /// </summary>
    private static bool IsOwn(AgentSessionOrigin origin) =>
        OnlyTheGatheringEnvironmentWritesASessionRecord.Check(origin);

    /// <summary>
    /// This machine's own activity for the sessions about to go, keyed by agent and id together;
    /// empty on a head with no activity source. The horizon is the earliest recorded start among
    /// the pending sessions, or <see cref="DateTimeOffset.MinValue"/> where one has none: a later
    /// push replaces the record whole, so a clipped one would overwrite intervals with "no record".
    /// </summary>
    /// <remarks>Term: .devbook/domain/sessions/domain.session-log.md#session-identity</remarks>
    private async Task<Dictionary<(AgentSessionKind Kind, string Id), AgentSessionActivity>> ActivityFor(
        IReadOnlyList<AgentSession> pending,
        CancellationToken cancellationToken)
    {
        var index = new Dictionary<(AgentSessionKind, string), AgentSessionActivity>();

        if (_agentActivity is null) return index;

        var since = pending.Min(session => session.StartedAt ?? DateTimeOffset.MinValue);

        var log = await _agentActivity.GetActivityAsync(since, cancellationToken).ConfigureAwait(false);

        foreach (var record in log.Sessions)
        {
            if (!IsOwn(record.Origin)) continue;

            index.TryAdd((record.Kind, record.Id), record);
        }

        return index;
    }
}
