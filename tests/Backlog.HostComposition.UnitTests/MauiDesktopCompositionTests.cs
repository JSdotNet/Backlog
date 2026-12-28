using System.Runtime.Versioning;
using Backlog.Channel.Mcp;
using Backlog.Aspire.ServiceDefaults;
using Backlog.Desktop.Composition;
using Backlog.Desktop.UI.Devbook;
using Backlog.Desktop.Composition.Shell;
using Backlog.Desktop.UI.Shell;
using Backlog.Infrastructure.Claude;
using Backlog.Infrastructure.Copilot;
using Backlog.Infrastructure.FileSystem;
using Backlog.Infrastructure.GitHub;
using Backlog.Modules.Capture.FileSystem;
using Backlog.Modules.DevPc.Contracts;
using Backlog.Modules.DevPc.Cli;
using Backlog.Modules.Devbook.Contracts;
using Backlog.Modules.Devbook.FileSystem;
using Backlog.Modules.Inbox.FileSystem;
using Backlog.Modules.Inbox.UI;
using Backlog.Modules.Insights.Contracts.Services;
using Backlog.Modules.Insights.FileSystem;
using Backlog.Modules.Sessions.GitHub;
using Backlog.Modules.Sync.Adapters;
using Backlog.Modules.Work.Contracts.Plans.Services;
using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.Modules.Work.Contracts.Tasks.DataTransferObjects;
using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.Modules.Work.FileSystem;
using Backlog.Modules.Work.Goals.FileSystem;
using Backlog.Modules.Work.Plans;
using Backlog.Modules.Work.SpecManager;
using Backlog.Modules.Work.Sync;
using Backlog.Modules.Work.Tasks.Domain;
using Backlog.Modules.Work.Tasks.Services;
using Backlog.Modules.Work.UI.Tasks;
using Backlog.SharedKernel.Handlers;
using Backlog.SharedKernel.Mcp;
using Backlog.UI.Components.AppUpdate;
using Backlog.UI.Components.Feedback;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Backlog.HostComposition.UnitTests;

/// <summary>
/// The MAUI desktop head's container, validated the way the web harness's is.
/// <para>
/// A MAUI head cannot be started in a test process, and <c>MauiAppBuilder</c>
/// never validates its provider, so a registration the head could not satisfy
/// used to be found by somebody launching the app. Both heads now compose through
/// <c>AddDesktopComposition</c>, and <see cref="WebHarnessHostTests"/> proves the
/// harness's options; this validates the MAUI head's shape of them — the DPAPI
/// credential store, the full tools adapter, and each window's state scoped
/// to that window — together with what the head registers beside the call.
/// </para>
/// <para>
/// The options and the head-only lines are restated here rather than read from
/// <c>MauiProgram</c>, because no test project can reference that head. What cannot
/// be restated is replaced by the nearest stand-in and says so: the MCP listener
/// and its endpoint source are the head's own types, and the MSIX update service
/// is compiled for Windows alone.
/// </para>
/// </summary>
public sealed class MauiDesktopCompositionTests : IDisposable
{
    private readonly TemporaryDirectory _temp = new("backlog-maui-composition");

    public void Dispose()
    {
        HarnessDatabases.Release(_temp.Path);
        _temp.Dispose();
    }

