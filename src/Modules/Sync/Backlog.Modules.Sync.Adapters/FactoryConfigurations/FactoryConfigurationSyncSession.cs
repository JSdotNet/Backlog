using Backlog.Modules.Sync.Abstractions;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using Backlog.Modules.Sync.Abstractions.Services;
using Backlog.SharedKernel.Changes;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Backlog.Modules.Sync.Adapters.FactoryConfigurations;

/// <summary>What one exchange did, for a screen to show and a test to assert.
/// <paramref name="Pulled"/> counts what came back and <paramref name="Applied"/>
/// what was written; a device's own echo arrives and changes nothing.</summary>
public sealed record FactoryConfigurationSyncSummary(int Pushed, int Pulled, int Applied, DateTimeOffset At)
{
    /// <summary>
    /// Records offered in a push the replica did not take, because it already held
    /// that version or a later one.
    /// <para>
    /// Not a count of lost work. Most of it is a healthy echo: a record pulled from
    /// another device is stamped past this device's push watermark, so the next
    /// push offers it back, and the replica refuses it as the version it already
    /// holds — on every ordinary two-device cycle. Only the rest is two devices
    /// having saved one repository's configuration, the later stamp kept on both.
    /// </para>
    /// </summary>
    public int Refused { get; init; }

    /// <summary>Records left on this machine because the service would refuse
    /// them, each named in a warning.</summary>
    public int Skipped { get; init; }

    /// <summary>The sync service answered that it has no factory route: it is
    /// older than this client, and nothing was exchanged. Not a failure — the
    /// deployed service is updated by hand and lags — and nothing moved, so the
    /// next cycle after it is updated sends everything.</summary>
    public bool NotYetServed { get; init; }

    /// <summary>The sync service refused this device's autonomy records as a kind
    /// it does not know: it is older than this client. They wait, their watermark
    /// unmoved, while the configurations and the pull go on (local ADR 0081 §1).</summary>
    public bool AutonomyNotYetServed { get; init; }
}

/// <summary>
/// One exchange with the factory configuration replica (local ADR 0081 §1): push what
/// this device's Factory store changed, pull what other devices changed.
/// <see cref="DevbookSubjects.DevbookSubjectSyncSession"/>'s loop over the factory feed —
/// the watermark rules, the per-page cursor save, the once-only recovery from a
/// retired cursor, the push filter by the service's own rule — kept as a copy for
/// the reason that one is: the feeds fail separately and a shared loop would give
/// them one error to report.
/// <para>
/// As there, a sync service that predates factory configurations
/// answers a bare 404, with no problem code, for the route, and
/// <see cref="SyncAsync"/> reads that — and only that — as "not yet" (<see cref="FactoryConfigurationSyncSummary.NotYetServed"/>) rather than a
/// failure, so a desktop ahead of the deployed service neither reports an error
/// every five minutes nor moves its progress.
/// </para>
/// </summary>
public sealed partial class FactoryConfigurationSyncSession
{
    /// <summary>How many changes go in one push: 5, half the service's cap of 10. A record
    /// may carry forty versions of a configuration up to 32 KB each, so a batch at the bound
    /// is about 6.5 million characters — a fifth of the service's 32 MB body limit.</summary>
    internal const int PushBatchSize = 5;

    /// <summary>The code <c>SyncHttp</c> gives a 404 whose body carries none —
    /// what an older service answers for a route it does not map.</summary>
    private const string UnmappedRouteCode = "sync.http_404";

    private readonly FactoryConfigurationSyncClient _client;
    private readonly FactoryConfigurationReplicaMerge _merge;
    private readonly IFactoryConfigurationReplication _replication;
    private readonly IFactoryConfigurationSyncStateStore _state;
    private readonly IDeviceCredentialStore _credentials;
    private readonly TimeProvider _time;
    private readonly ILogger _log;

