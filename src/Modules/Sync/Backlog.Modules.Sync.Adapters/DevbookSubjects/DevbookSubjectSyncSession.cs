using Backlog.Modules.Sync.Abstractions;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using Backlog.Modules.Sync.Abstractions.Services;
using Backlog.SharedKernel.Changes;
using JSdotNet.Domain.Rules;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Backlog.Modules.Sync.Adapters.DevbookSubjects;

/// <summary>What one exchange did, for a screen to show and a test to assert.
/// <paramref name="Pulled"/> counts what came back and <paramref name="Applied"/>
/// what was written; a device's own echo arrives and changes nothing.</summary>
public sealed record DevbookSubjectSyncSummary(int Pushed, int Pulled, int Applied, DateTimeOffset At)
{
    /// <summary>
    /// States offered in a push the replica did not take, because it already held
    /// that version or a later one.
    /// <para>
    /// Not a count of lost work. Most of it is a healthy echo: a state pulled from
    /// another device is stamped past this device's push watermark, so the next
    /// push offers it back, and the replica refuses it as the version it already
    /// holds — on every ordinary two-device cycle. Only the rest is two devices
    /// having set one subject, the later stamp kept on both.
    /// </para>
    /// </summary>
    public int Refused { get; init; }

    /// <summary>States left on this machine because the service would refuse
    /// them, each named in a warning.</summary>
    public int Skipped { get; init; }

    /// <summary>The sync service answered that it has no subject route: it is
    /// older than this client, and nothing was exchanged. Not a failure — the
    /// deployed service is updated by hand and lags — and nothing moved, so the
    /// next cycle after it is updated sends everything.</summary>
    public bool NotYetServed { get; init; }
}

/// <summary>
/// One exchange with the devbook subject replica: push what this device's
/// subject state store changed, pull what other devices changed.
/// <see cref="Annotations.AnnotationSyncSession"/>'s loop over the subject feed —
/// the watermark rules, the per-page cursor save, the once-only recovery from a
/// retired cursor, the push filter by the service's own rule — kept as a copy for
/// the reason that one is: the feeds fail separately and a shared loop would give
/// them one error to report.
/// <para>
/// One thing more than its model: a sync service that predates subject state
/// answers a bare 404, with no problem code, for the route, and
/// <see cref="SyncAsync"/> reads that — and only that — as "not yet" (<see cref="DevbookSubjectSyncSummary.NotYetServed"/>) rather than a
/// failure, so a desktop ahead of the deployed service neither reports an error
/// every five minutes nor moves its progress.
/// </para>
/// </summary>
public sealed partial class DevbookSubjectSyncSession
{
    /// <summary>How many changes go in one push — the annotation batch size, well
    /// below the service's cap.</summary>
    private const int PushBatchSize = 200;

    /// <summary>
    /// A state the sync service would refuse stays on this device: it is left out of the
    /// push and named in a warning, by the rule the sync endpoint runs
    /// (<c>.devbook/domain/devbook/domain.invariants.md</c>, local ADR 0079). Declared here
    /// because this session is the one place it is kept.
    /// </summary>
    public static readonly Guard<DevbookSubjectChange> RefusedStateStaysOnDevice = Rule.Guard<DevbookSubjectChange>(
        "devbook.subject-state.refused-state-stays-on-device",
        change => DevbookSubjectRecordLimits.WhyRefused(change) is null,
        change => DevbookSubjectRecordLimits.WhyRefused(change) ?? "The sync service would refuse this state.");

    /// <summary>The code <c>SyncHttp</c> gives a 404 whose body carries none —
    /// what an older service answers for a route it does not map.</summary>
    private const string UnmappedRouteCode = "sync.http_404";

    private readonly DevbookSubjectSyncClient _client;
    private readonly DevbookSubjectReplicaMerge _merge;
    private readonly IDevbookSubjectReplication _replication;
    private readonly IDevbookSubjectSyncStateStore _state;
    private readonly IDeviceCredentialStore _credentials;
    private readonly TimeProvider _time;
    private readonly ILogger _log;

    /// <param name="credentials">Whose device this is, checked against the
    /// recorded progress before either half runs.</param>
    /// <param name="log">Where a state left out of a push is named.</param>
    public DevbookSubjectSyncSession(
        DevbookSubjectSyncClient client,
        DevbookSubjectReplicaMerge merge,
        IDevbookSubjectReplication replication,
        IDevbookSubjectSyncStateStore state,
        IDeviceCredentialStore credentials,
        TimeProvider time,
        ILogger<DevbookSubjectSyncSession>? log = null)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(merge);
        ArgumentNullException.ThrowIfNull(replication);
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(credentials);
        ArgumentNullException.ThrowIfNull(time);

