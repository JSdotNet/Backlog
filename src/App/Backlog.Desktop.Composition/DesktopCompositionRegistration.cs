using Backlog.Desktop.UI.Changes;
using Backlog.Desktop.UI.Devbook;
using Backlog.Desktop.UI.Devbook.Extensions;
using Backlog.Desktop.UI.PullRequests;
using Backlog.Desktop.UI.Review;
using Backlog.Desktop.UI.Shell;
using Backlog.Desktop.UI.ShellGoals;
using Backlog.Infrastructure.AzureFoundry;
using Backlog.Modules.Events.Adapters.AzureMaps;
using Backlog.Modules.Brain.Adapters;
using Backlog.Infrastructure.Claude;
using Backlog.Infrastructure.Copilot;
using Backlog.Modules.Devbook.Adapters.Sqlite;
using Backlog.Modules.Devbook.Contracts.Database;
using Backlog.Modules.Devbook.Adapters.Remarks;
using Backlog.Modules.Devbook.Adapters.Sync;
using Backlog.Infrastructure.FileSystem;
using Backlog.Modules.Calendar.Adapters;
using Backlog.Modules.DevPc.Adapters;
using Backlog.Modules.Events.Adapters;
using Backlog.Modules.Factory.Adapters;
using Backlog.Modules.Work.Adapters.Goals;
using Backlog.Modules.Work.Adapters.Goals.FileSystem;
using Backlog.Modules.Work.Adapters;
using Backlog.Infrastructure.GitHub;
using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Sessions;
using Backlog.Modules.Sessions.Adapters;
using Backlog.Modules.Work.Adapters.SpecManager;
using Backlog.Infrastructure.Sqlite;
using Backlog.Infrastructure.Sqlite.Mcp;
using Backlog.Modules.Events.Adapters.Sqlite;
using Backlog.Modules.Work.Adapters.Goals.Sqlite;
using Backlog.Modules.Inbox.Adapters.Sqlite;
using Backlog.Modules.Notifications.Adapters.Mcp;
using Backlog.Modules.Notifications.Adapters.Sqlite;
using Backlog.Modules.Notifications.Adapters.Sync;
using Backlog.Modules.Sessions.Adapters.Sqlite;
using Backlog.Modules.Work.Adapters.Sqlite;
using Backlog.Modules.Work.Adapters.Sync;
using Backlog.Modules.Sync.Adapters;
using Backlog.Modules.Sync.Adapters.Extensions;
using Backlog.Modules.Calendar.Abstractions.Services;
using Backlog.Modules.Calendar.Extensions;
using Backlog.Modules.Calendar.UI;
using Backlog.Modules.Capture.Adapters.Extensions;
using Backlog.Modules.Capture.Extensions;
using Backlog.Modules.Inbox.Adapters;
using Backlog.Modules.Insights.Adapters;
using Backlog.Modules.Insights.Extensions;
using Backlog.Modules.Repositories.Adapters;
using Backlog.Modules.Repositories.Adapters.Sync;
using Backlog.Modules.Inbox.Adapters.Sync;
using Backlog.Modules.Events.Adapters.Sync;
using Backlog.Modules.Sessions.Adapters.Sync;
using Backlog.Modules.Work.Extensions;
using Backlog.Modules.Insights.UI.Extensions;
using Backlog.Modules.Brain.Abstractions;
using Backlog.Modules.Brain.UI.Extensions;
using Backlog.Modules.Devbook.Abstractions;
using Backlog.Modules.DevPc.UI;
using Backlog.Modules.Events.Extensions;
using Backlog.Modules.Events.UI;
using Backlog.Modules.Factory.UI;
using Backlog.Modules.Inbox.Extensions;
using Backlog.Modules.Inbox.UI;
using Backlog.Modules.Notifications.Abstractions;
using Backlog.Modules.Notifications.Extensions;
using Backlog.Modules.Notifications.UI;
using Backlog.Modules.Repositories.Abstractions.Services;
using Backlog.Modules.Repositories.Extensions;
using Backlog.Modules.Sessions.Abstractions;
using Backlog.Modules.Sessions.UI;
using Backlog.Modules.Sessions.UI.Extensions;
using Backlog.Modules.Sync.UI;
using Backlog.Modules.Work.Abstractions.Tasks.Services;
using Backlog.Modules.Work.Goals.Extensions;
using Backlog.Modules.Work.Plans.Extensions;
using Backlog.Modules.Work.Tasks.Extensions;
using Backlog.Modules.Work.UI.Goals;
using Backlog.Modules.Work.UI.Goals.WeeklyReview;
using Backlog.Modules.Work.UI.Roadmap;
using Backlog.Modules.Work.UI.Tasks;
using Backlog.SharedKernel;
using Backlog.SharedKernel.Changes;
using Backlog.SharedKernel.Mcp;
using Backlog.UI.Components.AppUpdate;
using Backlog.UI.Components.Feedback;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Backlog.Modules.DevPc.Adapters.FileSystem;
using Backlog.Modules.Devbook.Adapters.FileSystem;
using Backlog.Modules.Repositories.Adapters.FileSystem;
using Backlog.Modules.Insights.Adapters.FileSystem;
using Backlog.Modules.Sessions.Adapters.FileSystem;
using Backlog.Modules.Work.Adapters.FileSystem;
using Backlog.Modules.Work.Adapters.GitHub;

namespace Backlog.Desktop.Composition;

/// <summary>
/// The one copy of what the MAUI desktop head and the desktop web harness
/// compose.
/// <para>
/// Each head calls <see cref="AddDesktopComposition"/> once, with
/// <see cref="DesktopCompositionOptions"/> for what it does differently, and
/// registers only what is its own beside the call: the MAUI head its WebView, MCP
/// listener, update service and debug tooling; the harness its Razor components,
/// MCP HTTP transport and local-development stand-ins. The web harness is started
/// by a test and the MAUI head cannot be, so sharing this is what puts the MAUI
/// head's registrations in front of provider validation at all.
/// </para>
/// <para>
/// The Devbook is here too since issue #738: the adapters behind its ports — the
/// snapshot cache, the database refresher, the folder source, both retrieval tiers
/// and the annotation store — and then <c>AddDevbookModule</c> for the module's own
/// stores and screens, with the Copilot launcher and the window's lifetime the heads
/// already hand in. The Devbook's Ask AI source stays in its place among the
/// others, because the order the areas are offered in is the order they are
/// registered.
/// </para>
/// <para>
/// Nothing in here asks which head it is running in. Whatever differs arrives
/// through the options, so a branch on the environment would be a second
/// composition that only one head's test ever starts.
/// </para>
/// </summary>
public static partial class DesktopCompositionRegistration
{
    public static IServiceCollection AddDesktopComposition(this IServiceCollection services, DesktopCompositionOptions options)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(options);

        // The workspace settings file, and the two module ports the adapters over it
        // answer. The knowledge resolver is what both ports share, so neither context
        // has to see the other's settings.
        if (options.WorkspaceSettings is { } workspaceSettings)
        {
            services.AddSingleton(workspaceSettings);
        }
        else
        {
            services.AddSingleton<WorkspaceSettingsStore>();
        }

        services.AddSingleton<ITaskStore>(sp => new WorkspaceTaskStore(
            sp.GetRequiredService<WorkspaceSettingsStore>()));

