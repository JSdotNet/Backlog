using Backlog.Modules.Sync.Abstractions;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using Backlog.Modules.Sync.Abstractions.Services;

namespace Backlog.Modules.Sync.Adapters.Sessions;

/// <summary>What one session exchange did, for a screen to show and a test to
/// assert.
/// <para>
/// <paramref name="Pulled"/> counts what came back and <paramref name="Applied"/>
/// what was kept, and the two differ on purpose: this device's own records travel
/// the feed like everybody else's and are dropped on arrival, so "pulled 40,
/// applied 0" is what a single-device owner sees every cycle and is entirely
/// healthy. There is no <c>Skipped</c> counterpart to
/// <c>TaskSyncSummary.Skipped</c> here — a session record has no document this
/// build could fail to read, because the service refuses an invalid record for the
/// whole batch at the edge rather than storing one.
/// </para></summary>
public sealed record SessionSyncSummary(int Pushed, int Pulled, int Applied, DateTimeOffset At);

/// <summary>
/// One exchange over the session replica: push what this machine has seen, pull
/// what the other environments reported.
/// <para>
/// The two halves are separate methods as well as a combined one, for the reason
/// <see cref="TaskSyncSession"/> keeps them apart: they fail separately, and a
/// person may want only one of them — pushing works while a cursor is being
/// reissued, and pulling works on a machine that has run no agent today.
/// </para>
/// <para>
/// <strong>Which sessions go, and what of each, is the Sessions context's.</strong> The
/// exchange asks <see cref="ISessionReplication"/> for this machine's sessions that moved and
/// hands it the records it pulled (local ADR 0078): only the machine that gathered a session
/// pushes it, and the record is built and kept in the Sessions adapters. Here are the batching,
/// the watermark, the cursor and the activity log.
/// </para>
/// </summary>
public sealed class SessionSyncSession
{
    /// <summary>
    /// How many records go in one push.
    /// <para>
    /// The service caps a batch at 500 and answers
    /// <see cref="SyncErrorCodes.SessionBatchTooLarge"/> above it. This is the same
    /// 200 <c>TaskSyncSession</c> batches at and for the same argument: large
    /// enough that a machine returning from a week away sends a handful of
    /// requests rather than hundreds, small enough that a failure loses one
    /// batch's worth of progress rather than the run's, and well below the cap so
    /// that reaching the cap means a client that stopped batching rather than a
    /// busy week.
    /// </para>
    /// </summary>
    private const int PushBatchSize = 200;

    /// <summary>
    /// How many activity intervals go in one push, summed over every record in it.
    /// <para>
    /// A second bound beside the count, because the count stopped bounding the
    /// weight the day a record could carry a thousand intervals: two hundred such
    /// records would be around 19 MB against a service body limit of 1 MB. Four
    /// thousand intervals is about 450 KB on the wire — under half the limit, so
    /// the base records beside them and the JSON around them have room — and a
    /// batch is flushed <em>before</em> the record that would take it over. A
    /// single record always fits alone: the mapping caps each list —
    /// <see cref="SessionRecordLimits.IntervalsPerList"/> for each interval list and the
    /// human turns, <see cref="SessionRecordLimits.LimitHitsPerList"/> for the hits —
    /// so no record weighs more than sixteen hundred.
    /// </para>
    /// <para>
    /// Most batches never come near it. A session weighs a handful of intervals on
    /// an ordinary day, so the count cap is the one that splits a busy week and this
    /// one is for the machine that has been folding a long-running agent for a
    /// month.
    /// </para>
    /// </summary>
    private const int PushBatchIntervals = 4_000;

    private readonly SessionSyncClient _client;
    private readonly ISessionReplication _sessions;
    private readonly ISessionSyncStateStore _state;
    private readonly IDeviceCredentialStore _credentials;
    private readonly TimeProvider _time;
    private readonly SyncActivityLog? _activity;

    /// <param name="sessions">The Sessions context's answer: this machine's sessions as
    /// records, and where the pulled records are kept.</param>
    /// <param name="activity">Where each record that moves is written down by
    /// name, or null on a head with nothing to show one in. A sent record is
    /// named by the local session's title, and a received one by the title it
    /// carries or, from a device that predates the field, by the machine it came
    /// from.</param>
    public SessionSyncSession(
        SessionSyncClient client,
        ISessionReplication sessions,
        ISessionSyncStateStore state,
        IDeviceCredentialStore credentials,
        TimeProvider time,
        SyncActivityLog? activity = null)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(sessions);
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(credentials);
        ArgumentNullException.ThrowIfNull(time);

