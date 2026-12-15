using Backlog.Aspire.ServiceDefaults;
using Backlog.Desktop.Composition;
using Backlog.Desktop.UI.Extensions;
using Backlog.Desktop.UI.Mcp;
using Backlog.Desktop.UI.Shell;
using Backlog.Desktop.WebHarness;
using Backlog.Desktop.WebHarness.Components;
using Backlog.Infrastructure.AzureFoundry;
using Backlog.Modules.Events.Adapters.AzureMaps;
using Backlog.Modules.Brain.Adapters;
using Backlog.Infrastructure.Claude;
using Backlog.Infrastructure.FileSystem;
using Backlog.Modules.Work.Adapters.Goals.FileSystem;
using Backlog.Infrastructure.Copilot;
using Backlog.Modules.Work.Tasks;
using Backlog.UI.Components.AppUpdate;
using Backlog.SharedKernel;
using Backlog.SharedKernel.Mcp;
using Backlog.Modules.Inbox.Abstractions.Services;
using Backlog.Modules.Work.Abstractions.Tasks.Services;
using Backlog.Modules.Work.Tasks.Extensions;
using Backlog.Modules.Work.Tasks.Features.SyncLinkedTasks;
using Backlog.Modules.Devbook.Abstractions;
using Backlog.Modules.Sessions.Abstractions;
using Backlog.Infrastructure.GitHub;
using Backlog.Modules.Sessions.Adapters.GitHub;
using Backlog.Modules.Devbook.Adapters.Sqlite;
using Backlog.Modules.DevPc.Adapters;
using Backlog.Modules.Work.Adapters.SpecManager;
using Backlog.Modules.Sync.Adapters;
using Backlog.Modules.Sync.Adapters.Annotations;
using Backlog.Modules.Sync.Adapters.Sessions;
using Microsoft.Extensions.DependencyInjection.Extensions;

using Backlog.Modules.Capture.Adapters.FileSystem;
using Backlog.Modules.Inbox.Adapters.FileSystem;
using Backlog.Modules.Insights.Adapters.FileSystem;
using Backlog.Modules.Work.Adapters.FileSystem;
using Backlog.SharedKernel.Devbook;
// The deployment and API key the harness seeds for the local azure-foundry-test
// service. The key is a marker, not a credential: it is how a later session
// recognises a stored configuration as its own seed rather than a person's.
const string LocalAzureFoundryDeployment = "local-ai";
const string LocalAzureFoundryApiKeyMarker = "local-development";
// The scope the seed reads spend for. The stand-in service answers any scope
// with the same canned bill, so the value only has to look like one.
const string LocalAzureFoundryCostScope = "/subscriptions/local-development/resourceGroups/local/providers/Microsoft.CognitiveServices/accounts/local-ai";

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