    /// <param name="credentials">Whose device this is, checked against the
    /// recorded progress before either half runs.</param>
    /// <param name="log">Where a record left out of a push is named.</param>
    public FactoryConfigurationSyncSession(
        FactoryConfigurationSyncClient client,
        FactoryConfigurationReplicaMerge merge,
        IFactoryConfigurationReplication replication,
        IFactoryConfigurationSyncStateStore state,
        IDeviceCredentialStore credentials,
        TimeProvider time,
        ILogger<FactoryConfigurationSyncSession>? log = null)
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
        _log = log ?? NullLogger<FactoryConfigurationSyncSession>.Instance;
    }

    /// <summary>Starts the progress over when it was recorded for a different
    /// identity — the check <c>TaskSyncSession.ReconcileIdentity</c>
    /// explains.</summary>
    private void ReconcileIdentity()
    {
        if (_credentials.Current is not { } me) return;

        var state = _state.Current;
        if (state.OwnerId == me.OwnerId && state.DeviceId == me.DeviceId) return;

        _state.Save(new FactoryConfigurationSyncState(DateTimeOffset.MinValue, null, me.OwnerId, me.DeviceId));
    }

    /// <summary>
    /// Sends everything this device has changed since the watermark, in batches,
    /// advancing the watermark per accepted batch and never into the middle of a
    /// shared stamp. A record the service would refuse is left out of its batch
    /// and named in a warning, and the watermark moves past it: none of its
    /// faults mends without a new version, and saving one stamps it past the
    /// watermark again.
    /// <para>
    /// The configurations go first, under <see cref="FactoryConfigurationSyncState.PushWatermark"/>.
    /// The autonomy records follow in batches of their own, under
    /// <see cref="FactoryConfigurationSyncState.AutonomyPushWatermark"/>: a service
    /// older than kind <c>autonomy</c> refuses such a batch as invalid, and that
    /// refusal holds the autonomy records back — their watermark stays, so they go
    /// once the service knows the kind — without failing the exchange, so the
    /// configurations still travel and the pull still runs.
    /// </para>
    /// </summary>
    public async Task<Result<FactoryConfigurationSyncSummary>> PushAsync(CancellationToken cancellationToken = default)
    {
        ReconcileIdentity();

        var state = _state.Current;
        var since = state.PushWatermark < state.AutonomyPushWatermark ? state.PushWatermark : state.AutonomyPushWatermark;
        var changed = _replication.ListChangedSince(since);
        var counts = new PushCounts();

        var configurations = changed.Where(change => !IsAutonomy(change) && change.UpdatedAt > state.PushWatermark).ToList();
        var autonomy = changed.Where(change => IsAutonomy(change) && change.UpdatedAt > state.AutonomyPushWatermark).ToList();

        if (await PushInBatchesAsync(
            configurations,
            (current, advanced) => current with { PushWatermark = advanced },
            holdsBack: false,
            counts,
            cancellationToken).ConfigureAwait(false) is { } failed)
        {
            return failed;
        }

        if (await PushInBatchesAsync(
            autonomy,
            (current, advanced) => current with { AutonomyPushWatermark = advanced },
            holdsBack: true,
            counts,
            cancellationToken).ConfigureAwait(false) is { } autonomyFailed)
        {
            return autonomyFailed;
        }

        return Result.Success(new FactoryConfigurationSyncSummary(counts.Pushed, 0, 0, _time.GetUtcNow())
        {
            Refused = counts.Refused,
            Skipped = counts.Skipped,
            AutonomyNotYetServed = counts.HeldBack,
        });
    }

    private static bool IsAutonomy(FactoryConfigurationChange change) =>
        string.Equals(change.Configuration?.Kind, FactoryConfigurationRecordLimits.AutonomyKind, StringComparison.Ordinal);

    /// <summary>What one push counted across both kinds.</summary>
    private sealed class PushCounts
    {
        public int Pushed { get; set; }

        public int Refused { get; set; }

        public int Skipped { get; set; }

        public bool HeldBack { get; set; }
    }

    /// <summary>
    /// Pushes <paramref name="pending"/> in batches, moving the watermark
    /// <paramref name="advance"/> names per accepted batch. Answers the failure that
    /// ends the exchange, or null. With <paramref name="holdsBack"/>, a batch the
    /// service refuses as invalid — a service that predates the kind — stops this
    /// kind's push with its watermark where it was, and is no failure.
    /// </summary>
    private async Task<Error?> PushInBatchesAsync(
        IReadOnlyList<FactoryConfigurationChange> pending,
        Func<FactoryConfigurationSyncState, DateTimeOffset, FactoryConfigurationSyncState> advance,
        bool holdsBack,
        PushCounts counts,
        CancellationToken cancellationToken)
    {
        for (var start = 0; start < pending.Count; start += PushBatchSize)
        {
            var batch = pending.Skip(start).Take(PushBatchSize).ToList();
            var changes = new List<FactoryConfigurationChange>(batch.Count);

            foreach (var change in batch)
            {
                if (FactoryConfigurationRecordLimits.WhyRefused(change) is { } reason)
                {
                    LogConfigurationLeftOutOfPush(_log, change.Id, Describe(change.Configuration), reason);

                    counts.Skipped++;
                    continue;
                }

                changes.Add(change);
            }

            if (changes.Count > 0)
            {
                var response = await _client.PushAsync(changes, cancellationToken).ConfigureAwait(false);

                if (response is Ok<PushFactoryConfigurationsResponse>(var answer))
                {
                    counts.Pushed += answer.Accepted;
                    counts.Refused += Math.Max(0, changes.Count - answer.Accepted);
                }
                else if (response is Error error)
                {
                    if (!holdsBack || error.Type != ErrorType.Validation || !string.Equals(error.Code, SyncErrorCodes.FactoryConfigurationInvalid, StringComparison.Ordinal))
                    {
                        return error;
                    }

                    if (Interlocked.Exchange(ref s_autonomyHeldBackLogged, 1) == 0)
                    {
                        LogAutonomyHeldBack(_log, error.Code);
                    }

                    counts.HeldBack = true;
                    return null;
                }
                else if (response is Failure { Error: var firstError })
                {
                    if (!holdsBack || firstError.Type != ErrorType.Validation || !string.Equals(firstError.Code, SyncErrorCodes.FactoryConfigurationInvalid, StringComparison.Ordinal))
                    {
                        return firstError;
                    }

                    if (Interlocked.Exchange(ref s_autonomyHeldBackLogged, 1) == 0)
                    {
                        LogAutonomyHeldBack(_log, firstError.Code);
                    }

                    counts.HeldBack = true;
                    return null;
                }
            }

            if (ReplicaRoutes.WatermarkAfter(batch, final: start + batch.Count >= pending.Count, change => change.UpdatedAt) is { } advanced)
            {
                _state.Save(advance(_state.Current, advanced));
            }
        }

        return null;
    }

    /// <summary>Whether this process has said, once, that the service refused the
    /// autonomy records — a warning every five minutes would bury the rest of the log.</summary>
    private static int s_autonomyHeldBackLogged;

    /// <summary>
    /// Reads the owner's feed to its end, applying each page and saving the
    /// cursor after each, until the service says there is no more. A cursor the
    /// service will not resume from is forgotten once and the feed read from the
    /// beginning, as <see cref="TaskSyncSession.PullAsync"/> does.
    /// </summary>
    public async Task<Result<FactoryConfigurationSyncSummary>> PullAsync(CancellationToken cancellationToken = default)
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
                .PullAsync(cursor, FactoryConfigurationSyncClient.DefaultMaxItems, cancellationToken)
                .ConfigureAwait(false);

            Error? failure = page switch
            {
                Ok<PullFactoryConfigurationsResponse>(var feed) => Applied(feed),
                Error error => StartedOverOr(error),
                Failure { Error: var error } => StartedOverOr(error),
            };
            if (failure is { } failed) return failed;
        }

        return Result.Success(new FactoryConfigurationSyncSummary(0, pulled, applied, _time.GetUtcNow()));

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
        Error? Applied(PullFactoryConfigurationsResponse feed)
        {
            pulled += feed.Configurations.Count;
            // One applied page is one sync change set (local ADR 0071 §2).
            using (ChangeContext.Begin(ChangeActor.Sync, "applying a factory configuration sync page"))
            {
                applied += _merge.Apply(feed.Configurations).Applied;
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
    public async Task<Result<FactoryConfigurationSyncSummary>> SyncAsync(CancellationToken cancellationToken = default)
    {
        var push = await PushAsync(cancellationToken).ConfigureAwait(false);
        return push switch
        {
            Ok<FactoryConfigurationSyncSummary>(var pushSummary) => await PullAfterAsync(pushSummary).ConfigureAwait(false),
            Error error => NotYetOr(error),
            Failure { Error: var error } => NotYetOr(error),
        };

        async Task<Result<FactoryConfigurationSyncSummary>> PullAfterAsync(FactoryConfigurationSyncSummary pushSummary)
        {
            var pull = await PullAsync(cancellationToken).ConfigureAwait(false);
            return pull switch
            {
                Ok<FactoryConfigurationSyncSummary>(var pullSummary) => Result.Success(new FactoryConfigurationSyncSummary(
                    pushSummary.Pushed,
                    pullSummary.Pulled,
                    pullSummary.Applied,
                    _time.GetUtcNow())
                {
                    Refused = pushSummary.Refused,
                    Skipped = pushSummary.Skipped,
                    AutonomyNotYetServed = pushSummary.AutonomyNotYetServed,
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
    private Result<FactoryConfigurationSyncSummary> NotYetOr(Error error)
    {
        if (error.Type != ErrorType.NotFound || !string.Equals(error.Code, UnmappedRouteCode, StringComparison.Ordinal))
        {
            return Result.Failure<FactoryConfigurationSyncSummary>(error);
        }

        LogRouteNotYetServed(_log, error.Code);

        return Result.Success(new FactoryConfigurationSyncSummary(0, 0, 0, _time.GetUtcNow()) { NotYetServed = true });
    }

    /// <summary>The record as a warning names it — <c>alias/kind</c> — without its
    /// configuration, which may be long. Either field may be missing on a refused record.</summary>
    private static string Describe(FactoryConfigurationPayload? record) =>
        record is null ? "(no record)" : $"{record.RepositoryAlias}/{record.Kind}";

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Leaving factory configuration {ConfigurationId} ({Record}) out of the push, because the sync service "
            + "would refuse it and every record sent beside it. {Reason}")]
    private static partial void LogConfigurationLeftOutOfPush(ILogger logger, Guid configurationId, string record, string reason);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "The sync service refused this device's autonomy records ({Code}); it predates them. They wait, "
            + "and go once the service is updated; the factory configurations still sync.")]
    private static partial void LogAutonomyHeldBack(ILogger logger, string code);

    [LoggerMessage(Level = LogLevel.Debug, Message = "The sync service has no factory configuration route yet ({Code}); nothing was exchanged.")]
    private static partial void LogRouteNotYetServed(ILogger logger, string code);
}
