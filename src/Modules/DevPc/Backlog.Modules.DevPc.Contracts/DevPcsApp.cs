using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace Backlog.Modules.DevPc.Contracts;

/// <summary>Where the Dev PCs app reads its tool list, its scripts and the guide from.</summary>
/// <remarks>Decision: local ADR 0103 §4.</remarks>
public enum ToolListSource
{
    /// <summary><c>.tools/</c> on the <c>main</c> branch of this repository on GitHub, read
    /// without a sign-in. The list can be used but not edited.</summary>
    GitHub,

    /// <summary><c>.tools/</c> in a checkout on this PC, named by <see cref="DevPcsSettings.CheckoutPath"/>.
    /// The only source whose list can be edited.</summary>
    Checkout
}

/// <summary>
/// What the Dev PCs app keeps in its settings file: where the list comes from and whether the
/// first start and the one-time import are behind it. The pane's own choices share the file
/// under <c>pane</c> and are kept by <see cref="IToolsViewPreferences"/>.
/// </summary>
/// <remarks>Decision: local ADR 0103 §5.</remarks>
public sealed record DevPcsSettings
{
    /// <summary>Where the list is read from; GitHub until the person chooses a checkout.</summary>
    public ToolListSource Source { get; init; } = ToolListSource.GitHub;

    /// <summary>The checkout's root folder, the one holding <c>.tools</c>; null when none was named.
    /// Kept while the source is GitHub, so switching back finds it filled in.</summary>
    public string? CheckoutPath { get; init; }

    /// <summary>Whether the first start was finished with a list chosen. False shows the start screen.</summary>
    public bool FirstStartDone { get; init; }

    /// <summary>Whether the one-time offer to import old per-PC choices was taken or set aside.</summary>
    public bool ImportOffered { get; init; }

    /// <summary>The free share below which each drive counts as low; every drive at 15 until the person sets one.</summary>
    /// <remarks>Feature: .devbook/domain/dev-pc-management/features.md#disk-space</remarks>
    public DiskLimits DiskLimits { get; init; } = DiskLimits.Defaults;

    /// <summary>The loopback port Dev PCs' own MCP server listens on, <see cref="DefaultMcpPort"/> until
    /// the file names another; read when the app starts (local ADR 0103 §6).</summary>
    public int McpPort { get; init; } = DefaultMcpPort;

    /// <summary>Dev PCs' own port, one above Backlog's 5757, so both apps can be open at once.</summary>
    public const int DefaultMcpPort = 5758;
}

/// <summary>Reads and writes <see cref="DevPcsSettings"/> on this PC.</summary>
public interface IDevPcsSettingsStore
{
    /// <summary>The settings as the file holds them; the defaults when there is no file or it cannot be read.</summary>
    DevPcsSettings Load();

    /// <summary>Writes <paramref name="settings"/>, keeping every other key the file holds.
    /// False, with nothing written, when a disk limit is outside <see cref="DiskLimits.IsInRange"/>, or the
    /// file could not be written or is not one this store may overwrite.</summary>
    bool Save(DevPcsSettings settings);
}

/// <summary>Where the list the app opened with came from.</summary>
public enum ToolListOrigin
{
    /// <summary>There is no list to show: none could be read and no copy was kept, or the checkout
    /// holds none yet and one can be created there (<see cref="ToolListReading.CanEdit"/>).</summary>
    None,

    /// <summary>Read from GitHub just now.</summary>
    GitHub,

    /// <summary>Read from the checkout just now.</summary>
    Checkout,

    /// <summary>The source could not be read, so the last copy the app kept is shown.</summary>
    OfflineCopy
}

/// <summary>
/// One read of the tool list: which file the tools service is to read, whether it may be edited,
/// and the sentence the screens say about it.
/// </summary>
/// <param name="CatalogPath">The list file the tools service reads. For a checkout without a list, the
/// file a new list is written to, which does not exist yet; null when there is neither.</param>
/// <param name="Origin">Where this list came from.</param>
/// <param name="CanEdit">True only for a list read from a checkout, or a checkout a list can be created
/// in (local ADR 0103 §4).</param>
/// <param name="ReadAt">When the list shown was read from its source; null when there is none.</param>
/// <param name="Entries">How many entries the list holds; 0 when there is none.</param>
/// <param name="Message">What the screens say about this read, in one sentence.</param>
/// <param name="Problem">Why the source could not be read, without what is shown instead; null when it was read.</param>
public sealed record ToolListReading(
    string? CatalogPath,
    ToolListOrigin Origin,
    bool CanEdit,
    DateTimeOffset? ReadAt,
    int Entries,
    string Message,
    string? Problem = null)
{
    /// <summary>Whether there is a list to show at all.</summary>
    public bool Found => CatalogPath is not null && Origin is not ToolListOrigin.None;
}

/// <summary>Reads the tool list, its scripts and the guide from the source the settings name, and
/// keeps the last copy it read for a start without a connection.</summary>
/// <remarks>Decision: local ADR 0103 §4.</remarks>
public interface IToolListReader
{
    /// <summary>Reads the list from <paramref name="settings"/>' source, falling back to the kept copy when
    /// the source cannot be read. A checkout folder that holds no list was read, so it answers
    /// <see cref="ToolListOrigin.None"/> with <see cref="ToolListReading.CanEdit"/> and not the copy.</summary>
    Task<ToolListReading> ReadAsync(DevPcsSettings settings, CancellationToken ct = default);
}