// Everything this harness composes alike with the desktop head: every module,
// adapter, Ask AI source and settings page, in one place both call so the two
// cannot drift — and since this harness is the one a test starts, this is what puts
// the desktop head's registrations in front of provider validation. What follows
// the call is this harness's own.
//
// Every per-user and per-machine file is scoped to this harness's content root,
// each with an override variable of its own, so a session here never rewrites the
// real per-user choice, and this harness and the mobile one are two devices under
// one owner — which is what pairing is for. One shared name would let a single
// setting collapse the pair back into one device, or let two harnesses share a
// watermark and each skip what the other had pushed, silently, because nothing
// about that fails.
var localDevelopment = Path.Combine(builder.Environment.ContentRootPath, "obj", "local-development");
var azureFoundrySettings = CreateLocalDevelopmentAzureFoundrySettingsStore(builder.Environment.ContentRootPath);
builder.Services.AddDesktopComposition(new DesktopCompositionOptions
{
    // Constructed at startup rather than on first use, as the desktop host does:
    // the identity belongs to the installation. Per worktree, because several
    // worktrees serve this harness at once, and one shared identity file would put
    // the first-write race across processes on every parallel start.
    DeviceIdentity = CreateLocalDevelopmentDeviceIdentityStore(builder.Environment.ContentRootPath),
    DeviceCredentialStore = _ => DeviceCredentialStoreFactory.CreateLocalDevelopmentStore(
        builder.Environment.ContentRootPath,
        "BACKLOG_DESKTOP_DEVICE_CREDENTIAL_PATH",
        Path.Combine("obj", "local-development", "device-credential.json")),
    // A software key beside the credential, never the installed app's CNG key: a
    // harness device bound to the real key would sign in as this PC's own app.
    DeviceKeyStore = _ => DeviceKeyStoreFactory.CreateLocalDevelopmentStore(
        builder.Environment.ContentRootPath,
        "BACKLOG_DESKTOP_DEVICE_KEY_PATH",
        Path.Combine("obj", "local-development", "device-key.json")),
    TaskSyncStateStore = _ => TaskSyncStateStoreFactory.CreateLocalDevelopmentStore(
        builder.Environment.ContentRootPath,
        "BACKLOG_DESKTOP_TASK_SYNC_STATE_PATH",
        Path.Combine("obj", "local-development", "task-sync-state.json")),
    // A folder rather than a path, because two stores is an implementation detail
    // of the exchange and where they live is not.
    SessionSyncFolder = Environment.GetEnvironmentVariable("BACKLOG_DESKTOP_SESSION_SYNC_PATH") is { Length: > 0 } sessionSyncFolder
        ? sessionSyncFolder
        : localDevelopment,
    AnnotationSyncFolder = Environment.GetEnvironmentVariable("BACKLOG_DESKTOP_ANNOTATION_SYNC_PATH") is { Length: > 0 } annotationSyncFolder
        ? annotationSyncFolder
        : localDevelopment,
    // A shared file would let two harnesses count each other's backups as their own.
    BackupStatePath = Environment.GetEnvironmentVariable("BACKLOG_DESKTOP_BACKUP_STATE_PATH") is { Length: > 0 } backupStatePath
        ? backupStatePath
        : Path.Combine(localDevelopment, "backup-state.json"),
    // The same MCP audit records the app writes, in this worktree's own file: a shared
    // one would list every worktree's harness calls as this harness's.
    McpAuditLogPath = Environment.GetEnvironmentVariable("BACKLOG_DESKTOP_MCP_AUDIT_PATH") is { Length: > 0 } mcpAuditPath
        ? mcpAuditPath
        : Path.Combine(localDevelopment, "mcp-audit.db"),
    // Opt-in, and unlike every path above not scoped to this worktree by default:
    // unset, the harness keeps the per-user workspace every worktree shares. Set, the
    // workspace — settings.json, backlog.db and the rest — is that folder's, for QA on
    // a seeded or old-shape workspace.
    WorkspaceSettings = HarnessWorkspace.SettingsFrom(Environment.GetEnvironmentVariable("BACKLOG_DESKTOP_WORKSPACE_PATH")),
    // Resolved the way the desktop head resolves it, so the Settings page behaves the
    // same here; under Aspire with nothing entered that is this AppHost run's sync
    // resource. A shared file would point both harnesses at whatever one was told.
    SyncServiceSettingsPath = Environment.GetEnvironmentVariable("BACKLOG_DESKTOP_SYNC_SERVICE_SETTINGS_PATH") is { Length: > 0 } syncSettingsPath
        ? syncSettingsPath
        : Path.Combine(localDevelopment, "sync-service.json"),
    FeatureSettings = _ => CreateLocalDevelopmentFeatureSettingsStore(builder.Environment.ContentRootPath),
    WorkingHoursSettings = _ => CreateLocalDevelopmentWorkingHoursSettingsStore(builder.Environment.ContentRootPath),
    UsageResetSettings = _ => new UsageResetSettingsStore(Path.Combine(localDevelopment, "usage-reset.settings.json")),
    SpendBudgetSettings = _ => new SpendBudgetSettingsStore(Path.Combine(localDevelopment, "spend-budgets.settings.json")),
    // Given the working week IWorkingHoursSettings answers, so the Roadmap's Days off
    // presses have a week to block a day in (local ADR 0019).
    PlanningVelocitySettings = sp => new PlanningVelocitySettingsStore(
        Path.Combine(localDevelopment, "planning-velocity.settings.json"),
        time: null,
        sp.GetRequiredService<WorkingHoursSettingsStore>()),
    // Under the content root, never %LOCALAPPDATA%: that folder is shared by every
    // worktree's harness and by the installed app.
    MyDayPreferences = _ => CreateLocalDevelopmentMyDayPreferencesStore(builder.Environment.ContentRootPath),
    // Under the content root for the same reason.
    IterationSettings = _ => CreateLocalDevelopmentIterationSettingsStore(builder.Environment.ContentRootPath),
    ShellNavigation = _ => CreateLocalDevelopmentShellNavigationStore(builder.Environment.ContentRootPath),
    CaptureSourceSettings = _ => CreateLocalDevelopmentCaptureSourcesSettingsStore(builder.Environment.ContentRootPath),
    CaptureRunLog = _ => CreateLocalDevelopmentCaptureRunLogStore(builder.Environment.ContentRootPath),
    CaptureTargetLedger = _ => CreateLocalDevelopmentCaptureTargetLedgerStore(builder.Environment.ContentRootPath),
    ConnectedTargets = _ => CreateLocalDevelopmentConnectedTargetsSettingsStore(builder.Environment.ContentRootPath),
    // Per worktree, like the device credential: a sign-in here is not the installed
    // app's, and DPAPI still keeps the refresh token out of the clear.
    SpecManagerTokenStore = _ => CreateLocalDevelopmentSpecManagerTokenStore(builder.Environment.ContentRootPath),
    // The SpecManager section, bound by the composition (ADR 0018): SpecManager__BaseUrl in
    // this harness's environment points it at a local spec-manager.
    Configuration = builder.Configuration,
    InboxRoutingRules = _ => CreateLocalDevelopmentInboxRoutingRulesStore(builder.Environment.ContentRootPath),
    GitHubSettings = root => CreateLocalDevelopmentGitHubSettingsStore(builder.Environment.ContentRootPath, root),
    PullRequestPins = _ => CreateLocalDevelopmentPullRequestPinsStore(builder.Environment.ContentRootPath),
    ClaudeSettings = _ => CreateLocalDevelopmentClaudeSettingsStore(builder.Environment.ContentRootPath),
    AzureFoundrySettings = _ => azureFoundrySettings,
    // Per worktree, like the Foundry file: a map key typed in a harness session is not the
    // installed app's, and the harness never reads the person's own.
    AzureMapsSettings = _ => CreateLocalDevelopmentAzureMapsSettingsStore(builder.Environment.ContentRootPath),
    // The desktop head's own tools adapter, configured to read the catalog and run
    // nothing: a browser session operates the pane without touching the machine.
    // Dev PCs' Machine keys the per-PC folder (local ADR 0073 §7).
    DevToolService = sp => DevToolService.CatalogOnly(
        sp.GetRequiredService<ITaskStore>(),
        sp.GetRequiredService<Backlog.Modules.DevPc.Abstractions.IMachineRegistry>().Current),
    // Per worktree, like the other per-user files: a Brain folder picked in a
    // harness session is not the installed app's. No folder picker is registered,
    // so the card here is typed into rather than browsed.
    BrainSettings = _ => new BrainSettingsStore(
        Environment.GetEnvironmentVariable("BACKLOG_BRAIN_SETTINGS_PATH") is { Length: > 0 } brainSettingsPath
            ? brainSettingsPath
            : Path.Combine(localDevelopment, BrainSettingsStore.FileName)),
    FolderEditorLauncher = _ => new UnsupportedFolderEditorLauncher(),
    // The web host never distributes or updates the desktop app, so it always
    // reports updates as unsupported.
    AppUpdateService = _ => new UnsupportedAppUpdateService(),
    // This host cannot start a CLI, and pressing an offer says so rather than doing
    // nothing.
    CopilotCliLauncher = _ => new UnavailableCopilotCliLauncher(),
    // Run from a linked worktree, the seeded clone is that worktree alone, so its
    // main checkout is asked as well; see MainCheckoutSessionRepositoryResolver.
    SessionRepositoryResolver = HarnessCheckouts,
    // The same folders listed, for the images an MCP notify or ask may name (local ADR 0039 §8):
    // the registered clones and the main checkout of the worktree the harness runs from.
    RegisteredClones = HarnessCheckouts,
    // Scoped rather than singleton, and that is forced rather than tidy: this host has
    // one circuit per visitor, a singleton over the modules' scoped services is a
    // captive dependency validate-on-build refuses, and a singleton channel would
    // show one visitor's toasts to every other.
    WindowStateLifetime = ServiceLifetime.Scoped
});

