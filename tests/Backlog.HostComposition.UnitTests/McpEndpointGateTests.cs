extern alias DesktopHarness;

using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Nodes;

using Backlog.Channel.Mcp;
using Backlog.Channel.Mcp.Extensions;
using Backlog.Desktop.UI.Shell;
using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Events.Contracts;
using Backlog.Modules.Notifications.Contracts;
using Backlog.Modules.Sessions.Contracts;
using Backlog.Modules.Sessions.Mcp;
using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.Modules.Work.Mcp;
using Backlog.Modules.Work.Plans.Mcp;
using Backlog.Modules.Work.Tasks.Mcp;
using Backlog.SharedKernel;
using Backlog.SharedKernel.Changes;
using Backlog.SharedKernel.Mcp;
using Backlog.Tests;

using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.HostComposition.UnitTests;

/// <summary>
/// The harness's MCP endpoint, over HTTP, through the harness's own pipeline.
/// <para>
/// Everything between <c>MapMcp</c> and a working endpoint is arrangement that no
/// unit test can see: whether the route survives sitting after
/// <c>MapRazorComponents</c>, whether <c>UseAntiforgery</c> rejects the POST
/// before it arrives, whether a context's feature gate is consulted per request
/// or was decided at startup. Those are the failures a green build and a green suite
/// would both sit on top of, and this is the cheapest place to find them —
/// in-process, with no Aspire run and no port.
/// </para>
/// <para>
/// The feature switches are replaced with a double rather than flipped on the
/// real store. The harness keeps its own under
/// <c>obj/local-development/feature.settings.json</c>, which is this worktree's
/// and is the file a QA session's harness reads: a test that turned a feature on
/// and left it on would be changing what somebody else's run starts from.
/// </para>
/// </summary>
public class McpEndpointGateTests
{
    /// <summary>The error code every unknown-repository answer carries. Spelled
    /// out rather than read off the implementation, which is internal to the tool
    /// library — and which is the right way round anyway: this is what a session
    /// sees on the wire.</summary>
    private const string UnknownRepository = "repository.not_found";


    /// <summary>Development for the reason <see cref="WebHarnessHostTests"/>
    /// gives — it is the only environment where the provider validates — plus the
    /// feature switch this class needs to decide.</summary>
    private sealed class Harness(
        bool sessions = true,
        IDeliverySurfaceLifecycle? surface = null,
        bool sessionRequests = true,
        ISessionRequestStore? queue = null,
        NotificationPublishing? notifications = null,
        IMcpAuditLog? audit = null,
        IScheduleRegister? schedules = null,
        ILoopRegister? loops = null,
        TimeProvider? time = null,
        ILoggerProvider? logs = null,
        bool events = true)
        : IsolatedHarnessFactory<DesktopHarness::Program>
    {
        protected override void ConfigureHarness(IWebHostBuilder builder)
        {
            // After the harness's own registration, so this is the one resolved:
            // the last registration of a service wins.
            builder.ConfigureServices(services =>
            {
                services.AddSingleton<IAppFeatureSettings>(new FixedFeatures(sessions, sessionRequests, events));

                // A recording double rather than the real run store, which files
                // runs under this machine's shared state: a test run is not a run.
                if (surface is not null) services.AddSingleton(surface);

                // And an in-memory queue rather than the workspace's backlog.db.
                if (queue is not null) services.AddSingleton(queue);

                // And a recording port rather than the owner's notifications, which
                // would publish to this machine's shared backlog.db.
                // The tools send the use cases' handlers, so those are the recording's too.
                if (notifications is not null)
                {
                    services.AddSingleton(notifications);
                    services.AddSingleton(notifications.Publish);
                    services.AddSingleton(notifications.Close);
                    services.AddSingleton(notifications.CloseForSubject);
                    services.AddSingleton(notifications.GetAnswer);
                }

                // And an in-memory audit log in every test, rather than this
                // worktree's mcp-audit.db: every call below would otherwise land there.
                services.AddSingleton(audit ?? new RecordingAuditLog());

                // And an in-memory register rather than the workspace's backlog.db.
                if (schedules is not null) services.AddSingleton(schedules);

                // And an in-memory Loop Register, for the same reason.
                if (loops is not null) services.AddSingleton(loops);

                // And a pinned clock where a test reads one off a record.
                if (time is not null) services.AddSingleton(time);

                // And a provider that keeps what the host logs, beside its own.
                if (logs is not null) services.AddSingleton(logs);
            });
        }
    }

    /// <summary>Hand-rolled, because this repository uses no mocking library.
    /// Every key but the one under test answers true. There is no key for the
    /// endpoint itself — the MCP server is always on — so what is switchable here
    /// is a context's key, which decides which of its tools the endpoint lists.
    /// </summary>
    private sealed class FixedFeatures(bool sessions = true, bool sessionRequests = true, bool events = true) : IAppFeatureSettings
    {
        public event Action? Changed;

        public AppFeatureSettings Current { get; } = new();

        public string SettingsPath => "(replaced for this test)";

        public bool IsEnabled(string key) => key switch
        {
            _ when string.Equals(key, SessionFeatures.Sessions, StringComparison.Ordinal) => sessions,
            _ when string.Equals(key, SessionFeatures.SessionRequests, StringComparison.Ordinal) => sessionRequests,
            _ when string.Equals(key, EventsFeatures.Events, StringComparison.Ordinal) => events,
            _ => true
        };

        public string? SetEnabled(string key, bool enabled)
        {
            Changed?.Invoke();
            return null;
        }
    }

