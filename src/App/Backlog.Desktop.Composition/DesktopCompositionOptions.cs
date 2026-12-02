using Backlog.UI.Components.AppUpdate;
using Backlog.Infrastructure.AzureFoundry;
using Backlog.Modules.Events.Adapters.AzureMaps;
using Backlog.Modules.Brain.Adapters;
using Backlog.Infrastructure.Claude;
using Backlog.Infrastructure.Copilot;
using Backlog.Infrastructure.FileSystem;
using Backlog.Modules.Work.Adapters.Goals.FileSystem;
using Backlog.Infrastructure.GitHub;
using Backlog.Modules.Work.Adapters.SpecManager;
using Backlog.Modules.Sync.Adapters;
using Backlog.Modules.Capture.Abstractions.Services;
using Backlog.Modules.Insights.Abstractions.Services;
using Backlog.Modules.DevPc.Abstractions;
using Backlog.Modules.Inbox.Abstractions.Services;
using Backlog.Modules.Sessions.Abstractions;
using Backlog.Modules.Work.Abstractions.Tasks.Connectors;
using Backlog.SharedKernel;
using Microsoft.Extensions.DependencyInjection;
using Backlog.Modules.Work.Adapters.FileSystem;

namespace Backlog.Desktop.Composition;

/// <summary>
/// What the two desktop heads do differently, and nothing they do alike.
/// <para>
/// <see cref="DesktopCompositionRegistration.AddDesktopComposition"/> registers the
/// same modules and adapters for both. What it cannot decide for them is here: where
/// each head keeps a machine's files — the installed app under the per-user app-data
/// folder, the harness under its own content root so a session there never rewrites
/// the real ones — which adapter answers a port the harness may not exercise for
/// real, and how long one window's state lives. Every member is required, so a head
/// that forgot one does not compile rather than silently taking the other head's
/// answer.
/// </para>
/// <para>
/// Ports rather than configuration, so this is not an <c>IOptions&lt;T&gt;</c>
/// section: nothing here is read from a settings source, and most of it is a factory
/// over the provider because the store it builds reads other registrations.
/// </para>
/// </summary>
public sealed class DesktopCompositionOptions
{
    /// <summary>Which machine this installation is. An instance rather than a
    /// factory: the identity belongs to the installation, not to whichever surface
    /// first asks, so the head constructs it at startup and <c>device.json</c>
    /// exists from the first start.</summary>
    public required IDeviceIdentitySource DeviceIdentity { get; init; }

    /// <summary>The device half of cloud sync: where this device's registration
    /// credential is kept. DPAPI in the installed app (ADR 0005); a file under the
    /// content root in the harness, so it pairs as a device of its own.</summary>
    public required Func<IServiceProvider, IDeviceCredentialStore> DeviceCredentialStore { get; init; }

    /// <summary>The key this device proves itself with (local ADR 0058 §2): a
    /// non-exportable CNG key, TPM first, in the installed app; a DPAPI-sealed software
    /// key beside the harness's credential, so it lives exactly as long as that does.</summary>
    public required Func<IServiceProvider, IDeviceKeyStore> DeviceKeyStore { get; init; }

    /// <summary>This device's task replication progress, beside the credential and
    /// never under the workspace root: the watermark describes how far this machine
    /// has got, and a workspace root can be a folder some other product syncs.</summary>
    public required Func<IServiceProvider, ITaskSyncStateStore> TaskSyncStateStore { get; init; }

    /// <summary>The folder session replication keeps its two files in.</summary>
    public required string SessionSyncFolder { get; init; }

    /// <summary>The folder annotation replication keeps its progress file in.</summary>
    public required string AnnotationSyncFolder { get; init; }

    /// <summary>The folder the notification exchange keeps its progress file in, or null to
    /// keep it beside the annotation one.</summary>
    public string? NotificationSyncFolder { get; init; }

    /// <summary>The file what the last backup did is kept in.</summary>
    public required string BackupStatePath { get; init; }

    /// <summary>The database file the MCP audit log keeps its records in (local ADR
    /// 0058, Phase 0): per installation, beside the device files, and never the
    /// workspace's <c>backlog.db</c>, which a backup commits to GitHub.</summary>
    public required string McpAuditLogPath { get; init; }

