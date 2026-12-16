using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Backlog.Infrastructure.GitHub;
using Backlog.Infrastructure.Sqlite;
using Backlog.SharedKernel;
using Backlog.SharedKernel.Mcp;
using Backlog.SharedKernel.Storage;
using Microsoft.Data.Sqlite;

namespace Backlog.Infrastructure.FileSystem;

/// <summary>
/// The workspace's own settings file: where the backlog lives, which GitHub
/// repository backs it up and on what schedule, and where branch snapshots are
/// cached when somebody has moved them.
/// <para>
/// The setting itself is deliberately <em>not</em> stored in the backlog folder —
/// it is kept in a fixed per-user location, because a pointer that moves with
/// the thing it points at is no pointer at all. Move the store to a synced
/// folder and this app still knows where you sent it.
/// </para>
/// <para>
/// One file rather than several, because they are one decision: this folder,
/// backed up to that repository, on this schedule. Only the folder itself is a
/// module port — WorkspaceTaskStore implements the module's store port over
/// this one. The repository is named in an adapter type that no abstractions
/// project may see, and its consumers are the desktop settings screen, which
/// takes this adapter directly the way it already takes the GitHub and Claude
/// ones, and <see cref="BackupWorker"/>, which does the backing up.
/// </para>
/// <para>
/// The storage folder used to carry a devbook of its own — a configured set of
/// devbook folders read when no repository was scoped. It no longer does: a
/// devbook belongs to a repository, and the repository rows on the Repositories
/// tab are where its folders are configured. A settings file written while that
/// was still true still opens; the rows it carried are ignored and the next
/// save drops them.
/// </para>
/// <para>
/// The backup repository follows a relabel (local ADR 0060 §3): its alias moves, its
/// owner and name stay. The file is this device's own, so every device moves it from
/// the registry's alias moves.
/// </para>
/// </summary>
public sealed class WorkspaceSettingsStore : IRepositoryAliasKeyedStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly string _settingsPath;

    /// <summary>Serializes the file's writes, and the backup repository's
    /// read-modify-write, between the UI thread and the alias follower's (local ADR
    /// 0060 §3). Re-entrant, so a setter that holds it may save.</summary>
    private readonly Lock _settingsGate = new();

    private readonly Func<string, SyncedFolderMatch?> _detectSyncedFolder;

    /// <summary>The per-user AppData folder name used when nothing overrides it.
    /// A Debug build names it differently from a Release install so a developer
    /// running the app — or the desktop web harness Aspire drives for the same
    /// purpose — always lands in a private, isolated workspace instead of quietly
    /// sharing whatever real backlog is configured on that machine.</summary>
    public const string DefaultAppDataFolderName = AppDataPaths.HeadFolderName;

    /// <summary>The per-user folder <see cref="DefaultAppDataFolderName"/> names
    /// under LocalApplicationData. Where a host composes the per-machine files
    /// whose stores cannot see this one — the sync credential, the sync URL,
    /// each replica's progress — so a Debug head never reads the installed
    /// app's.</summary>
    public static string DefaultAppDataDirectory => AppDataPaths.Head();

    public WorkspaceSettingsStore()
        : this(null)
    {
    }

    public WorkspaceSettingsStore(string? appDataDirectory)
        : this(
            string.IsNullOrWhiteSpace(appDataDirectory)
                ? DefaultAppDataDirectory
                : appDataDirectory,
            Path.Combine(
                string.IsNullOrWhiteSpace(appDataDirectory)
                    ? DefaultAppDataDirectory
                    : appDataDirectory,
                "settings.json"))
    {
    }

    /// <summary>Names the settings file separately from the folder it describes.
    /// Public rather than internal because it is the only way to give a test — or
    /// a session running beside another — a workspace that does not fight over the
    /// real per-user file.</summary>
    public WorkspaceSettingsStore(string appData, string settingsPath)
        : this(appData, settingsPath, new SyncedFolderDetector().Detect)
    {
    }

    /// <summary>Names the sync-folder probe as well, for the same reason as
    /// above: whether the machine running a test has OneDrive signed in is not
    /// something a test may depend on. Production takes
    /// <see cref="SyncedFolderDetector"/>, which reads this machine.</summary>
    public WorkspaceSettingsStore(
        string appData,
        string settingsPath,
        Func<string, SyncedFolderMatch?> detectSyncedFolder)
    {
        Directory.CreateDirectory(appData);

        _detectSyncedFolder = detectSyncedFolder;
        _settingsPath = settingsPath;
        DefaultRootDirectory = appData;

        var settings = ReadSettings();
        RootDirectory = settings?.RootDirectory ?? DefaultRootDirectory;
        RootRepository = settings?.RootRepository?.ToRepository();
        BackupSchedule = settings?.BackupSchedule?.ToSchedule() ?? BackupSchedule.Off;

        // Absent reads as the default port. The shared tokens an earlier build kept here
        // are read only to be retired (local ADR 0058, Phase 1): the listener accepts none
        // of them, and the save after the migration has run drops them.
        McpServerPort = settings?.McpServer?.ToPort() ?? DefaultMcpServerPort;
        _retiredMcpTokenFields = (Clean(settings?.McpServer?.Token), Clean(settings?.McpServer?.HookToken), Clean(settings?.McpServer?.TelemetryToken));
        McpServerGrants = settings?.McpServer?.Grants?.ToGrants();
        McpServerAcceptsEnvironmentToken = settings?.McpServer?.AcceptEnvironmentToken == true;
        McpServerUnauthenticatedScopes = OfferableUnauthenticated(settings?.McpServer?.UnauthenticatedScopes ?? []);

        // The legacy name is consulted only when the current one is absent, so a
        // file written before the context was renamed reads as the same choice
        // and the next save carries it under the current name only.
        _devbookCacheOverride = Clean(settings?.DevbookCacheDirectory) ?? Clean(settings?.KnowledgeCacheDirectory);

        // Kept as read: whether the row reads as settings, and what an absent value
        // defaults to, is the Sessions adapters' call (local ADR 0041).
        StoredPresence = settings?.Notifications?.ToStored();

        // Absent reads as on, and as no hint shown yet (local ADR 0043 §5).
        KeepRunningInTray = settings?.Tray?.KeepRunning ?? true;
        TrayHintShown = settings?.Tray?.HintShown ?? false;

        // Absent, or a number that is not one of the offered periods, reads as the
        // default (local ADR 0071 §6).
        ChangeHistoryDays = ChangeHistoryRetention.Normalize(settings?.ChangeHistoryDays);

        ActivityCacheDirectory = Path.Combine(appData, ActivityCacheFolderName);
        SessionActivityCacheDirectory = Path.Combine(appData, SessionActivityCacheFolderName);
        SessionRecordsDirectory = Path.Combine(appData, SessionRecordsFolderName);
        SpendCacheDirectory = Path.Combine(appData, SpendCacheFolderName);
        UsageReadsPath = Path.Combine(appData, UsageReadsFileName);

        // The store owns the location, so it is the store that makes sure the
        // location is usable. This used to happen as a side effect of building a
        // repository here; doing it deliberately means a first run still lands in
        // a folder that exists, now that nothing else is constructed.
        try
        {
            EnsureStorageFolders(RootDirectory);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            // A folder that cannot be prepared is reported when it is actually
            // used; refusing to construct the app over it would leave no way to
            // open Settings and point it somewhere else.
        }

        // Construction is what "at startup" means for a store both app heads
        // register as a singleton, so the root a returning user already has is
        // looked at here rather than only when they next change it.
        RefreshSyncedRoot();
    }

    /// <summary>Raised after the store moves, so open views can reload.</summary>
    public event Action? RootChanged;

    /// <summary>Where the backlog lives when nothing has been configured.</summary>
    public string DefaultRootDirectory { get; }

    /// <summary>Where the backlog lives right now. The repository adapter reads
    /// this per call rather than being handed a path once, so pointing the app at
    /// a different folder takes effect without restarting it — see
    /// <c>RootedFileBacklogRepository</c>.</summary>
    public string RootDirectory { get; private set; }

    /// <summary>
    /// The file-sync provider's folder <see cref="RootDirectory"/> turned out to
    /// sit inside, or null when it sits outside every one this app recognises.
    /// <para>
    /// Read by the Storage settings screen, which is the only place that can act
    /// on it: the app warns and the root stays the user's choice. R9 in
    /// <c>.devbook/arc42/11-risks-and-technical-debt.md</c> is the loss this exists for
    /// and local ADR 0005's <c>### The database filename</c> is where the check
    /// was preferred to a per-device database name. Detection is heuristic, so
    /// null means "nothing recognised" rather than "not synced" — see
    /// <see cref="SyncedFolderDetector"/>.
    /// </para>
    /// </summary>
    public SyncedFolderMatch? SyncedRoot { get; private set; }

    /// <summary>The GitHub repository the backlog is backed up to, or null while
    /// nobody has named one. Naming it is not enough on its own: nothing is
    /// uploaded until <see cref="BackupSchedule"/> says when, or somebody presses
    /// the button. The folder remains the source of truth — a backup is a copy
    /// that leaves, never one that comes back on its own.</summary>
    public GitHubRepositoryRef? RootRepository { get; private set; }

    /// <summary>When the backlog is backed up to <see cref="RootRepository"/>.
    /// <see cref="BackupSchedule.Off"/> until somebody chooses otherwise, and
    /// kept even while no repository is named so a repository added later
    /// starts on the schedule that was already set.</summary>
    public BackupSchedule BackupSchedule { get; private set; }

    /// <summary>Raised when the backup repository or its schedule changes, for
    /// the worker that has to re-arm its timer. Separate from
    /// <see cref="RootChanged"/> because a backup setting moving is not a reason
    /// for every open view to reload the backlog.</summary>
    public event Action? BackupChanged;

    /// <summary>How many days the change journal keeps a revision and its change
    /// set (local ADR 0071 §6): one of <see cref="ChangeHistoryRetention.Offered"/>,
    /// <see cref="ChangeHistoryRetention.DefaultDays"/> until somebody chooses
    /// otherwise.</summary>
    public int ChangeHistoryDays { get; private set; }

    /// <summary>Raised when <see cref="ChangeHistoryDays"/> changes, for the worker
    /// that prunes the journal.</summary>
    public event Action? ChangeHistoryChanged;

    /// <summary>The loopback port the MCP server listens on when nothing
    /// overrides it. Local ADR 0012 §1 names 5757, and names it in the same
    /// breath as the reason it is configurable: "a collision at start is
    /// reported on the row, not retried on another port, because every
    /// registration names the port".</summary>
    public const int DefaultMcpServerPort = 5757;

    /// <summary>The lowest port an override may name. Below 1024 is the
    /// well-known range — reserved for services this app is not, and elevated on
    /// several platforms — and 0 is worse than reserved here: it means "any free
    /// port" to a socket, which is the one thing a server every registration
    /// names by number may not do.</summary>
    private const int LowestAllowedMcpServerPort = 1024;

    /// <summary>Which loopback port the MCP server listens on.
    /// <see cref="DefaultMcpServerPort"/> until somebody chooses otherwise, and
    /// kept whether or not the feature is switched on, so a port chosen before
    /// the feature is the port it binds when it is.</summary>
    public int McpServerPort { get; private set; }

    /// <summary>
    /// The shared tokens an earlier build kept in <c>settings.json</c> — <c>mcpServer.token</c>,
    /// <c>hookToken</c> and <c>telemetryToken</c> — read so the migration can recognise the
    /// registrations that still carry one (local ADR 0058, Phase 1). Empty once
    /// <see cref="ForgetRetiredMcpTokens"/> has run, or in a file that never had one. The
    /// listener accepts none of them: they are kept only until what names them has been
    /// rewritten, then dropped from the file.
    /// </summary>
    public IReadOnlyList<string> RetiredMcpTokens =>
        [.. new[] { _retiredMcpTokenFields.Token, _retiredMcpTokenFields.Hook, _retiredMcpTokenFields.Telemetry }.OfType<string>().Distinct(StringComparer.Ordinal)];

    /// <summary>The retired tokens as the file held them, field by field, so a save before the
    /// migration writes each back where it was.</summary>
    private (string? Token, string? Hook, string? Telemetry) _retiredMcpTokenFields;

    /// <summary>
    /// The grants the app made for what it installs itself (local ADR 0058, Phase 1): the
    /// delivery registration, the question hook, the telemetry exporter, the dispatch-sessions
    /// Manager and the herdr mods. Null until the
    /// first start after the upgrade has made them. Ids only — a grant id is a label, not a
    /// password — so <c>settings.json</c> holds no MCP secret.
    /// </summary>
    public McpInstalledGrants? McpServerGrants { get; private set; }

    /// <summary>
    /// The debug setting behind the <c>BACKLOG_MCP_TOKEN</c> escape hatch: whether the listener
    /// accepts the token in this process's <c>BACKLOG_MCP_TOKEN</c> environment variable beside
    /// the grants, for a dev or CI run with no broker. Off unless <c>settings.json</c> says
    /// <c>"mcpServer": { "acceptEnvironmentToken": true }</c>, which only a hand edit writes.
    /// </summary>
    public bool McpServerAcceptsEnvironmentToken { get; private set; }

    /// <summary>
    /// The Unauthenticated row's scopes (local ADR 0059 §1): what the loopback listener admits a
    /// call with no <c>Authorization</c> header under. Empty until the person opens one, so a
    /// fresh or upgraded install answers such a call with a bare 401. Never a grant, so the
    /// broker can never mint a token for it. Only <see cref="McpScopes.UnauthenticatedOfferable"/>
    /// is ever held here, in <see cref="McpScopes.All"/>'s order: a hand-edited scope the row
    /// never offers is dropped on read.
    /// </summary>
    public IReadOnlyList<string> McpServerUnauthenticatedScopes { get; private set; } = [];

    /// <summary>The escape hatch's environment variable.</summary>
    public const string EnvironmentTokenVariable = "BACKLOG_MCP_TOKEN";

    /// <summary>Reads an environment variable: this process's by default, a test's own in a
    /// test, so no test has to set a variable every other test in the process would see.</summary>
    public Func<string, string?> ReadEnvironment { get; init; } = Environment.GetEnvironmentVariable;

    /// <summary>
    /// The token the escape hatch accepts: <c>BACKLOG_MCP_TOKEN</c> when
    /// <see cref="McpServerAcceptsEnvironmentToken"/> is on and the variable holds one, else
    /// null — which is what the listener sees on every machine nobody switched it on for.
    /// Never written to a file.
    /// </summary>
    public string? EnvironmentMcpToken =>
        McpServerAcceptsEnvironmentToken ? Clean(ReadEnvironment(EnvironmentTokenVariable)) : null;

    /// <summary>Raised when the MCP port or the recorded grants change, for the worker that
    /// has to rebind and the pages that show them. Separate from
    /// <see cref="BackupChanged"/> and <see cref="RootChanged"/> for the reason
    /// those are separate from each other: a listener rebinding is not a reason
    /// for a backup timer to re-arm or for every open view to reload.</summary>
    public event Action? McpChanged;

    /// <summary>
    /// The notification settings row the question relay's timings are kept in on this
    /// desktop: away after and notify after, in whole minutes, as the file
    /// holds them (local ADR 0041). Null when the file holds none. What the row means —
    /// its defaults and the ranges it must fall in — is the Sessions context's, read by
    /// its <c>WorkspacePresenceSettings</c> adapter. Kept in this machine-local file
    /// because presence is read on the desktop only and never travels.
    /// </summary>
    public StoredPresence? StoredPresence { get; private set; }

    /// <summary>Raised when <see cref="StoredPresence"/> changes, for the settings page
    /// and whatever schedules a question's notify delay. Separate from the other events
    /// for the reason they are separate from each other.</summary>
    public event Action? PresenceChanged;

    /// <summary>Whether closing the main window hides it to the notification area and
    /// keeps the app — and the MCP server — running (local ADR 0043 §5). On until
    /// somebody turns it off; off, closing the main window quits the app.</summary>
    public bool KeepRunningInTray { get; private set; }

    /// <summary>Whether the one-time toast saying the app is still running in the
    /// notification area has been shown on this machine.</summary>
    public bool TrayHintShown { get; private set; }

    /// <summary>Raised when <see cref="KeepRunningInTray"/> or
    /// <see cref="TrayHintShown"/> changes. Separate from the other events for the
    /// reason they are separate from each other.</summary>
    public event Action? TrayChanged;

    /// <summary>The folder somebody pointed branch snapshots at, or null while
    /// they go to <see cref="DefaultDevbookCacheDirectory"/>.</summary>
    private string? _devbookCacheOverride;

    /// <summary>The folder branch snapshots are kept in when nothing overrides
    /// it: <c>devbook-cache</c> under the storage folder, so that a backlog
    /// moved to another disk takes its default cache location along and the
    /// disk that holds the backlog is the disk that holds what was fetched to
    /// read beside it. Recomputed from <see cref="RootDirectory"/> rather than
    /// stored, which is what makes it follow a move.</summary>
    public string DefaultDevbookCacheDirectory => Path.Combine(RootDirectory, DevbookCacheFolderName);

    /// <summary>
    /// Where the devbook fetched from a repository branch is cached.
    /// <para>
    /// Under the storage folder by default, and configurable, because a machine
    /// with a small system drive and a large one for work is an ordinary
    /// machine, and a repository tree per registered repository is the kind of
    /// thing people want somewhere they chose. A snapshot is a disposable copy
    /// of a commit that can always be fetched again, so nothing here is backed
    /// up: <see cref="BackupWorker"/> takes the database and only the database,
    /// and a move carries <see cref="OwnedRootFolders"/> and leaves this folder
    /// to refill in the new place.
    /// </para>
    /// </summary>
    public string DevbookCacheDirectory => _devbookCacheOverride ?? DefaultDevbookCacheDirectory;

    /// <summary>Whether snapshots are still going to the folder under the
    /// storage folder. The settings screen shows the field empty when they
    /// are, so the placeholder does the explaining rather than a path somebody
    /// never typed.</summary>
    public bool IsDefaultDevbookCacheDirectory => _devbookCacheOverride is null;

    /// <summary>
    /// Where the Insights view's merged-pull-request detail is kept.
    /// <para>
    /// Beside the per-user settings, and deliberately <em>not</em> under the
    /// backlog root. <c>FileTaskSyncStateStore</c> spells out why at length: the
    /// syncing of that root is the hazard ADR 0005 exists to remove, and a folder
    /// of thousands of tiny per-pull-request files landing in somebody's synced
    /// drive is exactly the shape of thing that made it a hazard. Nothing in here
    /// is workspace content either — it is a copy of GitHub's own answers about
    /// commits that cannot change, and can always be fetched again.
    /// </para>
    /// <para>
    /// Not configurable, unlike <see cref="DevbookCacheDirectory"/>, and not
    /// under the root either. That one is a setting because a repository tree
    /// per registered repository is large enough that somebody with a small
    /// system drive needs a say; this is kilobytes, and a second path field on
    /// the settings screen would cost more attention than it saves disk.
    /// </para>
    /// </summary>
    public string ActivityCacheDirectory { get; }

    /// <summary>
    /// Where the parsed activity of an agent transcript is kept.
    /// <para>
    /// Beside the per-user settings and never under the backlog root, for the reason
    /// <see cref="ActivityCacheDirectory"/> gives and one more that is specific to this
    /// folder: what is cached here is a parse of files that only exist on <em>this</em>
    /// machine, keyed on those files' own paths and write times. Synced to another
    /// device it would be a folder of entries nothing can ever match — ADR 0005's
    /// hazard in its purest form, since the content is not merely disposable but
    /// meaningless anywhere else.
    /// </para>
    /// <para>
    /// Separate from <see cref="ActivityCacheDirectory"/> rather than shared with it.
    /// The two hold unrelated things — GitHub's answers about pull requests, and this
    /// machine's own transcripts — and one folder would make "forget the activity
    /// cache" an action that threw away whichever of the two the person did not mean.
    /// </para>
    /// </summary>
    public string SessionActivityCacheDirectory { get; }

    /// <summary>
    /// Where this machine keeps its own session records — what it last read of each
    /// of its sessions, kept after the agent's files are gone.
    /// <para>
    /// Not a cache, and that is why it is not a corner of
    /// <see cref="SessionActivityCacheDirectory"/>. Everything in that folder can be
    /// read again from the transcripts it was folded out of; a record here is often the
    /// only thing left of a session, so clearing the cache must never take it along.
    /// Beside the per-user settings for the cache's reason: it names folders and titles
    /// on this machine, and it means nothing on another.
    /// </para>
    /// </summary>
    public string SessionRecordsDirectory { get; }

    /// <summary>
    /// Where the settled part of the two assistants' spend reports is kept: Claude
    /// Code days more than a couple of days old, Copilot months more than a few
    /// days over.
    /// <para>
    /// Beside the per-user settings and never under the backlog root, for the reason
    /// <see cref="ActivityCacheDirectory"/> gives — and with one more thing at stake
    /// than there: what is in here is money, per model, per day, and a folder of it
    /// carried into a synced drive is a copy of a billing report somebody did not
    /// ask to have copied.
    /// </para>
    /// <para>
    /// A third folder rather than a corner of either of the other two, so that each
    /// cache is one deletion: forgetting a repository's pull requests must not take
    /// a year of spend with it, and clearing the spend must not touch the
    /// transcripts. Not configurable, for the reason the activity cache is not — it
    /// is kilobytes.
    /// </para>
    /// </summary>
    public string SpendCacheDirectory { get; }

    /// <summary>
    /// Where this device records when each usage source was last read. Beside the
    /// per-user settings and never under the backlog root: it is runtime state of
    /// this machine, and another device reading its own providers keeps its own.
    /// A file rather than a folder under <see cref="SpendCacheDirectory"/>, so
    /// clearing the spend cache leaves it alone.
    /// </summary>
    public string UsageReadsPath { get; }

    /// <summary>The default cache folder's name under the storage folder. It
    /// used to sit beside the per-user settings instead, under this name or the
    /// older <c>knowledge-cache</c>; a machine that still has one of those has a
    /// folder of snapshots nothing reads any more, which refills in the new
    /// place on the next fetch and can be deleted by hand.</summary>
    internal const string DevbookCacheFolderName = "devbook-cache";

    private const string ActivityCacheFolderName = "activity-cache";

    private const string SessionActivityCacheFolderName = "session-activity-cache";

    private const string SessionRecordsFolderName = "session-records";

    private const string SpendCacheFolderName = "spend-cache";

    /// <summary>The usage read log's file name. Stored, and Insights' usage read log
    /// keeps the same literal (local ADR 0074 §6); its tests pin the two together.</summary>
    private const string UsageReadsFileName = "usage-reads.json";

    private static string? Clean(string? path) => string.IsNullOrWhiteSpace(path) ? null : path.Trim();

    public bool IsDefaultRoot =>
        string.Equals(
            Path.TrimEndingDirectorySeparator(RootDirectory),
            Path.TrimEndingDirectorySeparator(DefaultRootDirectory),
            StringComparison.OrdinalIgnoreCase);

    /// <summary>The database file the tasks are kept in — shown on the settings
    /// page so it can be found in a file manager, and so it is obvious what to
    /// copy when somebody wants a backup.</summary>
    public string DatabasePath => SqliteDatabaseFile.PathFor(RootDirectory);

    public string InboxDirectory => Path.Combine(RootDirectory, InboxFolderName);

    /// <summary>The folder the Inbox context will capture into. It is prepared
    /// here rather than by the task store, because the store is a database file
    /// now and has no folders of its own to make.</summary>
    private const string InboxFolderName = "_inbox";

    /// <summary>The folders in the root that are the app's, beside the
    /// database: the inbox folder, the shared repository registry, the
    /// tools catalog when it was put here, the Devbook remarks, the
    /// workflow state of the devbook subjects and the Factory's configurations
    /// and autonomy records (local ADR 0081 §1). This list is what a move carries
    /// and the whole of what it carries. The root used to hold one markdown
    /// file per entry, and a root that old still has that person's own
    /// notes, folders and images beside the database; copying the folder
    /// wholesale took all of that to the new place too, which is not what
    /// "move the backlog" means to the person pressing the button. A folder
    /// the app wrote that is not named here is one it no longer reads —
    /// <c>_backlog</c>, <c>_roadmap</c> — and stays behind for the same reason.</summary>
    /// <remarks>The tools catalog's and the Devbook stores' folders are written as the
    /// literals their owners keep (local ADR 0074 §6), so this project sees no context;
    /// the DevPc and Devbook adapters' tests pin each to its owner's name.</remarks>
    public static IReadOnlyList<string> OwnedRootFolders { get; } =
    [
        InboxFolderName,
        GitHubSettingsStore.RegistryFolderName,
        ".tools",
        "devbook-annotations",
        "devbook-subjects",
        "devbook-imports",
        "factory-configurations",
        "factory-autonomy",
    ];

    /// <summary>Makes a chosen root usable: the folder itself, and the inbox
    /// folder inside it. The task database creates itself on first use, so there
    /// is nothing to prepare for it here.</summary>
    private static void EnsureStorageFolders(string rootDir)
    {
        Directory.CreateDirectory(rootDir);
        Directory.CreateDirectory(Path.Combine(rootDir, InboxFolderName));
    }

    /// <summary>Points the app at a different folder. Returns an error message
    /// when the folder cannot be used, rather than throwing — a bad path typed
    /// into a settings field is an ordinary thing to do, not an exception.
    /// <para>
    /// Only the pointer moves: whatever backlog the new folder already holds is
    /// what the app reads next, and the one in the old folder stays where it
    /// is. That is the right thing for opening a backlog that already lives
    /// somewhere else, and the wrong thing for taking this one along — which
    /// is what <see cref="TryMoveRoot"/> does.
    /// </para></summary>
    public string? TryUseRoot(string? path) => CommitRoot(PrepareUseRoot(path)).Error;

    /// <summary>The disk half of <see cref="TryUseRoot"/>: resolves the folder
    /// and makes it usable, and changes nothing the app reads. Safe off the UI
    /// thread; <see cref="CommitRoot"/> is the half that repoints.</summary>
    public PreparedRoot PrepareUseRoot(string? path)
    {
        var source = RootDirectory;

        var error = ResolveRoot(path, out var full);
        if (error is not null) return PreparedRoot.Done(source, RootMove.Failed(error));

        return IsCurrentRoot(source, full)
            ? PreparedRoot.Done(source, RootMove.Pointed)
            : new PreparedRoot(source, full, RootMove.Pointed);
    }

    /// <summary>Takes the backlog along to a different folder: copies the
    /// database and the app's own folders beside it there first, then points
    /// the app at it. The folders too, because the root holds more than the
    /// database — see <see cref="OwnedRootFolders"/> — and each of those is
    /// somebody's data that would otherwise be left behind for the same
    /// reason the database used to be. Only those: whatever else the person
    /// keeps in the folder is theirs and stays where they put it.
    /// <para>
    /// The old folder is left as it was rather than emptied. Somebody moving
    /// off a synced folder is exactly the person whose old copy should not be
    /// removed by the click that was meant to rescue it — and on Windows the
    /// pooled connections the repositories keep on the old database would
    /// refuse the delete anyway. The settings screen says so in its status.
    /// </para>
    /// <para>
    /// A folder that already holds a backlog is never written over. Which of
    /// two databases to keep is not a decision to make from a settings field;
    /// the error points at <see cref="TryUseRoot"/> as the way to open that
    /// one instead.
    /// </para></summary>
    public RootMove TryMoveRoot(string? path) => CommitRoot(PrepareMoveRoot(path));

    /// <summary>
    /// The disk half of <see cref="TryMoveRoot"/>: resolves the folder and copies
    /// the backlog into it, and changes nothing the app reads - no repoint, no
    /// save, no <see cref="RootChanged"/>. Safe off the UI thread, which is the
    /// point of it: the copy is the slow part, and a screen that ran it on the
    /// dispatcher froze for its length.
    /// <para>
    /// <see cref="CommitRoot"/> is the other half, run where the listeners of
    /// <see cref="RootChanged"/> expect to be called, because they replace state
    /// a renderer reads.
    /// </para>
    /// </summary>
    public PreparedRoot PrepareMoveRoot(string? path)
    {
        var source = RootDirectory;

        var error = ResolveRoot(path, out var full);
        if (error is not null) return PreparedRoot.Done(source, RootMove.Failed(error));

        if (IsCurrentRoot(source, full)) return PreparedRoot.Done(source, RootMove.Pointed);

        var sourceDatabase = SqliteDatabaseFile.PathFor(source);
        var targetDatabase = SqliteDatabaseFile.PathFor(full);

        // Nothing written yet means nothing to carry: the move is a plain
        // repoint, and whatever the folder holds is what the app reads next.
        if (!File.Exists(sourceDatabase)) return new PreparedRoot(source, full, RootMove.Pointed);

        if (File.Exists(targetDatabase))
        {
            return PreparedRoot.Done(source, RootMove.Failed(
                "That folder already holds a backlog, so nothing was moved. "
                + "Move its backlog.db aside first, or switch without moving to use that backlog instead."));
        }

        // A journal with no database beside it is what is left of somebody's
        // backlog, and SQLite would replay it into the copy. Refused like the
        // database itself, which also keeps the cleanup below honest: every
        // journal file it may remove is one this copy made.
        if (File.Exists(targetDatabase + "-wal") || File.Exists(targetDatabase + "-journal"))
        {
            return PreparedRoot.Done(source, RootMove.Failed(
                "That folder holds what is left of a backlog (a backlog.db journal without its database), so nothing was moved. "
                + "Move the backlog.db-wal or backlog.db-journal aside first."));
        }

        // Marked before the copy, so a write that lands any time after this -
        // during the copy or between it and the commit - is seen at the commit.
        SourceMarker marker;
        var written = new List<string>();

        // Only the files the copy brings into being are its to remove; a stray
        // -shm already there is somebody else's.
        var journalsBefore = DatabaseFiles(targetDatabase).Where(File.Exists).ToHashSet(StringComparer.OrdinalIgnoreCase);

        try
        {
            marker = MarkSource(source);
            SqliteDatabaseFile.CopyTo(sourceDatabase, targetDatabase);
            written.AddRange(DatabaseFiles(targetDatabase).Where(path => !journalsBefore.Contains(path)));
            CopyOwnedRootFolders(source, full, written);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or SqliteException)
        {
            // A database copied without its folders is a backlog half moved, and
            // it would refuse the retry as "already holds a backlog".
            RemoveWritten(written);
            return PreparedRoot.Done(source, RootMove.Failed($"Couldn't move the backlog: {ex.Message}"));
        }

        return new PreparedRoot(source, full, RootMove.Copied) { Marker = marker, Written = written };
    }

    /// <summary>
    /// Points the app at a folder <see cref="PrepareMoveRoot"/> or
    /// <see cref="PrepareUseRoot"/> made ready, saves the choice, and raises
    /// <see cref="RootChanged"/> on the calling thread. A preparation that
    /// ended in a refusal, or found nothing to change, is answered as it was.
    /// <para>
    /// Refused when the app has moved folders since the preparation began:
    /// the copy was taken of a backlog the app no longer reads, and pointing
    /// at it would quietly drop whatever the other change brought. Refused too
    /// when the old folder was written to during the copy. Either way the files
    /// the preparation created are removed, and the old folder is untouched.
    /// </para>
    /// </summary>
    public RootMove CommitRoot(PreparedRoot prepared)
    {
        ArgumentNullException.ThrowIfNull(prepared);

        if (prepared.Target is null) return prepared.Outcome;

        if (!IsCurrentRoot(prepared.Source, RootDirectory))
        {
            RemoveWritten(prepared.Written);
            return RootMove.Failed(
                "The backlog folder changed while this one was being prepared, so nothing was switched. Try again.");
        }

        // The copy is a snapshot taken while the old folder stayed live. A task
        // edited, an item captured or a sync applied after it would be in the
        // folder the app is about to stop reading and nowhere else - so the
        // move is refused rather than made without it, and the copy taken back
        // out so the retry starts clean.
        if (prepared.Marker is { } marker)
        {
            SourceMarker now;
            try
            {
                now = MarkSource(prepared.Source);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                RemoveWritten(prepared.Written);
                return RootMove.Failed(
                    $"Couldn't check the backlog was unchanged after copying it ({ex.Message}), so nothing was moved and the copy was removed. Try again.");
            }

            if (now != marker)
            {
                RemoveWritten(prepared.Written);
                return RootMove.Failed(
                    "The backlog changed while it was being moved, so nothing was moved. Try again.");
            }
        }

        // A save failure here is the same one PointAt reports: the move happened
        // and only remembering it did not, so the answer is the success with
        // that message attached rather than a failure that undoes nothing.
        var saveError = PointAt(prepared.Target);
        return prepared.Outcome with { Error = saveError };
    }

    /// <summary>Returns the app to its default per-user folder.</summary>
    public string? ResetToDefault() => TryUseRoot(DefaultRootDirectory);

    /// <summary>Turns what somebody typed into the folder it names, or says why
    /// it cannot be one. Makes the folder usable on the way, so a path that
    /// resolves is a path the app can actually be pointed at.</summary>
    private static string? ResolveRoot(string? path, out string full)
    {
        full = string.Empty;

        if (string.IsNullOrWhiteSpace(path)) return "Enter a folder path.";

        var trimmed = path.Trim();

        // Resolving a relative path against whatever the working directory
        // happens to be would quietly put someone's backlog somewhere they
        // never named. Ask for the whole path instead.
        if (!Path.IsPathRooted(trimmed)) return "Use a full path, such as D:\\Notes\\Backlog.";

        try
        {
            full = Path.GetFullPath(trimmed);
        }
        catch (Exception)
        {
            return "That doesn't look like a valid folder path.";
        }

        if (!Path.IsPathFullyQualified(full)) return "Use a full path, such as D:\\Notes\\Backlog.";

        try
        {
            EnsureStorageFolders(full);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return $"Couldn't use that folder: {ex.Message}";
        }

        return null;
    }

    private static bool IsCurrentRoot(string root, string full) =>
        string.Equals(Path.TrimEndingDirectorySeparator(full),
            Path.TrimEndingDirectorySeparator(root),
            StringComparison.OrdinalIgnoreCase);

    /// <summary>The repoint itself, once the folder is known to be usable and
    /// whatever had to be copied into it is there.</summary>
    private string? PointAt(string full)
    {
        RootDirectory = full;
        RefreshSyncedRoot();

        var saveError = SaveSettings("Moved, but the choice couldn't be saved for next time.");
        if (saveError is not null)
        {
            // The move itself succeeded; only remembering it failed. Say so
            // rather than silently reverting to the old folder next launch.
            RootChanged?.Invoke();
            return saveError;
        }

        RootChanged?.Invoke();
        return null;
    }

    /// <summary>See <see cref="MarkSource"/>.</summary>
    internal readonly record struct SourceMarker(long Files, long Bytes, DateTime LatestWriteUtc);

    /// <summary>Copies the app's own folders — <see cref="OwnedRootFolders"/>,
    /// each one whole — from one root into another, and nothing else. The
    /// database is not among them: it goes through the backup API, and a raw
    /// copy of the journal SQLite keeps beside it would sit next to a database
    /// that no longer matches it. Only files the destination does not already
    /// have: a folder that exists but holds no database is still somebody's
    /// folder, and nothing in it is replaced. Empty folders come too, so the
    /// inbox folder is prepared in the new root the way it was in the old one.
    /// <para>
    /// Internal rather than private because the packaged app's first start
    /// after this convention has the same copy to make — from the folder its
    /// installer used to redirect writes into — and should make it the same way.
    /// </para>
    /// <para>
    /// <paramref name="written"/>, when given, collects every file and folder
    /// this call created, in creation order - exactly what may be taken back out
    /// again without touching anything that was there before.
    /// </para></summary>
    internal static void CopyOwnedRootFolders(string source, string destination, List<string>? written = null)
    {
        foreach (var name in OwnedRootFolders)
        {
            var folder = Path.Combine(source, name);
            if (!Directory.Exists(folder)) continue;

            CopyFolderContents(folder, Path.Combine(destination, name), written);
        }
    }

    private static void CopyFolderContents(string source, string destination, List<string>? written)
    {
        CreateFolder(destination, written);

        foreach (var folder in Directory.EnumerateDirectories(source, "*", SearchOption.AllDirectories))
        {
            CreateFolder(Path.Combine(destination, Path.GetRelativePath(source, folder)), written);
        }

        foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            var target = Path.Combine(destination, Path.GetRelativePath(source, file));
            if (File.Exists(target)) continue;

            File.Copy(file, target);
            written?.Add(target);
        }
    }

    private static void CreateFolder(string path, List<string>? written)
    {
        if (Directory.Exists(path)) return;

        Directory.CreateDirectory(path);
        written?.Add(path);
    }

    /// <summary>The database file and the journals SQLite keeps beside it.</summary>
    private static IEnumerable<string> DatabaseFiles(string databasePath) =>
        [databasePath, databasePath + "-wal", databasePath + "-shm", databasePath + "-journal"];

    /// <summary>
    /// Takes back out what a move's preparation wrote into the target, newest
    /// first, so a refused or failed move leaves the folder as it found it and
    /// trying again is not met by "already holds a backlog". Only what the
    /// preparation itself created: a file or folder that was there before is
    /// never on the list. Best effort - a file something else has opened in the
    /// meantime stays, and the refusal the caller reports still stands.
    /// </summary>
    private static void RemoveWritten(IReadOnlyList<string> written)
    {
        for (var i = written.Count - 1; i >= 0; i--)
        {
            var path = written[i];
            try
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
                else if (Directory.Exists(path) && !Directory.EnumerateFileSystemEntries(path).Any())
                {
                    Directory.Delete(path);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Left behind; see the summary.
            }
        }
    }

    /// <summary>
    /// A fingerprint of everything a move copies out of <paramref name="root"/>:
    /// the database and its write-ahead log, and every file under the owned
    /// folders - how many, how many bytes, and the newest write. Taken before the
    /// copy and again at the commit; a difference means something was written to
    /// the old folder while the copy was being made, and the copy is missing it.
    /// The <c>-shm</c> index is left out: readers touch it too, and a read is
    /// not a change.
    /// <para>
    /// Limitation: it leans on the write time. NTFS keeps it to 100 ns, so any
    /// write shows; FAT32 keeps it to 2 s and exFAT to 10 ms, so on a backlog
    /// folder on such a drive an in-place write of the same length inside that
    /// window could go unseen. A WAL append usually changes the length too, but
    /// after a checkpoint SQLite rewrites the WAL at the same length, so on such
    /// a drive that case relies on the write time alone.
    /// </para>
    /// </summary>
    private static SourceMarker MarkSource(string root)
    {
        var database = SqliteDatabaseFile.PathFor(root);
        IEnumerable<string> files = [database, database + "-wal"];
        foreach (var name in OwnedRootFolders)
        {
            var folder = Path.Combine(root, name);
            if (Directory.Exists(folder)) files = files.Concat(Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories));
        }

        long count = 0, bytes = 0;
        var latest = DateTime.MinValue;
        foreach (var file in files)
        {
            var info = new FileInfo(file);
            if (!info.Exists) continue;

            count++;
            bytes += info.Length;
            if (info.LastWriteTimeUtc > latest) latest = info.LastWriteTimeUtc;
        }

        return new SourceMarker(count, bytes, latest);
    }

    /// <summary>Asks the probe about the root the store is now pointing at.
    /// <para>
    /// Catches everything, and deliberately: a warning nobody asked for must
    /// never be the reason the app cannot open Settings, or cannot move the
    /// backlog off the very folder it would have warned about. The detector fails
    /// open on its own account; this is the guarantee it holds even when the
    /// probe is somebody else's.
    /// </para></summary>
    private void RefreshSyncedRoot()
    {
        try
        {
            SyncedRoot = _detectSyncedFolder(RootDirectory);
        }
        catch (Exception)
        {
            SyncedRoot = null;
        }
    }

    public string? TrySetRepository(string? repoText)
    {
        var repository = GitHubRepositoryRef.TryParse(repoText, out var error);
        if (repository is null)
        {
            return error ?? "Enter a GitHub repository as owner/repo, or clear it.";
        }

        string? saveError;
        lock (_settingsGate)
        {
            RootRepository = repository;
            saveError = SaveSettings("Repository configured, but the choice couldn't be saved for next time.");
        }

        BackupChanged?.Invoke();
        return saveError;
    }

    // --- A relabelled repository (local ADR 0060 §3) --------------------------

    AliasKeyedStoreKind IRepositoryAliasKeyedStore.Kind => AliasKeyedStoreKind.Local;

    IReadOnlyCollection<string> IRepositoryAliasKeyedStore.HeldAliases() =>
        RootRepository is { } root ? [GitHubRepositoryRef.NormalizeAlias(root.Alias)] : [];

    /// <summary>
    /// Gives the backup repository its new alias when the mapping names its alias.
    /// <see cref="BackupChanged"/> is not raised: the repository backed up to is the
    /// same one, so the worker has no timer to re-arm. Written only when it moved; a
    /// failed write keeps the move in memory, as every setter here does. Runs on the
    /// follower's thread, so the read, the move and the write sit under
    /// <see cref="_settingsGate"/>, which the repository's own setters take too: a
    /// repository the person names meanwhile is never overwritten by the old one's
    /// relabel.
    /// </summary>
    Task<bool> IRepositoryAliasKeyedStore.MoveAliasesAsync(
        IReadOnlyDictionary<string, string> oldToNew,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var mapping = RepositoryAliasMapping.Of(oldToNew);

        lock (_settingsGate)
        {
            if (RootRepository is not { } root || mapping.MovedTo(root.Alias) is not { } target)
            {
                return Task.FromResult(false);
            }

            RootRepository = root with { Alias = target };
            SaveSettings("Repository relabelled, but the new name couldn't be saved for next time.");
        }

        return Task.FromResult(true);
    }

    public string? ClearRepository()
    {
        string? error;
        lock (_settingsGate)
        {
            if (RootRepository is null) return null;

            RootRepository = null;
            error = SaveSettings("Repository cleared, but the choice couldn't be saved for next time.");
        }

        BackupChanged?.Invoke();
        return error;
    }

    /// <summary>Changes when the backlog is backed up. Saved even while no
    /// repository is named, and announced either way, so the worker sees a
    /// schedule that was set before the repository as soon as both are there.
    /// The in-memory value moves even when the write fails, the way every
    /// setter here behaves: the person chose it, and the message says only
    /// that it will not survive a restart.</summary>
    public string? SetBackupSchedule(BackupSchedule schedule)
    {
        ArgumentNullException.ThrowIfNull(schedule);

        if (schedule == BackupSchedule) return null;

        BackupSchedule = schedule;
        var error = SaveSettings("Backup schedule changed, but the choice couldn't be saved for next time.");
        BackupChanged?.Invoke();
        return error;
    }

    /// <summary>Changes how long the change history is kept. A period that is not
    /// one of <see cref="ChangeHistoryRetention.Offered"/> is answered with a
    /// sentence and changes nothing; the in-memory value moves even when the write
    /// fails, the way every setter here behaves.</summary>
    public string? SetChangeHistoryDays(int days)
    {
        if (!ChangeHistoryRetention.Offered.Contains(days))
        {
            return $"Choose {string.Join(", ", ChangeHistoryRetention.Offered.Take(ChangeHistoryRetention.Offered.Count - 1))} or {ChangeHistoryRetention.Offered[^1]} days.";
        }

        if (days == ChangeHistoryDays) return null;

        ChangeHistoryDays = days;
        var error = SaveSettings("Change history period changed, but the choice couldn't be saved for next time.");
        ChangeHistoryChanged?.Invoke();
        return error;
    }

    /// <summary>
    /// Replaces the notification settings row; null removes it. The caller has checked
    /// it (<c>WorkspacePresenceSettings</c>); the in-memory value moves even when the
    /// write fails, the way every setter here behaves.
    /// </summary>
    public string? SetStoredPresence(StoredPresence? stored)
    {
        if (stored == StoredPresence) return null;

        StoredPresence = stored;
        var error = SaveSettings("Notification settings changed, but the choice couldn't be saved for next time.");
        PresenceChanged?.Invoke();
        return error;
    }

    /// <summary>Turns keeping the app running in the tray on or off. The in-memory
    /// value moves even when the write fails, the way every setter here behaves.</summary>
    public string? SetKeepRunningInTray(bool keepRunning)
    {
        if (keepRunning == KeepRunningInTray) return null;

        KeepRunningInTray = keepRunning;
        var error = SaveSettings("Changed, but the choice couldn't be saved for next time.");
        TrayChanged?.Invoke();
        return error;
    }

    /// <summary>Records that the one-time tray toast was shown, so it never shows
    /// again on this machine.</summary>
    public string? MarkTrayHintShown()
    {
        if (TrayHintShown) return null;

        TrayHintShown = true;
        var error = SaveSettings("The tray hint was shown, but that couldn't be saved for next time.");
        TrayChanged?.Invoke();
        return error;
    }

    /// <summary>
    /// Changes which loopback port the MCP server listens on.
    /// <para>
    /// A port outside the usable range is answered with a sentence rather than
    /// an exception, the way every setter here answers a bad value: naming a
    /// port is an ordinary thing to do in a settings field and getting it wrong
    /// is an ordinary way to do it. Whether anything can actually <em>bind</em>
    /// the port is not decided here and cannot be — the port may be free now and
    /// taken by the time the listener starts. That failure is the worker's to
    /// report, on its own state, per local ADR 0012 §1.
    /// </para>
    /// <para>
    /// The in-memory value moves even when the write fails, the way every setter
    /// here behaves: the person chose it, and the message says only that it will
    /// not survive a restart.
    /// </para>
    /// </summary>
    public string? SetMcpServerPort(int port)
    {
        if (port is < LowestAllowedMcpServerPort or > 65535)
        {
            return $"Choose a port between {LowestAllowedMcpServerPort} and 65535.";
        }

        if (port == McpServerPort) return null;

        McpServerPort = port;
        var error = SaveSettings("Port changed, but the choice couldn't be saved for next time.");
        McpChanged?.Invoke();
        return error;
    }

    /// <summary>
    /// Records the grants the migration made (local ADR 0058, Phase 1). Answers null, or
    /// the sentence saying they hold for this run but could not be saved for next time — the
    /// next start then makes them again, and the ones made now stay on the Agents card.
    /// </summary>
    public string? SetMcpServerGrants(McpInstalledGrants grants)
    {
        ArgumentNullException.ThrowIfNull(grants);

        McpServerGrants = grants;
        var error = SaveSettings("The MCP grants were made, but couldn't be recorded for next time.");
        McpChanged?.Invoke();
        return error;
    }

    /// <summary>
    /// Sets the Unauthenticated row's scopes (local ADR 0059 §1). A scope the row never offers —
    /// one of <see cref="McpScopes.NeverUnauthenticated"/>, or one the app does not know — is
    /// refused with a sentence and the row does not move. Otherwise the row moves even when the
    /// write fails, as every setter here does, and <see cref="McpChanged"/> is raised.
    /// <para>
    /// <b>This method asks nobody.</b> Every widening opens a scope to any process on this
    /// machine, so the caller must have asked for Windows Hello, and been answered yes, for each
    /// scope it adds (local ADR 0059 §4) before calling this. Only the MCP server page's
    /// Unauthenticated row calls it; narrowing needs no such check.
    /// </para>
    /// </summary>
    public string? SetMcpServerUnauthenticatedScopes(IEnumerable<string> scopes)
    {
        ArgumentNullException.ThrowIfNull(scopes);

        var asked = scopes.ToList();
        if (asked.FirstOrDefault(scope => !McpScopes.IsUnauthenticatedOfferable(scope)) is { } refused)
        {
            return $"A call with no token can't be given {refused}.";
        }

        McpServerUnauthenticatedScopes = OfferableUnauthenticated(asked);
        var error = SaveSettings("Changed, but the choice couldn't be saved for next time.");
        McpChanged?.Invoke();
        return error;
    }

    /// <summary>The scopes of <paramref name="scopes"/> the Unauthenticated row offers, once each,
    /// in <see cref="McpScopes.All"/>'s order. A row saved under a scope's old name (local ADR
    /// 0073 §10) holds it under its new one.</summary>
    private static IReadOnlyList<string> OfferableUnauthenticated(IEnumerable<string?> scopes)
    {
        var held = McpScopes.Resolve(scopes.OfType<string>()).ToHashSet(StringComparer.Ordinal);
        return [.. McpScopes.UnauthenticatedOfferable.Where(held.Contains)];
    }

    /// <summary>
    /// Drops the retired shared tokens from <c>settings.json</c>, once what named them has been
    /// rewritten (local ADR 0058, Phase 1). Answers null, or the sentence saying the file still
    /// carries them, in which case they are kept so the next start can try again.
    /// </summary>
    public string? ForgetRetiredMcpTokens()
    {
        if (RetiredMcpTokens.Count == 0) return null;

        var kept = _retiredMcpTokenFields;
        _retiredMcpTokenFields = default;
        var error = SaveSettings("The retired MCP token couldn't be removed from settings.json.");

        if (error is not null) _retiredMcpTokenFields = kept;
        return error;
    }

    /// <summary>
    /// Points branch snapshots at a different folder, or — with a blank path —
    /// back at the default one.
    /// <para>
    /// Nothing is moved and nothing is deleted. The old folder's snapshots are
    /// left where they are and the new folder simply starts empty, refilling on
    /// the next fetch. Moving them would be a long file copy behind a settings
    /// field, and deleting them would be this app throwing away a folder
    /// somebody may have pointed at something else entirely.
    /// </para>
    /// </summary>
    public string? SetDevbookCacheDirectory(string? path)
    {
        var trimmed = Clean(path);

        if (trimmed is null)
        {
            if (IsDefaultDevbookCacheDirectory) return null;

            _devbookCacheOverride = null;
            var reset = SaveSettings("Snapshot folder reset, but the choice couldn't be saved for next time.");
            if (reset is null) RootChanged?.Invoke();
            return reset;
        }

        // The same demand TryUseRoot makes, for the same reason: a relative path
        // would resolve against whatever the working directory happens to be and
        // put somebody's snapshots somewhere they never named.
        if (!Path.IsPathRooted(trimmed)) return "Use a full path, such as D:\\Backlog\\devbook-cache.";

        string full;
        try
        {
            full = Path.GetFullPath(trimmed);
        }
        catch (Exception)
        {
            return "That doesn't look like a valid folder path.";
        }

        if (!Path.IsPathFullyQualified(full)) return "Use a full path, such as D:\\Backlog\\devbook-cache.";

        try
        {
            Directory.CreateDirectory(full);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return $"Couldn't use that folder: {ex.Message}";
        }

        if (string.Equals(
            Path.TrimEndingDirectorySeparator(full),
            Path.TrimEndingDirectorySeparator(DevbookCacheDirectory),
            StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        // Typing the default path is choosing the default, not overriding it
        // with a path that happens to match: recorded as no override, so the
        // field shows empty again and a later move of the root takes the cache
        // default along instead of pinning it to the folder the root used to be.
        _devbookCacheOverride = string.Equals(
            Path.TrimEndingDirectorySeparator(full),
            Path.TrimEndingDirectorySeparator(DefaultDevbookCacheDirectory),
            StringComparison.OrdinalIgnoreCase)
            ? null
            : full;

        var error = SaveSettings("Snapshot folder changed, but the choice couldn't be saved for next time.");
        if (error is null) RootChanged?.Invoke();
        return error;
    }

    /// <summary>Snapshots and writes under <see cref="_settingsGate"/>, so a relabel on
    /// the follower's thread and a setter on the UI thread never write the file at
    /// once.</summary>
    private string? SaveSettings(string saveFailureMessage)
    {
        lock (_settingsGate)
        {
            return WriteSettings(saveFailureMessage);
        }
    }

    private string? WriteSettings(string saveFailureMessage)
    {
        try
        {
            var settings = new StoreSettings
            {
                RootDirectory = RootDirectory,
                RootRepository = RootRepository is null
                    ? null
                    : new StoreRepositorySettings
                    {
                        Alias = RootRepository.Alias,
                        Owner = RootRepository.Owner,
                        Name = RootRepository.Name
                    },
                // Written even while off, so the time and day somebody set
                // before switching the schedule off are still there when they
                // switch it back on.
                BackupSchedule = StoreBackupScheduleSettings.From(BackupSchedule),

                // Written as null until there is something to say - no grants
                // recorded, no port chosen, no retired token - so a workspace that has
                // never switched the MCP server on keeps producing the file it
                // always did.
                McpServer = StoreMcpServerSettings.From(McpServerPort, _retiredMcpTokenFields, McpServerGrants, McpServerAcceptsEnvironmentToken, McpServerUnauthenticatedScopes),

                // Written as null while it is the default, so a workspace nobody
                // has moved the cache in keeps producing the file it always did.
                DevbookCacheDirectory = _devbookCacheOverride,

                // Written as null while every setting is its default, for the same reason.
                Notifications = StoreNotificationSettings.From(StoredPresence),

                // Written as null while both are their defaults, for the same reason.
                Tray = StoreTraySettings.From(KeepRunningInTray, TrayHintShown),

                // Written as null while it is the default, for the same reason.
                ChangeHistoryDays = ChangeHistoryDays == ChangeHistoryRetention.DefaultDays ? null : ChangeHistoryDays
            };
            File.WriteAllText(_settingsPath, JsonSerializer.Serialize(settings, JsonOptions));
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return saveFailureMessage;
        }
    }

    private StoreSettings? ReadSettings()
    {
        try
        {
            if (!File.Exists(_settingsPath)) return null;

            var settings = JsonSerializer.Deserialize<StoreSettings>(File.ReadAllText(_settingsPath), JsonOptions);
            if (settings is null) return null;

            var root = settings.RootDirectory;
            if (string.IsNullOrWhiteSpace(root)) return settings with { RootDirectory = null };

            EnsureStorageFolders(root);
            return settings with { RootDirectory = root };
        }
        catch (Exception)
        {
            // A corrupt or unreachable setting must never stop the app from
            // opening — fall back to the default folder.
            return null;
        }
    }

    private sealed record StoreSettings
    {
        public string? RootDirectory { get; init; }

        public StoreRepositorySettings? RootRepository { get; init; }

        /// <summary>When the backlog is backed up, or null in a file written
        /// before there was a schedule to write. Absent reads as off.</summary>
        public StoreBackupScheduleSettings? BackupSchedule { get; init; }

        /// <summary>The MCP server's port and the grants the app made, or null in a file
        /// written before there was a server to write them for. Absent reads as
        /// the default port and no grants yet.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public StoreMcpServerSettings? McpServer { get; init; }

        /// <summary>Where branch snapshots are cached, or null for the default
        /// folder under the storage folder. Absent reads as the default, which
        /// is what every settings file written before branch loading existed
        /// says.</summary>
        public string? DevbookCacheDirectory { get; init; }

        /// <summary>FROZEN LEGACY FIELD: the name <see cref="DevbookCacheDirectory"/>
        /// was written under while the context was called Knowledge. Read when
        /// the current name is absent, never assigned on save, and omitted when
        /// null so the file written back carries only the current name.
        /// <para>
        /// The storage folder's own devbook rows — <c>devbookFolders</c>, and
        /// <c>knowledgeFolders</c> before that — are not declared here at all:
        /// the deserializer ignores what it has no property for, which is how a
        /// file that still carries them opens as if it never did.
        /// </para></summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? KnowledgeCacheDirectory { get; init; }

        /// <summary>The question relay's notification settings, or null while every one
        /// is its default. Absent reads as the defaults.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public StoreNotificationSettings? Notifications { get; init; }

        /// <summary>The tray's settings, or null while both are their defaults.
        /// Absent reads as keep running and no hint shown.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public StoreTraySettings? Tray { get; init; }

        /// <summary>How many days the change history is kept, or null while it is
        /// the default. Absent reads as the default.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public int? ChangeHistoryDays { get; init; }
    }

    /// <summary>The tray's row: whether closing the main window keeps the app
    /// running, and whether its one-time toast was shown. Each field is written only
    /// while it differs from its default.</summary>
    private sealed record StoreTraySettings
    {
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public bool? KeepRunning { get; init; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public bool? HintShown { get; init; }

        public static StoreTraySettings? From(bool keepRunning, bool hintShown) =>
            keepRunning && !hintShown
                ? null
                : new StoreTraySettings
                {
                    KeepRunning = keepRunning ? null : false,
                    HintShown = hintShown ? true : null
                };
    }

    /// <summary>
    /// The notification settings' row: two durations in whole minutes, the unit the
    /// settings page edits them in. Read and written as it stands; the retired
    /// <c>dialogWaitMinutes</c> an earlier build wrote is an unknown member, read past.
    /// </summary>
    private sealed record StoreNotificationSettings
    {
        public int? AwayAfterMinutes { get; init; }

        public int? NotifyAfterMinutes { get; init; }

        public StoredPresence ToStored() => new(AwayAfterMinutes, NotifyAfterMinutes);

        public static StoreNotificationSettings? From(StoredPresence? stored) =>
            stored is null
                ? null
                : new StoreNotificationSettings
                {
                    AwayAfterMinutes = stored.AwayAfterMinutes,
                    NotifyAfterMinutes = stored.NotifyAfterMinutes
                };
    }

    private sealed record StoreBackupScheduleSettings
    {
        public string? Cadence { get; init; }

        /// <summary>Local time of day as <c>HH:mm</c>, the way the working-hours
        /// file writes its times.</summary>
        public string? At { get; init; }

        public string? Day { get; init; }

        /// <summary>The stored row as a schedule, or null when it does not read
        /// as one — a hand-edited file is a file like any other here, and a row
        /// that cannot be read means off rather than a failure to open.</summary>
        public BackupSchedule? ToSchedule()
        {
            if (!Enum.TryParse<BackupCadence>(Cadence, ignoreCase: true, out var cadence)) return null;

            var at = TimeOnly.TryParseExact(At, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed)
                ? parsed
                : FileSystem.BackupSchedule.Off.At;

            var day = Enum.TryParse<DayOfWeek>(Day, ignoreCase: true, out var parsedDay)
                ? parsedDay
                : FileSystem.BackupSchedule.Off.Day;

            return new BackupSchedule(cadence, at, day);
        }

        public static StoreBackupScheduleSettings From(BackupSchedule schedule) => new()
        {
            Cadence = schedule.Cadence.ToString(),
            At = schedule.At.ToString("HH:mm", CultureInfo.InvariantCulture),
            Day = schedule.Day.ToString()
        };
    }

    /// <summary>
    /// The MCP server's row in the settings file: which loopback port it listens on, the
    /// grants the app made for what it installs, and the escape hatch's debug setting. No
    /// secret: since local ADR 0058, Phase 1, a grant's secret is sealed in
    /// <c>mcp-grants.json</c> and this row names grants by id only.
    /// </summary>
    private sealed record StoreMcpServerSettings
    {
        /// <summary>FROZEN LEGACY FIELD: the shared bearer token an earlier build kept here in
        /// plaintext. Read to be retired, written back only until the migration has rewritten
        /// what names it, never accepted by the listener.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? Token { get; init; }

        /// <summary>FROZEN LEGACY FIELD: the question hook's token, on the same terms.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? HookToken { get; init; }

        /// <summary>FROZEN LEGACY FIELD: the telemetry exporter's token, on the same terms.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? TelemetryToken { get; init; }

        /// <summary>The chosen port, or null for
        /// <see cref="DefaultMcpServerPort"/>.</summary>
        public int? Port { get; init; }

        /// <summary>The grants the migration made, by id, or null before it has run.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public StoreMcpGrantIds? Grants { get; init; }

        /// <summary>The escape hatch's debug setting, written only while on.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public bool? AcceptEnvironmentToken { get; init; }

        /// <summary>The Unauthenticated row's scopes (local ADR 0059), written only while it
        /// holds one. Scope names, not secrets.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public IReadOnlyList<string?>? UnauthenticatedScopes { get; init; }

        /// <summary>The stored port as a port, or null when it does not read as
        /// one — a hand-edited file is a file like any other here, and a number
        /// outside the range <see cref="SetMcpServerPort"/> would have accepted
        /// means the default rather than a failure to open. The same reasoning
        /// as <see cref="StoreBackupScheduleSettings.ToSchedule"/>.</summary>
        public int? ToPort() =>
            Port is int port && port >= LowestAllowedMcpServerPort && port <= 65535 ? port : null;

        /// <summary>The row to write, or null when there is nothing yet to say: the default
        /// port with no grants, no retired token, the escape hatch off and the Unauthenticated
        /// row closed, which is the state every workspace starts in.</summary>
        public static StoreMcpServerSettings? From(
            int port,
            (string? Token, string? Hook, string? Telemetry) retired,
            McpInstalledGrants? grants,
            bool acceptEnvironmentToken,
            IReadOnlyList<string> unauthenticatedScopes) =>
            retired == default && grants is null && !acceptEnvironmentToken && port == DefaultMcpServerPort && unauthenticatedScopes.Count == 0
                ? null
                : new StoreMcpServerSettings
                {
                    Token = retired.Token,
                    HookToken = retired.Hook,
                    TelemetryToken = retired.Telemetry,
                    Port = port == DefaultMcpServerPort ? null : port,
                    Grants = grants is null ? null : new StoreMcpGrantIds { Delivery = grants.Delivery, QuestionHook = grants.QuestionHook, Telemetry = grants.Telemetry, Manager = grants.Manager, HerdrMods = grants.HerdrMods, ProjectManagers = grants.ProjectManagers is { Count: > 0 } managers ? new Dictionary<string, string>(managers, StringComparer.OrdinalIgnoreCase) : null },
                    AcceptEnvironmentToken = acceptEnvironmentToken ? true : null,
                    UnauthenticatedScopes = unauthenticatedScopes.Count == 0 ? null : [.. unauthenticatedScopes]
                };
    }

    /// <summary>The <c>mcpServer.grants</c> row: the ids the migration made. The ask-backlog
    /// hook reads <c>questionHook</c> from it and the headers helper <c>delivery</c>;
    /// <c>manager</c> is the dispatch-sessions Manager's and <c>herdrMods</c> the herdr mods'.</summary>
    private sealed record StoreMcpGrantIds
    {
        public string? Delivery { get; init; }

        public string? QuestionHook { get; init; }

        public string? Telemetry { get; init; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? Manager { get; init; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? HerdrMods { get; init; }

        /// <summary>One project manager grant per repository, keyed <c>owner/name</c> (local ADR
        /// 0080 §2); the herdr <c>project-manager</c> skill reads its repository's.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public Dictionary<string, string>? ProjectManagers { get; init; }

        /// <summary>The ids, or null when any of the first three is missing: a row the migration
        /// did not write whole reads as no migration yet. <c>manager</c> and <c>herdrMods</c> may
        /// be missing — a row recorded before that grant existed — and the next start then adds it.</summary>
        public McpInstalledGrants? ToGrants() =>
            Clean(Delivery) is { } delivery && Clean(QuestionHook) is { } hook && Clean(Telemetry) is { } telemetry
                ? new McpInstalledGrants(delivery, hook, telemetry, Clean(Manager), Clean(HerdrMods), CleanManagers(ProjectManagers))
                : null;

        /// <summary>The project manager grants with a repository and an id each, or null for none.</summary>
        private static Dictionary<string, string>? CleanManagers(Dictionary<string, string>? managers)
        {
            if (managers is null) return null;

            var kept = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            foreach (var (repository, id) in managers)
            {
                if (Clean(repository) is { } named && Clean(id) is { } grant) kept.TryAdd(named, grant);
            }

            return kept.Count == 0 ? null : kept;
        }
    }

    private sealed record StoreRepositorySettings
    {
        public string? Alias { get; init; }

        public string? Owner { get; init; }

        public string? Name { get; init; }

        public GitHubRepositoryRef? ToRepository()
        {
            if (string.IsNullOrWhiteSpace(Owner) || string.IsNullOrWhiteSpace(Name))
            {
                return null;
            }

            var alias = string.IsNullOrWhiteSpace(Alias) ? Name : Alias;
            return new GitHubRepositoryRef(GitHubRepositoryRef.NormalizeAlias(alias), Owner, Name);
        }
    }
}
