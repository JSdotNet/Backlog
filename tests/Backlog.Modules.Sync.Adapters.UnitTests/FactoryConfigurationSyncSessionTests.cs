using System.Net;
using System.Text.Json;

using Backlog.Modules.Sync.Abstractions;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using Backlog.Modules.Sync.Adapters.FactoryConfigurations;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.Sync.Adapters.UnitTests;

/// <summary>
/// One factory configuration exchange (local ADR 0081 §1): where the push watermark lands,
/// how a push is batched, when the cursor is written down, what the pull does with what it
/// gets — the questions <see cref="DevbookSubjectSyncSessionTests"/> asks of the loop this
/// one copies, a service without the route included.
/// </summary>
public sealed class FactoryConfigurationSyncSessionTests
{
    private static readonly DateTimeOffset Noon = new(2026, 12, 4, 12, 0, 0, TimeSpan.Zero);

    private static readonly Guid ThisOwner = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid ThisDevice = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid AnotherOwner = Guid.Parse("33333333-3333-3333-3333-333333333333");

    private static readonly DeviceCredential Paired = new(ThisOwner, ThisDevice, "Workshop PC", "a-registration-credential");

    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    private static FactoryConfigurationSyncState Mine(DateTimeOffset watermark, string? cursor) =>
        new(watermark, cursor, ThisOwner, ThisDevice);

    [Fact]
    public async Task Only_what_changed_since_the_watermark_is_sent_and_the_watermark_lands_on_it()
    {
        var factory = new InMemoryFactoryConfigurationReplication();
        factory.Seed(FactoryRecords.Change(Noon, repository: "JSdotNet/Devbook"));
        factory.Seed(FactoryRecords.Change(Noon.AddHours(1), versions: 2));
        var state = new InMemoryFactoryConfigurationSyncStateStore(Mine(Noon, null));

        using var fixture = Fixture.Create(factory, state, AsTheServiceAnswers);

        var result = await fixture.Session.PushAsync(TestContext.Current.CancellationToken);

        var summary = Assert.IsType<Ok<FactoryConfigurationSyncSummary>>(result.Value).Value;
        Assert.Equal(1, summary.Pushed);

        var request = Assert.Single(fixture.Handler.Requests);
        Assert.Equal(SyncRoutes.Absolute(SyncRoutes.FactoryConfigurations), request.Path);

        var change = Assert.Single(Pushed(fixture.Bodies[0]));
        Assert.Equal(FactoryRecords.BacklogId, change.Id);
        Assert.Equal(2, change.Configuration.Versions.Count);

        Assert.Equal(Noon.AddHours(1), state.Current.PushWatermark);
    }

    /// <summary>The autonomy records go out after the lanes, in a batch of their own under
    /// their own watermark (local ADR 0081 §1); one the service would refuse — two versions — is
    /// left out like any other.</summary>
    [Fact]
    public async Task The_autonomy_record_follows_the_lanes_in_its_own_batch_and_a_malformed_one_is_left_out()
    {
        var factory = new InMemoryFactoryConfigurationReplication();
        factory.Seed(FactoryRecords.Change(Noon.AddMinutes(1)));
        var autonomy = factory.Seed(FactoryRecords.Change(Noon.AddMinutes(2), kind: FactoryConfigurationRecordLimits.AutonomyKind) with { Id = Guid.CreateVersion7() });
        factory.Seed(FactoryRecords.Change(Noon.AddMinutes(3), versions: 2, repository: "JSdotNet/Devbook", kind: FactoryConfigurationRecordLimits.AutonomyKind));
        factory.Seed(FactoryRecords.Change(Noon.AddMinutes(4), repository: "JSdotNet/Other"));
        var state = new InMemoryFactoryConfigurationSyncStateStore(Mine(Noon, null));

        using var fixture = Fixture.Create(factory, state, AsTheServiceAnswers);

        var summary = Assert.IsType<Ok<FactoryConfigurationSyncSummary>>((await fixture.Session.PushAsync(TestContext.Current.CancellationToken)).Value).Value;

        Assert.Equal(3, summary.Pushed);
        Assert.Equal(1, summary.Skipped);
        Assert.False(summary.AutonomyNotYetServed);
        Assert.Equal(2, fixture.Bodies.Count);
        Assert.All(Pushed(fixture.Bodies[0]), change => Assert.Equal(FactoryConfigurationRecordLimits.ConfigurationKind, change.Configuration.Kind));
        Assert.Equal(autonomy.Id, Assert.Single(Pushed(fixture.Bodies[1])).Id);
        Assert.Equal(Noon.AddMinutes(4), state.Current.PushWatermark);
        Assert.Equal(Noon.AddMinutes(3), state.Current.AutonomyPushWatermark);
    }