        // Which hours the reader means to be working and when the assistant's weekly
        // allowance resets: kernel ports, because the settings screen writes them and
        // Insights reads them, and neither may reach through the other. How many
        // points the reader gets through in a week, which Roadmap reads through
        // IPlanningVelocitySettings over this store (AddWorkAdapters).
        // And which surface the shell was last showing, so it reopens there.
        // The roadmap counts the same week, and its pace document carries it between
        // devices (local ADR 0019): resolving the week resolves the pace store too, so
        // a change made on the settings screen is always written into the document.
        services.AddSingleton(options.WorkingHoursSettings);
        services.AddSingleton<IWorkingHoursSettings>(sp =>
        {
            _ = sp.GetRequiredService<PlanningVelocitySettingsStore>();
            return sp.GetRequiredService<WorkingHoursSettingsStore>();
        });
        services.AddSingleton(options.UsageResetSettings);
        services.AddSingleton(options.SpendBudgetSettings);
        services.AddSingleton(options.PlanningVelocitySettings);
        // One store behind both My Day ports (local ADR 0032, §2): the screens read and
        // set the switch, and the sync client — which takes the replication port as an
        // optional parameter of the merge, the session and the loop — carries it.
        services.AddSingleton(options.MyDayPreferences);
        services.AddSingleton<IMyDayPreferences>(sp => sp.GetRequiredService<MyDayPreferencesStore>());
        services.AddSingleton<IMyDayPreferencesReplication>(sp => sp.GetRequiredService<MyDayPreferencesStore>());
        services.AddSingleton(options.ShellNavigation);
        // What can change which surface is showing from outside the user interface —
        // the delivery surface's open_dashboard asks. Twice over so the shell can
        // resolve the concrete type it attaches to while every caller sees the port.
        services.AddSingleton<SessionsSurfaceActivator>();
        services.AddSingleton<ISessionsSurfaceActivator>(sp => sp.GetRequiredService<SessionsSurfaceActivator>());
        // How a popped-out window reaches the main window's shell (local ADR 0043 §4):
        // process-wide, because each window has a scope of its own.
        services.AddSingleton<MainWindowSurfaces>();
        // Which machine this installation is. Sessions stamps every record with it
        // and Insights filters by it, and neither owns the answer.
        services.AddSingleton(options.DeviceIdentity);

        // The Tasks module brings its use cases and the host picks the adapter behind
        // them: the task, roadmap and inbox stores in backlog.db, following the
        // storage folder rather than pinned to wherever it was at startup, because
        // somebody can move their backlog while the app is open.
        // Each context's adapter registers its own stores and their tables; AddSqlite the
        // file they share, its change journal and the runner over their bootstraps.
        Func<IServiceProvider, string> databaseRoot = sp => sp.GetRequiredService<WorkspaceSettingsStore>().RootDirectory;
        services.AddSqlite(databaseRoot)
            .AddWorkSqlite(databaseRoot)
            .AddGoalsSqlite(databaseRoot)
            .AddInboxSqlite(databaseRoot)
            .AddNotificationsSqlite(databaseRoot)
            .AddEventsSqlite(databaseRoot)
            .AddSessionsSqlite(databaseRoot);
        services.AddTasksModule();

        // Linked tasks (local ADR 0020): the head decides where the connected
        // targets are kept, and the module brings the sync and its timer. Each
        // connector is added with AddTaskConnector<T>(): GitHub issues through the
        // GitHub adapter registered below, and spec-manager with the head saying
        // where its sign-in is kept and which installation it talks to — the
        // SpecManager section of the head's configuration, bound here (ADR 0018). The
        // spec-manager adapter also brings its questions in as notifications; the heads
        // start SpecManagerQuestionSource once the container is built.
        services.AddSingleton(options.ConnectedTargets);
        services.AddLinkedTaskSync();
        services.AddTaskConnector<GitHubConnector>();
        services.AddSpecManager(
            options.SpecManagerTokenStore,
            configuration: options.Configuration?.GetSection(SpecManagerOptions.SectionName));

        services.AddRoadmapModule();
        // Where the task and the plan meet inside Work (local ADR 0073 §1), after both
        // halves of the module so the scoped ports the joins capture exist.
        services.AddWorkJoins();
        // The plan behind the shell's Ask AI port, after the module so the scoped
        // planning port it holds exists.
        services.AddRoadmapAiContentSource();

        // Goals (local ADR 0035): goals, impediments and the stand-up, always on
        // (§10).
        services.AddGoalsModule();

        // Repositories (local ADR 0042): the one contract and cache every
        // reader of a pull request goes through. GitHub and the settled-fact memory are
        // put behind it below, once AddGitHub() and AddWorkspaceCaches() have run.
        services.AddRepositoriesModule();
        // An environment's command runs in a console window of its own on this machine,
        // in place of the module's refusal (local ADR 0073 §3).
        services.Replace(ServiceDescriptor.Singleton<IEnvironmentCommandRunner, ConsoleEnvironmentCommandRunner>());

        // Notifications (local ADR 0039): this desktop owns what it publishes, kept in the
        // notifications table AddSqlite registered above. Each context that asks questions adds
        // its handler with AddNotificationAnswerHandler<T>(). The heads start
        // NotificationsStartup once the container is built.
        services.AddNotificationsModule();
        // Each context that owns subjects answers the startup probe about them, from its
        // own data: Sessions for sessions, runs and pull requests, Tasks, Devbook remarks
        // and Sync pairings. The ends themselves are reported where each context notices
        // them — the session reading, finish_run, the pull request chip, the task store,
        // the remark store and the pairing client.
        services.AddNotificationSubjectProbe<SessionSubjectProbe>();
        services.AddNotificationSubjectProbe<TaskSubjectProbe>();
        services.AddNotificationSubjectProbe<RemarkSubjectProbe>();
        services.AddNotificationSubjectProbe<PairingSubjectProbe>();
        services.AddSingleton(sp => new PullRequestSubjects(
            () => sp.GetService<IPullRequests>(),
            sp.GetService<INotifications>,
            sp.GetService<ILogger<PullRequestSubjects>>()));
        services.AddSingleton<ISessionPullRequestStates>(sp => sp.GetRequiredService<PullRequestSubjects>());
        // And while the app runs: an open Personal Validation question closes once its run's
        // pull request merged or closed, or every session of the run is archived, through the
        // same Sessions probe. The heads resolve it once, as they do the relay's timer.
        services.AddSingleton(sp => new RunSubjectWatch(
            sp.GetService<INotificationSnapshots>,
            sp.GetServices<INotificationSubjectProbe>().First(probe => probe is SessionSubjectProbe),
            sp.GetService<INotifications>,
            sp.GetService<TimeProvider>(),
            sp.GetService<ILogger<RunSubjectWatch>>()));
        // The MCP ask tool's questions: the asking session polls get_answer, so its handler
        // only takes the answer, which stops the startup pass replaying it on every start.
        services.AddNotificationAnswerHandler<McpNotificationAnswers>();
        // An agent's restore proposal (local ADR 0071 §5): Restore shows the Changes view on
        // the change set's confirmation panel, which still asks; Keep does nothing.
        services.TryAddEnumerable(ServiceDescriptor.Singleton<INotificationAnswerHandler, RestoreProposalAnswers>(sp => new RestoreProposalAnswers(
            sp.GetRequiredService<MainWindowSurfaces>(),
            sp.GetService<ILogger<RestoreProposalAnswers>>())));
        // The Settings page's test question: the page reads its answer off the centre, so the
        // handler only takes it, for the same reason.
        services.AddNotificationAnswerHandler<TestNotificationAnswers>();
        // The questions Sessions and Sync ask: a run's Personal Validation, recorded on the
        // run file, an Approve + follow-up filing its entry through Tasks' scoped port; and
        // the device that redeemed this desktop's pairing code, which Refuse
        // revokes.
        services.AddSessionValidationAnswers();
        services.AddNotificationAnswerHandler<PairingAnswers>();
        // The stand-up behind the shell's Ask AI port on the Goals view, after the
        // module so the scoped stand-up port it holds exists.
        services.AddGoalsAiContentSource();

