using System.Net;

using Backlog.Modules.Sessions.Adapters.Sync;
using Backlog.Modules.Sync.Adapters.Sessions;
using Backlog.Modules.Sessions.Abstractions;
using Backlog.Modules.Sync.Abstractions;
using Backlog.SharedKernel.Changes;

using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.Sync.Adapters.UnitTests;

/// <summary>
/// The session loop: when it runs, when it refuses to, and what it does with a
/// cycle that fails.
/// <para>
/// Every failure covered here is silent in the product. A loop that never started,
/// a loop that stopped after the first offline cycle, and a loop still running
/// after the feature was switched off all look exactly like a device that has
/// nothing to sync — there is no screen and no log line that tells them apart.
/// </para>
/// <para>
/// The worker drives a real <see cref="SessionSyncSession"/> over a scripted wire
/// rather than a stand-in, for the reason <see cref="TaskSyncWorkerTests"/> does:
/// half of what these assert is the exchange's own behaviour, and a seam between
/// the two would have tested neither.
/// </para>
/// </summary>
public sealed class SessionSyncWorkerTests : CredentialGatedSyncWorkerTests
{
    private protected override IGateFixture CreateUnpaired() => Fixture.Create(featureOn: true, paired: false);

    private protected override IGateFixture CreatePaired() => Fixture.Create(featureOn: true, paired: true);

    private protected override TimeSpan FirstCycleDelay => SessionSyncWorker.FirstCycleDelay;

    private protected override DeviceCredential PairedCredential => Paired;

    private static readonly DateTimeOffset Noon = new(2026, 9, 7, 12, 0, 0, TimeSpan.Zero);

    private static readonly DeviceCredential Paired = new(
        Guid.Parse("11111111-1111-1111-1111-111111111111"),
        Guid.Parse("22222222-2222-2222-2222-222222222222"),
        "Workshop PC",
        "a-registration-credential");

    /// <summary>
    /// <strong>Off means inert, not quiet.</strong> A person who has switched
    /// sync off has asked for records of what their agents have been doing
    /// to stay on the machine, and a loop that went on exchanging — even one that
    /// discarded what it got — would be the one thing the switch exists to stop.
    /// Asserted on the wire and not on a summary, because a request that was made
    /// and thrown away has still been made.
    /// </summary>
    [Fact]
    public void No_request_is_made_while_the_sync_feature_is_off()
    {
        using var fixture = Fixture.Create(featureOn: false, paired: true);

        fixture.Clock.Advance(Fixture.WellPastSeveralCycles);

        Assert.Equal(0, fixture.SessionsResolved);
        Assert.Empty(fixture.Handler.Requests);
    }

    /// <summary>Pressing the button while the feature is off does nothing either.
    /// The gate is read inside the cycle and not only when the timer was arranged,
    /// because a request from a screen arrives without passing the timer at
    /// all.</summary>
    [Fact]
    public async Task An_explicit_request_while_the_feature_is_off_makes_no_request()
    {
        using var fixture = Fixture.Create(featureOn: false, paired: true);

        await fixture.Worker.RequestSyncAsync();

        Assert.Empty(fixture.Handler.Requests);
    }

    /// <summary>Switching it on starts the loop where it stands, because the person
    /// who has just switched it on is looking at the screen to see whether it works.
    /// Switching it off stops it the same way, without a restart.</summary>
    [Fact]
    public async Task Switching_the_feature_on_starts_the_loop_and_switching_it_off_stops_it()
    {
        using var fixture = Fixture.Create(featureOn: false, paired: true);

        var first = fixture.NextCycle();
        _ = fixture.Features.SetEnabled(SyncFeatures.Sync, true);
        fixture.Clock.Advance(SessionSyncWorker.FirstCycleDelay);
        await first.WaitAsync(Fixture.Patience, TestContext.Current.CancellationToken);

        Assert.Equal(1, fixture.SessionsResolved);

        _ = fixture.Features.SetEnabled(SyncFeatures.Sync, false);
        fixture.Clock.Advance(Fixture.WellPastSeveralCycles);

        Assert.Equal(1, fixture.SessionsResolved);
    }

    /// <summary>The loop keeps ticking after a cycle that could not reach the
    /// service. A background loop that gave up on the first offline cycle would stop
    /// syncing for the rest of the session on a laptop that briefly lost its
    /// network, and nothing would say so.</summary>
    [Fact]
    public async Task A_failed_cycle_does_not_stop_the_loop()
    {
        using var fixture = Fixture.Create(
            featureOn: true,
            paired: true,
            respond: (_, _) => throw new HttpRequestException("No route to host."));

        var first = fixture.NextCycle();
        fixture.Clock.Advance(SessionSyncWorker.FirstCycleDelay);
        await first.WaitAsync(Fixture.Patience, TestContext.Current.CancellationToken);

        Assert.NotNull(fixture.Worker.LastError);

        var second = fixture.NextCycle();
        fixture.Clock.Advance(SessionSyncWorker.CyclePeriod);
        await second.WaitAsync(Fixture.Patience, TestContext.Current.CancellationToken);

        Assert.Equal(2, fixture.SessionsResolved);
    }