    /// <summary>The file the sync service's address from the Settings page is kept
    /// in.</summary>
    public required string SyncServiceSettingsPath { get; init; }

    /// <summary>The workspace settings store — whose root holds <c>settings.json</c>'s
    /// workspace, <c>backlog.db</c> and the other per-workspace files — or null for the
    /// per-user default every head uses. Optional, unlike the members around it: only
    /// the harness ever sets it, opted into by a variable, so a QA run can work on a
    /// workspace of its own without touching the one every worktree shares.</summary>
    public Func<IServiceProvider, WorkspaceSettingsStore>? WorkspaceSettings { get; init; }

    /// <summary>The feature switches, over <c>AppFeatures.All</c>.</summary>
    public required Func<IServiceProvider, IAppFeatureSettings> FeatureSettings { get; init; }

    /// <summary>Which hours the reader means to be working. The store rather than
    /// the port: the pace store carries the same week (local ADR 0019) and is built
    /// over it.</summary>
    public required Func<IServiceProvider, WorkingHoursSettingsStore> WorkingHoursSettings { get; init; }

    /// <summary>When the assistant's weekly allowance resets.</summary>
    public required Func<IServiceProvider, IUsageResetSettings> UsageResetSettings { get; init; }

    /// <summary>The monthly spend budget per provider, kept per device beside the
    /// usage reset.</summary>
    public required Func<IServiceProvider, ISpendBudgetSettings> SpendBudgetSettings { get; init; }

    /// <summary>The reader's pace, which the roadmap places by. It carries the
    /// working week too, so build it over the registered
    /// <see cref="WorkingHoursSettingsStore"/>.</summary>
    public required Func<IServiceProvider, PlanningVelocitySettingsStore> PlanningVelocitySettings { get; init; }

    /// <summary>The person's My Day preferences — Clear My Day overnight — which the
    /// Tasks screens read and the task feed carries between desktops (local ADR 0032).
    /// The per-user file in the installed app; one under the content root in the
    /// harness, so a switch flipped there is not the installed app's.</summary>
    public required Func<IServiceProvider, MyDayPreferencesStore> MyDayPreferences { get; init; }

    /// <summary>The person's iteration settings — the length and the two-week start —
    /// which the Goals view and the stand-up read and the task feed carries between
    /// desktops (local ADR 0036), seeded once from the <see cref="ShellNavigation"/> store
    /// an earlier build kept them in. The per-user file in the installed app; one under
    /// the content root in the harness, so a length chosen there is not the installed
    /// app's.</summary>
    public required Func<IServiceProvider, IterationSettingsStore> IterationSettings { get; init; }

    /// <summary>The files only this head keeps that an agent checkpoint copies besides the
    /// composed stores' settings files: the installed app's MCP grants (local ADR 0058 §3),
    /// which this composition never names (§9). None in the harness.</summary>
    public IReadOnlyList<string> CheckpointedHeadFiles { get; init; } = [];

    /// <summary>Which surface the shell was last showing.</summary>
    public required Func<IServiceProvider, ShellNavigationStore> ShellNavigation { get; init; }

    /// <summary>Where Capture's monitored sources are kept.</summary>
    public required Func<IServiceProvider, ICaptureSourceSettings> CaptureSourceSettings { get; init; }

    /// <summary>Where what past capture runs said is kept.</summary>
    public required Func<IServiceProvider, ICaptureRunLog> CaptureRunLog { get; init; }

    /// <summary>Where the capture run keeps which targets it has looked at and
    /// what it passed over there.</summary>
    public required Func<IServiceProvider, ICaptureTargetLedger> CaptureTargetLedger { get; init; }

    /// <summary>The repositories and products connected for linked tasks, with their
    /// settings and sync progress (local ADR 0020, §9).</summary>
    public required Func<IServiceProvider, IConnectedTargets> ConnectedTargets { get; init; }

    /// <summary>Where the spec-manager sign-in is kept: the client registration and
    /// the token pair. DPAPI at its default path beside <c>github.json</c> in the
    /// installed app; a file under the content root in the harness, so a sign-in
    /// there is not the installed app's. Never a settings file.</summary>
    public required Func<IServiceProvider, ISpecManagerTokenStore> SpecManagerTokenStore { get; init; }