// The Inbox's AI triage (local ADR 0023) without Azure: when Inbox:FakeTriageAdvisor
// is true — the default in this harness's Development settings — a deterministic
// advisor replaces the Foundry one the composition registered, so every card and
// every proposal of the pass can be seen and driven. Off, the harness asks the
// Foundry deployment its settings name, as the desktop app does.
if (builder.Configuration.GetValue<bool>(FakeInboxTriageAdvisor.ConfigurationKey))
{
    builder.Services.Replace(ServiceDescriptor.Singleton<IInboxTriageAdvisor, FakeInboxTriageAdvisor>());
}

// The Events map (local ADR 0061) without Azure: when Events:FakeMap is true, the default in
// this harness's Development settings, a geocoder answering from a fixed table of towns and
// tiles served from this harness's own origin replace the Azure Maps adapter the composition
// registered. After the composition on purpose: its geocoder is a typed client, registered
// plainly rather than TryAdd, so only a later registration wins. Off, the harness uses the
// adapter over its own per-worktree key file, as the desktop app uses the person's.
var fakeEventMap = builder.Configuration.GetValue<bool>(HarnessAddressGeocoder.ConfigurationKey);
if (fakeEventMap)
{
    builder.Services.Replace(ServiceDescriptor.Transient<Backlog.Modules.Events.IAddressGeocoder, HarnessAddressGeocoder>());
    builder.Services.Replace(ServiceDescriptor.Singleton<Backlog.Modules.Events.Abstractions.IEventMapTiles, HarnessEventMapTiles>());
}

// A connector of this harness's own, so the linked-task screens can be driven
// before a real one ships. It brings nothing in until a target is connected on
// the Connectors settings page; see HarnessTaskConnector.
builder.Services.AddTaskConnector<HarnessTaskConnector>();

// The Devbook - its adapters and AddDevbookModule - is in the composition above
// since issue #738. The two things this harness did differently arrive through
// its options there: the domain store is scoped with the rest of a circuit's
// state, and the Copilot offers take the unavailable
// launcher, so pressing one says this host cannot start a CLI.

// The same MCP server the desktop head serves, on the Kestrel pipeline this
// harness already has rather than a second listener of its own — which is what
// local ADR 0012 §2 asks for, and what makes the tools reachable under Aspire
// where QA drives them. One registration shared with the MAUI head, so the tools
// and their feature gates cannot differ between the two.
//
// The Origin check comes with them; the bearer token does not. The two guards
// answer different questions and only one of them is the installed app's.
//
// Origin is here because the tools are the same tools and the workspace under
// them is the real one: this harness composes the per-user workspace —
// %LOCALAPPDATA%\Backlog.Debug in a Debug build, and the real %LOCALAPPDATA%\Backlog
// in a Release one, which LocalDataReset in the AppHost supports on purpose — and
// a repository configured there points its devbook folders at a clone on this
// machine. QA has to turn the feature on to test it, and a harness left running
// afterwards is reachable from any browser page on the machine by DNS rebinding
// — Aspire's port being dynamic is not a secret, it is a number a page can find
// by trying. The check costs QA nothing: a test client is not a browser and
// sends no Origin at all.
//
// The token is not, and that is the difference. It is a secret a person copies
// into a registration; here it would be one QA had to fetch out of a container
// to drive a test, protecting a host that holds nothing the Origin check is not
// already closing.
builder.Services.AddBacklogMcpServer(McpAudit.HarnessCaller).WithHttpTransport();
// The bill for the Azure Foundry resource. When the settings are this session's
// local seed, the query goes to the stand-in service beside the chat one — with a
// token nothing signed, because the stand-in checks none — so the Insights view's
// Cost section has figures without an Azure sign-in. A person's own Foundry
// configuration keeps the real client, and their real bill.
AddAzureFoundryCostClient(builder.Services, azureFoundrySettings);
// The ⧉ on a header item opens /window/{surfaceId} in a new browser tab (local ADR
// 0043 §7). Each tab is its own circuit and so its own scope; nothing more is needed
// for a tab to be a window with view state of its own. It is the same class the
// desktop app's served pages use; this host opens no tab under a window key, so
// SurfaceWindow never asks it to close or retitle one.
builder.Services.AddScoped<IShellWindows, BrowserTabShellWindows>();
// What open_window opens and links to: no native window, and this harness's own
// /window/{surfaceId} page at the address it listens on, with no token.
builder.Services.AddSingleton<Backlog.Infrastructure.Mcp.ISurfaceWindowHost, HarnessSurfaceWindowHost>();
// Windows Hello (local ADR 0058 §6): this harness has none to ask, so it answers not
// available and an Allow is refused here. It keeps no grants and composes no access desk,
// so request_access says that too.
builder.Services.AddSingleton<Backlog.SharedKernel.IUserConsent, Backlog.SharedKernel.UnavailableUserConsent>();
// This assembly's own pages, under Components/Pages: they exist only to be
// driven — the shipped app has no route that throws on request.
builder.Services.AddSingleton(new AdditionalRouteAssemblies([typeof(Program).Assembly]));

// Which worktree served this harness. It is only ever started from a checkout,
// so there is nothing to gate on beyond finding one — and when it is missing the
// header simply keeps showing the version.
if (DevelopmentWorkspace.Current is { } workspace)
{
    builder.Services.AddSingleton(new DevelopmentWorkspaceLabel(workspace));
}

var app = builder.Build();

// Knowledge events for the Events pane and its map to show: Upcoming and Past, placed, online,
// with no venue, not found and not looked up yet (see EventsSeed). Each is added under a fixed
// id only while the workspace holds none under it, so nothing else is touched and a second start
// adds nothing. Before the loops below start, so the first sync sees them. Off unless the
// configuration turns it on, and appsettings.Development.json does not: the workspace is the one
// every worktree's harness and the Debug app share, so a QA run sets Harness__SeedEvents=true.
if (app.Configuration.GetValue(EventsSeed.ConfigurationKey, false)
    && !await EventsSeed.SeedAsync(app.Services, TimeProvider.System))
{
    ProgramLog.EventsSeedSkipped(app.Logger);
}

// The background sync loop, asked for once and then left alone. A singleton
// nobody resolves is a singleton that never runs, and this one is nothing but a
// constructor that starts a timer - so without this line the harness would only
// replicate while somebody had the Devices settings panel open. Resolved the
// same way in src/App/Backlog.Desktop/MauiProgram.cs, and for the same reason
// there is no IHostedService here to do it instead: that head has no generic
// host to start one, and a loop only one of the two heads runs is a loop nobody
// can test against the harness.
_ = app.Services.GetRequiredService<TaskSyncWorker>();