    /// <summary>A head that composed no session — no sessions to replicate — has
    /// nothing to do rather than an error every five minutes.</summary>
    [Fact]
    public async Task A_host_that_composed_no_session_is_not_an_error()
    {
        using var fixture = Fixture.Create(featureOn: true, paired: true, compose: false);

        var first = fixture.NextCycle();
        fixture.Clock.Advance(SessionSyncWorker.FirstCycleDelay);
        await first.WaitAsync(Fixture.Patience, TestContext.Current.CancellationToken);

        Assert.Null(fixture.Worker.LastError);
        Assert.Null(fixture.Worker.LastSummary);
        Assert.Empty(fixture.Handler.Requests);
    }

    /// <summary>
    /// The first session cycle is deliberately not the first task cycle. Both loops
    /// start when the app does, and two exchanges firing into the same moment put
    /// four requests and two full catalog reads on top of the seconds that belong to
    /// drawing the window.
    /// </summary>
    [Fact]
    public void The_two_loops_do_not_fire_their_first_cycle_together()
    {
        Assert.NotEqual(TaskSyncWorker.FirstCycleDelay, SessionSyncWorker.FirstCycleDelay);
    }

    // --- A token refused mid-cycle --------------------------------------------

    /// <summary>
    /// The first cycle after the service restarted with a new signing key, which
    /// the footer's "Sync now" reaches too: the token this device holds is
    /// refused although it has not expired, and the cycle runs once more with a
    /// fresh one instead of ending on "Unauthorized". The task loop's rule, for
    /// the task loop's reason.
    /// </summary>
    [Fact]
    public async Task A_cycle_whose_token_was_refused_runs_once_more_at_once()
    {
        using var fixture = Fixture.Create(
            featureOn: true,
            paired: true,
            authenticated: true,
            respond: (request, index) => index == 0
                ? new HttpResponseMessage(HttpStatusCode.Unauthorized)
                : Fixture.Ordinary(request));

        var first = fixture.NextCycle();
        fixture.Clock.Advance(SessionSyncWorker.FirstCycleDelay);
        await first.WaitAsync(Fixture.Patience, TestContext.Current.CancellationToken);

        Assert.Null(fixture.Worker.LastError);
        Assert.NotNull(fixture.Worker.LastSummary);
        Assert.Equal(2, fixture.Handler.Requests.Count);
        Assert.Equal(2, fixture.TokenRequests);
    }

    /// <summary>Inherited ADR 0015: the one extra cycle is spent on a dropped
    /// token, not on a service that refuses this device. A second refusal is
    /// shown rather than asked again.</summary>
    [Fact]
    public async Task A_cycle_refused_twice_shows_the_failure_and_runs_no_third_time()
    {
        using var fixture = Fixture.Create(
            featureOn: true,
            paired: true,
            authenticated: true,
            respond: (_, _) => new HttpResponseMessage(HttpStatusCode.Unauthorized));

        var first = fixture.NextCycle();
        fixture.Clock.Advance(SessionSyncWorker.FirstCycleDelay);
        await first.WaitAsync(Fixture.Patience, TestContext.Current.CancellationToken);

        Assert.NotNull(fixture.Worker.LastError);
        Assert.Equal(2, fixture.Handler.Requests.Count);
    }

    /// <summary>A failure no token had a part in is left to the schedule and
    /// the button.</summary>
    [Fact]
    public async Task A_failure_with_no_token_refused_is_not_run_again_at_once()
    {
        using var fixture = Fixture.Create(
            featureOn: true,
            paired: true,
            authenticated: true,
            respond: (_, _) => StubHttpMessageHandler.Problem(
                HttpStatusCode.ServiceUnavailable,
                SyncErrorCodes.ReplicaUnavailable,
                "The replica is not reachable yet."));

        var first = fixture.NextCycle();
        fixture.Clock.Advance(SessionSyncWorker.FirstCycleDelay);
        await first.WaitAsync(Fixture.Patience, TestContext.Current.CancellationToken);

        Assert.Contains("not reachable", fixture.Worker.LastError, StringComparison.OrdinalIgnoreCase);
        Assert.Single(fixture.Handler.Requests);
    }

    // --- Starting over ---------------------------------------------------------