        // Events (local ADR 0050): the module's one registration point. Its two stores are
        // the events_knowledge_events and events_series tables AddSqlite registered above.
        // It publishes IKnowledgeEvents, which the Inbox's To Event route reaches through
        // the adapter AddInboxAdapters registers, offered while the `events`
        // feature is on. Its pane is the Events takeover AddEventsSurface registers below,
        // behind the same feature; it has no settings section or Ask AI source yet.
        // Its two map ports over Azure Maps (local ADR 0061 §4), before the module whose own
        // registrations are TryAdd: the geocoder an address is sent to once on save, and the
        // tile source the map draws from, both silent until the person enters a key in Settings.
        services.AddAzureMaps(options.AzureMapsSettings);
        services.AddEventsModule();

        // Calendar (local ADR 0055, local ADR 0056): it owns no data, and its services are
        // the Tasks, Plans and Events layers' read policies, one per window. Its view is
        // the surface AddCalendarSurface registers below, which draws its own grid.
        services.AddCalendarModule();

        // Capture: the module brings the run, and the head decides where the
        // monitored sources and what past runs said are kept. The source adapters
        // and the delivery come further down, after the Inbox they deliver into.
        services.AddSingleton(options.CaptureSourceSettings);
        services.AddSingleton(options.CaptureRunLog);
        services.AddSingleton(options.CaptureTargetLedger);
        services.AddCaptureModule();

        // Work's adapters: the roadmap's rollup, pace and hours, and the backlog's linked
        // sessions, pull requests and session queue, each answered over the other
        // context's published surface. Scoped where they capture a module service.
        services.AddWorkAdapters();

        // The Calendar's Tasks layer over Work's published ITaskItems (local ADR 0056 §2), its
        // Plans layer and working week, answered over Work's plan ports, and its Events layer
        // over Events' read contract, offering nothing while the `events` area is off; after
        // the Roadmap module and its adapters, whose ports these resolve. Each resolves its
        // source's port when first asked, so the modules above are enough.
        services.AddCalendarAdapters();

        // The pull requests goals count, read through Repositories' contract; the tasks
        // goals name are Work's own and read in process (local ADR 0075 §3).
        services.AddGoalsAdapters();

        // The reader's routing rules, which Settings writes and Classification reads.
        services.AddSingleton(options.InboxRoutingRules);
        services.AddInboxModule();

        // Capture's feed readers and the delivery into the Inbox's intake, after
        // AddInboxModule(). The Inbox's own joins — its backlog target over Tasks'
        // published port among them — come with AddInboxAdapters() below.
        services.AddCaptureAdapters();

        // Events' task target over Work's published port, Scoped like the port it holds, after
        // AddTasksModule(); and a stand-in for its Brain notes that the Brain's registration
        // further down replaces.
        services.AddEventsAdapters();

        // Half of a repository's configuration is workspace data and follows the
        // backlog folder: the root is read per call, and moving the workspace
        // re-reads the registry instead of leaving the old one's repositories on
        // screen.
        services.AddSingleton(sp =>
        {
            var workspace = sp.GetRequiredService<WorkspaceSettingsStore>();
            var store = options.GitHubSettings(() => workspace.RootDirectory);
            workspace.RootChanged += store.Reload;
            return store;
        });
        services.AddGitHub();
        services.AddRepositoriesSync();
        services.AddRepositoriesAdapters();
        services.AddSingleton(options.PullRequestPins);
        services.AddWorkspaceCaches();
        services.AddWorkWorkspaceStores();
        services.AddRepositoriesWorkspaceStores();
        services.AddInsightsWorkspaceStores();
        services.AddSessionsWorkspaceStores();
        services.AddSingleton(options.FeatureSettings);

        // The device half of cloud sync and this device's replication progress, per
        // machine and never in the workspace root: a workspace root can be a folder
        // some other product syncs, at which point another device would adopt this
        // one's watermark and skip its own unpushed work (ADR 0005). AddSyncClient
        // registers no store of its own, so a head without one would have the
        // session registered and unconstructable.
        services.AddSingleton(options.DeviceCredentialStore);
        services.AddSingleton(options.DeviceKeyStore);
        services.AddSingleton(options.TaskSyncStateStore);
        services.AddSessionSyncStores(options.SessionSyncFolder);
        services.AddAnnotationSyncStore(options.AnnotationSyncFolder);
        // Devbook subject state's progress sits beside the annotation progress, in its
        // own file: the folder is the per-installation one, the feed is separate.
        services.AddDevbookSubjectSyncStore(options.AnnotationSyncFolder);
        // And each repository's factory configuration feed's (local ADR 0081 §1), in its own file.
        services.AddFactoryConfigurationSyncStore(options.AnnotationSyncFolder);
        // And the knowledge event feed's (local ADR 0050 §2), beside them in its own file.
        services.AddKnowledgeEventSyncStore(options.AnnotationSyncFolder);
        services.AddNotificationSyncStore(options.NotificationSyncFolder ?? options.AnnotationSyncFolder);
        // What the last backup did, per installation. The worker reads the
        // repository and the schedule off the workspace settings and uploads through
        // the same GitHub client the feedback dialog commits screenshots with.
        services.AddSingleton<IBackupStateStore>(_ => new FileBackupStateStore(options.BackupStatePath));
        // The MCP audit log (local ADR 0058, Phase 0), per installation like the backup
        // state: one record per tool call, written by the call filter both hosts install.
        services.AddSingleton<IMcpAuditLog>(_ => new SqliteMcpAuditLog(options.McpAuditLogPath));
        services.AddSingleton<BackupWorker>();
        // The change journal's daily prune and its clear action (local ADR 0071 §6),
        // over the same workspace settings and clock.
        services.AddSingleton<ChangeHistoryWorker>();
        // The checkpoint the MCP server takes before an agent's write (AgentCheckpointFilter):
        // a folder beside backlog.db, following the root as the stores it copies do, and
        // holding the per-user settings files the change journal leaves out (local ADR 0071 §8).
        services.AddSingleton(sp => new AgentCheckpoints(
            () => sp.GetRequiredService<WorkspaceSettingsStore>().RootDirectory,
            sp.GetService<TimeProvider>(),
            sp.GetService<ILogger<AgentCheckpoints>>(),
            settingsFiles: () => CheckpointedSettingsFiles(sp, options.CheckpointedHeadFiles)));