/// <summary>The list the Dev PCs app has open: the last read, and a new read when the source or
/// the person asks for one. The <see cref="IDevToolService"/> the app composes answers over it.</summary>
public interface IDevPcsToolList
{
    /// <summary>The last read; null before the first.</summary>
    ToolListReading? Current { get; }

    /// <summary>Reads the list again from the source the settings name now.</summary>
    Task<ToolListReading> ReloadAsync(CancellationToken ct = default);

    /// <summary>The rows and their states, checked apart from the screens: the list a screen's next
    /// write is held to stays the one that screen loaded.</summary>
    /// <remarks>Rule: .devbook/domain/dev-pc-management/requirements.md#requirement-a-write-stops-when-the-list-changed-since-it-was-read</remarks>
    Task<DevToolCatalog> PeekAsync(CancellationToken ct = default);

    /// <summary>Raised after every read.</summary>
    event Action? Reloaded;
}

/// <summary>What an import of old per-PC choices did.</summary>
/// <param name="Imported">Whether anything was copied.</param>
/// <param name="Message">What to tell the person, in one sentence.</param>
public sealed record PerPcChoicesImportResult(bool Imported, string Message);

/// <summary>Takes this PC's old per-PC choices over, once, from a folder the person points at.
/// It reads only that folder and what is directly in it; it searches nothing else.</summary>
/// <remarks>Decision: local ADR 0103 §5.</remarks>
public interface IPerPcChoicesImport
{
    /// <summary>Copies the per-PC choices, herdr account folders and last run found in
    /// <paramref name="folder"/> to this PC's own files.</summary>
    Task<PerPcChoicesImportResult> ImportAsync(string folder, CancellationToken ct = default);
}

/// <summary>Asks the person for a folder; a host without a picker registers none.</summary>
public interface IDevPcsFolderPicker
{
    /// <summary>The folder chosen, or null when the person cancelled.</summary>
    Task<string?> PickFolderAsync(CancellationToken ct = default);
}

/// <summary>
/// The Dev PCs app's files on this PC, all in one folder: the settings, this PC's choices, its
/// last run, and the kept copy of the list with its scripts and guide.
/// </summary>
/// <param name="Root">The app's folder, <c>%LOCALAPPDATA%\DevPCs</c> for an installed app.</param>
/// <remarks>Decision: local ADR 0103 §5.</remarks>
public sealed record DevPcsFolders(string Root)
{
    /// <summary>The app's folder name under <c>%LOCALAPPDATA%</c> for a Release build.</summary>
    public const string FolderName = "DevPCs";

    /// <summary>The app's folder name for a Debug build, kept apart from the installed app's.</summary>
    public const string DebugFolderName = "DevPCs.Debug";

    /// <summary>The settings file: where the list comes from and the pane's choices.</summary>
    public string SettingsPath => Path.Combine(Root, "settings.json");

    /// <summary>This PC's choices and herdr account folders, in the list's own format. The last run
    /// sits beside it as <see cref="DevToolConfigurationPaths.LastRunFileName"/>.</summary>
    public string PcConfigPath => Path.Combine(Root, "this-pc.json");

    /// <summary>The kept copy of the list, its scripts and the guide, laid out as <c>.tools/</c> is.</summary>
    public string ListCopyFolder => Path.Combine(Root, "list");

    /// <summary>The saved setup run, so a restart or a closed app continues it.</summary>
    public string SetupRunPath => Path.Combine(Root, "setup-run.json");

    /// <summary>Where an administrator step's script and the output file it writes are kept.</summary>
    public string ElevatedFolder => Path.Combine(Root, "elevated");

    /// <summary>Which content of each setup script the person has read on this PC.</summary>
    public string ScriptsReadPath => Path.Combine(Root, "scripts-read.json");

    /// <summary>The kept copy's list file.</summary>
    public string ListCopyPath => Path.Combine(ListCopyFolder, DevToolConfigurationPaths.CatalogFileName);

    /// <summary>The bearer token the MCP server takes, made on first need and kept on this PC only.</summary>
    public string McpTokenPath => Path.Combine(Root, "mcp-token");

    /// <summary>The script Claude runs for the MCP server's <c>Authorization</c> header, so the token
    /// stays in <see cref="McpTokenPath"/> and never in Claude's settings.</summary>
    public string McpHeadersScriptPath => Path.Combine(Root, "mcp-headers.mjs");

    /// <summary>The paths the tools service reads for a list at <paramref name="catalogPath"/>:
    /// the list there, and this PC's choices here.</summary>
    public DevToolConfigurationPaths PathsFor(string catalogPath) => new(catalogPath, PcConfigPath);

    /// <summary>The folders of the app under the current user's <c>%LOCALAPPDATA%</c>.</summary>
    /// <param name="debug">True for a Debug build's own folder.</param>
    public static DevPcsFolders ForCurrentUser(bool debug) =>
        new(Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            debug ? DebugFolderName : FolderName));
}
