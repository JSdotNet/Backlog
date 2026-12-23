using Backlog.Channel.Mcp;
using Backlog.Desktop.Composition;
using Backlog.Desktop.Mcp;
using Backlog.Desktop.Services;
using Backlog.Desktop.UI.Mcp;
using Backlog.Desktop.UI.Shell;
using Backlog.Aspire.ServiceDefaults;
using Backlog.Modules.Work.Tasks;
using Backlog.Modules.Work.Tasks.Services;
using Backlog.SharedKernel;
using Backlog.SharedKernel.Mcp;
using Backlog.Modules.Brain.Contracts;
using Backlog.Modules.DevPc.Contracts;
using Backlog.Modules.Sessions.Contracts;
using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.Modules.Events.AzureMaps;
using Backlog.Modules.Brain.Extensions;
using Backlog.Modules.Brain.FileSystem;
using Backlog.Modules.Brain.Storage;
using Backlog.Infrastructure.Claude;
using Backlog.Infrastructure.Copilot;
using Backlog.Infrastructure.FileSystem;
using Backlog.Modules.Work.Goals.FileSystem;
using Backlog.Infrastructure.FileSystem.Logging;
using Backlog.Infrastructure.GitHub;
using Backlog.Modules.Sessions.GitHub;
using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Devbook.Storage;
using Backlog.Modules.DevPc.Cli;
using Backlog.Modules.Work.SpecManager;
using Backlog.Modules.Sync.Adapters;
using Backlog.Modules.Sync.Adapters.Annotations;
using Backlog.Modules.Sync.Adapters.Sessions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Backlog.Modules.Capture.FileSystem;
using Backlog.Modules.Inbox.FileSystem;
using Backlog.Modules.Insights.FileSystem;
using Backlog.Modules.Work.FileSystem;
using Backlog.Modules.Sessions.FileSystem;

namespace Backlog.Desktop;

public static partial class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
#if DEBUG
        // A release build exposes no CDP port: a script driving the window through it could
        // otherwise answer an in-window Windows Hello check from the five minutes one
        // confirmation holds (local ADR 0093 §17).
        ConfigureWebView2RemoteDebugging();