        // Where the sync service is, asked per client rather than fixed here: the URL
        // on the Settings page, then BACKLOG_SYNC_URL, then "https+http://sync",
        // which Aspire service discovery rewrites to this run's sync resource. Task
        // replication is a second call because it needs the ITaskRepository above, through AddWorkSync.
        services.AddSingleton(_ => new SyncServiceSettingsStore(options.SyncServiceSettingsPath));
        services.AddSingleton<SyncServiceEndpoint>();
        services.AddSyncClient(SyncServiceAddress);
        services.AddTaskSyncClient(SyncServiceAddress);
        // Work's half of it: the task store above, mapped to and from the feed's documents
        // behind ITaskReplication (local ADR 0074 §2).
        services.AddWorkSync();
        // The Inbox's half: captures and notes, and the files they name, behind
        // INoteReplication and over ISyncAttachmentDownloads (local ADR 0078).
        services.AddInboxSync();
        // Events' half: knowledge events and series, and the phone's attachment requests, behind
        // IEventReplication (local ADR 0078). Asked by the knowledge event exchange too.
        services.AddEventsSync();
        // Where the owner signs in to register this desktop as a first device or to
        // recover (local ADR 0058 §1): the person's own browser, back to a loopback.
        // A phone composes none and pairs by code.
        services.AddSingleton<ISystemBrowser, ShellSystemBrowser>();
        // The version compared with the sync service's: the one the update window
        // shows, the MSIX package's on a packaged desktop. A service newer than it
        // stops every sync client and the footer asks for an update.
        services.AddSyncAppVersion(sp => sp.GetRequiredService<IAppUpdateService>().CurrentVersion);

        services.AddSingleton(options.AzureFoundrySettings);
        // The chat client's pipeline is the adapter's own, sized for a completion
        // rather than for the service-to-service defaults — see
        // AzureFoundryRegistration. The cost client is each head's: the harness
        // points it at its local stand-in.
        services.AddAzureFoundryChatClient();
        // A meeting recording on a note, transcribed and summarized once it has come down
        // (local ADR 0049): the transcription deployment with the desktop's own key and
        // settings, and the summary over the chat client above.
        services.AddAzureFoundryDesktopTranscriptionClient();
        // The Inbox's plan drafter, triage advisor (local ADR 0023) and recording
        // transcriber over those clients, the first two as long-lived as the window's
        // state that reaches them through IInboxItems, and its joins with Tasks and
        // Events and its workspace files. A host that wants a stand-in replaces a
        // registration after the call.
        services.AddInboxAdapters(options.WindowStateLifetime);
        // The embedding deployment beside the chat one: the devbook databases'
        // semantic tier (local ADR 0004), embedded by the refresher below and
        // asked by the search panel, both through FoundryDevbookEmbedder.
        services.AddHttpClient<IAzureFoundryEmbeddingsClient, AzureFoundryEmbeddingsClient>();
        services.AddSingleton(sp => new FoundryDevbookEmbedder(
            sp.GetRequiredService<IAzureFoundryEmbeddingsClient>,
            sp.GetRequiredService<AzureFoundrySettingsStore>()));

        // Claude usage reporting reports itself unavailable until an Admin API key
        // is configured, so it is safe to register unconditionally.
        services.AddClaude(
            options.ClaudeSettings,
            sp => sp.GetRequiredService<WorkspaceSettingsStore>().SpendCacheDirectory);

        // The Insights module brings its derivations; the adapters beside it decide
        // which providers are behind them. Every part reports itself unavailable
        // with a reason until the credential it needs exists.
        services.AddInsightsModule();
        services.AddInsightsAdapters();
        services.AddInsightsUi();

        // Work's own adapter: an imported plan resolves a `repo:` name against the
        // repositories somebody has configured, and registers one it names that
        // nobody has (ADR 0007).
        services.AddTasksAdapters();

        services.AddSingleton<FeedbackReporter>();
        // One per window: the error screen asks the footer's dialog to open through
        // it, and a request belongs to the window (or circuit) that raised it.
        services.Add(new ServiceDescriptor(typeof(FeedbackReportChannel), typeof(FeedbackReportChannel), options.WindowStateLifetime));
        services.AddCopilot(options.CopilotCliLauncher);
        services.AddSingleton<TasksCopilotCli>();
        // The Devbook: its adapters, then the module over them. The launcher is the
        // one AddCopilot registers above, handed in rather than resolved so the
        // module says which port it starts through; the domain store lives as long
        // as one window's state does.
        AddDevbookAdapters(services);
        // The Brain (local ADR 0026, ADR 0040), through its one registration: its
        // settings file, its folder source beside the repository source, the note
        // writer, the readers over its database, Show hidden, the Inbox's To Brain
        // target, the watch that ties the setting to the devbook refresher just
        // registered, and the mode it adds to the Devbook pane. Each head starts
        // the watch after Build().
        services.AddBrainModule(options.BrainSettings);
        services.AddDevbookModule(options.CopilotCliLauncher, options.WindowStateLifetime);
        // The open-chapter mirror the Devbook pane writes and the Ask AI source that
        // pins from it, over the search and folder ports registered just above.
        services.AddDevbookAiContentSource();

