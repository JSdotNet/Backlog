using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text;
using System.Text.Json.Nodes;

using Backlog.Channel.Mcp;
using Backlog.Desktop.Mcp;
using Backlog.Desktop.UI.Shell;
using Backlog.Infrastructure.FileSystem;
using Backlog.Modules.Sessions.Contracts;
using Backlog.SharedKernel;
using Backlog.SharedKernel.Mcp;
using Backlog.Tests;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Backlog.HostComposition.UnitTests;

/// <summary>
/// The desktop head's MCP listener, held to the one thing its constructor and a
/// port change must not do: build an ASP.NET host on the thread that asked.
/// <para>
/// That thread is the one about to draw the first window, or the Settings screen
/// a person just typed a port into. Building the listener composes a whole
/// <c>WebApplication</c> — Kestrel, routing, the MCP server and the bridge into
/// the head's container — so it belongs on the chain that binds it.
/// </para>
/// <para>
/// The proof is a head container that will not answer until the test lets it:
/// building the listener asks it which ports it composes, so a build on the
/// calling thread would hold that thread until the gate opened.
/// </para>
/// </summary>
public sealed class McpServerWorkerTests : IDisposable
{
    private readonly TemporaryDirectory _temp = new("mcp-worker-tests");

    private readonly GatedProvider _services = new(new ServiceCollection().BuildServiceProvider());

    [Fact]
    public async Task Constructing_the_worker_returns_before_the_listener_is_built()
    {
        var settings = Settings(FreePort());
        _services.Close();

        var construct = Task.Run(() => new McpServerWorker(_services, settings), TestContext.Current.CancellationToken);
        var returned = await Returned(construct);

        _services.Open();
        Assert.True(returned, "The constructor waited on the head's container, so it built the listener in place.");

        using var worker = await construct;
        await ListeningAsync(worker, settings.McpServerPort);

        Assert.True(_services.Asked > 0);
    }

    [Fact]
    public async Task A_port_change_returns_before_the_new_listener_is_built()
    {
        var settings = Settings(FreePort());
        using var worker = new McpServerWorker(_services, settings);
        await ListeningAsync(worker, settings.McpServerPort);

        var moved = FreePort();
        _services.Close();

        var change = Task.Run(() => settings.SetMcpServerPort(moved), TestContext.Current.CancellationToken);
        var returned = await Returned(change);

        _services.Open();
        Assert.True(returned, "The port change waited on the head's container, so it built the listener in place.");
        Assert.Null(await change);

        await ListeningAsync(worker, moved);
    }

    /// <summary>A port change the window closes on top of is still given back:
    /// the listener built after disposal is let go rather than bound.</summary>
    [Fact]
    public async Task A_listener_built_after_disposal_is_never_bound()
    {
        var port = FreePort();
        var settings = Settings(port);
        _services.Close();

        var worker = new McpServerWorker(_services, settings);

        // Disposed while the build is still held at the gate, and only then let
        // through: the order is fixed, so the build always finds itself superseded.
        // Dispose gives up on the stuck chain after its own drain timeout.
        await Task.Run(worker.Dispose, TestContext.Current.CancellationToken).WaitAsync(ListenerPatience.Bound, TestContext.Current.CancellationToken);
        _services.Open();

        Assert.False(worker.IsListening);
        Assert.Null(worker.Address);

        using var probe = new TcpListener(IPAddress.Loopback, port);
        probe.Start();
    }

    /// <summary>A port somebody else held at start is reported, not retried on its
    /// own (local ADR 0093 §1) — and once it is free, a Retry from the Settings
    /// page binds the same configured port without the app being restarted.</summary>
    [Fact]
    public async Task Retry_after_a_failed_bind_binds_the_configured_port_once_it_is_free()
    {
        var port = FreePort();
        var settings = Settings(port);

        McpServerWorker worker;
        using (var squatter = Occupy(port))
        {
            worker = new McpServerWorker(_services, settings);
            await FailedAsync(worker);
        }

        using (worker)
        {
            Assert.False(worker.IsListening);
            Assert.Null(worker.Address);

            worker.Retry();

            await ListeningAsync(worker, port);
        }
    }

    /// <summary>A Retry while the port is still held fails the same way, with the
    /// same sentence, rather than trying another port.</summary>
    [Fact]
    public async Task Retry_while_the_port_is_still_held_reports_the_collision_again()
    {
        var port = FreePort();
        var settings = Settings(port);
        using var squatter = Occupy(port);

        using var worker = new McpServerWorker(_services, settings);
        var first = await FailedAsync(worker);

        // Read inside the Changed that Retry raises on this thread before it
        // returns, rather than after it: by then the chain may already have
        // failed again. Cleared there, so a page can say it is trying rather than
        // go on showing the last failure as if nothing happened.
        var caller = Environment.CurrentManagedThreadId;
        var raised = false;
        string? seen = null;
        void OnRetried()
        {
            if (raised || Environment.CurrentManagedThreadId != caller) return;

            raised = true;
            seen = worker.LastError;
        }

        worker.Changed += OnRetried;
        try
        {
            worker.Retry();
        }
        finally
        {
            worker.Changed -= OnRetried;
        }

        Assert.True(raised, "Retry did not say it had queued an attempt.");
        Assert.Null(seen);

        var again = await FailedAsync(worker);

        Assert.Equal(first, again);
        Assert.Contains($"Port {port} is already in use", again, StringComparison.Ordinal);
        Assert.False(worker.IsListening);
    }

    /// <summary>Nothing to retry once the window has closed: a disposed worker
    /// never binds again, so the port stays free.</summary>
    [Fact]
    public async Task Retry_after_disposal_binds_nothing()
    {
        var port = FreePort();
        var settings = Settings(port);

        var worker = new McpServerWorker(_services, settings);
        await ListeningAsync(worker, port);
        worker.Dispose();

        worker.Retry();
        await Task.Delay(TimeSpan.FromMilliseconds(250), TestContext.Current.CancellationToken);

        Assert.False(worker.IsListening);
        using var probe = new TcpListener(IPAddress.Loopback, port);
        probe.Start();
    }

    /// <summary>A Retry while the listener holds its port leaves it alone: the
    /// session a client has open on it is not dropped for a click.</summary>
    [Fact]
    public async Task Retry_while_listening_keeps_the_running_listener()
    {
        var settings = Settings(FreePort());
        using var worker = new McpServerWorker(_services, settings);
        await ListeningAsync(worker, settings.McpServerPort);

        // Closed: a rebuild would ask the head's container and stall on it.
        _services.Close();
        var asked = _services.Asked;

        worker.Retry();
        await Task.Delay(TimeSpan.FromMilliseconds(250), TestContext.Current.CancellationToken);

        _services.Open();
        Assert.Equal(asked, _services.Asked);
        Assert.True(worker.IsListening);
        Assert.Null(worker.LastError);
    }