// And the Inbox's transcription of meeting recordings (local ADR 0049), started as the
// desktop head starts it, against the harness's local Foundry stand-in.
app.Services.GetRequiredService<Backlog.Modules.Inbox.Services.InboxRecordingTranscriptionWorker>().Start();

// And the journal's catch-up on start (local ADR 0076 §7), as the desktop head runs it.
app.Services.GetRequiredService<Backlog.Modules.Inbox.Services.InboxJournalCatchUp>().Start();

// And session replication's own loop, for the same reason and with the same
// failure if it is left out. A sibling rather than a second exchange inside the
// worker above: see SessionSyncWorker for why one loop over two independently
// switchable features would have to run whenever either was on, and would give the
// two one shared error to report.
_ = app.Services.GetRequiredService<SessionSyncWorker>();

// And annotation replication's loop, the third sibling, on the same terms.
_ = app.Services.GetRequiredService<AnnotationSyncWorker>();

// And devbook subject state's loop, the annotations' sibling, on the same terms.
_ = app.Services.GetRequiredService<Backlog.Modules.Sync.Adapters.DevbookSubjects.DevbookSubjectSyncWorker>();

// And factory configuration replication's loop (local ADR 0081 §1), on the same terms.
_ = app.Services.GetRequiredService<Backlog.Modules.Sync.Adapters.FactoryConfigurations.FactoryConfigurationSyncWorker>();

// And knowledge event replication's loop (local ADR 0050 §2), on the same terms.
_ = app.Services.GetRequiredService<Backlog.Modules.Sync.Adapters.KnowledgeEvents.KnowledgeEventSyncWorker>();

// And the one-time devbook import, on the same terms and for the same reason the
// desktop head resolves it.
_ = app.Services.GetRequiredService<Backlog.Desktop.UI.Devbook.DevbookImportWorker>();

// And the notification exchange's loop (local ADR 0039), on the same terms.
_ = app.Services.GetRequiredService<Backlog.Modules.Sync.Adapters.Notifications.NotificationSyncWorker>();

// And its realtime nudge (local ADR 0039 §4). Under Aspire the sync service has no Web PubSub,
// so the listener hears there is no hub and the two-minute poll carries on alone.
_ = app.Services.GetRequiredService<Backlog.Modules.Sync.Adapters.Notifications.NotificationNudgeListener>();

// And the backlog.db bootstrap (local ADR 0074 §6): every context's tables set up in one
// order, in the background. Each store still sets its own up on open, so nothing waits on it.
_ = app.Services.GetRequiredService<Backlog.Infrastructure.Sqlite.SqliteBootstrapWorker>();

// And the backup loop, on the same terms: a timer that only existed while the
// Storage tab was open would miss every slot it was set for.
_ = app.Services.GetRequiredService<BackupWorker>();

// And the change journal's daily prune, for the same reason.
_ = app.Services.GetRequiredService<ChangeHistoryWorker>();

// And the linked task sync's timer, on the same terms and for the same reason the
// desktop head resolves it.
_ = app.Services.GetRequiredService<LinkedTaskSyncWorker>();

// And the session queue's completion sweep, for the same reason the desktop head
// resolves it.
_ = app.Services.GetRequiredService<SessionRequestCompletion>();

// And the Desktop clock of the Events area, on the same terms and for the same reason the
// desktop head resolves it.
_ = app.Services.GetRequiredService<Backlog.Modules.Events.Services.HarvestTaskWorker>();

// And the spec-manager question source, on the same terms and for the same reason the
// desktop head resolves it.
_ = app.Services.GetRequiredService<Backlog.Modules.Work.Adapters.SpecManager.Questions.SpecManagerQuestionSource>();

// And the question relay's escalation timer (local ADR 0041), as the desktop head starts it.
_ = app.Services.GetRequiredService<Backlog.Modules.Sessions.QuestionRelayEscalation>();

// And the schedule and loop alerts' sweep (local ADR 0051 §5), as the desktop head starts it.
app.Services.GetRequiredService<Backlog.Modules.Sessions.SessionAlertPublisher>().Start();

// And the run subject watch, as the desktop head starts it.
_ = app.Services.GetRequiredService<Backlog.Modules.Sessions.Adapters.RunSubjectWatch>();

// And the ship flow's watch (local ADR 0081 §6), as the desktop head starts it.
_ = app.Services.GetRequiredService<Backlog.Modules.Factory.Adapters.ShipWatchTimer>();

// And the parked-run watch, as the desktop head starts it.
_ = app.Services.GetRequiredService<Backlog.Modules.Factory.Adapters.Gates.ParkedRunWatch>();

// And the notifications startup pass, on the same terms and for the same reason the desktop
// head starts it.
_ = app.Services.GetRequiredService<Backlog.Modules.Notifications.Services.NotificationsStartup>().Start();

// And the repository alias follower, on the same terms and for the same reason the desktop
// head starts it, and stopped with the host.
_ = app.Services.StartRepositoryAliasFollower(app.Lifetime.ApplicationStopping);

// And the devbook database refresher: resolving it points every database reader
// at the app's storage, so it has to exist before the first pane opens.
_ = app.Services.GetRequiredService<DevbookDatabaseRefresher>();

// And the Brain's folder watch, after the refresher, for the desktop head's
// reason: the Brain is watched from startup and follows the setting.
app.Services.GetRequiredService<BrainFolderWatch>().Start();

// And the journal's end-of-day send (local ADR 0076 §7): a minute check
// that sends the day's journal task lines to the Inbox at the set time.
app.Services.GetRequiredService<BrainJournalEndOfDay>().Start();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error");
}

// Revalidated on every request, as the storybook's are, and for its reason: with an
// ETag and no Cache-Control a browser invents a freshness window and keeps serving the
// stylesheet it already had. New markup then meets old CSS: the roadmap's day heads,
// once they became <button>s, drew as the platform's white buttons under a cached
// components.css from before the rule that takes a button's own face away. A miss
// costs a 304.
app.UseStaticFiles(new StaticFileOptions
{
    OnPrepareResponse = context =>
        context.Context.Response.Headers.CacheControl = "no-cache, must-revalidate"
});
app.UseAntiforgery();