    /// <summary>An <c>initialize</c>, which is the first thing any MCP client
    /// sends and the only call that needs no session behind it.</summary>
    private static HttpRequestMessage Initialize(string protocolVersion = "2024-11-05", string clientName = "host-composition-tests")
    {
        var request = new HttpRequestMessage(HttpMethod.Post, BacklogMcpServerRegistration.EndpointPath)
        {
            Content = JsonContent.Create(new
            {
                jsonrpc = "2.0",
                id = 1,
                method = "initialize",
                @params = new
                {
                    protocolVersion,
                    capabilities = new { },
                    clientInfo = new { name = clientName, version = "1.0.0" }
                }
            })
        };

        // Streamable HTTP lets the server answer with either, and a client that
        // accepts only one of them is refused before anything is dispatched.
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));

        return request;
    }

    /// <summary>
    /// The endpoint answers an <c>initialize</c>.
    /// <para>
    /// The assertion that matters is not the payload but that it got here at all:
    /// a 404 would mean the route never survived the pipeline, and a 400 would
    /// mean <c>UseAntiforgery</c> rejected the POST — both of which are invisible
    /// to every other test in this repository.
    /// </para>
    /// </summary>
    [Fact]
    public async Task The_endpoint_answers_an_initialize()
    {
        using var harness = new Harness();
        using var client = harness.CreateClient();

        using var request = Initialize();
        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.True(
            response.IsSuccessStatusCode,
            $"POST {BacklogMcpServerRegistration.EndpointPath} answered {(int)response.StatusCode} "
            + $"{response.StatusCode}. 404 means the route did not survive the pipeline; 400 means "
            + $"antiforgery rejected it. Body:\n{body}");

        // The server identifies itself, which is what proves an MCP server rather
        // than something else answered on the path.
        Assert.Contains("serverInfo", body, StringComparison.Ordinal);
    }

    /// <summary>
    /// The harness checks the <c>Origin</c> and asks for no token, and the two
    /// halves of that are a decision rather than an oversight.
    /// <para>
    /// <b>The check is here because the tools are the same tools and the
    /// workspace under them is the real one.</b> This harness composes
    /// <c>%LOCALAPPDATA%\Backlog.Debug</c>, whose repositories point their devbook
    /// folders at clones on this machine — so a browser page reaching this
    /// endpoint reaches a person's backlog and a person's repository, not a
    /// fixture. QA has to turn the feature on to test it, and a harness left
    /// running afterwards is reachable from any page on the machine by DNS
    /// rebinding; Aspire's port being dynamic is a number a page can find by
    /// trying, not a secret. It costs QA nothing, which is the other half of the
    /// decision: a test client is not a browser and sends no <c>Origin</c> at all,
    /// as the two tests above show by passing without one.
    /// </para>
    /// <para>
    /// <b>The token is not here</b>, and that stays true: it is a secret a person
    /// copies into a registration, and here it would be one QA had to fetch out of
    /// a container to drive a test.
    /// </para>
    /// </summary>
    [Fact]
    public async Task The_harness_refuses_a_cross_origin_request_and_asks_for_no_token()
    {
        using var harness = new Harness();
        using var client = harness.CreateClient();

        using var request = Initialize();
        request.Headers.Add("Origin", "https://evil.example");

        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);

        // And no token was ever the reason: the same call with no Origin, and no
        // Authorization header either, is answered.
        using var withoutOrigin = Initialize();
        using var answered = await client.SendAsync(withoutOrigin, TestContext.Current.CancellationToken);

        Assert.NotEqual(HttpStatusCode.Forbidden, answered.StatusCode);
        Assert.NotEqual(HttpStatusCode.Unauthorized, answered.StatusCode);
    }

    /// <summary>A loopback page is not a cross-origin caller. The storybook and
    /// the harness itself are served from one, and the check is about the open
    /// web.</summary>
    [Fact]
    public async Task The_harness_answers_a_loopback_origin()
    {
        using var harness = new Harness();
        using var client = harness.CreateClient();

        using var request = Initialize();
        request.Headers.Add("Origin", "http://localhost:5001");

        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.True(
            response.IsSuccessStatusCode,
            $"A loopback Origin was answered {(int)response.StatusCode} {response.StatusCode}.");
    }

    /// <summary>
    /// Two tool calls in a row, on whatever the transport gives them, which is the
    /// thing no unit test in this change set could see.
    /// <para>
    /// <b>What it is checking.</b> The SDK constructs each
    /// <c>[McpServerToolType]</c> class per invocation out of
    /// <c>request.Services</c>. If that provider were ever the <em>first</em>
    /// request's scope — the scope ASP.NET Core disposes when that request ends —
    /// the second call would throw <c>ObjectDisposedException</c> resolving
    /// a Tasks handler, and every client in the product would work exactly once.
    /// The bridge in <c>McpServerWorker</c> rests on the same property, one
    /// container further out.
    /// </para>
    /// <para>
    /// <b>What the transport actually does here.</b> <c>WithHttpTransport()</c> on
    /// SDK 2.2.0 defaults to <em>stateless</em> — SEP-2567 removed
    /// <c>Mcp-Session-Id</c> in the <c>2026-07-28</c> revision and the default
    /// followed it — so no session is minted, every request gets a fresh server
    /// context and a fresh scope, and the hazard above cannot arise as posed. This
    /// does not assume that: it carries the session id when one is offered and
    /// makes the two calls either way, so it keeps proving the same thing if the
    /// transport is ever configured <c>Stateful</c>.
    /// </para>
    /// <para>
    /// Asserted on a tool that answers without depending on what this machine has
    /// registered: an unknown repository is a refusal the tool composes on
    /// purpose, and it can only be composed by a tool instance that was built and
    /// ran. A disposed scope fails earlier and differently, which is what the last
    /// assertion is for.
    /// </para>
    /// </summary>
    [Fact]
    public async Task Two_tool_calls_in_a_row_both_answer()
    {
        using var harness = new Harness();
        using var client = harness.CreateClient();

        // The last revision that has the initialize handshake and a session in
        // it, so a stateful server would hand one back here.
        using var handshake = Initialize("2025-06-18");
        using var initialized = await client.SendAsync(handshake, TestContext.Current.CancellationToken);

        Assert.True(initialized.IsSuccessStatusCode);

        var session = initialized.Headers.TryGetValues("mcp-session-id", out var ids) ? ids.Single() : null;

        using var ready = Notification(session, "notifications/initialized");
        using var acknowledged = await client.SendAsync(ready, TestContext.Current.CancellationToken);

        Assert.True(acknowledged.IsSuccessStatusCode);

        var first = await CallAsync(client, session, id: 2);
        var second = await CallAsync(client, session, id: 3);

        // The tool's own refusal, composed inside the tool. Both times, on one
        // session, out of two different request scopes.
        Assert.Contains(UnknownRepository, first, StringComparison.Ordinal);
        Assert.Contains(UnknownRepository, second, StringComparison.Ordinal);

        // And named, because this is the failure the test exists for: a second
        // call resolving out of the first request's scope says so in these words.
        Assert.DoesNotContain("ObjectDisposedException", second, StringComparison.Ordinal);
        Assert.DoesNotContain("disposed", second, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// The delivery engine resolves a surface by matching operation names against
    /// the live tool list, so what this asserts is the whole of what makes
    /// Backlog bindable as one: the eight names of
    /// <c>delivery.surface.lifecycle@1</c>, over the real endpoint, in a
    /// <c>tools/list</c>.
    /// <para>
    /// The capability had been implemented and tested behind
    /// <c>IDeliverySurfaceLifecycle</c> for as long as the run store has existed,
    /// and none of that was reachable: with no tool under these names a flow
    /// found nothing, reported "no surface bound" — a normal outcome, which is
    /// why it was silent — and fell through to a dashboard. A unit test over the
    /// catalog would not have caught it either, because the catalog was not where
    /// it was missing.
    /// </para>
    /// </summary>
    [Fact]
    public async Task The_delivery_surface_is_listed_while_its_feature_is_on()
    {
        await using var harness = new Harness();
        using var client = harness.CreateClient();

        var body = await ListToolsAsync(client);

        Assert.All(
            DeliverySurfaceOperations.All,
            operation => Assert.Contains($"\"{operation}\"", body, StringComparison.Ordinal));
    }

    /// <summary>
    /// And the other half of local ADR 0093 §7: a group whose area is switched
    /// off is <em>absent</em> from the list rather than present and refusing. The
    /// surface shares the sessions key with <c>list_sessions</c>, so both go, and
    /// the tools of every other area stay — which is what tells a feature gate
    /// from a broken endpoint.
    /// </summary>
    [Fact]
    public async Task The_delivery_surface_is_absent_while_its_feature_is_off()
    {
        await using var harness = new Harness(sessions: false);
        using var client = harness.CreateClient();

        var body = await ListToolsAsync(client);

        Assert.All(
            DeliverySurfaceOperations.All,
            operation => Assert.DoesNotContain($"\"{operation}\"", body, StringComparison.Ordinal));

        Assert.DoesNotContain($"\"{SessionsMcpTools.Sessions.ToolNames.Single()}\"", body, StringComparison.Ordinal);

        // The endpoint is answering and the other areas are listed: the eight are
        // missing because the switch says so, not because nothing was published.
        Assert.All(
            WorkMcpTools.TrackerToolNames,
            tool => Assert.Contains($"\"{tool}\"", body, StringComparison.Ordinal));
    }

    /// <summary>
    /// The session request queue's dispatcher tools are listed while
    /// <c>session-requests</c> is on (local ADR 0094 §5), through the same
    /// <c>ApplyFeatureGates</c> filter every group goes through.
    /// </summary>
    [Fact]
    public async Task The_dispatcher_tools_are_listed_while_session_requests_is_on()
    {
        await using var harness = new Harness();
        using var client = harness.CreateClient();

        var body = await ListToolsAsync(client);

        Assert.All(
            SessionsMcpTools.SessionRequestToolNames,
            tool => Assert.Contains($"\"{tool}\"", body, StringComparison.Ordinal));
    }

    /// <summary>And absent while it is off, with every other area still listed.</summary>
    [Fact]
    public async Task The_dispatcher_tools_are_absent_while_session_requests_is_off()
    {
        await using var harness = new Harness(sessionRequests: false);
        using var client = harness.CreateClient();

        var body = await ListToolsAsync(client);

        Assert.All(
            SessionsMcpTools.SessionRequestToolNames,
            tool => Assert.DoesNotContain($"\"{tool}\"", body, StringComparison.Ordinal));

        Assert.All(
            SessionsMcpTools.Sessions.ToolNames.Concat(WorkMcpTools.TrackerToolNames),
            tool => Assert.Contains($"\"{tool}\"", body, StringComparison.Ordinal));
    }

    /// <summary>The harness maps the wait route too: the waiting request at once while
    /// the flag is on.</summary>
    [Fact]
    public async Task The_harness_wait_route_hands_out_the_waiting_request()
    {
        var queue = new InMemorySessionRequestStore();
        var request = queue.Add(SessionRequests.ForPlan("+session-dispatch", "JSdotNet/Backlog", @"D:\Repos\Backlog", DateTimeOffset.UtcNow));
        await using var harness = new Harness(queue: queue);
        using var client = harness.CreateClient();

        using var response = await client.GetAsync(SessionRequestWaitEndpoint.RoutePath, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = JsonNode.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken))!;
        Assert.Equal(request.Id.ToString("D"), body["id"]!.GetValue<string>());
        Assert.Equal("/backlog-desktop:execute-plan +session-dispatch branch", body["brief"]!.GetValue<string>());
    }

    /// <summary>The harness's wait route records dispatcher contact where its Tasks pane
    /// reads it: the port the queue button asks hears the call (local ADR 0094 §4).</summary>
    [Fact]
    public async Task The_harness_wait_route_is_heard_by_the_entry_queue_port()
    {
        var queue = new InMemorySessionRequestStore();
        queue.Add(SessionRequests.ForPlan("+session-dispatch", "JSdotNet/Backlog", @"D:\Repos\Backlog", DateTimeOffset.UtcNow));
        await using var harness = new Harness(queue: queue);
        using var client = harness.CreateClient();
        var port = harness.Services.GetRequiredService<IEntrySessionRequests>();

        Assert.Null(port.DispatcherContact.LastHeardAt);

        using var response = await client.GetAsync(SessionRequestWaitEndpoint.RoutePath, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.NotNull(port.DispatcherContact.LastHeardAt);
    }

    /// <summary>A wait naming its session in <c>sessionId</c> counts as that loop session's
    /// check-in (local ADR 0094 §12): the time moves, and nothing else does.</summary>
    [Fact]
    public async Task The_harness_wait_route_moves_the_check_in_of_the_session_it_names()
    {
        var loops = new InMemoryLoopRegister();
        var checkedIn = DateTimeOffset.UtcNow - TimeSpan.FromHours(1);
        var checkIn = LoopSessions.CheckIn("manager-session", LoopKind.Dispatcher, LoopActivity.Holding, 5, new LoopHeldWork(1, 0, 2, 0), checkedIn);
        await loops.CheckInAsync(checkIn, TestContext.Current.CancellationToken);
        var queue = new InMemorySessionRequestStore();
        queue.Add(SessionRequests.ForPlan("+session-dispatch", "JSdotNet/Backlog", @"D:\Repos\Backlog", DateTimeOffset.UtcNow));
        await using var harness = new Harness(queue: queue, loops: loops);
        using var client = harness.CreateClient();

        using var response = await client.GetAsync($"{SessionRequestWaitEndpoint.RoutePath}?sessionId=manager-session", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var stored = await loops.GetAsync("manager-session", TestContext.Current.CancellationToken);
        Assert.NotNull(stored);
        Assert.True(stored.CheckIn.At > checkedIn, $"The check-in stayed at {stored.CheckIn.At}.");
        Assert.Equal(checkIn with { At = stored.CheckIn.At, ReportedAt = checkedIn }, stored.CheckIn);
    }

    /// <summary>404 while <c>session-requests</c> is off, without asking the queue.</summary>
    [Fact]
    public async Task The_harness_wait_route_is_not_found_while_session_requests_is_off()
    {
        var queue = new InMemorySessionRequestStore();
        await using var harness = new Harness(sessionRequests: false, queue: queue);
        using var client = harness.CreateClient();

        using var response = await client.GetAsync(SessionRequestWaitEndpoint.RoutePath, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(0, queue.NextCalls);
    }

    /// <summary>And behind the harness's loopback Origin check, as <c>/mcp</c> is.</summary>
    [Fact]
    public async Task The_harness_wait_route_refuses_a_cross_origin_call()
    {
        var queue = new InMemorySessionRequestStore();
        await using var harness = new Harness(queue: queue);
        using var client = harness.CreateClient();

        using var request = new HttpRequestMessage(HttpMethod.Get, SessionRequestWaitEndpoint.RoutePath);
        request.Headers.Add("Origin", "https://evil.example");

        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(0, queue.NextCalls);
    }

    /// <summary>The scheduled run report tool is listed while <c>sessions</c> is on and
    /// absent while it is off (local ADR 0094 §14).</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_schedule_report_tool_follows_the_sessions_flag(bool sessions)
    {
        await using var harness = new Harness(sessions: sessions);
        using var client = harness.CreateClient();

        var body = await ListToolsAsync(client);

        Assert.Equal(sessions, body.Contains($"\"{SessionsMcpTools.Schedules.ToolNames.Single()}\"", StringComparison.Ordinal));
        Assert.All(WorkMcpTools.TrackerToolNames, tool => Assert.Contains($"\"{tool}\"", body, StringComparison.Ordinal));
    }

    /// <summary>The harness maps the report route too, recording a report while
    /// <c>sessions</c> is on.</summary>
    [Fact]
    public async Task The_harness_report_route_records_a_report()
    {
        var register = new InMemoryScheduleRegister();
        await using var harness = new Harness(schedules: register);
        using var client = harness.CreateClient();

        using var content = new StringContent(
            """{"scheduleId":"weekly-update","sessionId":"run-1","event":"started","cron":"30 5 * * 3"}""",
            System.Text.Encoding.UTF8,
            "application/json");
        using var response = await client.PostAsync(ScheduleRunReportEndpoint.RoutePath, content, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = JsonNode.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken))!;
        Assert.Equal("no-summary-yet", body["state"]!.GetValue<string>());
        Assert.Equal(1, register.Recorded);
    }

    /// <summary>404 while <c>sessions</c> is off, recording nothing.</summary>
    [Fact]
    public async Task The_harness_report_route_is_not_found_while_sessions_is_off()
    {
        var register = new InMemoryScheduleRegister();
        await using var harness = new Harness(sessions: false, schedules: register);
        using var client = harness.CreateClient();

        using var content = new StringContent("""{"scheduleId":"s","sessionId":"r","event":"started"}""", System.Text.Encoding.UTF8, "application/json");
        using var response = await client.PostAsync(ScheduleRunReportEndpoint.RoutePath, content, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(0, register.Recorded);
    }

    [Fact]
    public async Task The_flag_is_off()
    {
        // Given the sessions flag is off
        var register = new InMemoryScheduleRegister();
        await using var harness = new Harness(sessions: false, schedules: register);
        using var client = harness.CreateClient();

        // When a scheduled run's hook reports its start
        using var content = new StringContent(
            """{"scheduleId":"weekly-update","sessionId":"run-1","event":"started","cron":"30 5 * * 3"}""",
            System.Text.Encoding.UTF8,
            "application/json");
        using var response = await client.PostAsync(ScheduleRunReportEndpoint.RoutePath, content, TestContext.Current.CancellationToken);

        // Then the report tool is not on the MCP endpoint
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.DoesNotContain($"\"{SessionsMcpTools.Schedules.ToolNames.Single()}\"", await ListToolsAsync(client), StringComparison.Ordinal);
        // And nothing is recorded
        Assert.Equal(0, register.Recorded);
    }

    /// <summary>And behind the harness's loopback Origin check, as <c>/mcp</c> is.</summary>
    [Fact]
    public async Task The_harness_report_route_refuses_a_cross_origin_call()
    {
        var register = new InMemoryScheduleRegister();
        await using var harness = new Harness(schedules: register);
        using var client = harness.CreateClient();

        using var request = new HttpRequestMessage(HttpMethod.Post, ScheduleRunReportEndpoint.RoutePath)
        {
            Content = new StringContent("""{"scheduleId":"s","sessionId":"r","event":"started"}""", System.Text.Encoding.UTF8, "application/json"),
        };
        request.Headers.Add("Origin", "https://evil.example");

        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(0, register.Recorded);
    }

    /// <summary>The harness serves the question hook script beside <c>/mcp</c>, byte for
    /// byte what the app embeds and installs (local ADR 0094 §10).</summary>
    [Fact]
    public async Task The_harness_serves_the_question_hook_script_as_embedded()
    {
        await using var harness = new Harness();
        using var client = harness.CreateClient();

        using var response = await client.GetAsync(AskBacklogHook.RoutePath, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/javascript", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(
            AskBacklogHook.Bytes.ToArray(),
            await response.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken));
    }

    /// <summary>And behind the same loopback Origin check.</summary>
    [Fact]
    public async Task The_harness_hook_script_route_refuses_a_cross_origin_call()
    {
        await using var harness = new Harness();
        using var client = harness.CreateClient();

        using var request = new HttpRequestMessage(HttpMethod.Get, AskBacklogHook.RoutePath);
        request.Headers.Add("Origin", "https://evil.example");

        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    /// <summary>
    /// <c>start_run</c> with its stages sent as the JSON text of the list, as an
    /// execute-plan worker sent them: the run starts, with the stages the text
    /// encodes. Over the real endpoint, because what decides this is the order of
    /// the host's filters and the SDK's binding, and neither is visible below it.
    /// </summary>
    [Fact]
    public async Task Start_run_takes_its_stages_as_a_JSON_encoded_string()
    {
        var surface = new RecordingSurface();
        await using var harness = new Harness(surface: surface);
        using var client = harness.CreateClient();

        var body = await CallToolAsync(client, DeliverySurfaceOperations.StartRun, new
        {
            worktree = @"D:\Repos\Backlog\.claude\worktrees\example",
            skillId = "flow-code",
            title = "Stages as a string",
            stages = """["Update Base","Scope","Implement"]""",
            // Not a start_run parameter: the worker sent it, and it is ignored.
            resume = "false"
        });

        Assert.DoesNotContain("\"isError\":true", body, StringComparison.Ordinal);
        Assert.Contains("run-1", body, StringComparison.Ordinal);
        Assert.Equal(["Update Base", "Scope", "Implement"], surface.Stages);
    }

    /// <summary>
    /// <c>start_run</c> with no worktree is refused naming the worktree, rather than
    /// with "An error occurred invoking 'start_run'." — which is all the SDK says
    /// about a binding failure, and all that worker was told.
    /// </summary>
    [Fact]
    public async Task Start_run_without_a_worktree_is_refused_naming_it()
    {
        var surface = new RecordingSurface();
        await using var harness = new Harness(surface: surface);
        using var client = harness.CreateClient();

        var body = await CallToolAsync(client, DeliverySurfaceOperations.StartRun, new
        {
            skillId = "flow-code",
            title = "No worktree",
            stages = new[] { "Scope" }
        });

        Assert.Contains("\"isError\":true", body, StringComparison.Ordinal);
        Assert.Contains("start_run needs worktree", body, StringComparison.Ordinal);
        Assert.Null(surface.Stages);
    }

    /// <summary>
    /// A delivery-run rule's refusal reaches the client as the text it always did: the
    /// published edge keeps what it published, byte for byte, whether the port throws the
    /// refusal or returns it (local ADR 0079 §3).
    /// </summary>
    [Theory]
    [InlineData("start_run")]
    [InlineData("update_stage")]
    [InlineData("finish_run")]
    public async Task A_delivery_run_rule_refusal_reaches_the_client_as_it_always_did(string tool)
    {
        await using var harness = new Harness(surface: new RefusingSurface());
        using var client = harness.CreateClient();

        object arguments = tool switch
        {
            "start_run" => new { worktree = @"D:\Repos\Backlog", skillId = "flow-code", title = "Run", stages = new[] { "Scope" }, trigger = "cron" },
            "update_stage" => new { worktree = @"D:\Repos\Backlog", runId = "run-1", stageIndex = 4, status = "done" },
            _ => new { worktree = @"D:\Repos\Backlog", runId = "run-1", status = "completed" },
        };

        var body = await CallToolAsync(client, tool, arguments);

        var data = body.Split('\n').Single(line => line.StartsWith("data: ", StringComparison.Ordinal))["data: ".Length..];
        var result = JsonNode.Parse(data)!["result"]!;
        Assert.True((bool)result["isError"]!);
        Assert.Equal($"An error occurred invoking '{tool}'.", (string)result["content"]![0]!["text"]!);
    }

    /// <summary>
    /// The feature gate answers before the arguments are read: a switched-off
    /// <c>start_run</c> is an unknown tool, not one asking for its worktree — which
    /// would describe a tool the gate exists to deny.
    /// </summary>
    [Fact]
    public async Task A_switched_off_start_run_is_unknown_before_its_arguments_are_read()
    {
        await using var harness = new Harness(sessions: false, surface: new RecordingSurface());
        using var client = harness.CreateClient();

        var body = await CallToolAsync(client, DeliverySurfaceOperations.StartRun, new { skillId = "flow-code" });

        Assert.Contains("Unknown tool", body, StringComparison.Ordinal);
        Assert.DoesNotContain("needs worktree", body, StringComparison.Ordinal);
    }

    /// <summary>
    /// <c>events/requirements.md#requirement-the-mcp-tool-is-withdrawn-while-the-area-is-off</c>,
    /// through the harness's own pipeline: with <c>events</c> off, <c>tools/list</c> does not
    /// name <c>add_knowledge_event</c> while the same harness with the area on does, and
    /// the tracker's tools are still listed — so the tool is missing because the switch
    /// says so, not because nothing was published.
    /// </summary>
    [Fact]
    public async Task Tool_withdrawn()
    {
        // Given a harness with the events area on, which lists the tool, and one with it off
        await using (var on = new Harness(events: true))
        {
            using var onClient = on.CreateClient();
            Assert.Contains($"\"{AddKnowledgeEvent}\"", await ListToolsAsync(onClient), StringComparison.Ordinal);
        }

        await using var harness = new Harness(events: false);
        using var client = harness.CreateClient();

        // When a client lists the tools with the area off
        var body = await ListToolsAsync(client);

        // Then the events tool is missing and the tracker's tools are all there
        Assert.DoesNotContain($"\"{AddKnowledgeEvent}\"", body, StringComparison.Ordinal);
        Assert.All(
            WorkMcpTools.TrackerToolNames,
            tool => Assert.Contains($"\"{tool}\"", body, StringComparison.Ordinal));
    }

    /// <summary>And the other half: a client that cached a list taken while the area was
    /// on calls the tool and is answered as for a name the server never published.</summary>
    [Fact]
    public async Task A_call_to_the_withdrawn_tool()
    {
        // Given the events area off
        await using var harness = new Harness(events: false);
        using var client = harness.CreateClient();

        // When a client calls the events tool anyway
        var body = await CallToolAsync(client, AddKnowledgeEvent, new { title = "Techorama", start = "2027-05-12" });

        // Then it is answered with an error for an unknown tool
        // The body is one server-sent event whose JSON escapes the quotes, so the
        // answer is read out of it rather than searched for in the raw text.
        var data = body.Split('\n').Single(line => line.StartsWith("data: ", StringComparison.Ordinal))["data: ".Length..];
        var result = JsonNode.Parse(data)!["result"]!;
        Assert.True((bool)result["isError"]!);
        Assert.EndsWith($"Unknown tool: '{AddKnowledgeEvent}'", (string)result["content"]![0]!["text"]!, StringComparison.Ordinal);
    }

    /// <summary>The Events MCP tool's name, spelled out as a caller sends it on the wire.</summary>
    private const string AddKnowledgeEvent = "add_knowledge_event";

    /// <summary>
    /// <c>open_window</c> is behind no flag (local ADR 0098 §10): listed with an area
    /// switched off, and answered end to end through the SDK and both filters. In
    /// the harness, <c>desktop</c> says no window was opened and still
    /// carries the <c>backlog://</c> link; an id the catalog does not offer is not
    /// available.
    /// </summary>
    [Fact]
    public async Task Open_window_is_listed_and_answers_in_the_harness()
    {
        await using var harness = new Harness(sessions: false);
        using var client = harness.CreateClient();

        var list = await ListToolsAsync(client);
        Assert.Contains("\"open_window\"", list, StringComparison.Ordinal);

        var desktop = await CallToolAsync(client, "open_window", new { surface = "tasks", target = "desktop", plan = "+shell-pop-out-windows" });
        Assert.Contains("No window was opened for Tasks", desktop, StringComparison.Ordinal);
        Assert.Contains("backlog://window/tasks?plan=shell-pop-out-windows", desktop, StringComparison.Ordinal);

        var proposals = await CallToolAsync(client, "open_window", new { surface = "proposals", target = "web" });
        Assert.Contains("is not available", proposals, StringComparison.Ordinal);
        Assert.Contains("\"isError\":true", proposals, StringComparison.Ordinal);
    }

    /// <summary>
    /// <c>ask</c> names its origin over the real endpoint, where the tool's own tests cannot
    /// reach: the client arrives through the SDK's injected server, never as an argument.
    /// The endpoint is stateless, so a client on the handshake revisions is not named on the
    /// later <c>tools/call</c> — this one said <c>claude-code</c> in its <c>initialize</c> and
    /// the call still carries no client — and the Claude session it names is what makes it
    /// Claude Code.
    /// </summary>
    [Fact]
    public async Task Ask_from_a_claude_session_names_claude_code_as_its_origin()
    {
        var notifications = new RecordingNotifications();
        await using var harness = new Harness(notifications: notifications);
        using var client = harness.CreateClient();

        using var handshake = Initialize("2025-06-18", clientName: "claude-code");
        using var initialized = await client.SendAsync(handshake, TestContext.Current.CancellationToken);
        Assert.True(initialized.IsSuccessStatusCode);
        var session = initialized.Headers.TryGetValues("mcp-session-id", out var ids) ? ids.Single() : null;

        var body = await CallToolAsync(client, "ask", new { title = "Pick a name", choices = new[] { "Signals", "Pulse" }, sessionId = "sess-91" }, session);

        Assert.DoesNotContain("\"isError\":true", body, StringComparison.Ordinal);
        var origin = Assert.Single(notifications.Published).Draft.Origin;
        Assert.NotNull(origin);
        Assert.Equal("MCP ask", origin.Via);
        Assert.Equal("Claude Code", origin.System);
    }

    /// <summary>
    /// A call that answers is recorded once, as succeeded, against the harness's caller
    /// (local ADR 0093 §14). Over the real endpoint, because the record is written by
    /// a filter the SDK runs, in the order the host installed its filters.
    /// </summary>
    [Fact]
    public async Task A_call_that_answers_is_recorded_as_succeeded()
    {
        var audit = new RecordingAuditLog();
        await using var harness = new Harness(audit: audit);
        using var client = harness.CreateClient();

        var body = await CallToolAsync(client, "open_window", new { surface = "tasks", target = "desktop" });

        Assert.DoesNotContain("\"isError\":true", body, StringComparison.Ordinal);
        var call = Assert.Single(audit.Records);
        Assert.Equal("open_window", call.Tool);
        Assert.Equal(McpAudit.HarnessCaller, call.Caller);
        Assert.Equal(McpCallOutcome.Succeeded, call.Outcome);
        Assert.Null(call.TargetId);
        Assert.False(string.IsNullOrWhiteSpace(call.CorrelationId));
        Assert.InRange(call.At, DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddMinutes(1));
    }

    /// <summary>A call's record is stamped from the host's clock (app-defaults ADR 0007),
    /// not the machine's, so a pinned <see cref="TimeProvider"/> is the moment it carries.</summary>
    [Fact]
    public async Task A_call_is_recorded_at_the_moment_the_injected_clock_says()
    {
        var audit = new RecordingAuditLog();
        var at = new DateTimeOffset(2026, 10, 5, 12, 0, 0, TimeSpan.Zero);
        await using var harness = new Harness(audit: audit, time: new FakeTimeProvider(at));
        using var client = harness.CreateClient();

        await CallToolAsync(client, "open_window", new { surface = "tasks", target = "desktop" });

        Assert.Equal(at, Assert.Single(audit.Records).At);
    }

    /// <summary>
    /// A call the server refuses before the tool runs - here a switched-off tool, which the
    /// feature gate answers as unknown - is still recorded, as refused, with the tool name
    /// the caller sent and the id it named.
    /// </summary>
    [Fact]
    public async Task A_refused_call_is_recorded_as_refused()
    {
        var audit = new RecordingAuditLog();
        await using var harness = new Harness(sessions: false, surface: new RecordingSurface(), audit: audit);
        using var client = harness.CreateClient();

        var body = await CallToolAsync(client, DeliverySurfaceOperations.GetRun, new { worktree = @"D:\Repos\example", runId = "run-7" });

        Assert.Contains("Unknown tool", body, StringComparison.Ordinal);
        var call = Assert.Single(audit.Records);
        Assert.Equal(DeliverySurfaceOperations.GetRun, call.Tool);
        Assert.Equal(McpCallOutcome.Refused, call.Outcome);
        Assert.Equal("run-7", call.TargetId);
        Assert.Equal(McpAudit.HarnessCaller, call.Caller);
    }

    /// <summary>A tool that refuses the call itself, with its reason, is recorded as
    /// refused too: the refusal is the server's, whichever filter or tool gave it.</summary>
    [Fact]
    public async Task A_call_the_tool_refuses_is_recorded_as_refused()
    {
        var audit = new RecordingAuditLog();
        await using var harness = new Harness(audit: audit);
        using var client = harness.CreateClient();

        var body = await CallToolAsync(client, "open_window", new { surface = "proposals", target = "web" });

        Assert.Contains("is not available", body, StringComparison.Ordinal);
        Assert.Equal(McpCallOutcome.Refused, Assert.Single(audit.Records).Outcome);
    }

    /// <summary>
    /// A refusal is an answer, not a fault (PR #2009): the caller reads it as the
    /// <c>isError</c> answer it always was, the record still says refused, and the host logs
    /// it below Error and never as the unhandled exception the SDK logs for a tool that
    /// throws. Over the real endpoint, because that log line is the SDK's.
    /// </summary>
    [Fact]
    public async Task A_refusal_is_answered_as_an_error_and_logged_below_error()
    {
        var audit = new RecordingAuditLog();
        using var logs = new RecordingLogs();
        await using var harness = new Harness(audit: audit, logs: logs);
        using var client = harness.CreateClient();

        var body = await CallToolAsync(client, "open_window", new { surface = "proposals", target = "web" });

        Assert.Contains("\"isError\":true", body, StringComparison.Ordinal);
        Assert.Contains("window.surface_not_available", body, StringComparison.Ordinal);
        Assert.Equal(McpCallOutcome.Refused, Assert.Single(audit.Records).Outcome);
        // Only what this call logs: the host's background passes log their own lines meanwhile.
        Assert.DoesNotContain(
            logs.Entries,
            entry => entry.Level >= LogLevel.Error
                && (entry.Message.Contains("open_window", StringComparison.Ordinal)
                    || entry.Message.Contains("unhandled exception", StringComparison.Ordinal)));
        Assert.Contains(logs.Entries, entry => entry.Level < LogLevel.Error && entry.Message.Contains("open_window", StringComparison.Ordinal));
    }

    /// <summary>A call that ends in an error with no reason - here an argument the SDK
    /// cannot bind, which it answers only with "An error occurred invoking" - is
    /// recorded as failed, neither as a success nor as a refusal.</summary>
    [Fact]
    public async Task A_call_that_errors_without_a_reason_is_recorded_as_failed()
    {
        var audit = new RecordingAuditLog();
        await using var harness = new Harness(audit: audit);
        using var client = harness.CreateClient();

        var body = await CallToolAsync(client, "read_item", new { });

        Assert.Contains("\"isError\":true", body, StringComparison.Ordinal);
        var call = Assert.Single(audit.Records);
        Assert.Equal("read_item", call.Tool);
        Assert.Equal(McpCallOutcome.Failed, call.Outcome);
    }

    /// <summary>
    /// A write tool runs under its change set (local ADR 0086 §8): actor agent, the harness's
    /// caller, the session the call names, and the correlation id its audit record carries.
    /// Over the real endpoint, because what holds it is the order the host installed its
    /// filters in: the change set's inside the audit's.
    /// </summary>
    [Fact]
    public async Task A_write_runs_under_an_agent_change_set_that_carries_the_audit_record_s_correlation_id()
    {
        var audit = new RecordingAuditLog();
        var notifications = new RecordingNotifications();
        await using var harness = new Harness(notifications: notifications, audit: audit);
        using var client = harness.CreateClient();

        var body = await CallToolAsync(client, "notify", new { title = "Backlog · Journal · Look", sessionId = "sess-61" });

        Assert.DoesNotContain("\"isError\":true", body, StringComparison.Ordinal);
        var changeSet = Assert.Single(notifications.PublishedUnder);
        Assert.NotNull(changeSet);
        Assert.Equal(ChangeActor.Agent, changeSet.Actor);
        Assert.Equal(McpAudit.HarnessCaller, changeSet.Caller);
        Assert.Equal("sess-61", changeSet.SessionId);
        Assert.Equal(Assert.Single(audit.Records).CorrelationId, changeSet.CorrelationId);
        Assert.Equal("notify", changeSet.Label);
    }

    /// <summary>Two writes from one session, back to back, are one change set, which keeps
    /// the first call's correlation id.</summary>
    [Fact]
    public async Task Two_writes_from_one_session_join_one_change_set()
    {
        var audit = new RecordingAuditLog();
        var notifications = new RecordingNotifications();
        await using var harness = new Harness(notifications: notifications, audit: audit);
        using var client = harness.CreateClient();

        await CallToolAsync(client, "notify", new { title = "Backlog · One · Look", sessionId = "sess-62" });
        await CallToolAsync(client, "notify", new { title = "Backlog · Two · Look", sessionId = "sess-62" });

        Assert.Equal(2, notifications.PublishedUnder.Count);
        var first = notifications.PublishedUnder[0]!;
        Assert.Same(first, notifications.PublishedUnder[1]);
        Assert.Equal(audit.Records[0].CorrelationId, first.CorrelationId);
    }

    /// <summary>Keeps every line the host logs, at every level.</summary>
    private sealed class RecordingLogs : ILoggerProvider
    {
        private readonly ConcurrentQueue<(LogLevel Level, string Message)> _entries = new();

        public IReadOnlyCollection<(LogLevel Level, string Message)> Entries => [.. _entries];

        public ILogger CreateLogger(string categoryName) => new Logger(_entries);

        public void Dispose()
        {
        }

        // Differs from RecordingLogger: one per category, all writing into the provider's shared queue.
        private sealed class Logger(ConcurrentQueue<(LogLevel Level, string Message)> entries) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
                entries.Enqueue((logLevel, formatter(state, exception)));
        }
    }

    /// <summary>The audit log in memory, in the order the calls were recorded.</summary>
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
            Task.FromResult<IReadOnlyList<McpAuditRecord>>([.. Records.Reverse().Take(count)]);
    }

    /// <summary>One stateless <c>tools/call</c>, as its body.</summary>
    private static async Task<string> CallToolAsync(HttpClient client, string name, object arguments, string? session = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, BacklogMcpServerRegistration.EndpointPath)
        {
            Content = JsonContent.Create(new
            {
                jsonrpc = "2.0",
                id = 1,
                method = "tools/call",
                @params = new { name, arguments }
            })
        };

        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));

        if (session is not null) request.Headers.Add("mcp-session-id", session);

        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.True(
            response.IsSuccessStatusCode,
            $"{name} answered {(int)response.StatusCode} {response.StatusCode}. Body:\n{body}");

        return body;
    }

    /// <summary>Records the stages <c>start_run</c> reached the port with, and
    /// answers every other operation with nothing much.</summary>
    private sealed class RecordingSurface : IDeliverySurfaceLifecycle
    {
        public IReadOnlyList<string>? Stages { get; private set; }

        public Task<DeliverySurfaceOpened> OpenDashboardAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new DeliverySurfaceOpened(DeliverySurfaceActivation.Available, "Recording."));

        public Task<Result<DeliveryRunStarted>> StartRunAsync(
            string worktree,
            string skillId,
            string title,
            IReadOnlyList<string> stages,
            string? changeKind = null,
            string? sessionId = null,
            string? trigger = null,
            string? schedule = null,
            string? repository = null,
            CancellationToken cancellationToken = default)
        {
            Stages = stages;
            return Task.FromResult<Result<DeliveryRunStarted>>(new DeliveryRunStarted("run-1", Resumed: false, SessionTitle: title));
        }

        public Task RecordPromptAsync(string worktree, string runId, string prompt, string? kind = null, string? label = null, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public Task SetRunContextAsync(string worktree, string runId, string? changeKind = null, string? approval = null, string? approvalNote = null, string? model = null, JsonObject? runContext = null, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public Task<Result<DeliveryStageUpdated>> UpdateStageAsync(
            string worktree,
            string runId,
            int stageIndex,
            string status,
            string? output = null,
            IReadOnlyList<DeliveryStageLink>? links = null,
            IReadOnlyList<DeliveryScenario>? scenarios = null,
            DeliveryMonitoring? monitoring = null,
            JsonObject? execution = null,
            IReadOnlyList<DeliveryScenarioEvidence>? evidence = null,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<Result<DeliveryStageUpdated>>(new DeliveryStageUpdated(runId, stageIndex, status, DoneCount: 0, SessionTitle: null));

        public Task<Result> FinishRunAsync(string worktree, string runId, string status, string? summary = null, IReadOnlyList<DeliverySyncUnitVerdict>? verdicts = null, JsonObject? quality = null, CancellationToken cancellationToken = default) =>
            Task.FromResult(Result.Success());

        public Task<IReadOnlyList<DeliveryRun>> ListRunsAsync(string worktree, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<DeliveryRun>>([]);

        public Task<DeliveryRun?> GetRunAsync(string worktree, string runId, CancellationToken cancellationToken = default) =>
            Task.FromResult<DeliveryRun?>(null);

        public IDeliveryRunWatch GetRunWatch(string worktree, string runId) => throw new NotSupportedException();

        public Task<bool> AskHeldValidationAsync(string worktree, string runId, CancellationToken cancellationToken = default) => Task.FromResult(true);
    }

    /// <summary>Refuses each delivery-run rule's call as the lifecycle does, with the rule's
    /// own code and message: an unknown trigger, a stage outside the list, a status a run
    /// cannot finish on.</summary>
    private sealed class RefusingSurface : IDeliverySurfaceLifecycle
    {
        public Task<DeliverySurfaceOpened> OpenDashboardAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new DeliverySurfaceOpened(DeliverySurfaceActivation.Available, "Refusing."));

        public Task<Result<DeliveryRunStarted>> StartRunAsync(
            string worktree,
            string skillId,
            string title,
            IReadOnlyList<string> stages,
            string? changeKind = null,
            string? sessionId = null,
            string? trigger = null,
            string? schedule = null,
            string? repository = null,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<Result<DeliveryRunStarted>>(Error.Validation(
                "sessions.delivery-run-recording.an-unknown-trigger-is-refused",
                $"'{trigger}' is not a trigger. Use one of: attended, scheduled."));

        public Task RecordPromptAsync(string worktree, string runId, string prompt, string? kind = null, string? label = null, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public Task SetRunContextAsync(string worktree, string runId, string? changeKind = null, string? approval = null, string? approvalNote = null, string? model = null, JsonObject? runContext = null, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public Task<Result<DeliveryStageUpdated>> UpdateStageAsync(
            string worktree,
            string runId,
            int stageIndex,
            string status,
            string? output = null,
            IReadOnlyList<DeliveryStageLink>? links = null,
            IReadOnlyList<DeliveryScenario>? scenarios = null,
            DeliveryMonitoring? monitoring = null,
            JsonObject? execution = null,
            IReadOnlyList<DeliveryScenarioEvidence>? evidence = null,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<Result<DeliveryStageUpdated>>(Error.Validation(
                "sessions.delivery-run-recording.a-stage-outside-the-list-is-refused",
                $"Run '{runId}' has 1 stage(s); there is no stage {stageIndex}."));

        public Task<Result> FinishRunAsync(string worktree, string runId, string status, string? summary = null, IReadOnlyList<DeliverySyncUnitVerdict>? verdicts = null, JsonObject? quality = null, CancellationToken cancellationToken = default) =>
            Task.FromResult(Result.Failure(Error.Validation(
                "sessions.delivery-run-recording.one-status-vocabulary",
                $"'{status}' is not a status a run can finish on. Use one of: done, blocked, parked, cancelled.")));

        public Task<IReadOnlyList<DeliveryRun>> ListRunsAsync(string worktree, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<DeliveryRun>>([]);

        public Task<DeliveryRun?> GetRunAsync(string worktree, string runId, CancellationToken cancellationToken = default) =>
            Task.FromResult<DeliveryRun?>(null);

        public IDeliveryRunWatch GetRunWatch(string worktree, string runId) => throw new NotSupportedException();

        public Task<bool> AskHeldValidationAsync(string worktree, string runId, CancellationToken cancellationToken = default) => Task.FromResult(true);
    }

    /// <summary>A stateless <c>tools/list</c>, as its body. The transport this
    /// harness maps is stateless, so there is no session to establish
    /// first.</summary>
    private static async Task<string> ListToolsAsync(HttpClient client)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, BacklogMcpServerRegistration.EndpointPath)
        {
            Content = JsonContent.Create(new { jsonrpc = "2.0", id = 1, method = "tools/list" })
        };

        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));

        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.True(
            response.IsSuccessStatusCode,
            $"tools/list answered {(int)response.StatusCode} {response.StatusCode}. Body:\n{body}");

        return body;
    }

    /// <summary>One <c>tools/call</c> on an established session, as its body.
    /// <c>list_sessions</c> with a repository nobody has registered: a refusal the
    /// tool composes itself, which is only reachable if the tool was constructed
    /// and run.</summary>
    private static async Task<string> CallAsync(HttpClient client, string? session, int id)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, BacklogMcpServerRegistration.EndpointPath)
        {
            Content = JsonContent.Create(new
            {
                jsonrpc = "2.0",
                id,
                method = "tools/call",
                @params = new
                {
                    name = SessionsMcpTools.Sessions.ToolNames.Single(),
                    arguments = new { repository = "JSdotNet/NoSuchRepositoryInThisTest" }
                }
            })
        };

        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));

        if (session is not null) request.Headers.Add("mcp-session-id", session);

        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.True(
            response.IsSuccessStatusCode,
            $"Call {id} on session '{session ?? "(stateless)"}' answered {(int)response.StatusCode} "
            + $"{response.StatusCode}. Body:\n{body}");

        return body;
    }

    /// <summary>The <c>initialized</c> notification. It carries no id, so the
    /// server answers 202 and nothing else.</summary>
    private static HttpRequestMessage Notification(string? session, string method)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, BacklogMcpServerRegistration.EndpointPath)
        {
            Content = JsonContent.Create(new { jsonrpc = "2.0", method })
        };

        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));

        if (session is not null) request.Headers.Add("mcp-session-id", session);

        return request;
    }

    /// <summary>
    /// A switched-off group is absent from <c>tools/list</c> rather than present
    /// and refusing. The gate above is the whole server; this is the per-group
    /// one, and it is the half that has to be read per request — a client holding
    /// a list from before a flip will still call what it was told about.
    /// </summary>
    [Fact]
    public void The_exposure_predicate_hides_a_group_whose_feature_is_off()
    {
        var everythingOff = new AllOff();

        // Every gated group: open_window has no flag (local ADR 0098 §10) and stays.
        Assert.All(
            BacklogMcpTools.Groups.Where(group => group.FeatureKey is not null),
            group => Assert.All(
                group.ToolNames,
                name => Assert.False(BacklogMcpTools.IsExposed(name, everythingOff))));
    }

    /// <summary>Every key off, so the list-tools filter has nothing left to
    /// show.</summary>
    private sealed class AllOff : IAppFeatureSettings
    {
        public event Action? Changed;

        public AppFeatureSettings Current { get; } = new();

        public string SettingsPath => "(replaced for this test)";

        public bool IsEnabled(string key) => false;

        public string? SetEnabled(string key, bool enabled)
        {
            Changed?.Invoke();
            return null;
        }
    }
}