    /// <summary>
    /// Every registration the head makes can be constructed. This is the check that
    /// would have caught a registration missing from the MAUI head before somebody
    /// launched it, and the session and the background loop are resolved from the
    /// root, where the loop asks for them.
    /// </summary>
    [Fact]
    public void The_maui_head_composition_validates_on_build()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("The MAUI head and its DPAPI credential store are Windows-only.");
            return;
        }

        using var provider = BuildMauiShaped(validateScopes: false);

        Assert.NotNull(provider.GetRequiredService<TaskSyncSession>());
        Assert.NotNull(provider.GetRequiredService<TaskSyncWorker>());
        Assert.NotNull(provider.GetRequiredService<Backlog.Modules.Work.Tasks.Services.LinkedTaskSyncWorker>());
        Assert.NotNull(provider.GetRequiredService<Backlog.Modules.Repositories.Contracts.Services.IShownRepositories>());
        Assert.Contains(
            provider.GetServices<Backlog.Modules.Work.Contracts.Tasks.Connectors.ITaskConnector>(),
            connector => connector is Backlog.Modules.Work.GitHub.GitHubConnector);
    }

    /// <summary>
    /// With scopes validated too, as a Debug build of the head now builds its provider,
    /// the head is accepted: window state is scoped (local ADR 0098 §7), and nothing a
    /// singleton is constructed from reaches it.
    /// <para>
    /// And every worker and service <c>MauiProgram</c> resolves from the root after
    /// <c>Build()</c> resolves there under validated scopes. A factory registration is
    /// opaque to validate-on-build; resolving it is what proves it asks the root for no
    /// window's state. <c>McpServerWorker</c> and <c>WindowsAppNotifications</c> are the
    /// head's own types, which no test project can reference; what they take is the
    /// provider and singletons, and the Debug head's own validated start covers them.
    /// </para>
    /// </summary>
    [Fact]
    [SupportedOSPlatform("windows")]
    public void With_scopes_validated_the_maui_head_builds_and_its_root_workers_resolve()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("The MAUI head and its DPAPI credential store are Windows-only.");
            return;
        }

        using var provider = BuildMauiShaped(validateScopes: true);

        Type[] rootResolved =
        [
            typeof(TaskSyncWorker),
            typeof(Backlog.Modules.Sync.Adapters.Sessions.SessionSyncWorker),
            typeof(Backlog.Modules.Sync.Adapters.Annotations.AnnotationSyncWorker),
            typeof(Backlog.Modules.Sync.Adapters.DevbookSubjects.DevbookSubjectSyncWorker),
            typeof(Backlog.Modules.Sync.Adapters.FactoryConfigurations.FactoryConfigurationSyncWorker),
            // The Factory map's read of .devbook/factory.json, over the clone and GitHub reads.
            typeof(Backlog.Modules.Factory.Contracts.IFactoryConfigurations),
            typeof(Backlog.Modules.Sync.Adapters.KnowledgeEvents.KnowledgeEventSyncWorker),
            typeof(Backlog.Modules.Sync.Adapters.Notifications.NotificationSyncWorker),
            typeof(Backlog.Modules.Sync.Adapters.Notifications.NotificationNudgeListener),
            typeof(BackupWorker),
            typeof(Backlog.Modules.Work.Tasks.Services.LinkedTaskSyncWorker),
            typeof(Backlog.Modules.Notifications.Services.NotificationsStartup),
            typeof(RepositoryAliasFollower),
            typeof(Backlog.Modules.Devbook.Storage.DevbookDatabaseRefresher),
            typeof(BrainFolderWatch),
            typeof(Backlog.Modules.Notifications.UI.NotificationCentreRequests),
            typeof(Backlog.Modules.Notifications.Contracts.NotificationScreen),
            typeof(Backlog.Modules.Sessions.Contracts.ISessionsSurfaceActivator),
            typeof(IMcpEndpointSource),
            typeof(IBacklogClaudeRegistrar)
        ];

        foreach (var service in rootResolved)
        {
            Assert.NotNull(provider.GetRequiredService(service));
        }
    }

    /// <summary>
    /// Every port the shell's screens read and write their stores through resolves in the
    /// head (local ADR 0085 §5), and the ones the kernel names are answered by the very store
    /// the head registered, so a screen and the worker beside it see one file, not two.
    /// </summary>
    [Fact]
    [SupportedOSPlatform("windows")]
    public void Every_shell_store_port_resolves_to_the_store_the_head_registered()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("The MAUI head and its DPAPI credential store are Windows-only.");
            return;
        }

        using var provider = BuildMauiShaped(validateScopes: true);

        Assert.Same(provider.GetRequiredService<WorkspaceSettingsStore>(), provider.GetRequiredService<Backlog.SharedKernel.Storage.IWorkspaceStorage>());
        Assert.Same(provider.GetRequiredService<WorkspaceSettingsStore>(), provider.GetRequiredService<Backlog.SharedKernel.Storage.IDesktopHostSettings>());
        Assert.Same(provider.GetRequiredService<ShellNavigationStore>(), provider.GetRequiredService<Backlog.SharedKernel.IShellNavigation>());
        Assert.Same(provider.GetRequiredService<BackupWorker>(), provider.GetRequiredService<Backlog.SharedKernel.Storage.IStorageBackup>());
        Assert.Same(provider.GetRequiredService<ChangeHistoryWorker>(), provider.GetRequiredService<Backlog.SharedKernel.Storage.IChangeHistoryCleanup>());
        Assert.Same(provider.GetRequiredService<AgentCheckpoints>(), provider.GetRequiredService<Backlog.SharedKernel.Storage.IAgentCheckpoints>());

        Type[] modulePorts =
        [
            typeof(IClaudeAccounts),
            typeof(Backlog.Modules.Events.Contracts.IEventMapKey),
            typeof(Backlog.Modules.Brain.Contracts.IBrainFolderCard),
            typeof(Backlog.Modules.Repositories.Contracts.Services.IPullRequestPins),
            typeof(Backlog.Modules.Repositories.Contracts.Services.IPullRequestRepositories),
            typeof(Backlog.Modules.Repositories.Contracts.Services.IIssueFiling),
        ];

        foreach (var port in modulePorts)
        {
            Assert.NotNull(provider.GetRequiredService(port));
        }
    }

    /// <summary>
    /// The notification exchange the head composes holds the owner's paired devices and
    /// the head's audit log - the very instances the container hands everything else - so a
    /// reply from a device that is not paired now is rejected and audited (local ADR 0093 §16). Both are optional to the exchange, which takes every reply without them,
    /// so a registration that stopped passing them would turn the check off without a
    /// failing build: this is the test that fails instead.
    /// <para>
    /// Read off the session's fields by their type, because the session exposes neither:
    /// what is pinned is the composition, not the session's behaviour, which
    /// <c>NotificationSyncTests</c> covers.
    /// </para>
    /// </summary>
    [Fact]
    [SupportedOSPlatform("windows")]
    public void The_notification_exchange_is_given_the_paired_devices_and_the_audit_log()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("The MAUI head and its DPAPI credential store are Windows-only.");
            return;
        }

        using var provider = BuildMauiShaped(validateScopes: true);

        var session = provider.GetRequiredService<Backlog.Modules.Sync.Adapters.Notifications.NotificationSyncSession>();

        Assert.Same(provider.GetRequiredService<Backlog.SharedKernel.IPairedDevices>(), session.PairedDevices);
        Assert.Same(provider.GetRequiredService<Backlog.SharedKernel.Mcp.IMcpAuditLog>(), session.AuditLog);
    }

    /// <summary>
    /// Every factory-registered singleton of the product resolves from the root under
    /// validated scopes. Validate-on-build cannot see inside a factory, so a singleton
    /// built as <c>sp =&gt; new X(sp.GetRequiredService&lt;…&gt;())</c> that reached a
    /// window's state would pass the build and keep whichever window's instance it was
    /// first handed: the captive dependency scoped window state makes possible. The
    /// scope check refusing a resolution is exactly that; anything else a factory
    /// throws in a test process is not this test's business.
    /// </summary>
    [Fact]
    [SupportedOSPlatform("windows")]
    public void No_singleton_factory_reaches_a_windows_state_from_the_root()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("The MAUI head and its DPAPI credential store are Windows-only.");
            return;
        }

        var services = BuildMauiShapedServices();
        using var provider = services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateOnBuild = true,
            ValidateScopes = true
        });

        var captive = new List<string>();
        var singletonFactories = services
            .Where(descriptor => descriptor.Lifetime == ServiceLifetime.Singleton
                && !descriptor.IsKeyedService
                && descriptor.ImplementationFactory is not null
                && !descriptor.ServiceType.ContainsGenericParameters
                && descriptor.ServiceType.Namespace?.StartsWith("Backlog", StringComparison.Ordinal) == true)
            .Select(descriptor => descriptor.ServiceType)
            .Distinct()
            .ToList();

        Assert.NotEmpty(singletonFactories);

        foreach (var service in singletonFactories)
        {
            try
            {
                _ = provider.GetService(service);
            }
            catch (InvalidOperationException error) when (error.Message.Contains("from root provider", StringComparison.Ordinal))
            {
                captive.Add($"{service.FullName}: {error.Message}");
            }
#pragma warning disable CA1031 // Only the scope check's refusal is under test here.
            catch (Exception)
            {
            }
#pragma warning restore CA1031
        }

        Assert.True(captive.Count == 0, "A singleton reaches a window's state from the root:\n" + string.Join("\n", captive));
    }

    /// <summary>Each listener handles both events a task raises (local ADR 0086 §6), so neither an
    /// edit nor a status move misses a screen or the push. Resolved from the root provider, where a
    /// Notifications command that filed a follow-up task hands its events on.</summary>
    [Fact]
    public void The_maui_head_hands_every_task_change_to_each_of_its_listeners()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("The MAUI head and its DPAPI credential store are Windows-only.");
            return;
        }

        using var provider = BuildMauiShaped(validateScopes: true);
        string[] listeners = ["AnnounceRoadmapWorkChange", "AnnounceTaskChange", "ForwardTaskChangeToSync", "SweepFinishedSessionRequests"];

        Assert.Equal(listeners, provider.GetServices<IDomainEventHandler<TaskChanged>>().Select(handler => handler.GetType().Name).Order());
        Assert.Equal(listeners, provider.GetServices<IDomainEventHandler<TaskStatusChanged>>().Select(handler => handler.GetType().Name).Order());
    }

    /// <summary>
    /// One set of window state per window (local ADR 0098 §7): each scope, as each
    /// window's BlazorWebView opens one, gets its own panes' state, and inside a window
    /// every pane, the footer and the toast tray ask for the same one. The data under
    /// them is the process's: the task change notice is one object for every window.
    /// </summary>
    [Fact]
    public void The_maui_head_holds_each_windows_state_in_its_scope()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("The MAUI head and its DPAPI credential store are Windows-only.");
            return;
        }

        using var provider = BuildMauiShaped(validateScopes: true);
        using var first = provider.CreateScope();
        using var second = provider.CreateScope();

        var tasks = first.ServiceProvider.GetRequiredService<TasksDesktopState>();
        Assert.Same(tasks, first.ServiceProvider.GetRequiredService<TasksDesktopState>());
        Assert.Same(tasks, first.ServiceProvider.GetRequiredService<ISaveStatusSource>());
        Assert.NotSame(tasks, second.ServiceProvider.GetRequiredService<TasksDesktopState>());
        // One for every window, so the head's quit reaches each window's editors.
        Assert.Same(provider.GetService<PendingEdits>(), first.ServiceProvider.GetRequiredService<PendingEdits>());
        // Which task a session or a pull request belongs to is Tasks' answer over that
        // window's one state (local ADR 0102, V8): one lookup per window, as its rows are.
        Assert.Same(tasks, first.ServiceProvider.GetRequiredService<Backlog.Modules.Work.Contracts.Tasks.Services.ITaskLookupCandidates>());
        Assert.Same(
            first.ServiceProvider.GetRequiredService<Backlog.Modules.Work.Contracts.Tasks.Services.ITaskLookup>(),
            first.ServiceProvider.GetRequiredService<Backlog.Modules.Work.Contracts.Tasks.Services.ITaskLookup>());
        Assert.NotSame(
            first.ServiceProvider.GetRequiredService<Backlog.Modules.Work.Contracts.Tasks.Services.ITaskLookup>(),
            second.ServiceProvider.GetRequiredService<Backlog.Modules.Work.Contracts.Tasks.Services.ITaskLookup>());
        Assert.NotSame(
            first.ServiceProvider.GetRequiredService<InboxDesktopState>(),
            second.ServiceProvider.GetRequiredService<InboxDesktopState>());
        Assert.Same(
            first.ServiceProvider.GetRequiredService<ToastChannel>(),
            first.ServiceProvider.GetRequiredService<IToastChannel>());
        Assert.NotSame(
            first.ServiceProvider.GetRequiredService<ToastChannel>(),
            second.ServiceProvider.GetRequiredService<ToastChannel>());
        Assert.NotSame(
            first.ServiceProvider.GetRequiredService<FeedbackReportChannel>(),
            second.ServiceProvider.GetRequiredService<FeedbackReportChannel>());
        Assert.NotSame(
            first.ServiceProvider.GetRequiredService<AppUpdateWindowRequests>(),
            second.ServiceProvider.GetRequiredService<AppUpdateWindowRequests>());
        Assert.Same(
            first.ServiceProvider.GetRequiredService<ITaskChangeNotice>(),
            second.ServiceProvider.GetRequiredService<ITaskChangeNotice>());
        // So is the delivery run change signal: the MCP listener raises it from the root,
        // and the Sessions pane in every window listens on the same one.
        Assert.Same(
            provider.GetRequiredService<Backlog.Modules.Sessions.Contracts.IDeliveryRunChangeSignal>(),
            first.ServiceProvider.GetRequiredService<Backlog.Modules.Sessions.Contracts.IDeliveryRunChangeSignal>());
        Assert.Same(
            first.ServiceProvider.GetRequiredService<Backlog.Modules.Sessions.Contracts.IDeliveryRunChangeSignal>(),
            second.ServiceProvider.GetRequiredService<Backlog.Modules.Sessions.Contracts.IDeliveryRunChangeSignal>());
        // The Calendar's layers (local ADR 0099): the Plans port and its read policy are a
        // window's, as the roadmap ports they read are; the working week is the process's.
        Assert.NotSame(
            first.ServiceProvider.GetRequiredService<Backlog.Modules.Calendar.ICalendarPlanReads>(),
            second.ServiceProvider.GetRequiredService<Backlog.Modules.Calendar.ICalendarPlanReads>());
        Assert.NotSame(
            first.ServiceProvider.GetRequiredService<Backlog.Modules.Calendar.Contracts.Services.ICalendarPlansLayer>(),
            second.ServiceProvider.GetRequiredService<Backlog.Modules.Calendar.Contracts.Services.ICalendarPlansLayer>());
        Assert.Same(
            first.ServiceProvider.GetRequiredService<Backlog.Modules.Calendar.Contracts.Services.ICalendarCapacity>(),
            second.ServiceProvider.GetRequiredService<Backlog.Modules.Calendar.Contracts.Services.ICalendarCapacity>());
        Assert.NotNull(first.ServiceProvider.GetRequiredService<Backlog.Modules.Calendar.UI.ICalendarViewPreferences>());
        Assert.IsType<ShellFactoryViewPreferences>(first.ServiceProvider.GetRequiredService<Backlog.Modules.Factory.UI.IFactoryViewPreferences>());

        Assert.IsType<DpapiDeviceCredentialStore>(provider.GetRequiredService<IDeviceCredentialStore>());
        Assert.IsType<CngDeviceKeyStore>(provider.GetRequiredService<IDeviceKeyStore>());
        // Backlog's pane reads the list through the head's tools service and never writes it: the
        // list is changed in Dev PCs (local ADR 0103, Consequences).
        Assert.IsType<Backlog.Modules.DevPc.ToolList.ListChangedInDevPcsToolService>(provider.GetRequiredService<IDevToolService>());
    }

    /// <summary>
    /// A window closed right after typing keeps the edit: its state writes the waiting save as the
    /// window's scope ends, through the handlers the head composed, and the next window reads it.
    /// </summary>
    [Fact]
    public async Task The_maui_head_saves_what_was_typed_just_before_a_window_closes()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("The MAUI head and its DPAPI credential store are Windows-only.");
            return;
        }

        await using var provider = BuildMauiShaped(validateScopes: true);

        var closing = provider.CreateAsyncScope();
        var state = closing.ServiceProvider.GetRequiredService<TasksDesktopState>();
        await state.InitializeAsync();
        state.NewRow();
        var row = state.Rows[^1];
        state.OnRawTextInput(row, "# Pack the demo laptop\n`task` `!draft`\n");
        await state.EndEditAsync(row);
        state.OnRawTextInput(row, row.RawText + "\n- [ ] Charge the clicker\n");

        await closing.DisposeAsync();

        await using var opened = provider.CreateAsyncScope();
        var next = opened.ServiceProvider.GetRequiredService<TasksDesktopState>();
        await next.InitializeAsync();
        Assert.Contains("Charge the clicker", Assert.Single(next.Rows, other => other.Id == row.Id).RawText, StringComparison.Ordinal);
    }

    /// <summary>A command the pipeline validates is refused by its rule, not by the container, when the
    /// window it was resolved from has closed.</summary>
    [Fact]
    public async Task The_maui_head_still_validates_a_command_once_its_window_closed()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("The MAUI head and its DPAPI credential store are Windows-only.");
            return;
        }

        await using var provider = BuildMauiShaped(validateScopes: true);
        var closing = provider.CreateAsyncScope();
        var plan = closing.ServiceProvider.GetRequiredService<ICommandHandler<SetPlannedHours.Command, Result<SetPlannedHours.Response>>>();
        await closing.DisposeAsync();

        var answer = await plan.Handle(
            new SetPlannedHours.Command(Guid.NewGuid(), [new PlannedHoursDto(new DateOnly(2026, 3, 4), 25m)]),
            TestContext.Current.CancellationToken);

        Assert.Equal(PlannedHoursRules.WithinADay.Id, Assert.IsType<Failure>(answer.Value).Error.Code);
    }

    /// <summary>
    /// The key store reaches the two clients that use it, not only the container
    /// (local ADR 0093 §16): the token provider the head resolves signs its fetch with
    /// the key, and the pairing client it resolves sends the key's public half. Proved
    /// on the wire, through the head's own client pipelines with a recording handler at
    /// the bottom, so a registration that dropped the key would show as a request
    /// without one.
    /// </summary>
    [Fact]
    [SupportedOSPlatform("windows")]
    public async Task The_maui_head_hands_its_key_store_to_the_token_provider_and_the_pairing_client()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("The MAUI head and its DPAPI credential store are Windows-only.");
            return;
        }

        using var keys = new InMemoryDeviceKeyStore();
        var wire = new RecordingSyncService();
        var services = BuildMauiShapedServices();

        // In place of the CNG store, so nothing here opens or makes a machine key.
        services.AddSingleton<IDeviceKeyStore>(keys);
        services.AddHttpClient(SyncTokenProvider.HttpClientName)
            .ConfigureHttpClient(client => client.BaseAddress = RecordingSyncService.Address)
            .ConfigurePrimaryHttpMessageHandler(() => wire);
        services.AddHttpClient<DevicePairingClient>()
            .ConfigureHttpClient(client => client.BaseAddress = RecordingSyncService.Address)
            .ConfigurePrimaryHttpMessageHandler(() => wire);

        using var provider = services.BuildServiceProvider();
        var cancellation = TestContext.Current.CancellationToken;

        await provider.GetRequiredService<DevicePairingClient>().PairAsync("K7MN9PQR", "Workshop PC", cancellation);

        var redeem = Assert.Single(wire.Bodies(Backlog.Modules.Sync.Contracts.SyncRoutes.RedeemPairingCode));
        Assert.Equal(keys.GetOrCreate().PublicKey, redeem.GetProperty("publicKey").GetString());

        await provider.GetRequiredService<IDeviceCredentialStore>().SaveAsync(
            new DeviceCredential(Guid.NewGuid(), Guid.NewGuid(), "Workshop PC", Credential: null), cancellation);
        await provider.GetRequiredService<SyncTokenProvider>().GetAccessTokenAsync(cancellation);

        var token = Assert.Single(wire.Bodies(Backlog.Modules.Sync.Contracts.SyncRoutes.DeviceToken));
        Assert.Equal(
            Backlog.Modules.Sync.Contracts.SyncAssertion.ClientAssertionType,
            token.GetProperty("clientAssertionType").GetString());
        Assert.False(string.IsNullOrEmpty(token.GetProperty("clientAssertion").GetString()));
    }

    /// <summary>The sync service as a recorder: every request body is kept by path, and
    /// every request answers 404, which each client takes as a failure and goes on.</summary>
    private sealed class RecordingSyncService : HttpMessageHandler
    {
        public static readonly Uri Address = new("https://sync.composition.test");

        private readonly System.Collections.Concurrent.ConcurrentQueue<(string Path, string Body)> _requests = new();

        public IEnumerable<System.Text.Json.JsonElement> Bodies(string route) =>
            _requests
                .Where(request => request.Path == Backlog.Modules.Sync.Contracts.SyncRoutes.Absolute(route) && request.Body.Length > 0)
                .Select(request => System.Text.Json.JsonElement.Parse(request.Body).Clone())
                .ToList();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
            _requests.Enqueue((request.RequestUri!.AbsolutePath, body));
            return new HttpResponseMessage(System.Net.HttpStatusCode.NotFound) { RequestMessage = request };
        }
    }

    /// <summary>
    /// The sync merge the head composes reads a <c>sprint-series</c> document an older
    /// desktop left on the replica and drops it (local ADR 0097): nothing is applied,
    /// nothing is counted as unreadable, and it never lands as a draft task.
    /// </summary>
    [Fact]
    public async Task The_maui_head_drops_a_retired_sprint_series_document()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("The MAUI head and its DPAPI credential store are Windows-only.");
            return;
        }

        using var provider = BuildMauiShaped(validateScopes: false);
        var id = Guid.NewGuid();
        var document = $$"""{"version":1,"id":"{{id:D}}","name":"Platform","repositories":["backlog"]}""";
        var change = new Backlog.Modules.Sync.Contracts.DataTransferObjects.TaskChange(
            id,
            new DateTimeOffset(2026, 10, 14, 9, 0, 0, TimeSpan.Zero),
            DeletedAt: null,
            new Backlog.Modules.Sync.Contracts.DataTransferObjects.TaskPayload(
                "Platform", document, "sprint-series", "draft", "medium", 0, null,
                new DateTimeOffset(2026, 10, 14, 9, 0, 0, TimeSpan.Zero),
                null, null, null, null, null, null, null, null, null, null, null,
                [], [], [], [], [], []));

        var merged = await provider.GetRequiredService<TaskFeedMerge>().ApplyAsync(
            [new Backlog.Modules.Sync.Contracts.DataTransferObjects.TaskChangeRecord(change, Guid.NewGuid(), 1)],
            TestContext.Current.CancellationToken);

        Assert.Equal(0, merged.Applied);
        Assert.Equal(0, merged.Skipped);
        Assert.Null(await provider
            .GetRequiredService<Backlog.Modules.Work.Tasks.ITaskRepository>()
            .GetIncludingDeletedAsync(id, TestContext.Current.CancellationToken));
    }

    /// <summary>
    /// The head keeps one My Day preferences store behind both ports (local ADR 0088
    /// §9), and the sync merge it composes hands a <c>my-day-preferences</c> document to
    /// it: the switch another desktop turned off reads off here, on the screen's port.
    /// </summary>
    [Fact]
    public async Task The_maui_head_takes_synced_my_day_preferences_into_its_one_store()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("The MAUI head and its DPAPI credential store are Windows-only.");
            return;
        }

        using var provider = BuildMauiShaped(validateScopes: false);
        var preferences = provider.GetRequiredService<IMyDayPreferences>();
        Assert.Same(preferences, provider.GetRequiredService<IMyDayPreferencesReplication>());
        Assert.True(preferences.ClearsOvernight);

        var stamp = new DateTimeOffset(2026, 10, 15, 8, 0, 0, TimeSpan.Zero);
        var change = MyDayReplicaDocuments.ToChange(
            new Backlog.Modules.Work.Contracts.Tasks.DataTransferObjects.MyDayPreferencesCopyDto(
                """{"updatedAt":"2026-10-15T08:00:00Z","clearsOvernight":false}""", stamp));

        var merged = await provider.GetRequiredService<TaskFeedMerge>().ApplyAsync(
            [new Backlog.Modules.Sync.Contracts.DataTransferObjects.TaskChangeRecord(change, Guid.NewGuid(), 1)],
            TestContext.Current.CancellationToken);

        Assert.Equal(1, merged.Applied);
        Assert.False(preferences.ClearsOvernight);
    }

    /// <summary>
    /// The head keeps one iteration settings store behind the screens' port and the
    /// replication port (local ADR 0088 §10), so the length the Goals view sets is the
    /// document the sync sends — and it is seeded from the shell navigation file an
    /// earlier build kept the choice in (§5).
    /// </summary>
    [Fact]
    public async Task The_maui_head_keeps_the_iteration_in_its_one_synced_store()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("The MAUI head and its DPAPI credential store are Windows-only.");
            return;
        }

        using var provider = BuildMauiShaped(validateScopes: false);
        var store = provider.GetRequiredService<IterationSettingsStore>();
        Assert.Same(store, provider.GetRequiredService<Backlog.Modules.Work.Contracts.Goals.Services.IIterationSettingsReplication>());
        Assert.Null(await ((Backlog.Modules.Work.Contracts.Goals.Services.IIterationSettingsReplication)store).ReadAsync(TestContext.Current.CancellationToken));

        provider.GetRequiredService<Backlog.Modules.Work.Contracts.Goals.Services.IIterationSettings>()
            .SetLength(Backlog.Modules.Work.Contracts.Goals.IterationLength.TwoWeeks, new DateOnly(2026, 10, 21));

        Assert.Equal(new IterationChoice("two-weeks", new DateOnly(2026, 10, 19)), store.Choice);
        Assert.Equal(_temp.Combine(IterationSettingsStore.FileName), store.SettingsPath);
    }

    /// <summary>
    /// The sync merge the head composes hands an <c>iteration-settings</c> document to
    /// its one store (local ADR 0088 §2): two weeks chosen on another desktop reads as
    /// two weeks here, on the screens' port.
    /// </summary>
    [Fact]
    public async Task The_maui_head_takes_synced_iteration_settings_into_its_one_store()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("The MAUI head and its DPAPI credential store are Windows-only.");
            return;
        }

        using var provider = BuildMauiShaped(validateScopes: false);
        var settings = provider.GetRequiredService<Backlog.Modules.Work.Contracts.Goals.Services.IIterationSettings>();
        Assert.Equal(Backlog.Modules.Work.Contracts.Goals.IterationLength.Week, settings.Length);

        var stamp = new DateTimeOffset(2026, 10, 20, 8, 0, 0, TimeSpan.Zero);
        var change = IterationReplicaDocuments.ToChange(
            new Backlog.Modules.Work.Contracts.Goals.DataTransferObjects.IterationSettingsCopyDto(
                """{"updatedAt":"2026-10-20T08:00:00Z","length":"two-weeks","twoWeekStart":"2026-10-19"}""", stamp));

        var merged = await provider.GetRequiredService<TaskFeedMerge>().ApplyAsync(
            [new Backlog.Modules.Sync.Contracts.DataTransferObjects.TaskChangeRecord(change, Guid.NewGuid(), 1)],
            TestContext.Current.CancellationToken);

        Assert.Equal(1, merged.Applied);
        Assert.Equal(Backlog.Modules.Work.Contracts.Goals.IterationLength.TwoWeeks, settings.Length);
        Assert.Equal(new DateOnly(2026, 10, 19), settings.TwoWeekStart);
    }

    /// <summary>
    /// The sync merge the head composes hands an <c>event-attachment-request</c> the phone wrote
    /// to Events once the <c>events</c> area is on (<c>.devbook/domain/events/domain.md#attachment-request</c>):
    /// the event gains the Talk note under its title, and the request waits to be retired. With
    /// the area off the same request is held.
    /// </summary>
    [Fact]
    public async Task The_maui_head_attaches_a_talk_note_the_phone_asked_for_while_the_events_area_is_on()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("The MAUI head and its DPAPI credential store are Windows-only.");
            return;
        }

        var ct = TestContext.Current.CancellationToken;
        using var provider = BuildMauiShaped(validateScopes: false);
        var spotted = await provider.GetRequiredService<Backlog.SharedKernel.Handlers.ICommandHandler<Backlog.Modules.Events.Contracts.SpotKnowledgeEvent.Command, JSdotNet.Results.Result<Backlog.Modules.Events.Contracts.SpotKnowledgeEvent.Response>>>()
            .Handle(new Backlog.Modules.Events.Contracts.SpotKnowledgeEvent.Command("Techorama 2026", null, null, null, null, null, null), ct);
        var noteId = Guid.NewGuid();
        var change = Backlog.Modules.Sync.Contracts.DataTransferObjects.KnowledgeEvents.EventAttachmentReplicaDocuments.ToChange(
            new Backlog.Modules.Sync.Contracts.DataTransferObjects.KnowledgeEvents.EventAttachmentRequestDto(Guid.NewGuid(), Assert.IsType<JSdotNet.Results.Ok<Backlog.Modules.Events.Contracts.SpotKnowledgeEvent.Response>>(spotted.Value).Value.EventId, noteId, "Keynote"),
            new DateTimeOffset(2026, 10, 27, 9, 40, 0, TimeSpan.Zero));
        var record = new Backlog.Modules.Sync.Contracts.DataTransferObjects.TaskChangeRecord(change, Guid.NewGuid(), 1);

        var features = provider.GetRequiredService<Backlog.SharedKernel.IAppFeatureSettings>();
        Assert.Null(features.SetEnabled(Backlog.Modules.Events.Contracts.EventsFeatures.Events, false));
        var held = await provider.GetRequiredService<TaskFeedMerge>().ApplyAsync([record], ct);

        // Kept in the head's per-installation folder, so a restart before the area is on again
        // still applies it.
        var store = provider.GetRequiredService<Backlog.Modules.Sync.Adapters.KnowledgeEvents.IHeldAttachmentRequestStore>();
        Assert.Equal(change.Id, Assert.Single(store.ReadAll()).Id);
        Assert.True(File.Exists(_temp.Combine("held-attachment-requests.json")));

        Assert.Null(features.SetEnabled(Backlog.Modules.Events.Contracts.EventsFeatures.Events, true));
        var merged = await provider.GetRequiredService<TaskFeedMerge>().ApplyAsync([record], ct);

        Assert.Equal(0, held.Applied);
        Assert.Equal(1, merged.Applied);
        Assert.Empty(store.ReadAll());
        var copy = Assert.Single(await provider.GetRequiredService<Backlog.Modules.Events.Contracts.Services.IKnowledgeEventReplication>()
            .ListEventsChangedSinceAsync(DateTimeOffset.MinValue, ct));
        var link = Assert.Single(copy.Notes);
        Assert.Equal((Backlog.Modules.Events.Contracts.NoteLinkKind.Talk, noteId.ToString("D"), "Keynote"), (link.Kind, link.Reference, link.Title));
        Assert.Equal(change.Id, Assert.Single(provider.GetRequiredService<PhoneRequestRetirements>().Waiting()).Id);
    }

    /// <summary>
    /// <c>add_knowledge_event</c> in this head: its tool is built out of a scope the way
    /// the MCP listener's forwarding builds it, from its own use case's handler, and the
    /// event it adds reaches an Events pane open in another scope, a window's, on that pane's
    /// <c>Changed</c> — the one notice an MCP write has to reach an open page by.
    /// </summary>
    [Fact]
    public async Task The_maui_head_builds_the_events_tool_and_an_open_events_pane_hears_what_it_adds()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("The MAUI head and its DPAPI credential store are Windows-only.");
            return;
        }

        var ct = TestContext.Current.CancellationToken;
        using var provider = BuildMauiShaped(validateScopes: true);
        using var window = provider.CreateScope();
        using var request = provider.CreateScope();
        var pane = window.ServiceProvider.GetRequiredService<Backlog.Modules.Events.UI.EventsDesktopState>();
        var heard = 0;
        pane.Changed += () => Interlocked.Increment(ref heard);

        var tools = ActivatorUtilities.CreateInstance<Backlog.Modules.Events.AddKnowledgeEventForAgent.Tool>(request.ServiceProvider);
        var added = await tools.AddAsync("Techorama Belgium 2027", series: "Techorama", start: "2027-05-18", cancellationToken: ct);

        Assert.Equal(1, Volatile.Read(ref heard));
        Assert.Equal(("Spotted", "2027-05-18", "Typed"), (added.State, added.Start, added.DateSource));
        Assert.Contains((await pane.ListAsync(ct)).SelectMany(group => group.Events), listed => listed.Id == added.Id);
    }

    /// <summary>
    /// The roadmap's actual hours are answered by the adapter over the agent activity,
    /// and one instance serves every window, as the activity source it reads does.
    /// </summary>
    [Fact]
    public void The_maui_head_answers_the_roadmaps_actual_hours_from_agent_activity()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("The MAUI head and its DPAPI credential store are Windows-only.");
            return;
        }

        using var provider = BuildMauiShaped(validateScopes: false);
        using var scope = provider.CreateScope();

        var hours = provider.GetRequiredService<IRoadmapActualHours>();

        Assert.IsType<RoadmapActualHours>(hours);
        Assert.Same(hours, scope.ServiceProvider.GetRequiredService<IRoadmapActualHours>());
    }

    /// <summary>
    /// The Dashboard's hours worked are answered by the adapter over the same agent
    /// activity (local ADR 0096 §11), one instance for every window, and the module's
    /// derivation over it resolves in a window's scope.
    /// </summary>
    [Fact]
    public void The_maui_head_answers_the_dashboards_hours_worked_from_agent_activity()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("The MAUI head and its DPAPI credential store are Windows-only.");
            return;
        }

        using var provider = BuildMauiShaped(validateScopes: false);
        using var scope = provider.CreateScope();

        var hours = provider.GetRequiredService<IHoursWorkedSource>();

        Assert.IsType<AgentActivityHoursWorkedSource>(hours);
        Assert.Same(hours, scope.ServiceProvider.GetRequiredService<IHoursWorkedSource>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<IHoursWorkedInsights>());
    }

    /// <summary>
    /// The two ports the head forwards to a registration of another project's
    /// (local ADR 0085 §8): Sync's GitHub settings replication, answered by
    /// Repositories' Sync/ folder over the one settings store, and the devbook database
    /// refresher the Brain watches through, which must be the very refresher the
    /// Devbook panes rebuild with. The sync client takes the replication port as
    /// optional, so a head that dropped <c>AddRepositoriesSync()</c> would
    /// build, start and quietly stop carrying the registry between devices; and a
    /// second refresher would watch the Brain with nobody reading what it built.
    /// </summary>
    [Fact]
    public void The_maui_head_composes_the_github_settings_replication_and_forwards_the_devbook_refresher()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("The MAUI head and its DPAPI credential store are Windows-only.");
            return;
        }

        using var provider = BuildMauiShaped(validateScopes: true);

        ForwardedPorts.AssertComposed(provider);
    }

    /// <summary>
    /// Every service the head's inline Devbook block used to register still resolves,
    /// now that <c>AddDevbookModule</c> registers them through the shared composition —
    /// and this head's choices survive the move: the domain store is one object per
    /// window, and the Copilot launcher behind the Devbook offers is the one that
    /// starts the CLI.
    /// </summary>
    [Fact]
    public void The_maui_head_resolves_every_devbook_service()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("The MAUI head and its DPAPI credential store are Windows-only.");
            return;
        }

        using var provider = BuildMauiShaped(validateScopes: false);
        using var first = provider.CreateScope();
        using var second = provider.CreateScope();

        foreach (var service in DevbookModuleServices.All)
        {
            Assert.NotNull(first.ServiceProvider.GetRequiredService(service));
        }

        Assert.NotSame(
            first.ServiceProvider.GetRequiredService<DomainDevbookStore>(),
            second.ServiceProvider.GetRequiredService<DomainDevbookStore>());

        // One file per repository keeps both, so one instance answers both ports:
        // two would each rewrite the file without the other's half.
        Assert.Same(
            provider.GetRequiredService<IDevbookSubjectStateStore>(),
            provider.GetRequiredService<IDevbookSyncDirectionStore>());
        Assert.IsType<ProcessCopilotCliLauncher>(provider.GetRequiredService<ICopilotCliLauncher>());
    }

    /// <summary>
    /// The Brain beside the repositories (local ADR 0092 §1 and §9): its source is a
    /// port of its own over the Brain setting, the one repository folder source is
    /// still the repository's, and the watch that ties the setting to the refresher
    /// resolves and follows the setting once started.
    /// </summary>
    [Fact]
    public void The_maui_head_composes_the_brain_beside_the_repository_devbook()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("The MAUI head and its DPAPI credential store are Windows-only.");
            return;
        }

        using var provider = BuildMauiShaped(validateScopes: false);

        var brain = provider.GetRequiredService<IBrainFolderSource>();
        Assert.IsType<BrainFolderSource>(brain);
        Assert.IsType<DevbookFolderSource>(provider.GetRequiredService<IDevbookFolderSource>());
        Assert.Single(provider.GetServices<IDevbookFolderSource>());

        var folder = _temp.Combine("Brain");
        Assert.Null(provider.GetRequiredService<IBrainSettings>().TrySetBrainFolder(folder));
        Assert.Equal(folder, brain.BrainRoot);

        var watch = provider.GetRequiredService<BrainFolderWatch>();
        Assert.Same(watch, provider.GetRequiredService<BrainFolderWatch>());
        watch.Start();
        Assert.Equal(folder, watch.WatchedRoot);

        // Show hidden is the device's, kept beside show archived in the shell's
        // navigation file, never in the Brain folder or its setting.
        var showHidden = provider.GetRequiredService<IBrainShowHidden>();
        Assert.IsType<BrainShowHidden>(showHidden);
        Assert.Same(showHidden, provider.GetRequiredService<IBrainShowHidden>());
        showHidden.SetShown(true);
        Assert.True(provider.GetRequiredService<ShellNavigationStore>().BrainHiddenShown);
    }

    [SupportedOSPlatform("windows")]
    private ServiceProvider BuildMauiShaped(bool validateScopes) =>
        BuildMauiShapedServices().BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateOnBuild = true,
            ValidateScopes = validateScopes
        });

    [SupportedOSPlatform("windows")]
    private IServiceCollection BuildMauiShapedServices() => MauiShapedServices(_temp.Path);

    /// <summary>The MAUI head's container as <c>MauiProgram</c> composes it, every
    /// per-user file under <paramref name="appData"/>; shared with
    /// <see cref="SurfaceWindowPagesTests"/>, which serves pages over it.</summary>
    [SupportedOSPlatform("windows")]
    internal static IServiceCollection MauiShapedServices(string appData)
    {
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { DisableDefaults = true });
        builder.AddServiceDefaults();

        builder.Services.AddDesktopComposition(new DesktopCompositionOptions
        {
            DeviceIdentity = new DeviceIdentityStore(Path.Combine(appData, "device.json")),
            DeviceCredentialStore = _ => new DpapiDeviceCredentialStore(Path.Combine(appData, "device-credential.json")),
            // A name of the test's own: nothing here signs, but nothing here may ever
            // open the installed app's key either.
            DeviceKeyStore = _ => new CngDeviceKeyStore("Backlog.Sync.DeviceKey.CompositionTests"),
            TaskSyncStateStore = _ => new FileTaskSyncStateStore(Path.Combine(appData, "task-sync-state.json")),
            SessionSyncFolder = appData,
            AnnotationSyncFolder = appData,
            BackupStatePath = Path.Combine(appData, "backup-state.json"),
            DevPcSettingsPath = Path.Combine(appData, "DevPCs", "settings.json"),
            McpAuditLogPath = Path.Combine(appData, "mcp-audit.db"),
            SyncServiceSettingsPath = Path.Combine(appData, "sync-service.json"),
            FeatureSettings = _ => new AppFeatureSettingsStore(AppFeatures.All, Path.Combine(appData, "features.json")),
            WorkingHoursSettings = _ => new WorkingHoursSettingsStore(Path.Combine(appData, "working-hours.json")),
            UsageResetSettings = _ => new UsageResetSettingsStore(Path.Combine(appData, "usage-reset.json")),
            SpendBudgetSettings = _ => new SpendBudgetSettingsStore(Path.Combine(appData, "spend-budgets.json")),
            PlanningVelocitySettings = sp => new PlanningVelocitySettingsStore(
                Path.Combine(appData, "planning-velocity.json"),
                time: null,
                sp.GetRequiredService<WorkingHoursSettingsStore>()),
            MyDayPreferences = _ => new MyDayPreferencesStore(Path.Combine(appData, MyDayPreferencesStore.FileName)),
            IterationSettings = sp => new IterationSettingsStore(
                Path.Combine(appData, IterationSettingsStore.FileName)),
            ShellNavigation = _ => new ShellNavigationStore(Path.Combine(appData, ShellNavigationStore.FileName)),
            CaptureSourceSettings = _ => new CaptureSourcesSettingsStore(Path.Combine(appData, "capture-sources.json")),
            CaptureRunLog = _ => new CaptureRunLogStore(Path.Combine(appData, "capture-runs.json")),
            CaptureTargetLedger = _ => new CaptureTargetLedgerStore(Path.Combine(appData, "capture-targets.json")),
            ConnectedTargets = _ => new ConnectedTargetsSettingsStore(Path.Combine(appData, "connected-targets.json")),
            SpecManagerTokenStore = _ => new DpapiSpecManagerTokenStore(Path.Combine(appData, "spec-manager-credentials.json")),
            InboxRoutingRules = _ => new InboxRoutingRulesStore(Path.Combine(appData, "inbox-routing-rules.json")),
            GitHubSettings = root => new GitHubSettingsStore(Path.Combine(appData, "github.settings.json"), root),
            PullRequestPins = _ => new PullRequestPinsStore(Path.Combine(appData, "pull-request-pins.json")),
            ClaudeSettings = _ => new ClaudeSettingsStore(Path.Combine(appData, "claude.settings.json")),
            AzureMapsSettings = _ => new Backlog.Modules.Events.AzureMaps.AzureMapsSettingsStore(Path.Combine(appData, "azure-maps.json")),
            BrainSettings = _ => new BrainSettingsStore(Path.Combine(appData, BrainSettingsStore.FileName)),
            FolderEditorLauncher = _ => new VsCodeFolderEditorLauncher(),
            // MsixAppUpdateService is the head's and compiled for Windows only.
            AppUpdateService = _ => new UnsupportedAppUpdateService(),
            CopilotCliLauncher = _ => new ProcessCopilotCliLauncher(),
            DevToolService = sp =>
            {
                var machine = sp.GetRequiredService<Backlog.Modules.Sessions.Contracts.IMachineRegistry>().Current;
                return new DevToolService(
                    DevToolConfigurationPaths.CatalogPathUnder(sp.GetRequiredService<ITaskStore>().RootDirectory),
                    sp.GetService<ILogger<DevToolService>>())
                {
                    Pc = new PcFolder(machine.Id.ToString(), machine.Name)
                };
            },
            SessionRepositoryResolver = sp => new SettingsSessionRepositoryResolver(sp.GetRequiredService<GitHubSettingsStore>()),
            WindowStateLifetime = ServiceLifetime.Scoped
        });

        // The workspace store the composition registers reads the real per-user
        // settings; the container is the subject here, not the person's workspace,
        // so a later registration points it at a folder of the test's own.
        builder.Services.AddSingleton(new WorkspaceSettingsStore(appData, Path.Combine(appData, "settings.json"), _ => null));

        AddMauiHeadRegistrations(builder.Services);

        return builder.Services;
    }

    /// <summary>What <c>MauiProgram</c> registers beside the shared composition: the
    /// MCP endpoint the tools adapter reads, the notification centre's request channel,
    /// the pop-out pages' link tokens, and the cost client. There is no Devbook
    /// block here: <c>AddDesktopComposition</c> calls <c>AddDevbookModule</c>,
    /// so neither the head nor this restatement of it registers one.</summary>
    private static void AddMauiHeadRegistrations(IServiceCollection services)
    {
        // DesktopMcpEndpointSource over McpServerWorker is the head's own; the
        // stand-in answers the same port so the tools adapter can be composed.
        services.TryAddSingleton<IMcpEndpointSource>(new SwitchedOffMcpEndpoint());
        services.TryAddSingleton<IBacklogClaudeRegistrar>(sp => new BacklogClaudeRegistrar(
            sp.GetRequiredService<IMcpEndpointSource>(),
            sp.GetRequiredService<WorkspaceSettingsStore>(),
            AskBacklogHook.PathUnder(WorkspaceSettingsStore.DefaultAppDataDirectory)));

        // The channel a press on a Windows notification opens the centre through,
        // registered by the head beside WindowsAppNotifications.
        services.TryAddSingleton<Backlog.Modules.Notifications.UI.NotificationCentreRequests>();

        // The link tokens the MCP listener admits a browser to its pop-out pages by,
        // registered by the head beside McpServerWorker (local ADR 0098 §10).
        services.TryAddSingleton<Backlog.Channel.Mcp.WindowLinkTokens>();

        // What open_window opens and links to, registered by the head beside them: no
        // OS window can open in a test, so its windows are a stand-in; the link names
        // the port the listener is configured on.
        services.TryAddSingleton<Backlog.Infrastructure.Mcp.ISurfaceWindowHost>(sp => new Backlog.Channel.Mcp.DesktopSurfaceWindowHost(
            new NoShellWindows().OpenAsync,
            sp.GetRequiredService<Backlog.Channel.Mcp.WindowLinkTokens>(),
            () => sp.GetRequiredService<WorkspaceSettingsStore>().McpServerPort,
            sp.GetService<Microsoft.Extensions.Logging.ILogger<Backlog.Channel.Mcp.DesktopSurfaceWindowHost>>()));
    }

    /// <summary>The head's windows, which a test cannot open.</summary>
    // Differs from RecordingShellWindows: answers every open as not built and records nothing.
    private sealed class NoShellWindows : Backlog.Desktop.UI.Shell.IShellWindows
    {
        public void Open(string surfaceId, IReadOnlyDictionary<string, string>? query = null)
        {
        }

        public Task<bool> OpenAsync(string surfaceId, IReadOnlyDictionary<string, string>? query = null) => Task.FromResult(false);

        public void Close(string windowKey)
        {
        }

        public void SetTitle(string windowKey, string title)
        {
        }

        public void ActivateMainWindow()
        {
        }
    }

    private sealed class SwitchedOffMcpEndpoint : IMcpEndpointSource
    {
        public bool Enabled => false;

        public int Port => 0;

        public string? Unavailable => null;

        public bool IsListening => false;

        public Uri? Endpoint => null;

        public string? SetPort(int port) => null;

        public void Retry()
        {
        }

        public event Action? Changed
        {
            add { }
            remove { }
        }

        public string EnsureToken() => string.Empty;

        public string? CurrentToken => null;
    }
}