    /// <summary>
    /// Forgetting the watermark offers every local session again. The one button
    /// a person whose second machine shows none of the first one's sessions can
    /// press - the task loop has had it from the start, and sessions had nothing
    /// but a file to delete by hand.
    /// </summary>
    [Fact]
    public async Task Republishing_offers_every_local_session_again()
    {
        var pushed = new List<string>();

        using var fixture = Fixture.Create(
            featureOn: true,
            paired: true,
            sessions: [AgentSessions.Local(id: "already-sent", lastActivityAt: Noon.AddMinutes(-10))],
            // Everything this machine has was accepted under this very identity, so
            // an ordinary cycle has nothing to send.
            initialState: new SessionSyncState(Noon, "cursor-1", Paired.OwnerId, Paired.DeviceId),
            respond: (request, _) =>
            {
                if (request.Method == HttpMethod.Post && request.Content is not null)
                {
                    pushed.Add(request.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).GetAwaiter().GetResult());
                    return StubHttpMessageHandler.Json(HttpStatusCode.OK, """{"accepted":1}""");
                }

                return StubHttpMessageHandler.Json(HttpStatusCode.OK, """{"sessions":[],"since":"cursor-1","hasMore":false}""");
            });

        var caughtUp = fixture.NextCycle();
        fixture.Clock.Advance(SessionSyncWorker.FirstCycleDelay);
        await caughtUp.WaitAsync(Fixture.Patience, TestContext.Current.CancellationToken);
        Assert.Empty(pushed);

        var republished = fixture.NextCycle();
        fixture.Worker.RepublishEverything();
        await republished.WaitAsync(Fixture.Patience, TestContext.Current.CancellationToken);