        // The shell's surfaces (local ADR 0043 §1): each module's .UI registers its
        // ShellSurface, one catalog holds them, and each window jumps between them
        // through a navigator of its own (§3). The five views — Tasks and Board from
        // Tasks, the Calendar from its own module, which draws its own grid from the
        // layers it reads (local ADR 0056), the Roadmap, Goals — and the takeovers: the
        // Inbox, the Devbook, the Factory, Events, Sessions, Insights, the notification centre,
        // Tools and the Lobes atlas from their modules, and the pull requests from the
        // shell's own project, which reads GitHub for them.
        services.AddTasksSurfaces();
        // The Tasks editor's forms (local ADR 0079): registered from Work.UI, the assembly
        // whose [ValidatableType] forms the validation generator built metadata for.
        services.AddWorkValidation();
        services.AddCalendarSurface();
        services.AddRoadmapSurface();
        services.AddGoalsSurface();
        // The change journal read back (local ADR 0071): a view the shell's own
        // project draws, since no module owns the journal.
        global::Backlog.Desktop.UI.Changes.ChangesSurfaceRegistration.AddChangesSurface(services);
        services.AddDevbookSurface();
        services.AddInboxSurface();
        services.AddEventsSurface();
        services.AddFactorySurface();
        services.AddWeeklyReviewSurface();
        services.AddSessionsSurface();
        services.AddPullRequestsSurface();
        services.AddInsightsSurface();
        services.AddNotificationsSurface();
        services.AddToolsSurface();
        services.AddAtlasSurface();
        // The agent request window (local ADR 0058 §5), opened on a request and never offered
        // in the header. Its desk is the desktop head's; a host without one says so in it.
        global::Backlog.Desktop.UI.Mcp.AgentRequestSurfaceRegistration.AddAgentRequestSurface(services);
        // What those takeovers read from the window they are shown in — its scope,
        // its entries, the Inbox's Capture — built from the window's own state, so a
        // takeover draws the same in a window of its own.
        services.AddShellSurfaceWiring(options.WindowStateLifetime);
        // Which window a scope belongs to, for a head service that stands over the
        // window a request came from.
        services.Add(new ServiceDescriptor(typeof(CurrentShellWindow), typeof(CurrentShellWindow), options.WindowStateLifetime));
        // What the views read beside the list: the Board's columns, per device, from the
        // shell's navigation file — the list keeps no grouping, it always draws the plan
        // rail (local ADR 0072 §1); the Calendar's range, Show plans and Show events; and
        // the Goals view's candidates from the window's own task list and reader of pull
        // requests.
        services.Add(new ServiceDescriptor(
            typeof(ITasksViewPreferences),
            sp => new ShellTasksViewPreferences(sp.GetRequiredService<ShellNavigationStore>()),
            options.WindowStateLifetime));
        // The Calendar's own view choices (local ADR 0055 §1, §4) — its range, Show plans
        // and Show events — in the same per-device file, under the names they always had.
        services.AddSingleton<ICalendarViewPreferences>(sp =>
            new ShellCalendarViewPreferences(sp.GetRequiredService<ShellNavigationStore>()));
        // The Factory tab's settings panel, collapsed or not (local ADR 0081 §2), in the same
        // per-device file.
        services.AddSingleton<IFactoryViewPreferences>(sp =>
            new ShellFactoryViewPreferences(sp.GetRequiredService<ShellNavigationStore>()));
        // The notification centre's Group by and filters, per device in the same file.
        services.AddSingleton<INotificationCentrePreferences>(sp =>
            new ShellNotificationCentrePreferences(sp.GetRequiredService<ShellNavigationStore>()));
        services.Add(new ServiceDescriptor(
            typeof(ShellGoalsViewSource),
            sp => new ShellGoalsViewSource(sp),
            options.WindowStateLifetime));
        services.Add(new ServiceDescriptor(
            typeof(IGoalsViewSource),
            sp => sp.GetRequiredService<ShellGoalsViewSource>(),
            options.WindowStateLifetime));
        // The weekly review's reading of the window's Inbox, task list, Brain, roadmap
        // and goals, and its actions in this window.
        services.Add(new ServiceDescriptor(
            typeof(IWeeklyReviewSource),
            sp => new ShellWeeklyReviewSource(sp),
            options.WindowStateLifetime));
        services.AddSingleton<ISurfaceCatalog, SurfaceCatalog>();
        services.Add(new ServiceDescriptor(typeof(ISurfaceNavigator), typeof(SurfaceNavigator), options.WindowStateLifetime));
        // The Brain's area names the open task's Area picker suggests first.
        services.AddSingleton<IBrainAreaNames>(sp => new ShellBrainAreaNames(sp.GetService<IBrainFolderSource>()));
        // The titles a Brain note's Tasks section draws, from the window's own task list.
        services.Add(new ServiceDescriptor(
            typeof(IDevbookTaskTitles),
            sp => new ShellBrainTaskTitles(sp.GetRequiredService<TasksDesktopState>()),
            options.WindowStateLifetime));
        // The Devbook references the Domain view shows on its features and requirements.
        services.Add(new ServiceDescriptor(
            typeof(IDevbookTaskReferences),
            sp => new ShellDevbookTaskReferences(sp.GetRequiredService<TasksDesktopState>()),
            options.WindowStateLifetime));
        // The window's repository scope, for a Devbook opened with no scope of its own (§6).
        services.Add(new ServiceDescriptor(
            typeof(IDevbookWindowScope),
            sp => new ShellDevbookWindowScope(sp.GetRequiredService<TasksDesktopState>()),
            options.WindowStateLifetime));
        // The window's scope chips and colours, which narrow and mark the Calendar's Tasks
        // layer and colour its plan bars (local ADR 0056 §2).
        services.Add(new ServiceDescriptor(
            typeof(ICalendarWindowScope),
            sp => new ShellCalendarWindowScope(sp.GetRequiredService<TasksDesktopState>()),
            options.WindowStateLifetime));

        // One window's state, and what reads it. The panes' state captures the
        // modules' scoped services; see WindowStateLifetime for why that makes it
        // scoped, one per window, in both heads.
        services.Add(new ServiceDescriptor(typeof(TasksDesktopState), typeof(TasksDesktopState), options.WindowStateLifetime));
        // Which task a session or a pull request belongs to, asked of Tasks over this
        // window's rows (local ADR 0042, V8): the window's state answers the candidates,
        // and the lookup lives as long as it does.
        services.Add(new ServiceDescriptor(typeof(ITaskLookupCandidates), provider => provider.GetRequiredService<TasksDesktopState>(), options.WindowStateLifetime));
        services.AddTaskLookup(options.WindowStateLifetime);
        services.AddTasksAiContentSource();
        services.Add(new ServiceDescriptor(typeof(InboxDesktopState), typeof(InboxDesktopState), options.WindowStateLifetime));
        services.AddInboxAiContentSource();
        // The Inbox's page on the settings screen: the routing rules. The shell draws
        // it only because it is registered here, and holds no copy of its own.
        services.AddInboxSettings();
        // The Claude Code page: where this app receives Claude Code's telemetry and
        // the settings block that sends it there (local ADR 0024).
        services.AddSessionsSettings();
        // The Connectors page: connect a repository or a product and set how it
        // syncs. Drawn from the connectors' descriptors, so it needs no change when
        // one is added.
        services.AddTaskConnectorSettings();
        // The Tasks page: My Day's Clear My Day overnight switch, over the
        // preferences store registered with the sync ports (local ADR 0032).
        services.AddTasksSettings();
        // The Devices page: register or pair this device, where the sync service
        // is, and the task and session loops. Offered behind the sync switch.
        services.AddSyncSettings();
        // The Notifications page: send a test alert or question and follow it. Offered
        // behind the notifications switch.
        services.AddNotificationsSettings();
        // Its question relay timings (local ADR 0041), kept in the workspace settings file
        // beside the rest of this desktop's settings.
        services.AddSingleton<INotificationTimingSettings>(sp =>
            new WorkspaceNotificationTimingSettings(sp.GetRequiredService<WorkspacePresenceSettings>()));
        // The last prompt per Claude session, which the hook telemetry route feeds and the
        // head's presence reads (local ADR 0041). Read on this desktop only.
        services.AddSingleton(_ => new SessionPrompts());
        // When a dispatcher last waited on the session-request route (local ADR 0038 §4),
        // which the route records and the Tasks pane's session queue reads. In memory and
        // on this desktop only, like the prompts above: a restart forgets it.
        services.AddSingleton(sp => new DispatcherContact(sp.GetService<TimeProvider>()));
        // The question relay (local ADR 0041): the waiting questions in backlog.db, the
        // route from the head's presence — none reads as at the keyboard — and "notify
        // after" read from the workspace settings on every question. Its escalation timer
        // is resolved by the head at startup, like SpecManagerQuestionSource.
        services.AddSingleton(sp =>
        {
            var settings = sp.GetRequiredService<WorkspacePresenceSettings>();
            return new QuestionRelay(
                sp.GetRequiredService<IWaitingQuestionStore>(),
                sp.GetService<IPresence>(),
                () => settings.Presence.NotifyAfter,
                sp.GetService<INotifications>,
                sp.GetService<TimeProvider>(),
                sp.GetService<ILogger<QuestionRelay>>(),
                () => sp.GetService<IAppFeatureSettings>()?.IsEnabled(NotificationsFeatures.Notifications) ?? true,
                // The keyed local reader: a reading of the plain port's decorators can close
                // questions, which must not happen in the middle of this publish.
                () => sp.GetKeyedService<IAgentSessionSource>(SessionsAdapterRegistration.LocalSourceKey),
                // Only an answer from a device paired now becomes a delivery for the Manager; one
                // from a revoked or unknown device is dropped and audited (ADR 0058, Phase 2).
                sp.GetService<IPairedDevices>,
                sp.GetService<IMcpAuditLog>,
                // While a project manager is checked in for the session's repository, its
                // question goes to it first and is held for one of its ticks (local ADR 0080 §3).
                sp.GetService<IProjectManagerPresence>);
        });
        // The same relay as the port the MCP ask, get_answer and close tools reach it through.
        services.AddSingleton<IQuestionRelay>(sp => sp.GetRequiredService<QuestionRelay>());
        // And as the questions it holds for a project manager, which list_needs_you and
        // answer_question reach for a project manager's grant (local ADR 0080 §3).
        services.AddSingleton<IHeldQuestions>(sp => sp.GetRequiredService<QuestionRelay>());
        services.AddSingleton(sp => new QuestionRelayEscalation(
            sp.GetRequiredService<QuestionRelay>(),
            sp.GetService<TimeProvider>(),
            sp.GetService<ILogger<QuestionRelayEscalation>>()));
        // The schedule and loop alerts (local ADR 0051 §5): raised in the notification centre,
        // and so on Windows, when a schedule or a loop session needs the person, and closed when
        // the cause clears. Behind the sessions flag; its timer is started by the head at startup,
        // like the relay's escalation.
        services.AddSingleton(sp => new SessionAlertPublisher(
            sp.GetService<IScheduleRegister>(),
            sp.GetService<ILoopRegister>(),
            sp.GetService<IAgentSessionSource>(),
            sp.GetService<INotifications>,
            sp.GetService<INotificationCentre>,
            () => sp.GetService<IAppFeatureSettings>()?.IsEnabled(SessionFeatures.Sessions) ?? true,
            sp.GetService<ISessionRequestStore>(),
            sp.GetService<IWaitingQuestionStore>(),
            sp.GetService<TimeProvider>(),
            sp.GetService<ILogger<SessionAlertPublisher>>(),
            sp.GetService<INotificationSnapshots>));
        // "Attach to goal" on the screens outside Work — the pull requests pane and the
        // shared plan shelf and work links. Work's own screens draw it in process, and
        // the plan rail reads impediments in process too (local ADR 0075 §3).
        services.AddGoalControls();
        // The band under every route reads the backlog's save state through the
        // library's interface, and the toast tray in MainLayout reads the channel a
        // screen puts a message in; concrete type and interface resolve the same one.
        services.Add(new ServiceDescriptor(
            typeof(ISaveStatusSource),
            sp => sp.GetRequiredService<TasksDesktopState>(),
            options.WindowStateLifetime));
        services.Add(new ServiceDescriptor(typeof(ToastChannel), typeof(ToastChannel), options.WindowStateLifetime));
        services.Add(new ServiceDescriptor(
            typeof(IToastChannel),
            sp => sp.GetRequiredService<ToastChannel>(),
            options.WindowStateLifetime));
        services.AddSingleton(options.FolderEditorLauncher);

