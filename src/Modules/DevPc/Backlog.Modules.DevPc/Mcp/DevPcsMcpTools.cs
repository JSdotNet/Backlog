using System.ComponentModel;
using System.Text.Json;
using System.Text.Json.Nodes;

using Backlog.Modules.DevPc.Contracts;
using Backlog.Modules.DevPc.Extensions;

using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace Backlog.Modules.DevPc.Mcp;

/// <summary>
/// The tools Dev PCs' own MCP server serves (local ADR 0103 §6): the list's entries per kind and
/// per host with each one's state on this PC, this PC's status, a step's output from the last run,
/// and adding, changing and removing a list entry through <see cref="DevPcsListEditor"/>. None of
/// them installs, updates, switches a tool on or off, or runs a setup step: those stay a click in
/// the app, and <see cref="Names"/> is the whole set.
/// </summary>
/// <param name="tools">The tools service over the list the app has open.</param>
/// <param name="list">That list's last read.</param>
/// <param name="folders">Where this PC's own choices are kept.</param>
[McpServerToolType]
public sealed class DevPcsMcpTools(IDevToolService tools, IDevPcsToolList list, DevPcsFolders folders)
{
    internal const string ListEntries = "list_entries";
    internal const string ReadStatus = "read_status";
    internal const string ReadStepOutput = "read_step_output";
    internal const string AddEntry = "add_entry";
    internal const string ChangeEntry = "change_entry";
    internal const string RemoveEntry = "remove_entry";

    /// <summary>Every tool the server serves.</summary>
    public static IReadOnlyList<string> Names { get; } = [ListEntries, ReadStatus, ReadStepOutput, AddEntry, ChangeEntry, RemoveEntry];

    private readonly DevPcsListEditor _editor = new(list, folders);

    [McpServerTool(Name = ListEntries, Title = "List the tool list's entries", ReadOnly = true, Idempotent = true, Destructive = false, OpenWorld = false)]
    [Description(
        "Lists the entries of the tool list Dev PCs has open, with each entry's state on this PC: current, update, missing, off, "
        + "confirmed, not-confirmed or unknown. Narrow it by kind and by host. Answers where the list came from, whether it can be "
        + "edited (only a list read from a checkout can), and its stamp: pass that stamp to add_entry, change_entry or remove_entry. "
        + "Reading the states checks this PC, which can take a while; it installs and changes nothing.")]
    public async Task<DevPcsEntriesPayload> ListAsync(
        [Description("Optional. One kind: plugin, mcp-server, marketplace, application or cli-tool.")]
        string? kind = null,
        [Description("Optional. One host: copilot, claude, claude-desktop or herdr.")]
        string? host = null,
        CancellationToken cancellationToken = default)
    {
        var kindFilter = kind is null ? (DevToolKind?)null : ParseKind(kind);
        var hostFilter = host is null ? DevToolHosts.None : ParseHost(host);

        var (reading, stamp, catalog) = await PeekAsync(cancellationToken).ConfigureAwait(false);

        var entries = catalog.Tools
            .Where(tool => kindFilter is not { } wanted || tool.Kind == wanted)
            .Where(tool => hostFilter is DevToolHosts.None || (tool.Hosts & hostFilter) != DevToolHosts.None)
            .Select(EntryOf)
            .ToList();

        return new DevPcsEntriesPayload(
            OriginName(reading.Origin),
            reading.Found && catalog.CanEditCatalog,
            stamp,
            reading.Message,
            entries);
    }

    [McpServerTool(Name = ReadStatus, Title = "Read this PC's status", ReadOnly = true, Idempotent = true, Destructive = false, OpenWorld = false)]
    [Description(
        "Reads this PC's status: where the tool list came from and when, how many entries are in each state, how many need "
        + "something done per kind, and the last run (an Update all, an Update, an Install or a Clear stale cache) with its steps. "
        + "It checks this PC and installs or changes nothing.")]
    public async Task<DevPcsStatusPayload> StatusAsync(CancellationToken cancellationToken = default)
    {
        var (reading, stamp, catalog) = await PeekAsync(cancellationToken).ConfigureAwait(false);
        var states = catalog.Tools.Select(tool => (tool.Kind, State: DevToolStates.Of(tool))).ToList();
        var lastRun = await tools.ReadLastRunAsync(cancellationToken).ConfigureAwait(false);

        return new DevPcsStatusPayload(
            DevPcsComposition.ThisPc.Name,
            new DevPcsListPayload(
                OriginName(reading.Origin),
                reading.Found && reading.CanEdit,
                reading.ReadAt,
                catalog.Tools.Count,
                reading.Message,
                stamp),
            states
                .GroupBy(item => StateName(item.State))
                .ToDictionary(group => group.Key, group => group.Count(), StringComparer.Ordinal),
            states
                .Where(item => DevToolStates.IsOutstanding(item.State))
                .GroupBy(item => KindName(item.Kind))
                .ToDictionary(group => group.Key, group => group.Count(), StringComparer.Ordinal),
            lastRun is null ? null : RunOf(lastRun));
    }

