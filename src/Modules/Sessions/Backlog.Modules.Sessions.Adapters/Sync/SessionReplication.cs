using Backlog.Modules.Sessions.Abstractions;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using Backlog.Modules.Sync.Abstractions.Services;

using JSdotNet.Domain.Rules;

namespace Backlog.Modules.Sessions.Adapters.Sync;

/// <summary>
/// The Sessions context's half of the session exchange (local ADR 0078): which of this
/// machine's sessions go, the record each goes as, and where the pulled records are kept.
/// Sync's exchange batches what this answers, keeps the watermark and the cursor, and logs
/// what moved.
/// <para>
/// <strong>Only local records are pushed, and that is a rule about who may write rather than
/// a tidiness.</strong> .devbook/arc42/adr/0005 §Session records makes session records
/// single-writer: a session ran on one machine, only that machine holds the evidence, and the
/// service accepts a record only from the machine it names. This device reads its sessions
/// through the same merged port every screen does, so the filter on
/// <see cref="AgentSessionOrigin.Local"/> is what stops it re-publishing another machine's
/// records under its own id — which would attach somebody else's work to this box and,
/// because the watermark would then advance on the replicated stamps, do it again on every
/// cycle for ever.
/// </para>
/// </summary>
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
    /// composed no activity source — which then pushes null in both lists, the
    /// record every push carried before the two fields existed.
    /// <para>
    /// This is the merged port every screen reads, not the local reader alone, and
    /// that is acceptable only because the push filters what it answers on
    /// <see cref="AgentSessionActivity.Origin"/>: the merged port includes what
    /// other machines reported, and a record that arrived over the wire must not
    /// go back out under this machine's id. The filter is the same rule the
    /// session filter enforces, applied to the second list.
    /// </para>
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
    /// first.
    /// <para>
    /// The catalog is read <see cref="AgentSessionQuery.Since"/> the watermark rather
    /// than in the inventory's newest-per-agent shape. That shape is a cap, and a
    /// push selecting from a capped list ships at most a hundred sessions per agent
    /// however many moved — the hundred-and-first this machine ran since the last
    /// cycle would never leave it, and no other machine's count would be right. The
    /// horizon reading is everything past the watermark, and the strict filter below
    /// still decides the edge; the source's inclusive one is a superset of it.
    /// </para>
    /// <para>
    /// The activity read happens once per push, when something is pending, from a
    /// horizon that never clips a pending session — see <see cref="ActivityFor"/>
    /// for why the horizon has to be that early and what each cycle then costs.
    /// </para>
    /// </summary>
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
    /// This machine's own activity for the sessions about to go, keyed the way a
    /// session is identified — the agent and the id together, never the id alone
    /// (<c>.devbook/domain/sessions/domain.session-log.md#session-identity</c>). Empty on a head with
    /// no activity source.
    /// <para>
    /// <strong>Only local records, and this is where that is enforced for the
    /// second list.</strong> The port is the merged one, so it answers with what
    /// other machines reported as well; a replicated record matched to a local
    /// session by id would go out again under this machine's token, attributed to
    /// this box. The session filter above stops that for rows; this stops it for
    /// the intervals on them.
    /// </para>
    /// <para>
    /// <strong>The horizon must never clip a pending session, because a record
    /// carries the session's whole activity every time it goes.</strong> The
    /// replica keeps one record per session — a later push replaces the earlier
    /// one whole — and the reading device clips to its own window on arrival, so
    /// a record that went out with less than everything would overwrite one that
    /// had more. The failure is the quiet kind: a session with no recorded start
    /// pending alone in a cycle, measured from its own last activity, has every
    /// run ending before that instant clipped away and its transcript skipped on
    /// mtime, so it goes out with null in both lists and downgrades a record that
    /// carried intervals to "no record". So the horizon is the earliest recorded
    /// start among the pending sessions, and the beginning of time where any of
    /// them recorded none — the sources compare against the horizon and never do
    /// arithmetic on it, so <see cref="DateTimeOffset.MinValue"/> is a safe
    /// floor rather than an overflow waiting to happen.
    /// </para>
    /// <para>
    /// What that costs, honestly: a long-lived or start-less session pins the
    /// horizon far back for every cycle it stays pending, and the local source
    /// then probes every transcript whose mtime is inside that window — a
    /// <c>File.Exists</c> and a JSON read of the cache entry per unchanged file,
    /// a parse only for one that moved. That is the same cost Insights already
    /// pays per refresh over its twenty-six-week horizon, and the alternative — a
    /// horizon that occasionally sends less than the whole record — is a wrong
    /// number on another machine's screen rather than a slower cycle on this one.
    /// </para>
    /// </summary>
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