        _client = client;
        _sessions = sessions;
        _state = state;
        _credentials = credentials;
        _time = time;
        _activity = activity;
    }

    /// <summary>
    /// Sends every local session that has moved since the watermark.
    /// <para>
    /// The watermark advances to the highest <c>LastActivityAt</c> that was
    /// actually accepted, and never to <see cref="TimeProvider.GetUtcNow"/>. A
    /// session that takes a turn while a batch is in flight carries a stamp
    /// between the two, and a watermark set to now would step over it: that
    /// reading would never be selected again, and every other machine would go on
    /// showing the session as it was before the turn, with nothing failing to say
    /// so.
    /// </para>
    /// <para>
    /// It advances per batch rather than at the end, so a run that dies on the
    /// third batch of five keeps the first two. Resending is free: the replica
    /// keys a session document on the machine id, the agent and the session id, so
    /// a record sent twice lands on the document it already wrote.
    /// </para>
    /// <para>
    /// <strong>And never into the middle of a stamp.</strong> The selection is
    /// strictly greater than the watermark, and <c>LastActivityAt</c> is not
    /// unique — several sessions can fall back on the same file timestamp, and a
    /// machine that has just been restored gets a whole folder of them. A batch
    /// boundary inside a shared stamp therefore has to stop short of it, or every
    /// session still carrying that stamp is excluded from every future run.
    /// </para>
    /// <para>
    /// Which sessions are pending, and the record each goes as, are the Sessions
    /// context's answer — see <see cref="ISessionReplication.ListChangedSinceAsync"/>.
    /// </para>
    /// </summary>
    public async Task<Result<SessionSyncSummary>> PushAsync(CancellationToken cancellationToken = default)
    {
        ReconcileIdentity();

        var watermark = _state.Current.PushWatermark;

        var outgoing = await _sessions
            .ListChangedSinceAsync(watermark, cancellationToken)
            .ConfigureAwait(false);

        var pushed = 0;

        if (outgoing.Count == 0) return Result.Success(new SessionSyncSummary(pushed, 0, 0, _time.GetUtcNow()));

        var sent = 0;

        foreach (var batch in Batches(outgoing))
        {
            var response = await _client
                .PushAsync([.. batch.Select(item => item.Record)], cancellationToken)
                .ConfigureAwait(false);

            Error? failure = response switch
            {
                Ok<PushSessionsResponse>(var answer) => Sent(answer),
                Error error => error,
                Failure { Error: var error } => error,
            };
            if (failure is { } failed) return failed;

            // Null once the batch is counted, logged and past the watermark, so the loop goes on.
            Error? Sent(PushSessionsResponse answer)
            {
                pushed += answer.Accepted;
                sent += batch.Count;

                // One RecordRange per batch, so the footer redraws once per request.
                if (_activity is { } syncLog)
                {
                    syncLog.RecordRange(batch.Select(item => syncLog.Entry(
                        SyncDirection.Sent, SyncItemKind.Session, item.SessionId, item.Title)));
                }

                if (ReplicaRoutes.WatermarkAfter(batch, final: sent >= outgoing.Count, item => item.LastActivityAt) is { } advanced)
                {
                    _state.Save(_state.Current with { PushWatermark = advanced });
                }
                return null;
            }
        }

        return Result.Success(new SessionSyncSummary(pushed, 0, 0, _time.GetUtcNow()));
    }

    /// <summary>
    /// The outgoing records cut into pushes: at most <see cref="PushBatchSize"/>
    /// records and at most <see cref="PushBatchIntervals"/> intervals per push,
    /// whichever is reached first, in the order the records were given.
    /// <para>
    /// The weight check runs before a record is added, so a batch is flushed ahead
    /// of the record that would take it over rather than after — and a batch that
    /// is empty always takes the next record whatever it weighs, which is what
    /// keeps a single heavy record from being unsendable.
    /// </para>
    /// </summary>
    private static IEnumerable<IReadOnlyList<OutgoingSessionRecord>> Batches(IReadOnlyList<OutgoingSessionRecord> outgoing)
    {
        var batch = new List<OutgoingSessionRecord>();
        var weight = 0;

        foreach (var item in outgoing)
        {
            var cost = WeightOf(item.Record);

            if (batch.Count > 0 && (batch.Count == PushBatchSize || weight + cost > PushBatchIntervals))
            {
                yield return batch;

                batch = [];
                weight = 0;
            }

            batch.Add(item);
            weight += cost;
        }

        if (batch.Count > 0) yield return batch;
    }

    /// <summary>How many list items a record carries — both interval lists, its
    /// limit hits and its human turns together. A hit is a few more fields than an
    /// interval and there are at most a fifth as many, so counting it as one keeps the
    /// estimate inside the margin the batch cap already leaves; a turn is one instant,
    /// half an interval, and counts as one too. The scalars beside them are bounded
    /// by the count cap.</summary>
    private static int WeightOf(SessionRecord record) =>
        (record.Runs?.Count ?? 0) + (record.Waits?.Count ?? 0) + (record.LimitHits?.Count ?? 0) + (record.HumanTurns?.Count ?? 0);

    /// <summary>
    /// Reads the owner's session feed to its end and keeps what it read in one write,
    /// then the cursor that covers it, then the log of what it received.
    /// <para>
    /// It loops until the service says <c>HasMore</c> is false and
    /// <strong>never infers "caught up" from a short page</strong>. The contract is
    /// explicit that a page size is a hint to the store and not a promise, and the
    /// feed's position advances whether or not a page had anything in it — so an
    /// empty page still hands back a cursor worth keeping, and a page of three
    /// where a hundred were asked for says nothing at all about what is behind it.
    /// </para>
    /// <para>
    /// The records are kept in one write when the pull ends, and the cursor that
    /// covers them is saved straight after — on every way out: the feed saying it is
    /// done, a page that failed, an exception, a cancellation. Records before their
    /// cursor, because a cursor saved ahead of what it covers is a crash away from
    /// losing those records for good: the feed will not send them again. Once rather
    /// than per page, because each write is the whole held history, and a fresh
    /// device's first pull is many pages of it. A pull that fails or is cancelled part
    /// way still keeps what it read and resumes after it; only a process that dies
    /// mid-pull re-reads from where the last pull ended, and a re-read record lands
    /// where it already is. The steady-state pull is one page, where the two rules
    /// are the same. The sync activity log's "received" entries wait for both writes,
    /// so a pull whose write fails names nothing it did not keep.
    /// </para>
    /// <para>
    /// <strong>This device's own records are dropped.</strong> They travel the feed
    /// like every other machine's, and keeping them would put a second copy of
    /// every local session in the pane — one read off disk and one that had been
    /// round trip, differing in exactly the field that says which
    /// (<c>AgentSessionOrigin</c>). They are dropped on the machine id the
    /// service stamped rather than on anything this build could have set, which is
    /// what makes the test unfakeable.
    /// </para>
    /// <para>
    /// A cursor the service will not resume from is recovered from once, exactly as
    /// <see cref="TaskSyncSession.PullAsync"/> recovers: the cursor is forgotten on
    /// disk before the retry and the feed is read from the beginning, which is what
    /// a freshly paired device does anyway. Once and not in a loop, because a
    /// service answering "expired" to a pull that carried no cursor is saying
    /// something starting over cannot fix. <see cref="SyncErrorCodes.SyncCursorNotYours"/>
    /// is deliberately not on the list — a correctly-signed cursor for another
    /// owner's feed is the one event .devbook/arc42/adr/0005 §Consequences asks to be loud
    /// about.
    /// </para>
    /// </summary>
    public async Task<Result<SessionSyncSummary>> PullAsync(CancellationToken cancellationToken = default)
    {
        ReconcileIdentity();

        // Once, for a device that dropped its own records before it kept them: the
        // feed from its start, because the cursor has already passed every one of
        // them. A record that arrives twice lands where it already is.
        if (!_state.Current.KeepsOwnRecords)
        {
            _state.Save(_state.Current with { PullCursor = null, KeepsOwnRecords = true });
        }

        var cursor = _state.Current.PullCursor;
        var self = _credentials.Current?.DeviceId;
        var pulled = 0;
        var applied = 0;
        var startedOver = false;

        // What the pages brought, which of it was the other machines', and where the
        // feed stood after the last of them, held until the pull ends — see the
        // finally below.
        var kept = new List<SessionRecordEntry>();
        var received = new List<SessionRecordEntry>();
        var moved = false;

        try
        {
            var more = true;

            while (more)
            {
                var page = await _client
                    .PullAsync(cursor, SessionSyncClient.DefaultMaxItems, cancellationToken)
                    .ConfigureAwait(false);

                Error? failure = page switch
                {
                    Ok<PullSessionsResponse>(var feed) => Kept(feed),
                    Error error => StartedOverOr(error),
                    Failure { Error: var error } => StartedOverOr(error),
                };
                if (failure is { } failed) return failed;
            }

            // The error when starting over cannot help; null once the cursor and counts are reset.
            Error? StartedOverOr(Error error)
            {
                if (startedOver || cursor is null || !ReplicaRoutes.Retired(error.Code))
                {
                    return error;
                }

                startedOver = true;
                cursor = null;
                moved = false;
                _state.Save(_state.Current with { PullCursor = null });

                // The counts go with the cursor. What was kept before the restart
                // is about to arrive again, and a summary that added the two would
                // tell the person twice as much had arrived as did. The records
                // themselves stay: they are real, and arriving again lands them
                // where they already are.
                pulled = 0;
                applied = 0;

                return null;
            }

            // Null once the page is kept and the cursor moved; the last page ends the loop.
            Error? Kept(PullSessionsResponse feed)
            {
                pulled += feed.Sessions.Count;

                // Every record is kept, this machine's own included. The service holds
                // them for a year and the transcript behind one is gone after a month,
                // so the record is the only thing left to answer for a session of this
                // machine's once the assistant has cleaned its files away. The sources
                // that read the held set give way to the local reader for a session it
                // can still read — see CompositeAgentSessionSource. Only the other
                // machines' records count as received.
                kept.AddRange(feed.Sessions);

                var theirs = feed.Sessions
                    .Where(entry => self is null || entry.MachineId != self)
                    .ToList();

                applied += theirs.Count;
                received.AddRange(theirs);

                cursor = feed.Since;
                moved = true;

                more = feed.HasMore;
                return null;
            }
        }
        finally
        {
            // Every way out keeps what was read and then the cursor that covers it:
            // the end of the feed, a failed page, an exception, a cancellation. The
            // records first, so a save that throws leaves the cursor where it was
            // and the next pull reads them again rather than skipping them.
            if (kept.Count > 0) _sessions.Keep(kept);
            if (moved) _state.Save(_state.Current with { PullCursor = cursor });

            // And only then the log, in the order the pages brought them: a session
            // is received once it is kept. A save that threw has skipped this, and
            // the next pull — receiving the same records from the same cursor —
            // names them then, once, rather than this pull naming sessions this
            // device never held. One RecordRange for the pull, so the footer redraws once.
            if (received.Count > 0 && _activity is { } syncLog)
            {
                syncLog.RecordRange(received.Select(entry => syncLog.Entry(
                    SyncDirection.Received, SyncItemKind.Session, entry.Record.SessionId,
                    SessionTitle(entry.Record))));
            }
        }

        return Result.Success(new SessionSyncSummary(0, pulled, applied, _time.GetUtcNow()));
    }

    /// <summary>
    /// Push, then pull.
    /// <para>
    /// In that order because the pull is what tells this device it is up to date,
    /// and a pull that ran first would say so while this machine's own sessions
    /// were still unsent. A push that fails stops the exchange rather than being
    /// followed by a pull: the failure is almost always the service being
    /// unreachable, and a second call to say the same thing is a second thing for
    /// a person to read.
    /// </para>
    /// </summary>
    public async Task<Result<SessionSyncSummary>> SyncAsync(CancellationToken cancellationToken = default)
    {
        var push = await PushAsync(cancellationToken).ConfigureAwait(false);
        return push switch
        {
            Ok<SessionSyncSummary>(var pushSummary) => await PullAfterAsync(pushSummary).ConfigureAwait(false),
            Error error => error,
            Failure failure => failure,
        };

        async Task<Result<SessionSyncSummary>> PullAfterAsync(SessionSyncSummary pushSummary)
        {
            var pull = await PullAsync(cancellationToken).ConfigureAwait(false);
            return pull switch
            {
                Ok<SessionSyncSummary>(var pullSummary) => Result.Success(new SessionSyncSummary(
                    pushSummary.Pushed,
                    pullSummary.Pulled,
                    pullSummary.Applied,
                    _time.GetUtcNow())),
                Error error => error,
                Failure failure => failure,
            };
        }
    }

    /// <summary>What a record from another machine is called in the log: its own
    /// title, or — from a device that predates the field — what the Sessions screen
    /// groups by: the machine, then the repository and branch where the record
    /// names them.</summary>
    private static string SessionTitle(SessionRecord record)
    {
        if (!string.IsNullOrWhiteSpace(record.Title)) return record.Title;

        var where = record.RepositoryAlias is null
            ? null
            : record.Branch is null ? record.RepositoryAlias : $"{record.RepositoryAlias} on {record.Branch}";

        return where is null
            ? $"{record.AgentKind} session on {record.MachineName}"
            : $"{record.AgentKind} session on {record.MachineName} · {where}";
    }

    /// <summary>
    /// Starts the progress over when it was recorded for a different identity —
    /// the same check, for the same reason, as <c>TaskSyncSession.ReconcileIdentity</c>.
    /// This is the half that showed first: a device that forgot its credential and
    /// registered again kept a watermark at the newest session it had ever pushed,
    /// so the new owner was sent nothing older than that, and the second machine
    /// pairing in saw none of the first one's sessions while the first saw all of
    /// the second's. A state with no identity recorded predates the check and is
    /// reset too.
    /// </summary>
    private void ReconcileIdentity()
    {
        if (_credentials.Current is not { } me) return;

        var state = _state.Current;
        if (state.OwnerId == me.OwnerId && state.DeviceId == me.DeviceId) return;

        _state.Save(new SessionSyncState(DateTimeOffset.MinValue, null, me.OwnerId, me.DeviceId));
    }
}