    /// <summary>A service older than kind <c>autonomy</c> refuses the autonomy batch as invalid.
    /// The lanes still travel, the pull still runs, and the autonomy records wait with their
    /// watermark unmoved — the next exchange offers them again.</summary>
    [Fact]
    public async Task A_service_that_predates_the_autonomy_kind_holds_it_back_and_the_exchange_goes_on()
    {
        var factory = new InMemoryFactoryConfigurationReplication();
        factory.Seed(FactoryRecords.Change(Noon.AddMinutes(1)));
        factory.Seed(FactoryRecords.Change(Noon.AddMinutes(2), kind: FactoryConfigurationRecordLimits.AutonomyKind) with { Id = Guid.CreateVersion7() });
        factory.Seed(FactoryRecords.Change(Noon.AddMinutes(3), repository: "JSdotNet/Devbook"));
        var state = new InMemoryFactoryConfigurationSyncStateStore(Mine(Noon, null));

        using var fixture = Fixture.Create(factory, state, AsAnOlderServiceAnswers);

        var summary = Assert.IsType<Ok<FactoryConfigurationSyncSummary>>((await fixture.Session.SyncAsync(TestContext.Current.CancellationToken)).Value).Value;

        Assert.Equal(2, summary.Pushed);
        Assert.True(summary.AutonomyNotYetServed);
        Assert.Equal([HttpMethod.Post, HttpMethod.Post, HttpMethod.Get], fixture.Handler.Requests.Select(request => request.Method).ToArray());
        Assert.Equal(Noon.AddMinutes(3), state.Current.PushWatermark);
        Assert.Equal(DateTimeOffset.MinValue, state.Current.AutonomyPushWatermark);
        Assert.Equal("cursor-1", state.Current.PullCursor);

        await fixture.Session.PushAsync(TestContext.Current.CancellationToken);

        Assert.Equal(FactoryConfigurationRecordLimits.AutonomyKind, Assert.Single(Pushed(fixture.Bodies[^1])).Configuration.Kind);
    }

    /// <summary>The service before kind <c>autonomy</c>: the shared rule knew one kind, and a
    /// batch carrying another was refused whole as invalid.</summary>
    private static HttpResponseMessage AsAnOlderServiceAnswers(HttpRequestMessage request, int index)
    {
        if (request.Method == HttpMethod.Post
            && Pushed(request.Content!.ReadAsStringAsync(TestContext.Current.CancellationToken).GetAwaiter().GetResult())
                .Any(change => change.Configuration.Kind != FactoryConfigurationRecordLimits.ConfigurationKind))
        {
            return StubHttpMessageHandler.Problem(HttpStatusCode.BadRequest, SyncErrorCodes.FactoryConfigurationInvalid, "A factory record's kind is configuration, spelled in lower case.");
        }

        return AsTheServiceAnswers(request, index);
    }

