extern alias DesktopHarness;
extern alias MobileHarness;

using Backlog.Modules.Devbook.FileSystem;
using Backlog.Modules.Events.Storage;
using Backlog.Modules.Work.Contracts.Plans.DataTransferObjects;
using Backlog.Modules.Work.Contracts.Plans.Services;
using Backlog.Modules.Work.FileSystem;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.HostComposition.UnitTests;

/// <summary>
/// Each browser harness, started the way the AppHost starts it.
/// <para>
/// The assertion is that the host comes up at all. That sounds like nothing to
/// assert until it fails: a service registered for every caller but
/// constructable only in some of them takes the host down inside
/// <c>WebApplicationBuilder.Build()</c>, before a request, a page or a log line —
/// the mobile harness died with exit code -532462766 and a green build and a
/// green unit suite either side of it. Provider validation is what says so, and
/// only a real host turns it on.
/// </para>
/// <para>
/// <see cref="WebApplicationFactory{TEntryPoint}"/> rather than a service
/// collection assembled here, because a collection assembled here is a copy of
/// the host's composition and a copy is what drifts. These run the harness's own
/// <c>Program</c>.
/// </para>
/// </summary>
public class WebHarnessHostTests
{
    /// <summary>
    /// Development on purpose, and it is the whole point of these tests: the
    /// generic host only turns <see cref="ServiceProviderOptions.ValidateOnBuild"/>
    /// and <c>ValidateScopes</c> on in Development, and that validation is what
    /// turns an unsatisfiable registration into a startup failure. Every AppHost
    /// run of these harnesses is a Development run, so this is also what they
    /// actually do. Over a workspace of the test's own: see
    /// <see cref="IsolatedHarnessFactory{TEntryPoint}"/>.
    /// </summary>
    private sealed class Harness<TEntryPoint> : IsolatedHarnessFactory<TEntryPoint>
        where TEntryPoint : class;

    /// <summary>The desktop harness with its own agent profile readers, for the test that asks
    /// where they are registered from. Resolve them only; reading scans this machine's
    /// transcripts.</summary>
    private sealed class ProfileReadingHarness : IsolatedHarnessFactory<DesktopHarness::Program>
    {
        protected override bool ReplacesProfileReaders => false;
    }

    /// <summary>
    /// The desktop harness, which has an <c>ITaskRepository</c> and opts into
    /// task replication. Resolving the session is the second half of the
    /// assertion: a host that opted in and left out its sync-state store would
    /// build and then hide the sync section at runtime, which is the quiet
    /// failure the loud one used to mask.
    /// </summary>
    [Fact]
    public void The_desktop_harness_host_starts()
    {
        using var harness = new Harness<DesktopHarness::Program>();

        using var scope = harness.Services.CreateScope();

        Assert.NotNull(scope.ServiceProvider.GetRequiredService<Backlog.Modules.Sync.Adapters.TaskSyncSession>());
    }

    /// <summary>
    /// And the background loop is constructable in it, which is a second thing
    /// from the session being constructable: the worker takes the sync-state
    /// store directly, so a harness that composed a session but no store would
    /// pass the assertion above and fail here.
    /// <para>
    /// That the harness's own <c>Program</c> asks for it after <c>Build()</c> is
    /// checked by <c>TaskSyncClientRegistrationTests</c> rather than here. A
    /// resolve in this test would satisfy itself: it would construct the very
    /// singleton whose absence it is meant to detect.
    /// </para>
    /// </summary>
    [Fact]
    public void The_desktop_harness_can_compose_the_background_sync_loop()
    {
        using var harness = new Harness<DesktopHarness::Program>();

        using var scope = harness.Services.CreateScope();

        Assert.NotNull(scope.ServiceProvider.GetRequiredService<Backlog.Modules.Sync.Adapters.TaskSyncWorker>());
    }

    /// <summary>
    /// The session is resolvable from the <em>root</em> provider, which is where
    /// the background loop actually asks for it — outside any scope. The session
    /// now takes the Inbox's intake and outbox, and in Development the provider
    /// validates scopes: a scoped registration on either would not fail
    /// <c>Build()</c> (a transient may take a scoped dependency) and would not
    /// fail the scoped resolve above, but it would throw here, and the loop
    /// reads that throw as "this host does not replicate". Captures would then
    /// stop arriving with nothing on screen to say so.
    /// </summary>
    [Fact]
    public void The_desktop_harness_composes_the_sync_session_where_the_loop_resolves_it()
    {
        using var harness = new Harness<DesktopHarness::Program>();

        Assert.NotNull(harness.Services.GetRequiredService<Backlog.Modules.Sync.Adapters.TaskSyncSession>());
        Assert.NotNull(harness.Services.GetRequiredService<Backlog.Modules.Inbox.Contracts.Services.IInboxIntake>());
        Assert.NotNull(harness.Services.GetRequiredService<Backlog.Modules.Inbox.Contracts.Services.IInboxCaptureOutbox>());
    }

    /// <summary>
    /// The delivery surface is constructable, and so is the shell activator it asks
    /// for.
    /// <para>
    /// Worth its own resolve for a reason <c>ValidateOnBuild</c> does not cover: the
    /// port is registered through a factory, which provider validation cannot look
    /// inside, and <em>nothing in the application resolves it</em> — no pane injects
    /// it and no worker asks for it, because its only caller is a tool surface that
    /// is not built yet. A registration that could not be satisfied would therefore
    /// sit there silently through every start of both hosts, and surface as a failure
    /// on the first call a session ever made.
    /// </para>
    /// </summary>
    [Fact]
    public void The_desktop_harness_composes_the_delivery_surface()
    {
        using var harness = new Harness<DesktopHarness::Program>();

        Assert.NotNull(harness.Services.GetRequiredService<Backlog.Modules.Sessions.Contracts.IDeliverySurfaceLifecycle>());

        // And the shell's half of open_dashboard, which the surface takes optionally:
        // this host has a window, so it is here. A host without one composes the
        // surface alone and answers that there is nothing to bring forward.
        Assert.NotNull(harness.Services.GetRequiredService<Backlog.Modules.Sessions.Contracts.ISessionsSurfaceActivator>());

        // The same instance behind both registrations. The shell attaches to the
        // concrete type and the surface asks for the port, and two objects here
        // would mean a window attaching to one registry while open_dashboard asked
        // the other — which looks exactly like no window being open.
        Assert.Same(
            harness.Services.GetRequiredService<Backlog.Desktop.UI.Shell.SessionsSurfaceActivator>(),
            harness.Services.GetRequiredService<Backlog.Modules.Sessions.Contracts.ISessionsSurfaceActivator>());
    }