        Assert.Contains("\"already-sent\"", Assert.Single(pushed), StringComparison.Ordinal);
        Assert.Equal(1, fixture.Worker.LastSummary?.Pushed);
    }

    /// <summary>The service has moved past this app: the cycle sends nothing,
    /// the person reads why, and the progress stays where it was.</summary>
    [Fact]
    public async Task A_service_newer_than_the_app_is_sent_nothing_and_the_progress_stays()
    {
        using var fixture = Fixture.Create(featureOn: true, paired: true, serviceVersion: "0.2.0");

        var first = fixture.NextCycle();
        fixture.Clock.Advance(SessionSyncWorker.FirstCycleDelay);
        await first.WaitAsync(Fixture.Patience, TestContext.Current.CancellationToken);

        Assert.Equal(SyncCompatibility.UpdateRequiredMessage, fixture.Worker.LastError);
        Assert.All(fixture.Handler.Requests, request => Assert.Equal("/", request.Path));
        // Recording whose progress it is may happen; moving it may not.
        Assert.Equal(DateTimeOffset.MinValue, fixture.State.Current.PushWatermark);
        Assert.Null(fixture.State.Current.PullCursor);
    }

    private sealed class Fixture : IGateFixture
    {
        /// <summary>How long a test waits for work it has already caused before
        /// calling it a hang. Generous, because it is a bound and not a measurement:
        /// nothing here passes or fails by being quick.</summary>
        public static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

        /// <summary>Far enough past the schedule that a running loop would certainly
        /// have ticked. Only ever used where the assertion is that nothing
        /// happened.</summary>
        public static readonly TimeSpan WellPastSeveralCycles = TimeSpan.FromMinutes(30);

        private readonly HttpClient _http;
        private readonly bool _compose;
        private readonly AgentSession[] _sessions;
        private readonly TokenPipeline? _tokens;
        private readonly FlowRecordingClock _clock;
        private int _sessionsResolved;
        private ChangeSet? _changeSetDuringCycle;

        private Fixture(
            HttpClient http,
            StubHttpMessageHandler handler,
            InMemorySessionSyncStateStore state,
            StubFeatureSettings features,
            InMemoryDeviceCredentialStore credentials,
            FlowRecordingClock clock,
            bool compose,
            AgentSession[] sessions,
            TokenPipeline? tokens)
        {
            _http = http;
            _clock = clock;
            _compose = compose;
            _sessions = sessions;
            _tokens = tokens;

            Handler = handler;
            State = state;
            Features = features;
            Credentials = credentials;
            Clock = clock;

            Worker = new SessionSyncWorker(
                new SessionProvider(BuildSession, tokens?.Provider),
                features,
                credentials,
                state,
                clock);
        }

        public SessionSyncWorker Worker { get; }

        public StubHttpMessageHandler Handler { get; }

        public InMemorySessionSyncStateStore State { get; }

        public StubFeatureSettings Features { get; }

        public InMemoryDeviceCredentialStore Credentials { get; }

        public FakeTimeProvider Clock { get; }

        public int SessionsResolved => Volatile.Read(ref _sessionsResolved);

        /// <summary>The change set current when the last cycle resolved its session.</summary>
        public ChangeSet? ChangeSetDuringCycle => Volatile.Read(ref _changeSetDuringCycle);

        /// <summary>Per timer the worker created, whether the flow was suppressed.</summary>
        public IReadOnlyList<bool> TimersCreated => _clock.Created;

        /// <summary>How many tokens were minted, where the fixture was composed
        /// <c>authenticated</c>.</summary>
        public int TokenRequests => _tokens?.Endpoint.Requests.Count ?? 0;

        /// <summary>What the scripted service answers when a test does not
        /// say: nothing accepted, nothing to pull.</summary>
        public static HttpResponseMessage Ordinary(HttpRequestMessage request) =>
            request.Method == HttpMethod.Post
                ? StubHttpMessageHandler.Json(HttpStatusCode.OK, """{"accepted":0}""")
                : StubHttpMessageHandler.Json(
                    HttpStatusCode.OK,
                    """{"sessions":[],"since":"cursor-1","hasMore":false}""");

        public static Fixture Create(
            bool featureOn,
            bool paired,
            bool compose = true,
            Func<HttpRequestMessage, int, HttpResponseMessage>? respond = null,
            SessionSyncState? initialState = null,
            AgentSession[]? sessions = null,
            bool authenticated = false,
            string? serviceVersion = null)
        {
            // The service root the compatibility check asks, when one is in front
            // of the wire.
            var handler = new StubHttpMessageHandler((request, index) =>
                serviceVersion is not null && request.RequestUri?.AbsolutePath == "/"
                    ? StubHttpMessageHandler.Json(HttpStatusCode.OK, $$"""{"version":"{{serviceVersion}}"}""")
                    : respond is not null ? respond(request, index) : Ordinary(request));

            var credentials = paired ? new InMemoryDeviceCredentialStore(Paired) : new InMemoryDeviceCredentialStore();
            var clock = new FlowRecordingClock(Noon);

            // Authenticated, the wire is the one a host composes; see
            // TaskSyncWorkerTests for why.
            var tokens = authenticated ? TokenPipeline.Create(credentials, clock) : null;

            // With a service version, the check a host composes sits after the
            // token, as AddSyncPipeline puts it, against an app at 0.1.122.
            HttpMessageHandler service = serviceVersion is null
                ? handler
                : new SyncCompatibilityHandler(new SyncCompatibility(new SyncAppVersion("0.1.122"), clock)) { InnerHandler = handler };
            var http = new HttpClient(tokens?.InFrontOf(service) ?? service) { BaseAddress = new Uri("https://sync.test") };

            return new Fixture(
                http,
                handler,
                new InMemorySessionSyncStateStore(initialState),
                new StubFeatureSettings(featureOn),
                credentials,
                clock,
                compose,
                sessions ?? [],
                tokens);
        }

        public Task RequestSyncAsync() => Worker.RequestSyncAsync();

        /// <summary>
        /// A signal that completes when the worker next finishes a cycle. Taken
        /// before the tick that causes it, because the cycle can be over before the
        /// line after the tick runs.
        /// <para>
        /// <c>Changed</c> is raised at both ends of a cycle, so this waits for the
        /// raise that finds the worker idle.
        /// </para>
        /// </summary>
        public Task NextCycle()
        {
            var finished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

            void OnChanged()
            {
                if (Worker.IsSyncing) return;

                Worker.Changed -= OnChanged;
                finished.TrySetResult();
            }

            Worker.Changed += OnChanged;

            return finished.Task;
        }

        public void Dispose()
        {
            Worker.Dispose();
            _http.Dispose();
            _tokens?.Dispose();
        }

        private SessionSyncSession? BuildSession()
        {
            Volatile.Write(ref _changeSetDuringCycle, ChangeContext.Current);
            Interlocked.Increment(ref _sessionsResolved);

            if (!_compose) return null;

            return new SessionSyncSession(
                new SessionSyncClient(_http),
                new SessionReplication(new StubSessionSource(_sessions), new StubSessionRepositoryAliases(), new InMemoryReplicatedSessionStore()),
                State,
                Credentials,
                Clock);
        }
    }

    /// <summary>The one service the worker is allowed to ask for, and a count of how
    /// often it asked. Anything else answers null, which is what a container does for
    /// a service nobody registered.</summary>
    private sealed class SessionProvider(Func<SessionSyncSession?> session, SyncTokenProvider? tokens) : IServiceProvider
    {
        public object? GetService(Type serviceType) =>
            serviceType == typeof(SessionSyncSession) ? session()
            : serviceType == typeof(SyncTokenProvider) ? tokens
            : null;
    }
}