    [McpServerTool(Name = ReadStepOutput, Title = "Read a step's output", ReadOnly = true, Idempotent = true, Destructive = false, OpenWorld = false)]
    [Description(
        "Reads the output of the last run on this PC: one step by the entry's name, how it ended and the versions it went "
        + "between, and the run's transcript, every command it ran and what each printed, with secrets masked. Without a step, "
        + "the whole run. Only the last run is kept.")]
    public async Task<DevPcsStepOutputPayload> StepOutputAsync(
        [Description("Optional. The step's name as read_status lists it, such as \"GitHub CLI\".")]
        string? step = null,
        CancellationToken cancellationToken = default)
    {
        var run = await tools.ReadLastRunAsync(cancellationToken).ConfigureAwait(false)
            ?? throw new McpException("No run has finished on this PC yet, so there is no output to read.");

        DevPcsStepPayload? found = null;
        if (!string.IsNullOrWhiteSpace(step))
        {
            var match = run.Steps.FirstOrDefault(candidate => candidate.Name.Equals(step.Trim(), StringComparison.OrdinalIgnoreCase))
                ?? throw new McpException(
                    $"The last run has no step \"{step.Trim()}\". Its steps are: {(run.Steps.Count == 0 ? "none" : string.Join(", ", run.Steps.Select(candidate => candidate.Name)))}.");

            found = StepOf(match);
        }

        return new DevPcsStepOutputPayload(RunOf(run), found, run.Transcript);
    }

    [McpServerTool(Name = AddEntry, Title = "Add an entry to the tool list", ReadOnly = false, Idempotent = false, Destructive = false, OpenWorld = false)]
    [Description(
        "Adds one entry to the tool list, written as the list writes its entries, such as {\"id\": \"Git.Git\", \"name\": \"Git\", "
        + "\"provider\": \"winget\", \"enabled\": true} for an application. Only a list read from a checkout can be edited, an entry "
        + "never holds a secret (name a ${VARIABLE} instead), and the change is refused when the list changed since list_entries "
        + "answered expectedStamp. It installs nothing: installing stays a click in Dev PCs. Answers the new row's key and the "
        + "list's new stamp.")]
    public Task<DevPcsListEdit> AddAsync(
        [Description("The entry's kind: plugin, mcp-server, marketplace, application or cli-tool.")]
        string kind,
        [Description("The entry, as a JSON object in the list's own format.")]
        JsonElement entry,
        [Description("The stamp list_entries answered.")]
        string expectedStamp,
        CancellationToken cancellationToken = default) =>
        WriteAsync(() => _editor.AddAsync(ParseKind(kind), ObjectOf(entry), expectedStamp, cancellationToken));

    [McpServerTool(Name = ChangeEntry, Title = "Change an entry of the tool list", ReadOnly = false, Idempotent = true, Destructive = false, OpenWorld = false)]
    [Description(
        "Replaces one entry of the tool list, in place, with the entry given, which carries every property the entry is to keep. "
        + "The same rules as add_entry: a list read from a checkout, no secret, and the stamp list_entries answered. A plugin entry "
        + "cannot be changed while the list's AI tools step manages the plugins. It installs "
        + "and updates nothing. Answers the row's key, which changes when the entry's id does, and the list's new stamp.")]
    public Task<DevPcsListEdit> ChangeAsync(
        [Description("The entry's key as list_entries answered it, such as app:Git.Git.")]
        string key,
        [Description("The whole entry as it is to read, as a JSON object in the list's own format.")]
        JsonElement entry,
        [Description("The stamp list_entries answered.")]
        string expectedStamp,
        CancellationToken cancellationToken = default) =>
        WriteAsync(() => _editor.ChangeAsync(ValidKey(key), ObjectOf(entry), expectedStamp, cancellationToken));