    /// <summary>The head's configuration, from which the composition binds the sections
    /// its adapters own (ADR 0018 in <c>.devbook/arc42/adr/guidelines/</c>) — today
    /// <c>SpecManager</c>, so a harness can point the app at a local spec-manager. Null
    /// binds nothing, and every adapter keeps the defaults it ships with.</summary>
    public Microsoft.Extensions.Configuration.IConfiguration? Configuration { get; init; }

    /// <summary>The reader's inbox routing rules.</summary>
    public required Func<IServiceProvider, IInboxRoutingRules> InboxRoutingRules { get; init; }

    /// <summary>The GitHub settings, given the workspace root the shared half of
    /// them follows. The composition reloads the store when that root moves.</summary>
    public required Func<Func<string>, GitHubSettingsStore> GitHubSettings { get; init; }

    /// <summary>The pull requests pinned on this device. The per-user file in the
    /// installed app; one under the content root in the harness, so a pin made there
    /// is not the installed app's.</summary>
    public required Func<IServiceProvider, PullRequestPinsStore> PullRequestPins { get; init; }

    /// <summary>The Claude Admin API settings.</summary>
    public required Func<IServiceProvider, ClaudeSettingsStore> ClaudeSettings { get; init; }

    /// <summary>The Azure Foundry connection and cost scope.</summary>
    public required Func<IServiceProvider, AzureFoundrySettingsStore> AzureFoundrySettings { get; init; }

    /// <summary>The Azure Maps key the Events map's tiles and address lookups use (local ADR
    /// 0061 §4): the per-user <c>azure-maps.json</c> in the installed app; one under the content
    /// root in the harness, so a key typed there is not the installed app's.</summary>
    public required Func<IServiceProvider, AzureMapsSettingsStore> AzureMapsSettings { get; init; }

    /// <summary>Dev PC Management's tools adapter: the full one that runs the CLIs
    /// in the installed app, the catalog-only one in the harness.</summary>
    public required Func<IServiceProvider, IDevToolService> DevToolService { get; init; }

    /// <summary>Where the Brain folder setting is kept (local ADR 0026): the
    /// per-user file beside the workspace settings in the installed app; one under
    /// the content root in the harness, so a folder picked there is not the
    /// installed app's.</summary>
    public required Func<IServiceProvider, BrainSettingsStore> BrainSettings { get; init; }

    /// <summary>What opens a devbook folder in an editor.</summary>
    public required Func<IServiceProvider, IFolderEditorLauncher> FolderEditorLauncher { get; init; }

    /// <summary>Whether and how this head updates itself.</summary>
    public required Func<IServiceProvider, IAppUpdateService> AppUpdateService { get; init; }

    /// <summary>What an "open in Copilot CLI" offer starts.</summary>
    public required Func<IServiceProvider, ICopilotCliLauncher> CopilotCliLauncher { get; init; }

    /// <summary>Which registered clone a session's working folder lies inside.</summary>
    public required Func<IServiceProvider, ISessionRepositoryResolver> SessionRepositoryResolver { get; init; }

    /// <summary>The registered clones listed, for the folders an agent may name a notification's
    /// images in (local ADR 0039 §8); null composes none, and every call with images is then
    /// refused.</summary>
    public Func<IServiceProvider, IRegisteredClones>? RegisteredClones { get; init; }

    /// <summary>
    /// The lifetime of the state one window holds: the Tasks and Inbox panes'
    /// state, the save-state band that reads the first, the toast channel, the
    /// Report issue channel, the update window's requests, the Inbox's plan drafter
    /// and triage advisor, and the Devbook's domain store.
    /// <para>
    /// <see cref="ServiceLifetime.Scoped"/> in both heads today. The MAUI head opens a
    /// scope per window's BlazorWebView and may open several windows (local ADR 0043,
    /// §5); the harness has one Blazor Server circuit per visitor. A singleton would
    /// show one window's toasts in every other, and a singleton over the modules'
    /// scoped services is a captive dependency scope validation refuses. Data and
    /// change signals stay singletons, so a write in one window reaches the others
    /// through <c>ITaskChangeSignal</c>; anything resolved from the root that needs a
    /// window reaches it through a process-wide seam each window attaches to, the way
    /// <c>SessionsSurfaceActivator</c> does.
    /// </para>
    /// </summary>
    public required ServiceLifetime WindowStateLifetime { get; init; }
}