        services.AddSingleton(options.AppUpdateService);
        // How a page asks the footer's update window to open — the Devices page,
        // when the sync service is newer than this app. One per window, like the
        // footer that listens.
        services.Add(new ServiceDescriptor(typeof(AppUpdateWindowRequests), typeof(AppUpdateWindowRequests), options.WindowStateLifetime));
        services.AddSingleton(options.DevToolService);
        // The tools pane's tab and host filter, kept per device in the shell's own
        // navigation file beside the surface it reopens on.
        services.AddSingleton<Backlog.Modules.DevPc.Abstractions.IToolsViewPreferences>(sp =>
            new ToolsViewPreferences(sp.GetService<ShellNavigationStore>()));
        // The Devbook pane's view choices that outlive it — the C4 zoom navigation's dismissed
        // hint — kept in the same per-device navigation file.
        services.AddSingleton<Backlog.Modules.Devbook.Abstractions.IDevbookViewPreferences>(sp =>
            new DevbookViewPreferences(sp.GetService<ShellNavigationStore>()));
        // The iteration the Goals view and the stand-up read in (local ADR 0036, §3): one
        // store behind the screens' port and the replication port the sync client takes
        // as an optional parameter of the merge, the session and the loop.
        services.AddSingleton(options.IterationSettings);
        services.AddSingleton<Backlog.Modules.Work.Abstractions.Goals.Services.IIterationSettings>(sp =>
            new Backlog.Modules.Work.Adapters.Goals.FileSystem.IterationSettings(sp.GetRequiredService<IterationSettingsStore>()));
        services.AddSingleton<Backlog.Modules.Work.Abstractions.Goals.Services.IIterationSettingsReplication>(sp =>
            sp.GetRequiredService<IterationSettingsStore>());
        // Show archived (local ADR 0029, §3): whether the archived repositories are
        // offered in the scope, the Board and the pickers, kept per device in the same file.
        services.AddSingleton<Backlog.SharedKernel.IShowArchivedRepositories>(sp =>
            new ShowArchivedRepositories(sp.GetService<ShellNavigationStore>()));
        // The tool catalog behind the shell's Ask AI port, beside the port it reads.
        services.AddToolsAiContentSource();

        // The session list reads the two agents' own folders in the profile of
        // whoever is signed in, so there is nothing for a head to differ about. It
        // stamps what it finds with the device identity above.
        services.AddAgentSessionSource();
        services.AddSessionsAiContentSource();

        // Session and annotation replication, on top of AddSyncClient above and
        // after the readers they push from; both answer to the same Sync switch as
        // the task loop.
        services.AddSessionSyncClient(SyncServiceAddress);
        // Sessions' half of it (local ADR 0078): which sessions go and as what, the records
        // pulled from the feed — kept in the same per-installation folder as the exchange's
        // progress — and the sources that show them.
        services.AddSessionsSync(options.SessionSyncFolder);
        services.AddAnnotationSyncClient(SyncServiceAddress);
        // Devbook's half of it (local ADR 0074 §2): the remark mapping and its rule.
        services.AddDevbookSync();
        // And devbook subject state, the annotations' sibling: the states the panels and
        // the MCP tools set travel to this person's other desktops on the same switch.
        services.AddDevbookSubjectSyncClient(SyncServiceAddress);
        // And each repository's factory configuration (local ADR 0081 §1): the lanes saved on
        // one desktop reach this person's others on the same switch, the later save winning whole.
        services.AddFactoryConfigurationSyncClient(SyncServiceAddress);
        // And knowledge events and their series (local ADR 0050 §2): each desktop pushes what
        // it saved and takes the later copy of what another saved, and the phone reads the
        // same feed. Answers to the sync switch and to the events switch.
        services.AddKnowledgeEventSyncClient(SyncServiceAddress);

        // The notification exchange (local ADR 0039): this desktop pushes the notifications it
        // owns and, while a question is open, takes the replies addressed to it every two
        // minutes. Answers to the sync switch and to the notifications switch.
        services.AddNotificationSyncClient(SyncServiceAddress);
        // The repository each pushed notification is about (local ADR 0039 §6), by the rule
        // the centre's header scope keeps — run off any window, so a linked task is read
        // through its own scope rather than the window's rows. Each port is asked for per
        // push, so one this head did not compose leaves its notifications not known.
        services.AddSingleton<INotificationRepositorySource>(PublishedNotificationRepositories.Compose);
        // Notifications' half of it (local ADR 0078): what each notification is pushed as, its
        // screenshots, the owner check and the reply gate behind INotificationReplication, the
        // pairing questions behind IPairingNotices, and the screenshot files the centre draws.
        services.AddNotificationsSync();