    [McpServerTool(Name = RemoveEntry, Title = "Remove an entry from the tool list", ReadOnly = false, Idempotent = false, Destructive = true, OpenWorld = false)]
    [Description(
        "Removes one entry from the tool list. Only a list read from a checkout can be edited, and the change is refused when the "
        + "list changed since list_entries answered expectedStamp, or when the entry is a plugin and the list's AI tools step "
        + "manages the plugins. It uninstalls nothing. Answers the list's new stamp.")]
    public Task<DevPcsListEdit> RemoveAsync(
        [Description("The entry's key as list_entries answered it, such as app:Git.Git.")]
        string key,
        [Description("The stamp list_entries answered.")]
        string expectedStamp,
        CancellationToken cancellationToken = default) =>
        WriteAsync(() => _editor.RemoveAsync(ValidKey(key), expectedStamp, cancellationToken));

    private static async Task<DevPcsListEdit> WriteAsync(Func<Task<DevPcsListEdit>> write)
    {
        try
        {
            return await write().ConfigureAwait(false);
        }
        catch (DevPcsListRefusal refusal)
        {
            throw new McpException(refusal.Message, refusal);
        }
    }

    private static DevPcsEntryPayload EntryOf(DevToolInfo tool)
    {
        var state = DevToolStates.Of(tool);

        return new DevPcsEntryPayload(
            tool.Key,
            KindName(tool.Kind),
            tool.Name,
            tool.Source,
            HostNames(tool.Hosts),
            HostNames(tool.EnabledHosts),
            StateName(state),
            DevToolStates.IsOutstanding(state),
            tool.InstalledVersion,
            tool.AvailableVersion,
            tool.Status,
            tool.Group,
            tool.HostStates
                .Select(hostState => new DevPcsHostStatePayload(
                    HostNames(hostState.Host).FirstOrDefault() ?? string.Empty,
                    hostState.Installed,
                    hostState.InstalledVersion,
                    hostState.AvailableVersion,
                    hostState.Status))
                .ToList());
    }

    private static DevPcsRunPayload RunOf(DevToolLastRun run) => new(
        run.Kind switch
        {
            DevToolRunKind.UpdateAll => "update-all",
            DevToolRunKind.Update => "update",
            DevToolRunKind.Install => "install",
            DevToolRunKind.ClearStaleCache => "clear-stale-cache"
        },
        run.StartedAt,
        run.FinishedAt,
        OutcomeName(run.Outcome),
        run.Steps.Select(StepOf).ToList());

    private static DevPcsStepPayload StepOf(DevToolRunStep step) =>
        new(step.Name, step.FromVersion, step.ToVersion, OutcomeName(step.Outcome), step.Duration.TotalSeconds);

    private static string OutcomeName(DevToolRunOutcome outcome) => outcome switch
    {
        DevToolRunOutcome.Succeeded => "succeeded",
        DevToolRunOutcome.Failed => "failed",
        DevToolRunOutcome.PartlyFailed => "partly-failed"
    };

    /// <summary>The rows and the stamp to edit them by, empty when there is no list. The stamp is taken
    /// before the rows, so a list that changes in between is refused rather than overwritten.</summary>
    private async Task<(ToolListReading Reading, string Stamp, DevToolCatalog Catalog)> PeekAsync(CancellationToken ct)
    {
        var reading = list.Current ?? await list.ReloadAsync(ct).ConfigureAwait(false);
        var stamp = reading.CatalogPath is { } path ? DevToolConfiguration.StampOf(path) : string.Empty;

        return (reading, stamp, await list.PeekAsync(ct).ConfigureAwait(false));
    }

    private static string OriginName(ToolListOrigin? origin) => origin switch
    {
        ToolListOrigin.GitHub => "github",
        ToolListOrigin.Checkout => "checkout",
        ToolListOrigin.OfflineCopy => "offline-copy",
        _ => "none"
    };

    internal static string KindName(DevToolKind kind) => kind switch
    {
        DevToolKind.Plugin => "plugin",
        DevToolKind.McpServer => "mcp-server",
        DevToolKind.Marketplace => "marketplace",
        DevToolKind.Application => "application",
        DevToolKind.CliTool => "cli-tool"
    };