#endif

        // Before any store exists over the AppData folder: a packaged install
        // that was writing into its redirected LocalCache until the manifest
        // opted out finds its state in the folder the app names, not an empty one.
        var adoption = PackagedAppDataAdoption.Run();

        var builder = MauiApp.CreateBuilder();
        builder
            .UseMauiApp<App>()
            .ConfigureFonts(fonts =>
            {
                fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
            })
            .ConfigureMauiHandlers(handlers =>
            {
#if WINDOWS
                // A popped-out window's title bar toggles (local ADR 0098 §6).
                handlers.AddHandler<CaptionToggle, CaptionToggleHandler>();
#endif
            });

        builder.Services.AddMauiBlazorWebView();
        builder.AddServiceDefaults();
        // The one log sink an installed build has. The sync and backup workers
        // catch whatever a cycle throws, put one sentence on screen and write the
        // exception to the log - and until this line the installed app had no
        // log, only the Debug provider below, which is compiled out of it. A
        // second PC reporting "could not be reached, try again in a moment" with
        // nothing anywhere to say why is what this fixes. Under the workspace's
        // own app-data folder - Backlog.Debug for a debug head, Backlog for the
        // installed one - so a checkout run beside the installed app never writes
        // into its file; the Settings page says where.
        builder.Logging.AddFileLogging(Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            WorkspaceSettingsStore.DefaultAppDataFolderName,
            "logs"));
        // Everything this head composes alike with the web harness: every module,
        // adapter and settings page, in one place both call so the two
        // cannot drift. What follows the call is this head's own.
        //
        // The per-machine files go under the workspace's own app-data folder -
        // Backlog.Debug for a debug head, Backlog for the installed one - like the log
        // above, so a checkout run beside a paired installed app starts unpaired
        // rather than syncing as that device. The watermark and cursor describe how
        // far *this machine* has got, which is why they are never in the workspace
        // root (ADR 0087). The per-user settings stores take their own per-user files.
        var appData = WorkspaceSettingsStore.DefaultAppDataDirectory;
        builder.Services.AddDesktopComposition(new DesktopCompositionOptions
        {
            // Constructed here, at startup, rather than handed to the container as a
            // factory: the identity belongs to the installation, not to whichever
            // surface first asks for it, so device.json exists from the first start
            // whether or not Insights or Sessions is ever opened — the pairing
            // that ADR 0087 attaches to this id will need it before any pane does.
            // Constructed rather than resolved for a second reason: the store offers
            // three public constructors, and letting the container choose between
            // them would make which file the real installation writes to depend on a
            // rule nobody reading this line can see.
            DeviceIdentity = new DeviceIdentityStore(),
            // DPAPI is the store ADR 0087 asks for on Windows, and this head is the
            // Windows one; the credential belongs to this machine and not to the
            // workspace.
            DeviceCredentialStore = _ => new DpapiDeviceCredentialStore(Path.Combine(appData, "device-credential.json")),
            // The device key (local ADR 0093 §16): non-exportable CNG, TPM first, with the
            // software provider as the fallback the Devices page warns about.
            DeviceKeyStore = sp => new CngDeviceKeyStore(log: sp.GetService<ILogger<CngDeviceKeyStore>>()),
            // Plaintext because neither value is a secret.
            TaskSyncStateStore = _ => new FileTaskSyncStateStore(Path.Combine(appData, "task-sync-state.json")),
            SessionSyncFolder = appData,
            AnnotationSyncFolder = appData,
            BackupStatePath = Path.Combine(appData, "backup-state.json"),
            // The MCP audit log, per installation and never in the workspace root.
            McpAuditLogPath = Path.Combine(appData, "mcp-audit.db"),
            // The MCP grants, copied into every agent checkpoint (local ADR 0086 §12): an
            // agent holding agents:grant writes them. This head's alone (ADR 0093 §20).
            CheckpointedHeadFiles = new[] { Path.Combine(appData, FileMcpGrantStore.FileName) },
            // The URL on the Settings page, per machine and never in the workspace.
            SyncServiceSettingsPath = Path.Combine(appData, "sync-service.json"),
            // The catalog is the shell's product copy; the store is the adapter that
            // remembers the choices. Composing the two is the host's job.
            FeatureSettings = _ => new AppFeatureSettingsStore(AppFeatures.All),
            WorkingHoursSettings = _ => new WorkingHoursSettingsStore(),
            UsageResetSettings = _ => new UsageResetSettingsStore(),
            SpendBudgetSettings = _ => new SpendBudgetSettingsStore(),
            // The pace document carries the device's working week (local ADR 0096), and
            // the Roadmap's Days off presses block a day in it.
            PlanningVelocitySettings = sp => new PlanningVelocitySettingsStore(sp.GetRequiredService<WorkingHoursSettingsStore>()),
            // %LOCALAPPDATA%\Backlog\my-day-preferences.json, beside the pace (local ADR 0088 §9).
            MyDayPreferences = _ => new MyDayPreferencesStore(),
            // %LOCALAPPDATA%\Backlog\iteration-settings.json (local ADR 0088 §10).
            IterationSettings = _ => new IterationSettingsStore(),
            // The head's own app-data folder, like the log and the per-machine files:
            // a Debug head restoring and writing the installed app's last surface
            // would move the installed app's windows about.
            ShellNavigation = _ => new ShellNavigationStore(Path.Combine(appData, ShellNavigationStore.FileName)),
            CaptureSourceSettings = _ => new CaptureSourcesSettingsStore(),
            CaptureRunLog = _ => new CaptureRunLogStore(),
            CaptureTargetLedger = _ => new CaptureTargetLedgerStore(),
            ConnectedTargets = _ => new ConnectedTargetsSettingsStore(),
            // A refresh token is a secret, so DPAPI, beside github.json under the
            // per-user Backlog folder; the connected targets above stay plain text.
            SpecManagerTokenStore = _ => new DpapiSpecManagerTokenStore(),
            // The SpecManager section, bound by the composition (inherited ADR 0003). The installed
            // app sets none and talks to the installation that ships.
            Configuration = builder.Configuration,
            InboxRoutingRules = _ => new InboxRoutingRulesStore(),
            GitHubSettings = root => new GitHubSettingsStore(GitHubSettingsStore.DefaultLocalPath, root),
            PullRequestPins = _ => new PullRequestPinsStore(),
            ClaudeSettings = _ => new ClaudeSettingsStore(),
            AzureMapsSettings = _ => new AzureMapsSettingsStore(),
            // The desktop head's tools adapter runs the CLIs over the shared tool list under
            // the task store's root, which this head works out so the module reads a path and
            // nothing of Work (local ADR 0103).
            DevToolService = sp => new DevToolService(
                DevToolConfigurationPaths.CatalogPathUnder(sp.GetRequiredService<ITaskStore>().RootDirectory),
                sp.GetService<ILogger<DevToolService>>())
            {
                // Sessions' Machine names the PC whose per-PC folder Dev PC keeps, by its
                // device identity (local ADR 0085 §3, local ADR 0103).
                Pc = PcFolderOf(sp.GetRequiredService<IMachineRegistry>().Current)
            },
            // The Dev PC app's own settings file (local ADR 0103 §5), its Debug build's apart
            // so a debug head does not move the installed pane's choices.
            DevPcSettingsPath = Path.Combine(Backlog.SharedKernel.Storage.AppDataPaths.LocalApplicationData, DevPcsFolderName, "settings.json"),
            // Beside settings.json in the same per-user folder, and never in the
            // Brain folder itself (local ADR 0092 §1).
            BrainSettings = _ => new BrainSettingsStore(Path.Combine(appData, BrainSettingsStore.FileName)),
            FolderEditorLauncher = _ => new VsCodeFolderEditorLauncher(),
            // The MSIX head can manage its own updates when packaged; it degrades to
            // an "unsupported" report when running unpackaged (e.g. Debug), so this is
            // safe to register unconditionally.
            AppUpdateService = sp => ActivatorUtilities.CreateInstance<MsixAppUpdateService>(sp),
            CopilotCliLauncher = _ => new ProcessCopilotCliLauncher(),
            SessionRepositoryResolver = sp => new SettingsSessionRepositoryResolver(sp.GetRequiredService<GitHubSettingsStore>()),
            RegisteredClones = sp => new SettingsSessionRepositoryResolver(sp.GetRequiredService<GitHubSettingsStore>()),
            // One set per window (local ADR 0098 §7): the panes' state, the save-state
            // band, the toast channel, the Report issue channel, the update window's
            // requests and the Devbook's domain store
            // live in the scope each window's BlazorWebView opens, the way the harness
            // keeps one per circuit. Data and change signals stay singletons, so a task
            // saved in one window reaches the others through ITaskChangeNotice. Nothing
            // resolved from the root may hold one of these; a Debug build validates
            // scopes below so a captive dependency fails at start.
            WindowStateLifetime = ServiceLifetime.Scoped
        });

        // The Devbook - its adapters and AddDevbookModule - is in the composition
        // above: its domain store is scoped to a window like the
        // rest of the window's state, and its Copilot offers start the CLI through
        // the launcher handed in there.

        // The loopback MCP listener local ADR 0093 §1 decided. TryAdd rather than
        // Add, the way AddTaskSyncClient registers its own worker: this head
        // composes it once and a second registration would be a second listener
        // fighting the first for one port. It takes the provider itself, because
        // the listener it builds has a container of its own and forwards every
        // port into this one rather than composing a second set of Tasks handlers.
        builder.Services.TryAddSingleton<McpServerWorker>();
        // The link tokens that admit a browser to the listener's pop-out pages
        // (local ADR 0098 §10): one set for the app's life, so a token minted by an
        // MCP tool is the one the listener redeems.
        builder.Services.TryAddSingleton<WindowLinkTokens>();
        // The MCP grants and the broker that mints their tokens (local ADR 0093 §10). This
        // head's alone: the web harness composes no store and no broker (§20), so its /mcp
        // has no grant path. mcp-grants.json sits in the head's app-data folder, Backlog.Debug
        // for a debug head. One McpGrantTokens for the app's life, because it holds the
        // signing key in memory: the broker mints with it and the listener validates with
        // it, and a second instance would refuse every token the first one signed.
        builder.Services.TryAddSingleton<IMcpGrantStore>(_ => new FileMcpGrantStore(Path.Combine(appData, FileMcpGrantStore.FileName)));
        // The agents' requests for access beside them (local ADR 0093 §12): a registration's grant
        // is pending, and mints nothing, while its request is open.
        builder.Services.TryAddSingleton<IMcpAccessRequestStore>(_ => new FileMcpAccessRequestStore(Path.Combine(appData, FileMcpAccessRequestStore.FileName)));
        builder.Services.TryAddSingleton(sp => new McpGrantTokens(
            sp.GetRequiredService<IMcpGrantStore>(),
            TimeProvider.System,
            sp.GetRequiredService<IMcpAccessRequestStore>()));
        // Allow asks for Windows Hello (§17), and the desk that holds a request to its limits
        // opens the request window over these windows and raises its notification (ADR 0039).
        // One confirmation holds five minutes for minting a pairing code and revoking a device.
        // Allow, agents:grant and widening the Unauthenticated row (§17), an agent's work:admin
        // call and a Refuse replayed at the next start ask every time (VerifyEveryTimeAsync).
        builder.Services.TryAddSingleton<IUserConsent>(sp => new RememberedUserConsent(
            new WindowsHelloUserConsent(sp.GetRequiredService<ShellWindows>()),
            TimeProvider.System));
        // Minting a pairing code, revoking a device and refusing one ask for the same Hello (§17). Only this
        // head composes it: the harness and the phone keep no step-up, so their pairing client
        // asks nothing.
        builder.Services.TryAddSingleton(sp => new DeviceStepUp(sp.GetRequiredService<IUserConsent>()));
        builder.Services.TryAddSingleton<IAgentRequestWindows>(sp => new ShellAgentRequestWindows(sp.GetRequiredService<IShellWindows>()));
        builder.Services.TryAddSingleton(sp => new McpAccessDesk(
            sp.GetRequiredService<IMcpGrantStore>(),
            sp.GetRequiredService<IMcpAccessRequestStore>(),
            sp.GetRequiredService<IUserConsent>(),
            TimeProvider.System,
            sp.GetRequiredService<IAgentRequestWindows>(),
            sp.GetService<Backlog.Modules.Notifications.Contracts.NotificationPublishing>(),
            sp.GetService<ILogger<McpAccessDesk>>(),
            sp.GetService<IMcpAuditLog>()));
        builder.Services.TryAddSingleton<IAgentAccessRequests>(sp => sp.GetRequiredService<McpAccessDesk>());
        // The request window and the Agents card answer through the same desk, by its port.
        builder.Services.TryAddSingleton<IMcpAccessDesk>(sp => sp.GetRequiredService<McpAccessDesk>());
        // The agents:grant tools answer through the same desk, under the same lock, so a granter
        // agent and the person never both answer one request (§12).
        builder.Services.TryAddSingleton<IAgentGrants>(sp => sp.GetRequiredService<McpAccessDesk>());
        builder.Services.TryAddSingleton(sp => new McpTokenBroker(
            sp.GetRequiredService<McpGrantTokens>(),
            sp.GetRequiredService<McpAccessDesk>(),
            sp.GetService<ILogger<McpTokenBroker>>()));
        // The head's windows (local ADR 0098 §6): the main one App asks for, and every
        // surface popped out beside it. Twice over, so App reaches the concrete type
        // that makes the main window while every caller sees the port.
        // shell-windows.json in the head's own app-data folder - Backlog.Debug for a
        // debug head - beside shell-navigation.json: where each surface's last
        // popped-out window stood (local ADR 0098 §7). The head's own, since only its
        // windows have bounds.
        builder.Services.TryAddSingleton(_ => new ShellWindowStore(Path.Combine(appData, ShellWindowStore.FileName)));
        builder.Services.TryAddSingleton<ShellWindows>();
        builder.Services.TryAddSingleton<IShellWindows>(sp => sp.GetRequiredService<ShellWindows>());
        // What open_window opens and links to (local ADR 0098 §10): these windows, and a
        // tokenized link to the listener's page at the port it is listening on now, each
        // minted link logged without its token (local ADR 0093 §11).
        builder.Services.TryAddSingleton<ISurfaceWindowHost>(sp => new DesktopSurfaceWindowHost(
            sp.GetRequiredService<IShellWindows>().OpenAsync,
            sp.GetRequiredService<WindowLinkTokens>(),
            () => sp.GetService<McpServerWorker>()?.Address?.Port,
            sp.GetService<ILogger<DesktopSurfaceWindowHost>>()));
        // What a backlog:// link opens (local ADR 0098 §10): BacklogLinkInstance hands it
        // the link the app was launched with and every one redirected here later.
        builder.Services.TryAddSingleton<BacklogLinkActivation>();
        // Starting at sign-in (local ADR 0098 §8): the packaged head's MSIX startup
        // task, which an unpackaged build answers as unavailable.
        builder.Services.TryAddSingleton<IStartupRegistration, WindowsStartupRegistration>();
        // The header's Dev PCs link: the app through devpcs://, or its install page (local ADR 0103 §8).
        builder.Services.TryAddSingleton<IDevPcsLauncher, WindowsDevPcsLauncher>();
        // The Brain card's Browse: this head has a window to open the Windows
        // folder picker over, so it is the one host that registers one. One per
        // window, so it stands over the window whose Settings asked for it.
        builder.Services.TryAddScoped<IBrainFolderPicker, WindowsBrainFolderPicker>();

        // The owner's Windows app notifications (local ADR 0039, the notification centre's
        // plan entry), and the channel a press in one opens the shell's centre through.
        builder.Services.TryAddSingleton<Backlog.Modules.Notifications.UI.NotificationCentreRequests>();
        builder.Services.TryAddSingleton<WindowsAppNotifications>();
        // Whether the person is at this keyboard (local ADR 0094 §8): idle time and the screen
        // lock from Windows, the last prompt per session from the hook telemetry route, and
        // "away after" read from the workspace settings on every question. This head's
        // own, because only it can read Windows input; presence never leaves the desktop.
        builder.Services.TryAddSingleton<IInputActivity, WindowsInputActivity>();
        // This machine's CPU and free memory for a loop's capacity reading (local ADR 0094
        // §13). This head's own, as the input is; on every other head both read unavailable.
        builder.Services.TryAddSingleton<IMachineLoad, WindowsMachineLoad>();
        builder.Services.TryAddSingleton<IPresence>(sp =>
        {
            var settings = sp.GetRequiredService<WorkspacePresenceSettings>();
            return new Presence(
                sp.GetRequiredService<IInputActivity>(),
                sp.GetRequiredService<SessionPrompts>(),
                () => settings.Presence.AwayAfter);
        });
        // What the tools pane asks about that server: the port, the address it
        // makes, and whether the socket was taken. Beside the worker
        // because it reads it — and through a Func, so that resolving the tool
        // service is never what constructs the worker and binds the port. The
        // line below is where that is meant to happen, after Build().
        builder.Services.TryAddSingleton<IMcpEndpointSource>(sp => new DesktopMcpEndpointSource(
            sp.GetRequiredService<WorkspaceSettingsStore>(),
            sp.GetRequiredService<McpServerWorker>));
        // And where the same listener receives Claude Code's telemetry (local ADR
        // 0093 §8), for the Settings page that says what to paste into Claude Code.
        builder.Services.TryAddSingleton<IClaudeCodeTelemetryEndpoint>(sp =>
            new DesktopClaudeCodeTelemetryEndpoint(
                sp.GetRequiredService<IMcpEndpointSource>(),
                sp.GetRequiredService<WorkspaceSettingsStore>()));
        // Backlog's own registration in this user's and each herdr account's Claude folder, which
        // Settings › MCP server writes (local ADR 0103); its hooks run the script this build installs.
        builder.Services.TryAddSingleton<IBacklogClaudeRegistrar>(sp => new BacklogClaudeRegistrar(
            sp.GetRequiredService<IMcpEndpointSource>(),
            sp.GetRequiredService<WorkspaceSettingsStore>(),
            AskBacklogHook.PathUnder(WorkspaceSettingsStore.DefaultAppDataDirectory)));

