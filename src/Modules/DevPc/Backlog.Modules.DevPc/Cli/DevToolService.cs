using System.Collections.Concurrent;
using System.ComponentModel;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Backlog.Modules.DevPc.Contracts;
using Backlog.Modules.DevPc.FileSystem;
using Backlog.Modules.DevPc.Setup;
using Microsoft.Extensions.Logging;

namespace Backlog.Modules.DevPc.Cli;

/// <summary>
/// Dev PC Management's adapter: the one <see cref="IDevToolService"/> the
/// Dev PCs app and its harness compose.
///
/// <para>The app composes it with the tool list's path,
/// and it answers by running the CLIs a catalog entry names. The web harness
/// composes <see cref="CatalogOnly"/>, which answers from the catalog JSON alone
/// and starts no process — see <see cref="CatalogOnlyDevTools"/> for what it
/// answers instead.</para>
/// </summary>
// Not a settings store: its JSON catches guard catalog edits, so JsonFileStore<T> does not apply.
public sealed partial class DevToolService : IDevToolService
{
    /// <summary>What a row and the status line say when the host a catalog entry
    /// targets is not installed on this machine.
    ///
    /// <para>Said plainly and in full, because the alternative shape — a Claude row
    /// reading "not installed" — is indistinguishable from a plugin that genuinely
    /// needs installing, and offers an Install that has nothing to run.</para></summary>
    private const string ClaudeCliMissing = "The Claude CLI was not found on this machine.";

    /// <inheritdoc cref="ClaudeCliMissing" />
    private const string CopilotCliMissing = "Neither the copilot nor the gh CLI was found on this machine.";

    /// <summary>A Claude plugin id is <c>&lt;name&gt;@&lt;marketplace&gt;</c>, so a
    /// catalog with no marketplaces at all can resolve none of them. Reported on
    /// the row rather than thrown, because it is the catalog's own gap and every
    /// other row is unaffected by it.</summary>
    private const string NoMarketplace = "No Claude marketplace is configured in the catalog.";

    /// <summary>The exit code stood in for a command that could not be started at
    /// all. Any non-zero value would do; a distinct one keeps "the CLI is absent"
    /// legible in the command log next to a CLI that ran and refused.</summary>
    private const int CommandNotFound = -1;

    /// <inheritdoc cref="CommandNotFound" />
    /// <summary>The exit code stood in for a command that was still running when
    /// its time ran out. Distinct from <see cref="CommandNotFound"/> for the same
    /// reason that one is distinct from a real failure: "winget never answered" and
    /// "winget answered no" are different problems and the log is where somebody
    /// tells them apart.</summary>
    private const int CommandTimedOut = -2;

    /// <inheritdoc cref="ClaudeCliMissing" />
    private const string WingetCliMissing = "The winget CLI was not found on this machine.";

    /// <inheritdoc cref="ClaudeCliMissing" />
    private const string VsCodeCliMissing = "The VS Code CLI ('code') was not found on this machine.";

    /// <inheritdoc cref="ClaudeCliMissing" />
    private const string ClaudeDesktopMissing = "The Claude desktop app was not found on this machine.";

    /// <summary>
    /// How long a listing waits for one command before giving up on it, as the pane lists with no
    /// token and an unreachable source never answers. Two minutes, since a cold <c>winget</c> really
    /// takes that long and a probe killed early reports "not installed".
    /// </summary>
    private static readonly TimeSpan ProbeTimeout = TimeSpan.FromMinutes(2);

    /// <summary>How long an install gets. A Docker Desktop or a Visual Studio
    /// workload is genuinely tens of minutes of downloading, and the probe budget
    /// would kill both of them part-way through — which is worse than waiting,
    /// because a half-installed package is a machine somebody has to repair by
    /// hand.</summary>
    private static readonly TimeSpan InstallTimeout = TimeSpan.FromMinutes(45);

    /// <summary>How many per-package <c>winget show</c> calls one refresh may
    /// spend.
    ///
    /// <para>The two batched listings answer for every package that is installed.
    /// What is left is the packages this machine does not have, and each of those
    /// costs a process launch and a source round-trip to learn a version the row
    /// does not act on — so a catalog listing twenty missing apps would spend a
    /// minute of the refresh on the Available column alone. What is skipped is
    /// named on the status line rather than silently truncated.</para></summary>
    private const int WingetShowBudget = 6;

    /// <summary>
    /// The one HTTP client in this class, for the one thing no CLI can answer:
    /// what a VS Code extension's latest published version is.
    ///
    /// <para>Static because the alternative in a class of static methods is a
    /// client per refresh, and a socket per refresh after that. Its own timeout is
    /// short: this is one column of a listing, and the listing is honest about not
    /// knowing.</para></summary>
    private static readonly HttpClient Marketplace = new() { Timeout = TimeSpan.FromSeconds(20) };

    private static readonly IReadOnlyDictionary<string, string> NoVersions =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>The shared tool list this adapter reads and edits; the per-PC folder sits beside
    /// it.</summary>
    private readonly string _configPath;
    private readonly ILogger<DevToolService>? _logger;

    /// <summary>
    /// How many processes one listing may have running at once. Five, not one per row: each is a
    /// whole process (a node runtime, a git round trip), and thirty at once stutter the machine.
    /// </summary>
    internal const int DefaultConcurrency = 5;

    /// <summary>What a listing starts its processes through. Only a test replaces
    /// it; see <see cref="IDevToolProcessRunner"/>.</summary>
    private readonly IDevToolProcessRunner _runner = DevToolProcessRunner.Instance;

    /// <inheritdoc cref="DefaultConcurrency" />
    private readonly int _concurrency = DefaultConcurrency;

    /// <summary>How long one listing command may take. <see cref="ProbeTimeout"/>
    /// everywhere but a test, which cannot wait two minutes to see a deadline
    /// fire.</summary>
    private readonly TimeSpan _probeTimeout = ProbeTimeout;

    /// <summary>
    /// The composition the Dev PCs app uses: the shared tool list at <paramref name="configPath"/>,
    /// which the host works out (local ADR 0103), with this PC's folder beside it.
    /// </summary>
    public DevToolService(string configPath, ILogger<DevToolService>? logger = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(configPath);

        _configPath = configPath;
        _logger = logger;
    }

    /// <summary>
    /// Composes this adapter so that every call is answered by
    /// <paramref name="catalogOnly"/>. Internal rather than private so that
    /// <c>CatalogOnlyDelegationTests</c> can hand in a recorder and prove every
    /// port member is forwarded — the guard at the top of each member is written
    /// by hand, and a new member that forgot it would otherwise run the CLIs from
    /// the harness.
    /// </summary>
    /// <param name="catalogOnly">What answers every call.</param>
    /// <param name="catalogPath">The shared tool list <paramref name="catalogOnly"/> reads.</param>
    internal DevToolService(IDevToolService catalogOnly, string catalogPath)
        : this(catalogPath)
    {
        ArgumentNullException.ThrowIfNull(catalogOnly);

        _catalogOnly = catalogOnly;
    }

    /// <summary>
    /// A listing over the catalog at <paramref name="configPath"/> whose processes
    /// are started by <paramref name="runner"/>, at most
    /// <paramref name="concurrency"/> at a time. Internal because only a test has
    /// a reason to choose either: it is how a listing is driven without the CLIs
    /// it asks, and how the same listing is compared at a bound of one.
    /// </summary>
    /// <param name="claudeDesktopConfigPaths">Where the listing looks for the
    /// Claude desktop app's config instead of this user's own folders, so a test
    /// neither reads nor depends on the machine it runs on.</param>
    internal DevToolService(
        string configPath,
        IDevToolProcessRunner runner,
        int concurrency,
        TimeSpan? probeTimeout = null,
        IReadOnlyList<string>? claudeDesktopConfigPaths = null)
        : this(configPath)
    {
        ArgumentNullException.ThrowIfNull(runner);
        ArgumentOutOfRangeException.ThrowIfLessThan(concurrency, 1);

        _runner = runner;
        _concurrency = concurrency;
        _probeTimeout = probeTimeout ?? ProbeTimeout;
        _claudeDesktopConfigPaths = claudeDesktopConfigPaths;
    }

    /// <summary>The Claude desktop config candidates a listing reads, or nothing
    /// for this user's own. See the internal constructor.</summary>
    private readonly IReadOnlyList<string>? _claudeDesktopConfigPaths;

    /// <summary>
    /// The composition the web harness uses: the shared tool list at
    /// <paramref name="catalogPath"/>, read and edited for real, and nothing run for it. This PC's
    /// choices are in <paramref name="pcConfigPath"/>, apart from the list (local ADR 0103 §5).
    /// </summary>
    public static DevToolService CatalogOnly(string catalogPath, PcFolder pc, string pcConfigPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pcConfigPath);