// The MCP endpoint is always on, so the only thing in front of it is the
// loopback Origin check the desktop listener makes too.
app.UseWhen(
    // The hook telemetry route beside /mcp is the same surface, so it goes
    // behind the same Origin check.
    context => context.Request.Path.StartsWithSegments(BacklogMcpServerRegistration.EndpointPath)
        || context.Request.Path.StartsWithSegments(BacklogTelemetryEndpoint.RoutePath)
        // And Claude Code's OTLP logs (local ADR 0024), on the same terms.
        || context.Request.Path.StartsWithSegments(ClaudeCodeLogsEndpoint.RoutePath)
        // And the session-request long poll a dispatcher waits on (local ADR 0038).
        || context.Request.Path.StartsWithSegments(SessionRequestWaitEndpoint.RoutePath)
        // And the report a scheduled run's hook posts (local ADR 0051).
        || context.Request.Path.StartsWithSegments(ScheduleRunReportEndpoint.RoutePath)
        // And the note the herdr Changes mod leaves on a changed line (local ADR 0058 §4).
        || context.Request.Path.StartsWithSegments(ChangeNoteEndpoint.RoutePath)
        // And the question relay's hook script (local ADR 0041).
        || context.Request.Path.StartsWithSegments(AskBacklogHook.RoutePath),
    branch => branch.Use(async (context, next) =>
    {
        // The same predicate the desktop listener refuses on, and the same
        // handling of a header sent twice — two Origins is not something a
        // browser produces, so honouring either would be choosing which caller to
        // believe. Forbidden rather than Unauthorized: there is no credential the
        // caller could supply and retry with.
        var origin = context.Request.Headers.Origin;

        if (origin.Count > 1 || !McpLoopbackGuard.IsLoopbackOrigin(origin.Count == 0 ? null : origin[0]))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return;
        }

        // No token, so no grant: the harness's caller holds every grantable scope, and the
        // tools' scope policies (local ADR 0058 §4) still run against it. A principal already
        // on the request — a test's — is left where it is.
        if (context.User.Identity?.IsAuthenticated != true) context.User = McpScopePolicies.HarnessCaller;

        await next(context);
    }));

app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode()
    .AddAdditionalAssemblies(typeof(Routes).Assembly);

// The read-only tools, on the pipeline above. Aspire binds localhost:0 for every
// endpoint in this repository, so this harness's port is whatever this run was
// given — read it off the Aspire dashboard, never from a previous session.
app.MapMcp(BacklogMcpServerRegistration.EndpointPath);

// And the question relay's hook script the desktop app serves beside /mcp (local ADR
// 0041). Served only: the harness is not the installed app, so it writes no hooks folder.
app.MapGet(AskBacklogHook.RoutePath, () => Results.Bytes(AskBacklogHook.Bytes, AskBacklogHook.ContentType));

// And the Events map's stand-in tiles, from this origin, while the fake map is on.
if (fakeEventMap)
{
    app.MapGet(HarnessEventMapTiles.RoutePattern, (int z, int x, int y) =>
        Results.Bytes(HarnessEventMapTiles.Tile(z, x, y), HarnessEventMapTiles.ContentType));
}

// And the hook telemetry a session forwards, attributed to the run it is driving —
// into this harness's profile folders, which are the real ones.
app.MapPost(BacklogTelemetryEndpoint.RoutePath, async context =>
{
    context.Response.StatusCode = await BacklogTelemetryEndpoint.AcceptAsync(
        context.Request.Body,
        context.Request.ContentLength,
        context.RequestServices.GetRequiredService<IDeliveryRunTelemetry>(),
        context.RequestServices.GetService<SessionPrompts>(),
        context.RequestAborted);
});

// And Claude Code's OpenTelemetry logs, whose api_request events go into this
// harness's backlog.db — the workspace's, as in the app (local ADR 0024). No token
// here, for the reason the MCP endpoint has none.
app.MapPost(ClaudeCodeLogsEndpoint.RoutePath, async context =>
{
    var reply = await ClaudeCodeLogsEndpoint.AcceptAsync(
        context.Request.Body,
        context.Request.ContentLength,
        context.Request.ContentType,
        context.Request.Headers.ContentEncoding,
        context.RequestServices.GetRequiredService<IClaudeApiRequestStore>(),
        context.RequestAborted);

    context.Response.StatusCode = reply.StatusCode;
    if (reply.ContentType is not null) context.Response.ContentType = reply.ContentType;
    if (reply.Failure is not null) ProgramLog.TelemetryNotStored(app.Logger, reply.Failure);
    if (reply.RetryAfterSeconds is { } retryAfter) context.Response.Headers.RetryAfter = retryAfter.ToString(System.Globalization.CultureInfo.InvariantCulture);
    if (reply.Body.Length > 0) await context.Response.Body.WriteAsync(reply.Body, context.RequestAborted);
});

// And the long poll a dispatcher waits on for session requests (local ADR 0038 §4),
// over this harness's backlog.db. No token here, for the reason the MCP endpoint has
// none; 404 while the session-requests flag is off.
app.MapGet(SessionRequestWaitEndpoint.RoutePath, async context =>
{
    SessionRequestWaitEndpoint.Reply reply;

    try
    {
        reply = await SessionRequestWaitEndpoint.WaitAsync(
            context.RequestServices.GetRequiredService<ISessionRequestStore>(),
            context.RequestServices.GetRequiredService<IAppFeatureSettings>(),
            TimeProvider.System,
            context.RequestAborted,
            questions: context.RequestServices.GetService<IWaitingQuestionStore>(),
            sessions: context.RequestServices.GetService<IAgentSessionSource>(),
            sessionId: context.Request.Query["sessionId"].ToString(),
            loops: context.RequestServices.GetService<ILoopRegister>(),
            contact: context.RequestServices.GetService<DispatcherContact>(),
            limits: context.RequestServices.GetService<IAgentLimitsReader>());
    }
    catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
    {
        return;
    }

    context.Response.StatusCode = reply.StatusCode;
    if (reply.Failure is not null && reply.StatusCode == 503) ProgramLog.SessionRequestQueueUnreadable(app.Logger, reply.Failure);
    else if (reply.Failure is not null) ProgramLog.SessionRequestWaitServedPastFailure(app.Logger, reply.Failure);
    if (reply.RetryAfterSeconds is { } retryAfter) context.Response.Headers.RetryAfter = retryAfter.ToString(System.Globalization.CultureInfo.InvariantCulture);
    if (reply.Body.Length == 0) return;

    context.Response.ContentType = SessionRequestWaitEndpoint.Reply.ContentType;
    await context.Response.Body.WriteAsync(reply.Body, context.RequestAborted);
});

