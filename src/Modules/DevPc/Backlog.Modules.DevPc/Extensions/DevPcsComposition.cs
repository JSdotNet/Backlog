using Backlog.Modules.DevPc.Cli.Disk;
using Backlog.Modules.DevPc.Cli.Setup;
using Backlog.Modules.DevPc.Contracts;
using Backlog.Modules.DevPc.Disk;
using Backlog.Modules.DevPc.FileSystem;
using Backlog.Modules.DevPc.Setup;
using Backlog.Modules.DevPc.ToolList;

namespace Backlog.Modules.DevPc.Extensions;

/// <summary>
/// The Dev PCs app's services over one folder, built alike by the app head and its harness so the
/// two cannot drift; each host registers them and decides only what reads the list's rows.
/// </summary>
/// <param name="Folders">The app's folder on this PC.</param>
/// <param name="Settings">Its settings file.</param>
/// <param name="ToolService">The tools service over the list the settings name; also the list it has open.</param>
/// <param name="Import">The one-time import of old per-PC choices.</param>
/// <param name="Preferences">The tools pane's choices, in the same settings file.</param>
/// <remarks>Decision: local ADR 0103 §1, §4, §5.</remarks>
public sealed record DevPcsComposition(
    DevPcsFolders Folders,
    IDevPcsSettingsStore Settings,
    DevPcsToolService ToolService,
    IPerPcChoicesImport Import,
    IToolsViewPreferences Preferences)
{
    /// <summary>What every host's tools service is built over: this PC, named without an identity,
    /// since the app keeps its choices beside its settings rather than in a per-PC folder.</summary>
    public static PcFolder ThisPc { get; } = new("this-pc", Environment.MachineName);

    /// <summary>The setup run over this composition's list, saved in its folder, with the scripts beside the
    /// list and which of them the person read; each host says what runs a step and restarts the PC:
    /// Windows in the app, a simulation in the harness.</summary>
    /// <remarks>Feature: .devbook/domain/dev-pc-management/features.md#setup-run</remarks>
    public SetupRunCoordinator SetupRun(ISetupStepRunner runner, ISetupRestart restart, IWingetCheck winget, TimeProvider time) =>
        new(
            ToolService,
            new SetupRunStore(Folders.SetupRunPath),
            runner,
            restart,
            winget,
            new SetupScripts(() => ToolService.Current?.CatalogPath, Folders.ScriptsReadPath),
            time,
            OpenListAsync);

    /// <summary>The list open now, or a new read when the last one found none: a setup run started again and each
    /// new listing of the worktrees try once more.</summary>
    private Task<ToolListReading> OpenListAsync(CancellationToken ct) =>
        ToolService.Current is { Found: false } ? ToolService.ReloadAsync(ct) : ToolService.OpenListAsync(ct);

    /// <summary>Disk space over this composition's settings; each host says what reads the drives, runs the
    /// worktree script and finds the session logs: Windows, <see cref="WorktreeScript"/> and the user's homes
    /// in the app, a <see cref="SimulatedDisk"/> in the harness. The host calls <see cref="IDiskSpace.Start"/>.</summary>
    /// <remarks>Feature: .devbook/domain/dev-pc-management/features.md#disk-space</remarks>
    public DiskSpaceCoordinator DiskSpace(IDriveSpaceReader drives, IWorktreeScript script, ISessionLogTimes sessionLogs, TimeProvider time) =>
        new(Settings, drives, script, sessionLogs, time, toolList: ToolService);

    /// <summary>Docker's share of disk space; each host says what Docker is: <see cref="DockerCli"/> in the app,
    /// a <see cref="SimulatedDocker"/> in the harness.</summary>
    /// <remarks>Feature: .devbook/domain/dev-pc-management/features.md#docker-data</remarks>
    public DockerSpaceCoordinator DockerSpace(IDockerEngine engine, TimeProvider time) => new(engine, time);

    /// <summary>The worktree script the list names, in its scripts folder (local ADR 0103 §3); it opens the list
    /// when none is open, since the drives are checked before any screen does.</summary>
    public PowerShellWorktreeScript WorktreeScript() =>
        new(async ct =>
        {
            var reading = await OpenListAsync(ct).ConfigureAwait(false);

            return reading.Found
                ? (PowerShellWorktreeScript.NamedBy(reading.CatalogPath), null)
                : (null, $"The tool list could not be opened: {reading.Message}");
        });

    /// <summary>The setup guide beside the list <see cref="ToolService"/> has open.</summary>
    /// <remarks>Feature: .devbook/domain/dev-pc-management/features.md#setup-guide-in-the-app</remarks>
    public ISetupGuideSource Guide => new SetupGuideFile(ToolService);

    /// <param name="folders">The app's folder on this PC.</param>
    /// <param name="http">What reads GitHub, with no credential on it.</param>
    /// <param name="serviceFor">Builds the tools service over a list file and this PC's choices file:
    /// the CLI-running one in the app, the catalog-only one in the harness.</param>
    /// <param name="gitHubBase">Where the list is read from on GitHub; the repository's main branch when null.</param>
    public static DevPcsComposition Create(
        DevPcsFolders folders,
        HttpClient http,
        Func<DevToolConfigurationPaths, IDevToolService> serviceFor,
        Uri? gitHubBase = null)
    {
        ArgumentNullException.ThrowIfNull(folders);
        ArgumentNullException.ThrowIfNull(http);
        ArgumentNullException.ThrowIfNull(serviceFor);

        var settings = new DevPcsSettingsStore(folders.SettingsPath);
        var reader = new ToolListReader(folders, http, gitHubBase);

        return new DevPcsComposition(
            folders,
            settings,
            new DevPcsToolService(settings, reader, catalogPath => serviceFor(folders.PathsFor(catalogPath))),
            new PerPcChoicesImport(folders),
            new ToolsViewPreferences(folders.SettingsPath));
    }
}
