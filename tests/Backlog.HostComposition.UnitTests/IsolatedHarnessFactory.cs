using Backlog.Infrastructure.FileSystem;
using Backlog.Modules.Sessions.Contracts;
using Backlog.Modules.Sessions.Extensions;
using Backlog.Tests;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Backlog.HostComposition.UnitTests;

/// <summary>
/// A browser harness started the way the AppHost starts it, over files of the
/// test's own.
/// <para>
/// Development on purpose, for the reason <see cref="WebHarnessHostTests"/> gives:
/// the generic host only turns <c>ValidateOnBuild</c> and <c>ValidateScopes</c> on
/// there, and that validation is what turns an unsatisfiable registration into a
/// startup failure.
/// </para>
/// <para>
/// The isolation is the other half, and it is not optional. The desktop harness
/// composes the per-user workspace — <c>Backlog.Debug</c> in a Debug build, the
/// real <c>Backlog</c> folder in a Release one — and seeds its checkout into the
/// repository registry there, which replicates to a person's other devices. What
/// is redirected, and what is not:
/// </para>
/// <list type="bullet">
/// <item>Everything resolved from <see cref="WorkspaceSettingsStore"/> —
/// <c>backlog.db</c>, the shared registry, the caches, the backup settings — goes
/// to a fresh temporary folder per factory, by replacing the store.</item>
/// <item>Every per-machine file the harness takes from a <c>BACKLOG_*</c>
/// variable goes to one temporary folder per process; see
/// <see cref="HarnessIsolation"/>.</item>
/// <item>GitHub: every API call is refused and <c>gh</c> is never started; see
/// <see cref="GitHubIsolation"/>. <c>git</c> itself is not covered: a test that
/// fetches, pulls or clones through <c>ILocalGitRepositoryService</c> reaches the
/// remote.</item>
/// <item>The Sessions sources that scan the agent profile folders (this machine's
/// sessions, activity and delivery runs) are replaced by doubles that answer
/// none, unless a subclass turns <see cref="ReplacesProfileReaders"/> off.</item>
/// <item>Not redirected: <c>usage-reset.settings.json</c>,
/// <c>planning-velocity.settings.json</c> and <c>spend-budgets.settings.json</c>,
/// which the harness names with no variable and which still land in this
/// worktree's <c>obj/local-development</c>; and, in the agent profile folders, the
/// plan-usage accounts and devbook sync verdicts the harness reads, the delivery
/// runs its run tools write, and the delivery-run telemetry, which only
/// <see cref="TelemetryEndpointGateTests"/> posts to, through a recording
/// double.</item>
/// </list>
/// <para>
/// The mobile harness composes no workspace store, so nothing is replaced for it;
/// its two file variables are among <see cref="HarnessIsolation"/>'s, so its
/// outbox and device credential stay off the files a mobile harness the AppHost
/// runs in this worktree holds open.
/// </para>
/// <para>
/// Hosts here share one process, and with it every static a host sets. The one
/// that bit: the devbook database location, which each desktop host's app
/// refresher points at its own workspace. A host that stopped used to leave its
/// delegate in place, and the next host's import read a disposed service provider
/// through it (<see cref="ImportPlanChangeSetTests"/>, intermittently). The
/// refresher now hands the location back when its host stops; see
/// <c>DevbookDatabaseLocation.Attach</c>.
/// </para>
/// </summary>
internal abstract class IsolatedHarnessFactory<TEntryPoint> : WebApplicationFactory<TEntryPoint>
    where TEntryPoint : class
{
    /// <summary>This factory's workspace. Asking for it is also what runs
    /// <see cref="HarnessIsolation"/>'s static constructor, so the variables are
    /// set before this factory's host is built — which is when the harness reads
    /// them.</summary>
    private readonly string _workspace = HarnessIsolation.NewWorkspace();

    /// <summary>Whether the sources that scan the agent profile folders are replaced. Off only
    /// for a test of the host's own registrations, which must not read through them.</summary>
    protected virtual bool ReplacesProfileReaders => true;

    protected sealed override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");

        ConfigureHarness(builder);

        // Test services, so they run after the harness's own registrations
        // whatever a subclass does above: the last registration is the one resolved.
        builder.ConfigureTestServices(services =>
        {
            services.IsolateGitHub();

            if (!services.Any(descriptor => descriptor.ServiceType == typeof(WorkspaceSettingsStore))) return;

            services.RemoveAll<WorkspaceSettingsStore>();

            // The probe answers "no synced folder", so whether this machine has
            // OneDrive signed in is not something a host test depends on. With no
            // settings file yet, the root is the folder itself.
            services.AddSingleton(_ => new WorkspaceSettingsStore(
                _workspace,
                Path.Combine(_workspace, "settings.json"),
                _ => null));

            if (ReplacesProfileReaders) ReplaceProfileReaders(services);
        });
    }

    /// <summary>Removed and not only added to: the unkeyed session and activity composites
    /// collect every keyed registration, so a double beside the original leaves it read.</summary>
    internal static void ReplaceProfileReaders(IServiceCollection services)
    {
        // Private to SessionsAdapterRegistration; HarnessIsolationTests fails if it changes.
        const string localActivityKey = "activity.local";

        services.RemoveAllKeyed<IAgentSessionSource>(SessionsAdapterRegistration.LocalSourceKey);
        services.AddKeyedSingleton<IAgentSessionSource>(SessionsAdapterRegistration.LocalSourceKey, new StubSessionSource());

        services.RemoveAllKeyed<IAgentActivitySource>(localActivityKey);
        services.AddKeyedSingleton<IAgentActivitySource>(localActivityKey, new NoActivity());

        services.RemoveAll<IDeliveryRunSource>();
        services.AddSingleton<IDeliveryRunSource>(new NoRuns());
    }

    /// <summary>What a test class adds — its feature switches, its doubles.</summary>
    protected virtual void ConfigureHarness(IWebHostBuilder builder)
    {
    }

    /// <summary>Stops the host, then lets go of the databases it pooled in this
    /// factory's workspace, so they close now rather than at the process's exit; see
    /// <see cref="HarnessDatabases"/>. <c>Dispose()</c> comes here as well.</summary>
    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync().ConfigureAwait(false);

        HarnessDatabases.Release(_workspace);
    }
}