#if DEBUG
        builder.Services.AddBlazorWebViewDeveloperTools();
        builder.Logging.AddDebug();

        // Window state is scoped (above), so a singleton or a root resolution that
        // reaches it would hold one window's state for every window. Validated here,
        // where the provider is built, so a captive dependency fails at start in a
        // Debug build rather than leaking one window's toasts into another. Release
        // keeps MauiAppBuilder's own provider, unvalidated, as before.
        builder.ConfigureContainer(new DefaultServiceProviderFactory(new ServiceProviderOptions
        {
            ValidateScopes = true,
            ValidateOnBuild = true
        }));

        // Which worktree this window came from, for the header. Debug builds are
        // the ones run out of a checkout, often several at once; an installed
        // build registers nothing and the header shows the version.
        if (DevelopmentWorkspace.Current is { } workspace)
        {
            builder.Services.AddSingleton(new DevelopmentWorkspaceLabel(workspace));
        }
#endif

        // What this head composed, for the MCP listener's pop-out pages (local ADR
        // 0098 §10): a page served there renders this head's panes, and the listener
        // forwards whatever they inject into this container rather than composing a
        // second one. Last, so the snapshot holds every registration above.
        // An array, not a collection expression: CsWinRT's analyzer (CsWinRT1032) refuses
        // one that targets a read-only interface, whose concrete type it cannot see.
        builder.Services.AddSingleton(new DesktopServiceRegistrations(builder.Services.ToArray()));

        var app = builder.Build();

        adoption.Log(app.Services.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(PackagedAppDataAdoption)));

        // The background sync loop, asked for once and then left alone. A
        // singleton nobody resolves is a singleton that never runs, and this one
        // is nothing but a constructor that starts a timer - so without this line
        // task replication would happen only while somebody had the Devices
        // settings panel open and was pressing the button. It is deliberately not
        // an IHostedService: this head has no generic host to start one. See
        // TaskSyncWorker for the whole of that reasoning.
        _ = app.Services.GetRequiredService<TaskSyncWorker>();

        // And session replication's own loop, for the same reason and with the
        // same failure if it is left out. A sibling rather than a second exchange
        // inside the worker above: see SessionSyncWorker for why one loop over two
        // independently switchable features would have to run whenever either was
        // on, and would give the two one shared error to report.
        _ = app.Services.GetRequiredService<SessionSyncWorker>();

        // And annotation replication's loop, the third sibling, on the same terms.
        _ = app.Services.GetRequiredService<AnnotationSyncWorker>();

        // And the outbox's dispatcher (local ADR 0086 §6), which runs a [Durable] event handler's
        // rows after their commands commit; it starts nothing while no durable handler is registered.
        app.Services.GetRequiredService<Backlog.Infrastructure.Sqlite.OutboxDispatcher>().Start();

        // And the journal's catch-up (local ADR 0092 §15): every journal note handed to the
        // Brain once on this start, so phone lines held back while no Brain was set, or an
        // append failed, reach their day without waiting for the phone's next line.
        app.Services.GetRequiredService<Backlog.Modules.Inbox.Services.InboxJournalCatchUp>().Start();

        // And devbook subject state's loop, the annotations' sibling, on the same terms.
        _ = app.Services.GetRequiredService<Backlog.Modules.Sync.Adapters.DevbookSubjects.DevbookSubjectSyncWorker>();

        // And factory configuration replication's loop (local ADR 0094 §22), on the same terms.
        _ = app.Services.GetRequiredService<Backlog.Modules.Sync.Adapters.FactoryConfigurations.FactoryConfigurationSyncWorker>();

        // And knowledge event replication's loop (local ADR 0101 §2), on the same terms.
        _ = app.Services.GetRequiredService<Backlog.Modules.Sync.Adapters.KnowledgeEvents.KnowledgeEventSyncWorker>();

        // And the one-time devbook import, on the same terms: it reads each repository's
        // default branch once into the two stores above, and a worker nobody resolves
        // imports nothing.
        _ = app.Services.GetRequiredService<Backlog.Desktop.UI.Devbook.DevbookImportWorker>();

        // And the notification exchange's loop (local ADR 0039), on the same terms.
        _ = app.Services.GetRequiredService<Backlog.Modules.Sync.Adapters.Notifications.NotificationSyncWorker>();

        // And its realtime nudge (local ADR 0039 §4): the Web PubSub socket that has the loop
        // above run at once when a reply lands, with the two-minute poll as its fallback.
        _ = app.Services.GetRequiredService<Backlog.Modules.Sync.Adapters.Notifications.NotificationNudgeListener>();

        // And the backlog.db bootstrap (local ADR 0086 §4): every context's tables set up in one
        // order, in the background. Each store still sets its own up on open, so nothing waits on it.
        _ = app.Services.GetRequiredService<Backlog.Infrastructure.Sqlite.SqliteBootstrapWorker>();

        // And the backup loop, on the same terms: a timer that only existed
        // while the Storage tab was open would miss every slot it was set for.
        _ = app.Services.GetRequiredService<BackupWorker>();

        // And the change journal's daily prune, for the same reason.
        _ = app.Services.GetRequiredService<ChangeHistoryWorker>();

        // And the linked task sync's timer, on the same terms: each connected
        // repository or product syncs on its own interval only while this exists.
        _ = app.Services.GetRequiredService<LinkedTaskSyncWorker>();

        // And the session queue's completion sweep (local ADR 0094 §3), on the same
        // terms: it closes a request whose entry or plan the person finished, at start
        // and after every task write.
        app.Services.GetRequiredService<SessionRequestCompletion>().QueueSweep();

        // And the Desktop clock of the Events area, on the same terms: it files a harvest task
        // the day after a Going event ends, at start and when the local day turns, and checks
        // the `events` flag itself, so it is resolved whether the area is on or off.
        _ = app.Services.GetRequiredService<Backlog.Modules.Events.Services.HarvestTaskWorker>();

        // And the spec-manager question source, on the same terms: while signed in to
        // spec-manager it holds the notification stream and brings the product's questions
        // in as notifications; a singleton nobody resolves asks nothing.
        _ = app.Services.GetRequiredService<Backlog.Modules.Work.SpecManager.Questions.SpecManagerQuestionSource>();

        // And the question relay's escalation timer (local ADR 0094 §8): it publishes a waiting
        // question still open in its session once the notify delay passes.
        _ = app.Services.GetRequiredService<Backlog.Modules.Sessions.QuestionRelayEscalation>();

        // And the schedule and loop alerts' sweep (local ADR 0094 §14): it raises an alert when a
        // schedule or a loop session needs the person and closes it once the cause clears.
        app.Services.GetRequiredService<Backlog.Modules.Sessions.SessionAlertPublisher>().Start();

        // And the run subject watch: an open Personal Validation question closes once its run's
        // pull request merged or closed, or its sessions are all archived, while the app runs.
        _ = app.Services.GetRequiredService<Backlog.Modules.Sessions.DeliveryRuns.RunSubjectWatch>();

        // And the ship flow's watch (local ADR 0094 §2): behind the factory flag, a run at Dark
        // that opened its pull request has its failing checks, stale branch and trusted review
        // comments queued as ship session requests, within its limits.
        _ = app.Services.GetRequiredService<Backlog.Modules.Factory.Shipping.ShipWatchTimer>();

        // And the parked-run watch: a run parked on a fact gate is resumed by a queued session
        // request once its fact clears (local ADR 0094 §2), while the app runs.
        _ = app.Services.GetRequiredService<Backlog.Modules.Factory.Gates.ParkedRunWatch>();

        // And the Windows notifications, before the notifications startup pass below: listening
        // first, so a notification that pass closes takes its Windows notification down with it.
        // Registered for presses before the first window, so a press that launched the app is
        // delivered once it is up, and raising one for every alert or question published from
        // here on.
        app.Services.GetRequiredService<WindowsAppNotifications>().Start();

        // Presence's input reading subscribes to the screen lock on construction, so it is
        // built now rather than at the first question: a lock before then would be missed.
        _ = app.Services.GetRequiredService<IInputActivity>();

        // And the notifications startup pass (local ADR 0039): it closes the open notifications
        // whose subject ended while the app was closed, and hands every stored answer no handler
        // took yet to its handler. Started on the thread pool, never ahead of the first window.
        _ = app.Services.GetRequiredService<Backlog.Modules.Notifications.Services.NotificationsStartup>().Start();

        // And the repository alias follower (local ADR 0102 §4), on the same terms: it re-keys
        // what each store still holds under a repository's old alias. Until it has, the
        // registry's moves resolve an old alias, so nothing waits on it. A MAUI app has no
        // host stopping token; the container disposing the follower at exit ends it.
        _ = app.Services.StartRepositoryAliasFollower();

        // And the MCP listener, on the same terms again - its constructor is
        // what queues the bind, so a singleton nobody resolves is a server no
        // session can reach. Queues, not performs: building the ASP.NET host
        // happens on the thread pool, never here ahead of the first window.
        // There is no switch in front of it: the MCP server is always on while
        // the app runs.
        _ = app.Services.GetRequiredService<McpServerWorker>();

        // And the token broker beside it, on the same terms: its pipe outlives the window as
        // the listener does (local ADR 0098 §8), and the container disposes it with the app.
        // Start only queues the pipe onto the thread pool.
        app.Services.GetRequiredService<McpTokenBroker>().Start();

        // And the question relay's hook script (local ADR 0094 §10), written to <app data>\hooks
        // on every start so the installed hook is always this app's own. On the thread pool,
        // never ahead of the first window; a failure is logged and the app carries on.
        var hookLog = app.Services.GetService<ILoggerFactory>()?.CreateLogger(typeof(AskBacklogHook));
        _ = Task.Run(() =>
        {
            try
            {
                AskBacklogHook.Install(WorkspaceSettingsStore.DefaultAppDataDirectory);
            }
            catch (Exception ex)
            {
                // Whatever it was - a locked file, a missing resource - the app runs without
                // an up-to-date hook rather than not at all; the served route still answers.
                if (hookLog is not null) LogHookScriptWriteFailed(hookLog, ex);
            }

            // And the headers helper beside it, then the shared token's retirement (local ADR
            // 0093 §10): on the first start after the upgrade, three grants in its place and
            // Claude Code's own files rewritten to run the helper for them. Once the grants are
            // recorded and nothing names a retired token, this does nothing.
            try
            {
                var helper = McpHeadersHelperScript.Install(WorkspaceSettingsStore.DefaultAppDataDirectory);
                var retirement = McpTokenRetirement.Run(
                    app.Services.GetRequiredService<WorkspaceSettingsStore>(),
                    app.Services.GetRequiredService<IMcpGrantStore>(),
                    ClaudeConfigFiles.ForCurrentUser(),
                    helper,
                    McpHeadersHelperScript.IsDebugBuild,
                    app.Services.GetService<IRepositoryDirectory>()?.Repositories.Select(repository => repository.Id));

                foreach (var problem in retirement.Problems)
                {
                    if (hookLog is not null) LogTokenRetirementUnfinished(hookLog, problem);
                }

                if (retirement.RegistrationsRewritten > 0 || retirement.TelemetryRewritten)
                {
                    if (hookLog is not null) LogTokenRetired(hookLog, retirement.RegistrationsRewritten, retirement.TelemetryRewritten ? 1 : 0);
                }
            }
            catch (Exception ex)
            {
                // The grants could not be made or recorded: the app runs, and every registration
                // that still sends the retired token is refused until the next start manages it.
                if (hookLog is not null) LogTokenRetirementFailed(hookLog, ex);
            }
        });

        // And the devbook database refresher, which is nothing until something
        // reads a devbook: resolving it configures where every reader looks for a
        // repository's database, so it has to exist before the first pane opens.
        // It schedules nothing at startup (local ADR 0089 §8).
        _ = app.Services.GetRequiredService<DevbookDatabaseRefresher>();

        // And the Brain's folder watch, after the refresher it hands the folder
        // to: it watches the folder the Brain setting names and follows the
        // setting from here on (local ADR 0092 §4).
        app.Services.GetRequiredService<BrainFolderWatch>().Start();

        // And the journal's end-of-day send (local ADR 0092 §15): a minute check
        // that sends the day's journal task lines to the Inbox at the set time.
        app.Services.GetRequiredService<BrainJournalEndOfDay>().Start();

        // And the backlog:// links (local ADR 0098 §10): the one this launch carried and
        // any redirected here since the App constructor claimed the instance, held until
        // the main window is up.
        // A plain launch redirected here brings the main window back from the tray
        // (local ADR 0098 §7).
        BacklogLinkInstance.Attach(
            app.Services.GetRequiredService<BacklogLinkActivation>(),
            app.Services.GetRequiredService<ShellWindows>().ActivateMainWindow);

        return app;
    }

    /// <summary>The Dev PC app's folder under <c>%LOCALAPPDATA%</c>: <c>DevPCs.Debug</c> for a
    /// Debug build, <c>DevPCs</c> for a Release one.</summary>