        return new(new CatalogOnlyDevTools(catalogPath, pc, pcConfigPath), catalogPath) { Pc = pc, PcConfigPath = pcConfigPath };
    }

    /// <summary>What answers every call in the catalog-only configuration, or
    /// nothing when this instance runs the CLIs.</summary>
    private readonly IDevToolService? _catalogOnly;

    /// <summary>
    /// Forwarded from the catalog-only composition. This one raises nothing: no input it reads
    /// moves without a press here.
    /// </summary>
    public event Action? Changed
    {
        add
        {
            if (_catalogOnly is not null) _catalogOnly.Changed += value;
        }
        remove
        {
            if (_catalogOnly is not null) _catalogOnly.Changed -= value;
        }
    }

    public async Task<DevToolCatalog> ListAsync(CancellationToken ct = default)
    {
        if (_catalogOnly is not null)
        {
            return await _catalogOnly.ListAsync(ct).ConfigureAwait(false);
        }

        var configPaths = ConfigurationPaths;
        if (!DevToolConfiguration.CatalogExists(configPaths))
        {
            // No file has a stamp too, so a write made for "no list" stops when one appeared since.
            _loadedStamp = string.Empty;

            // The path travels with the "not found" answer: it is what the pane
            // names in its empty state, and what the create button is offering to
            // write. An empty list on its own cannot say either.
            return new DevToolCatalog(
                [],
                $"Tool catalog was not found at {configPaths.CatalogPath}.",
                CatalogExists: false,
                CatalogPath: configPaths.CatalogPath,
                CanEditCatalog: true)
            {
                PcConfigPath = configPaths.PcConfigPath
            };
        }

        var config = await DevToolConfiguration.ReadAsync(configPaths, ct).ConfigureAwait(false);
        var root = config.Root;
        _loadedStamp = config.Stamp;

        // The whole catalog read before anything is started. A hand-edited file
        // can make any of these throw — a "plugins" that is an object rather than
        // an array — and a throw after the first unit had started would leave
        // winget and the Claude CLI running behind a caller that already has its
        // error, with nothing left to stop them.
        var marketplaceEntries = DevToolConfiguration.MarketplaceEntries(root).ToArray();
        var listedMarketplaces = marketplaceEntries
            .Select(marketplace => (Name: GetString(marketplace, "name"), Source: GetString(marketplace, "source")))
            .Where(marketplace => !string.IsNullOrWhiteSpace(marketplace.Name))
            .DistinctBy(marketplace => marketplace.Name, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        var defaultMarketplace = DevToolConfiguration.DefaultMarketplaceName(root);
        var plugins = GetArray(root, "plugins")
            .Where(plugin => !string.IsNullOrWhiteSpace(GetString(plugin, "name")))
            .ToArray();
        var serverEntries = GetArray(root, "mcpServers").ToArray();

        // Read through the abstraction rather than by reaching for a packageId.
        // That reach is what dropped every command-registered server before a row
        // was ever built — this repository's own catalog ships one — and the
        // reader is where the two decisions a row needs live: which property
        // identifies the entry, and which mechanism is behind it. It is the same
        // reader the harness enumerates with, so the two implementations of this
        // port cannot disagree about one catalog.
        //
        // An entry that cannot be addressed at all is still skipped: there is
        // nothing to write an override against and nothing for a button to
        // remove, so a row for it would be a row nothing can act on.
        var servers = serverEntries
            .Select(server => (Node: server, Declared: DevToolConfiguration.ReadMcpServer(server)))
            .Where(server => server.Declared is not null)
            .Select(server => (server.Node, Declared: server.Declared!))
            .ToArray();

        // Only when some server in the catalog is actually a .NET tool. This is
        // the inventory every packageId is looked up in, and a catalog whose MCP
        // servers are all registered by command has nothing to look up in it — so
        // running it anyway would be a launch on behalf of rows it cannot say
        // anything about.
        var cliTools = DevToolConfiguration.ReadCliTools(root);
        var asksDotNetTools = DevToolConfiguration.ReadMcpServers(root).Any(server => server.Mechanism is DevToolMcpMechanism.DotNetTool)
            || cliTools.Any(tool => tool is { Enabled: true, NpmPackage: null, DotNetTool: not null });

        // Only when some entry targets the Claude desktop app, which is a file
        // rather than a CLI: one config document every row targeting it reads,
        // resolved once rather than per row so two rows cannot disagree about it.
        var asksClaudeDesktop = serverEntries.Any(server => DevToolConfiguration.ParseHosts(server).HasFlag(DevToolHosts.ClaudeDesktop));
        var applications = DevToolConfiguration.ReadApplications(root);

        using var throttle = new SemaphoreSlim(_concurrency, _concurrency);
        using var claudeLane = new SemaphoreSlim(1, 1);
        var log = new CommandLog(_runner, throttle, claudeLane, _probeTimeout);

        // Every unit below starts as soon as what it reads is known: the five
        // listings are independent. Each writes to a child log of its own, merged
        // back in the order declared here, so the transcript reads in sequence.
        //
        // Both CLIs are resolved before anything is asked of either, and neither
        // being there is an ordinary answer rather than a failure. This machine may
        // run only Copilot, only Claude, or a Claude that ships inside the desktop
        // app and never reaches PATH — and in every one of those the rows for the
        // host that *is* installed still have to work.
        var copilotLog = log.Child();
        var copilot = ReadCopilotPluginsAsync(copilotLog, ct);

        var dotNetLog = log.Child();
        var dotNet = asksDotNetTools
            ? ReadDotNetToolsAsync(dotNetLog, ct)
            : Task.FromResult(DotNetToolListing.NotAsked);

        var claudeCliLog = log.Child();
        var claudeCli = ResolveClaudeCliAsync(claudeCliLog, ct);
        var refreshed = new RefreshState();
        var claudeLog = log.Child();
        var claude = ReadClaudeListingAsync(listedMarketplaces, claudeCli, refreshed, claudeLog, ct);

        var desktopLog = log.Child();
        var claudeDesktop = OrNothingAsync(
            asksClaudeDesktop,
            () => ResolveClaudeDesktopAsync(desktopLog, ct, _claudeDesktopConfigPaths));

        // Applications last in the table, and read as one batch. Every other kind
        // asks one CLI a question per entry; this one asks two CLIs and an HTTP
        // endpoint for the whole array at once, because a machine's software
        // inventory is thirty-odd rows and a launch per row is a refresh nobody
        // waits out. Started first in time, though: winget is the slowest thing a
        // listing asks, and it needs nothing any other unit knows.
        var inventoryLog = log.Child();
        var inventory = OrNothingAsync(
            applications.Count > 0,
            () => ReadApplicationInventoryAsync(applications, inventoryLog, ct));

        var pluginRows = DescribePluginsAsync(plugins, log, copilot, claude, defaultMarketplace, refreshed, config.HerdrAccounts, ct);
        var serverRows = DescribeMcpServersAsync(servers, log, dotNet, claude, claudeDesktop, ct);
        var cliLog = log.Child();
        var cliRows = DescribeCliToolsAsync(cliTools, dotNet, cliLog, ct);

        // Every unit awaited together, so a failure or a cancellation in one is
        // never left beside another still running that nobody observes.
        await Task.WhenAll(copilot, dotNet, claudeCli, claude, claudeDesktop, inventory, pluginRows, serverRows, cliRows).ConfigureAwait(false);

        var copilotListing = await copilot.ConfigureAwait(false);
        var dotNetListing = await dotNet.ConfigureAwait(false);
        var claudeListing = await claude.ConfigureAwait(false);
        var desktopState = await claudeDesktop.ConfigureAwait(false);
        var applicationInventory = await inventory.ConfigureAwait(false);
        var (pluginTools, pluginLogs) = await pluginRows.ConfigureAwait(false);
        var (serverTools, serverLogs) = await serverRows.ConfigureAwait(false);

        log.Append(copilotLog);
        log.Append(dotNetLog);
        log.Append(claudeCliLog);
        log.Append(claudeLog);
        log.Append(pluginLogs);
        log.Append(desktopLog);
        log.Append(serverLogs);
        log.Append(inventoryLog);
        log.Append(cliLog);

        var messages = new List<string>();
        messages.AddRange(copilotListing.Messages);
        messages.AddRange(dotNetListing.Messages);
        messages.AddRange(claudeListing.Messages);
        if (desktopState?.Error is { Length: > 0 } desktopError)
        {
            messages.Add(desktopError);
        }

        messages.AddRange(applicationInventory?.Messages ?? []);

        var tools = new List<DevToolInfo>();

        // Marketplaces lead the table because they lead the install order: every
        // Claude plugin id resolves against one, so a marketplace that was never
        // added is the single reason a whole block of rows below it will fail.
        foreach (var marketplace in marketplaceEntries)
        {
            var name = GetString(marketplace, "name");
            if (string.IsNullOrWhiteSpace(name))
            {
                continue;
            }

            var source = GetString(marketplace, "source");
            var known = claudeListing.Marketplaces.TryGetValue(name, out var registered);
            var moved = DevToolOutput.IsMarketplaceMoved(registered, source);
            var unfinished = File.Exists(UnfinishedMovePath(name));
            tools.Add(new DevToolInfo(
                MarketplaceKey(name),
                DevToolKind.Marketplace,
                name,
                source,
                ConfiguredEnabled: true,
                Installed: known,
                known ? "configured" : DevToolOutput.NotInstalled,
                // A marketplace has no version to compare. It is added or it is
                // not, and printing a number here would invite a comparison that
                // means nothing.
                DevToolOutput.NoVersion,
                claudeListing.Cli is null ? ClaudeCliMissing
                    : !known ? "Not added to Claude yet"
                    : moved ? $"Moved marketplace · Registered from {registered}, the list has {source}"
                    : unfinished ? "Moved marketplace · Not all its plugins are back yet"
                    : "Configured marketplace")
            {
                MarketplaceMoved = moved || unfinished,
                Hosts = DevToolHosts.Claude
            });
        }

        tools.AddRange(pluginTools);
        tools.AddRange(serverTools);

        if (applicationInventory is not null)
        {
            foreach (var application in applications)
            {
                tools.Add(DescribeApplication(application, applicationInventory));
            }
        }

        tools.AddRange(await cliRows.ConfigureAwait(false));

        for (var index = 0; index < tools.Count; index++)
        {
            tools[index] = WithListFields(tools[index], root);
        }

        var sourceMessage = config.PcConfigExists
            ? $"Showing tools from {config.CatalogPath} with PC config {config.PcConfigPath}."
            : $"Showing tools from {config.CatalogPath}. PC config will be created at {config.PcConfigPath}.";
        var message = messages.Count == 0 ? sourceMessage : $"{sourceMessage} {string.Join(" ", messages)}";
        return new DevToolCatalog(tools, message, CatalogExists: true, CatalogPath: config.CatalogPath, CanEditCatalog: true)
        {
            PcConfigPath = config.PcConfigPath,
            Commands = log.Commands
        };
    }

    /// <summary>The stamp of the list the last listing read, which the next write to it is held to.</summary>
    /// <remarks>Rule: .devbook/domain/dev-pc-management/requirements.md#requirement-a-write-stops-when-the-list-changed-since-it-was-read</remarks>
    private string? _loadedStamp;

    /// <summary>Every command-line tool row, each looked up where its entry installs it: npm's global
    /// packages, the .NET tools or the command itself. One switched off here is not looked up.</summary>
    /// <remarks>Rule: .devbook/domain/dev-pc-management/requirements.md#requirement-a-command-line-tool-is-looked-up-where-it-installs</remarks>
    private static async Task<IReadOnlyList<DevToolInfo>> DescribeCliToolsAsync(
        IReadOnlyList<DevToolCliTool> tools,
        Task<DotNetToolListing> dotNet,
        CommandLog log,
        CancellationToken ct)
    {
        IReadOnlyDictionary<string, string>? npmPackages = null;
        if (tools.Any(tool => tool is { Enabled: true, NpmPackage: not null }))
        {
            // Read whatever the exit code: npm answers 1 with the whole listing when a peer dependency is off.
            var npm = await RunAsync(DevToolCommands.NpmGlobalList(), log, ct).ConfigureAwait(false);
            npmPackages = DevToolOutput.ParseNpmGlobalList(npm.Output);
        }

        var dotNetTools = await dotNet.ConfigureAwait(false);
        var (rows, logs) = await FanOutAsync(tools, log, DescribeAsync).ConfigureAwait(false);
        log.Append(logs);

        return rows;

        async Task<DevToolInfo> DescribeAsync(DevToolCliTool tool, CommandLog rowLog)
        {
            if (!tool.Enabled)
            {
                return DescribeCliTool(tool);
            }

            if (tool.NpmPackage is { } npmPackage)
            {
                return npmPackages is null
                    ? DescribeCliTool(tool)
                    : await CompareAsync(npmPackages.GetValueOrDefault(npmPackage), () => GetNpmAvailableVersionAsync(npmPackage, rowLog, ct)).ConfigureAwait(false);
            }

            if (tool.DotNetTool is { } dotNetTool)
            {
                return dotNetTools.Known
                    ? await CompareAsync(dotNetTools.Installed.GetValueOrDefault(dotNetTool), () => GetDotNetToolAvailableVersionAsync(dotNetTool, rowLog, ct)).ConfigureAwait(false)
                    : DescribeCliTool(tool);
            }

            if (tool.Command is not { } command)
            {
                return DescribeCliTool(tool);
            }

            var probe = await ProbeCliCommandAsync(command, rowLog, ct).ConfigureAwait(false);
            return probe.ExitCode switch
            {
                0 => FoundCliTool(tool, DevToolOutput.ParseVersionProbe(probe.Output) ?? DevToolOutput.Installed),
                CommandNotFound => FoundCliTool(tool, version: null),
                _ => DescribeCliTool(tool)
            };

            async Task<DevToolInfo> CompareAsync(string? installed, Func<Task<string>> newest) =>
                installed is null ? FoundCliTool(tool, version: null) : FoundCliTool(tool, installed, await newest().ConfigureAwait(false));
        }
    }

    /// <summary>Asks a list entry's command for its version, which also says whether it is there.</summary>
    private static Task<CommandResult> ProbeCliCommandAsync(string command, CommandLog log, CancellationToken ct) =>
        RunAsync(new DevToolCommandSpec(Environment.ExpandEnvironmentVariables(command), ["--version"]), log, ct);

    /// <summary>What npm publishes for one package, or <see cref="DevToolOutput.Unknown"/> when it did not answer.</summary>
    private static async Task<string> GetNpmAvailableVersionAsync(string package, CommandLog log, CancellationToken ct)
    {
        var result = await RunAsync(DevToolCommands.NpmView(package), log, ct).ConfigureAwait(false);

        return result.ExitCode == 0 ? DevToolOutput.ParseNpmViewVersion(result.Output) : DevToolOutput.Unknown;
    }

    /// <summary>A command-line tool row after its lookup.</summary>
    /// <param name="version">The installed version; <see langword="null"/> when it is not on this PC.</param>
    /// <param name="newest">The newest version, for a form that has a source to ask.</param>
    /// <remarks>Rule: .devbook/domain/dev-pc-management/requirements.md#requirement-a-command-line-tool-is-compared-with-the-newest-version-its-source-publishes</remarks>
    internal static DevToolInfo FoundCliTool(DevToolCliTool tool, string? version, string newest = DevToolOutput.Unknown) =>
        DescribeCliTool(tool) with
        {
            Installed = version is not null,
            InstalledVersion = version ?? DevToolOutput.NotInstalled,
            AvailableVersion = newest,
            UpdatesItself = version is not null && tool.UpdatesItself,
            Status = version is not null && tool is { NpmPackage: null, DotNetTool: null }
                ? "Installed; its newest version is not looked up"
                : DevToolStatus.Describe(tool.Enabled, version is not null, DevToolInfo.VersionDiffers(version ?? string.Empty, newest), "command-line tool")
        };

    /// <summary>A command-line tool row with nothing looked up for it, so its versions read unknown
    /// and it offers neither an install nor an update.</summary>
    internal static DevToolInfo DescribeCliTool(DevToolCliTool tool) =>
        new(
            tool.Key,
            DevToolKind.CliTool,
            tool.Name,
            tool.Source,
            tool.Enabled,
            Installed: true,
            DevToolOutput.Unknown,
            DevToolOutput.Unknown,
            tool.Enabled ? "Not checked on this PC" : "Disabled in config")
        {
            Hosts = DevToolHosts.None,
            Installable = tool.Installable
        };

    /// <summary>A row with what its list entry says beyond its state: its setup step, a plugin's
    /// Claude permissions and a marketplace's previous names.</summary>
    internal static DevToolInfo WithListFields(DevToolInfo tool, JsonNode root)
    {
        var node = FindToolNode(root, tool.Key);
        return node is null
            ? tool
            : tool with
            {
                Setup = DevToolConfiguration.ReadSetupStep(node),
                ClaudePermissions = tool.Kind is DevToolKind.Plugin ? DevToolConfiguration.ReadClaudePermissions(node) : null,
                Marketplace = tool.Kind is DevToolKind.Plugin
                    ? GetString(node, "claudeMarketplace") is { Length: > 0 } marketplace ? marketplace : DevToolConfiguration.DefaultMarketplaceName(root)
                    : null,
                PreviousNames = tool.Kind is DevToolKind.Marketplace ? DevToolConfiguration.ReadPreviousNames(node) : []
            };
    }

    /// <summary>A unit a listing may skip, as a task either way, so that every
    /// unit is awaited the same way. Nothing is started when it is not
    /// asked.</summary>
    private static async Task<T?> OrNothingAsync<T>(bool asked, Func<Task<T>> unit)
        where T : class =>
        asked ? await unit().ConfigureAwait(false) : null;

    /// <summary>What the Copilot side of a listing found: which CLI answers for
    /// Copilot, what it has installed, and what the status line says about
    /// either.</summary>
    private sealed record CopilotListing(
        (string Command, string[] Prefix)? Cli,
        IReadOnlyDictionary<string, string> Installed,
        IReadOnlyList<string> Messages)
    {
        /// <summary>Copilot's own config, which says where each plugin came from, or <see langword="null"/>.</summary>
        public string? Config { get; init; }
    }

    /// <summary>Where Copilot keeps the config that says where each plugin came from.</summary>
    internal string CopilotConfigPath { get; init; } = Path.Combine(
        Environment.GetEnvironmentVariable("COPILOT_HOME") is { Length: > 0 } home
            ? home
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".copilot"),
        "config.json");

    /// <summary>The text of <see cref="CopilotConfigPath"/>, or <see langword="null"/> when it cannot be read.</summary>
    private async Task<string?> ReadCopilotConfigAsync(CancellationToken ct)
    {
        try
        {
            return File.Exists(CopilotConfigPath) ? await File.ReadAllTextAsync(CopilotConfigPath, ct).ConfigureAwait(false) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <inheritdoc cref="CopilotListing" />
    private async Task<CopilotListing> ReadCopilotPluginsAsync(CommandLog log, CancellationToken ct)
    {
        var cli = await ResolveCopilotCliAsync(log, ct).ConfigureAwait(false);
        if (cli is null)
        {
            return new CopilotListing(null, NoVersions, [CopilotCliMissing]);
        }

        try
        {
            return new CopilotListing(cli, await GetInstalledPluginsAsync(cli.Value, log, ct).ConfigureAwait(false), [])
            {
                Config = await ReadCopilotConfigAsync(ct).ConfigureAwait(false)
            };
        }
        catch (Exception ex)
        {
            if (_logger is not null) CopilotPluginListingFailed(_logger, ex);
            return new CopilotListing(cli, NoVersions, ["Copilot plugins could not be checked."]);
        }
    }

    /// <summary>The global .NET tools on this machine by package id, and what the
    /// status line says when they could not be read.</summary>
    private sealed record DotNetToolListing(IReadOnlyDictionary<string, string> Installed, IReadOnlyList<string> Messages)
    {
        /// <summary>A catalog with no .NET-tool server, which asks nothing.</summary>
        public static DotNetToolListing NotAsked { get; } = new(NoVersions, []) { Known = false };

        /// <summary>Whether the listing answered; false when it was not asked or failed, so nothing in it is missing.</summary>
        public bool Known { get; init; } = true;
    }

    /// <inheritdoc cref="DotNetToolListing" />
    private async Task<DotNetToolListing> ReadDotNetToolsAsync(CommandLog log, CancellationToken ct)
    {
        try
        {
            return new DotNetToolListing(await GetInstalledDotNetToolsAsync(log, ct).ConfigureAwait(false), []);
        }
        catch (Exception ex)
        {
            if (_logger is not null) DotNetToolListingFailed(_logger, ex);
            return new DotNetToolListing(NoVersions, [".NET tools could not be checked."]) { Known = false };
        }
    }

    /// <summary>What the Claude side of a listing found: the CLI, the
    /// marketplaces it knows, what it has installed and where, and what the
    /// status line says about any of it.</summary>
    private sealed record ClaudeListing(
        string? Cli,
        IReadOnlyDictionary<string, string> Marketplaces,
        IReadOnlyDictionary<string, DevToolOutput.ClaudePluginState> Plugins,
        IReadOnlyDictionary<string, int> InstallPaths,
        bool InstallsKnown,
        IReadOnlyList<string> Messages)
    {
        /// <summary>The plugins Claude has switched on, by id, with the folder each loads from.</summary>
        public IReadOnlyList<(string Id, string Folder)> PluginFolders { get; init; } = [];
    }

    /// <inheritdoc cref="ClaudeListing" />
    private static async Task<ClaudeListing> ReadClaudeListingAsync(
        IReadOnlyList<(string Name, string Source)> listed,
        Task<string?> claudeCli,
        RefreshState refreshed,
        CommandLog log,
        CancellationToken ct)
    {
        var cli = await claudeCli.ConfigureAwait(false);
        if (cli is null)
        {
            return new ClaudeListing(
                null,
                new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase),
                new Dictionary<string, DevToolOutput.ClaudePluginState>(StringComparer.OrdinalIgnoreCase),
                new Dictionary<string, int>(),
                InstallsKnown: false,
                [ClaudeCliMissing]);
        }

        var messages = new List<string>();
        var marketplaces = await GetClaudeMarketplacesAsync(cli, log, ct).ConfigureAwait(false);

        // Every configured marketplace pulled before Claude is asked what it
        // has. Claude answers that question out of its own clone of a
        // marketplace and installs out of that same clone, so a listing that
        // read first was a listing about whichever refresh somebody last
        // happened to run - and the update it then offered was one this pane
        // could not deliver, however many times it was pressed.
        //
        // One after another, unlike nearly everything else in a listing. Each
        // pull rewrites Claude's own record of its marketplaces, and nothing says
        // the CLI is safe against two of itself writing that file at once.
        //
        // A marketplace that moved is not pulled: that copy is the old source's.
        foreach (var (name, source) in listed)
        {
            if (!marketplaces.TryGetValue(name, out var registered) || DevToolOutput.IsMarketplaceMoved(registered, source))
            {
                continue;
            }

            var pull = await RunAsync(DevToolCommands.ClaudeMarketplaceUpdate(cli, name), log, ct).ConfigureAwait(false);
            if (pull.ExitCode == 0)
            {
                refreshed.Marketplaces.Add(name);
            }
            else
            {
                messages.Add($"The {name} marketplace could not be refreshed, so its plugins read as version unknown.");
            }
        }

        var installs = await GetInstalledClaudePluginsAsync(cli, log, ct).ConfigureAwait(false);

        return new ClaudeListing(cli, marketplaces, installs.Plugins, installs.InstallPaths, installs.Known, messages) { PluginFolders = installs.Folders };
    }

    /// <summary>
    /// Every plugin row, once both CLIs' listings are in, as a Claude row reads its Available column
    /// only from a marketplace this listing pulled. Started in catalog order and awaited together,
    /// so the first row sharing a mirror runs its fetch and carries it in its log.
    /// </summary>
    private static async Task<(DevToolInfo[] Rows, CommandLog[] Logs)> DescribePluginsAsync(
        JsonNode[] plugins,
        CommandLog log,
        Task<CopilotListing> copilot,
        Task<ClaudeListing> claude,
        string? defaultMarketplace,
        RefreshState refreshed,
        IReadOnlyList<string> herdrAccounts,
        CancellationToken ct)
    {
        await Task.WhenAll(copilot, claude).ConfigureAwait(false);
        var copilotListing = await copilot.ConfigureAwait(false);
        var claudeListing = await claude.ConfigureAwait(false);

        return await FanOutAsync(
            plugins,
            log,
            (plugin, rowLog) => DescribePluginAsync(
                plugin,
                GetString(plugin, "name"),
                copilotListing.Cli,
                copilotListing.Installed,
                copilotListing.Config,
                claudeListing.Cli,
                claudeListing.Plugins,
                claudeListing.InstallPaths,
                claudeListing.InstallsKnown,
                defaultMarketplace,
                refreshed,
                herdrAccounts,
                rowLog,
                ct)).ConfigureAwait(false);
    }

    /// <summary>Every MCP server row, once the three things they read are in: the
    /// .NET tool inventory, the Claude CLI, and the desktop app's config. Not the
    /// marketplace pulls — a registration is asked of the CLI, not of a
    /// marketplace. Their <c>claude mcp get</c>s still never run beside a pull or
    /// beside each other: every <c>claude</c> launch in a listing takes the one
    /// lane the log carries, see <see cref="CommandLog.ClaudeLane"/>.</summary>
    private static async Task<(DevToolInfo[] Rows, CommandLog[] Logs)> DescribeMcpServersAsync(
        (JsonNode Node, DevToolMcpServer Declared)[] servers,
        CommandLog log,
        Task<DotNetToolListing> dotNet,
        Task<ClaudeListing> claude,
        Task<ClaudeDesktopState?> claudeDesktop,
        CancellationToken ct)
    {
        await Task.WhenAll(dotNet, claude, claudeDesktop).ConfigureAwait(false);
        var installedTools = (await dotNet.ConfigureAwait(false)).Installed;
        var claudeListing = await claude.ConfigureAwait(false);
        var desktop = await claudeDesktop.ConfigureAwait(false);

        return await FanOutAsync(
            servers,
            log,
            (server, rowLog) => DescribeMcpServerAsync(server.Node, server.Declared, installedTools, claudeListing, desktop, rowLog, ct)).ConfigureAwait(false);
    }

    /// <summary>
    /// One unit per item, side by side, each into a child log of its own, started in the order given
    /// and awaited together; results and logs come back in that order, so the transcript reads in
    /// sequence and the first item reaches a shared single-flight step first.
    /// </summary>
    private static async Task<(TResult[] Results, CommandLog[] Logs)> FanOutAsync<TItem, TResult>(
        IReadOnlyList<TItem> items,
        CommandLog parent,
        Func<TItem, CommandLog, Task<TResult>> run)
    {
        var logs = new CommandLog[items.Count];
        var runs = new Task<TResult>[items.Count];

        for (var index = 0; index < items.Count; index++)
        {
            logs[index] = parent.Child();
            runs[index] = run(items[index], logs[index]);
        }

        return (await Task.WhenAll(runs).ConfigureAwait(false), logs);
    }

    /// <summary>
    /// One catalog plugin as one row — one entry, one Remove — with an answer per host it targets
    /// in <see cref="DevToolInfo.HostStates" />. A host that cannot be inspected contributes no state
    /// rather than a guess, so a missing CLI is not offered an Install.
    /// </summary>
    private static async Task<DevToolInfo> DescribePluginAsync(
        JsonNode plugin,
        string name,
        (string Command, string[] Prefix)? copilotCli,
        IReadOnlyDictionary<string, string> installedPlugins,
        string? copilotConfig,
        string? claudeCli,
        IReadOnlyDictionary<string, DevToolOutput.ClaudePluginState> claudePlugins,
        IReadOnlyDictionary<string, int> claudeInstallPaths,
        bool claudeInstallsKnown,
        string? defaultMarketplace,
        RefreshState refreshed,
        IReadOnlyList<string> herdrAccounts,
        CommandLog log,
        CancellationToken ct)
    {
        var kind = GetString(plugin, "kind");
        var enabled = DevToolConfiguration.IsEnabled(plugin);
        var hosts = DevToolConfiguration.ParseHosts(plugin);
        var enabledHosts = DevToolConfiguration.EnabledHosts(plugin, hosts);
        var repositoryBacked = IsRepositoryBacked(plugin);
        var states = new List<DevToolHostState>();
        var notes = new List<string>();
        IReadOnlyList<DevToolCachedVersion> cachedVersions = [];

        // Looked up once and shared. A Claude plugin's source is the same
        // owner/repo:path shorthand the Copilot entry carries, so the published
        // version behind them is one manifest and asking GitHub for it twice would
        // double the calls to say the same thing.
        string? availableVersion = null;
        async Task<string> AvailableAsync() =>
            availableVersion ??= await GetPluginAvailableVersionAsync(plugin, log, ct).ConfigureAwait(false);

        if (hosts.HasFlag(DevToolHosts.Copilot))
        {
            // A repository-backed plugin is a git clone this host manages itself,
            // so it stays knowable with no Copilot CLI at all. Everything else is
            // only knowable through the CLI, and with none there is nothing to
            // report but that.
            if (copilotCli is null && !repositoryBacked)
            {
                notes.Add(CopilotCliMissing);
            }
            else if (repositoryBacked)
            {
                // Its own branch rather than the CLI listing's, because it is its
                // own authority: both of this row's versions are commits in a
                // mirror this host manages. Read through the listing first - as it
                // was - the installed side could come from Copilot's plugin list
                // and the available side from a sha, which is two units and a
                // permanent update.
                var repository = await DescribeRepositoryStateAsync(plugin, enabledHosts.HasFlag(DevToolHosts.Copilot), kind, refreshed, log, ct).ConfigureAwait(false);
                states.Add(repository.State);
                notes.AddRange(repository.Notes);
            }
            else
            {
                var installedVersion = GetPluginInstalledVersion(plugin, installedPlugins);
                var installed = !installedVersion.Equals(DevToolOutput.NotInstalled, StringComparison.OrdinalIgnoreCase);
                var available = await AvailableAsync().ConfigureAwait(false);

                states.Add(new DevToolHostState(
                    DevToolHosts.Copilot,
                    installed,
                    installedVersion,
                    available,
                    DevToolStatus.Describe(enabledHosts.HasFlag(DevToolHosts.Copilot), installed, DevToolInfo.VersionDiffers(installedVersion, available), string.IsNullOrWhiteSpace(kind) ? "plugin" : kind))
                {
                    // Both sides are the source repository at its default branch,
                    // which is what "copilot plugin install" and "plugin update"
                    // pull - so the two columns are one authority and comparing
                    // them means something.
                    InstalledAuthority = DevToolVersionAuthority.CopilotSource,
                    AvailableAuthority = DevToolVersionAuthority.CopilotSource,
                    Removable = !installed || DevToolOutput.IsCopilotPluginFrom(copilotConfig, name, GetString(plugin, "source"))
                });
            }
        }

        if (hosts.HasFlag(DevToolHosts.Claude))
        {
            if (IsCopilotOnlyKind(kind))
            {
                // repository-skills copies flat files into ~/.copilot/skills and
                // repository-canvases copies extension folders beside them. Both
                // are Copilot mechanisms with no Claude counterpart, so the Claude
                // half of such an entry is not a failure to report — it is a thing
                // that does not exist.
                notes.Add($"Claude skips '{kind}'");
            }
            else if (claudeCli is null)
            {
                notes.Add(ClaudeCliMissing);
            }
            else if (ClaudePluginIdFor(plugin, name, defaultMarketplace) is not { } pluginId)
            {
                notes.Add(NoMarketplace);
            }
            else
            {
                var state = claudePlugins.GetValueOrDefault(pluginId);
                var installedVersion = state?.Version ?? DevToolOutput.NotInstalled;

                // Only a marketplace this refresh actually pulled may answer the
                // Available column. Claude's installed version and Claude's update
                // both come out of that clone, so a published version read while
                // the clone was behind is a number about a ref Claude cannot
                // install from - which is the reported defect: claude-desktop at
                // 0.7.0 against 0.8.0, permanently, with an Update that changed
                // nothing.
                var marketplace = ClaudeMarketplaceOf(pluginId);
                var pulled = refreshed.Marketplaces.Contains(marketplace);
                var available = DevToolRefresh.ClaudeAvailable(
                    pulled,
                    pulled ? KnownOrNull(await AvailableAsync().ConfigureAwait(false)) : null);

                if (!pulled)
                {
                    notes.Add($"The {marketplace} marketplace was not refreshed, so Claude's published version is unknown.");
                }

                // Read whether or not Claude says the plugin is installed. A plugin
                // that was uninstalled leaves every version it ever had in the
                // cache, and those are the stalest folders of all. Not read at all
                // when the listing failed: with no install paths to read against,
                // every folder would show as stale, and the pane would offer to
                // clear the ones every install points at.
                if (claudeInstallsKnown)
                {
                    cachedVersions = ReadCachedVersions(pluginId, claudeInstallPaths);
                }
                else
                {
                    notes.Add("Claude's plugin listing could not be read, so cached versions are not shown.");
                }

                states.Add(new DevToolHostState(
                    DevToolHosts.Claude,
                    state is not null,
                    installedVersion,
                    available,
                    state is { Enabled: false }
                        ? "Installed but switched off in Claude"
                        : DevToolStatus.Describe(enabledHosts.HasFlag(DevToolHosts.Claude), state is not null, DevToolInfo.VersionDiffers(installedVersion, available), "Claude plugin"))
                {
                    InstalledAuthority = DevToolVersionAuthority.ClaudeMarketplace,
                    AvailableAuthority = DevToolVersionAuthority.ClaudeMarketplace,
                    Removable = state is not { UserScope: false },
                    SwitchedOff = state is { Enabled: false, UserScope: true }
                });
            }
        }

        if (hosts.HasFlag(DevToolHosts.Herdr))
        {
            if (DescribeHerdrState(plugin, name, defaultMarketplace, enabledHosts.HasFlag(DevToolHosts.Herdr), herdrAccounts) is { } herdr)
            {
                states.Add(herdr);
            }
            else
            {
                notes.Add(herdrAccounts.Count == 0 ? HerdrAccountsMissing : NoMarketplace);
            }
        }

        // The hosts the row is off for are shown, and say nothing about whether the row is installed.
        var wanted = states.Where(state => enabledHosts.HasFlag(state.Host)).ToArray();

        return new DevToolInfo(
            PluginKey(name),
            DevToolKind.Plugin,
            name,
            GetString(plugin, "source"),
            enabled,
            // No inspectable host means nothing is known, and "not installed" would
            // be a claim. Reporting it as present is what keeps the row from
            // offering an Install that has no CLI to run.
            wanted.Length == 0 || wanted.All(state => state.Installed),
            DevToolStatus.Summarize(states, state => state.InstalledVersion),
            DevToolStatus.Summarize(states, state => state.AvailableVersion),
            DevToolStatus.Aggregate(enabled, wanted, notes, string.IsNullOrWhiteSpace(kind) ? "plugin" : kind))
        {
            Hosts = hosts,
            EnabledOn = !enabled || enabledHosts == hosts ? null : enabledHosts,
            HostStates = states,
            CachedVersions = cachedVersions
        };
    }

    /// <summary>What a plugin row says when it is for herdr and this machine names no account folder.</summary>
    internal const string HerdrAccountsMissing = "herdr has no account folders set on this PC";

    /// <summary>
    /// herdr's answer for one plugin, read from each account folder this machine names: installed
    /// when every one has it. Read only, so the state offers no Install or Update; <see langword="null"/>
    /// when there is no account folder or no marketplace to resolve the plugin against.
    /// </summary>
    /// <remarks>Rule: .devbook/domain/dev-pc-management/requirements.md#requirement-herdr-reads-the-account-folders-this-machine-names</remarks>
    private static DevToolHostState? DescribeHerdrState(JsonNode plugin, string name, string? defaultMarketplace, bool enabled, IReadOnlyList<string> accounts)
    {
        if (accounts.Count == 0 || ClaudePluginIdFor(plugin, name, defaultMarketplace) is not { } pluginId)
        {
            return null;
        }

        var versions = accounts.Select(account => DevToolOutput.InstalledPluginVersion(ReadIfExists(Path.Combine(account, "plugins", "installed_plugins.json")), pluginId)).ToArray();
        var installed = versions.All(version => version is not null);
        var installedVersion = installed
            ? versions.Distinct(StringComparer.OrdinalIgnoreCase).Count() == 1 ? versions[0]! : string.Join(" · ", versions)
            : versions.Any(version => version is not null)
                ? $"in {versions.Count(version => version is not null)} of {accounts.Count} accounts"
                : DevToolOutput.NotInstalled;

        return new DevToolHostState(
            DevToolHosts.Herdr,
            installed,
            installedVersion,
            DevToolOutput.NoVersion,
            enabled ? installed ? "Installed in herdr" : "Not installed in herdr; a setup run installs there" : "Disabled in config")
        {
            Runnable = false
        };
    }

    private static string? ReadIfExists(string path)
    {
        try
        {
            return File.Exists(path) ? File.ReadAllText(path) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Where Claude keeps its config — and under it, its plugin cache.
    /// The same override the CLI honours, so a machine that moved its config
    /// folder is read where it actually is rather than where the default
    /// would be.</summary>
    private static string ClaudeConfigDirectory =>
        Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR") is { Length: > 0 } configured
            ? configured
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude");

    /// <summary>The Claude folder a moved marketplace's plugins are written down in.</summary>
    internal string ClaudeFolder { get; init; } = ClaudeConfigDirectory;

    private static string ClaudeCacheRoot => DevToolCache.CacheRoot(ClaudeConfigDirectory);


    /// <summary>
    /// The PC this adapter manages, which keys its per-PC folder (local ADR 0085 §3,
    /// local ADR 0103). The host names it.
    /// </summary>
    public required PcFolder Pc { get; init; }

    /// <summary>This PC's choices file when the host keeps it apart from the list, as the Dev PCs
    /// app does beside its settings (local ADR 0103 §5); null keeps it in <see cref="Pc"/>'s folder
    /// beside the list.</summary>
    public string? PcConfigPath { get; init; }

    /// <summary>The versions of one plugin sitting in Claude's cache, read
    /// against what the listing said is installed. Empty for a plugin with no
    /// cache folder, and empty — rather than a failed listing — when the folder
    /// cannot be read: the cache is a detail of the row, not the row.</summary>
    private static IReadOnlyList<DevToolCachedVersion> ReadCachedVersions(string pluginId, IReadOnlyDictionary<string, int> installPaths)
    {
        if (DevToolCache.PluginDirectory(ClaudeCacheRoot, pluginId) is not { } directory || !Directory.Exists(directory))
        {
            return [];
        }

        try
        {
            return DevToolCache.Describe(Directory.EnumerateDirectories(directory), installPaths);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    /// <summary>
    /// One catalog MCP server as one row. A .NET tool is one state for every targeted host, its
    /// version columns the tool's; Claude's user-scope registration is a second state. A command
    /// server shows its command line opposite the no-version dash; one with neither, a dash on both sides.
    /// </summary>
    private static async Task<DevToolInfo> DescribeMcpServerAsync(
        JsonNode server,
        DevToolMcpServer declared,
        IReadOnlyDictionary<string, string> installedTools,
        ClaudeListing claudeListing,
        ClaudeDesktopState? claudeDesktop,
        CommandLog log,
        CancellationToken ct)
    {
        var claudeCli = claudeListing.Cli;
        var enabled = declared.Enabled;
        var hosts = declared.Hosts;
        var toolInstalled = declared.Installable && installedTools.ContainsKey(declared.PackageId);

        // The URL with each placeholder's own default filled in, and nothing read off this
        // machine.
        var endpoint = declared.Mechanism is DevToolMcpMechanism.Http
            ? McpPlaceholders.Expand(declared.Url)
            : null;

        var installedVersion = declared.Installable
            ? installedTools.TryGetValue(declared.PackageId, out var version) ? version : DevToolOutput.NotInstalled
            : declared.CommandLine is { Length: > 0 } commandLine ? commandLine
            : endpoint is { Text.Length: > 0 } reached ? reached.Text
            : DevToolOutput.NoVersion;
        var availableVersion = await GetDotNetToolAvailableVersionAsync(declared, log, ct).ConfigureAwait(false);

        var states = new List<DevToolHostState>
        {
            new(
                hosts,
                // A row with no mechanism behind it is reported as present, for the
                // reason DescribePluginAsync reports an uninspectable host as
                // present: "not installed" is a claim, and it is the claim that
                // puts an Install button on a row with nothing to run.
                !declared.Installable || toolInstalled,
                installedVersion,
                availableVersion,
                declared.Installable
                    ? DevToolStatus.Describe(enabled, toolInstalled, DevToolInfo.VersionDiffers(installedVersion, availableVersion), "mcp-server")
                    : MechanismStatus(declared))
        };
        var notes = new List<string>();

        // A mechanism this build has never heard of runs nothing at all — not the
        // .NET tool half above, and not either registration below. The fact
        // travels in the row's own notes, because an entry silently drawn as
        // action-less is a typo in a hand-edited file with nothing pointing at it.
        if (!declared.MechanismRecognised)
        {
            notes.Add($"\"{declared.DeclaredMechanism}\" is not a mechanism this build knows, so nothing runs for this row");
        }

        var registration = declared.Mechanism is DevToolMcpMechanism.Manual
            ? null
            : DevToolConfiguration.McpRegistrationSection(server);

        // A placeholder with no default is a note on the row rather than a finding about the
        // registration: the row still lists, and Register says why it cannot.
        if (endpoint?.Problem is { } problem)
        {
            notes.Add(problem);
        }

        if (hosts.HasFlag(DevToolHosts.Claude) && registration is { } claude)
        {
            var serverName = ClaudeServerName(server, claude);
            var http = IsHttpRegistration(claude);

            // Where this registration is supposed to point: the expanded URL for
            // a server that is reached, and the command for one that is started.
            var target = http
                ? McpPlaceholders.Expand(GetString(claude, "url")).Text
                : GetString(claude, "command");

            if (claudeCli is null)
            {
                notes.Add(ClaudeCliMissing);
            }
            else if (string.IsNullOrWhiteSpace(serverName) || string.IsNullOrWhiteSpace(target))
            {
                notes.Add(http ? "Claude registration needs a name and a URL" : "Claude registration needs a name and a command");
            }
            else
            {
                var details = await GetClaudeMcpServerAsync(claudeCli, serverName, log, ct).ConfigureAwait(false);
                var state = details is null && ClaudePluginServers.ProviderOf(serverName, claudeListing.PluginFolders) is { } provider
                    ? new DevToolHostState(DevToolHosts.Claude, Installed: true, $"{provider} plugin", $"{provider} plugin", $"Provided by the {provider} plugin")
                    : DescribeClaudeRegistration(serverName, DeclaredTransport(claude), target, details);

                states.Add(WithoutAnInventedVersion(state, declared));
            }
        }

        // The desktop app is a third host and not a second reading of the Claude
        // CLI beside it: its own config file, its own server list, and a change to
        // either that the other never sees.
        if (hosts.HasFlag(DevToolHosts.ClaudeDesktop))
        {
            // A manual entry and an entry with no section are two different facts,
            // and folding them into one condition reported the wrong one: an entry
            // that declares "mechanism": "manual" and carries a perfectly good
            // claudeDesktop section was told there was "No claudeDesktop or claude
            // section to register". What is true of it is that nothing here is
            // going to act on it, which is what MechanismStatus already says for
            // the row's own status — and an unrecognised mechanism, which lands on
            // Manual as well, has said so in its own note above and is not told
            // twice.
            if (declared.Mechanism is DevToolMcpMechanism.Manual)
            {
                if (declared.MechanismRecognised)
                {
                    notes.Add(MechanismStatus(declared));
                }
            }
            else if (ClaudeDesktopSection(server) is not { } desktopSection)
            {
                notes.Add("No claudeDesktop or claude section to register");
            }
            else if (claudeDesktop is null)
            {
                notes.Add(ClaudeDesktopMissing);
            }
            else
            {
                states.Add(WithoutAnInventedVersion(
                    DescribeClaudeDesktopRegistration(
                        ClaudeServerName(server, desktopSection),
                        ClaudeDesktopCommandLine(desktopSection),
                        claudeDesktop),
                    declared));
            }
        }

        // Only the hosts the row is on for decide whether it is installed, as for a plugin: a host the
        // list leaves off is shown, never counted as missing.
        var wanted = enabled && declared.EnabledHosts != hosts
            ? states.Where(state => (state.Host & declared.EnabledHosts) is not DevToolHosts.None).ToList()
            : states;

        return new DevToolInfo(
            declared.Key,
            DevToolKind.McpServer,
            declared.DisplayName,
            declared.Source,
            enabled,
            wanted.All(state => state.Installed),
            installedVersion,
            availableVersion,
            DevToolStatus.Aggregate(enabled, wanted, notes, "mcp-server"))
        {
            Hosts = hosts,
            EnabledOn = !enabled || declared.EnabledHosts == hosts ? null : declared.EnabledHosts,
            HostStates = states,
            Installable = declared.Installable,
            Download = declared.Download
        };
    }

    /// <summary>What a row with no .NET tool behind it says where a version would
    /// go.
    ///
    /// <para>A command-registered server is on the machine or it is not, and
    /// nothing here can tell which — so the status says what it is rather than
    /// what was found. A mechanism this build does not recognise says exactly
    /// that, in the row's notes; here it only says that nothing was run.</para></summary>
    private static string MechanismStatus(DevToolMcpServer server) => server.Mechanism switch
    {
        DevToolMcpMechanism.Command => "Registered by the command it declares",
        // Not "nothing installs this": there is nothing to install, but there is
        // something to register.
        DevToolMcpMechanism.Http => "Registered by the URL it declares",
        _ => "Nothing here installs or registers this server"
    };

    /// <summary>Whether a registration section registers a URL rather than a
    /// command.
    ///
    /// <para>Read off the section and not off the entry's mechanism, because the
    /// section is what the registration is made from: a nested <c>claude</c> block
    /// wins over the synthesised one, and it is allowed to say something the
    /// entry's own shape does not. The <c>type</c> answers where there is one, and
    /// a bare <c>url</c> with no <c>command</c> beside it answers where there is
    /// not.</para></summary>
    private static bool IsHttpRegistration(JsonNode section) =>
        DeclaredTransport(section).Equals(DevToolConfiguration.HttpTypeName, StringComparison.OrdinalIgnoreCase)
        || (GetString(section, "url").Trim().Length > 0 && GetString(section, "command").Trim().Length == 0);

    /// <summary>The transport a section declares, or empty when it declares
    /// none — which is every registration written before there was one to
    /// declare, and is read as "no opinion" rather than as stdio.</summary>
    private static string DeclaredTransport(JsonNode section) => GetString(section, "type").Trim();

    /// <summary>
    /// One host state's available column, blanked for a command-registered server, whose command
    /// <em>is</em> the entry: repeating it there would make <see cref="DevToolInfo.AvailableVersionKnown"/>
    /// true about a lookup nobody performed.
    /// </summary>
    private static DevToolHostState WithoutAnInventedVersion(DevToolHostState state, DevToolMcpServer server) =>
        server.Installable ? state : state with { AvailableVersion = DevToolOutput.NoVersion };

    /// <summary>
    /// What one Claude MCP registration is, in the terms the row acts on: its command stands in for
    /// the version, as a re-add fixes a stale one. A registration at any scope but <c>user</c> is
    /// reported with matching versions and left alone (local ADR 0093 §3).
    /// </summary>
    private static DevToolHostState DescribeClaudeRegistration(
        string serverName,
        string declaredType,
        string expectedTarget,
        DevToolOutput.ClaudeMcpServerDetails? details)
    {
        if (details is null)
        {
            return new DevToolHostState(
                DevToolHosts.Claude,
                Installed: false,
                DevToolOutput.NotInstalled,
                expectedTarget,
                $"Not registered with Claude as '{serverName}'");
        }

        if (!details.IsUserScope)
        {
            var scope = string.IsNullOrWhiteSpace(details.Scope) ? "another" : details.Scope;
            return new DevToolHostState(
                DevToolHosts.Claude,
                Installed: true,
                $"{scope} scope",
                $"{scope} scope",
                $"Left alone: '{serverName}' is registered at {scope} scope");
        }

        // Whichever of the two the host reported, chosen by what it said the
        // transport was rather than by which string happens to be non-empty: a
        // stdio registration of a server the catalog now reaches over HTTP has a
        // command, and showing it opposite a URL is how somebody sees what
        // actually needs repairing.
        var registered = details.Type.Equals(DevToolConfiguration.HttpTypeName, StringComparison.OrdinalIgnoreCase)
            ? details.Url
            : details.Command;

        // Asked of the abstraction rather than compared here, because "the same
        // registration" is not string equality: a trailing slash and the case of
        // a scheme are not drift, and a transport that disagrees is drift whatever
        // the two targets say.
        var drifted = DevToolConfiguration.RegistrationDrifted(declaredType, expectedTarget, details);

        return new DevToolHostState(
            DevToolHosts.Claude,
            Installed: true,
            string.IsNullOrWhiteSpace(registered) ? DevToolOutput.Unknown : registered,
            expectedTarget,
            drifted
                ? $"Registered with Claude as '{serverName}', pointing elsewhere"
                : $"Registered with Claude as '{serverName}'")
        {
            // Carried rather than left for the row to re-derive from the two
            // columns above, which are prose as often as they are targets.
            RegistrationDrifted = drifted
        };
    }

    public Task<DevToolActionResult> UpdateAsync(string key, CancellationToken ct = default) =>
        _catalogOnly?.UpdateAsync(key, ct) ?? ApplyAsync(key, null, ct);

    public Task<DevToolActionResult> UpdateAllAsync(CancellationToken ct = default) =>
        _catalogOnly?.UpdateAllAsync(ct) ?? UpdateAllWithProgressAsync(progress: null, ct);

    /// <inheritdoc />
    public async Task<DevToolActionResult> UpdateAllWithProgressAsync(IProgress<DevToolRunProgress>? progress, CancellationToken ct = default)
    {
        if (_catalogOnly is not null)
        {
            return await _catalogOnly.UpdateAllWithProgressAsync(progress, ct).ConfigureAwait(false);
        }

        var catalog = await ListAsync(ct).ConfigureAwait(false);

        // Which rows run, in what order, and what the run leaves behind are the
        // module's rule; this class only applies each one.
        return await DevToolUpdateAll.RunAsync(catalog, (key, token) => ApplyAsync(key, null, token), progress, ct).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public Task<DevToolLastRun?> ReadLastRunAsync(CancellationToken ct = default) =>
        _catalogOnly?.ReadLastRunAsync(ct) ?? DevToolLastRunStore.ReadAsync(ConfigurationPaths.LastRunPath, ct);

    /// <inheritdoc />
    public async Task SaveLastRunAsync(DevToolLastRun run, CancellationToken ct = default)
    {
        if (_catalogOnly is not null)
        {
            await _catalogOnly.SaveLastRunAsync(run, ct).ConfigureAwait(false);
            return;
        }

        try
        {
            await DevToolLastRunStore.WriteAsync(ConfigurationPaths.LastRunPath, run, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            if (_logger is not null) LastToolRunNotKept(_logger, ex);
        }
    }

    public Task<DevToolActionResult> EnableAsync(string key, CancellationToken ct = default) =>
        _catalogOnly?.EnableAsync(key, ct) ?? ApplyAsync(key, true, ct);

    public Task<DevToolActionResult> DisableAsync(string key, CancellationToken ct = default) =>
        _catalogOnly?.DisableAsync(key, ct) ?? ApplyAsync(key, false, ct);

    public Task<DevToolActionResult> FollowListAsync(string key, CancellationToken ct = default) =>
        _catalogOnly?.FollowListAsync(key, ct) ?? EditCatalogAsync(
            paths => DevToolConfiguration.FollowListAsync(paths, key, ct),
            _ => $"{DevToolConfiguration.ParseKey(key).IdValue} follows the list again.");

    /// <summary>
    /// Ticks — or unticks — the box on a row nothing can check, per machine in the per-PC file.
    /// </summary>
    public async Task<DevToolActionResult> AcknowledgeAsync(string key, bool acknowledged, CancellationToken ct = default)
    {
        if (_catalogOnly is not null)
        {
            return await _catalogOnly.AcknowledgeAsync(key, acknowledged, ct).ConfigureAwait(false);
        }

        var log = new CommandLog(_runner);
        var result = await AcknowledgeCoreAsync(key, acknowledged, log, ct).ConfigureAwait(false);

        return result with { Commands = log.Commands };
    }

    private async Task<DevToolActionResult> AcknowledgeCoreAsync(string key, bool acknowledged, CommandLog log, CancellationToken ct)
    {
        var configPaths = ConfigurationPaths;
        if (!DevToolConfiguration.CatalogExists(configPaths))
        {
            return DevToolActionResult.Failed($"Tool catalog was not found at {configPaths.CatalogPath}.");
        }

        if (DevToolConfiguration.KindOf(key) is not DevToolKind.Application)
        {
            return DevToolActionResult.Failed("Only an application row is confirmed by hand.");
        }

        try
        {
            var config = await DevToolConfiguration.ReadAsync(configPaths, ct).ConfigureAwait(false);
            if (FindToolNode(config.Root, key) is not JsonObject entry
                || DevToolConfiguration.ReadApplication(entry) is not { } application)
            {
                return DevToolActionResult.Failed("That tool is no longer in the config.");
            }

            // A row with a mechanism behind it has an answer somebody can go and
            // find, and a hand-written tick over the top of one is how a probe
            // gets overruled by a habit.
            if (application.Provider is not DevToolProvider.Manual)
            {
                return DevToolActionResult.Failed($"{application.Name} is checked by running something, so there is nothing to confirm by hand.");
            }

            await DevToolConfiguration.WriteAcknowledgementAsync(configPaths, application.Key, acknowledged, ct).ConfigureAwait(false);

            log.RecordStep(
                $"{configPaths.PcConfigPath}: {application.Key} acknowledged = {acknowledged.ToString().ToLowerInvariant()}",
                0,
                "Nothing was run; this row records what a person confirmed rather than what a machine found.");

            return DevToolActionResult.Ok(acknowledged
                ? $"{application.Name} is marked as done on this machine."
                : $"{application.Name} is no longer marked as done on this machine.");
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or IOException or UnauthorizedAccessException or JsonException)
        {
            if (_logger is not null) AcknowledgementFailed(_logger, ex, key);
            return DevToolActionResult.Failed($"That could not be recorded: {ex.Message}");
        }
    }

    public Task<DevToolActionResult> CreateCatalogAsync(CancellationToken ct = default) =>
        _catalogOnly?.CreateCatalogAsync(ct) ?? EditCatalogAsync(
            async paths =>
            {
                await DevToolConfiguration.CreateCatalogAsync(paths, ct).ConfigureAwait(false);
                _loadedStamp = DevToolConfiguration.StampOf(paths.CatalogPath);
            },
            paths => $"Created a tool catalog at {paths.CatalogPath}.");

    /// <summary>Where "Create from this machine" reads the hosts' manifests, or
    /// nothing for this user's own. A test points it at a folder of its own so it
    /// neither reads nor depends on the machine it runs on.</summary>
    internal DevToolHostManifestPaths? HostManifestPaths { get; init; }

    public Task<DevToolActionResult> CreateCatalogFromMachineAsync(CancellationToken ct = default) =>
        _catalogOnly?.CreateCatalogFromMachineAsync(ct) ?? CreateSeededCatalogAsync(ct);

    private Task<DevToolActionResult> CreateSeededCatalogAsync(CancellationToken ct)
    {
        DevToolCatalogSeedResult? seed = null;

        return EditCatalogAsync(
            async paths =>
            {
                // Checked before the manifests are read, so a refusal costs no
                // reads; the write below checks again under the lock.
                if (DevToolConfiguration.CatalogExists(paths))
                {
                    throw new InvalidOperationException($"A tool catalog already exists at {paths.CatalogPath}.");
                }

                var manifests = HostManifestPaths
                    ?? (_claudeDesktopConfigPaths is { } desktop
                        ? DevToolHostManifestPaths.ForCurrentUser() with { ClaudeDesktopConfigCandidates = desktop }
                        : DevToolHostManifestPaths.ForCurrentUser());

                seed = await DevToolCatalogSeed.ReadAsync(manifests, ct).ConfigureAwait(false);
                await DevToolConfiguration.CreateCatalogAsync(paths, seed.Catalog, ct).ConfigureAwait(false);
                _loadedStamp = DevToolConfiguration.StampOf(paths.CatalogPath);
            },
            paths => seed!.Describe(paths.CatalogPath));
    }

    public Task<DevToolActionResult> AddAsync(DevToolDraft draft, CancellationToken ct = default) =>
        _catalogOnly?.AddAsync(draft, ct) ?? EditCatalogAsync(
            async paths =>
            {
                await DevToolConfiguration.AddToCatalogAsync(paths, draft, _loadedStamp, ct).ConfigureAwait(false);
                _loadedStamp = DevToolConfiguration.StampOf(paths.CatalogPath);
            },
            _ => $"{draft.Id} was added to the catalog.");

    public Task<DevToolActionResult> RemoveAsync(string key, CancellationToken ct = default) =>
        _catalogOnly?.RemoveAsync(key, ct) ?? EditCatalogAsync(
            async paths =>
            {
                await DevToolConfiguration.RemoveFromCatalogAsync(paths, key, _loadedStamp, ct).ConfigureAwait(false);
                _loadedStamp = DevToolConfiguration.StampOf(paths.CatalogPath);

                // The per-PC override outlives the catalog entry unless it goes
                // with it, and the same tool added again would then arrive
                // already disabled by a decision nobody remembers making.
                await DevToolConfiguration.RemoveEnabledOverrideAsync(paths, key, ct).ConfigureAwait(false);
            },
            _ => $"{DevToolConfiguration.ParseKey(key).IdValue} was removed from the catalog.");

    public Task<DevToolActionResult> ImportAsync(string json, CancellationToken ct = default) =>
        _catalogOnly?.ImportAsync(json, ct) ?? EditCatalogAsync(
            async paths =>
            {
                await DevToolConfiguration.ImportCatalogAsync(paths, json, _loadedStamp, ct).ConfigureAwait(false);
                _loadedStamp = DevToolConfiguration.StampOf(paths.CatalogPath);
            },
            paths => $"The catalog at {paths.CatalogPath} was replaced. The previous one is beside it as .bak.");

    public async Task<DevToolActionResult> RemoveCachedVersionAsync(string key, string version, CancellationToken ct = default)
    {
        if (_catalogOnly is not null)
        {
            return await _catalogOnly.RemoveCachedVersionAsync(key, version, ct).ConfigureAwait(false);
        }

        var log = new CommandLog(_runner);
        var result = await RemoveCachedVersionCoreAsync(key, version, log, ct).ConfigureAwait(false);

        return result with { Commands = log.Commands };
    }

    private async Task<DevToolActionResult> RemoveCachedVersionCoreAsync(string key, string version, CommandLog log, CancellationToken ct)
    {
        if (DevToolConfiguration.KindOf(key) is not DevToolKind.Plugin)
        {
            return DevToolActionResult.Failed("Only a plugin has a cache to clear.");
        }

        // The version arrives from a row that read it off a folder name, but the
        // port cannot know that: anything with a separator in it would name a
        // folder outside the plugin's own, and the delete below is recursive.
        if (!DevToolCache.IsPlainFolderName(version))
        {
            return DevToolActionResult.Failed($"'{version}' is not a cached version.");
        }

        var configPaths = ConfigurationPaths;
        if (!DevToolConfiguration.CatalogExists(configPaths))
        {
            return DevToolActionResult.Failed($"Tool catalog was not found at {configPaths.CatalogPath}.");
        }

        var root = (await DevToolConfiguration.ReadAsync(configPaths, ct).ConfigureAwait(false)).Root;
        if (FindToolNode(root, key) is not { } plugin)
        {
            return DevToolActionResult.Failed("That tool is no longer in the config.");
        }

        var name = GetRequiredString(plugin, "name");
        if (ClaudePluginIdFor(plugin, name, DevToolConfiguration.DefaultMarketplaceName(root)) is not { } pluginId)
        {
            return DevToolActionResult.Failed(NoMarketplace);
        }

        if (DevToolCache.PluginDirectory(ClaudeCacheRoot, pluginId) is not { } pluginDirectory)
        {
            return DevToolActionResult.Failed($"{pluginId} does not name a cache folder.");
        }

        var directory = Path.Combine(pluginDirectory, version);
        if (!Directory.Exists(directory))
        {
            return DevToolActionResult.Failed($"{pluginId} {version} is not in Claude's plugin cache.");
        }

        // Asked again rather than trusted from the row. The row's "in use" is as
        // old as the last check, and an install made since — a project scope
        // registered in another window — is exactly the one a stale answer would
        // delete out from under.
        if (await ResolveClaudeCliAsync(log, ct).ConfigureAwait(false) is not { } claudeCli)
        {
            return DevToolActionResult.Failed(ClaudeCliMissing);
        }

        var listing = await GetInstalledClaudePluginsAsync(claudeCli, log, ct).ConfigureAwait(false);
        if (!listing.Known)
        {
            return DevToolActionResult.Failed(ClaudeListingUnreadable);
        }

        var installs = listing.InstallPaths.GetValueOrDefault(DevToolCache.NormalizePath(directory));
        if (installs > 0)
        {
            return DevToolActionResult.Failed(
                $"{pluginId} {version} is still in use by {Installs(installs)}. Update those installs first; deleting the folder would break them.");
        }

        try
        {
            Directory.Delete(directory, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            if (_logger is not null) CachedPluginVersionNotDeleted(_logger, ex, directory);
            return DevToolActionResult.Failed($"{pluginId} {version} could not be removed from the cache: {ex.Message}");
        }

        return DevToolActionResult.Ok($"Removed {pluginId} {version} from Claude's plugin cache.");
    }

    public async Task<DevToolActionResult> RemoveStaleCacheAsync(CancellationToken ct = default)
    {
        if (_catalogOnly is not null)
        {
            return await _catalogOnly.RemoveStaleCacheAsync(ct).ConfigureAwait(false);
        }

        var log = new CommandLog(_runner);
        var result = await RemoveStaleCacheCoreAsync(log, ct).ConfigureAwait(false);

        return result with { Commands = log.Commands };
    }

    /// <summary>
    /// The whole cache walked — every marketplace, every plugin, every version —
    /// and every version folder no install points at deleted.
    ///
    /// <para>Not driven by the catalog, deliberately. The cache on a machine that
    /// has been through a marketplace rename holds a whole tree under the old
    /// marketplace's name that no row will ever describe, and those folders are
    /// the ones nothing else can reach.</para>
    /// </summary>
    private async Task<DevToolActionResult> RemoveStaleCacheCoreAsync(CommandLog log, CancellationToken ct)
    {
        var cacheRoot = ClaudeCacheRoot;
        if (!Directory.Exists(cacheRoot))
        {
            return DevToolActionResult.Ok("Claude's plugin cache is empty.");
        }

        if (await ResolveClaudeCliAsync(log, ct).ConfigureAwait(false) is not { } claudeCli)
        {
            return DevToolActionResult.Failed(ClaudeCliMissing);
        }

        var listing = await GetInstalledClaudePluginsAsync(claudeCli, log, ct).ConfigureAwait(false);
        if (!listing.Known)
        {
            // Refused, not read as "no install anywhere": with an empty map every
            // folder in the cache is stale, and the walk below would delete the
            // versions every install points at along with the rest.
            return DevToolActionResult.Failed(ClaudeListingUnreadable);
        }

        var removed = 0;
        var failed = new List<string>();

        try
        {
            foreach (var marketplace in Directory.EnumerateDirectories(cacheRoot))
            {
                foreach (var plugin in Directory.EnumerateDirectories(marketplace))
                {
                    foreach (var cached in DevToolCache.Describe(Directory.EnumerateDirectories(plugin), listing.InstallPaths))
                    {
                        ct.ThrowIfCancellationRequested();

                        if (cached.InUse)
                        {
                            continue;
                        }

                        try
                        {
                            Directory.Delete(cached.Path, recursive: true);
                            removed++;
                        }
                        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                        {
                            if (_logger is not null) CachedPluginVersionNotDeleted(_logger, ex, cached.Path);
                            failed.Add($"{Path.GetFileName(plugin)}@{Path.GetFileName(marketplace)} {cached.Version}");
                        }
                    }
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            if (_logger is not null) PluginCacheNotWalked(_logger, ex, cacheRoot);
            return DevToolActionResult.Failed($"Claude's plugin cache could not be read: {ex.Message}");
        }

        var summary = removed switch
        {
            0 => "Nothing in Claude's plugin cache was stale.",
            1 => "Removed 1 stale version from Claude's plugin cache.",
            _ => $"Removed {removed} stale versions from Claude's plugin cache."
        };

        return failed.Count == 0
            ? DevToolActionResult.Ok(summary)
            : DevToolActionResult.Failed($"{summary} Could not remove: {string.Join(", ", failed)}.");
    }

    private static string Installs(int count) => count == 1 ? "1 install" : $"{count} installs";

    /// <summary>
    /// The four catalog edits share one shape: delegate to the shared writer, and
    /// turn everything it can refuse into a message the pane can put on its status
    /// line.
    ///
    /// <para>Nothing here is allowed to throw at the pane. <c>.tools</c> is a
    /// folder on somebody's disk — read-only, OneDrive-synced, open in an editor —
    /// so a failed write is an ordinary outcome, and a pane that fell over on one
    /// would take the tools surface down with it.</para>
    /// </summary>
    private async Task<DevToolActionResult> EditCatalogAsync(
        Func<DevToolConfigurationPaths, Task> edit,
        Func<DevToolConfigurationPaths, string> describe)
    {
        var paths = ConfigurationPaths;

        try
        {
            await edit(paths).ConfigureAwait(false);
            return DevToolActionResult.Ok(describe(paths));
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or IOException or UnauthorizedAccessException or JsonException)
        {
            if (_logger is not null) ToolCatalogEditFailed(_logger, ex);
            return DevToolActionResult.Failed(ex.Message);
        }
    }

    /// <summary>One action, and every command it ran. The log is attached here
    /// rather than at each return inside <see cref="ApplyCoreAsync" />, because
    /// the exits that most need it are the ones that leave early: a refusal
    /// carries the output explaining it, and the catch below would otherwise
    /// report an exception message with nothing behind it.</summary>
    private async Task<DevToolActionResult> ApplyAsync(string key, bool? enabled, CancellationToken ct)
    {
        var log = new CommandLog(_runner);
        var result = await ApplyCoreAsync(key, enabled, log, ct).ConfigureAwait(false);

        return result with { Commands = log.Commands };
    }

    private async Task<DevToolActionResult> ApplyCoreAsync(string key, bool? enabled, CommandLog log, CancellationToken ct)
    {
        var configPaths = ConfigurationPaths;
        if (!DevToolConfiguration.CatalogExists(configPaths))
        {
            return DevToolActionResult.Failed($"Tool catalog was not found at {configPaths.CatalogPath}.");
        }

        var config = await DevToolConfiguration.ReadAsync(configPaths, ct).ConfigureAwait(false);
        var root = config.Root;
        var kind = DevToolConfiguration.KindOf(key);
        var node = FindToolNode(root, key);
        if (node is null)
        {
            return DevToolActionResult.Failed("That tool is no longer in the config.");
        }

        if (kind is DevToolKind.Marketplace)
        {
            // A marketplace has no enabled flag to override. It is where Claude
            // plugins come from, not a tool this machine opts into, so the pane
            // offers it add and update and nothing else.
            if (enabled is not null)
            {
                return DevToolActionResult.Failed("A marketplace is not enabled or disabled; remove it from the catalog instead.");
            }

            try
            {
                return await ApplyMarketplaceAsync(node, log, ct).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                if (_logger is not null) MarketplaceActionFailed(_logger, ex, key);
                return DevToolActionResult.Failed($"{GetString(node, "name")} could not be changed: {ex.Message}");
            }
        }

        if (enabled is not null)
        {
            await DevToolConfiguration.WriteEnabledOverrideAsync(configPaths, key, enabled.Value, ct).ConfigureAwait(false);
            root = (await DevToolConfiguration.ReadAsync(configPaths, ct).ConfigureAwait(false)).Root;
            node = FindToolNode(root, key) ?? throw new InvalidOperationException("That tool is no longer in the config.");
        }

        try
        {
            // Spelled out per kind rather than as the two-way ternary this
            // replaced, whose else was "MCP server": an app: key was not rejected
            // by it, it was run as an MCP server against an entry that has no
            // packageId — an "is missing 'packageId'" on a row about Visual Studio
            // Code.
            return kind switch
            {
                DevToolKind.Plugin => await ApplyPluginAsync(node, DevToolConfiguration.DefaultMarketplaceName(root), log, ct).ConfigureAwait(false),
                DevToolKind.McpServer => await ApplyMcpServerAsync(node, log, ct).ConfigureAwait(false),
                DevToolKind.Application => await ApplyApplicationAsync(node, log, ct).ConfigureAwait(false),
                DevToolKind.CliTool => await ApplyCliToolAsync(root, key, log, ct).ConfigureAwait(false),
                DevToolKind.Marketplace => throw new InvalidOperationException("A marketplace is handled above.")
            };
        }
        catch (Exception ex)
        {
            if (_logger is not null) ToolActionFailed(_logger, ex, key);
            return DevToolActionResult.Failed($"{ToolDisplayName(node)} could not be changed: {ex.Message}");
        }
    }

    private DevToolConfigurationPaths ConfigurationPaths
    {
        get
        {
            if (PcConfigPath is { Length: > 0 } pcConfigPath)
            {
                return new DevToolConfigurationPaths(Environment.ExpandEnvironmentVariables(_configPath), pcConfigPath);
            }

            var paths = DevToolConfigurationPaths.FromCatalogPath(_configPath, Pc);

            // The compatibility read: a folder still named after the machine is
            // adopted under its id the first time it is asked for.
            return DevToolConfiguration.AdoptLegacyPcFolder(paths);
        }
    }

    /// <summary>
    /// One row's Update, applied to every host the entry targets, Copilot first as the PowerShell
    /// script it mirrors does, with both outcomes reported. A host the entry does not target
    /// contributes nothing, not even a skipped line.
    /// </summary>
    private async Task<DevToolActionResult> ApplyPluginAsync(JsonNode plugin, string? defaultMarketplace, CommandLog log, CancellationToken ct)
    {
        var name = GetRequiredString(plugin, "name");
        var hosts = DevToolConfiguration.ParseHosts(plugin);
        var outcomes = new List<string>();
        var failed = false;

        if (hosts.HasFlag(DevToolHosts.Copilot))
        {
            var copilot = await ApplyCopilotPluginAsync(plugin, name, log, ct).ConfigureAwait(false);
            outcomes.Add($"Copilot: {copilot.Message}");
            failed |= !copilot.Succeeded;
        }

        if (hosts.HasFlag(DevToolHosts.Claude))
        {
            var claude = await ApplyClaudePluginAsync(plugin, name, defaultMarketplace, log, ct).ConfigureAwait(false);
            outcomes.Add($"Claude: {claude.Message}");
            failed |= !claude.Succeeded;
        }

        if (outcomes.Count == 0)
        {
            return DevToolActionResult.Failed($"{name} targets no host, so there was nothing to do.");
        }

        var message = $"{name} — {string.Join(" ", outcomes)}";

        return failed ? DevToolActionResult.Failed(message) : DevToolActionResult.Ok(message);
    }

    private async Task<DevToolActionResult> ApplyCopilotPluginAsync(JsonNode plugin, string name, CommandLog log, CancellationToken ct)
    {
        var kind = GetString(plugin, "kind");
        var enabled = DevToolConfiguration.EnabledHosts(plugin, DevToolConfiguration.ParseHosts(plugin)).HasFlag(DevToolHosts.Copilot);

        if (IsCopilotOnlyKind(kind))
        {
            var status = enabled
                ? await RefreshRepositorySourceAsync(plugin, log, ct).ConfigureAwait(false)
                : "disabled in config";
            return DevToolActionResult.Ok($"{status}.");
        }

        if (await ResolveCopilotCliAsync(log, ct).ConfigureAwait(false) is not { } cli)
        {
            return enabled ? DevToolActionResult.Failed(CopilotCliMissing) : DevToolActionResult.Ok("not on this PC.");
        }

        var installed = await GetInstalledPluginsAsync(cli, log, ct).ConfigureAwait(false);
        var isInstalled = installed.ContainsKey(name);

        if (!enabled)
        {
            if (!isInstalled)
            {
                return DevToolActionResult.Ok("already disabled.");
            }

            // Copilot uninstalls by bare name, so another source's plugin of the same name would go instead.
            if (!DevToolOutput.IsCopilotPluginFrom(await ReadCopilotConfigAsync(ct).ConfigureAwait(false), name, GetString(plugin, "source")))
            {
                return DevToolActionResult.Ok("left in Copilot, which did not get it from this list's source.");
            }

            var uninstall = await RunAsync(cli.Command, [.. cli.Prefix, "plugin", "uninstall", name], log, ct).ConfigureAwait(false);
            return uninstall.ExitCode == 0
                ? DevToolActionResult.Ok("disabled.")
                : DevToolActionResult.Failed(log.Failure(name, uninstall));
        }

        var args = isInstalled ? new[] { "plugin", "update", name } : ["plugin", "install", GetRequiredString(plugin, "source")];
        var result = await RunAsync(cli.Command, [.. cli.Prefix, .. args], log, ct).ConfigureAwait(false);
        return result.ExitCode == 0
            ? DevToolActionResult.Ok(isInstalled ? "updated." : "installed.")
            : DevToolActionResult.Failed(log.Failure(name, result));
    }

    /// <summary>
    /// The Claude half of one plugin row.
    ///
    /// <para>An update that finds the plugin switched off in Claude enables it
    /// afterwards. Claude keeps its own on/off switch beside the install, and a
    /// plugin the catalog says this machine wants that stays switched off is an
    /// update nobody can see the result of.</para>
    /// </summary>
    private async Task<DevToolActionResult> ApplyClaudePluginAsync(JsonNode plugin, string name, string? defaultMarketplace, CommandLog log, CancellationToken ct)
    {
        var kind = GetString(plugin, "kind");
        if (IsCopilotOnlyKind(kind))
        {
            return DevToolActionResult.Ok($"skipped, '{kind}' is a Copilot-only mechanism.");
        }

        var enabled = DevToolConfiguration.EnabledHosts(plugin, DevToolConfiguration.ParseHosts(plugin)).HasFlag(DevToolHosts.Claude);
        if (await ResolveClaudeCliAsync(log, ct).ConfigureAwait(false) is not { } cli)
        {
            return enabled ? DevToolActionResult.Failed(ClaudeCliMissing) : DevToolActionResult.Ok("not on this PC.");
        }

        if (ClaudePluginIdFor(plugin, name, defaultMarketplace) is not { } pluginId)
        {
            return DevToolActionResult.Failed(NoMarketplace);
        }

        var installed = (await GetInstalledClaudePluginsAsync(cli, log, ct).ConfigureAwait(false)).Plugins;
        var state = installed.GetValueOrDefault(pluginId);

        if (!enabled)
        {
            if (state is null)
            {
                return DevToolActionResult.Ok("already absent.");
            }

            if (!state.UserScope)
            {
                return DevToolActionResult.Ok($"{pluginId} left in the project that installed it.");
            }

            var uninstall = await RunAsync(cli, ["plugin", "uninstall", pluginId, "--scope", "user"], log, ct).ConfigureAwait(false);
            return uninstall.ExitCode == 0
                ? DevToolActionResult.Ok($"{pluginId} uninstalled.")
                : DevToolActionResult.Failed(log.Failure(pluginId, uninstall));
        }

        // The marketplace before either install or update. Claude installs out of
        // its own clone of one, so an update against a clone nobody pulled runs,
        // exits 0 and changes nothing — which is how a row came to offer the same
        // update forever. Failing here rather than reporting success names the one
        // reason the press could not have worked.
        var marketplace = ClaudeMarketplaceOf(pluginId);
        var pull = await RunAsync(DevToolCommands.ClaudeMarketplaceUpdate(cli, marketplace), log, ct).ConfigureAwait(false);
        if (pull.ExitCode != 0)
        {
            return DevToolActionResult.Failed(
                $"the {marketplace} marketplace could not be refreshed, so {pluginId} can only reach what Claude already has. {log.Failure(marketplace, pull)}");
        }

        if (state is null)
        {
            var install = await RunAsync(cli, ["plugin", "install", pluginId, "--scope", "user"], log, ct).ConfigureAwait(false);
            return install.ExitCode == 0
                ? DevToolActionResult.Ok($"{pluginId} installed.")
                : DevToolActionResult.Failed(log.Failure(pluginId, install));
        }

        var update = await RunAsync(cli, ["plugin", "update", pluginId], log, ct).ConfigureAwait(false);
        if (update.ExitCode != 0)
        {
            return DevToolActionResult.Failed(log.Failure(pluginId, update));
        }

        if (state.Enabled)
        {
            return DevToolActionResult.Ok($"{pluginId} updated.");
        }

        var enable = await RunAsync(cli, ["plugin", "enable", pluginId], log, ct).ConfigureAwait(false);
        return enable.ExitCode == 0
            ? DevToolActionResult.Ok($"{pluginId} updated and enabled.")
            : DevToolActionResult.Failed(log.Failure(pluginId, enable));
    }

    /// <summary>
    /// One marketplace row's Add or Update.
    ///
    /// <para>Add takes the source and update takes the name, which is the CLI's
    /// own asymmetry: adding is "fetch this repository", updating is "refresh the
    /// one you already know by that name". Which of the two applies is decided by
    /// asking Claude what it already has rather than by what the catalog hopes.</para>
    /// </summary>
    /// <remarks>Rule: .devbook/domain/dev-pc-management/requirements.md#requirement-a-moved-marketplace-is-followed-with-its-plugins</remarks>
    private async Task<DevToolActionResult> ApplyMarketplaceAsync(JsonNode marketplace, CommandLog log, CancellationToken ct)
    {
        var name = GetRequiredString(marketplace, "name");

        if (await ResolveClaudeCliAsync(log, ct).ConfigureAwait(false) is not { } cli)
        {
            return DevToolActionResult.Failed(ClaudeCliMissing);
        }

        var known = await GetClaudeMarketplacesAsync(cli, log, ct).ConfigureAwait(false);
        var source = GetString(marketplace, "source");
        var isKnown = known.TryGetValue(name, out var registered);
        var moved = DevToolOutput.IsMarketplaceMoved(registered, source);
        if (moved && await RemoveMovedMarketplaceAsync(cli, name, source, log, ct).ConfigureAwait(false) is { } refused)
        {
            return refused;
        }

        if (isKnown && !moved)
        {
            var update = await RunAsync(cli, ["plugin", "marketplace", "update", name], log, ct).ConfigureAwait(false);
            if (update.ExitCode != 0)
            {
                return DevToolActionResult.Failed(log.Failure(name, update));
            }
        }
        else
        {
            var add = await RunAsync(cli, ["plugin", "marketplace", "add", GetRequiredString(marketplace, "source")], log, ct).ConfigureAwait(false);
            if (add.ExitCode != 0)
            {
                return DevToolActionResult.Failed(log.Failure(name, add));
            }
        }

        if (File.Exists(UnfinishedMovePath(name)))
        {
            return await RestoreMovedPluginsAsync(cli, name, log, ct).ConfigureAwait(false);
        }

        return DevToolActionResult.Ok(isKnown ? $"The {name} marketplace was refreshed." : $"The {name} marketplace was added.");
    }

    /// <summary>One plugin a moved marketplace had, in the file format <c>update-herdrplugins.ps1</c> writes too.</summary>
    private sealed record MovedPlugin(string Id, bool? Enabled);

    /// <summary>The plugins still to bring back after a move. Claude forgets them once the marketplace is
    /// removed, so the file stays until all are back.</summary>
    private string UnfinishedMovePath(string marketplace) => Path.Combine(ClaudeFolder, "plugins", $"moved-{marketplace}.json");

    /// <summary>Takes a moved marketplace out of Claude, its plugins written down first; what stopped it, with
    /// the marketplace still in place, or <see langword="null"/>.</summary>
    private async Task<DevToolActionResult?> RemoveMovedMarketplaceAsync(string cli, string name, string source, CommandLog log, CancellationToken ct)
    {
        // Removing a marketplace uninstalls its plugins, so the new source has to be within reach first.
        var reach = await RunAsync(DevToolCommands.GitRemoteHead(source), log, ct).ConfigureAwait(false);
        if (reach.ExitCode != 0)
        {
            return DevToolActionResult.Failed($"The {name} marketplace was left as it is. {log.Failure(source, reach)}");
        }

        var installs = await GetInstalledClaudePluginsAsync(cli, log, ct).ConfigureAwait(false);
        if (!installs.Known)
        {
            return DevToolActionResult.Failed($"The {name} marketplace was left as it is, because Claude's plugin listing could not be read; see the command log.");
        }

        // What an earlier run wrote down goes first: a plugin it brought back may still have to be switched off.
        var plugins = (await ReadMovedPluginsAsync(name, ct).ConfigureAwait(false))
            .Concat(installs.UserPlugins
                .Where(plugin => ClaudeMarketplaceOf(plugin.Key).Equals(name, StringComparison.OrdinalIgnoreCase))
                .Select(plugin => new MovedPlugin(plugin.Key, plugin.Value)))
            .DistinctBy(plugin => plugin.Id, StringComparer.OrdinalIgnoreCase);
        var path = UnfinishedMovePath(name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        // Written beside its place and moved there, so a write that is stopped never leaves half a file.
        await File.WriteAllTextAsync($"{path}.new", JsonSerializer.Serialize(plugins, JsonSerializerOptions.Web), ct).ConfigureAwait(false);
        File.Move($"{path}.new", path, overwrite: true);

        var remove = await RunAsync(cli, ["plugin", "marketplace", "remove", name], log, ct).ConfigureAwait(false);
        if (remove.ExitCode != 0)
        {
            return DevToolActionResult.Failed(log.Failure(name, remove));
        }

        RemoveOldCopies(name);
        return null;
    }

    /// <summary>Claude would install a copy it still has of the same version, which is the old source's. Copies
    /// a program uses stay whole.</summary>
    private void RemoveOldCopies(string marketplace)
    {
        var copies = Path.Combine(DevToolCache.CacheRoot(ClaudeFolder), marketplace);
        if (!Directory.Exists(copies))
        {
            return;
        }

        try
        {
            var aside = $"{copies}.stale-{Guid.NewGuid().ToString("N")[..8]}";
            Directory.Move(copies, aside);
            Directory.Delete(aside, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            if (_logger is not null) OldCopiesNotRemoved(_logger, ex, marketplace);
        }
    }

    /// <summary>Installs what a move took away and switches off again what was off.</summary>
    private async Task<DevToolActionResult> RestoreMovedPluginsAsync(string cli, string name, CommandLog log, CancellationToken ct)
    {
        var installs = await GetInstalledClaudePluginsAsync(cli, log, ct).ConfigureAwait(false);
        if (!installs.Known)
        {
            return DevToolActionResult.Failed($"The plugins of {name} are not back yet, because Claude's plugin listing could not be read; see the command log.");
        }

        var failures = new List<string>();
        foreach (var plugin in await ReadMovedPluginsAsync(name, ct).ConfigureAwait(false))
        {
            var installed = installs.UserPlugins.TryGetValue(plugin.Id, out var isOn);
            if (!installed)
            {
                var install = await RunAsync(cli, ["plugin", "install", plugin.Id, "--scope", "user"], log, ct).ConfigureAwait(false);
                if (install.ExitCode != 0)
                {
                    failures.Add(log.Failure(plugin.Id, install));
                    continue;
                }
            }

            // Claude refuses to switch off a plugin that is off, which an earlier run may have left it.
            if (plugin.Enabled is false && (!installed || isOn))
            {
                var disable = await RunAsync(cli, ["plugin", "disable", plugin.Id], log, ct).ConfigureAwait(false);
                if (disable.ExitCode != 0)
                {
                    failures.Add(log.Failure(plugin.Id, disable));
                }
            }
        }

        if (failures.Count > 0)
        {
            return DevToolActionResult.Failed($"The {name} marketplace moved, but not all its plugins are back. {string.Join(" ", failures)} Update it again, or delete {UnfinishedMovePath(name)} to leave those plugins out.");
        }

        File.Delete(UnfinishedMovePath(name));
        return DevToolActionResult.Ok($"The {name} marketplace was added from its new source, with its plugins.");
    }

    private async Task<IReadOnlyList<MovedPlugin>> ReadMovedPluginsAsync(string marketplace, CancellationToken ct)
    {
        var path = UnfinishedMovePath(marketplace);
        return File.Exists(path)
            ? JsonSerializer.Deserialize<MovedPlugin[]>(await File.ReadAllTextAsync(path, ct).ConfigureAwait(false), JsonSerializerOptions.Web) ?? []
            : [];
    }

    /// <summary>
    /// One MCP server row's action: the shared .NET tool, then Claude's registration of it, which
    /// points at the tool. A command server has no .NET tool half, and an unrecognised mechanism
    /// runs neither half.
    /// </summary>
    private async Task<DevToolActionResult> ApplyMcpServerAsync(JsonNode server, CommandLog log, CancellationToken ct)
    {
        var declared = DevToolConfiguration.ReadMcpServer(server)
            ?? throw new InvalidOperationException("The tool config entry has no 'packageId', 'name' or 'command' to address it by.");
        var enabled = declared.Enabled;
        var outcomes = new List<string>();
        var failed = false;

        if (declared.Mechanism is DevToolMcpMechanism.DotNetTool)
        {
            var tool = await ApplyDotNetToolAsync(declared, enabled, log, ct).ConfigureAwait(false);
            outcomes.Add($".NET tool: {tool.Message}");
            failed |= !tool.Succeeded;
        }
        else if (!declared.MechanismRecognised)
        {
            outcomes.Add($"nothing was run: \"{declared.DeclaredMechanism}\" is not a mechanism this build knows.");
        }
        else if (declared.Mechanism is DevToolMcpMechanism.Command)
        {
            outcomes.Add("nothing to install: this server is registered by the command it declares.");
        }
        else if (declared.Mechanism is DevToolMcpMechanism.Http)
        {
            // Same shape, different reason. There is nothing to install because
            // the server is reached rather than started — and unlike the manual
            // arm below, the registration half underneath this very much does
            // run for it.
            outcomes.Add("nothing to install: this server is reached at the URL it declares.");
        }
        else
        {
            // Which leaves Manual, and it gets its own sentence rather than the
            // one above. Keying this off MechanismRecognised told an entry that
            // says "mechanism": "manual" out loud — recognised, so it falls past
            // the typo branch — that it "is registered by the command it
            // declares", which is a claim about a command such an entry declares
            // nowhere. The wording is MechanismStatus's, so the status the row
            // shows and the sentence the action reports cannot describe the same
            // entry two different ways.
            outcomes.Add("nothing was run: nothing here installs or registers this server.");
        }

        var hosts = declared.Hosts;
        var registration = declared.Mechanism is DevToolMcpMechanism.Manual
            ? null
            : DevToolConfiguration.McpRegistrationSection(server);

        if (hosts.HasFlag(DevToolHosts.Claude) && registration is { } claude)
        {
            var claudeResult = await ApplyClaudeMcpRegistrationAsync(server, claude, enabled && declared.EnabledHosts.HasFlag(DevToolHosts.Claude), log, ct).ConfigureAwait(false);
            outcomes.Add($"Claude: {claudeResult.Message}");
            failed |= !claudeResult.Succeeded;
        }

        // The desktop app after the CLI, and separately from it. The two keep
        // their own server lists in their own places, and a registration made
        // through one is invisible to the other.
        if (hosts.HasFlag(DevToolHosts.ClaudeDesktop) && declared.Mechanism is not DevToolMcpMechanism.Manual)
        {
            var desktop = await ApplyClaudeDesktopRegistrationAsync(server, enabled && declared.EnabledHosts.HasFlag(DevToolHosts.ClaudeDesktop), log, ct).ConfigureAwait(false);
            outcomes.Add($"Claude Desktop: {desktop.Message}");
            failed |= !desktop.Succeeded;
        }

        // Named by whichever identity the entry actually has, rather than by a
        // package id that a command-registered server does not carry: a message
        // that opened with " — " told the operator nothing about which row it was
        // reporting on.
        var message = $"{declared.Id} — {string.Join(" ", outcomes)}";

        return failed ? DevToolActionResult.Failed(message) : DevToolActionResult.Ok(message);
    }

    /// <summary>
    /// The shared .NET tool half of one MCP server row: installed when wanted and absent, updated
    /// when wanted and there, uninstalled when not wanted. Refuses anything but a
    /// <see cref="DevToolMcpMechanism.DotNetTool" />, so no blank package id reaches <c>dotnet tool</c>.
    /// </summary>
    private async Task<DevToolActionResult> ApplyDotNetToolAsync(DevToolMcpServer server, bool enabled, CommandLog log, CancellationToken ct)
    {
        if (server.Mechanism is not DevToolMcpMechanism.DotNetTool)
        {
            return DevToolActionResult.Ok("nothing to install: this server ships as no .NET tool.");
        }

        var packageId = server.PackageId;
        var (change, success) = await ChooseDotNetToolChangeAsync(packageId, enabled, log, ct).ConfigureAwait(false);
        if (change is null)
        {
            return DevToolActionResult.Ok(success);
        }

        var result = await RunAsync(change, log, ct).ConfigureAwait(false);

        return result.ExitCode == 0
            ? DevToolActionResult.Ok(success)
            : DevToolActionResult.Failed(log.Failure(packageId, result));
    }

    /// <summary>What brings one global .NET tool to what the list wants, and what to say once it has
    /// run; no command when it is unwanted and not there.</summary>
    private static async Task<(DevToolCommandSpec? Change, string Success)> ChooseDotNetToolChangeAsync(
        string packageId,
        bool enabled,
        CommandLog log,
        CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(packageId);

        var installed = await GetInstalledDotNetToolsAsync(log, ct).ConfigureAwait(false);

        return (enabled, installed.ContainsKey(packageId)) switch
        {
            (true, true) => (new("dotnet", ["tool", "update", "--global", packageId]), "updated."),
            (true, false) => (new("dotnet", ["tool", "install", "--global", packageId]), "installed."),
            (false, true) => (new("dotnet", ["tool", "uninstall", "--global", packageId]), "disabled."),
            (false, false) => (null, "already absent.")
        };
    }

    /// <summary>One command-line tool brought to what the list wants, by the first form its entry names,
    /// in the order the listing looks it up.</summary>
    /// <remarks>Rule: .devbook/domain/dev-pc-management/requirements.md#requirement-a-command-line-tool-is-installed-the-way-its-row-names</remarks>
    private static async Task<DevToolActionResult> ApplyCliToolAsync(JsonNode root, string key, CommandLog log, CancellationToken ct)
    {
        if (DevToolConfiguration.ReadCliTools(root).FirstOrDefault(tool => tool.Key.Equals(key, StringComparison.OrdinalIgnoreCase)) is not { } tool)
        {
            return DevToolActionResult.Failed("That command-line tool entry has no name.");
        }

        return tool switch
        {
            { NpmPackage: { } package } => await ApplyNpmToolAsync(tool, package, log, ct).ConfigureAwait(false),
            { DotNetTool: { } packageId } => await ApplyDotNetCliToolAsync(tool, packageId, log, ct).ConfigureAwait(false),
            { Command: { } command } => await ApplyCommandToolAsync(tool, command, log, ct).ConfigureAwait(false),
            _ => DevToolActionResult.Failed($"{tool.Name} names no npmPackage, dotnetTool or command, so there is nothing to run.")
        };
    }

    private static async Task<DevToolActionResult> ApplyNpmToolAsync(DevToolCliTool tool, string package, CommandLog log, CancellationToken ct)
    {
        if (tool.Enabled)
        {
            return await RunCliChangeAsync(tool, DevToolCommands.NpmInstall(package), "installed at its newest version.", log, ct).ConfigureAwait(false);
        }

        // An npm that does not answer has not said the package is absent, so the uninstall still runs.
        var list = await RunAsync(DevToolCommands.NpmGlobalList(), log, ct).ConfigureAwait(false);

        return DevToolOutput.ParseNpmGlobalList(list.Output) is { } installed && !installed.ContainsKey(package)
            ? DevToolActionResult.Ok($"{tool.Name}: already absent.")
            : await RunCliChangeAsync(tool, DevToolCommands.NpmUninstall(package), "removed.", log, ct).ConfigureAwait(false);
    }

    private static async Task<DevToolActionResult> ApplyDotNetCliToolAsync(DevToolCliTool tool, string packageId, CommandLog log, CancellationToken ct)
    {
        var (change, success) = await ChooseDotNetToolChangeAsync(packageId, tool.Enabled, log, ct).ConfigureAwait(false);

        return change is null
            ? DevToolActionResult.Ok($"{tool.Name}: {success}")
            : await RunCliChangeAsync(tool, change, tool.Enabled ? success : "removed.", log, ct).ConfigureAwait(false);
    }

    private static async Task<DevToolActionResult> ApplyCommandToolAsync(DevToolCliTool tool, string command, CommandLog log, CancellationToken ct)
    {
        if (!tool.Enabled)
        {
            return DevToolActionResult.Ok($"{tool.Name} is switched off here; nothing was removed. To take it off this PC, remove it by hand.");
        }

        var probe = await ProbeCliCommandAsync(command, log, ct).ConfigureAwait(false);

        return probe.ExitCode switch
        {
            CommandTimedOut => DevToolActionResult.Failed(log.Failure(tool.Name, probe)),
            CommandNotFound => await InstallCommandToolAsync(tool, command, log, ct).ConfigureAwait(false),
            _ when tool.UpdateArgs.Count == 0 => DevToolActionResult.Ok($"{tool.Name} is installed; the list names no way to update it."),
            _ => await RunCliChangeAsync(
                tool,
                new DevToolCommandSpec(Environment.ExpandEnvironmentVariables(command), tool.UpdateArgs),
                "updated.",
                log,
                ct).ConfigureAwait(false)
        };
    }

    /// <summary>Runs the entry's install script and asks again whether the command is there. A bare name
    /// still absent is no failure: this app reads PATH once, when it starts.</summary>
    /// <remarks>Rule: .devbook/domain/dev-pc-management/requirements.md#requirement-a-command-line-tool-counts-as-installed-only-when-it-is-there</remarks>
    private static async Task<DevToolActionResult> InstallCommandToolAsync(DevToolCliTool tool, string command, CommandLog log, CancellationToken ct)
    {
        if (tool.InstallScript is not { } script)
        {
            return DevToolActionResult.Failed($"{tool.Name} is not on this PC and the list names no installScript; install it by hand.");
        }

        if (DevToolCommands.InstallScript(script) is not { } install)
        {
            return DevToolActionResult.Failed($"{tool.Name} was not installed: its installScript is not an https address in plain ASCII.");
        }

        var installed = await RunCliChangeAsync(tool, install, "installed.", log, ct).ConfigureAwait(false);
        if (!installed.Succeeded || (await ProbeCliCommandAsync(command, log, ct).ConfigureAwait(false)).ExitCode is not CommandNotFound)
        {
            return installed;
        }

        var path = Environment.ExpandEnvironmentVariables(command);

        return Path.IsPathRooted(path)
            ? DevToolActionResult.Failed($"The install script of {tool.Name} ran, but the command is not at {path}.")
            : DevToolActionResult.Ok($"The install script of {tool.Name} ran. Restart Dev PCs to see it, as PATH is read at start.");
    }

    /// <summary>Runs what installs, updates or removes one command-line tool, with the time an install gets.</summary>
    private static async Task<DevToolActionResult> RunCliChangeAsync(DevToolCliTool tool, DevToolCommandSpec change, string success, CommandLog log, CancellationToken ct)
    {
        var result = await RunAsync(change, log, ct, InstallTimeout).ConfigureAwait(false);

        return result.ExitCode == 0
            ? DevToolActionResult.Ok($"{tool.Name}: {success}")
            : DevToolActionResult.Failed(DescribeInstallFailure(tool.Name, change, result, log));
    }

    /// <summary>
    /// The user-scope <c>claude mcp</c> registration for one server entry. A registration in another
    /// scope is reported and left alone; one whose command drifted is removed and re-added, as the
    /// CLI has no edit (local ADR 0093 §3).
    /// </summary>
    private async Task<DevToolActionResult> ApplyClaudeMcpRegistrationAsync(JsonNode server, JsonNode claude, bool enabled, CommandLog log, CancellationToken ct)
    {
        var name = ClaudeServerName(server, claude);
        if (string.IsNullOrWhiteSpace(name))
        {
            return DevToolActionResult.Failed("the entry has no Claude server name.");
        }

        var http = IsHttpRegistration(claude);

        // Before anything is run, and that ordering is the whole point. The log
        // masks at record time, so a secret it is told about afterwards is a
        // secret already written into a line the pane will render — and the very
        // first command of this method, `claude mcp get`, echoes back the
        // Headers: block of whatever is registered today.
        RedactRegistrationSecrets(claude, log);

        if (await ResolveClaudeCliAsync(log, ct).ConfigureAwait(false) is not { } cli)
        {
            return DevToolActionResult.Failed(ClaudeCliMissing);
        }

        var details = await GetClaudeMcpServerAsync(cli, name, log, ct).ConfigureAwait(false);

        if (details is not null && !details.IsUserScope)
        {
            return DevToolActionResult.Ok($"left alone, '{name}' is registered at {details.Scope} scope.");
        }

        if (!enabled)
        {
            if (details is null)
            {
                return DevToolActionResult.Ok($"'{name}' was already unregistered.");
            }

            var remove = await RunClaudeMcpAsync(cli, ["mcp", "remove", name, "--scope", "user"], log, ct).ConfigureAwait(false);
            return remove.ExitCode == 0
                ? DevToolActionResult.Ok($"'{name}' was unregistered.")
                : DevToolActionResult.Failed(log.Failure(name, remove));
        }

        // The transport read at the top of this method decides both what the
        // target is and which `claude mcp add` vector builds it. The two are
        // genuinely different command lines — the stdio one separates its flags
        // from the command with `--`, and putting one before a URL registers a
        // server that can never answer — so they are built apart rather than
        // patched into one.
        string target;
        IReadOnlyList<string> addArguments;

        if (http)
        {
            var resolved = RegisterableEndpoint(name, claude, log);
            if (resolved.Failure is { } failed)
            {
                return failed;
            }

            target = resolved.Url;
            addArguments = (resolved.HeadersHelper is { } headersHelper
                ? DevToolCommands.ClaudeMcpAddJsonHttp(cli, name, target, resolved.Headers, headersHelper)
                : DevToolCommands.ClaudeMcpAddHttp(cli, name, target, resolved.Headers)).LaunchArguments;
        }
        else
        {
            target = GetString(claude, "command");
            if (string.IsNullOrWhiteSpace(target))
            {
                return DevToolActionResult.Failed($"'{name}' has no claude.command to register.");
            }

            addArguments = ["mcp", "add", "--scope", "user", name, "--", target, .. ClaudeServerArgs(claude)];
        }

        // Against the target rather than against the command alone, and through
        // the abstraction: a URL that differs only by a trailing slash is the
        // same registration, and a stdio registration of an HTTP server is a
        // different one however its command reads.
        if (details is not null && !DevToolConfiguration.RegistrationDrifted(DeclaredTransport(claude), target, details))
        {
            return DevToolActionResult.Ok($"'{name}' was already registered.");
        }

        if (details is not null)
        {
            var remove = await RunClaudeMcpAsync(cli, ["mcp", "remove", name, "--scope", "user"], log, ct).ConfigureAwait(false);
            if (remove.ExitCode != 0)
            {
                return DevToolActionResult.Failed(log.Failure(name, remove));
            }
        }

        var add = await RunClaudeMcpAsync(cli, addArguments, log, ct).ConfigureAwait(false);
        return add.ExitCode == 0
            ? DevToolActionResult.Ok(details is null ? $"'{name}' was registered." : $"'{name}' was re-registered.")
            : DevToolActionResult.Failed(log.Failure(name, add));
    }

    /// <summary>
    /// Everything about one registration that is a credential, told to the log
    /// before the apply runs anything at all.
    /// </summary>
    /// <remarks>
    /// Every header value and the URL's query string count as credentials, as this cannot tell a key
    /// from a tag. Before the first command, since <see cref="CommandLog.Redact"/> masks at record time.
    /// A <c>${…}</c> placeholder is not masked; its expansion is, in <see cref="RegisterableEndpoint"/>.
    /// </remarks>
    private static void RedactRegistrationSecrets(JsonNode claude, CommandLog log)
    {
        var declaredUrl = GetString(claude, "url");
        var declaredValues = DevToolConfiguration.ReadHeaders(claude, "headers")
            .Select(header => header.Value)
            .Concat(QueryStringValues(declaredUrl))
            .ToArray();

        foreach (var value in declaredValues.Where(value => !value.Contains("${", StringComparison.Ordinal)))
        {
            log.Redact(value);
        }
    }

    /// <summary>What a URL carries after its <c>?</c>, value by value.
    ///
    /// <para>Split by hand rather than through <see cref="Uri"/>, because the
    /// string this is handed is routinely not a URL yet: it is the catalog's
    /// spelling, <c>${PORT:-5000}</c> and all, which no parser accepts.
    /// Nothing here needs it to be well formed — what is wanted is the text after
    /// each <c>=</c>, and a string with no <c>?</c> in it yields nothing.</para></summary>
    private static IEnumerable<string> QueryStringValues(string url)
    {
        var query = url.IndexOf('?', StringComparison.Ordinal);

        if (query < 0)
        {
            yield break;
        }

        foreach (var pair in url[(query + 1)..].Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var separator = pair.IndexOf('=', StringComparison.Ordinal);

            if (separator >= 0 && separator + 1 < pair.Length)
            {
                yield return pair[(separator + 1)..];
            }
        }
    }

    /// <summary>
    /// The URL and the headers one HTTP registration is made with, expanded for
    /// this machine — or the sentence that says why it cannot be.
    /// </summary>
    /// <remarks>
    /// Whatever the expansion produced is handed to the log to mask. An unresolved placeholder
    /// fails the row rather than registering a URL still carrying <c>${</c>.
    /// </remarks>
    private static (DevToolActionResult? Failure, string Url, IReadOnlyList<KeyValuePair<string, string>> Headers, string? HeadersHelper) RegisterableEndpoint(
        string name,
        JsonNode claude,
        CommandLog log)
    {
        var none = Array.Empty<KeyValuePair<string, string>>();

        var declaredUrl = GetString(claude, "url");
        var declaredHeaders = DevToolConfiguration.ReadHeaders(claude, "headers");

        var url = McpPlaceholders.Expand(declaredUrl);

        if (!url.Resolved)
        {
            return (DevToolActionResult.Failed($"'{name}' was not registered. {url.Problem}"), string.Empty, none, null);
        }

        if (string.IsNullOrWhiteSpace(url.Text))
        {
            return (DevToolActionResult.Failed($"'{name}' has no claude.url to register."), string.Empty, none, null);
        }

        // Whatever the query string expanded into is a credential on the same
        // terms the declared one was — ?token=${…} is the shape that reaches
        // here still spelled as a placeholder.
        foreach (var value in QueryStringValues(url.Text))
        {
            log.Redact(value);
        }

        var headers = new List<KeyValuePair<string, string>>(declaredHeaders.Count);
        foreach (var (header, value) in declaredHeaders)
        {
            var expanded = McpPlaceholders.Expand(value);

            if (!expanded.Resolved)
            {
                return (DevToolActionResult.Failed($"'{name}' was not registered. {expanded.Problem}"), string.Empty, none, null);
            }

            // The expansion, told to the log before the line that carries it is
            // recorded. The declared spelling was seeded at the top of the apply;
            // this is what that spelling turned into on this machine, which is
            // the string that actually goes onto the command line.
            log.Redact(expanded.Text);

            headers.Add(new KeyValuePair<string, string>(header, expanded.Text));
        }

        // A headers helper is a command, not a credential: it names a grant id at most, which
        // is a label. It is expanded like the rest and refused the same way when it cannot be.
        string? headersHelper = null;
        if (GetString(claude, DevToolConfiguration.HeadersHelperPropertyName) is { Length: > 0 } declaredHelper
            && !string.IsNullOrWhiteSpace(declaredHelper))
        {
            var helper = McpPlaceholders.Expand(declaredHelper.Trim());

            if (!helper.Resolved)
            {
                return (DevToolActionResult.Failed($"'{name}' was not registered. {helper.Problem}"), string.Empty, none, null);
            }

            headersHelper = helper.Text;
        }

        return (null, url.Text, headers, headersHelper);
    }

    /// <summary>
    /// Everything the automated providers know about this machine, read once per listing: two winget
    /// calls and one <c>code</c> call answer every row of their provider. Absent is a normal value; the
    /// status line says what could not be checked.
    /// </summary>
    private sealed record ApplicationInventory(
        bool WingetPresent,
        IReadOnlyDictionary<string, DevToolOutput.WingetPackage> WingetPackages,
        IReadOnlyDictionary<string, string> WingetUpgrades,
        IReadOnlyDictionary<string, string> WingetManifests,
        bool VsCodePresent,
        IReadOnlyDictionary<string, string> Extensions,
        IReadOnlyDictionary<string, string> ExtensionVersions,
        IReadOnlyDictionary<string, CommandProbe> Probes,
        IReadOnlyList<string> Messages);

    /// <summary>What one declared command answered.
    ///
    /// <para><paramref name="Detected"/> is separate from the version because
    /// several probes have no version to give: <c>fsutil devdrv query</c> prints
    /// prose and <c>git config --global pull.rebase</c> prints <c>true</c>. A row
    /// that had to invent a number to say "yes" would then be comparing that
    /// invention against itself and reporting itself up to date.</para></summary>
    private sealed record CommandProbe(bool Detected, string InstalledVersion, string AvailableVersion);

    private static readonly IReadOnlyDictionary<string, DevToolOutput.WingetPackage> NoPackages =
        new Dictionary<string, DevToolOutput.WingetPackage>(StringComparer.OrdinalIgnoreCase);

    private static readonly IReadOnlyDictionary<string, CommandProbe> NoProbes =
        new Dictionary<string, CommandProbe>(StringComparer.OrdinalIgnoreCase);

    /// <inheritdoc cref="ApplicationInventory" />
    /// <remarks>
    /// <para>The winget half and the VS Code half run side by side, each into a
    /// child log merged back winget first, and their status-line sentences keep
    /// that order too. The per-row probes wait for both, because whether a row
    /// is probed at all depends on what the two listings found — and then run
    /// side by side as well, collected by catalog position.</para>
    /// </remarks>
    private static async Task<ApplicationInventory> ReadApplicationInventoryAsync(
        IReadOnlyList<DevToolApplication> applications,
        CommandLog log,
        CancellationToken ct)
    {
        var wingetRows = applications.Where(application => application.Provider is DevToolProvider.Winget).ToArray();
        var wingetLog = log.Child();
        var winget = wingetRows.Length > 0
            ? ReadWingetInventoryAsync(wingetRows, wingetLog, ct)
            : Task.FromResult(WingetInventory.NotAsked);

        var extensionRows = applications.Where(application => application.Provider is DevToolProvider.VsCodeExtension).ToArray();
        var vsCodeLog = log.Child();
        var vsCode = extensionRows.Length > 0
            ? ReadVsCodeInventoryAsync(extensionRows, vsCodeLog, ct)
            : Task.FromResult(VsCodeInventory.NotAsked);

        await Task.WhenAll(winget, vsCode).ConfigureAwait(false);
        var wingetInventory = await winget.ConfigureAwait(false);
        var vsCodeInventory = await vsCode.ConfigureAwait(false);

        log.Append(wingetLog);
        log.Append(vsCodeLog);

        var probed = new List<(string Id, DevToolCommandSpec Spec, DevToolCommandSpec? Available)>();
        foreach (var application in applications)
        {
            // A disabled row is a row this machine has said it does not want, and
            // running its probe would be spending a process to answer a question
            // nobody asked.
            if (!application.Enabled)
            {
                continue;
            }

            // A command row's detect always runs — it is the only thing that can
            // answer for that row at all.
            //
            // The optional cross-check on the other providers runs only when the
            // batched listing came up empty for that row, and that gate is the
            // difference between four process launches per refresh and twenty:
            // most of this catalog declares a probe, and re-asking PATH about a
            // package winget has just reported by version buys nothing. What it
            // does buy is the case it was added for — a portable install that
            // answers on PATH and is registered nowhere, which the package manager
            // reports as simply missing.
            var spec = application.Provider switch
            {
                DevToolProvider.Command => application.Detect ?? application.Probe,
                DevToolProvider.Winget => WingetPackageOf(application, wingetInventory.Packages) is not null ? null : application.Probe,
                DevToolProvider.VsCodeExtension => vsCodeInventory.Extensions.ContainsKey(application.Id) ? null : application.Probe,
                DevToolProvider.Manual => null
            };

            if (spec is null)
            {
                continue;
            }

            // Only a command row can declare its own available side, and only
            // its own detect is read against it — a winget row's cross-check
            // probe has a package manager answering its Available column already.
            probed.Add((application.Id, spec, application.Provider is DevToolProvider.Command ? application.Available : null));
        }

        var (answers, probeLogs) = await FanOutAsync(
            probed,
            log,
            (probe, probeLog) => ProbeCommandAsync(probe.Spec, probe.Available, probeLog, ct)).ConfigureAwait(false);
        log.Append(probeLogs);

        // In catalog order, so a later row with a repeated id still overwrites an
        // earlier one, as it did when the probes ran one after another.
        var probes = new Dictionary<string, CommandProbe>(StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < probed.Count; index++)
        {
            probes[probed[index].Id] = answers[index];
        }

        return new ApplicationInventory(
            wingetInventory.Present,
            wingetInventory.Packages,
            wingetInventory.Upgrades,
            wingetInventory.Manifests,
            vsCodeInventory.Present,
            vsCodeInventory.Extensions,
            vsCodeInventory.Versions,
            probes.Count == 0 ? NoProbes : probes,
            [.. wingetInventory.Messages, .. vsCodeInventory.Messages]);
    }

    /// <summary>The winget half of an <see cref="ApplicationInventory"/>, and what
    /// the status line says about it.</summary>
    private sealed record WingetInventory(
        bool Present,
        IReadOnlyDictionary<string, DevToolOutput.WingetPackage> Packages,
        IReadOnlyDictionary<string, string> Upgrades,
        IReadOnlyDictionary<string, string> Manifests,
        IReadOnlyList<string> Messages)
    {
        /// <summary>A catalog with no winget row, which asks winget nothing.</summary>
        public static WingetInventory NotAsked { get; } = new(false, NoPackages, NoVersions, NoVersions, []);
    }

    /// <inheritdoc cref="WingetInventory" />
    private static async Task<WingetInventory> ReadWingetInventoryAsync(
        DevToolApplication[] wingetRows,
        CommandLog log,
        CancellationToken ct)
    {
        var messages = new List<string>();
        var wingetPackages = NoPackages;
        var wingetUpgrades = NoVersions;
        var wingetManifests = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        if (await ResolveWingetCliAsync(log, ct).ConfigureAwait(false) is null)
        {
            return new WingetInventory(false, wingetPackages, wingetUpgrades, wingetManifests, [WingetCliMissing]);
        }

        // The local source index, before either listing reads it: both answer
        // out of it, and a stale index reads a behind package as current.
        //
        // These three stay one after another: the two listings read the index
        // the update writes, and nothing says winget is safe against a reader
        // and a writer on that index at once.
        var sourceUpdate = await RunAsync(DevToolCommands.WingetSourceUpdate(), log, ct).ConfigureAwait(false);
        if (sourceUpdate.ExitCode != 0)
        {
            messages.Add("The winget source could not be refreshed, so package versions may be stale.");
        }

        var list = await RunAsync(DevToolCommands.WingetList(), log, ct).ConfigureAwait(false);
        if (list.ExitCode == 0)
        {
            wingetPackages = DevToolOutput.ParseWingetList(list.Output);
        }
        else
        {
            messages.Add("The winget package list could not be read.");
        }

        // The second call is what makes the Available column real. A bare
        // list only prints an Available cell for a package that has an
        // upgrade, so a package missing from *this* listing is a package
        // that is current — which is the answer for almost every row and
        // costs no further calls.
        var upgrade = await RunAsync(DevToolCommands.WingetUpgrade(), log, ct).ConfigureAwait(false);
        if (upgrade.ExitCode == 0)
        {
            wingetUpgrades = DevToolOutput.ParseWingetUpgrade(upgrade.Output);
        }

        // What is left is the packages this machine does not have, and the
        // only way to learn what version it would get is one call each. Those
        // only read the index, so they run side by side under the listing's
        // bound and are collected in catalog order.
        var pending = wingetRows
            .Where(application => application.Enabled && WingetPackageOf(application, wingetPackages) is null)
            .Select(application => application.Id)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        var lookedUp = pending.Take(WingetShowBudget).ToArray();

        var (shows, showLogs) = await FanOutAsync(
            lookedUp,
            log,
            (id, showLog) => RunAsync(DevToolCommands.WingetShow(id), showLog, ct)).ConfigureAwait(false);
        log.Append(showLogs);

        for (var index = 0; index < lookedUp.Length; index++)
        {
            if (shows[index].ExitCode == 0 && DevToolOutput.ParseWingetShowVersion(shows[index].Output) is { } manifestVersion)
            {
                wingetManifests[lookedUp[index]] = manifestVersion;
            }
        }

        if (pending.Length > WingetShowBudget)
        {
            // Named rather than silently dropped. A truncated lookup that
            // says nothing is indistinguishable from a lookup that failed,
            // and both leave the same "unknown" in the column.
            messages.Add(
                $"Only the first {WingetShowBudget} missing winget packages were looked up this refresh; "
                + $"{string.Join(", ", pending.Skip(WingetShowBudget))} still read as version unknown.");
        }

        return new WingetInventory(true, wingetPackages, wingetUpgrades, wingetManifests, messages);
    }

    /// <summary>The VS Code half of an <see cref="ApplicationInventory"/>, and
    /// what the status line says about it.</summary>
    private sealed record VsCodeInventory(
        bool Present,
        IReadOnlyDictionary<string, string> Extensions,
        IReadOnlyDictionary<string, string> Versions,
        IReadOnlyList<string> Messages)
    {
        /// <summary>A catalog with no extension row, which asks VS Code
        /// nothing.</summary>
        public static VsCodeInventory NotAsked { get; } = new(false, NoVersions, NoVersions, []);
    }

    /// <inheritdoc cref="VsCodeInventory" />
    private static async Task<VsCodeInventory> ReadVsCodeInventoryAsync(
        DevToolApplication[] extensionRows,
        CommandLog log,
        CancellationToken ct)
    {
        var messages = new List<string>();
        var extensions = NoVersions;
        var vsCodePresent = await ResolveVsCodeCliAsync(log, ct).ConfigureAwait(false) is not null;

        if (!vsCodePresent)
        {
            messages.Add(VsCodeCliMissing);
        }
        else
        {
            var list = await RunAsync(DevToolCommands.VsCodeExtensionList(), log, ct).ConfigureAwait(false);
            if (list.ExitCode == 0)
            {
                extensions = DevToolOutput.ParseVsCodeExtensionList(list.Output);
            }
            else
            {
                messages.Add("The VS Code extension list could not be read.");
            }
        }

        // Asked for even with no CLI here, because the two answer different
        // questions and only one of them needs VS Code on this machine.
        var extensionVersions = await ReadMarketplaceVersionsAsync(
            extensionRows.Where(application => application.Enabled).Select(application => application.Id),
            log,
            ct).ConfigureAwait(false);

        return new VsCodeInventory(vsCodePresent, extensions, extensionVersions, messages);
    }

    /// <summary>Whether this machine has winget, asked the cheapest way there is.
    /// Null rather than an assumption, for the same reason the Copilot CLI is
    /// resolved before anything is asked of it: every winget row would otherwise
    /// report Windows' "file not found" as though it were that package's own
    /// problem.</summary>
    private static async Task<string?> ResolveWingetCliAsync(CommandLog log, CancellationToken ct)
    {
        var probe = await RunAsync(DevToolCommands.WingetVersion(), log, ct).ConfigureAwait(false);

        return probe.ExitCode == 0 ? DevToolCommands.WingetVersion().Command : null;
    }

    /// <inheritdoc cref="ResolveWingetCliAsync" />
    /// <remarks><c>code</c> is not an executable — it is a <c>.cmd</c> shim, which
    /// is why this goes through the shell like every other <c>code</c> call. Run
    /// directly it does not report "not installed", it throws.</remarks>
    private static async Task<string?> ResolveVsCodeCliAsync(CommandLog log, CancellationToken ct)
    {
        var probe = await RunAsync(DevToolCommands.VsCodeVersion(), log, ct).ConfigureAwait(false);

        return probe.ExitCode == 0 ? DevToolCommands.VsCodeVersion().Command : null;
    }

    /// <summary>
    /// The latest published version of every catalog extension, in one call.
    ///
    /// <para>Best effort by construction. There is no CLI that can answer this —
    /// no <c>--list-outdated</c>, no <c>--check-updates</c>, no JSON — so it is
    /// this endpoint or nothing, and "nothing" has to be an ordinary outcome
    /// rather than a listing that failed. An empty result leaves the column
    /// reading "unknown", which the pane renders as "Version unknown" instead of
    /// a "Up to date" nobody checked.</para>
    /// </summary>
    private static async Task<IReadOnlyDictionary<string, string>> ReadMarketplaceVersionsAsync(
        IEnumerable<string> ids,
        CommandLog log,
        CancellationToken ct)
    {
        var wanted = ids
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        if (wanted.Length == 0)
        {
            return NoVersions;
        }

        var description = $"POST {DevToolCommands.MarketplaceQueryUrl} ({wanted.Length} extension(s))";

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, DevToolCommands.MarketplaceQueryUrl)
            {
                Content = new StringContent(DevToolCommands.MarketplaceExtensionQuery(wanted), Encoding.UTF8, "application/json")
            };

            // Added without validation because the gallery's api-version lives in
            // the Accept header itself, and the parsed header type rejects the
            // parameter form it needs.
            request.Headers.TryAddWithoutValidation("Accept", DevToolCommands.MarketplaceQueryAccept);

            using var response = await Marketplace.SendAsync(request, ct).ConfigureAwait(false);
            var json = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);

            if (!response.IsSuccessStatusCode)
            {
                log.RecordStep(description, (int)response.StatusCode, json);
                return NoVersions;
            }

            var versions = DevToolOutput.ParseMarketplaceExtensionVersions(json);
            log.RecordStep(description, 0, $"{versions.Count} of {wanted.Length} extension(s) answered with a stable version.");

            return versions;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception) when (exception is HttpRequestException or OperationCanceledException or InvalidOperationException or UriFormatException)
        {
            log.RecordStep(description, CommandNotFound, exception.Message);

            return NoVersions;
        }
    }

    /// <summary>
    /// What one declared command says about this machine. A non-zero exit is the answer "no", not a
    /// failure (an unset <c>git config</c> key exits 1). An <c>expect</c> answers from the text, both
    /// version columns staying the no-version sentinel.
    /// </summary>
    private static async Task<CommandProbe> ProbeCommandAsync(
        DevToolCommandSpec spec,
        DevToolCommandSpec? available,
        CommandLog log,
        CancellationToken ct)
    {
        var result = await RunAsync(spec, log, ct).ConfigureAwait(false);

        if (!string.IsNullOrWhiteSpace(spec.Expect))
        {
            return new CommandProbe(
                result.Output.Contains(spec.Expect, StringComparison.OrdinalIgnoreCase),
                DevToolOutput.NoVersion,
                DevToolOutput.NoVersion);
        }

        if (available is not null)
        {
            return await ProbeDeclaredAvailableAsync(result, available, log, ct).ConfigureAwait(false);
        }

        if (result.ExitCode != 0)
        {
            return new CommandProbe(false, DevToolOutput.NotInstalled, DevToolOutput.Unknown);
        }

        // Unknown and not the installed version: a declared command has no
        // published version anywhere to compare against, and copying the installed
        // one into this column would announce "up to date" about a lookup that
        // never happened.
        return new CommandProbe(
            true,
            DevToolOutput.ParseVersionProbe(result.Output) ?? DevToolOutput.Installed,
            DevToolOutput.Unknown);
    }

    /// <summary>
    /// The row that answers its own Available column (<see cref="DevToolApplication.Available"/>),
    /// both sides read as printed. The available command runs even when detect failed; one that fails
    /// or prints nothing leaves the column unknown.
    /// </summary>
    private static async Task<CommandProbe> ProbeDeclaredAvailableAsync(
        CommandResult detect,
        DevToolCommandSpec available,
        CommandLog log,
        CancellationToken ct)
    {
        var wanted = await RunAsync(available, log, ct).ConfigureAwait(false);
        var availableVersion = wanted.ExitCode == 0
            ? DevToolOutput.ParseVerbatimProbe(wanted.Output) ?? DevToolOutput.Unknown
            : DevToolOutput.Unknown;

        if (detect.ExitCode != 0)
        {
            return new CommandProbe(false, DevToolOutput.NotInstalled, availableVersion);
        }

        return new CommandProbe(
            true,
            DevToolOutput.ParseVerbatimProbe(detect.Output) ?? DevToolOutput.Installed,
            availableVersion);
    }

    /// <summary>One application entry as one row, through whichever mechanism it
    /// declared. Exhaustive on purpose: a provider added to the enum and not
    /// handled here should fail to compile rather than fall into whichever arm
    /// happened to be last.</summary>
    private static DevToolInfo DescribeApplication(DevToolApplication application, ApplicationInventory inventory) =>
        application.Provider switch
        {
            DevToolProvider.Winget => DescribeWingetApplication(application, inventory),
            DevToolProvider.VsCodeExtension => DescribeExtensionApplication(application, inventory),
            DevToolProvider.Command => DescribeCommandApplication(application, inventory),
            DevToolProvider.Manual => DescribeManualApplication(application)
        };

    /// <summary>The package that says this machine has <paramref name="application"/>: its own id's, else the
    /// first one <see cref="DevToolApplication.AlsoInstalledAs"/> matches, else <see langword="null"/>.</summary>
    private static DevToolOutput.WingetPackage? WingetPackageOf(
        DevToolApplication application,
        IReadOnlyDictionary<string, DevToolOutput.WingetPackage> packages) =>
        packages.GetValueOrDefault(application.Id)
        ?? application.AlsoInstalledAs
            .Select(alias => alias.EndsWith('*')
                ? packages.Values.FirstOrDefault(package => package.Id.StartsWith(alias[..^1], StringComparison.OrdinalIgnoreCase))
                : packages.GetValueOrDefault(alias))
            .FirstOrDefault(package => package is not null);

    /// <summary>Whether what answered on PATH is at least the version the entry asks for; one whose version
    /// cannot be read is not.</summary>
    private static bool IsNewEnough(DevToolApplication application, CommandProbe probe) =>
        application.ProbeAtLeast is not { } least
        || (Numbers(least) is { } wanted && Numbers(probe.InstalledVersion) is { } found && found >= wanted);

    private static Version? Numbers(string version) =>
        Version.TryParse(version.Split('-', '+')[0] is var number && number.Contains('.') ? number : $"{number}.0", out var parsed) ? parsed : null;

    private static DevToolInfo DescribeWingetApplication(DevToolApplication application, ApplicationInventory inventory)
    {
        var notes = ApplicationNotes(application);

        if (!inventory.WingetPresent)
        {
            notes.Add(WingetCliMissing);

            // The PATH cross-check is the only answer left, and on a machine with
            // no package manager it is a real one: a row whose command answers is
            // a row this machine has, however it got there. Without this the probe
            // ran and its answer was thrown away.
            if (inventory.Probes.GetValueOrDefault(application.Id) is { } fallback)
            {
                return ApplicationRow(
                    application,
                    fallback.Detected,
                    fallback.InstalledVersion,
                    DevToolOutput.Unknown,
                    Installable: false,
                    notes,
                    fallback.Detected ? $"Answers on PATH as '{application.Probe?.Command}'" : "Not installed");
            }

            return ApplicationRow(application, false, DevToolOutput.Unknown, DevToolOutput.Unknown, Installable: false, notes, "Nothing could be checked");
        }

        var package = WingetPackageOf(application, inventory.WingetPackages);
        if (package is null && inventory.Probes.GetValueOrDefault(application.Id) is { Detected: true } onPath && IsNewEnough(application, onPath))
        {
            return ApplicationRow(
                application,
                installed: true,
                onPath.InstalledVersion == DevToolOutput.NoVersion ? DevToolOutput.Installed : onPath.InstalledVersion,
                DevToolOutput.Unknown,
                Installable: false,
                notes,
                $"Installed outside winget: '{application.Probe?.Command}' answers on PATH");
        }

        var installed = package is not null;

        // winget prints a literal "Unknown" in the Version column for packages
        // whose installed version it cannot read — MSIX and click-to-run entries
        // mostly. The package is there; only its number is not.
        var installedVersion = package?.InstalledVersion is { Length: > 0 } version
            && !version.Equals(DevToolOutput.Unknown, StringComparison.OrdinalIgnoreCase)
                ? version
                : installed ? DevToolOutput.Installed : DevToolOutput.NotInstalled;

        var availableVersion =
            inventory.WingetUpgrades.GetValueOrDefault(application.Id)
            ?? package?.AvailableVersion
            ?? inventory.WingetManifests.GetValueOrDefault(application.Id)
            // Installed and absent from the upgrade listing is winget saying it is
            // current. Leaving this unknown instead would put "Version unknown" on
            // every up-to-date row on the machine.
            ?? (installed ? installedVersion : DevToolOutput.Unknown);

        if (package is not null && !package.Id.Equals(application.Id, StringComparison.OrdinalIgnoreCase))
        {
            return ApplicationRow(application, installed: true, installedVersion, DevToolOutput.Unknown, Installable: false, notes, $"Installed as {package.Id}");
        }

        if (application.DetectOnly)
        {
            notes.Add("Install this one by hand: winget knows it and cannot install it unattended.");
        }

        return ApplicationRow(
            application,
            installed,
            installedVersion,
            availableVersion,
            !application.DetectOnly,
            notes,
            DevToolStatus.Describe(application.Enabled, installed, DevToolInfo.VersionDiffers(installedVersion, availableVersion), "application"));
    }

    private static DevToolInfo DescribeExtensionApplication(DevToolApplication application, ApplicationInventory inventory)
    {
        var notes = ApplicationNotes(application);

        if (!inventory.VsCodePresent)
        {
            notes.Add(VsCodeCliMissing);

            return ApplicationRow(application, false, DevToolOutput.Unknown, DevToolOutput.Unknown, Installable: false, notes, "Nothing could be checked");
        }

        // Both lookups are case-insensitive dictionaries, which is the whole trick:
        // the marketplace and the catalog spell it ms-vscode.PowerShell and the CLI
        // answers ms-vscode.powershell. An ordinal match finds neither in the other
        // and every extension reads as missing.
        var installedVersion = inventory.Extensions.GetValueOrDefault(application.Id);
        var installed = installedVersion is not null;
        var availableVersion = inventory.ExtensionVersions.GetValueOrDefault(application.Id) ?? DevToolOutput.Unknown;

        if (application.DetectOnly)
        {
            notes.Add("Install this one by hand.");
        }

        AddProbeDisagreement(application, inventory, installed, notes);

        return ApplicationRow(
            application,
            installed,
            installedVersion ?? DevToolOutput.NotInstalled,
            availableVersion,
            !application.DetectOnly,
            notes,
            DevToolStatus.Describe(application.Enabled, installed, DevToolInfo.VersionDiffers(installedVersion ?? DevToolOutput.NotInstalled, availableVersion), "extension"));
    }

    /// <summary>
    /// One declared-command row, which is two rows wearing one provider: a tool
    /// that says how to install itself, and a checklist item that declined to.
    ///
    /// <para>The checklist item is the reason the absence of an <c>install</c> is
    /// meaningful rather than incomplete. "Dev Drive configured" and "the NuGet
    /// cache is redirected" are worth reporting and are not ours to press a button
    /// about, and a row that offered one would run nothing and call the nothing a
    /// failure.</para>
    /// </summary>
    private static DevToolInfo DescribeCommandApplication(DevToolApplication application, ApplicationInventory inventory)
    {
        var notes = ApplicationNotes(application);
        var checklist = application.Install is null;

        if (application.Detect is null)
        {
            notes.Add("This entry declares no detect command, so nothing was checked.");

            return ApplicationRow(application, false, DevToolOutput.Unknown, DevToolOutput.Unknown, Installable: false, notes, "Nothing could be checked");
        }

        if (inventory.Probes.GetValueOrDefault(application.Id) is not { } probe)
        {
            // Only reachable for a row this machine has switched off, which is
            // why the headline is the switch rather than the probe.
            return ApplicationRow(application, false, DevToolOutput.NotInstalled, DevToolOutput.Unknown, Installable: false, notes, "Disabled in config");
        }

        if (checklist)
        {
            notes.Add("No install command: this one is a checklist item.");
        }

        var headline = checklist
            ? probe.Detected ? "Checklist item: done" : "Checklist item: not done yet"
            : DevToolStatus.Describe(application.Enabled, probe.Detected, DevToolInfo.VersionDiffers(probe.InstalledVersion, probe.AvailableVersion), "application");

        return ApplicationRow(
            application,
            probe.Detected,
            probe.InstalledVersion,
            probe.AvailableVersion,
            !checklist && !application.DetectOnly,
            notes,
            headline);
    }

    /// <summary>
    /// A row nothing can honestly answer: a sign-in, a menu entry that renders, a
    /// first run without errors.
    ///
    /// <para>Nothing runs for it, ever, and its detected state is the
    /// acknowledgement and nothing else. That is the distinction the whole manual
    /// provider exists to hold: not "this machine has it" but "somebody said so on
    /// this machine", and drawing the two the same way is what would make the
    /// other thirty rows worth less.</para>
    /// </summary>
    private static DevToolInfo DescribeManualApplication(DevToolApplication application)
    {
        var notes = ApplicationNotes(application);

        return ApplicationRow(
            application,
            application.Acknowledged,
            application.Acknowledged ? "confirmed by hand" : DevToolOutput.NotInstalled,
            // No version on either side. There is nothing to look up, and a number
            // here would invite a comparison that means nothing.
            DevToolOutput.NoVersion,
            // Never, in either direction. There is nothing to install and nothing
            // that could report having installed it; the row's one act is the tick,
            // which goes through AcknowledgeAsync and not through an Install button
            // that would have to mean two things at once.
            Installable: false,
            notes,
            application.Acknowledged ? "Confirmed by hand" : "Nothing can check this — confirm it by hand");
    }

    /// <summary>What a row has to say beyond its status: the catalog's own note,
    /// and a provider this version has never heard of.</summary>
    private static List<string> ApplicationNotes(DevToolApplication application)
    {
        var notes = new List<string>();

        if (!string.IsNullOrWhiteSpace(application.Note))
        {
            notes.Add(application.Note.Trim());
        }

        if (!application.ProviderRecognised)
        {
            // Reported rather than dropped. The entry named a mechanism nobody
            // here knows, and a row that simply was not there would hide a typo in
            // a hand-edited file behind an inventory that looked complete.
            notes.Add($"The catalog asks for a '{application.DeclaredProvider}' provider, which this version does not know, so nothing was run for it.");
        }

        return notes;
    }

    /// <summary>The optional PATH cross-check, which is only interesting when it
    /// disagrees. The package manager reports what is registered and the command
    /// reports what answers, which are not the same question — and the two
    /// disagreeing is worth seeing rather than picking a winner between.</summary>
    private static void AddProbeDisagreement(DevToolApplication application, ApplicationInventory inventory, bool installed, List<string> notes)
    {
        // Only asked of a row the package manager could not find, so the only
        // disagreement reachable here is the one worth reporting: something that
        // answers on PATH and is registered nowhere.
        if (installed || application.Probe is not { } probeSpec || inventory.Probes.GetValueOrDefault(application.Id) is not { Detected: true })
        {
            return;
        }

        notes.Add($"'{probeSpec.Command}' answers on PATH but the package manager does not list it");
    }

    /// <summary>The shape every application row shares, so the four describers
    /// above differ only in the answers they found and not in how a row is
    /// built.</summary>
    private static DevToolInfo ApplicationRow(
        DevToolApplication application,
        bool installed,
        string installedVersion,
        string availableVersion,
        bool Installable,
        IReadOnlyList<string> notes,
        string headline) =>
        new(
            application.Key,
            DevToolKind.Application,
            application.Name,
            // The provider stands in for the source column, because for an
            // application that is what "where does this come from" means.
            DevToolConfiguration.ProviderName(application.Provider),
            application.Enabled,
            installed,
            installedVersion,
            availableVersion,
            notes.Count == 0 ? headline : $"{headline} · {string.Join(" · ", notes)}")
        {
            // Not a host's tool. Copilot and Claude are the two AI hosts a plugin
            // is installed into, and an application is installed into the machine —
            // claiming either would put an Install for it on a host that has never
            // heard of it.
            Hosts = DevToolHosts.None,
            Installable = Installable,
            InstalledByApp = application.InstalledByApp,
            Acknowledged = application.Acknowledged,
            ConfirmedByHand = application.Provider is DevToolProvider.Manual,

            // Whatever the entry filed itself under, unchanged. The pane groups on
            // it and does not interpret it: a heading this version has never seen
            // is a heading somebody added to the catalog, not an error.
            Group = application.Group,
            IsSetting = application.IsSetting,

            // Carried as the catalog spelled it; the pane decides whether it is
            // an address it may link.
            Download = application.Download
        };

    /// <summary>
    /// One application row's action, through whichever mechanism it declared.
    /// </summary>
    private static async Task<DevToolActionResult> ApplyApplicationAsync(
        JsonNode node,
        CommandLog log,
        CancellationToken ct)
    {
        if (node is not JsonObject entry || DevToolConfiguration.ReadApplication(entry) is not { } application)
        {
            return DevToolActionResult.Failed("That application entry has no id.");
        }

        if (!application.Enabled)
        {
            // Disabling is a statement about this machine, not an uninstall. There
            // is no safe general "remove" here — a winget package may be something
            // three other things depend on — so the row stops asking for it and
            // leaves what is there alone.
            return DevToolActionResult.Ok($"{application.Name} is switched off on this machine; nothing was installed or removed.");
        }

        return application.Provider switch
        {
            DevToolProvider.Winget => await ApplyWingetApplicationAsync(application, log, ct).ConfigureAwait(false),
            DevToolProvider.VsCodeExtension => await ApplyExtensionApplicationAsync(application, log, ct).ConfigureAwait(false),
            DevToolProvider.Command => await ApplyCommandApplicationAsync(application, log, ct).ConfigureAwait(false),
            // Nothing to run and nothing to record. Enabling a manual row says
            // this machine wants the thing done; saying it has been done is a
            // separate act with a port method of its own
            // (<see cref="AcknowledgeAsync"/>), because a tick that arrived
            // through Update could never be taken back — the row had no action
            // left once it was ticked.
            DevToolProvider.Manual => DevToolActionResult.Ok(
                $"{application.Name} is confirmed by hand; tick it on the row when it is done.")
        };
    }

    private static async Task<DevToolActionResult> ApplyWingetApplicationAsync(DevToolApplication application, CommandLog log, CancellationToken ct)
    {
        if (application.DetectOnly)
        {
            return DevToolActionResult.Failed($"{application.Name} cannot be installed unattended; install it by hand.");
        }

        if (await ResolveWingetCliAsync(log, ct).ConfigureAwait(false) is null)
        {
            return DevToolActionResult.Failed(WingetCliMissing);
        }

        var spec = DevToolCommands.WingetInstall(application.Id, application.InstallerType);
        var result = await RunAsync(spec, log, ct, InstallTimeout).ConfigureAwait(false);

        return SetupExitCodes.ToResult(result.ExitCode) switch
        {
            SetupStepResult.Done => DevToolActionResult.Ok($"{application.Id} installed."),
            SetupStepResult.RestartNeeded when result.ExitCode is SetupExitCodes.WingetRestartThenTryAgain =>
                DevToolActionResult.Failed($"{application.Id} is not installed yet. Restart this PC, then try again.") with { RestartNeeded = true },
            SetupStepResult.RestartNeeded => DevToolActionResult.Ok($"{application.Id} installed. Restart this PC to finish.") with { RestartNeeded = true },
            SetupStepResult.Failed => DevToolActionResult.Failed(DescribeInstallFailure(application.Id, spec, result, log))
        };
    }

    private static async Task<DevToolActionResult> ApplyExtensionApplicationAsync(DevToolApplication application, CommandLog log, CancellationToken ct)
    {
        if (application.DetectOnly)
        {
            return DevToolActionResult.Failed($"{application.Name} is marked as installed by hand.");
        }

        if (await ResolveVsCodeCliAsync(log, ct).ConfigureAwait(false) is null)
        {
            return DevToolActionResult.Failed(VsCodeCliMissing);
        }

        // One verb for install and update both. An extension that is already there
        // exits 0 with a sentence saying so, so there is nothing for the caller to
        // decide between; a missing one exits 1 with "not found".
        var spec = DevToolCommands.VsCodeInstallExtension(application.Id);
        var result = await RunAsync(spec, log, ct, InstallTimeout).ConfigureAwait(false);

        return result.ExitCode == 0
            ? DevToolActionResult.Ok($"{application.Id} installed or already current.")
            : DevToolActionResult.Failed(log.Failure(application.Id, result));
    }

    private static async Task<DevToolActionResult> ApplyCommandApplicationAsync(DevToolApplication application, CommandLog log, CancellationToken ct)
    {
        if (application.Install is not { } install)
        {
            return DevToolActionResult.Ok($"{application.Name} is a checklist item, so there is nothing to install.");
        }

        if (application.DetectOnly)
        {
            return DevToolActionResult.Failed($"{application.Name} is marked as installed by hand.");
        }

        var result = await RunAsync(install, log, ct, InstallTimeout).ConfigureAwait(false);

        return result.ExitCode == 0
            ? DevToolActionResult.Ok($"{application.Name} installed.")
            : DevToolActionResult.Failed(DescribeInstallFailure(application.Name, install, result, log));
    }

    /// <summary>
    /// A failed install, said in a form somebody can act on; an elevation failure gets the exact line
    /// to paste into an admin shell, as no <c>runas</c> path keeps the captured stdout.
    /// </summary>
    /// <param name="log">The action's own log, which knows what may not be repeated out of what the process printed.</param>
    private static string DescribeInstallFailure(string name, DevToolCommandSpec spec, CommandResult result, CommandLog log)
    {
        var failure = log.Failure(name, result);

        return NeedsElevation(result)
            // Through the log's own describer rather than joined here, for the
            // reason the failure sentence above goes through it: this is a
            // command line, and a command line is one of the two places a
            // credential is written down.
            ? $"{failure} This one needs an elevated shell: {log.Describe(spec.FileName, spec.LaunchArguments)}"
            : failure;
    }

    /// <summary>Whether a failure was really about privileges. Read from the text
    /// rather than the exit code because winget hands through the installer's own
    /// code, and every installer numbers this differently.</summary>
    private static bool NeedsElevation(CommandResult result)
    {
        var text = $"{result.Output} {result.Error}";

        return text.Contains("elevat", StringComparison.OrdinalIgnoreCase)
            || text.Contains("administrator", StringComparison.OrdinalIgnoreCase)
            || text.Contains("access is denied", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// What this machine's Claude desktop app is and where its config lives.
    /// </summary>
    /// <param name="Installed">Whether the app is here at all: a config file proves it, else the MSIX package is asked.</param>
    /// <param name="ConfigPath">The file to read and write — the one that exists, or the one that would be created.</param>
    /// <param name="Config">The document as it is on disk, or <see langword="null"/> when there is none or it is
    /// unreadable; <paramref name="Error"/> tells the two apart, so an unparsed file is never written over.</param>
    private sealed record ClaudeDesktopState(bool Installed, string ConfigPath, JsonObject? Config, string? Error);

    /// <inheritdoc cref="ClaudeDesktopState" />
    /// <param name="configPaths">Where to look instead of this user's own folders;
    /// only a test passes any.</param>
    private static async Task<ClaudeDesktopState> ResolveClaudeDesktopAsync(
        CommandLog log,
        CancellationToken ct,
        IReadOnlyList<string>? configPaths = null)
    {
        var candidates = configPaths ?? DevToolClaudeDesktopConfig.ConfigPathCandidates(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));

        if (candidates.FirstOrDefault(File.Exists) is not { } path)
        {
            // No config is not the same as no app: a freshly installed Claude
            // Desktop that has never registered a server has no such file, and
            // reading that as "not installed" would refuse a registration the
            // machine is perfectly able to take.
            var installed = await ProbeClaudeDesktopPackageAsync(log, ct).ConfigureAwait(false);

            return new ClaudeDesktopState(installed, candidates[0], null, installed ? null : ClaudeDesktopMissing);
        }

        try
        {
            var text = await File.ReadAllTextAsync(path, ct).ConfigureAwait(false);

            return new ClaudeDesktopState(true, path, JsonNode.Parse(text) as JsonObject, null);
        }
        catch (Exception exception) when (exception is JsonException or IOException or UnauthorizedAccessException)
        {
            return new ClaudeDesktopState(true, path, null, $"The Claude Desktop config at {path} could not be read: {exception.Message}");
        }
    }

    /// <summary>Whether the MSIX package is installed.
    ///
    /// <para>Asked of the package manager rather than of the disk. Claude Desktop
    /// ships as MSIX: it writes no classic uninstall registry key, declares no
    /// execution alias so nothing of it is on PATH, and its files live under
    /// <c>C:\Program Files\WindowsApps</c>, which is ACL-locked — a walk of that
    /// folder does not fail, it hangs.</para></summary>
    private static async Task<bool> ProbeClaudeDesktopPackageAsync(CommandLog log, CancellationToken ct)
    {
        var probe = await RunAsync(
            "powershell",
            ["-NoProfile", "-NonInteractive", "-Command", "(Get-AppxPackage -Name Claude).Version"],
            log,
            ct).ConfigureAwait(false);

        return probe.ExitCode == 0 && !string.IsNullOrWhiteSpace(probe.Output);
    }

    /// <summary>Where an entry says what the desktop app should register.
    /// <c>claudeDesktop</c> when it has one, and whatever registers it with every
    /// other host otherwise — the command is usually the same one the CLI is
    /// given, and making every entry say it twice would be two places for it to
    /// drift. Which section that is, and which wins for an entry carrying both, is
    /// <see cref="DevToolConfiguration.McpRegistrationSection"/>'s one
    /// answer.</summary>
    private static JsonNode? ClaudeDesktopSection(JsonNode server) =>
        server["claudeDesktop"] ?? DevToolConfiguration.McpRegistrationSection(server);

    /// <summary>The registration as one line, which is what the row compares. The
    /// arguments are part of it: a registration pointing at the right executable
    /// with the wrong arguments is a registration that does not work, and the
    /// command alone cannot say so.</summary>
    private static string ClaudeDesktopCommandLine(JsonNode section) =>
        string.Join(' ', new[] { GetString(section, "command") }.Concat(ClaudeServerArgs(section))).Trim();

    /// <summary>
    /// What the desktop app's config says about one server.
    ///
    /// <para>An absent <c>mcpServers</c> is zero servers and not a broken file —
    /// the app omits the property entirely until something registers — so every
    /// machine that has never used one reads as "not registered" rather than as an
    /// error.</para>
    /// </summary>
    private static DevToolHostState DescribeClaudeDesktopRegistration(string serverName, string commandLine, ClaudeDesktopState desktop)
    {
        if (!desktop.Installed)
        {
            return new DevToolHostState(DevToolHosts.ClaudeDesktop, Installed: false, DevToolOutput.NotInstalled, commandLine, ClaudeDesktopMissing);
        }

        if (desktop.Config is null && desktop.Error is { Length: > 0 })
        {
            return new DevToolHostState(DevToolHosts.ClaudeDesktop, Installed: false, DevToolOutput.Unknown, commandLine, desktop.Error);
        }

        if (DevToolClaudeDesktopConfig.ReadServer(desktop.Config, serverName) is not { } registered)
        {
            return new DevToolHostState(
                DevToolHosts.ClaudeDesktop,
                Installed: false,
                DevToolOutput.NotInstalled,
                commandLine,
                $"Not registered with Claude Desktop as '{serverName}'");
        }

        return new DevToolHostState(
            DevToolHosts.ClaudeDesktop,
            Installed: true,
            string.IsNullOrWhiteSpace(registered.CommandLine) ? DevToolOutput.Unknown : registered.CommandLine,
            commandLine,
            string.Equals(registered.CommandLine, commandLine, StringComparison.Ordinal)
                ? $"Registered with Claude Desktop as '{serverName}'"
                : $"Registered with Claude Desktop as '{serverName}', pointing elsewhere");
    }

    /// <summary>
    /// The Claude desktop app's half of one MCP server row, which is a file edit and not a command
    /// (<see cref="DevToolClaudeDesktopConfig"/>): the document is read, one property put back, and the
    /// whole written through a temp file, as it also holds the person's own settings.
    /// </summary>
    private static async Task<DevToolActionResult> ApplyClaudeDesktopRegistrationAsync(JsonNode server, bool enabled, CommandLog log, CancellationToken ct)
    {
        if (ClaudeDesktopSection(server) is not { } section)
        {
            return DevToolActionResult.Failed("the entry has no claudeDesktop or claude section to register.");
        }

        var name = ClaudeServerName(server, section);
        if (string.IsNullOrWhiteSpace(name))
        {
            return DevToolActionResult.Failed("the entry has no server name.");
        }

        var desktop = await ResolveClaudeDesktopAsync(log, ct).ConfigureAwait(false);

        if (!desktop.Installed)
        {
            return DevToolActionResult.Failed(ClaudeDesktopMissing);
        }

        if (desktop.Error is { Length: > 0 } error)
        {
            // Refused rather than overwritten. Whatever is in that file is the
            // person's settings, and replacing an unreadable document with a clean
            // one would be the one failure here that cannot be undone.
            return DevToolActionResult.Failed(error);
        }

        var root = desktop.Config ?? [];
        var registered = DevToolClaudeDesktopConfig.ReadServer(root, name);

        if (!enabled)
        {
            if (registered is null)
            {
                return DevToolActionResult.Ok($"'{name}' was already absent from Claude Desktop.");
            }

            DevToolClaudeDesktopConfig.RemoveServer(root, name);
            await WriteClaudeDesktopConfigAsync(desktop.ConfigPath, root, name, "removed", log, ct).ConfigureAwait(false);

            return DevToolActionResult.Ok($"'{name}' was removed from Claude Desktop. {DevToolClaudeDesktopConfig.RestartRequired}");
        }

        var command = GetString(section, "command");
        if (string.IsNullOrWhiteSpace(command))
        {
            return DevToolActionResult.Failed($"'{name}' has no command to register.");
        }

        var commandLine = ClaudeDesktopCommandLine(section);
        if (registered is not null && string.Equals(registered.CommandLine, commandLine, StringComparison.Ordinal))
        {
            return DevToolActionResult.Ok($"'{name}' was already registered with Claude Desktop.");
        }

        DevToolClaudeDesktopConfig.MergeServer(root, name, command, ClaudeServerArgs(section));
        await WriteClaudeDesktopConfigAsync(desktop.ConfigPath, root, name, registered is null ? "registered" : "re-registered", log, ct).ConfigureAwait(false);

        return DevToolActionResult.Ok(
            $"'{name}' was {(registered is null ? "registered with" : "re-registered with")} Claude Desktop. {DevToolClaudeDesktopConfig.RestartRequired}");
    }

    /// <summary>
    /// Writes the whole config through a temp file and moves it into place, as the catalog writer
    /// does: the file is not ours, and a failure part-way must not leave one the app cannot parse.
    /// </summary>
    private static async Task WriteClaudeDesktopConfigAsync(string path, JsonObject root, string name, string verb, CommandLog log, CancellationToken ct)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path) ?? Environment.CurrentDirectory);

        var tempPath = path + ".tmp";

        var stream = File.Create(tempPath);
        await using (stream.ConfigureAwait(false))
        {
            await JsonSerializer.SerializeAsync(stream, root, ClaudeDesktopJsonOptions, ct).ConfigureAwait(false);
        }

        File.Move(tempPath, path, overwrite: true);

        // Nothing reached the command log for this, because nothing ran. Without a
        // line here the pane's account of the action would be silent about the only
        // thing the action did.
        log.RecordStep($"{path}: {verb} '{name}'", 0, DevToolClaudeDesktopConfig.RestartRequired);
    }

    /// <summary>Indented, because this is a file people open and edit by hand and
    /// arriving as one line would be a change to it that nothing asked for.</summary>
    private static readonly JsonSerializerOptions ClaudeDesktopJsonOptions = new() { WriteIndented = true };

    private static async Task<Dictionary<string, string>> GetInstalledPluginsAsync((string Command, string[] Prefix) cli, CommandLog log, CancellationToken ct)
    {
        var result = await RunAsync(cli.Command, [.. cli.Prefix, "plugin", "list"], log, ct).ConfigureAwait(false);
        if (result.ExitCode != 0)
        {
            throw new InvalidOperationException(log.Failure("Copilot plugin list", result));
        }

        return new Dictionary<string, string>(DevToolOutput.ParsePluginList(result.Output), StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>What Claude has installed at any scope, or nothing when the listing
    /// failed. A failure is not thrown here the way the Copilot listing throws:
    /// every Claude row can still say something useful without it, and the command
    /// log already carries whatever the CLI printed. It is said, though — a
    /// listing that failed and a listing of nothing are opposite answers to the
    /// one question the cache delete asks.</summary>
    private static async Task<ClaudeInstallListing> GetInstalledClaudePluginsAsync(
        string cli,
        CommandLog log,
        CancellationToken ct)
    {
        var result = await RunAsync(DevToolCommands.ClaudePluginList(cli), log, ct).ConfigureAwait(false);

        if (result.ExitCode == 0 && DevToolOutput.TryParseClaudePluginInstallPaths(result.Output, out var installPaths))
        {
            return new ClaudeInstallListing(DevToolOutput.ParseClaudePluginList(result.Output), installPaths, Known: true)
            {
                Folders = DevToolOutput.ParseClaudePluginFolders(result.Output),
                UserPlugins = DevToolOutput.ParseClaudeUserPlugins(result.Output)
            };
        }

        return new ClaudeInstallListing(
            new Dictionary<string, DevToolOutput.ClaudePluginState>(StringComparer.OrdinalIgnoreCase),
            new Dictionary<string, int>(),
            Known: false);
    }

    /// <summary>One <c>plugin list</c> run, read twice: what is installed per
    /// plugin id, and which cache folders every install at every scope points
    /// at. Both come out of the same body, and running it twice for the two
    /// would be two chances for the answers to disagree.
    /// <para><paramref name="Known"/> is whether the run answered at all. An
    /// empty <paramref name="InstallPaths"/> from a listing that ran is "no
    /// install points anywhere"; the same empty map from one that did not is
    /// "nothing is known", and a cache delete must not read the second as the
    /// first — that is every version of every plugin gone, the ones in use
    /// included.</para></summary>
    private sealed record ClaudeInstallListing(
        IReadOnlyDictionary<string, DevToolOutput.ClaudePluginState> Plugins,
        IReadOnlyDictionary<string, int> InstallPaths,
        bool Known)
    {
        /// <inheritdoc cref="ClaudeListing.PluginFolders" />
        public IReadOnlyList<(string Id, string Folder)> Folders { get; init; } = [];

        /// <summary>The plugins installed for every project, by id, and whether each is on.</summary>
        public IReadOnlyDictionary<string, bool> UserPlugins { get; init; } = new Dictionary<string, bool>();
    }

    private const string ClaudeListingUnreadable =
        "Claude's plugin listing could not be read, so nothing can be told stale from in use. Nothing was removed; see the command log.";

    /// <inheritdoc cref="GetInstalledClaudePluginsAsync" />
    private static async Task<IReadOnlyDictionary<string, string>> GetClaudeMarketplacesAsync(string cli, CommandLog log, CancellationToken ct)
    {
        var result = await RunAsync(DevToolCommands.ClaudeMarketplaceList(cli), log, ct).ConfigureAwait(false);

        return result.ExitCode == 0
            ? DevToolOutput.ParseClaudeMarketplaceList(result.Output)
            : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// What Claude knows about one MCP registration.
    ///
    /// <para>A non-zero exit is not read as a failure here: the CLI answers an
    /// unknown name with "No MCP server named ..." and a non-zero code, and that is
    /// the ordinary "needs registering" case rather than something going wrong. The
    /// parser decides which of the two it is from the text, so both streams are
    /// handed to it.</para>
    /// </summary>
    private static async Task<DevToolOutput.ClaudeMcpServerDetails?> GetClaudeMcpServerAsync(string cli, string name, CommandLog log, CancellationToken ct)
    {
        var result = await RunClaudeMcpAsync(cli, ["mcp", "get", name], log, ct).ConfigureAwait(false);

        return DevToolOutput.ParseClaudeMcpServer(string.IsNullOrWhiteSpace(result.Output) ? result.Error : result.Output);
    }

    /// <summary>
    /// A <c>claude mcp</c> call, asked from the user's profile folder.
    /// </summary>
    /// <remarks>
    /// <c>claude mcp get</c> has no scope flag and finds project scope by walking up from the current
    /// directory, so asked from a worktree it would answer this repository's <c>.mcp.json</c>, which
    /// is left alone (local ADR 0093 §3). Every <c>get</c>, <c>add</c> and <c>remove</c> goes through here.
    /// </remarks>
    private static Task<CommandResult> RunClaudeMcpAsync(string cli, IReadOnlyList<string> arguments, CommandLog log, CancellationToken ct) =>
        RunAsync(cli, arguments, log, ct, workingDirectory: Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));

    private static async Task<Dictionary<string, string>> GetInstalledDotNetToolsAsync(CommandLog log, CancellationToken ct)
    {
        var result = await RunAsync("dotnet", ["tool", "list", "--global"], log, ct).ConfigureAwait(false);
        if (result.ExitCode != 0)
        {
            throw new InvalidOperationException(log.Failure("dotnet tool list", result));
        }

        return new Dictionary<string, string>(DevToolOutput.ParseDotNetToolList(result.Output), StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>What nuget.org publishes for one MCP server package. A server that is not a .NET tool
    /// gets the no-version dash and runs nothing, as a blank search returns the whole feed.</summary>
    private static async Task<string> GetDotNetToolAvailableVersionAsync(DevToolMcpServer server, CommandLog log, CancellationToken ct) =>
        server.Mechanism is DevToolMcpMechanism.DotNetTool
            ? await GetDotNetToolAvailableVersionAsync(server.PackageId, log, ct).ConfigureAwait(false)
            : DevToolOutput.NoVersion;

    /// <summary>What nuget.org publishes for one .NET tool package. Searched without
    /// <c>--exact-match</c>, which the installed SDK lacks; the parser matches exactly.</summary>
    private static async Task<string> GetDotNetToolAvailableVersionAsync(string packageId, CommandLog log, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(packageId);

        var result = await RunAsync("dotnet", ["tool", "search", packageId], log, ct).ConfigureAwait(false);

        return result.ExitCode == 0
            ? DevToolOutput.ParseDotNetToolSearchVersion(result.Output, packageId)
            : DevToolOutput.Unknown;
    }

    /// <summary>What the plugin's source publishes today, read from the plugin's manifest through the
    /// GitHub API, as the source repository cuts no releases. Repository-backed entries are versioned by
    /// commit instead (<see cref="DescribeRepositoryStateAsync" />).</summary>
    private static async Task<string> GetPluginAvailableVersionAsync(JsonNode plugin, CommandLog log, CancellationToken ct)
    {
        if (DevToolOutput.ParsePluginSource(GetString(plugin, "source")) is not { } source)
        {
            return DevToolOutput.Unknown;
        }

        var manifest = await RunAsync(
            "gh",
            ["api", $"repos/{source.Owner}/{source.Repository}/contents/{source.ManifestPath}", "-H", "Accept: application/vnd.github.raw"],
            log,
            ct).ConfigureAwait(false);

        return manifest.ExitCode == 0
            ? DevToolOutput.ParsePluginManifestVersion(manifest.Output) ?? DevToolOutput.Unknown
            : DevToolOutput.Unknown;
    }

    /// <summary>What the host CLI says it has. Repository-backed entries do not
    /// come here: their installed side is a commit in the mirror, and answering
    /// one row's two columns from two mechanisms is what
    /// <see cref="DevToolVersionAuthority" /> exists to stop.</summary>
    private static string GetPluginInstalledVersion(JsonNode plugin, IReadOnlyDictionary<string, string> installedPlugins) =>
        installedPlugins.TryGetValue(GetRequiredString(plugin, "name"), out var version)
            ? version
            : DevToolOutput.NotInstalled;

    /// <summary>
    /// One repository-backed row, both of whose versions are commits in the local mirror: fetched
    /// first, then the local tip and the fetched tip, each scoped to the folder the entry's
    /// <c>extensionsPath</c> or <c>skillsPath</c> names (<see cref="DevToolRefresh.Repository"/>).
    /// </summary>
    private static async Task<(DevToolHostState State, IReadOnlyList<string> Notes)> DescribeRepositoryStateAsync(
        JsonNode plugin,
        bool enabled,
        string kind,
        RefreshState refreshed,
        CommandLog log,
        CancellationToken ct)
    {
        var label = string.IsNullOrWhiteSpace(kind) ? "plugin" : kind;
        var artifactPath = DevToolRefresh.ArtifactPath(GetString(plugin, "extensionsPath"), GetString(plugin, "skillsPath"));
        var notes = new List<string> { DevToolRefresh.MirrorNote(artifactPath) };

        if (ExistingRepositoryPath(plugin) is not { } repoPath)
        {
            return (
                new DevToolHostState(
                    DevToolHosts.Copilot,
                    Installed: false,
                    DevToolOutput.NotInstalled,
                    DevToolOutput.Unknown,
                    DevToolStatus.Describe(enabled, installed: false, updateAvailable: false, label))
                {
                    InstalledAuthority = DevToolVersionAuthority.RepositoryMirror,
                    AvailableAuthority = DevToolVersionAuthority.RepositoryMirror,
                    Removable = false
                },
                notes);
        }

        var fetched = await FetchRepositoryAsync(repoPath, refreshed, log, ct).ConfigureAwait(false);
        if (!fetched)
        {
            notes.Add("The source mirror could not be fetched, so the published commit is unknown.");
        }

        var local = await RunAsync(DevToolRefresh.InstalledCommit(repoPath, artifactPath), log, ct).ConfigureAwait(false);
        var installedVersion = DevToolRefresh.RepositoryCommit(local.ExitCode == 0, local.Output);

        // Only read when the fetch wrote it. FETCH_HEAD left over from some
        // earlier run is exactly the stale answer this whole path is about.
        var remote = fetched
            ? await RunAsync(DevToolRefresh.AvailableCommit(repoPath, artifactPath), log, ct).ConfigureAwait(false)
            : null;
        var availableVersion = DevToolRefresh.RepositoryCommit(remote is { ExitCode: 0 }, remote?.Output ?? string.Empty);

        var installed = !installedVersion.Equals(DevToolOutput.Unknown, StringComparison.OrdinalIgnoreCase);

        return (
            new DevToolHostState(
                DevToolHosts.Copilot,
                installed,
                installedVersion,
                availableVersion,
                DevToolStatus.Describe(enabled, installed, DevToolInfo.VersionDiffers(installedVersion, availableVersion), label))
            {
                InstalledAuthority = DevToolVersionAuthority.RepositoryMirror,
                AvailableAuthority = DevToolVersionAuthority.RepositoryMirror,
                Removable = false
            },
            notes);
    }

    /// <summary>One mirror fetched once per listing, whatever the outcome, as several entries share a
    /// <c>repoPath</c>. The first row to ask stores the fetch task and later ones await it, so rows
    /// running side by side never race two fetches on one repository's lock.</summary>
    private static Task<bool> FetchRepositoryAsync(string repoPath, RefreshState refreshed, CommandLog log, CancellationToken ct) =>
        refreshed.Repositories
            .GetOrAdd(repoPath, path => new Lazy<Task<bool>>(() => FetchOnceAsync(path, log, ct)))
            .Value;

    /// <inheritdoc cref="FetchRepositoryAsync" />
    private static async Task<bool> FetchOnceAsync(string repoPath, CommandLog log, CancellationToken ct)
    {
        var fetch = await RunAsync(DevToolCommands.GitFetch(repoPath), log, ct).ConfigureAwait(false);

        return fetch.ExitCode == 0;
    }

    /// <summary>
    /// What one listing has already pulled.
    ///
    /// <para>Passed by hand like <see cref="CommandLog" /> beside it, and for the
    /// same reason: this class is static, several of its callers run concurrently,
    /// and an ambient collector would be a shared mutable no call site mentions.
    /// A method that refreshes a source says so in its signature.</para>
    /// </summary>
    private sealed class RefreshState
    {
        /// <summary>The marketplaces <c>plugin marketplace update</c> actually
        /// pulled. Only those may answer a Claude row's Available column.
        ///
        /// <para>A plain set, because it is written by the one unit that pulls,
        /// and read only by rows that start after that unit has finished.</para></summary>
        public HashSet<string> Marketplaces { get; } = new(StringComparer.OrdinalIgnoreCase);

        /// <inheritdoc cref="FetchRepositoryAsync" />
        public ConcurrentDictionary<string, Lazy<Task<bool>>> Repositories { get; } = new(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>The marketplace half of a <c>&lt;name&gt;@&lt;marketplace&gt;</c>
    /// plugin id. Split at the last separator, because a plugin name may carry
    /// one and a marketplace name may not.</summary>
    private static string ClaudeMarketplaceOf(string pluginId)
    {
        var separator = pluginId.LastIndexOf('@');

        return separator >= 0 ? pluginId[(separator + 1)..] : pluginId;
    }

    /// <summary>A version, or nothing when the lookup came back with the word for
    /// "nobody answered". Passing that word on as a version is how it ends up in
    /// a column being compared against a real one.</summary>
    private static string? KnownOrNull(string version) =>
        version.Equals(DevToolOutput.Unknown, StringComparison.OrdinalIgnoreCase) ? null : version;

    private static bool IsRepositoryBacked(JsonNode plugin)
    {
        var kind = GetString(plugin, "kind");

        return kind.Equals("repository-skills", StringComparison.OrdinalIgnoreCase)
            || kind.Equals("repository-canvases", StringComparison.OrdinalIgnoreCase);
    }

    private static string? ExistingRepositoryPath(JsonNode plugin)
    {
        var repoPath = GetString(plugin, "repoPath");
        if (string.IsNullOrWhiteSpace(repoPath))
        {
            return null;
        }

        var expanded = ResolveConfiguredPath(repoPath);

        return Directory.Exists(expanded) ? expanded : null;
    }

    private static async Task<string> RefreshRepositorySourceAsync(JsonNode plugin, CommandLog log, CancellationToken ct)
    {
        var source = GetRequiredString(plugin, "source");
        var repoPath = ResolveConfiguredPath(GetRequiredString(plugin, "repoPath"));
        if (Directory.Exists(repoPath))
        {
            var pull = await RunAsync("git", ["-C", repoPath, "pull", "--ff-only"], log, ct).ConfigureAwait(false);
            return pull.ExitCode == 0 ? "source refreshed" : log.Failure(ToolDisplayName(plugin), pull);
        }

        Directory.CreateDirectory(Path.GetDirectoryName(repoPath) ?? Environment.CurrentDirectory);
        var clone = await RunAsync("git", ["clone", source, repoPath], log, ct).ConfigureAwait(false);
        return clone.ExitCode == 0 ? "source cloned" : log.Failure(ToolDisplayName(plugin), clone);
    }

    private static IEnumerable<JsonNode> GetArray(JsonNode root, string name) =>
        root[name]?.AsArray().Where(node => node is not null).Cast<JsonNode>() ?? [];

    private static JsonNode? FindToolNode(JsonNode root, string key)
    {
        if (key.StartsWith("plugin:", StringComparison.OrdinalIgnoreCase))
        {
            var name = key["plugin:".Length..];
            return GetArray(root, "plugins").FirstOrDefault(node => GetString(node, "name").Equals(name, StringComparison.OrdinalIgnoreCase));
        }

        // Resolved through the abstraction's reader rather than against a
        // packageId, because that is where the rule about which property
        // identifies an entry lives: a command-registered server is addressed by
        // its name.
        if (key.StartsWith("mcp:", StringComparison.OrdinalIgnoreCase))
        {
            var id = key["mcp:".Length..];
            return GetArray(root, DevToolConfiguration.McpServersArrayName)
                .FirstOrDefault(node => DevToolConfiguration.ReadMcpServer(node) is { } server
                    && server.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
        }

        if (key.StartsWith("marketplace:", StringComparison.OrdinalIgnoreCase))
        {
            var name = key["marketplace:".Length..];
            return DevToolConfiguration.MarketplaceEntries(root)
                .FirstOrDefault(node => GetString(node, "name").Equals(name, StringComparison.OrdinalIgnoreCase));
        }

        // Ids are matched case-insensitively for the same reason the arrays above
        // are: a winget id and an extension id are both written by hand into a
        // catalog, and the marketplace's own casing of an extension id is not what
        // the CLI prints back.
        if (key.StartsWith("app:", StringComparison.OrdinalIgnoreCase))
        {
            var id = key["app:".Length..];
            return GetArray(root, DevToolConfiguration.ApplicationsArrayName)
                .FirstOrDefault(node => GetString(node, DevToolConfiguration.ApplicationIdName).Equals(id, StringComparison.OrdinalIgnoreCase));
        }

        if (key.StartsWith("cli:", StringComparison.OrdinalIgnoreCase))
        {
            var name = key["cli:".Length..];
            return GetArray(root, DevToolConfiguration.CliToolsArrayName)
                .FirstOrDefault(node => GetString(node, "name").Equals(name, StringComparison.OrdinalIgnoreCase));
        }

        return null;
    }

    // Read with the abstraction's tolerance rather than an indexer that throws
    // on a value node and a GetValue that throws on a number: the entries are
    // hand-written, and one odd value is one row's finding, not the list's.
    private static string GetString(JsonNode node, string name) => DevToolConfiguration.ReadString(node, name);

    private static string GetRequiredString(JsonNode node, string name) =>
        string.IsNullOrWhiteSpace(GetString(node, name))
            ? throw new InvalidOperationException($"The tool config entry is missing '{name}'.")
            : GetString(node, name);

    /// <summary>A boolean property, or false for one that is absent or not a boolean.</summary>
    private static bool GetBool(JsonNode node, string name) => node[name] is JsonValue value && value.TryGetValue<bool>(out var flag) && flag;

    private static string PluginKey(string name) => DevToolConfiguration.KeyFor(DevToolKind.Plugin, name);

    private static string MarketplaceKey(string name) => DevToolConfiguration.KeyFor(DevToolKind.Marketplace, name);

    /// <summary>What a failure message calls the row. The command is the last
    /// fallback rather than nothing at all: an MCP server that ships as no package
    /// and was never named still has to be named in the sentence reporting on
    /// it.</summary>
    private static string ToolDisplayName(JsonNode node) => GetString(node, "name") is { Length: > 0 } name
        ? name
        : GetString(node, "packageId") is { Length: > 0 } packageId ? packageId : GetString(node, "command");

    /// <summary>The two plugin kinds that are Copilot mechanisms and nothing else:
    /// one copies flat skill files into <c>~/.copilot/skills</c>, the other copies
    /// canvas extensions into <c>~/.copilot/extensions</c>. Neither has a Claude
    /// counterpart, so the Claude half of such an entry is skipped rather than
    /// attempted and failed.</summary>
    private static bool IsCopilotOnlyKind(string kind) =>
        kind.Equals("repository-skills", StringComparison.OrdinalIgnoreCase)
        || kind.Equals("repository-canvases", StringComparison.OrdinalIgnoreCase);

    private static string? ClaudePluginIdFor(JsonNode plugin, string name, string? defaultMarketplace) =>
        DevToolOutput.ClaudePluginId(
            name,
            GetString(plugin, "claudeName"),
            GetString(plugin, "claudeMarketplace"),
            defaultMarketplace);

    /// <summary>What Claude registers the MCP server under. The <c>claude</c>
    /// section's own name when it has one, and the entry's otherwise — the two
    /// differ often enough (Copilot's <c>jsdotnet-project-guidelines</c> is
    /// Claude's <c>jsdotnet-coding-guidelines</c>) that the fallback is the
    /// exception rather than the rule.</summary>
    private static string ClaudeServerName(JsonNode server, JsonNode claude) =>
        GetString(claude, "name") is { Length: > 0 } name ? name : GetString(server, "name");

    private static string[] ClaudeServerArgs(JsonNode claude) =>
        [.. DevToolConfiguration.ReadStrings(claude, "args").Where(value => !string.IsNullOrWhiteSpace(value))];

    /// <summary>
    /// Which Copilot CLI this machine has, or nothing when it has neither.
    ///
    /// <para>Null rather than an optimistic fall back to <c>gh</c>: a machine with
    /// no Copilot at all would otherwise run every Copilot command against a
    /// <c>gh</c> that is not there either, and each row would report the resulting
    /// "file not found" as though it were that plugin's own problem.</para>
    /// </summary>
    private static async Task<(string Command, string[] Prefix)?> ResolveCopilotCliAsync(CommandLog log, CancellationToken ct)
    {
        var copilot = await RunAsync("copilot", ["--version"], log, ct).ConfigureAwait(false);
        if (copilot.ExitCode == 0)
        {
            return ("copilot", []);
        }

        var gh = await RunAsync("gh", ["--version"], log, ct).ConfigureAwait(false);

        return gh.ExitCode == 0 ? ("gh", ["copilot"]) : null;
    }

    /// <summary>
    /// Which Claude CLI this machine has, or <see langword="null"/>: PATH first, as a shell resolves it
    /// (<c>claude.cmd</c>, <c>claude.exe</c>, <c>claude</c>), then the Claude desktop app's copy under
    /// <c>%APPDATA%\Claude\claude-code\&lt;version&gt;</c>, newest first, a non-version folder last.
    /// </summary>
    private static async Task<string?> ResolveClaudeCliAsync(CommandLog log, CancellationToken ct)
    {
        foreach (var candidate in new[] { "claude.cmd", "claude.exe", "claude" })
        {
            var probe = await RunAsync(candidate, ["--version"], log, ct).ConfigureAwait(false);
            if (probe.ExitCode == 0)
            {
                return candidate;
            }
        }

        var bundledRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Claude", "claude-code");
        if (!Directory.Exists(bundledRoot))
        {
            return null;
        }

        return new DirectoryInfo(bundledRoot)
            .GetDirectories()
            .OrderByDescending(directory => Version.TryParse(directory.Name, out var version) ? version : new Version(0, 0, 0))
            .Select(directory => Path.Combine(directory.FullName, "claude.exe"))
            .FirstOrDefault(File.Exists);
    }

    /// <summary>A command the catalog declared, run the way it declared it — the
    /// shell wrapper and the reader both come from the spec, so a caller never has
    /// to remember that <c>code</c> is a <c>.cmd</c> or that <c>wsl</c> answers in
    /// UTF-16.</summary>
    private static Task<CommandResult> RunAsync(DevToolCommandSpec spec, CommandLog log, CancellationToken ct, TimeSpan? timeout = null) =>
        RunAsync(spec.FileName, spec.LaunchArguments, log, ct, timeout, spec.OutputEncoding);

    /// <summary>
    /// One child process, its output, and every way that can fail turned into a
    /// <see cref="CommandResult"/> rather than an exception.
    /// </summary>
    /// <param name="timeout">How long to wait once the launch holds its slot; defaults to the log's
    /// <see cref="CommandLog.Timeout"/>, and an install passes <see cref="InstallTimeout"/>.</param>
    /// <param name="encoding">How to read the redirected streams; defaults to UTF-8, which winget writes and <c>wsl.exe</c> does not.</param>
    /// <param name="workingDirectory">Where to ask from, or <see langword="null"/> to inherit; see <see cref="RunClaudeMcpAsync"/>.</param>
    private static async Task<CommandResult> RunAsync(
        string fileName,
        IReadOnlyList<string> arguments,
        CommandLog log,
        CancellationToken ct,
        TimeSpan? timeout = null,
        Encoding? encoding = null,
        string? workingDirectory = null)
    {
        var launch = new DevToolProcessLaunch(fileName, arguments, encoding ?? Encoding.UTF8, workingDirectory);
        var budget = timeout ?? log.Timeout;

        // A claude launch waits for its lane before it asks for a slot, so one
        // queued behind another claude holds no slot the other CLIs could use.
        var lane = IsClaudeCli(fileName) ? log.ClaudeLane : null;
        if (lane is not null)
        {
            await lane.WaitAsync(ct).ConfigureAwait(false);
        }

        CommandResult result;
        try
        {
            // The slot is taken per launch and never per row. A row holds none
            // while it waits on a fetch another row started, or between its own
            // two git reads, so a listing whose every slot belonged to a row could
            // never sit waiting on itself. The deadline starts once the slot is
            // held: time spent queued behind other probes is not this command
            // being slow.
            if (log.Throttle is { } throttle)
            {
                await throttle.WaitAsync(ct).ConfigureAwait(false);
            }

            try
            {
                result = await LaunchAsync(launch, budget, log.Runner, ct).ConfigureAwait(false);
            }
            finally
            {
                log.Throttle?.Release();
            }
        }
        finally
        {
            lane?.Release();
        }

        log.Record(fileName, arguments, result);

        return result;
    }

    /// <summary>One launch under its deadline, with every way that can fail but
    /// the caller's own cancellation turned into a <see cref="CommandResult"/>.</summary>
    private static async Task<CommandResult> LaunchAsync(
        DevToolProcessLaunch launch,
        TimeSpan budget,
        IDevToolProcessRunner runner,
        CancellationToken ct)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(budget);

        try
        {
            var ran = await runner.RunAsync(launch, deadline.Token).ConfigureAwait(false);

            return new CommandResult(ran.ExitCode, ran.Output, ran.Error);
        }
        catch (Win32Exception ex)
        {
            // A CLI that is not on this machine is an ordinary answer, not a
            // crash. Probing for one is how both CLIs are discovered, and letting
            // Windows' "file not found" escape would take the whole listing down
            // over a host the operator may simply not use. It is recorded like any
            // other command so the log still shows what was looked for.
            //
            // It is also how a .cmd shim launched directly fails — "not a valid
            // application for this OS platform" — which is why a spec that names
            // one asks for the shell instead of relying on this.
            return new CommandResult(CommandNotFound, string.Empty, ex.Message);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            // Only one of the two cancellations is reported. A caller that
            // cancelled gets its exception back, while a deadline that fired
            // becomes a result, because a hung CLI is a row that could not be
            // checked rather than a tools pane that has stopped existing. The
            // runner has stopped the process tree either way.
            return new CommandResult(
                CommandTimedOut,
                string.Empty,
                $"Timed out after {budget.TotalSeconds:0} seconds and the process was stopped.");
        }
    }

    /// <summary>Whether a launch is the Claude CLI, under whichever name
    /// <see cref="ResolveClaudeCliAsync"/> found it — the PATH shim, the
    /// executable, the bare name, or the copy the desktop app ships.</summary>
    private static bool IsClaudeCli(string fileName) =>
        Path.GetFileNameWithoutExtension(fileName).Equals("claude", StringComparison.OrdinalIgnoreCase);

    private static string ResolveConfiguredPath(string path) => Environment.ExpandEnvironmentVariables(path);

    private sealed record CommandResult(int ExitCode, string Output, string Error);

    /// <summary>
    /// What one call to <see cref="ListAsync" /> or one action ran, collected so the pane can show it,
    /// and passed by hand, so a method that runs a process says so in its signature.
    /// </summary>
    /// <remarks>The one exit: everything that turns process output into text a person sees, the
    /// <see cref="Failure"/> sentence included, is on this type, which owns the secrets it masks.</remarks>
    private sealed class CommandLog
    {
        /// <summary>How much of one command's output survives. A <c>git clone</c>
        /// prints progress by the screenful and this text goes straight into a
        /// pane, so the tail is dropped rather than handed to the renderer.</summary>
        private const int OutputLimit = 4000;

        private readonly List<DevToolCommand> _commands = [];

        /// <summary>The log an action uses: no bound, because
        /// an action runs its commands one after another anyway, each held to
        /// <see cref="ProbeTimeout"/> unless it passes a budget of its own.</summary>
        /// <param name="runner">What starts each process.</param>
        public CommandLog(IDevToolProcessRunner runner)
            : this(runner, throttle: null, claudeLane: null, ProbeTimeout, new HashSet<string>(StringComparer.Ordinal))
        {
        }

        /// <summary>The log a listing uses, which is also the listing's whole
        /// context: what starts a process, how many may run at once, and how long
        /// one may take.
        ///
        /// <para>Carried here rather than as three more parameters because every
        /// method that launches anything already takes this log — that is the
        /// point of passing it by hand, see the type's own remarks — so the
        /// runner and the bound reach every launch through the one parameter that
        /// already does.</para></summary>
        public CommandLog(IDevToolProcessRunner runner, SemaphoreSlim? throttle, SemaphoreSlim? claudeLane, TimeSpan timeout)
            : this(runner, throttle, claudeLane, timeout, new HashSet<string>(StringComparer.Ordinal))
        {
        }

        private CommandLog(IDevToolProcessRunner runner, SemaphoreSlim? throttle, SemaphoreSlim? claudeLane, TimeSpan timeout, HashSet<string> secrets)
        {
            Runner = runner;
            Throttle = throttle;
            ClaudeLane = claudeLane;
            Timeout = timeout;
            _secrets = secrets;
        }

        /// <summary>What starts every process this log records.</summary>
        public IDevToolProcessRunner Runner { get; }

        /// <summary>How many launches may be in flight at once across this log and
        /// every child of it, or nothing for no bound.</summary>
        public SemaphoreSlim? Throttle { get; }

        /// <summary>
        /// The one lane every <c>claude</c> launch takes, or nothing for no lane.
        ///
        /// <para>The Claude CLI rewrites its own state file as it starts and as it
        /// pulls a marketplace, and nothing says two of it are safe against each
        /// other, so one <c>claude</c> runs at a time while the other CLIs run
        /// beside it under <see cref="Throttle"/>.</para>
        /// </summary>
        public SemaphoreSlim? ClaudeLane { get; }

        /// <summary>How long a launch that names no budget of its own may take.</summary>
        public TimeSpan Timeout { get; }

        /// <summary>
        /// A log for one unit of a listing that runs beside the others: its own list, merged back with
        /// <see cref="Append"/> in declared order. The runner, the bound and the redaction set are shared,
        /// so a value masked anywhere is masked everywhere.
        /// </summary>
        public CommandLog Child() => new(Runner, Throttle, ClaudeLane, Timeout, _secrets);

        /// <summary>Takes a finished child's commands, in the order it recorded
        /// them. See <see cref="Child"/>.</summary>
        public void Append(CommandLog child) => _commands.AddRange(child._commands);

        /// <inheritdoc cref="Append(CommandLog)" />
        public void Append(IEnumerable<CommandLog> children)
        {
            foreach (var child in children)
            {
                Append(child);
            }
        }

        /// <summary>The values nothing this log produces may carry — a token this app minted for the
        /// action, and every header value the entry declares. Seeded before the first command is
        /// recorded, as <see cref="Captured"/> masks at record time.</summary>
        private readonly HashSet<string> _secrets;

        public IReadOnlyList<DevToolCommand> Commands => _commands;

        /// <summary>Keeps one value out of everything this log produces from here
        /// on — the command line, whatever the command printed, and the sentence
        /// a failure is reported with.
        ///
        /// <para>By value rather than by pattern, which is <see cref="DevToolOutput.Redact"/>'s
        /// own reasoning: the token arrives on the command line joined into a
        /// <c>--header</c> argument and comes back in the <c>Headers:</c> block
        /// the CLI echoes, and a rule written against either of those spellings
        /// stops working — silently — the day the CLI changes one.</para></summary>
        public void Redact(string? secret)
        {
            if (!string.IsNullOrWhiteSpace(secret))
            {
                _secrets.Add(secret);
            }
        }

        public void Record(string fileName, IReadOnlyList<string> arguments, CommandResult result) =>
            _commands.Add(new DevToolCommand(Describe(fileName, arguments), result.ExitCode, Captured(result)));

        /// <summary>Something that happened without a process behind it — an HTTP call, a config file
        /// rewritten in place — recorded so its failure is visible in the log. The description is
        /// masked as well as the output.</summary>
        public void RecordStep(string description, int exitCode, string output) =>
            _commands.Add(new DevToolCommand(
                DevToolOutput.Redact(description, _secrets),
                exitCode,
                Captured(new CommandResult(exitCode, output, string.Empty))));

        /// <summary>
        /// Why an action failed, in the words the process used, and safe to show.
        /// </summary>
        /// <remarks>
        /// On this type because process output is where a credential comes back. Standard error where
        /// there is any, else standard output; an exit code alone is the last resort, naming what failed.
        /// </remarks>
        public string Failure(string name, CommandResult result)
        {
            var details = string.IsNullOrWhiteSpace(result.Error) ? result.Output : result.Error;

            return string.IsNullOrWhiteSpace(details)
                ? $"{name} failed with exit code {result.ExitCode}."
                : DevToolOutput.Redact(details.Trim(), _secrets);
        }

        /// <summary>The command as something a reader could paste into a shell,
        /// which is the form they will want it in when they go to reproduce
        /// whatever just failed. Public because a failure sentence quotes one
        /// too — see <see cref="DescribeInstallFailure"/> — and a second join of
        /// the same strings somewhere else is a second place to forget the
        /// masking.</summary>
        public string Describe(string fileName, IReadOnlyList<string> arguments) =>
            DevToolOutput.Redact(
                string.Join(' ', new[] { Quoted(fileName) }.Concat(arguments.Select(Quoted))),
                _secrets);

        private static string Quoted(string value) =>
            value.Any(char.IsWhiteSpace) ? $"\"{value}\"" : value;

        private string Captured(CommandResult result)
        {
            // Standard error after standard output rather than interleaved: the
            // two streams were read separately and their real ordering was lost
            // at that point, so pretending to restore it would be a fiction.
            // Redacted before the truncation rather than after it, so a token in
            // the last hundred characters of a long output is masked whether or
            // not the tail survives.
            var combined = DevToolOutput.Redact(
                string.Join(
                    Environment.NewLine,
                    new[] { result.Output, result.Error }
                        .Select(stream => stream.TrimEnd())
                        .Where(stream => stream.Length > 0)),
                _secrets);

            return combined.Length <= OutputLimit
                ? combined
                : combined[..OutputLimit] + $"{Environment.NewLine}... output truncated at {OutputLimit} characters.";
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Failed to list Copilot plugins.")]
    private static partial void CopilotPluginListingFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Failed to list .NET tools.")]
    private static partial void DotNetToolListingFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The last tool run could not be kept.")]
    private static partial void LastToolRunNotKept(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Acknowledgement failed for {Key}.")]
    private static partial void AcknowledgementFailed(ILogger logger, Exception exception, string key);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not delete cached plugin version {Directory}.")]
    private static partial void CachedPluginVersionNotDeleted(ILogger logger, Exception exception, string directory);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not walk Claude's plugin cache at {Directory}.")]
    private static partial void PluginCacheNotWalked(ILogger logger, Exception exception, string directory);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Tool catalog edit failed.")]
    private static partial void ToolCatalogEditFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The old copies of the {Marketplace} marketplace's plugins could not be removed.")]
    private static partial void OldCopiesNotRemoved(ILogger logger, Exception exception, string marketplace);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Claude marketplace action failed for {Key}.")]
    private static partial void MarketplaceActionFailed(ILogger logger, Exception exception, string key);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Tool action failed for {Key}.")]
    private static partial void ToolActionFailed(ILogger logger, Exception exception, string key);
}