/// <summary>An activity log with nothing in it, whatever the horizon.</summary>
internal sealed class NoActivity : IAgentActivitySource
{
    public Task<AgentActivityLog> GetActivityAsync(DateTimeOffset since, CancellationToken cancellationToken = default) =>
        Task.FromResult(AgentActivityLog.Empty with { Since = since });
}

/// <summary>A machine with no delivery runs.</summary>
internal sealed class NoRuns : IDeliveryRunSource
{
    public Task<DeliveryRunCatalog> GetRunsAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(DeliveryRunCatalog.Empty);
}

/// <summary>
/// The one temporary folder this test process gives the harnesses, and both
/// harnesses' <c>BACKLOG_*</c> file variables pointed into it.
/// <para>
/// Once per process, in the static constructor, and never per test: an
/// environment variable is process-wide and xUnit runs the classes in parallel, so
/// a variable set per test would move the files of a harness another class is
/// still running.
/// </para>
/// <para>
/// Every variable in either harness's <c>Program</c> that names a file or a
/// folder is here, and <see cref="HarnessIsolationTests"/> reads both files to
/// keep it so. The one the desktop harness reads that does not is left alone, as
/// <see cref="NotFiles"/>: <c>BACKLOG_REPOSITORY_ROOT</c> says which checkout to
/// seed.
/// </para>
/// </summary>
internal static class HarnessIsolation
{
    private static readonly TemporaryDirectory Temp = new("backlog-host-composition");