// And the report a scheduled run's hook posts (local ADR 0051 §1), into this harness's
// backlog.db. No token here, for the reason the MCP endpoint has none; 404 while the
// sessions flag is off.
app.MapPost(ScheduleRunReportEndpoint.RoutePath, async context =>
{
    var reply = await ScheduleRunReportEndpoint.AcceptAsync(
        context.Request.Body,
        context.Request.ContentLength,
        context.RequestServices.GetRequiredService<IScheduleRegister>(),
        context.RequestServices.GetRequiredService<IAppFeatureSettings>(),
        context.RequestServices.GetService<IAgentSessionSource>(),
        TimeProvider.System,
        context.RequestAborted);

    context.Response.StatusCode = reply.StatusCode;
    if (reply.Failure is not null) ProgramLog.ScheduleRunReportNotRecorded(app.Logger, reply.Failure);
    if (reply.RetryAfterSeconds is { } retryAfter) context.Response.Headers.RetryAfter = retryAfter.ToString(System.Globalization.CultureInfo.InvariantCulture);
    if (reply.Body.Length == 0) return;

    context.Response.ContentType = ScheduleRunReportEndpoint.Reply.ContentType;
    await context.Response.Body.WriteAsync(reply.Body, context.RequestAborted);
});

// And the note the herdr Changes mod leaves on a changed line, into this harness's own note
// store. No token here, for the reason the MCP endpoint has none.
app.MapPost(ChangeNoteEndpoint.RoutePath, async context =>
{
    var reply = await ChangeNoteEndpoint.AcceptAsync(
        context.Request.Body,
        context.Request.ContentLength,
        context.RequestServices.GetRequiredService<IDevbookAnnotationStore>(),
        context.RequestServices.GetRequiredService<IDevbookFolderSource>(),
        context.RequestServices.GetRequiredService<IRepositoryDirectory>(),
        context.RequestAborted);

    context.Response.StatusCode = reply.StatusCode;
    context.Response.ContentType = ChangeNoteEndpoint.Reply.ContentType;
    await context.Response.Body.WriteAsync(reply.Body, context.RequestAborted);
});

app.Run();

static GitHubSettingsStore CreateLocalDevelopmentGitHubSettingsStore(string contentRootPath, Func<string> rootDirectory)
{
    var settingsPath = Environment.GetEnvironmentVariable("BACKLOG_GITHUB_SETTINGS_PATH");
    if (string.IsNullOrWhiteSpace(settingsPath))
    {
        settingsPath = Path.Combine(contentRootPath, "obj", "local-development", "github.settings.json");
    }

    // The machine half goes in the harness's own build output, so a development
    // session never touches a real per-user file; the shared registry goes where
    // the workspace root says, because that is what the app under test reads.
    var settings = new GitHubSettingsStore(settingsPath, rootDirectory);
    var repositoryRoot = ResolveRepositoryRoot(contentRootPath);
    if (repositoryRoot is null)
    {
        return settings;
    }

    // Ensured rather than set. The registry is the workspace's shared one and
    // travels to every paired device (local ADR 0021), so a seed that replaced the
    // list dropped every other repository and its account binding on each start,
    // and reset the folder choices of the row it kept. Upserting adds this
    // checkout when it is missing, moves only its clone directory when it is not,
    // and leaves everything else as somebody configured it. When another
    // repository already has the "backlog" alias, this one takes a free alias, so
    // nothing below may assume the alias — the clone directory finds the row.
    //
    // A refusal is reported rather than thrown: the harness still starts, without
    // its seed, and a host that cannot be started cannot show why. No logger
    // exists yet at this point, so it goes to standard error, which Aspire shows
    // in the resource's console log.
    if (settings.EnsureRepository(new GitHubRepositoryRef("backlog", "JSdotNet", "Backlog")
        {
            CloneDirectory = repositoryRoot,
            DevbookFolders = DevbookFolderSetting.Defaults()
        }) is Error error)
    {
        Console.Error.WriteLine($"The harness could not seed JSdotNet/Backlog into the repository registry at {settings.RegistryPath}: {error.Message}");
    }

    return settings;
}

static void AddAzureFoundryCostClient(IServiceCollection services, AzureFoundrySettingsStore settings)
{
    var localEndpoint = Environment.GetEnvironmentVariable("BACKLOG_AZURE_FOUNDRY_LOCAL_ENDPOINT");

    if (string.IsNullOrWhiteSpace(localEndpoint) || !IsLocalAzureFoundrySeed(settings.Current))
    {
        services.AddAzureFoundryCostClient();
        return;
    }

    services.AddSingleton<IAzureManagementTokenSource, LocalAzureManagementTokenSource>();
    services.AddAzureFoundryCostClient(new Uri(localEndpoint));
}

static AzureFoundrySettingsStore CreateLocalDevelopmentAzureFoundrySettingsStore(string contentRootPath)
{
    var settingsPath = Environment.GetEnvironmentVariable("BACKLOG_AZURE_FOUNDRY_SETTINGS_PATH");
    if (string.IsNullOrWhiteSpace(settingsPath))
    {
        settingsPath = Path.Combine(contentRootPath, "obj", "local-development", "azure-foundry.settings.json");
    }

    var settings = new AzureFoundrySettingsStore(settingsPath);
    SeedLocalAzureFoundrySettings(settings);
    return settings;
}

// Every git worktree shares one Backlog.Debug workspace and therefore one
// Azure Foundry settings file, while the azure-foundry-test service binds a
// fresh dynamic port per Aspire session. A seed left behind by an earlier
// session (any worktree) therefore points at a port nobody listens on any
// more, and "Create plan" fails with a connection refused. The seed is told
// apart from a person's own configuration by its API key: the marker below
// is never a real key, so a stored configuration carrying it is ours to
// overwrite with this session's endpoint, and anything else is left alone.
static void SeedLocalAzureFoundrySettings(AzureFoundrySettingsStore settings)
{
    var localEndpoint = Environment.GetEnvironmentVariable("BACKLOG_AZURE_FOUNDRY_LOCAL_ENDPOINT");
    if (string.IsNullOrWhiteSpace(localEndpoint) || HasUserConfiguredAzureFoundry(settings.Current))
    {
        return;
    }

    var error = settings.SetConnection(localEndpoint, LocalAzureFoundryDeployment, LocalAzureFoundryApiKeyMarker, AzureFoundrySettingsStore.DefaultApiVersion)
        ?? settings.SetCostScope(LocalAzureFoundryCostScope);
    if (error is not null)
    {
        throw new InvalidOperationException(error);
    }
}