    /// <summary>A record may weigh more than a megabyte, so a push goes in batches of
    /// <see cref="FactoryConfigurationSyncSession.PushBatchSize"/>, under the service's cap,
    /// and the watermark moves per accepted batch.</summary>
    [Fact]
    public async Task A_push_is_sent_in_batches_under_the_services_cap()
    {
        var factory = new InMemoryFactoryConfigurationReplication();
        const int records = 12;
        for (var index = 0; index < records; index++)
        {
            factory.Seed(FactoryRecords.Change(Noon.AddMinutes(index + 1), repository: $"JSdotNet/Repo{index:D2}"));
        }

        var state = new InMemoryFactoryConfigurationSyncStateStore(Mine(Noon, null));

        using var fixture = Fixture.Create(factory, state, AsTheServiceAnswers);

        var result = await fixture.Session.PushAsync(TestContext.Current.CancellationToken);

        var summary = Assert.IsType<Ok<FactoryConfigurationSyncSummary>>(result.Value).Value;
        Assert.Equal(records, summary.Pushed);
        Assert.Equal([5, 5, 2], fixture.Bodies.Select(body => Pushed(body).Count).ToArray());
        Assert.All(fixture.Bodies, body => Assert.True(Pushed(body).Count <= FactoryConfigurationSyncSession.PushBatchSize));
        Assert.Equal(3, state.Saved.Count);
        Assert.Equal(Noon.AddMinutes(records), state.Current.PushWatermark);
    }

    [Fact]
    public async Task A_batch_the_replica_took_in_part_reports_the_rest_as_refused()
    {
        var factory = new InMemoryFactoryConfigurationReplication();
        factory.Seed(FactoryRecords.Change(Noon.AddHours(1)));
        factory.Seed(FactoryRecords.Change(Noon.AddHours(2), repository: "JSdotNet/Devbook"));
        var state = new InMemoryFactoryConfigurationSyncStateStore();

        using var fixture = Fixture.Create(factory, state, (_, _) => StubHttpMessageHandler.Json(HttpStatusCode.OK, """{"accepted":1}"""));

        var result = await fixture.Session.PushAsync(TestContext.Current.CancellationToken);

        var summary = Assert.IsType<Ok<FactoryConfigurationSyncSummary>>(result.Value).Value;
        Assert.Equal(1, summary.Pushed);
        Assert.Equal(1, summary.Refused);
        Assert.Equal(Noon.AddHours(2), state.Current.PushWatermark);
    }