    /// <summary>Each variable, the name its file or folder gets, and whether the
    /// variable names a folder rather than a file.</summary>
    private static readonly (string Variable, string Name, bool IsFolder)[] Overrides =
    [
        ("BACKLOG_GITHUB_SETTINGS_PATH", "github.settings.json", false),
        ("BACKLOG_DEVICE_IDENTITY_PATH", "device.json", false),
        ("BACKLOG_DESKTOP_DEVICE_CREDENTIAL_PATH", "device-credential.json", false),
        ("BACKLOG_DESKTOP_DEVICE_KEY_PATH", "device-key.json", false),
        ("BACKLOG_DESKTOP_TASK_SYNC_STATE_PATH", "task-sync-state.json", false),
        ("BACKLOG_DESKTOP_SESSION_SYNC_PATH", "session-sync", true),
        ("BACKLOG_DESKTOP_ANNOTATION_SYNC_PATH", "annotation-sync", true),
        ("BACKLOG_DESKTOP_BACKUP_STATE_PATH", "backup-state.json", false),
        ("BACKLOG_DESKTOP_MCP_AUDIT_PATH", "mcp-audit.db", false),
        ("BACKLOG_DESKTOP_SYNC_SERVICE_SETTINGS_PATH", "sync-service.json", false),
        // A factory replaces the workspace store anyway; this keeps a host that does
        // not (HarnessWorkspaceTests) off the shared per-user workspace too.
        ("BACKLOG_DESKTOP_WORKSPACE_PATH", "workspace", true),
        ("BACKLOG_AZURE_MAPS_SETTINGS_PATH", "azure-maps.settings.json", false),
        ("BACKLOG_FEATURE_SETTINGS_PATH", "feature.settings.json", false),
        ("BACKLOG_WORKING_HOURS_SETTINGS_PATH", "working-hours.settings.json", false),
        ("BACKLOG_INBOX_ROUTING_RULES_PATH", "inbox-routing-rules.settings.json", false),
        ("BACKLOG_MY_DAY_PREFERENCES_PATH", "my-day-preferences.settings.json", false),
        ("BACKLOG_ITERATION_SETTINGS_PATH", "iteration-settings.settings.json", false),
        ("BACKLOG_CAPTURE_SOURCES_SETTINGS_PATH", "capture-sources.settings.json", false),
        ("BACKLOG_CONNECTED_TARGETS_SETTINGS_PATH", "connected-targets.settings.json", false),
        ("BACKLOG_SPEC_MANAGER_CREDENTIALS_PATH", "spec-manager-credentials.json", false),
        ("BACKLOG_CAPTURE_RUN_LOG_PATH", "capture-runs.json", false),
        ("BACKLOG_CAPTURE_TARGETS_PATH", "capture-targets.json", false),
        ("BACKLOG_PULL_REQUEST_PINS_PATH", "pull-request-pins.json", false),
        ("BACKLOG_SHELL_NAVIGATION_SETTINGS_PATH", "shell-navigation.settings.json", false),
        ("BACKLOG_CLAUDE_SETTINGS_PATH", "claude.settings.json", false),
        ("BACKLOG_BRAIN_SETTINGS_PATH", "brain.settings.json", false),
        ("BACKLOG_MOBILE_DEVICE_CREDENTIAL_PATH", "mobile-device-credential.json", false),
        ("BACKLOG_MOBILE_OUTBOX_PATH", "mobile-outbox.db", false)
    ];

    /// <summary>The variables the harnesses read that name no file or folder, so
    /// are not redirected.</summary>
    public static IReadOnlyList<string> NotFiles { get; } =
        ["BACKLOG_REPOSITORY_ROOT"];

    /// <summary>Every variable this class redirects.</summary>
    public static IEnumerable<string> Redirected => Overrides.Select(entry => entry.Variable);

    static HarnessIsolation()
    {
        Root = Temp.Path;
        var machine = Temp.Combine("machine");
        Directory.CreateDirectory(machine);

        foreach (var (variable, name, isFolder) in Overrides)
        {
            var path = Path.Combine(machine, name);
            if (isFolder) Directory.CreateDirectory(path);
            Environment.SetEnvironmentVariable(variable, path);
        }

        // Each factory lets go of its own workspace's databases; the machine files are
        // shared by every factory, so theirs go here, once nothing runs. Best effort
        // still: a temporary folder left behind is the operating system's to clear.
        AppDomain.CurrentDomain.ProcessExit += (_, _) =>
        {
            HarnessDatabases.Release(machine);
            Temp.Dispose();
        };
    }

    /// <summary>
    /// The process's temporary folder. Under it: <c>machine/</c>, holding every
    /// file and folder the variables above name, and one <c>workspace-*</c> folder
    /// per factory, holding what the workspace store resolves. The two
    /// variable-less files the class summary names are not under it.
    /// </summary>
    public static string Root { get; }

    /// <summary>A workspace of one factory's own, so two classes running in
    /// parallel never share a <c>backlog.db</c>.</summary>
    public static string NewWorkspace() => Path.Combine(Root, "workspace-" + Guid.NewGuid().ToString("N"));
}