    /// <summary>
    /// The desktop harness forwards the same two ports the MAUI head does: Sync's
    /// GitHub settings replication over Repositories' Sync/ folder, and the devbook
    /// database refresher as the one the Devbook panes use. See
    /// <see cref="ForwardedPorts"/>.
    /// </summary>
    [Fact]
    public void The_desktop_harness_composes_the_github_settings_replication_and_forwards_the_devbook_refresher()
    {
        using var harness = new Harness<DesktopHarness::Program>();

        ForwardedPorts.AssertComposed(harness.Services);
    }

    /// <summary>
    /// The phone's harness composes Sync's client but neither GitHub nor the
    /// repository registry, so it has no answer to the GitHub settings replication
    /// port: the sync session skips both documents, as on the phone itself.
    /// </summary>
    [Fact]
    public void The_mobile_harness_answers_no_github_settings_replication()
    {
        using var harness = new Harness<MobileHarness::Program>();

        Assert.Null(harness.Services.GetService<Backlog.Modules.Sync.Contracts.Services.IGitHubSettingsReplication>());
    }

    /// <summary>
    /// Every service the harness's inline Devbook block used to register still resolves,
    /// with scopes validated, now that <c>AddDevbookModule</c> registers them through the
    /// shared composition — and the two choices that were this harness's own survive the
    /// move. The domain store is one per circuit, so two visitors never share a reader's
    /// state; and the Devbook offers sit over a launcher that
    /// says it cannot start a CLI here rather than starting one.
    /// </summary>
    [Fact]
    public async Task The_desktop_harness_resolves_every_devbook_service_with_its_own_lifetimes_and_launcher()
    {
        using var harness = new Harness<DesktopHarness::Program>();
        using var first = harness.Services.CreateScope();
        using var second = harness.Services.CreateScope();

        foreach (var service in DevbookModuleServices.All)
        {
            Assert.NotNull(first.ServiceProvider.GetRequiredService(service));
        }

        Assert.NotSame(
            first.ServiceProvider.GetRequiredService<Backlog.Desktop.UI.Devbook.DomainDevbookStore>(),
            second.ServiceProvider.GetRequiredService<Backlog.Desktop.UI.Devbook.DomainDevbookStore>());

        Assert.IsType<Backlog.Infrastructure.Copilot.UnavailableCopilotCliLauncher>(
            harness.Services.GetRequiredService<Backlog.Infrastructure.Copilot.ICopilotCliLauncher>());

        var copilot = harness.Services.GetRequiredService<Backlog.Desktop.UI.Devbook.DevbookCopilotCli>();
        var item = new Backlog.Desktop.UI.Devbook.DevbookActionItem(
            "Decision", "adr", ".arc42/adr/0001-decision.md", new Dictionary<string, string>(), Summary: null);

        await Assert.ThrowsAsync<Backlog.Infrastructure.Copilot.CopilotCliException>(
            () => copilot.StartAsync(item, workingDirectory: null, TestContext.Current.CancellationToken));
    }