        _client = client;
        _merge = merge;
        _replication = replication;
        _state = state;
        _credentials = credentials;
        _time = time;
        _log = log ?? NullLogger<DevbookSubjectSyncSession>.Instance;
    }

    /// <summary>Starts the progress over when it was recorded for a different
    /// identity — the check <c>TaskSyncSession.ReconcileIdentity</c>
    /// explains.</summary>
    private void ReconcileIdentity()
    {
        if (_credentials.Current is not { } me) return;

        var state = _state.Current;
        if (state.OwnerId == me.OwnerId && state.DeviceId == me.DeviceId) return;

        _state.Save(new DevbookSubjectSyncState(DateTimeOffset.MinValue, null, me.OwnerId, me.DeviceId));
    }

    /// <summary>
    /// Sends everything this device has changed since the watermark, in batches,
    /// advancing the watermark per accepted batch and never into the middle of a
    /// shared stamp. A state the service would refuse is left out of its batch
    /// and named in a warning, and the watermark moves past it: none of its
    /// faults mends without a new state, and setting one stamps it past the
    /// watermark again.
    /// </summary>
    public async Task<Result<DevbookSubjectSyncSummary>> PushAsync(CancellationToken cancellationToken = default)
    {
        ReconcileIdentity();

        var pending = _replication.ListChangedSince(_state.Current.PushWatermark);
        var pushed = 0;
        var refused = 0;
        var skipped = 0;

        for (var start = 0; start < pending.Count; start += PushBatchSize)
        {
            var batch = pending.Skip(start).Take(PushBatchSize).ToList();
            var changes = new List<DevbookSubjectChange>(batch.Count);

            foreach (var change in batch)
            {
                var verdict = RefusedStateStaysOnDevice.Enforce(change);
                if (verdict is Error refusal)
                {
                    LogSubjectLeftOutOfPush(_log, change.Id, CanonicalKey(change.Subject), refusal.Message);

                    skipped++;
                    continue;
                }

                if (verdict is Failure { Error: var firstRefusal })
                {
                    LogSubjectLeftOutOfPush(_log, change.Id, CanonicalKey(change.Subject), firstRefusal.Message);

                    skipped++;
                    continue;
                }

                changes.Add(change);
            }

            if (changes.Count > 0)
            {
                var response = await _client.PushAsync(changes, cancellationToken).ConfigureAwait(false);
                Error? failure = response switch
                {
                    Ok<PushDevbookSubjectsResponse>(var answer) => Counted(answer),
                    Error error => error,
                    Failure { Error: var error } => error,
                };
                if (failure is { } failed) return failed;
            }

            // Null once the batch is counted, so the push goes on.
            Error? Counted(PushDevbookSubjectsResponse answer)
            {
                pushed += answer.Accepted;
                refused += Math.Max(0, changes.Count - answer.Accepted);
                return null;
            }

            if (ReplicaRoutes.WatermarkAfter(batch, final: start + batch.Count >= pending.Count, change => change.UpdatedAt) is { } advanced)
            {
                _state.Save(_state.Current with { PushWatermark = advanced });
            }
        }

        return Result.Success(new DevbookSubjectSyncSummary(pushed, 0, 0, _time.GetUtcNow()) { Refused = refused, Skipped = skipped });
    }

    /// <summary>
    /// Reads the owner's feed to its end, applying each page and saving the
    /// cursor after each, until the service says there is no more. A cursor the
    /// service will not resume from is forgotten once and the feed read from the
    /// beginning, as <see cref="TaskSyncSession.PullAsync"/> does.
    /// </summary>
    public async Task<Result<DevbookSubjectSyncSummary>> PullAsync(CancellationToken cancellationToken = default)
    {
        ReconcileIdentity();

        var cursor = _state.Current.PullCursor;
        var pulled = 0;
        var applied = 0;
        var startedOver = false;
        var more = true;

        while (more)
        {
            var page = await _client
                .PullAsync(cursor, DevbookSubjectSyncClient.DefaultMaxItems, cancellationToken)
                .ConfigureAwait(false);

            Error? failure = page switch
            {
                Ok<PullDevbookSubjectsResponse>(var feed) => Applied(feed),
                Error error => StartedOverOr(error),
                Failure { Error: var error } => StartedOverOr(error),
            };
            if (failure is { } failed) return failed;
        }

        return Result.Success(new DevbookSubjectSyncSummary(0, pulled, applied, _time.GetUtcNow()));

        // The error when starting over cannot help; null once the cursor and counts are reset.
        Error? StartedOverOr(Error error)
        {
            if (startedOver || cursor is null || !ReplicaRoutes.Retired(error.Code))
            {
                return error;
            }

            startedOver = true;
            cursor = null;
            _state.Save(_state.Current with { PullCursor = null });
            pulled = 0;
            applied = 0;

            return null;
        }

        // Null once the page is applied and its cursor saved; the last page ends the loop.
        Error? Applied(PullDevbookSubjectsResponse feed)
        {
            pulled += feed.Subjects.Count;
            // One applied page is one sync change set (local ADR 0071 §2).
            using (ChangeContext.Begin(ChangeActor.Sync, "applying a Devbook subject sync page"))
            {
                applied += _merge.Apply(feed.Subjects).Applied;
            }

            cursor = feed.Since;
            _state.Save(_state.Current with { PullCursor = cursor });

            more = feed.HasMore;
            return null;
        }
    }

    /// <summary>Push, then pull; a failed push stops the exchange. A bare 404
    /// from either half is a service without the route — see the class remarks —
    /// and ends the exchange as a success that says so.</summary>
    public async Task<Result<DevbookSubjectSyncSummary>> SyncAsync(CancellationToken cancellationToken = default)
    {
        var push = await PushAsync(cancellationToken).ConfigureAwait(false);
        return push switch
        {
            Ok<DevbookSubjectSyncSummary>(var pushSummary) => await PullAfterAsync(pushSummary).ConfigureAwait(false),
            Error error => NotYetOr(error),
            Failure { Error: var error } => NotYetOr(error),
        };

        async Task<Result<DevbookSubjectSyncSummary>> PullAfterAsync(DevbookSubjectSyncSummary pushSummary)
        {
            var pull = await PullAsync(cancellationToken).ConfigureAwait(false);
            return pull switch
            {
                Ok<DevbookSubjectSyncSummary>(var pullSummary) => Result.Success(new DevbookSubjectSyncSummary(
                    pushSummary.Pushed,
                    pullSummary.Pulled,
                    pullSummary.Applied,
                    _time.GetUtcNow())
                {
                    Refused = pushSummary.Refused,
                    Skipped = pushSummary.Skipped,
                }),
                Error error => NotYetOr(error),
                Failure { Error: var error } => NotYetOr(error),
            };
        }
    }

    /// <summary>
    /// A failure, unless it is the bare 404 a service without the route answers:
    /// no problem code, so <c>SyncHttp</c> named it <see cref="UnmappedRouteCode"/>.
    /// A 404 that carries a code is the service saying something specific about
    /// this request, and fails as it would on any other feed — read as "not yet",
    /// it would leave the feed never syncing with nothing shown.
    /// </summary>
    private Result<DevbookSubjectSyncSummary> NotYetOr(Error error)
    {
        if (error.Type != ErrorType.NotFound || !string.Equals(error.Code, UnmappedRouteCode, StringComparison.Ordinal))
        {
            return Result.Failure<DevbookSubjectSyncSummary>(error);
        }

        LogRouteNotYetServed(_log, error.Code);

        return Result.Success(new DevbookSubjectSyncSummary(0, 0, 0, _time.GetUtcNow()) { NotYetServed = true });
    }

    /// <summary>The subject's canonical key as the Devbook contract spells it —
    /// <c>kind:key</c>, and <c>#pr</c> after a decision record's — so the warning
    /// names it as it did when it read the stored record.</summary>
    private static string CanonicalKey(DevbookSubjectPayload subject) =>
        // Spelled as DevbookSubject.CanonicalKey (Backlog.Modules.Devbook.Abstractions) spells
        // it, switching on the kind: a decision record always carries the '#', a null pull
        // request included.
        string.Equals(subject.Kind, "decision", StringComparison.Ordinal)
            ? $"{subject.Kind}:{subject.Key}#{subject.PullRequest}"
            : $"{subject.Kind}:{subject.Key}";

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Leaving devbook subject {SubjectId} ({SubjectKey}) out of the push, because the sync service "
            + "would refuse it and every state sent beside it. {Reason}")]
    private static partial void LogSubjectLeftOutOfPush(ILogger logger, Guid subjectId, string subjectKey, string reason);

    [LoggerMessage(Level = LogLevel.Debug, Message = "The sync service has no devbook subject route yet ({Code}); nothing was exchanged.")]
    private static partial void LogRouteNotYetServed(ILogger logger, string code);
}