    /// <summary>
    /// Claude Code's OTLP logs reach the head's listener at <c>/v1/logs</c> behind a token for
    /// a grant holding <c>telemetry:write</c> (local ADR 0093 §8 and §10): the real
    /// listener refuses an export with no token, the wrong token and the telemetry token an
    /// earlier build kept in settings.json — 401, storing nothing — refuses a delivery grant's
    /// with 403, and stores the one carrying the Telemetry grant's token.
    /// </summary>
    [Fact]
    public async Task The_logs_route_refuses_a_missing_wrong_or_retired_token_and_stores_the_telemetry_grant_s_export()
    {
        var store = new RecordingRequestStore();
        var grants = new FileMcpGrantStore(Path.Combine(_temp.Path, "grants-" + Guid.NewGuid().ToString("N"), FileMcpGrantStore.FileName));
        var tokens = new McpGrantTokens(grants, TimeProvider.System);
        var services = new GatedProvider(new ServiceCollection()
            .AddSingleton<IClaudeApiRequestStore>(store)
            .AddSingleton(tokens)
            .BuildServiceProvider());
        var settings = Settings(FreePort(), """{ "mcpServer": { "token": "retired-shared", "telemetryToken": "retired-telemetry" } }""");

        using var worker = new McpServerWorker(services, settings);
        await ListeningAsync(worker, settings.McpServerPort);

        using var client = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{settings.McpServerPort}") };
        var telemetry = tokens.Mint(grants.Create("Telemetry", [McpScopes.TelemetryWrite], "test").Id).Token!.Value;
        var delivery = tokens.Mint(grants.Create("Backlog delivery", McpTokenRetirement.DeliveryScopes, "test").Id).Token!.Value;

        using (var response = await client.SendAsync(Export(null), TestContext.Current.CancellationToken))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
            Assert.Equal("Bearer", response.Headers.WwwAuthenticate.Single().Scheme);
        }

        foreach (var refused in new[] { telemetry + "-wrong", "retired-telemetry", "retired-shared" })
        {
            using var response = await client.SendAsync(Export(refused), TestContext.Current.CancellationToken);
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }

        using (var response = await client.SendAsync(Export(delivery), TestContext.Current.CancellationToken))
        {
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        }

        Assert.Empty(store.Added);