    internal static string StateName(DevToolState state) => state switch
    {
        DevToolState.Current => "current",
        DevToolState.Update => "update",
        DevToolState.Missing => "missing",
        DevToolState.Off => "off",
        DevToolState.Confirmed => "confirmed",
        DevToolState.NotConfirmed => "not-confirmed",
        DevToolState.Unknown => "unknown"
    };

    private static readonly (DevToolHosts Host, string Name)[] Hosts =
    [
        (DevToolHosts.Copilot, "copilot"),
        (DevToolHosts.Claude, "claude"),
        (DevToolHosts.ClaudeDesktop, "claude-desktop"),
        (DevToolHosts.Herdr, "herdr")
    ];

    private static List<string> HostNames(DevToolHosts hosts) =>
        Hosts.Where(item => (hosts & item.Host) != DevToolHosts.None).Select(item => item.Name).ToList();

    internal static DevToolKind ParseKind(string kind) => kind.Trim().ToLowerInvariant() switch
    {
        "plugin" or "plugins" => DevToolKind.Plugin,
        "mcp-server" or "mcp" or "mcpserver" or "mcp-servers" => DevToolKind.McpServer,
        "marketplace" or "marketplaces" => DevToolKind.Marketplace,
        "application" or "app" or "applications" => DevToolKind.Application,
        "cli-tool" or "cli" or "clitool" or "cli-tools" => DevToolKind.CliTool,
        _ => throw new McpException($"\"{kind}\" is not a kind. Name one of plugin, mcp-server, marketplace, application or cli-tool.")
    };

    private static DevToolHosts ParseHost(string host) =>
        Hosts.FirstOrDefault(item => item.Name.Equals(host.Trim(), StringComparison.OrdinalIgnoreCase)) is { Name: not null } found
            ? found.Host
            : throw new McpException($"\"{host}\" is not a host. Name one of copilot, claude, claude-desktop or herdr.");

    private static string ValidKey(string key)
    {
        try
        {
            DevToolConfiguration.ParseKey(key.Trim());
            return key.Trim();
        }
        catch (ArgumentException)
        {
            throw new McpException($"\"{key}\" is not an entry's key. Use the key list_entries answered, such as app:Git.Git.");
        }
    }

    private static JsonObject ObjectOf(JsonElement entry) =>
        entry.ValueKind is JsonValueKind.Object && JsonNode.Parse(entry.GetRawText()) is JsonObject value
            ? value
            : throw new McpException("The entry is a JSON object, written as the list writes its entries.");
}

/// <summary>What <c>list_entries</c> answers.</summary>
public sealed record DevPcsEntriesPayload(string Origin, bool CanEdit, string Stamp, string Message, IReadOnlyList<DevPcsEntryPayload> Entries);

/// <summary>One entry and where it stands on this PC.</summary>
public sealed record DevPcsEntryPayload(
    string Key,
    string Kind,
    string Name,
    string? Source,
    IReadOnlyList<string> Hosts,
    IReadOnlyList<string> EnabledHosts,
    string State,
    bool NeedsAction,
    string InstalledVersion,
    string AvailableVersion,
    string Status,
    string? Group,
    IReadOnlyList<DevPcsHostStatePayload> HostStates);

/// <summary>What one host answered about an entry.</summary>
public sealed record DevPcsHostStatePayload(string Host, bool Installed, string InstalledVersion, string AvailableVersion, string Status);

/// <summary>What <c>read_status</c> answers.</summary>
public sealed record DevPcsStatusPayload(
    string Pc,
    DevPcsListPayload List,
    IReadOnlyDictionary<string, int> States,
    IReadOnlyDictionary<string, int> NeedsActionPerKind,
    DevPcsRunPayload? LastRun);

/// <summary>The list Dev PCs has open.</summary>
public sealed record DevPcsListPayload(string Origin, bool CanEdit, DateTimeOffset? ReadAt, int Entries, string Message, string Stamp);

/// <summary>A finished run.</summary>
public sealed record DevPcsRunPayload(string Kind, DateTimeOffset StartedAt, DateTimeOffset FinishedAt, string Outcome, IReadOnlyList<DevPcsStepPayload> Steps);

/// <summary>One step of a run.</summary>
public sealed record DevPcsStepPayload(string Name, string? FromVersion, string? ToVersion, string Outcome, double Seconds);

/// <summary>What <c>read_step_output</c> answers.</summary>
public sealed record DevPcsStepOutputPayload(DevPcsRunPayload Run, DevPcsStepPayload? Step, string Transcript);