// A configuration is the user's own unless its API key is the local seed's
// marker. An endpoint or deployment with no key at all is still the user's:
// a half-entered form is not something the harness gets to finish for them.
static bool HasUserConfiguredAzureFoundry(AzureFoundrySettings settings) =>
    !IsLocalAzureFoundrySeed(settings)
    && (!string.IsNullOrWhiteSpace(settings.Endpoint)
        || !string.IsNullOrWhiteSpace(settings.Deployment)
        || !string.IsNullOrWhiteSpace(settings.ApiKey));

static bool IsLocalAzureFoundrySeed(AzureFoundrySettings settings) =>
    string.Equals(settings.ApiKey, LocalAzureFoundryApiKeyMarker, StringComparison.Ordinal);


static AppFeatureSettingsStore CreateLocalDevelopmentFeatureSettingsStore(string contentRootPath)
{
    var settingsPath = Environment.GetEnvironmentVariable("BACKLOG_FEATURE_SETTINGS_PATH");
    if (string.IsNullOrWhiteSpace(settingsPath))
    {
        settingsPath = Path.Combine(contentRootPath, "obj", "local-development", "feature.settings.json");
    }

    return new AppFeatureSettingsStore(AppFeatures.All, settingsPath);
}

static WorkingHoursSettingsStore CreateLocalDevelopmentWorkingHoursSettingsStore(string contentRootPath)
{
    var settingsPath = Environment.GetEnvironmentVariable("BACKLOG_WORKING_HOURS_SETTINGS_PATH");
    if (string.IsNullOrWhiteSpace(settingsPath))
    {
        settingsPath = Path.Combine(contentRootPath, "obj", "local-development", "working-hours.settings.json");
    }

    return new WorkingHoursSettingsStore(settingsPath);
}

static InboxRoutingRulesStore CreateLocalDevelopmentInboxRoutingRulesStore(string contentRootPath)
{
    var settingsPath = Environment.GetEnvironmentVariable("BACKLOG_INBOX_ROUTING_RULES_PATH");
    if (string.IsNullOrWhiteSpace(settingsPath))
    {
        settingsPath = Path.Combine(contentRootPath, "obj", "local-development", "inbox-routing-rules.settings.json");
    }

    return new InboxRoutingRulesStore(settingsPath);
}

static MyDayPreferencesStore CreateLocalDevelopmentMyDayPreferencesStore(string contentRootPath)
{
    var settingsPath = Environment.GetEnvironmentVariable("BACKLOG_MY_DAY_PREFERENCES_PATH");
    if (string.IsNullOrWhiteSpace(settingsPath))
    {
        settingsPath = Path.Combine(contentRootPath, "obj", "local-development", "my-day-preferences.settings.json");
    }

    return new MyDayPreferencesStore(settingsPath);
}

static IterationSettingsStore CreateLocalDevelopmentIterationSettingsStore(string contentRootPath)
{
    var settingsPath = Environment.GetEnvironmentVariable("BACKLOG_ITERATION_SETTINGS_PATH");
    if (string.IsNullOrWhiteSpace(settingsPath))
    {
        settingsPath = Path.Combine(contentRootPath, "obj", "local-development", "iteration-settings.settings.json");
    }

    return new IterationSettingsStore(settingsPath);
}

static CaptureSourcesSettingsStore CreateLocalDevelopmentCaptureSourcesSettingsStore(string contentRootPath)
{
    var settingsPath = Environment.GetEnvironmentVariable("BACKLOG_CAPTURE_SOURCES_SETTINGS_PATH");
    if (string.IsNullOrWhiteSpace(settingsPath))
    {
        settingsPath = Path.Combine(contentRootPath, "obj", "local-development", "capture-sources.settings.json");
    }

    return new CaptureSourcesSettingsStore(settingsPath);
}

static ConnectedTargetsSettingsStore CreateLocalDevelopmentConnectedTargetsSettingsStore(string contentRootPath)
{
    var settingsPath = Environment.GetEnvironmentVariable("BACKLOG_CONNECTED_TARGETS_SETTINGS_PATH");
    if (string.IsNullOrWhiteSpace(settingsPath))
    {
        settingsPath = Path.Combine(contentRootPath, "obj", "local-development", "connected-targets.settings.json");
    }

    return new ConnectedTargetsSettingsStore(settingsPath);
}

static ISpecManagerTokenStore CreateLocalDevelopmentSpecManagerTokenStore(string contentRootPath)
{
    var credentialsPath = Environment.GetEnvironmentVariable("BACKLOG_SPEC_MANAGER_CREDENTIALS_PATH");
    if (string.IsNullOrWhiteSpace(credentialsPath))
    {
        credentialsPath = Path.Combine(contentRootPath, "obj", "local-development", "spec-manager-credentials.json");
    }

    return SpecManagerTokenStoreFactory.Create(credentialsPath);
}

static CaptureRunLogStore CreateLocalDevelopmentCaptureRunLogStore(string contentRootPath)
{
    var logPath = Environment.GetEnvironmentVariable("BACKLOG_CAPTURE_RUN_LOG_PATH");
    if (string.IsNullOrWhiteSpace(logPath))
    {
        logPath = Path.Combine(contentRootPath, "obj", "local-development", "capture-runs.json");
    }

    return new CaptureRunLogStore(logPath);
}

static CaptureTargetLedgerStore CreateLocalDevelopmentCaptureTargetLedgerStore(string contentRootPath)
{
    var ledgerPath = Environment.GetEnvironmentVariable("BACKLOG_CAPTURE_TARGETS_PATH");
    if (string.IsNullOrWhiteSpace(ledgerPath))
    {
        ledgerPath = Path.Combine(contentRootPath, "obj", "local-development", "capture-targets.json");
    }

    return new CaptureTargetLedgerStore(ledgerPath);
}