#if DEBUG
    private const string DevPcsFolderName = "DevPCs.Debug";
#else
    private const string DevPcsFolderName = "DevPCs";
#endif

    /// <summary>The per-PC folder Dev PC keeps for <paramref name="machine"/>: its device
    /// identity in the <c>D</c> form, so every build and every host name the same folder.</summary>
    private static PcFolder PcFolderOf(Machine machine) => new(machine.Id.ToString(), machine.Name);

#if DEBUG
    private static void ConfigureWebView2RemoteDebugging()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        const string argument = "--remote-debugging-port=9222";
        var current = Environment.GetEnvironmentVariable("WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS", EnvironmentVariableTarget.Process);

        if (string.IsNullOrWhiteSpace(current))
        {
            Environment.SetEnvironmentVariable("WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS", argument, EnvironmentVariableTarget.Process);
            return;
        }

        if (!current.Contains("--remote-debugging-port", StringComparison.OrdinalIgnoreCase))
        {
            Environment.SetEnvironmentVariable(
                "WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS",
                $"{current} {argument}",
                EnvironmentVariableTarget.Process);
        }
    }
#endif

    [LoggerMessage(Level = LogLevel.Error, Message = "The question hook script could not be written to the app data folder.")]
    private static partial void LogHookScriptWriteFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The shared MCP token's retirement is not finished: {Problem}")]
    private static partial void LogTokenRetirementUnfinished(ILogger logger, string problem);

    [LoggerMessage(Level = LogLevel.Information, Message = "The shared MCP token was retired: {Registrations} Claude Code registration(s) and {Telemetry} telemetry block now run the headers helper for a grant.")]
    private static partial void LogTokenRetired(ILogger logger, int registrations, int telemetry);

    [LoggerMessage(Level = LogLevel.Error, Message = "The shared MCP token could not be retired; the next start tries again.")]
    private static partial void LogTokenRetirementFailed(ILogger logger, Exception exception);
}