    /// <summary>
    /// The GitHub token route asks <see cref="IHttpClientFactory"/> for its client,
    /// by name, on every send — not once, when the singleton transport is built,
    /// which would hold one client for the life of the process where the
    /// factory's handler rotation never reaches it.
    /// <para>
    /// The factory is swapped for one that writes down what it was asked for, and
    /// the credential resolver for one that binds every path to an account, so
    /// the call leaves over the token route without a <c>gh</c> CLI or a
    /// configured token. The transport is built by the harness's own registration,
    /// taken before <see cref="GitHubIsolation"/> replaces it; nothing here restates it.
    /// </para>
    /// </summary>
    [Fact]
    public async Task The_desktop_harness_github_transport_asks_the_factory_for_a_client_on_send()
    {
        var factory = new RecordingHttpClientFactory();
        using var harness = new RecordedGitHubHarness(factory);

        var transport = harness.BuildOwnTransport();

        Assert.DoesNotContain(Backlog.Infrastructure.GitHub.TokenTransport.HttpClientName, factory.Names);

        await transport.SendAsync(HttpMethod.Get, "repos/octo/demo", cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(1, factory.Names.Count(name => name == Backlog.Infrastructure.GitHub.TokenTransport.HttpClientName));
        Assert.Equal(1, factory.Handler.RequestCount);
    }

    /// <summary>The desktop harness over a recording client factory, keeping the transport
    /// registration the harness made; the host itself resolves the isolated one.</summary>
    private sealed class RecordedGitHubHarness(IHttpClientFactory factory) : IsolatedHarnessFactory<DesktopHarness::Program>
    {
        private ServiceDescriptor? _own;

        public Backlog.Infrastructure.GitHub.ResolvingGitHubTransport BuildOwnTransport()
        {
            var services = Services;

            Assert.NotNull(_own?.ImplementationFactory);
            return Assert.IsType<Backlog.Infrastructure.GitHub.ResolvingGitHubTransport>(_own.ImplementationFactory(services));
        }

        protected override void ConfigureHarness(IWebHostBuilder builder) =>
            builder.ConfigureTestServices(services =>
            {
                _own = services.Single(descriptor => descriptor.ServiceType == typeof(Backlog.Infrastructure.GitHub.ResolvingGitHubTransport));

                services.AddSingleton(factory);
                services.AddSingleton<Backlog.Infrastructure.GitHub.IGitHubCredentialResolver>(new BoundCredentialResolver());
            });
    }

    private sealed class RecordingHttpClientFactory : IHttpClientFactory
    {
        private readonly System.Collections.Concurrent.ConcurrentQueue<string> _names = new();

        public IReadOnlyCollection<string> Names => _names;

        public AnsweringHandler Handler { get; } = new();

        public HttpClient CreateClient(string name)
        {
            _names.Enqueue(name);
            return new HttpClient(Handler, disposeHandler: false);
        }
    }

    /// <summary>Answers every request with an empty JSON object, so nothing leaves
    /// the test.</summary>
    private sealed class AnsweringHandler : HttpMessageHandler
    {
        private int _count;

        public int RequestCount => _count;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _count);
            return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = new StringContent("{}", System.Text.Encoding.UTF8, "application/json")
            });
        }
    }

    /// <summary>Every path is bound to an account, which is the route that always
    /// goes out over HTTP rather than the <c>gh</c> CLI.</summary>
    private sealed class BoundCredentialResolver : Backlog.Infrastructure.GitHub.IGitHubCredentialResolver
    {
        public bool HasAnyCredential => true;

        public Task<Backlog.Infrastructure.GitHub.GitHubCredential?> ResolveAsync(string? path, CancellationToken cancellationToken = default) =>
            Task.FromResult<Backlog.Infrastructure.GitHub.GitHubCredential?>(
                new Backlog.Infrastructure.GitHub.GitHubCredential("ghp_test", null, "octocat"));
    }

    /// <summary>
    /// Every Dashboard port the pane reads is still answered, with the lifetime it
    /// had when one UI-side call registered them all: the provider adapters and Dev
    /// PCs' machine registry once per app. The adapters now come from the infrastructure
    /// they wrap, so this is what says the swap in the composition root left none
    /// of them behind.
    /// </summary>
    [Fact]
    public void The_desktop_harness_answers_every_dashboard_port_with_its_lifetime()
    {
        using var harness = new Harness<DesktopHarness::Program>();

        AssertSingleton<Backlog.Modules.Insights.Contracts.Services.IRepositoryDirectory>(harness.Services);
        AssertSingleton<Backlog.Modules.Sessions.Contracts.IMachineRegistry>(harness.Services);
        Assert.IsType<Backlog.Modules.Sessions.FileSystem.SessionMachineRegistry>(
            harness.Services.GetRequiredService<Backlog.Modules.Sessions.Contracts.IMachineRegistry>());
        AssertSingleton<Backlog.Modules.Insights.Contracts.Services.IActivitySource>(harness.Services);
        AssertSingleton<Backlog.Modules.Insights.Contracts.Services.IActivityBaselineSource>(harness.Services);
        AssertSingleton<Backlog.Modules.Insights.Contracts.Services.IClaudeSpendSource>(harness.Services);
        AssertSingleton<Backlog.Modules.Insights.Contracts.Services.ICopilotSpendSource>(harness.Services);
        AssertSingleton<Backlog.Modules.Insights.Contracts.Services.IHoursWorkedSource>(harness.Services);
        Assert.IsType<Backlog.Modules.Insights.FileSystem.AgentActivityHoursWorkedSource>(
            harness.Services.GetRequiredService<Backlog.Modules.Insights.Contracts.Services.IHoursWorkedSource>());
        AssertSingleton<Backlog.Modules.Insights.Contracts.Services.IDriftIssueSource>(harness.Services);
        AssertSingleton<Backlog.Modules.Insights.Contracts.Services.IDriftUnitSource>(harness.Services);

        // The verdict store is composed here, so the drift part reads the sweeps' verdicts
        // rather than answering that this host keeps none.
        Assert.True(harness.Services.GetRequiredService<Backlog.Modules.Insights.Contracts.Services.IDriftUnitSource>().IsAvailable);

        static void AssertSingleton<TPort>(IServiceProvider services) where TPort : class
        {
            using var one = services.CreateScope();
            using var other = services.CreateScope();
            Assert.Same(
                one.ServiceProvider.GetRequiredService<TPort>(),
                other.ServiceProvider.GetRequiredService<TPort>());
        }
    }

    /// <summary>
    /// Every port the Sessions adapters answer is resolvable, and answered from
    /// <c>Backlog.Modules.Sessions</c>, where its adapters folded (local ADR 0085 §8), rather than from the module's screen
    /// project.
    /// </summary>
    [Fact]
    public void The_desktop_harness_composes_the_sessions_adapters_from_their_adapters_project()
    {
        const string adapter = "Backlog.Modules.Sessions";

        using var harness = new ProfileReadingHarness();

        object[] adapters =
        [
            harness.Services.GetRequiredService<Backlog.Modules.Sessions.Contracts.IAgentSessionSource>(),
            harness.Services.GetRequiredService<Backlog.Modules.Sessions.Contracts.IAgentActivitySource>(),
            harness.Services.GetRequiredService<Backlog.Modules.Sessions.Contracts.IDeliveryRunSource>(),
            harness.Services.GetRequiredService<Backlog.Modules.Sessions.Contracts.IDeliverySurfaceLifecycle>(),
            harness.Services.GetRequiredService<Backlog.Modules.Sessions.Contracts.IDeliveryRunTelemetry>(),
            harness.Services.GetRequiredService<Backlog.Modules.Sessions.Contracts.ISessionRecordKeeper>(),
        ];

        Assert.All(adapters, instance => Assert.Equal(adapter, instance.GetType().Assembly.GetName().Name));
    }

    /// <summary>
    /// Each context that owns subjects answers the notifications startup probe about
    /// them, one probe per subject context, and the places that notice an end are the
    /// ones the hosts resolve: the remark store every caller gets is the watched one,
    /// and the pull request port the Sessions probe asks is composed.
    /// </summary>
    [Fact]
    public void The_desktop_harness_composes_a_subject_probe_for_every_context_that_owns_subjects()
    {
        using var harness = new Harness<DesktopHarness::Program>();

        var probes = harness.Services.GetServices<Backlog.Modules.Notifications.Contracts.INotificationSubjectProbe>().ToList();

        Assert.Equal(["devbook", "sessions", "spec-manager", "sync", "work"], probes.Select(probe => probe.Context).Order(StringComparer.Ordinal));
        Assert.IsType<Backlog.Modules.Devbook.Remarks.RemarkNotificationStore>(
            harness.Services.GetRequiredService<Backlog.Modules.Devbook.Contracts.IDevbookAnnotationStore>());
        Assert.IsType<Backlog.Desktop.UI.PullRequests.PullRequestSubjects>(
            harness.Services.GetRequiredService<Backlog.Modules.Sessions.Contracts.ISessionPullRequestStates>());
        Assert.NotNull(harness.Services.GetRequiredService<Backlog.Modules.Sync.Adapters.PairingSubjects>());
    }

    /// <summary>
    /// The repository alias follower (local ADR 0102 §4) resolves, over one alias-keyed
    /// store per kind of data kept under an alias, and each is the instance the app reads
    /// rather than a second copy beside it: a re-key into a copy would change nothing anyone
    /// sees. The roadmap's store comes from its module, over the plan repository.
    /// </summary>
    [Fact]
    public void The_desktop_harness_composes_the_alias_follower_over_every_alias_keyed_store()
    {
        using var harness = new Harness<DesktopHarness::Program>();
        var services = harness.Services;

        Assert.NotNull(services.GetRequiredService<Backlog.Infrastructure.GitHub.RepositoryAliasFollower>());

        var stores = services.GetServices<Backlog.SharedKernel.IRepositoryAliasKeyedStore>().ToList();

        Assert.Equal(
            [
                "DevbookAnnotationStore",
                "DevbookImportLedger",
                "DevbookSubjectStateStore",
                "DevbookSyncDirectionAliases",
                "PlanningVelocitySettingsStore",
                "RoadmapAliasKeyedStore",
                "ShellNavigationStore",
                "WorkspaceSettingsStore"
            ],
            stores.Select(store => store.GetType().Name).Order(StringComparer.Ordinal));
        Assert.Contains(stores, store => ReferenceEquals(store, services.GetRequiredService<Backlog.Modules.Work.FileSystem.PlanningVelocitySettingsStore>()));
        Assert.Contains(stores, store => ReferenceEquals(store, services.GetRequiredService<Backlog.Modules.Devbook.FileSystem.DevbookSubjectStateStore>()));
        Assert.Contains(stores, store => ReferenceEquals(store, services.GetRequiredService<Backlog.Modules.Devbook.FileSystem.DevbookAnnotationStore>()));
        Assert.Contains(stores, store => ReferenceEquals(store, services.GetRequiredService<Backlog.Infrastructure.FileSystem.ShellNavigationStore>()));
        Assert.Contains(stores, store => ReferenceEquals(store, services.GetRequiredService<Backlog.Modules.Devbook.FileSystem.DevbookImportLedger>()));
        Assert.Contains(stores, store => ReferenceEquals(store, services.GetRequiredService<Backlog.Infrastructure.FileSystem.WorkspaceSettingsStore>()));
        Assert.Same(
            services.GetRequiredService<Backlog.Modules.Devbook.FileSystem.DevbookImportLedger>(),
            services.GetRequiredService<Backlog.Modules.Devbook.Contracts.IDevbookImportLedger>());
    }

    /// <summary>
    /// A validation question about a run whose pull request merged closes while the app runs,
    /// not only at the next start: the harness composes the watch that asks the Sessions
    /// probe about the open questions' runs, one instance for the process.
    /// </summary>
    [Fact]
    public void The_desktop_harness_composes_one_watch_over_the_runs_open_questions_wait_on()
    {
        using var harness = new Harness<DesktopHarness::Program>();

        var watch = harness.Services.GetRequiredService<Backlog.Modules.Sessions.DeliveryRuns.RunSubjectWatch>();

        Assert.Same(watch, harness.Services.GetRequiredService<Backlog.Modules.Sessions.DeliveryRuns.RunSubjectWatch>());
    }

    /// <summary>
    /// Every reader of a pull request goes through Repositories' one contract
    /// (local ADR 0102): the harness composes the module, one instance for the process,
    /// with GitHub behind it rather than the module's not-configured fallbacks, and the
    /// settled-fact memory on disk rather than in memory.
    /// </summary>
    [Fact]
    public void The_desktop_harness_reads_pull_requests_through_repository_managements_one_contract()
    {
        using var harness = new Harness<DesktopHarness::Program>();

        var pullRequests = harness.Services.GetRequiredService<Backlog.Modules.Repositories.Contracts.Services.IPullRequests>();

        Assert.Equal("Backlog.Modules.Repositories", pullRequests.GetType().Assembly.GetName().Name);
        Assert.Same(pullRequests, harness.Services.GetRequiredService<Backlog.Modules.Repositories.Contracts.Services.IPullRequests>());
        Assert.IsType<Backlog.Modules.Repositories.GitHub.GitHubPullRequestSource>(
            harness.Services.GetRequiredService<Backlog.Modules.Repositories.Contracts.Services.IPullRequestSource>());
        Assert.IsType<Backlog.Modules.Repositories.GitHub.GitHubRegisteredRepositories>(
            harness.Services.GetRequiredService<Backlog.Modules.Repositories.Contracts.Services.IRegisteredRepositories>());
        Assert.IsType<Backlog.Modules.Repositories.GitHub.GitHubShownRepositories>(
            harness.Services.GetRequiredService<Backlog.Modules.Repositories.Contracts.Services.IShownRepositories>());
        Assert.IsType<Backlog.Modules.Repositories.FileSystem.SettledPullRequestStore>(
            harness.Services.GetRequiredService<Backlog.Modules.Repositories.Contracts.Services.ISettledPullRequestStore>());
        // Goals reads pull requests through the same contract (V6).
        Assert.IsType<Backlog.Modules.Work.Goals.FileSystem.RepositoriesGoalPullRequests>(
            harness.Services.GetRequiredService<Backlog.Modules.Work.Contracts.Goals.Services.IGoalPullRequestReader>());
        // And so does the task row, through Tasks' own port (V5, V10); which entries a
        // merge's finish is settled for stays Tasks' fact, in the folder it always had.
        Assert.IsType<Backlog.Modules.Work.FileSystem.LinkedPullRequestStates>(
            harness.Services.GetRequiredService<Backlog.Modules.Work.Contracts.Tasks.Services.ILinkedPullRequestStates>());
        Assert.IsType<Backlog.Modules.Work.FileSystem.PullRequestFinishMemory>(
            harness.Services.GetRequiredService<Backlog.Modules.Work.Contracts.Tasks.Services.IPullRequestFinishMemory>());
    }

    /// <summary>
    /// Which task a session or a pull request belongs to is Tasks' answer over the
    /// circuit's own Tasks state (local ADR 0102, V8): one lookup per circuit, over the
    /// state that circuit draws, so two visitors never match over each other's rows.
    /// </summary>
    [Fact]
    public void The_desktop_harness_asks_tasks_for_a_task_over_each_circuits_own_rows()
    {
        using var harness = new Harness<DesktopHarness::Program>();
        using var first = harness.Services.CreateScope();
        using var second = harness.Services.CreateScope();

        Assert.Same(
            first.ServiceProvider.GetRequiredService<Backlog.Modules.Work.UI.Tasks.TasksDesktopState>(),
            first.ServiceProvider.GetRequiredService<Backlog.Modules.Work.Contracts.Tasks.Services.ITaskLookupCandidates>());

        var lookup = first.ServiceProvider.GetRequiredService<Backlog.Modules.Work.Contracts.Tasks.Services.ITaskLookup>();
        Assert.Equal("Backlog.Modules.Work", lookup.GetType().Assembly.GetName().Name);
        Assert.Same(lookup, first.ServiceProvider.GetRequiredService<Backlog.Modules.Work.Contracts.Tasks.Services.ITaskLookup>());
        Assert.NotSame(lookup, second.ServiceProvider.GetRequiredService<Backlog.Modules.Work.Contracts.Tasks.Services.ITaskLookup>());
    }

    /// <summary>
    /// Every context that asks questions registers an answer handler for its source, and
    /// the port resolves with them: the MCP tools — twice, the second taking an agent's
    /// restore proposal (local ADR 0086 §10) — the Settings page's test question
    /// (Notifications), a run's Personal Validation (Sessions), a factory run's gate questions
    /// (Factory, read back by the run itself), a spec-manager question
    /// (the spec-manager adapter), and the device that
    /// redeemed a pairing code (Sync).
    /// </summary>
    [Fact]
    public void The_desktop_harness_composes_an_answer_handler_for_every_context_that_asks()
    {
        using var harness = new Harness<DesktopHarness::Program>();

        var handlers = harness.Services.GetServices<Backlog.Modules.Notifications.Contracts.INotificationAnswerHandler>().ToList();

        Assert.Equal(["factory", "mcp", "mcp", "notifications", "sessions", "spec-manager", "sync"], handlers.Select(handler => handler.Source).Order(StringComparer.Ordinal));
        Assert.NotNull(harness.Services.GetRequiredService<Backlog.Modules.Notifications.Contracts.NotificationPublishing>());
    }

    /// <summary>
    /// Events is composed with its pane behind the switch (local ADR 0101 §6): the shared
    /// composition adds the module and <c>AddSqlite</c> answers its two store ports with the
    /// rooted SQLite adapters. The one shell surface it registers is the Events takeover, gated
    /// on the <c>events</c> flag; with the default feature file that switch reads as off, so the
    /// catalog offers nothing of it. No settings section of it is registered.
    /// The events read contract and the Calendar's Events layer port over it (local ADR 0099
    /// §2) are composed too, and with the switch off the Calendar is offered no events.
    /// </summary>
    [Fact]
    public async Task The_desktop_harness_composes_the_events_pane_behind_its_switch_which_is_off()
    {
        const string module = "Backlog.Modules.Events";

        using var harness = new Harness<DesktopHarness::Program>();

        Assert.IsType<Backlog.Modules.Events.Storage.RootedSqliteKnowledgeEventRepository>(
            harness.Services.GetRequiredService<Backlog.Modules.Events.IKnowledgeEventRepository>());
        Assert.IsType<Backlog.Modules.Events.Storage.RootedSqliteEventSeriesRepository>(
            harness.Services.GetRequiredService<Backlog.Modules.Events.IEventSeriesRepository>());

        using var scope = harness.Services.CreateScope();

        static bool OfEvents(Type type) => type.Assembly.GetName().Name!.StartsWith(module, StringComparison.Ordinal);

        var surface = Assert.Single(
            scope.ServiceProvider.GetServices<Backlog.SharedKernel.ShellSurface>(),
            surface => surface.FeatureKey == Backlog.Modules.Events.Contracts.EventsFeatures.Events || OfEvents(surface.Component));
        Assert.Equal("events", surface.Id);
        Assert.Equal(Backlog.Modules.Events.Contracts.EventsFeatures.Events, surface.FeatureKey);
        Assert.DoesNotContain(
            scope.ServiceProvider.GetRequiredService<Backlog.SharedKernel.ISurfaceCatalog>().Surfaces,
            offered => offered.Id == "events");
        Assert.DoesNotContain(
            scope.ServiceProvider.GetServices<Backlog.SharedKernel.SettingsSection>(),
            section => section.FeatureKey == Backlog.Modules.Events.Contracts.EventsFeatures.Events || OfEvents(section.Component));
        Assert.False(harness.Services.GetRequiredService<Backlog.SharedKernel.IAppFeatureSettings>()
            .IsEnabled(Backlog.Modules.Events.Contracts.EventsFeatures.Events));

        Assert.Equal(module, harness.Services
            .GetRequiredService<Backlog.Modules.Events.IKnowledgeEventReads>()
            .GetType().Assembly.GetName().Name);
        Assert.NotNull(harness.Services.GetRequiredService<Backlog.SharedKernel.Handlers.IQueryHandler<
            Backlog.Modules.Events.Contracts.ListDecidedEvents.Query, Backlog.Modules.Events.Contracts.ListDecidedEvents.Response>>());
        var calendarEvents = harness.Services.GetRequiredService<Backlog.Modules.Calendar.ICalendarEventReads>();
        Assert.IsType<Backlog.Modules.Calendar.FileSystem.EventsCalendarEvents>(calendarEvents);
        Assert.False((await calendarEvents.ReadAsync(TestContext.Current.CancellationToken)).Available);
    }

    /// <summary>
    /// The Events pane's state resolves in a window's scope over the two cross-context
    /// adapters: the task target over Tasks' published port, and the Brain's own note
    /// reader, which replaced the every-note-missing stand-in because the desktop composes
    /// the Brain; and the Brain's Talk-note filer, which replaced the keep-every-note stand-in
    /// for the same reason (local ADR 0085 §3).
    /// </summary>
    [Fact]
    public void The_desktop_harness_composes_the_events_pane_over_its_task_and_brain_adapters()
    {
        using var harness = new Harness<DesktopHarness::Program>();
        using var scope = harness.Services.CreateScope();

        Assert.NotNull(scope.ServiceProvider.GetRequiredService<Backlog.Modules.Events.UI.EventsDesktopState>());
        Assert.Equal(
            "EventsTaskTarget",
            scope.ServiceProvider.GetRequiredService<Backlog.Modules.Events.Contracts.IEventTaskTarget>().GetType().Name);
        Assert.IsType<Backlog.Modules.Brain.Storage.EventsBrainNotes>(
            scope.ServiceProvider.GetRequiredService<Backlog.Modules.Events.Contracts.IEventBrainNotes>());
        Assert.IsType<Backlog.Modules.Brain.EventsTalkNotes>(
            scope.ServiceProvider.GetRequiredService<Backlog.Modules.Events.Contracts.IEventTalkNotes>());
    }

    /// <summary>
    /// The Calendar is its own module's surface (local ADR 0099): one takeover-group
    /// surface with id <c>calendar</c> at order 22 from Calendar.UI, no Tasks part, the
    /// window's scope, its Tasks port answered from Tasks, its Plans and
    /// working-week ports answered from Roadmap and its Events port answered from Events, all
    /// under the Calendar's namespace, one Plans layer and one Events layer per window, and its
    /// view choices over the shell's file.
    /// </summary>
    [Fact]
    public void The_desktop_harness_composes_the_calendar_surface_and_its_layers()
    {
        using var harness = new Harness<DesktopHarness::Program>();
        using var first = harness.Services.CreateScope();
        using var second = harness.Services.CreateScope();
        var services = first.ServiceProvider;

        var calendar = Assert.Single(services.GetServices<Backlog.SharedKernel.ShellSurface>(), surface => surface.Id == "calendar");
        Assert.Equal(Backlog.SharedKernel.ShellSurfaceGroup.Takeover, calendar.Group);
        Assert.Equal(22, calendar.Order);
        Assert.True(calendar.Window is { Single: true, ShowInMainWindow: false, Served: false, OwnScope: true });
        Assert.Equal("Backlog.Modules.Calendar.UI", calendar.Component.Assembly.GetName().Name);

        // No part: the Calendar draws its own grid, so Tasks offers nothing to host (local
        // ADR 0099 §3), and the window's scope the grid is narrowed and coloured by is the
        // shell's, one per window.
        Assert.Null(Type.GetType("Backlog.UI.Components.Calendar.CalendarTasksLayer, Backlog.UI.Components"));
        Assert.IsType<Backlog.Desktop.UI.Shell.ShellCalendarWindowScope>(
            services.GetRequiredService<Backlog.Modules.Calendar.Contracts.Services.ICalendarWindowScope>());
        Assert.NotSame(
            services.GetRequiredService<Backlog.Modules.Calendar.Contracts.Services.ICalendarWindowScope>(),
            second.ServiceProvider.GetRequiredService<Backlog.Modules.Calendar.Contracts.Services.ICalendarWindowScope>());
        Assert.IsType<Backlog.Modules.Calendar.FileSystem.RoadmapCalendarPlans>(
            services.GetRequiredService<Backlog.Modules.Calendar.ICalendarPlanReads>());
        Assert.Same(
            services.GetRequiredService<Backlog.Modules.Calendar.Contracts.Services.ICalendarCapacity>(),
            second.ServiceProvider.GetRequiredService<Backlog.Modules.Calendar.Contracts.Services.ICalendarCapacity>());
        Assert.NotSame(
            services.GetRequiredService<Backlog.Modules.Calendar.Contracts.Services.ICalendarPlansLayer>(),
            second.ServiceProvider.GetRequiredService<Backlog.Modules.Calendar.Contracts.Services.ICalendarPlansLayer>());
        Assert.IsType<Backlog.Desktop.Composition.Shell.ShellCalendarViewPreferences>(
            services.GetRequiredService<Backlog.Modules.Calendar.UI.ICalendarViewPreferences>());
        Assert.IsType<Backlog.Modules.Calendar.FileSystem.EventsCalendarEvents>(
            services.GetRequiredService<Backlog.Modules.Calendar.ICalendarEventReads>());
        Assert.Same(
            services.GetRequiredService<Backlog.Modules.Calendar.ICalendarEventReads>(),
            second.ServiceProvider.GetRequiredService<Backlog.Modules.Calendar.ICalendarEventReads>());
        // The Tasks layer's port over Tasks' TaskHandlersDouble, and its layer, one of each per
        // window, as TaskHandlersDouble is (local ADR 0099 §2).
        Assert.IsType<Backlog.Modules.Calendar.FileSystem.TasksCalendarTasks>(
            services.GetRequiredService<Backlog.Modules.Calendar.ICalendarTaskReads>());
        Assert.NotSame(
            services.GetRequiredService<Backlog.Modules.Calendar.ICalendarTaskReads>(),
            second.ServiceProvider.GetRequiredService<Backlog.Modules.Calendar.ICalendarTaskReads>());
        var tasksLayer = services.GetRequiredService<Backlog.Modules.Calendar.Contracts.Services.ICalendarTasksLayer>();
        Assert.True(tasksLayer.Offered);
        Assert.NotSame(
            tasksLayer,
            second.ServiceProvider.GetRequiredService<Backlog.Modules.Calendar.Contracts.Services.ICalendarTasksLayer>());
        var eventsLayer = services.GetRequiredService<Backlog.Modules.Calendar.Contracts.Services.ICalendarEventsLayer>();
        Assert.True(eventsLayer.Offered);
        Assert.Same(eventsLayer, services.GetRequiredService<Backlog.Modules.Calendar.Contracts.Services.ICalendarEventsLayer>());
        Assert.NotSame(
            eventsLayer,
            second.ServiceProvider.GetRequiredService<Backlog.Modules.Calendar.Contracts.Services.ICalendarEventsLayer>());
    }

    /// <summary>
    /// The mobile harness, which has no <c>ITaskRepository</c> and never will:
    /// the phone carries the Inbox, not a local task database. It composes the
    /// pairing surface and nothing of replication, and it has to start.
    /// </summary>
    [Fact]
    public void The_mobile_harness_host_starts()
    {
        using var harness = new Harness<MobileHarness::Program>();

        using var scope = harness.Services.CreateScope();

        Assert.NotNull(scope.ServiceProvider.GetRequiredService<Backlog.Modules.Sync.Adapters.DevicePairingClient>());
        Assert.Null(scope.ServiceProvider.GetService<Backlog.Modules.Sync.Adapters.TaskSyncSession>());

        // And no loop either, which is the same statement: the worker comes with
        // the session, and a phone with no local task database has nothing for
        // either of them to replicate.
        Assert.Null(scope.ServiceProvider.GetService<Backlog.Modules.Sync.Adapters.TaskSyncWorker>());
    }

    /// <summary>
    /// The desktop harness registers the Inbox's settings section, so its settings
    /// screen carries the routing rules the way the desktop app's does. The shell
    /// holds no copy of its own: without the registration the page is simply gone.
    /// </summary>
    [Fact]
    public void The_desktop_harness_registers_the_inbox_settings_section()
    {
        using var harness = new Harness<DesktopHarness::Program>();

        using var scope = harness.Services.CreateScope();

        var sections = scope.ServiceProvider.GetServices<Backlog.SharedKernel.SettingsSection>();
        Assert.Contains(sections, section => section.Id == "inbox" && section.Title == "Inbox");
    }

    /// <summary>
    /// The desktop harness carries the Tasks page — Clear My Day overnight — through
    /// the shared composition, and the switch it draws is the one store both sync
    /// ports read (local ADR 0088 §9).
    /// </summary>
    [Fact]
    public void The_desktop_harness_registers_the_tasks_settings_section_over_the_my_day_preferences()
    {
        using var harness = new Harness<DesktopHarness::Program>();

        using var scope = harness.Services.CreateScope();

        var sections = scope.ServiceProvider.GetServices<Backlog.SharedKernel.SettingsSection>();
        var tasks = Assert.Single(sections, section => section.Id == "tasks");
        Assert.Equal("Tasks", tasks.Title);
        Assert.Equal(["My Day"], tasks.CardTitles!);
        Assert.Same(
            scope.ServiceProvider.GetRequiredService<Backlog.Modules.Work.Contracts.Tasks.Services.IMyDayPreferences>(),
            scope.ServiceProvider.GetRequiredService<Backlog.Modules.Work.Contracts.Tasks.Services.IMyDayPreferencesReplication>());
    }

    /// <summary>
    /// The desktop harness reads the iteration from the one store the sync's replication
    /// port reads too (local ADR 0088 §10), kept under its isolated root rather than the
    /// per-user folder the installed app shares.
    /// </summary>
    [Fact]
    public void The_desktop_harness_reads_the_iteration_from_the_store_the_sync_reads()
    {
        using var harness = new Harness<DesktopHarness::Program>();

        var store = harness.Services.GetRequiredService<Backlog.Modules.Work.Goals.FileSystem.IterationSettingsStore>();

        Assert.Same(
            store,
            harness.Services.GetRequiredService<Backlog.Modules.Work.Contracts.Goals.Services.IIterationSettingsReplication>());
        Assert.IsType<Backlog.Modules.Work.Goals.FileSystem.IterationSettings>(
            harness.Services.GetRequiredService<Backlog.Modules.Work.Contracts.Goals.Services.IIterationSettings>());
        Assert.StartsWith(HarnessIsolation.Root, Path.GetFullPath(store.SettingsPath), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// The desktop harness carries the Dashboard's settings section too, without a
    /// line of its own: the shared composition's <c>AddInsightsUi()</c> registers it.
    /// </summary>
    [Fact]
    public void The_desktop_harness_registers_the_insights_settings_section_through_the_shared_composition()
    {
        using var harness = new Harness<DesktopHarness::Program>();

        using var scope = harness.Services.CreateScope();

        var sections = scope.ServiceProvider.GetServices<Backlog.SharedKernel.SettingsSection>();
        Assert.Single(sections, section => section.Id == "insights" && section.Title == "Insights");
    }

    /// <summary>
    /// And the working week's page, which the Dashboard registers beside its own
    /// with no switch, so the desktop harness offers it whatever is turned on.
    /// </summary>
    [Fact]
    public void The_desktop_harness_registers_the_working_week_settings_section_through_the_shared_composition()
    {
        using var harness = new Harness<DesktopHarness::Program>();

        using var scope = harness.Services.CreateScope();

        var sections = scope.ServiceProvider.GetServices<Backlog.SharedKernel.SettingsSection>();
        Assert.Single(sections, section => section.Id == "working-week" && section.Title == "Working week" && section.FeatureKey is null);
    }

    /// <summary>
    /// The Devices page is the Sync module's section now, and the desktop harness
    /// carries it through the shared composition's <c>AddSyncSettings()</c>, behind
    /// the sync switch the shell used to check for itself.
    /// </summary>
    [Fact]
    public void The_desktop_harness_registers_the_devices_settings_section_through_the_shared_composition()
    {
        using var harness = new Harness<DesktopHarness::Program>();

        using var scope = harness.Services.CreateScope();

        var sections = scope.ServiceProvider.GetServices<Backlog.SharedKernel.SettingsSection>();
        Assert.Single(sections, section => section.Id == "devices"
            && section.Title == "Devices"
            && section.FeatureKey == Backlog.Modules.Sync.Contracts.SyncFeatures.Sync);
    }

    /// <summary>
    /// The desktop harness opens a popped-out surface in a browser tab of its own
    /// (local ADR 0098 §10): it composes <see cref="Backlog.Desktop.UI.Shell.IShellWindows"/>
    /// per circuit, so <c>Home</c> draws the ⧉, and the address a ⧉ opens renders the
    /// Devbook under the popped-out window's slim header rather than "not available". Naming
    /// no repository, it asks for one (§9).
    /// </summary>
    [Fact]
    public async Task The_desktop_harness_renders_the_devbook_at_its_popped_out_window_route()
    {
        using var harness = new Harness<DesktopHarness::Program>();

        using (var scope = harness.Services.CreateScope())
        {
            Assert.IsType<Backlog.Desktop.UI.Shell.BrowserTabShellWindows>(
                scope.ServiceProvider.GetRequiredService<Backlog.Desktop.UI.Shell.IShellWindows>());
        }

        // Scenario: The Brain window opens — two circuits, so one tab knows what another shows.
        using (var main = harness.Services.CreateScope())
        using (var tab = harness.Services.CreateScope())
        {
            var shown = tab.ServiceProvider.GetRequiredService<Backlog.Desktop.UI.Shell.IShellWindows>();
            shown.ReportShowing(string.Empty, "brain", new Dictionary<string, string>());
            Assert.True(main.ServiceProvider.GetRequiredService<Backlog.Desktop.UI.Shell.IShellWindows>().IsOpen("brain"));
            shown.ReportGone(string.Empty);
        }

        using var client = harness.CreateClient();
        using var response = await client.GetAsync(
            Backlog.Desktop.UI.Shell.SurfaceWindowRoute.PathFor("devbook"),
            TestContext.Current.CancellationToken);

        Assert.Equal(System.Net.HttpStatusCode.OK, response.StatusCode);
        var page = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Contains("data-testid=\"surface-window\"", page, StringComparison.Ordinal);
        Assert.Contains("data-surface-id=\"devbook\"", page, StringComparison.Ordinal);
        Assert.Contains("data-testid=\"devbook-surface\"", page, StringComparison.Ordinal);
        Assert.Contains("data-testid=\"surface-window-ask\"", page, StringComparison.Ordinal);
        Assert.DoesNotContain("data-testid=\"surface-window-unavailable\"", page, StringComparison.Ordinal);
    }

    /// <summary>A tab whose browser went without a goodbye stops counting as open when its
    /// connection drops, which the harness hears for the page's own <c>IShellWindows</c>.</summary>
    [Fact]
    public async Task The_desktop_harness_counts_a_tab_as_open_only_while_it_is_connected()
    {
        using var harness = new Harness<DesktopHarness::Program>();
        using var main = harness.Services.CreateScope();
        using var tab = harness.Services.CreateScope();
        var header = main.ServiceProvider.GetRequiredService<Backlog.Desktop.UI.Shell.IShellWindows>();
        tab.ServiceProvider.GetRequiredService<Backlog.Desktop.UI.Shell.IShellWindows>()
            .ReportShowing(string.Empty, "brain", new Dictionary<string, string>());
        var connection = Assert.Single(
            tab.ServiceProvider.GetServices<Microsoft.AspNetCore.Components.Server.Circuits.CircuitHandler>(),
            handler => handler.GetType().Assembly == typeof(DesktopHarness::Program).Assembly);

        // No circuit: its constructor is not public, and the handler does not read it.
        await connection.OnConnectionDownAsync(null!, TestContext.Current.CancellationToken);
        var whileDown = header.IsOpen("brain");
        await connection.OnConnectionUpAsync(null!, TestContext.Current.CancellationToken);

        Assert.False(whileDown);
        Assert.True(header.IsOpen("brain"));
    }

    /// <summary>
    /// The watch that offers a finished plan's archive move reads every task, so it runs in the
    /// main window only, though a harness tab's window has no key to tell it by.
    /// </summary>
    [Fact]
    public async Task The_desktop_harness_watches_for_finished_plans_in_the_main_window_only()
    {
        using var harness = new ArchiveWatchHarness();
        using var client = harness.CreateClient();

        using var window = await client.GetAsync(
            Backlog.Desktop.UI.Shell.SurfaceWindowRoute.PathFor("devbook"),
            TestContext.Current.CancellationToken);
        Assert.Equal(System.Net.HttpStatusCode.OK, window.StatusCode);
        Assert.Equal(0, harness.Archive.Looks);

        using var main = await client.GetAsync("/", TestContext.Current.CancellationToken);
        Assert.Equal(System.Net.HttpStatusCode.OK, main.StatusCode);
        Assert.Equal(1, harness.Archive.Looks);
    }

    /// <summary>The desktop harness with the finished plans' reads counted.</summary>
    private sealed class ArchiveWatchHarness : IsolatedHarnessFactory<DesktopHarness::Program>
    {
        public CountingArchive Archive { get; } = new();

        protected override void ConfigureHarness(IWebHostBuilder builder) =>
            builder.ConfigureTestServices(services => services.AddSingleton<IRoadmapProjectNoteArchive>(Archive));
    }

    private sealed class CountingArchive : IRoadmapProjectNoteArchive
    {
        private int _looks;

        /// <summary>How often the watch read which plans are finished.</summary>
        public int Looks => Volatile.Read(ref _looks);

        public Task<RoadmapFinishedPlans> FinishedPlansAsync(CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref _looks);
            return Task.FromResult(RoadmapFinishedPlans.None);
        }

        public Task<IReadOnlyList<FinishedProjectNote>> FinishedAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<FinishedProjectNote>>([]);

        public Task<Result<string>> ArchiveAsync(FinishedProjectNote note, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public bool WasOffered(Guid itemId) => false;

        public void MarkOffered(Guid itemId)
        {
        }
    }

    /// <summary>The Brain's window route, and the address a Brain link carried before it had
    /// one (local ADR 0098 §4).</summary>
    [Theory]
    [InlineData("/window/brain")]
    [InlineData("/window/devbook?scope=brain")]
    public async Task The_desktop_harness_renders_the_brain_at_its_own_and_its_older_address(string address)
    {
        using var harness = new Harness<DesktopHarness::Program>();
        using var client = harness.CreateClient();

        var page = await client.GetStringAsync(address, TestContext.Current.CancellationToken);

        Assert.Contains("data-surface-id=\"brain\"", page, StringComparison.Ordinal);
        Assert.Contains("<title>Brain - Backlog</title>", page, StringComparison.Ordinal);
        Assert.DoesNotContain("data-testid=\"surface-window-scope-option\"", page, StringComparison.Ordinal);
    }
}