static DeviceIdentityStore CreateLocalDevelopmentDeviceIdentityStore(string contentRootPath)
{
    var settingsPath = Environment.GetEnvironmentVariable("BACKLOG_DEVICE_IDENTITY_PATH");
    if (string.IsNullOrWhiteSpace(settingsPath))
    {
        settingsPath = Path.Combine(contentRootPath, "obj", "local-development", "device.json");
    }

    return new DeviceIdentityStore(settingsPath);
}

// Per worktree, beside the harness's GitHub settings, so a pin made in a development
// session is neither the installed app's nor another worktree's.
static PullRequestPinsStore CreateLocalDevelopmentPullRequestPinsStore(string contentRootPath)
{
    var settingsPath = Environment.GetEnvironmentVariable("BACKLOG_PULL_REQUEST_PINS_PATH");
    if (string.IsNullOrWhiteSpace(settingsPath))
    {
        settingsPath = Path.Combine(contentRootPath, "obj", "local-development", "pull-request-pins.json");
    }

    return new PullRequestPinsStore(settingsPath);
}

static ShellNavigationStore CreateLocalDevelopmentShellNavigationStore(string contentRootPath)
{
    var settingsPath = Environment.GetEnvironmentVariable("BACKLOG_SHELL_NAVIGATION_SETTINGS_PATH");
    if (string.IsNullOrWhiteSpace(settingsPath))
    {
        settingsPath = Path.Combine(contentRootPath, "obj", "local-development", "shell-navigation.settings.json");
    }

    return new ShellNavigationStore(settingsPath);
}

static AzureMapsSettingsStore CreateLocalDevelopmentAzureMapsSettingsStore(string contentRootPath)
{
    var settingsPath = Environment.GetEnvironmentVariable("BACKLOG_AZURE_MAPS_SETTINGS_PATH");
    if (string.IsNullOrWhiteSpace(settingsPath))
    {
        settingsPath = Path.Combine(contentRootPath, "obj", "local-development", "azure-maps.settings.json");
    }

    return new AzureMapsSettingsStore(settingsPath);
}

static ClaudeSettingsStore CreateLocalDevelopmentClaudeSettingsStore(string contentRootPath)
{
    var settingsPath = Environment.GetEnvironmentVariable("BACKLOG_CLAUDE_SETTINGS_PATH");
    if (string.IsNullOrWhiteSpace(settingsPath))
    {
        settingsPath = Path.Combine(contentRootPath, "obj", "local-development", "claude.settings.json");
    }

    return new ClaudeSettingsStore(settingsPath);
}

// The harness's registered clones, and the main checkout of the worktree it runs from when
// that is a linked worktree; see MainCheckoutSessionRepositoryResolver.
MainCheckoutSessionRepositoryResolver HarnessCheckouts(IServiceProvider sp)
{
    var settings = sp.GetRequiredService<GitHubSettingsStore>();
    var registered = new SettingsSessionRepositoryResolver(settings);
    var checkout = ResolveRepositoryRoot(builder.Environment.ContentRootPath);
    var main = DevelopmentWorkspace.MainCheckoutOf(checkout);
    var seeded = settings.Current.Repositories.FirstOrDefault(repository =>
        string.Equals(repository.CloneDirectory, checkout, StringComparison.OrdinalIgnoreCase));

    return new MainCheckoutSessionRepositoryResolver(
        registered,
        main is null || seeded is null ? null : new RegisteredClone(seeded.FullName, main));
}

static string? ResolveRepositoryRoot(string contentRootPath)
{
    var configured = Environment.GetEnvironmentVariable("BACKLOG_REPOSITORY_ROOT");
    if (!string.IsNullOrWhiteSpace(configured) && Directory.Exists(configured))
    {
        return Path.GetFullPath(configured);
    }

    var current = new DirectoryInfo(contentRootPath);
    while (current is not null)
    {
        if (Directory.Exists(Path.Combine(current.FullName, ".github")) &&
            (Directory.Exists(Path.Combine(current.FullName, ".git")) || File.Exists(Path.Combine(current.FullName, ".git"))))
        {
            return current.FullName;
        }

        current = current.Parent;
    }

    return null;
}

/// <summary>The log messages the top-level statements above write (org ADR 0007).
/// LoggerMessage.Define rather than [LoggerMessage], for the reason
/// <c>GitHubOwnerSignIn</c> in the sync service gives: a web project here sees two
/// copies of the logging source generator.</summary>
internal static class ProgramLog
{
    private static readonly Action<ILogger, Exception?> TelemetryNotStoredMessage = LoggerMessage.Define(
        LogLevel.Error, new EventId(1, nameof(TelemetryNotStored)), "Claude Code's telemetry could not be stored; the exporter was asked to retry.");

    private static readonly Action<ILogger, Exception?> SessionRequestQueueUnreadableMessage = LoggerMessage.Define(
        LogLevel.Error, new EventId(2, nameof(SessionRequestQueueUnreadable)), "The session request queue could not be read; the dispatcher was asked to retry.");

    private static readonly Action<ILogger, Exception?> SessionRequestWaitServedPastFailureMessage = LoggerMessage.Define(
        LogLevel.Error, new EventId(3, nameof(SessionRequestWaitServedPastFailure)), "The session request wait was served past a failure to read the deliveries or record the dispatcher's check-in.");

    private static readonly Action<ILogger, Exception?> ScheduleRunReportNotRecordedMessage = LoggerMessage.Define(
        LogLevel.Error, new EventId(4, nameof(ScheduleRunReportNotRecorded)), "A scheduled run's report could not be recorded; the hook was asked to retry.");

    private static readonly Action<ILogger, Exception?> EventsSeedSkippedMessage = LoggerMessage.Define(
        LogLevel.Warning, new EventId(5, nameof(EventsSeedSkipped)), "The events seed was skipped: this build or workspace may be the installed app's own.");

    public static void TelemetryNotStored(ILogger logger, Exception exception) => TelemetryNotStoredMessage(logger, exception);

    public static void SessionRequestQueueUnreadable(ILogger logger, Exception exception) => SessionRequestQueueUnreadableMessage(logger, exception);

    public static void SessionRequestWaitServedPastFailure(ILogger logger, Exception exception) => SessionRequestWaitServedPastFailureMessage(logger, exception);

    public static void ScheduleRunReportNotRecorded(ILogger logger, Exception exception) => ScheduleRunReportNotRecordedMessage(logger, exception);

    public static void EventsSeedSkipped(ILogger logger) => EventsSeedSkippedMessage(logger, null);
}