    /// <summary>A record the service would refuse — here one with more versions than the
    /// rule allows — is left out of its batch and named, so it cannot take the rest down
    /// with it on every cycle; the watermark moves past it.</summary>
    [Fact]
    public async Task A_record_the_service_would_refuse_is_left_out_and_named_without_holding_back_the_rest()
    {
        var factory = new InMemoryFactoryConfigurationReplication();
        var valid = factory.Seed(FactoryRecords.Change(Noon.AddHours(1)));
        var overlong = factory.Seed(FactoryRecords.Change(
            Noon.AddHours(2), versions: FactoryConfigurationRecordLimits.MaxVersions + 1, repository: "JSdotNet/Devbook"));
        var state = new InMemoryFactoryConfigurationSyncStateStore(Mine(Noon, null));
        var log = new CapturingLogger<FactoryConfigurationSyncSession>();

        using var fixture = Fixture.Create(factory, state, AsTheServiceAnswers, log);

        var result = await fixture.Session.PushAsync(TestContext.Current.CancellationToken);

        Assert.True(result is Ok<FactoryConfigurationSyncSummary>, result is Error error ? error.Code : result is Failure failure ? failure.Error.Code : null);
        var summary = Assert.IsType<Ok<FactoryConfigurationSyncSummary>>(result.Value).Value;
        Assert.Equal(1, summary.Pushed);
        Assert.Equal(1, summary.Skipped);
        Assert.Equal(valid.Id, Assert.Single(Pushed(Assert.Single(fixture.Bodies))).Id);
        Assert.Equal(Noon.AddHours(2), state.Current.PushWatermark);

        var line = Assert.Single(log.Lines);
        Assert.Equal(LogLevel.Warning, line.Level);
        Assert.Contains(overlong.Id.ToString(), line.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("JSdotNet/Devbook/configuration", line.Message, StringComparison.Ordinal);
        Assert.Contains("at most 40 versions", line.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_push_that_fails_leaves_the_watermark_where_it_was()
    {
        var factory = new InMemoryFactoryConfigurationReplication();
        factory.Seed(FactoryRecords.Change(Noon.AddHours(1)));
        var state = new InMemoryFactoryConfigurationSyncStateStore(Mine(Noon, null));

        using var fixture = Fixture.Create(factory, state,
            (_, _) => StubHttpMessageHandler.Problem(HttpStatusCode.ServiceUnavailable, SyncErrorCodes.ReplicaUnavailable, "Not yet."));

        var result = await fixture.Session.PushAsync(TestContext.Current.CancellationToken);

        Assert.Equal(SyncErrorCodes.ReplicaUnavailable, Assert.IsType<Error>(result.Value).Code);
        Assert.Equal(Noon, state.Current.PushWatermark);
        Assert.Empty(state.Saved);
    }

    [Fact]
    public async Task Every_page_saves_its_cursor_and_the_loop_ends_on_the_services_word()
    {
        var state = new InMemoryFactoryConfigurationSyncStateStore(Mine(DateTimeOffset.MinValue, null));

        using var fixture = Fixture.Create(new InMemoryFactoryConfigurationReplication(), state, (_, index) => index switch
        {
            0 => StubHttpMessageHandler.Json(HttpStatusCode.OK, """{"configurations":[],"since":"cursor-1","hasMore":true}"""),
            _ => StubHttpMessageHandler.Json(HttpStatusCode.OK, """{"configurations":[],"since":"cursor-2","hasMore":false}"""),
        });

        await fixture.Session.PullAsync(TestContext.Current.CancellationToken);

        Assert.Equal(["cursor-1", "cursor-2"], state.Saved.Select(saved => saved.PullCursor).ToArray());
        Assert.Contains("since=cursor-1", fixture.Queries[1], StringComparison.Ordinal);
        Assert.Contains($"maxItems={FactoryConfigurationSyncClient.DefaultMaxItems}", fixture.Queries[0], StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_expired_cursor_is_dropped_and_the_pull_starts_over_once()
    {
        var state = new InMemoryFactoryConfigurationSyncStateStore(Mine(Noon, "a-cursor-the-store-forgot"));

        using var fixture = Fixture.Create(new InMemoryFactoryConfigurationReplication(), state, (_, index) => index switch
        {
            0 => StubHttpMessageHandler.Problem(HttpStatusCode.BadRequest, SyncErrorCodes.SyncCursorExpired, "Too old."),
            _ => StubHttpMessageHandler.Json(HttpStatusCode.OK, """{"configurations":[],"since":"cursor-1","hasMore":false}"""),
        });

        var result = await fixture.Session.PullAsync(TestContext.Current.CancellationToken);

        Assert.IsType<Ok<FactoryConfigurationSyncSummary>>(result.Value);
        Assert.DoesNotContain("since=", fixture.Queries[1], StringComparison.Ordinal);
        Assert.Equal("cursor-1", state.Current.PullCursor);
    }

    /// <summary>The round trip's far end: what another desktop pushed arrives in a page and is
    /// offered to the Factory, whole, with its versions.</summary>
    [Fact]
    public async Task A_pulled_record_is_offered_and_counted_apart_from_what_arrived()
    {
        var factory = new InMemoryFactoryConfigurationReplication();
        var state = new InMemoryFactoryConfigurationSyncStateStore(Mine(DateTimeOffset.MinValue, null));
        var change = FactoryRecords.Change(Noon, versions: 3);
        var echo = FactoryRecords.Change(Noon, repository: "JSdotNet/Devbook");
        factory.Seed(echo);

        var body = JsonSerializer.Serialize(
            new PullFactoryConfigurationsResponse(
                [new(change, Guid.NewGuid(), 100L), new(echo, ThisDevice, 101L)],
                "cursor-1",
                HasMore: false),
            Web);

        using var fixture = Fixture.Create(factory, state, (_, _) => StubHttpMessageHandler.Json(HttpStatusCode.OK, body));

        var result = await fixture.Session.PullAsync(TestContext.Current.CancellationToken);

        var summary = Assert.IsType<Ok<FactoryConfigurationSyncSummary>>(result.Value).Value;
        Assert.Equal(2, summary.Pulled);
        Assert.Equal(1, summary.Applied);
        Assert.Equal(change.Configuration.Versions, factory.Find(change.Id)!.Configuration.Versions);
    }

    [Fact]
    public async Task Syncing_pushes_before_it_pulls_and_a_failed_push_stops_the_exchange()
    {
        var factory = new InMemoryFactoryConfigurationReplication();
        factory.Seed(FactoryRecords.Change(Noon.AddHours(1)));
        var state = new InMemoryFactoryConfigurationSyncStateStore(Mine(DateTimeOffset.MinValue, null));

        using var ordered = Fixture.Create(factory, state, AsTheServiceAnswers);

        var result = await ordered.Session.SyncAsync(TestContext.Current.CancellationToken);

        Assert.Equal(1, Assert.IsType<Ok<FactoryConfigurationSyncSummary>>(result.Value).Value.Pushed);
        Assert.Equal([HttpMethod.Post, HttpMethod.Get], ordered.Handler.Requests.Select(request => request.Method).ToArray());

        factory.Seed(FactoryRecords.Change(Noon.AddHours(2), versions: 2));

        using var failing = Fixture.Create(factory, state,
            (_, _) => StubHttpMessageHandler.Problem(HttpStatusCode.ServiceUnavailable, SyncErrorCodes.ReplicaUnavailable, "Not yet."));

        var stopped = await failing.Session.SyncAsync(TestContext.Current.CancellationToken);

        Assert.IsType<Error>(stopped.Value);
        Assert.Single(failing.Handler.Requests);
    }

    /// <summary>The deployed service is updated by hand and lags the desktop. A service
    /// without the route answers a bare 404; the exchange ends there, quietly, and the
    /// watermark stays where it was so everything is sent once the service has the route.</summary>
    [Fact]
    public async Task A_service_without_the_route_is_not_yet_and_not_a_failure()
    {
        var factory = new InMemoryFactoryConfigurationReplication();
        factory.Seed(FactoryRecords.Change(Noon.AddHours(1)));
        var state = new InMemoryFactoryConfigurationSyncStateStore(Mine(Noon, null));

        using var fixture = Fixture.Create(factory, state, (_, _) => new HttpResponseMessage(HttpStatusCode.NotFound));

        var result = await fixture.Session.SyncAsync(TestContext.Current.CancellationToken);

        Assert.True(result is Ok<FactoryConfigurationSyncSummary>, result is Error error ? error.Code : result is Failure failure ? failure.Error.Code : null);
        var summary = Assert.IsType<Ok<FactoryConfigurationSyncSummary>>(result.Value).Value;
        Assert.True(summary.NotYetServed);
        Assert.Equal(0, summary.Pushed);
        Assert.Equal(Noon, state.Current.PushWatermark);
    }

    [Fact]
    public async Task A_coded_404_is_a_failure()
    {
        var state = new InMemoryFactoryConfigurationSyncStateStore(Mine(Noon, null));

        using var fixture = Fixture.Create(new InMemoryFactoryConfigurationReplication(), state,
            (_, _) => StubHttpMessageHandler.Problem(HttpStatusCode.NotFound, "sync.owner_not_found", "No such owner."));

        var result = await fixture.Session.SyncAsync(TestContext.Current.CancellationToken);

        Assert.Equal("sync.owner_not_found", Assert.IsType<Error>(result.Value).Code);
    }

    [Fact]
    public async Task Progress_recorded_for_another_owner_is_started_over()
    {
        var state = new InMemoryFactoryConfigurationSyncStateStore(
            new FactoryConfigurationSyncState(Noon, "the-old-owners-cursor", AnotherOwner, ThisDevice));

        using var fixture = Fixture.Create(new InMemoryFactoryConfigurationReplication(), state,
            (_, _) => StubHttpMessageHandler.Json(HttpStatusCode.OK, """{"configurations":[],"since":"cursor-fresh","hasMore":false}"""));

        var result = await fixture.Session.PullAsync(TestContext.Current.CancellationToken);

        Assert.IsType<Ok<FactoryConfigurationSyncSummary>>(result.Value);
        Assert.DoesNotContain("the-old-owners-cursor", fixture.Queries[0], StringComparison.Ordinal);
        Assert.Equal(ThisOwner, state.Current.OwnerId);
        Assert.Equal(DateTimeOffset.MinValue, state.Saved[0].PushWatermark);
    }

    private static IReadOnlyList<FactoryConfigurationChange> Pushed(string body) =>
        JsonSerializer.Deserialize<PushFactoryConfigurationsRequest>(body, Web)!.Configurations;

    /// <summary>The service as it answers: a push refused whole when it is over the cap or any
    /// change in it breaks the shared rule, otherwise taken in full; a pull reads an empty
    /// feed.</summary>
    private static HttpResponseMessage AsTheServiceAnswers(HttpRequestMessage request, int index)
    {
        if (request.Method != HttpMethod.Post)
        {
            return StubHttpMessageHandler.Json(HttpStatusCode.OK, """{"configurations":[],"since":"cursor-1","hasMore":false}""");
        }

        var changes = Pushed(request.Content!.ReadAsStringAsync(TestContext.Current.CancellationToken).GetAwaiter().GetResult());

        if (changes.Count > 10)
        {
            return StubHttpMessageHandler.Problem(HttpStatusCode.BadRequest, SyncErrorCodes.FactoryConfigurationBatchTooLarge, "Too many.");
        }

        if (changes.Any(change => FactoryConfigurationRecordLimits.WhyRefused(change) is not null))
        {
            return StubHttpMessageHandler.Problem(HttpStatusCode.BadRequest, SyncErrorCodes.FactoryConfigurationInvalid, "Refused.");
        }

        return StubHttpMessageHandler.Json(HttpStatusCode.OK, $$"""{"accepted":{{changes.Count}}}""");
    }

    private sealed class Fixture : IDisposable
    {
        private readonly HttpClient _http;

        private Fixture(HttpClient http, StubHttpMessageHandler handler, FactoryConfigurationSyncSession session, List<string> bodies, List<string> queries)
        {
            _http = http;
            Handler = handler;
            Session = session;
            Bodies = bodies;
            Queries = queries;
        }

        public StubHttpMessageHandler Handler { get; }

        public FactoryConfigurationSyncSession Session { get; }

        public List<string> Bodies { get; }

        public List<string> Queries { get; }

        public static Fixture Create(
            InMemoryFactoryConfigurationReplication factory,
            IFactoryConfigurationSyncStateStore state,
            Func<HttpRequestMessage, int, HttpResponseMessage> respond,
            ILogger<FactoryConfigurationSyncSession>? log = null)
        {
            var bodies = new List<string>();
            var queries = new List<string>();

            var handler = new StubHttpMessageHandler((request, index) =>
            {
                queries.Add(request.RequestUri?.Query ?? string.Empty);

                if (request.Content is not null)
                {
                    bodies.Add(request.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).GetAwaiter().GetResult());
                }

                return respond(request, index);
            });

            var http = new HttpClient(handler) { BaseAddress = new Uri("https://sync.test") };

            var session = new FactoryConfigurationSyncSession(
                new FactoryConfigurationSyncClient(http),
                new FactoryConfigurationReplicaMerge(factory),
                factory,
                state,
                new InMemoryDeviceCredentialStore(Paired),
                new FakeTimeProvider(Noon.AddHours(6)),
                log);

            return new Fixture(http, handler, session, bodies, queries);
        }

        public void Dispose() => _http.Dispose();
    }
}