        using (var response = await client.SendAsync(Export(telemetry), TestContext.Current.CancellationToken))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        Assert.Equal(["req_011CYfixture0000000000001", "req_011CYfixture0000000000002"], store.Added.Select(request => request.RequestId));
    }

    /// <summary>
    /// The plugin's hook telemetry reaches the run recorder through the real listener under the
    /// grant the app itself makes for the forwarder, and under no other installed grant
    /// (local ADR 0093 §10 and §11).
    /// </summary>
    [Fact]
    public async Task The_installed_telemetry_grant_posts_a_hook_event_and_the_delivery_grant_is_refused()
    {
        var telemetry = new RecordingTelemetry();
        var grants = new FileMcpGrantStore(Path.Combine(_temp.Path, "grants-" + Guid.NewGuid().ToString("N"), FileMcpGrantStore.FileName));
        var tokens = new McpGrantTokens(grants, TimeProvider.System);
        var services = new GatedProvider(new ServiceCollection()
            .AddSingleton<IDeliveryRunTelemetry>(telemetry)
            .AddSingleton(tokens)
            .BuildServiceProvider());
        var settings = Settings(FreePort());
        var installed = McpTokenRetirement.EnsureGrants(settings, grants);

        using var worker = new McpServerWorker(services, settings);
        await ListeningAsync(worker, settings.McpServerPort);

        using var client = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{settings.McpServerPort}") };

        async Task<HttpStatusCode> PostAsync(string grant)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, BacklogTelemetryEndpoint.RoutePath)
            {
                Content = new StringContent("""{"hook_event_name":"Stop","session_id":"s"}""", Encoding.UTF8, "application/json")
            };
            request.Headers.Authorization = new("Bearer", tokens.Mint(grant).Token!.Value);
            using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
            return response.StatusCode;
        }

        Assert.Equal(HttpStatusCode.Forbidden, await PostAsync(installed.Delivery));
        Assert.Empty(telemetry.Events);

        Assert.Equal(HttpStatusCode.NoContent, await PostAsync(installed.Telemetry));
        Assert.Equal(["Stop"], telemetry.Events);
    }

    /// <summary>
    /// A port the head composed as a singleton is the head's own instance, and the
    /// listener never disposes it. The logs route resolves the request store out of
    /// the request's scope; forwarded through a scoped factory, that scope's end
    /// disposed the desktop singleton with it, and the main window went on writing to
    /// a disposed store. Handed over as the instance, two exports land in it and it
    /// is still undisposed after the request scopes that resolved it have ended.
    /// </summary>
    [Fact]
    public async Task Ending_a_listener_scope_leaves_a_forwarded_desktop_singleton_undisposed()
    {
        var store = new DisposableRequestStore();
        var grants = new FileMcpGrantStore(Path.Combine(_temp.Path, "grants-" + Guid.NewGuid().ToString("N"), FileMcpGrantStore.FileName));
        var tokens = new McpGrantTokens(grants, TimeProvider.System);
        var collection = new ServiceCollection().AddSingleton<IClaudeApiRequestStore>(store).AddSingleton(tokens);
        collection.AddSingleton(new DesktopServiceRegistrations([.. collection]));
        var services = new GatedProvider(collection.BuildServiceProvider());
        var settings = Settings(FreePort());

        using var worker = new McpServerWorker(services, settings);
        await ListeningAsync(worker, settings.McpServerPort);

        using var client = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{settings.McpServerPort}") };
        var token = tokens.Mint(grants.Create("Telemetry", [McpScopes.TelemetryWrite], "test").Id).Token!.Value;

        for (var export = 0; export < 2; export++)
        {
            using var response = await client.SendAsync(Export(token), TestContext.Current.CancellationToken);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        // A scope ends after its response has gone, so the disposal it would carry is
        // given a moment to arrive rather than read off the response.
        var disposed = await Task.WhenAny(store.Disposed, Task.Delay(TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken)) == store.Disposed;

        Assert.False(disposed, "Ending a listener request's scope disposed the desktop app's singleton.");
        Assert.Equal(4, store.Added.Count);
    }

    /// <summary>A request store that says when it is disposed.</summary>
    private sealed class DisposableRequestStore : IClaudeApiRequestStore, IDisposable
    {
        private readonly RecordingRequestStore _inner = new();
        private readonly TaskCompletionSource _disposed = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task Disposed => _disposed.Task;

        public IReadOnlyList<ClaudeApiRequest> Added => _inner.Added;

        public Task<int> AddAsync(IReadOnlyList<ClaudeApiRequest> requests, CancellationToken cancellationToken = default) =>
            _inner.AddAsync(requests, cancellationToken);

        public Task<IReadOnlyList<ClaudeApiRequest>> ListAsync(string? sessionId = null, CancellationToken cancellationToken = default) =>
            _inner.ListAsync(sessionId, cancellationToken);

        public void Dispose() => _disposed.TrySetResult();
    }

    /// <summary>
    /// The session-request long poll reaches the head's listener behind the same bearer
    /// token as <c>/mcp</c> (local ADR 0094 §4): the real listener refuses a wait with no
    /// token and one with the wrong token, and answers the right one with the waiting
    /// request at once.
    /// </summary>
    [Fact]
    public async Task The_session_request_wait_refuses_a_missing_or_wrong_token_and_answers_the_right_one()
    {
        var queue = new InMemorySessionRequestStore();
        var request = queue.Add(SessionRequests.ForEntry(Guid.NewGuid(), "JSdotNet/Backlog", @"D:\Repos\Backlog", DateTimeOffset.UtcNow));
        var services = new GatedProvider(new ServiceCollection()
            .AddSingleton<ISessionRequestStore>(queue)
            .AddSingleton<IAppFeatureSettings>(new SessionRequestsOn())
            .BuildServiceProvider());
        var settings = EscapeHatchSettings(FreePort());

        using var worker = new McpServerWorker(services, settings);
        await ListeningAsync(worker, settings.McpServerPort);

        using var client = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{settings.McpServerPort}") };
        var token = EnvironmentToken;

        using (var response = await client.SendAsync(Wait(null), TestContext.Current.CancellationToken))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
            Assert.Equal("Bearer", response.Headers.WwwAuthenticate.Single().Scheme);
        }

        using (var response = await client.SendAsync(Wait(token + "-wrong"), TestContext.Current.CancellationToken))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }

        Assert.Equal(0, queue.NextCalls);

        using (var response = await client.SendAsync(Wait(token), TestContext.Current.CancellationToken))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
            Assert.Contains(request.Id.ToString("D"), await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// The shared token is retired (local ADR 0093 §10): a settings.json an earlier build
    /// wrote still carries it, and the listener refuses it with 401 wherever it is presented —
    /// <c>/mcp</c>, the wait route, the hook script — as it refuses no token at all.
    /// </summary>
    [Fact]
    public async Task The_retired_shared_token_is_refused_everywhere()
    {
        var settings = Settings(FreePort(), """{ "mcpServer": { "token": "retired-shared", "hookToken": "retired-hook" } }""");
        Assert.Contains("retired-shared", settings.RetiredMcpTokens);

        using var worker = new McpServerWorker(_services, settings);
        await ListeningAsync(worker, settings.McpServerPort);

        using var client = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{settings.McpServerPort}") };

        foreach (var retired in new[] { "retired-shared", "retired-hook" })
        {
            using (var response = await client.SendAsync(ToolCall("list_entries", retired), TestContext.Current.CancellationToken))
            {
                Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
                Assert.Equal("Bearer", response.Headers.WwwAuthenticate.Single().Scheme);
            }

            using (var response = await client.SendAsync(Wait(retired), TestContext.Current.CancellationToken))
            {
                Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
            }

            using (var response = await client.SendAsync(Hook(retired), TestContext.Current.CancellationToken))
            {
                Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
            }
        }
    }

    /// <summary>Sessions still sending the retired token after the upgrade must not lock the
    /// listener out: with the escape hatch off there is no static token to guess, so a static
    /// bearer is refused without counting, and a grant token is still admitted after twice the
    /// lockout's worth of them.</summary>
    [Fact]
    public async Task The_retired_token_never_trips_the_bearer_limit()
    {
        var grants = new FileMcpGrantStore(Path.Combine(_temp.Path, "grants-" + Guid.NewGuid().ToString("N"), FileMcpGrantStore.FileName));
        var tokens = new McpGrantTokens(grants, TimeProvider.System);
        var services = new GatedProvider(new ServiceCollection().AddSingleton(tokens).BuildServiceProvider());
        var settings = Settings(FreePort(), """{ "mcpServer": { "token": "retired-shared" } }""");

        using var worker = new McpServerWorker(services, settings);
        await ListeningAsync(worker, settings.McpServerPort);

        using var client = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{settings.McpServerPort}") };

        for (var i = 0; i < McpBearerLimiter.MaxFailures * 2; i++)
        {
            using var refused = await client.SendAsync(Hook("retired-shared"), TestContext.Current.CancellationToken);
            Assert.Equal(HttpStatusCode.Unauthorized, refused.StatusCode);
        }

        var hook = tokens.Mint(grants.Create("Question hook", [McpScopes.NotifyAsk], "test").Id).Token!.Value;
        using var admitted = await client.SendAsync(Hook(hook), TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, admitted.StatusCode);
    }

    /// <summary>Ten failed bearer attempts within a minute refuse every bearer request
    /// with 429 for a minute, the right token included, and write one audit record; once
    /// the minute is up the right token is admitted again.</summary>
    [Fact]
    public async Task Ten_failed_bearer_attempts_lock_every_bearer_request_out_for_a_minute_and_are_audited()
    {
        var audit = new RecordingAuditLog();
        var clock = new ManualClock(new DateTimeOffset(2026, 11, 11, 9, 0, 0, TimeSpan.Zero));
        var services = new GatedProvider(new ServiceCollection()
            .AddSingleton<IMcpAuditLog>(audit)
            .BuildServiceProvider());
        var settings = EscapeHatchSettings(FreePort());

        using var worker = new McpServerWorker(services, settings, log: null, staticWebAssetsManifest: null, clock);
        await ListeningAsync(worker, settings.McpServerPort);

        using var client = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{settings.McpServerPort}") };
        var token = EnvironmentToken;

        for (var i = 0; i < McpBearerLimiter.MaxFailures; i++)
        {
            using var refused = await client.SendAsync(Hook(token + "-wrong"), TestContext.Current.CancellationToken);
            Assert.Equal(HttpStatusCode.Unauthorized, refused.StatusCode);
        }

        var record = Assert.Single(audit.Records);
        Assert.Equal(McpAudit.BearerLockout, record.Tool);
        Assert.Equal(McpAudit.NoValidTokenCaller, record.Caller);
        Assert.Equal(McpCallOutcome.Refused, record.Outcome);

        clock.Advance(TimeSpan.FromSeconds(20));

        using (var response = await client.SendAsync(Hook(token), TestContext.Current.CancellationToken))
        {
            Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
            Assert.Equal(TimeSpan.FromSeconds(40), response.Headers.RetryAfter?.Delta);
        }

        clock.Advance(McpBearerLimiter.Lockout);

        using (var response = await client.SendAsync(Hook(token), TestContext.Current.CancellationToken))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        Assert.Single(audit.Records);
    }

    private static HttpRequestMessage Hook(string? token)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, AskBacklogHook.RoutePath);
        if (token is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        return request;
    }

    /// <summary>A clock the test moves by hand.</summary>
    private sealed class ManualClock(DateTimeOffset now) : TimeProvider
    {
        private long _ticks = now.UtcTicks;

        public override DateTimeOffset GetUtcNow() => new(Interlocked.Read(ref _ticks), TimeSpan.Zero);

        public void Advance(TimeSpan by) => Interlocked.Add(ref _ticks, by.Ticks);
    }

    /// <summary>Keeps every record written, in order.</summary>
    private sealed class RecordingAuditLog : IMcpAuditLog
    {
        private readonly List<McpAuditRecord> _records = [];

        public event Action? Changed;

        public IReadOnlyList<McpAuditRecord> Records
        {
            get
            {
                lock (_records) return [.. _records];
            }
        }

        public Task AppendAsync(McpAuditRecord record, CancellationToken cancellationToken = default)
        {
            lock (_records) _records.Add(record);
            Changed?.Invoke();
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<McpAuditRecord>> LatestAsync(int count, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<McpAuditRecord>>([.. Records.AsEnumerable().Reverse().Take(count)]);
    }

    /// <summary>The report route a scheduled run's hook posts to (local ADR 0094 §11) needs
    /// <c>runs:write</c> (local ADR 0093 §11): refused without a token or with a wrong one, and
    /// forbidden to the telemetry grant, recording nothing; recorded under the delivery grant.</summary>
    [Fact]
    public async Task The_schedule_run_report_refuses_a_missing_wrong_or_unscoped_token_and_records_under_the_delivery_grant()
    {
        var register = new InMemoryScheduleRegister();
        var grants = new FileMcpGrantStore(Path.Combine(_temp.Path, "grants-" + Guid.NewGuid().ToString("N"), FileMcpGrantStore.FileName));
        var tokens = new McpGrantTokens(grants, TimeProvider.System);
        var services = new GatedProvider(new ServiceCollection()
            .AddSingleton<IScheduleRegister>(register)
            .AddSingleton<IAppFeatureSettings>(new SessionRequestsOn())
            .AddSingleton(tokens)
            .BuildServiceProvider());
        var settings = Settings(FreePort());

        using var worker = new McpServerWorker(services, settings);
        await ListeningAsync(worker, settings.McpServerPort);

        using var client = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{settings.McpServerPort}") };
        var token = tokens.Mint(grants.Create("Backlog delivery", McpTokenRetirement.DeliveryScopes, "test").Id).Token!.Value;
        var telemetry = tokens.Mint(grants.Create("Telemetry", [McpScopes.TelemetryWrite], "test").Id).Token!.Value;

        using (var response = await client.SendAsync(Report(null), TestContext.Current.CancellationToken))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }

        using (var response = await client.SendAsync(Report(token + "-wrong"), TestContext.Current.CancellationToken))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }

        using (var response = await client.SendAsync(Report(telemetry), TestContext.Current.CancellationToken))
        {
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        }

        Assert.Equal(0, register.Recorded);

        using (var response = await client.SendAsync(Report(token), TestContext.Current.CancellationToken))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
            Assert.Contains("\"no-summary-yet\"", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), StringComparison.Ordinal);
        }

        Assert.Equal(1, register.Recorded);
    }

    private static HttpRequestMessage Report(string? token)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, ScheduleRunReportEndpoint.RoutePath)
        {
            Content = new StringContent("""{"scheduleId":"weekly-update","sessionId":"run-1","event":"started"}""", System.Text.Encoding.UTF8, "application/json"),
        };
        if (token is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        return request;
    }

    /// <summary>
    /// A dispatcher's wait is recorded in the app's own dispatcher contact, not in a copy
    /// the listener made for itself (local ADR 0094 §4): the record the Tasks pane reads is
    /// the one the route wrote.
    /// </summary>
    [Fact]
    public async Task A_dispatchers_wait_is_recorded_in_the_apps_own_dispatcher_contact()
    {
        var queue = new InMemorySessionRequestStore();
        queue.Add(SessionRequests.ForEntry(Guid.NewGuid(), "JSdotNet/Backlog", @"D:\Repos\Backlog", DateTimeOffset.UtcNow));
        var contact = new DispatcherContact();
        var services = new GatedProvider(new ServiceCollection()
            .AddSingleton<ISessionRequestStore>(queue)
            .AddSingleton<IAppFeatureSettings>(new SessionRequestsOn())
            .AddSingleton(contact)
            .BuildServiceProvider());
        var settings = EscapeHatchSettings(FreePort());

        using var worker = new McpServerWorker(services, settings);
        await ListeningAsync(worker, settings.McpServerPort);

        using var client = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{settings.McpServerPort}") };

        using var response = await client.SendAsync(Wait(EnvironmentToken), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.NotNull(contact.LastHeardAt);
    }

    [Fact]
    public async Task A_call_without_the_token()
    {
        // Given a request is Requested
        var queue = new InMemorySessionRequestStore();
        var request = queue.Add(SessionRequests.ForEntry(Guid.NewGuid(), "JSdotNet/Backlog", @"D:\Repos\Backlog", DateTimeOffset.UtcNow));
        var services = new GatedProvider(new ServiceCollection()
            .AddSingleton<ISessionRequestStore>(queue)
            .AddSingleton<IAppFeatureSettings>(new SessionRequestsOn())
            .BuildServiceProvider());
        var settings = EscapeHatchSettings(FreePort());
        using var worker = new McpServerWorker(services, settings);
        await ListeningAsync(worker, settings.McpServerPort);
        using var client = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{settings.McpServerPort}") };

        // When a caller on this machine waits on the route without the bearer token
        using var response = await client.SendAsync(Wait(null), TestContext.Current.CancellationToken);

        // Then the call is refused and the request stays Requested
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal(0, queue.NextCalls);
        Assert.Equal(SessionRequestState.Requested, (await queue.GetAsync(request.Id, TestContext.Current.CancellationToken))!.State);
    }

    private static HttpRequestMessage Wait(string? token)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, SessionRequestWaitEndpoint.RoutePath);
        if (token is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        return request;
    }

    /// <summary>Every key on, <c>session-requests</c> among them.</summary>
    private sealed class SessionRequestsOn : IAppFeatureSettings
    {
        public event Action? Changed;

        public AppFeatureSettings Current { get; } = new();

        public string SettingsPath => "(replaced for this test)";

        public bool IsEnabled(string key) => true;

        public string? SetEnabled(string key, bool enabled)
        {
            Changed?.Invoke();
            return null;
        }
    }

    /// <summary>
    /// The <c>BACKLOG_MCP_TOKEN</c> escape hatch (local ADR 0093 §10): with the debug
    /// setting on, the token in the app's environment calls a tool; with it off, the same token
    /// in the same environment is refused with 401.
    /// </summary>
    [Fact]
    public async Task The_environment_token_reaches_a_tool_only_while_the_debug_setting_is_on()
    {
        var on = EscapeHatchSettings(FreePort());
        using (var worker = new McpServerWorker(_services, on))
        {
            await ListeningAsync(worker, on.McpServerPort);
            using var client = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{on.McpServerPort}") };

            using var response = await client.SendAsync(ToolCall("list_entries", EnvironmentToken), TestContext.Current.CancellationToken);
            Assert.NotEqual(HttpStatusCode.Unauthorized, response.StatusCode);
        }

        var off = Settings(FreePort());
        using (var worker = new McpServerWorker(_services, off))
        {
            await ListeningAsync(worker, off.McpServerPort);
            using var client = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{off.McpServerPort}") };

            using var response = await client.SendAsync(ToolCall("list_entries", EnvironmentToken), TestContext.Current.CancellationToken);
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }
    }

    /// <summary>
    /// The escape hatch is a static secret, so it holds no <c>telemetry:write</c> (local ADR
    /// 0093 §10): with the debug setting on, its token is good on the listener and an
    /// export carrying it is still refused on <c>/v1/logs</c> with 403 and
    /// <c>insufficient_scope</c>, storing nothing.
    /// </summary>
    [Fact]
    public async Task The_escape_hatch_token_is_refused_on_the_logs_route()
    {
        var store = new RecordingRequestStore();
        var services = new GatedProvider(new ServiceCollection()
            .AddSingleton<IClaudeApiRequestStore>(store)
            .BuildServiceProvider());
        var settings = EscapeHatchSettings(FreePort());

        using var worker = new McpServerWorker(services, settings);
        await ListeningAsync(worker, settings.McpServerPort);

        using var client = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{settings.McpServerPort}") };

        using (var response = await client.SendAsync(Export(EnvironmentToken), TestContext.Current.CancellationToken))
        {
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
            Assert.Contains("insufficient_scope", response.Headers.WwwAuthenticate.Single().Parameter, StringComparison.Ordinal);
        }

        Assert.Empty(store.Added);
    }

    /// <summary>
    /// A grant token the broker minted (local ADR 0093 §10) gets past the guard where its scopes
    /// reach, and is refused with 403 where they do not; once its grant is revoked the same token is
    /// refused with 401 and <c>WWW-Authenticate: Bearer</c> on the very next request.
    /// </summary>
    [Fact]
    public async Task A_grant_token_reaches_what_its_scopes_do_until_its_grant_is_revoked()
    {
        var grants = new FileMcpGrantStore(Path.Combine(_temp.Path, "grants-" + Guid.NewGuid().ToString("N"), FileMcpGrantStore.FileName));
        var tokens = new McpGrantTokens(grants, TimeProvider.System);
        var services = new GatedProvider(new ServiceCollection().AddSingleton(tokens).BuildServiceProvider());
        var settings = Settings(FreePort());

        using var worker = new McpServerWorker(services, settings);
        await ListeningAsync(worker, settings.McpServerPort);

        using var client = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{settings.McpServerPort}") };
        var grant = grants.Create("Claude Code", ["work:read"], "jobsc");
        var token = tokens.Mint(grant.Id).Token!.Value;

        using (var response = await client.SendAsync(Rpc("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"ping\"}", token), TestContext.Current.CancellationToken))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        // The logs route needs telemetry:write, which this grant does not hold: its token is
        // good and its scope is not, so 403 with insufficient_scope (local ADR 0093 §11).
        using (var response = await client.SendAsync(Export(token), TestContext.Current.CancellationToken))
        {
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
            Assert.Contains("insufficient_scope", response.Headers.WwwAuthenticate.Single().Parameter, StringComparison.Ordinal);
        }

        // And one that does hold it gets past the guard there.
        var exporter = grants.Create("Telemetry", ["telemetry:write"], "jobsc");
        using (var response = await client.SendAsync(Export(tokens.Mint(exporter.Id).Token!.Value), TestContext.Current.CancellationToken))
        {
            Assert.NotEqual(HttpStatusCode.Unauthorized, response.StatusCode);
            Assert.NotEqual(HttpStatusCode.Forbidden, response.StatusCode);
        }

        grants.Revoke(grant.Id);

        using (var response = await client.SendAsync(Rpc("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"ping\"}", token), TestContext.Current.CancellationToken))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
            Assert.Equal("Bearer", response.Headers.WwwAuthenticate.Single().Scheme);
        }
    }

    /// <summary>A grant token this listener never signed is a guess, and counts towards the
    /// failed-bearer lockout; one it signed whose grant was revoked does not, because its client
    /// is real and its next mint is the fix.</summary>
    [Fact]
    public async Task Forged_grant_tokens_count_towards_the_lockout_and_a_revoked_one_does_not()
    {
        var grants = new FileMcpGrantStore(Path.Combine(_temp.Path, "grants-" + Guid.NewGuid().ToString("N"), FileMcpGrantStore.FileName));
        var tokens = new McpGrantTokens(grants, TimeProvider.System);
        var services = new GatedProvider(new ServiceCollection().AddSingleton(tokens).BuildServiceProvider());
        var settings = EscapeHatchSettings(FreePort());

        using var worker = new McpServerWorker(services, settings);
        await ListeningAsync(worker, settings.McpServerPort);

        using var client = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{settings.McpServerPort}") };
        var grant = grants.Create("Claude Code", [], "jobsc");
        var revoked = tokens.Mint(grant.Id).Token!.Value;
        grants.Revoke(grant.Id);

        // Signed by another listener's key: well-formed, never signed here.
        var otherGrants = new FileMcpGrantStore(Path.Combine(_temp.Path, "grants-" + Guid.NewGuid().ToString("N"), FileMcpGrantStore.FileName));
        var forged = new McpGrantTokens(otherGrants, TimeProvider.System).Mint(otherGrants.Create("x", [], "jobsc").Id).Token!.Value;

        for (var i = 0; i < McpBearerLimiter.MaxFailures; i++)
        {
            using var refused = await client.SendAsync(Rpc("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"ping\"}", revoked), TestContext.Current.CancellationToken);
            Assert.Equal(HttpStatusCode.Unauthorized, refused.StatusCode);
        }

        var token = EnvironmentToken;

        using (var response = await client.SendAsync(Hook(token), TestContext.Current.CancellationToken))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        for (var i = 0; i < McpBearerLimiter.MaxFailures; i++)
        {
            using var refused = await client.SendAsync(Rpc("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"ping\"}", forged), TestContext.Current.CancellationToken);
            Assert.Equal(HttpStatusCode.Unauthorized, refused.StatusCode);
        }

        using (var response = await client.SendAsync(Hook(token), TestContext.Current.CancellationToken))
        {
            Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
        }
    }

    /// <summary>A grant store that cannot be read — a locked or denied <c>mcp-grants.json</c> —
    /// refuses the grant token with 401, so the headersHelper runs again, and never answers a
    /// 500.</summary>
    [Fact]
    public async Task A_grant_store_that_cannot_be_read_refuses_with_401_not_500()
    {
        var grants = new FileMcpGrantStore(Path.Combine(_temp.Path, "grants-" + Guid.NewGuid().ToString("N"), FileMcpGrantStore.FileName));
        var store = new FailableMcpGrantStore(grants);
        var tokens = new McpGrantTokens(store, TimeProvider.System);
        var services = new GatedProvider(new ServiceCollection().AddSingleton(tokens).BuildServiceProvider());
        var settings = Settings(FreePort());

        using var worker = new McpServerWorker(services, settings);
        await ListeningAsync(worker, settings.McpServerPort);

        using var client = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{settings.McpServerPort}") };
        var token = tokens.Mint(grants.Create("Claude Code", [], "jobsc").Id).Token!.Value;
        store.Failure = new UnauthorizedAccessException("Access to the path is denied.");

        using var response = await client.SendAsync(Rpc("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"ping\"}", token), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("Bearer", response.Headers.WwwAuthenticate.Single().Scheme);
    }

    /// <summary>A listener whose head composed no grant tokens — the web harness's case — has
    /// no grant path: a JWT-shaped bearer is refused like any other unknown token.</summary>
    [Fact]
    public async Task Without_grant_tokens_a_JWT_shaped_bearer_is_refused()
    {
        var settings = Settings(FreePort());
        using var worker = new McpServerWorker(_services, settings);
        await ListeningAsync(worker, settings.McpServerPort);

        using var client = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{settings.McpServerPort}") };
        var grants = new FileMcpGrantStore(Path.Combine(_temp.Path, "grants-" + Guid.NewGuid().ToString("N"), FileMcpGrantStore.FileName));
        var token = new McpGrantTokens(grants, TimeProvider.System).Mint(grants.Create("x", [], "jobsc").Id).Token!.Value;

        using var response = await client.SendAsync(Rpc("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"ping\"}", token), TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    /// <summary>
    /// Local ADR 0093 §13, the first two rows: a request with no <c>Authorization</c> header is a
    /// bare 401 while the Unauthenticated row holds no scope, and is admitted under the row's
    /// scopes once it holds one - read per request, so opening and closing the row needs no
    /// restart. A route outside those scopes is a 403 with <c>insufficient_scope</c>, never a 401.
    /// </summary>
    [Fact]
    public async Task A_tokenless_request_is_admitted_under_the_unauthenticated_rows_scopes_and_refused_while_it_is_empty()
    {
        var settings = Settings(FreePort());

        using var worker = new McpServerWorker(_services, settings);
        await ListeningAsync(worker, settings.McpServerPort);

        using var client = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{settings.McpServerPort}") };

        // Empty, as every install starts: a bare 401, as ADR 0093 §10 has it.
        using (var response = await client.SendAsync(Ping(token: null), TestContext.Current.CancellationToken))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
            Assert.Equal("Bearer", response.Headers.WwwAuthenticate.Single().Scheme);
            Assert.Null(response.Headers.WwwAuthenticate.Single().Parameter);
        }

        Assert.Null(settings.SetMcpServerUnauthenticatedScopes([McpScopes.NotifyAsk]));

        using (var response = await client.SendAsync(Ping(token: null), TestContext.Current.CancellationToken))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        using (var response = await client.SendAsync(Hook(token: null), TestContext.Current.CancellationToken))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        // Routes outside the row's scopes: the token-less caller is known, its scope is not.
        foreach (var outside in new[] { Wait(token: null), Export(token: null), Report(token: null) })
        {
            using (outside)
            using (var response = await client.SendAsync(outside, TestContext.Current.CancellationToken))
            {
                Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
                Assert.Contains("insufficient_scope", response.Headers.WwwAuthenticate.Single().Parameter, StringComparison.Ordinal);
            }
        }

        // Closed again: the next request is a 401 once more.
        Assert.Null(settings.SetMcpServerUnauthenticatedScopes([]));

        using (var response = await client.SendAsync(Hook(token: null), TestContext.Current.CancellationToken))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }
    }

    /// <summary>Local ADR 0093 §13, the third row: a token that is present but bad is never
    /// downgraded to the Unauthenticated row's scopes - it stays a 401, so the headersHelper
    /// mints again - whether it is a static guess, a JWT this listener never signed or one whose
    /// grant was revoked.</summary>
    [Fact]
    public async Task A_bad_token_is_never_downgraded_to_the_unauthenticated_scopes()
    {
        var grants = new FileMcpGrantStore(Path.Combine(_temp.Path, "grants-" + Guid.NewGuid().ToString("N"), FileMcpGrantStore.FileName));
        var tokens = new McpGrantTokens(grants, TimeProvider.System);
        var services = new GatedProvider(new ServiceCollection().AddSingleton(tokens).BuildServiceProvider());
        var settings = Settings(FreePort());
        Assert.Null(settings.SetMcpServerUnauthenticatedScopes([McpScopes.NotifyAsk, McpScopes.WorkRead]));

        using var worker = new McpServerWorker(services, settings);
        await ListeningAsync(worker, settings.McpServerPort);

        using var client = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{settings.McpServerPort}") };

        var revokedGrant = grants.Create("Claude Code", [McpScopes.NotifyAsk], "jobsc");
        var revoked = tokens.Mint(revokedGrant.Id).Token!.Value;
        grants.Revoke(revokedGrant.Id);

        var otherGrants = new FileMcpGrantStore(Path.Combine(_temp.Path, "grants-" + Guid.NewGuid().ToString("N"), FileMcpGrantStore.FileName));
        var forged = new McpGrantTokens(otherGrants, TimeProvider.System).Mint(otherGrants.Create("x", [], "jobsc").Id).Token!.Value;

        foreach (var bad in new[] { "not-a-token", forged, revoked })
        {
            using (var response = await client.SendAsync(Hook(bad), TestContext.Current.CancellationToken))
            {
                Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
                Assert.Equal("Bearer", response.Headers.WwwAuthenticate.Single().Scheme);
            }

            using (var response = await client.SendAsync(Ping(bad), TestContext.Current.CancellationToken))
            {
                Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
            }
        }
    }

    /// <summary>The header lines of each malformed <c>Authorization</c> the theory below sends,
    /// as they go on the wire: a scheme with no token, with only spaces after it, another
    /// scheme, an empty value, and the header twice.</summary>
    public static TheoryData<string[]> MalformedAuthorization => new()
    {
        { ["Authorization: Bearer"] },
        { ["Authorization: Bearer   "] },
        { ["Authorization: Basic eDp5"] },
        { ["Authorization: "] },
        { ["Authorization: Bearer one", "Authorization: Bearer two"] },
    };

    /// <summary>Only a request with no <c>Authorization</c> header at all is tokenless (local ADR
    /// 0093 §13). One whose header is present but malformed - empty, the wrong scheme, sent twice -
    /// carries a credential that failed, so it is a 401 like any bad token and is never admitted
    /// under the open row. Sent over a raw socket, so each header line reaches the listener
    /// exactly as written rather than as HttpClient would fold or drop it.</summary>
    [Theory]
    [MemberData(nameof(MalformedAuthorization))]
    public async Task A_malformed_authorization_header_is_a_401_and_never_tokenless(string[] headerLines)
    {
        var settings = Settings(FreePort());
        Assert.Null(settings.SetMcpServerUnauthenticatedScopes([McpScopes.NotifyAsk]));

        using var worker = new McpServerWorker(_services, settings);
        await ListeningAsync(worker, settings.McpServerPort);

        // The same request with no header line is admitted, so the refusal below is the
        // header's and not the route's.
        Assert.Equal(200, await RawGetStatusAsync(settings.McpServerPort, AskBacklogHook.RoutePath, []));

        Assert.Equal(401, await RawGetStatusAsync(settings.McpServerPort, AskBacklogHook.RoutePath, headerLines));
    }

    /// <summary>Sends one HTTP/1.1 GET with exactly <paramref name="headerLines"/> besides Host
    /// and Connection, and answers the status code the listener wrote.</summary>
    private static async Task<int> RawGetStatusAsync(int port, string path, IReadOnlyList<string> headerLines)
    {
        using var tcp = new TcpClient();
        await tcp.ConnectAsync(IPAddress.Loopback, port, TestContext.Current.CancellationToken);
        await using var stream = tcp.GetStream();

        var request = new System.Text.StringBuilder()
            .Append("GET ").Append(path).Append(" HTTP/1.1\r\n")
            .Append("Host: 127.0.0.1:").Append(port.ToString(System.Globalization.CultureInfo.InvariantCulture)).Append("\r\n");
        foreach (var line in headerLines) request.Append(line).Append("\r\n");
        request.Append("Connection: close\r\n\r\n");

        await stream.WriteAsync(System.Text.Encoding.ASCII.GetBytes(request.ToString()), TestContext.Current.CancellationToken);

        using var reader = new StreamReader(stream, System.Text.Encoding.ASCII);
        var statusLine = await reader.ReadLineAsync(TestContext.Current.CancellationToken);

        Assert.NotNull(statusLine);
        return int.Parse(statusLine.Split(' ')[1], System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>Local ADR 0093 §13, the fourth row: a valid grant token is judged by its grant
    /// alone - the Unauthenticated row's scopes are not merged into it.</summary>
    [Fact]
    public async Task A_valid_grant_keeps_its_own_scopes_and_gets_none_of_the_unauthenticated_rows()
    {
        var grants = new FileMcpGrantStore(Path.Combine(_temp.Path, "grants-" + Guid.NewGuid().ToString("N"), FileMcpGrantStore.FileName));
        var tokens = new McpGrantTokens(grants, TimeProvider.System);
        var services = new GatedProvider(new ServiceCollection().AddSingleton(tokens).BuildServiceProvider());
        var settings = Settings(FreePort());
        Assert.Null(settings.SetMcpServerUnauthenticatedScopes([McpScopes.NotifyAsk]));

        using var worker = new McpServerWorker(services, settings);
        await ListeningAsync(worker, settings.McpServerPort);

        using var client = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{settings.McpServerPort}") };
        var exporter = tokens.Mint(grants.Create("Telemetry", [McpScopes.TelemetryWrite], "jobsc").Id).Token!.Value;

        // Its own scope reaches its route.
        using (var response = await client.SendAsync(Export(exporter), TestContext.Current.CancellationToken))
        {
            Assert.NotEqual(HttpStatusCode.Unauthorized, response.StatusCode);
            Assert.NotEqual(HttpStatusCode.Forbidden, response.StatusCode);
        }

        // The row's notify:ask is not added: the hook script stays out of its reach.
        using (var response = await client.SendAsync(Hook(exporter), TestContext.Current.CancellationToken))
        {
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
            Assert.Contains("insufficient_scope", response.Headers.WwwAuthenticate.Single().Parameter, StringComparison.Ordinal);
        }
    }

    /// <summary>The failed-bearer lockout keeps its place in front of everything (local ADR 0093
    /// §13): a tokenless request while it holds is a 429, as a bearer one is.</summary>
    [Fact]
    public async Task A_tokenless_request_during_a_lockout_is_refused_with_429()
    {
        var settings = EscapeHatchSettings(FreePort());
        Assert.Null(settings.SetMcpServerUnauthenticatedScopes([McpScopes.NotifyAsk]));

        using var worker = new McpServerWorker(_services, settings);
        await ListeningAsync(worker, settings.McpServerPort);

        using var client = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{settings.McpServerPort}") };

        for (var i = 0; i < McpBearerLimiter.MaxFailures; i++)
        {
            using var refused = await client.SendAsync(Hook(EnvironmentToken + "-wrong"), TestContext.Current.CancellationToken);
            Assert.Equal(HttpStatusCode.Unauthorized, refused.StatusCode);
        }

        using var response = await client.SendAsync(Hook(token: null), TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
    }

    /// <summary>
    /// A tool call that fails without a reason reaches the head's log (the listener clears its
    /// own providers): the SDK's unhandled-exception entry, naming the tool and carrying the
    /// exception, lands in the head's logger factory under the SDK's own category, while the
    /// caller is still answered with the generic text alone. Here the argument cannot be bound:
    /// <c>check_in</c>'s <c>heartbeatMinutes</c> is a number and the call sends null, as the
    /// project manager's <c>--every 30m</c> once did.
    /// </summary>
    [Fact]
    public async Task A_tool_call_that_throws_is_logged_in_the_heads_log_and_answered_generically()
    {
        using var logs = new RecordingLogs();
        var services = new GatedProvider(new ServiceCollection()
            .AddSingleton<ILoopRegister>(new InMemoryLoopRegister())
            .AddLogging(logging => logging.AddProvider(logs))
            .BuildServiceProvider());
        var settings = EscapeHatchSettings(FreePort());
        using var worker = new McpServerWorker(services, settings);
        await ListeningAsync(worker, settings.McpServerPort);
        using var client = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{settings.McpServerPort}") };

        using var response = await client.SendAsync(
            Rpc(CallWith("check_in", """{"kind":"project-manager","sessionId":"pm","state":"working","heartbeatMinutes":null,"repository":"JSdotNet/Backlog"}"""), EnvironmentToken),
            TestContext.Current.CancellationToken);
        var result = ResultOf(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));

        Assert.True((bool)result["isError"]!);
        Assert.Equal("An error occurred invoking 'check_in'.", (string?)Assert.Single(result["content"]!.AsArray())!["text"]);
        var logged = Assert.Single(logs.Entries, entry => entry.Level == LogLevel.Error);
        Assert.StartsWith("ModelContextProtocol", logged.Category, StringComparison.Ordinal);
        Assert.Contains("check_in", logged.Message, StringComparison.Ordinal);
        Assert.NotNull(logged.Exception);
        Assert.All(logs.Entries, entry =>
        {
            Assert.True(entry.Level >= LogLevel.Warning, $"{entry.Category} logged at {entry.Level}: {entry.Message}");
            Assert.True(
                entry.Category.StartsWith("ModelContextProtocol", StringComparison.Ordinal) || entry.Category.StartsWith("Backlog", StringComparison.Ordinal),
                $"{entry.Category} reached the head's log.");
        });
    }

    /// <summary>A head container with no logger factory still gets the entry, through the
    /// worker's own logger.</summary>
    [Fact]
    public async Task Without_the_heads_logger_factory_a_failed_tool_call_is_logged_through_the_workers_logger()
    {
        var log = new WorkerLog();
        var services = new GatedProvider(new ServiceCollection()
            .AddSingleton<ILoopRegister>(new InMemoryLoopRegister())
            .BuildServiceProvider());
        var settings = EscapeHatchSettings(FreePort());
        using var worker = new McpServerWorker(services, settings, log);
        await ListeningAsync(worker, settings.McpServerPort);
        using var client = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{settings.McpServerPort}") };

        using var response = await client.SendAsync(
            Rpc(CallWith("check_in", """{"kind":"project-manager","sessionId":"pm","state":"working","heartbeatMinutes":null,"repository":"JSdotNet/Backlog"}"""), EnvironmentToken),
            TestContext.Current.CancellationToken);
        Assert.True((bool)ResultOf(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken))["isError"]!);

        // The worker logs its own lines too - the ports this head container does not compose.
        var logged = Assert.Single(log.Entries, entry => entry.Message.Contains("check_in", StringComparison.Ordinal));
        Assert.Equal(LogLevel.Error, logged.Level);
        Assert.NotNull(logged.Exception);
    }

    /// <summary>One entry the head's log was given.</summary>
    private sealed record LogEntry(string Category, LogLevel Level, string Message, Exception? Exception);

    /// <summary>The head's log, every category kept.</summary>
    private sealed class RecordingLogs : ILoggerProvider
    {
        private readonly ConcurrentQueue<LogEntry> _entries = new();

        public IReadOnlyCollection<LogEntry> Entries => [.. _entries];

        public ILogger CreateLogger(string categoryName) => new Logger(categoryName, _entries);

        public void Dispose()
        {
        }

        // Differs from RecordingLogger: one per category, all writing into the provider's shared queue, because the listener logs from its own threads while the test reads it.
        private sealed class Logger(string category, ConcurrentQueue<LogEntry> entries) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
                entries.Enqueue(new LogEntry(category, logLevel, formatter(state, exception), exception));
        }
    }

    /// <summary>The worker's own logger.</summary>
    // Differs from RecordingLogger: it keeps a concurrent queue, because the listener logs from its own threads while the test reads it.
    private sealed class WorkerLog : ILogger<McpServerWorker>
    {
        private readonly ConcurrentQueue<LogEntry> _entries = new();

        public IReadOnlyCollection<LogEntry> Entries => [.. _entries];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            _entries.Enqueue(new LogEntry(nameof(McpServerWorker), logLevel, formatter(state, exception), exception));
    }

    /// <summary>The JSON-RPC <c>result</c> of a streamed answer: its one <c>data:</c> line.</summary>
    private static JsonNode ResultOf(string body)
    {
        var data = body.Split('\n').Single(line => line.StartsWith("data:", StringComparison.Ordinal))["data:".Length..];
        return JsonNode.Parse(data)!["result"]!;
    }

    /// <summary>One JSON-RPC <c>tools/call</c> of <paramref name="tool"/> with
    /// <paramref name="arguments"/>, a JSON object.</summary>
    private static string CallWith(string tool, string arguments) =>
        "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"tools/call\",\"params\":{\"name\":\"" + tool + "\",\"arguments\":" + arguments + "}}";

    /// <summary>A JSON-RPC <c>ping</c> on <c>/mcp</c>, with <paramref name="token"/> as its
    /// bearer, or no <c>Authorization</c> header at all for null.</summary>
    private static HttpRequestMessage Ping(string? token) => Rpc("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"ping\"}", token);

    /// <summary>One JSON-RPC <c>tools/call</c> of <paramref name="tool"/>.</summary>
    private static string Call(string tool) =>
        "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"tools/call\",\"params\":{\"name\":\"" + tool + "\",\"arguments\":{}}}";

    /// <summary>A <c>tools/call</c> of <paramref name="tool"/> on <c>/mcp</c>, as the hook
    /// script sends one.</summary>
    private static HttpRequestMessage ToolCall(string tool, string token) => Rpc(Call(tool), token);

    private static HttpRequestMessage Rpc(string body, string? token)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, McpServerWorker.EndpointPath)
        {
            Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json")
        };
        request.Headers.Accept.ParseAdd("application/json");
        request.Headers.Accept.ParseAdd("text/event-stream");
        if (token is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return request;
    }

    /// <summary>The JSON fixture <c>ClaudeCodeOtlpLogsTests</c> describes, posted the
    /// way the exporter posts it, with <paramref name="token"/> as its bearer header.</summary>
    private static HttpRequestMessage Export(string? token)
    {
        var content = new ByteArrayContent(
            File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "claude-code-otlp", "claude-code-logs.json")));
        content.Headers.ContentType = new MediaTypeHeaderValue("application/json");

        var request = new HttpRequestMessage(HttpMethod.Post, ClaudeCodeLogsEndpoint.RoutePath) { Content = content };
        if (token is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        return request;
    }

    /// <summary>Keeps every request the route stored, in order.</summary>
    private sealed class RecordingRequestStore : IClaudeApiRequestStore
    {
        private readonly List<ClaudeApiRequest> _added = [];

        public IReadOnlyList<ClaudeApiRequest> Added
        {
            get
            {
                lock (_added) return [.. _added];
            }
        }

        public Task<int> AddAsync(IReadOnlyList<ClaudeApiRequest> requests, CancellationToken cancellationToken = default)
        {
            lock (_added) _added.AddRange(requests);
            return Task.FromResult(requests.Count);
        }

        public Task<IReadOnlyList<ClaudeApiRequest>> ListAsync(string? sessionId = null, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<ClaudeApiRequest>>([.. Added.Where(request => sessionId is null || request.SessionId == sessionId)]);
    }

    public void Dispose()
    {
        _services.Open();
        _temp.Dispose();
    }

    /// <summary>What the escape hatch's environment variable holds in a test's own environment.</summary>
    private const string EnvironmentToken = "env-token-for-tests-0000000000000000000000";

    /// <summary>A store on <paramref name="port"/>, over a settings.json holding
    /// <paramref name="settingsJson"/> first when one is given, whose environment holds
    /// <see cref="EnvironmentToken"/> as BACKLOG_MCP_TOKEN — accepted only where the file
    /// switches the escape hatch on.</summary>
    private WorkspaceSettingsStore Settings(int port, string? settingsJson = null)
    {
        var folder = _temp.Combine("store-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        if (settingsJson is not null) File.WriteAllText(Path.Combine(folder, "settings.json"), settingsJson);

        var settings = new WorkspaceSettingsStore(folder)
        {
            ReadEnvironment = name => name == WorkspaceSettingsStore.EnvironmentTokenVariable ? EnvironmentToken : null
        };
        Assert.Null(settings.SetMcpServerPort(port));
        return settings;
    }

    /// <summary>A store with the BACKLOG_MCP_TOKEN escape hatch switched on, so
    /// <see cref="EnvironmentToken"/> is a token the listener accepts, with every grantable scope
    /// but <c>telemetry:write</c> and <c>agents:grant</c>.</summary>
    private WorkspaceSettingsStore EscapeHatchSettings(int port) =>
        Settings(port, """{ "mcpServer": { "acceptEnvironmentToken": true } }""");

    private static async Task ListeningAsync(McpServerWorker worker, int port)
    {
        var deadline = DateTime.UtcNow + ListenerPatience.Bound;
        var changed = new SemaphoreSlim(0);
        worker.Changed += () => changed.Release();

        while (!(worker.IsListening && worker.Address?.Port == port))
        {
            Assert.Null(worker.LastError);
            var left = deadline - DateTime.UtcNow;
            Assert.True(left > TimeSpan.Zero, $"The listener never came up on {port}.");
            await changed.WaitAsync(left < TimeSpan.FromMilliseconds(200) ? left : TimeSpan.FromMilliseconds(200), TestContext.Current.CancellationToken);
        }
    }

    /// <summary>Waits until the worker reports why it is not listening, and answers
    /// that sentence.</summary>
    internal static async Task<string> FailedAsync(McpServerWorker worker)
    {
        var deadline = DateTime.UtcNow + ListenerPatience.Bound;
        var changed = new SemaphoreSlim(0);
        void OnChanged() => changed.Release();
        worker.Changed += OnChanged;

        try
        {
            while (true)
            {
                if (worker.LastError is { } error) return error;

                Assert.False(worker.IsListening, "The listener bound a port the test was holding.");
                var left = deadline - DateTime.UtcNow;
                Assert.True(left > TimeSpan.Zero, "The listener never reported its failed bind.");
                await changed.WaitAsync(left < TimeSpan.FromMilliseconds(200) ? left : TimeSpan.FromMilliseconds(200), TestContext.Current.CancellationToken);
            }
        }
        finally
        {
            worker.Changed -= OnChanged;
        }
    }

    /// <summary>Holds <paramref name="port"/> on loopback the way another program
    /// would, until disposed.</summary>
    internal static TcpListener Occupy(int port)
    {
        var listener = new TcpListener(IPAddress.Loopback, port);
        listener.Start();
        return listener;
    }

    /// <summary>Whether <paramref name="call"/> came back while the head's container
    /// was still refusing to answer.</summary>
    private static async Task<bool> Returned(Task call) =>
        await Task.WhenAny(call, Task.Delay(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken)) == call;

    private static int FreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }

    /// <summary>The head's container, answering only while the gate is open.</summary>
    private sealed class GatedProvider(IServiceProvider inner) : IServiceProvider
    {
        private readonly ManualResetEventSlim _gate = new(initialState: true);
        private int _asked;

        public int Asked => Volatile.Read(ref _asked);

        public void Close() => _gate.Reset();

        public void Open() => _gate.Set();

        public object? GetService(Type serviceType)
        {
            Interlocked.Increment(ref _asked);
            _gate.Wait(ListenerPatience.Bound);
            return inner.GetService(serviceType);
        }
    }
}