        // Which registered clone a session's working folder lies inside, read off the
        // repository list the Repositories screen writes, so a header scoped to one
        // repository can hold the Claude sessions running in its clone.
        services.AddSingleton(options.SessionRepositoryResolver);

        // The same clones listed, for the folders an MCP notify or ask may name an image in
        // (local ADR 0039 §8). A head that composes none refuses every image.
        if (options.RegisteredClones is { } registeredClones) services.AddSingleton(registeredClones);

        // When those sessions were producing, read out of the transcripts' bodies.
        // This machine's transcripts only: a replicated record's file never left the
        // machine it describes. Insights' sessions part reads it through the join
        // AddInsightsAdapters() registered, which resolves it when first asked.
        services.AddAgentActivitySource();

        // Dev PCs' machines: this device and the machines Sessions' records name, read by
        // the Insights filter and, for this device, by the tools pane (local ADR 0073 §7).
        services.AddDevPcAdapters();

        return services;
    }

    /// <summary>
    /// The per-user settings files an agent checkpoint copies, asked of the stores this
    /// composition holds so a head that scopes them elsewhere is copied where they are: the
    /// GitHub accounts (local ADR 0021), the pace (ADR 0018), My Day (ADR 0032), the iteration
    /// settings (ADR 0036), then <paramref name="headFiles"/>, which the head keeps alone - the
    /// MCP grants (ADR 0058 §3). The repository registry sits under the root and is the
    /// checkpoint's own. A store this head does not compose names nothing.
    /// </summary>
    public static IReadOnlyList<string?> CheckpointedSettingsFiles(IServiceProvider services, IEnumerable<string> headFiles)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(headFiles);

        return
        [
            services.GetService<GitHubSettingsStore>()?.SettingsPath,
            services.GetService<PlanningVelocitySettingsStore>()?.SettingsPath,
            services.GetService<MyDayPreferencesStore>()?.SettingsPath,
            services.GetService<IterationSettingsStore>()?.SettingsPath,
            .. headFiles,
        ];
    }

    /// <summary>The base-address callback the three sync registrations share, so
    /// they cannot disagree about which service a head is talking to.</summary>
    private static Uri SyncServiceAddress(IServiceProvider services) =>
        services.GetRequiredService<SyncServiceEndpoint>().Resolve().Address;

    /// <summary>
    /// The adapters behind the Devbook module's ports, which both heads composed
    /// alike when each registered its own Devbook block. The module's own services
    /// are <c>AddDevbookModule</c>'s; these are the composition's because they are
    /// file-system, GitHub and database adapters the Devbook UI project cannot see.
    /// </summary>
    private static void AddDevbookAdapters(IServiceCollection services)
    {
        // Devbook read from a repository branch, for a repository nobody has
        // cloned. The network half — one listing per commit, one blob per file
        // somebody opens — lives in the GitHub adapter and the disk half in the
        // file-system one; the cache root arrives as a delegate rather than as the
        // workspace store, because the GitHub adapter may not see that one.
        services.AddSingleton<IDevbookSnapshotCache>(sp => new DevbookSnapshotCache(
            () => sp.GetRequiredService<WorkspaceSettingsStore>().DevbookCacheDirectory,
            sp.GetRequiredService<IGitHubTreeClient>(),
            sp.GetRequiredService<IGitHubBranchCatalog>(),
            sp.GetService<TimeProvider>()));

        // The devbook database: built by the app into the same cache folder as the
        // snapshots, one per repository path, in the background when a repository
        // is first read (local ADR 0015). Each head resolves it after Build(), which
        // is what points every database reader at that folder. Each check then
        // embeds the chapters the database has no vector for — into the same file,
        // never the folder — and asks nothing while no deployment is configured.
        // The workspace store is resolved here, not in the delegate: the delegate
        // is read through a process-wide resolver, by any host in the process, and
        // must not touch this host's provider once it is being disposed.
        services.AddSingleton(sp =>
        {
            var workspace = sp.GetRequiredService<WorkspaceSettingsStore>();
            return DevbookDatabaseRefresher.StartForApp(
                () => workspace.DevbookCacheDirectory,
                sp.GetService<ILogger<DevbookDatabaseRefresher>>(),
                sp.GetService<FoundryDevbookEmbedder>);
        });
        // The same instance under the port another context asks it through.
        services.AddSingleton<IDevbookDatabaseRefresher>(sp => sp.GetRequiredService<DevbookDatabaseRefresher>());

        services.AddSingleton<IDevbookFolderSource>(sp => new DevbookFolderSource(
            sp.GetRequiredService<GitHubSettingsStore>(),
            sp.GetRequiredService<WorkspaceSettingsStore>(),
            sp.GetRequiredService<IDevbookSnapshotCache>()));

        // Retrieval, both tiers. Adapters over the generated database rather than
        // over the Markdown: search is the one capability ADR 0004's ladder does
        // not let degrade to a corpus scan, so where there is no database these
        // report that in words instead of answering slowly or answering nothing.
        services.AddSingleton<IDevbookSearch>(sp =>
            new DevbookFullTextSearch(sp.GetRequiredService<IDevbookFolderSource>()));
        services.AddSingleton<IDevbookVectorSearch>(sp =>
            new DevbookSemanticSearch(sp.GetRequiredService<IDevbookFolderSource>(), DevbookEmbeddingModel.Default));
        // What turns a reader's question into a vector for the search by meaning,
        // over the same Foundry account the chat uses. Asked only while
        // devbook-semantic-search is on and a deployment is configured; any
        // failure reads as "no model", and the words answer alone.
        services.AddSingleton<IDevbookQueryEmbedder>(sp => sp.GetRequiredService<FoundryDevbookEmbedder>());
        // What a task's Devbook references point at, for the Tasks detail panel and
        // the MCP reference tools: Work's port, answered over the same database and
        // folders, falling back to the Markdown where there is no database. A
        // #brain: reference is answered from the owner's own Brain where this host
        // composes one, and is never looked up in a repository (local ADR 0053).
        services.AddSingleton<IDevbookReferenceResolver>(sp =>
            new BrainDevbookReferenceResolver(
                new DevbookReferenceResolver(sp.GetRequiredService<IDevbookFolderSource>()),
                sp.GetService<IBrainFolderSource>()));

        // A person's remarks on Devbook chapters: one JSON file per repository
        // under the storage folder, following the root the way the inbox store
        // does so a moved backlog takes its remarks along. The panels resolve this
        // by interface and fall back to a session-scoped store when it is absent,
        // which is why leaving this line out would not fail — it would only forget.
        // The folder source is what lets it name a chapter the way every other
        // device names it, whichever folder this machine has an area pointed at.
        // Watched for a remark that is resolved or deleted, whichever caller does it — a
        // panel, the MCP tool, or a resolve synced in from another device — so the
        // notifications about it close, and for a remark left on another device that syncs
        // in, which raises an alert linking to its chapter (RemarkNotificationStore).
        // The file store is a singleton of its own beneath the decorator, so the alias
        // follower re-keys the same instance every caller reads through it.
        services.AddSingleton(sp =>
            new DevbookAnnotationStore(
                () => sp.GetRequiredService<WorkspaceSettingsStore>().RootDirectory,
                folders: sp.GetRequiredService<IDevbookFolderSource>(),
                journal: sp.GetService<IDocumentRevisionJournal>()));
        // Journalled beside backlog.db (local ADR 0071 §2), so a restore writes a remark
        // back through this store.
        services.AddSingleton<IJournalledDocumentStore>(sp => sp.GetRequiredService<DevbookAnnotationStore>());
        services.AddSingleton<IDevbookAnnotationStore>(sp =>
            new RemarkNotificationStore(
                sp.GetRequiredService<DevbookAnnotationStore>(),
                sp.GetService<INotifications>,
                sp.GetService<ILogger<RemarkNotificationStore>>()));
        // Devbook's rule for a remark another device changed (local ADR 0074 §3): the
        // annotation exchange hands each copy here, and it is written through the store above
        // only when it is a later version.
        services.AddSingleton<IDevbookAnnotationReplication>(sp =>
            new Backlog.Modules.Devbook.Remarks.DevbookAnnotationReplication(sp.GetRequiredService<IDevbookAnnotationStore>()));

        // The workflow state of a repository's devbook subjects — proposals,
        // decision records, debt records — kept out of the chapters under devbook's
        // branch-true decision: one JSON file per repository under the storage
        // folder, following the root as the remarks above do. The panels fall back
        // to a session store when it is absent, as they do for remarks.
        // The same instance keeps the repository's sync direction map, in the same
        // file, so it is registered once and answered for both ports. The folder
        // source is what lets the first read of a repository's map copy in what its
        // Markdown still states.
        services.AddSingleton(sp =>
            new DevbookSubjectStateStore(
                () => sp.GetRequiredService<WorkspaceSettingsStore>().RootDirectory,
                folders: sp.GetRequiredService<IDevbookFolderSource>(),
                journal: sp.GetService<IDocumentRevisionJournal>()));
        services.AddSingleton<IJournalledDocumentStore>(sp => sp.GetRequiredService<DevbookSubjectStateStore>());
        services.AddSingleton<IDevbookSubjectStateStore>(sp => sp.GetRequiredService<DevbookSubjectStateStore>());
        services.AddSingleton<IDevbookSyncDirectionStore>(sp => sp.GetRequiredService<DevbookSubjectStateStore>());

        // Each repository's factory configuration (local ADR 0081 §1): a store of the
        // Factory's own, one JSON file per repository under the storage folder, following the
        // root as the subject states above do; the module over it; and its half of the factory
        // exchange, which AddFactoryConfigurationSyncClient's loop reads through.
        services.AddFactory(sp => () => sp.GetRequiredService<WorkspaceSettingsStore>().RootDirectory);

        // The one-time import of what a repository's default branch still writes
        // into its Markdown — a subject's status, an open annotation fence — into
        // the two stores above, through their import write alone. Once per
        // repository: the ledger beside them, under the storage folder, records
        // which ones finished. Each head resolves the worker after Build(), as it
        // does the sync loops; a singleton nobody resolves never runs.
        services.AddSingleton(sp =>
            new DevbookImportLedger(() => sp.GetRequiredService<WorkspaceSettingsStore>().RootDirectory));
        services.AddSingleton<IDevbookImportLedger>(sp => sp.GetRequiredService<DevbookImportLedger>());
        services.AddSingleton(sp =>
        {
            var settings = sp.GetRequiredService<GitHubSettingsStore>();

            return new Backlog.Desktop.UI.Devbook.DevbookImportWorker(
                () => settings.Current.Repositories,
                sp.GetRequiredService<IDevbookFolderSource>(),
                sp.GetRequiredService<IDevbookSnapshotCache>(),
                sp.GetRequiredService<IGitHubClient>(),
                sp.GetRequiredService<IDevbookImportLedger>(),
                sp.GetRequiredService<IDevbookSubjectStateStore>(),
                sp.GetRequiredService<IDevbookAnnotationStore>(),
                sp.GetService<TimeProvider>() ?? TimeProvider.System,
                sp.GetService<ILogger<Backlog.Desktop.UI.Devbook.DevbookImportWorker>>());
        });

        AddRepositoryAliasFollowing(services);
    }

    /// <summary>
    /// Every store kept under a repository alias, and the follower that re-keys them when
    /// the registry relabels a repository (local ADR 0060 §3). Each port answer is the
    /// singleton already registered, never a second instance, so a re-key lands in what
    /// the app reads. The roadmap plan's store is not here: <c>AddRoadmapModule</c> brings
    /// it, over the plan repository <c>AddSqlite</c> registers. The heads start the
    /// follower once the container is built.
    /// </summary>
    private static void AddRepositoryAliasFollowing(IServiceCollection services)
    {
        services.AddSingleton<IRepositoryAliasKeyedStore>(sp => sp.GetRequiredService<PlanningVelocitySettingsStore>());
        services.AddSingleton<IRepositoryAliasKeyedStore>(sp => sp.GetRequiredService<DevbookSubjectStateStore>());
        // The direction map shares the subject store's files but no feed carries it, so it
        // is a local store of its own over the same instance.
        services.AddSingleton<IRepositoryAliasKeyedStore>(sp =>
            new DevbookSyncDirectionAliases(sp.GetRequiredService<DevbookSubjectStateStore>()));
        services.AddSingleton<IRepositoryAliasKeyedStore>(sp => sp.GetRequiredService<DevbookAnnotationStore>());
        services.AddSingleton<IRepositoryAliasKeyedStore>(sp => sp.GetRequiredService<ShellNavigationStore>());
        services.AddSingleton<IRepositoryAliasKeyedStore>(sp => sp.GetRequiredService<DevbookImportLedger>());
        services.AddSingleton<IRepositoryAliasKeyedStore>(sp => sp.GetRequiredService<WorkspaceSettingsStore>());
        services.AddSingleton<RepositoryAliasFollower>();
    }

    /// <summary>
    /// Starts the repository alias follower on the thread pool and returns at once: a
    /// head calls it beside the notifications startup pass. The follower logs and passes
    /// over a store that fails; anything else that ends the start is logged here, since
    /// nobody awaits it.
    /// <para>
    /// <paramref name="stopping"/> is the host's stopping token where the head has one, so a
    /// start still running at shutdown stops rather than reading a disposed container. The
    /// returned task never faults; it is returned so a test can wait for the start.
    /// </para>
    /// </summary>
    public static Task StartRepositoryAliasFollower(this IServiceProvider services, CancellationToken stopping = default)
    {
        ArgumentNullException.ThrowIfNull(services);

        var follower = services.GetRequiredService<RepositoryAliasFollower>();
        var logger = services.GetService<ILogger<RepositoryAliasFollower>>();
        return StartLoggedAsync(follower, logger, stopping);
    }

    private static async Task StartLoggedAsync(RepositoryAliasFollower follower, ILogger? logger, CancellationToken stopping)
    {
        try
        {
            await follower.StartAsync(stopping).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (stopping.IsCancellationRequested)
        {
            // The host is stopping: the next start runs the pass again.
        }
        catch (Exception ex)
        {
            LogStartFailure(logger, ex);
        }
    }

    /// <summary>
    /// At shutdown the logger itself may already be disposed and throw. Nobody awaits the
    /// start, so that would be an unobserved fault; the failure is dropped instead.
    /// </summary>
    private static void LogStartFailure(ILogger? logger, Exception failure)
    {
        try
        {
            if (logger is not null) LogAliasFollowerStartFailed(logger, failure);
        }
        catch (Exception)
        {
            // Nothing is left to report it to.
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Starting the repository alias follower failed.")]
    private static partial void LogAliasFollowerStartFailed(ILogger logger, Exception exception);
}
