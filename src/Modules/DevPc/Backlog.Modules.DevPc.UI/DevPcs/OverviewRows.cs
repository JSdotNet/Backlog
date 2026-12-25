using Backlog.Modules.DevPc.Contracts;

namespace Backlog.Modules.DevPc.UI.DevPcs;

/// <summary>What pressing a row's one button on the Overview does.</summary>
internal enum OverviewAct
{
    None,
    Confirm,
    Apply,
    OpenSetup,
    OpenGuide
}

/// <summary>One type of entry the Overview counts, lists and filters on.</summary>
/// <param name="Title">What it is called in the plural.</param>
/// <param name="Slug">Its stable name in the filter and the test ids.</param>
/// <param name="Tab">The Tool list tab that holds it.</param>
/// <param name="Holds">Whether a row is of this type.</param>
internal sealed record OverviewKind(string Title, string Slug, string Tab, Func<DevToolInfo, bool> Holds);

/// <summary>How the Overview reads the rows of the list: their type, whether they need something, what
/// that is and which button does it.</summary>
/// <remarks>Rule: .devbook/domain/dev-pc-management/requirements.md#requirement-every-row-on-the-overview-says-what-to-do</remarks>
internal static class OverviewRows
{
    public const string PluginSlug = "plugins";

    /// <summary>The types in the order the Overview draws them.</summary>
    public static readonly IReadOnlyList<OverviewKind> Kinds =
    [
        new("Plugins", PluginSlug, "plugins", tool => tool.Kind is DevToolKind.Plugin),
        new("Marketplaces", "marketplaces", "marketplaces", tool => tool.Kind is DevToolKind.Marketplace),
        new("Programs", "applications", "applications", tool => tool.Kind is DevToolKind.Application && tool is { ConfirmedByHand: false, IsSetting: false } && !IsExtension(tool)),
        new("PC settings", "pc-settings", "pc-settings", tool => tool.Kind is DevToolKind.Application && tool is { ConfirmedByHand: false, IsSetting: true } && !IsExtension(tool)),
        new("VS Code extensions", "extensions", "applications", IsExtension),
        new("MCP servers", "mcp-servers", "mcp-servers", tool => tool.Kind is DevToolKind.McpServer),
        new("Command lines", "cli-tools", "cli-tools", tool => tool.Kind is DevToolKind.CliTool),
        new("By hand", "checklist", "checklist", tool => tool.Kind is DevToolKind.Application && tool.ConfirmedByHand)
    ];

    public static bool IsExtension(DevToolInfo tool) =>
        tool.Kind is DevToolKind.Application && tool.Source == DevToolConfiguration.ProviderName(DevToolProvider.VsCodeExtension);

    /// <summary>Whether the row is drawn with the plugins of its repository.</summary>
    public static bool InPluginGroup(DevToolInfo tool) => tool.Kind is DevToolKind.Plugin or DevToolKind.Marketplace;

    /// <summary>Whether the row still wants something: outstanding, or a plugin a host has
    /// switched off or still holds while it is off for it.
    /// A setup step nothing can check is never one, as it runs only when the person ticks it.</summary>
    public static bool Needs(DevToolInfo tool) =>
        (tool.LeftoverHosts | tool.SwitchedOffHosts) is not DevToolHosts.None
        || (DevToolStates.IsOutstanding(DevToolStates.Of(tool)) && !IsOptionalStep(tool));

    /// <summary>A step whose script the list gives no check for.</summary>
    public static bool IsOptionalStep(DevToolInfo tool) =>
        tool is { Kind: DevToolKind.Application, CanInstall: false, Setup: { Script: not null, Check: null } };

    /// <summary>The one press the row offers, or <see cref="OverviewAct.None"/> when nothing here helps.</summary>
    public static (OverviewAct Act, string Label) ActOf(DevToolInfo tool) => DevToolStates.Of(tool) switch
    {
        DevToolState.NotConfirmed or DevToolState.Missing when !tool.CanInstall && tool.Setup?.Script is not null => (OverviewAct.OpenSetup, "Set up"),
        DevToolState.NotConfirmed => (OverviewAct.Confirm, "Done here"),
        DevToolState.Update => (OverviewAct.Apply, "Update"),
        DevToolState.Unknown when tool.UpdatesItself => (OverviewAct.Apply, "Update"),
        DevToolState.Missing when tool.CanInstall || tool.Kind is DevToolKind.Marketplace => (OverviewAct.Apply, "Install"),
        DevToolState.Missing when tool.Kind is DevToolKind.McpServer => (OverviewAct.Apply, "Add"),
        DevToolState.Missing => (OverviewAct.OpenGuide, "How to"),
        _ => (OverviewAct.None, string.Empty)
    };

    /// <summary>Where a row that is not a plugin stands, in one sentence.</summary>
    public static string LineOf(DevToolInfo tool) => DevToolStates.Of(tool) switch
    {
        DevToolState.Off => "Switched off for this PC.",
        DevToolState.Missing or DevToolState.NotConfirmed when IsOptionalStep(tool) => "A step you run when you need it. Dev PCs cannot tell whether it is done.",
        DevToolState.Update when tool.MarketplaceMoved => $"{tool.Status.Split(" · ", 2)[^1]}.",
        DevToolState.Update => $"Version {tool.InstalledVersion}, newest is {tool.AvailableVersion}.",
        DevToolState.Missing when tool.CanInstall || tool.Kind is DevToolKind.Marketplace or DevToolKind.McpServer => $"{Absent(tool)}.",
        DevToolState.Missing when tool.Setup?.Script is not null => $"{Absent(tool)}. Set up this PC does it.",
        DevToolState.Missing => $"{Absent(tool)}. Dev PCs cannot {(IsStep(tool) ? "do" : "install")} it.",
        DevToolState.NotConfirmed when tool.Setup?.Script is not null => "Set up this PC checks this and does it.",
        DevToolState.NotConfirmed => "Dev PCs cannot check this. Say when it is done.",
        DevToolState.Confirmed => "Done here.",
        _ when tool is { Kind: DevToolKind.McpServer, Installed: true } =>
            tool.HostStates.FirstOrDefault(state => state is { Host: DevToolHosts.Claude, Installed: true }) is { } claude ? $"{claude.Status}." : $"{tool.Status}.",
        DevToolState.Unknown when IsVersion(tool.InstalledVersion) => $"Version {tool.InstalledVersion}. The newest version is not known.",
        DevToolState.Unknown => tool.InstalledVersion == DevToolOutput.Installed ? "On this PC." : "Dev PCs could not check this.",
        _ when DevToolInfo.VersionDiffers(tool.InstalledVersion, tool.AvailableVersion) =>
            $"Version {tool.InstalledVersion}, newest is {tool.AvailableVersion}. Dev PCs cannot update it.",
        _ => IsVersion(tool.InstalledVersion) ? $"Version {tool.InstalledVersion}." : "On this PC."
    };

    /// <summary>Where a plugin stands on the hosts it is on for, and on those its Update takes it off.</summary>
    public static string PluginLineOf(DevToolInfo tool)
    {
        var parts = new List<string>();
        var on = tool.HostStates.Where(state => (tool.EnabledHosts & state.Host) is not DevToolHosts.None).ToList();
        var missing = on.Where(state => !state.Installed).ToList();
        var behind = on.Where(state => state is { Installed: true, Runnable: true, ReportsUpdate: true }).ToList();

        if (missing.Where(state => state.Runnable).Select(state => HostName(state.Host)).ToList() is { Count: > 0 } absent)
        {
            parts.Add($"Not in {Join(absent)} yet.");
        }

        if (missing.Any(state => !state.Runnable))
        {
            parts.Add($"Not in {Join([.. missing.Where(state => !state.Runnable).Select(state => HostName(state.Host))])} yet; Set up this PC installs it there.");
        }

        parts.AddRange(behind.Select(state => $"{HostName(state.Host)} has {state.InstalledVersion}, newest is {state.AvailableVersion}."));

        if (parts.Count == 0 && on.FirstOrDefault(state => IsVersion(state.InstalledVersion)) is { } current)
        {
            parts.Add($"Version {current.InstalledVersion}.");
        }

        if (tool.SwitchedOffHosts is not DevToolHosts.None)
        {
            parts.Add($"Switched off in {HostNames(tool.SwitchedOffHosts)}; Update switches it on.");
        }

        if (tool.LeftoverHosts is not DevToolHosts.None)
        {
            parts.Add($"Still in {HostNames(tool.LeftoverHosts)}; Update removes it there.");
        }

        parts.AddRange(tool.HostStates
            .Where(state => state.Installed && ((tool.EnabledHosts | tool.LeftoverHosts) & state.Host) is DevToolHosts.None)
            .Select(state => state.Runnable
                ? $"Also in {HostName(state.Host)} from somewhere else; Update leaves it."
                : $"Still in {HostName(state.Host)}; Set up this PC removes it there."));

        return parts.Count > 0 ? string.Join(" ", parts)
            : tool.ConfiguredEnabled || tool.HostStates.Count == 0 ? NotChecked(tool)
            : "Not on this PC.";
    }

    /// <summary>Why a plugin has no answer, which its status names after the headline.</summary>
    private static string NotChecked(DevToolInfo tool) =>
        tool.Status.Split(" · ", 2) is [_, var why] ? $"{why}." : "Dev PCs could not check this.";

    /// <summary>"10 on, 3 off. Update installs 1, updates 2 and removes 3."</summary>
    public static string GroupLineOf(DevToolPluginGroup group)
    {
        var on = group.Plugins.Count(tool => tool.ConfiguredEnabled);
        var counts = $"{on} on, {group.Plugins.Count - on} off.";
        if (group.Plugins.Any(tool => tool.ManagedByScript is not null)) return $"{counts} The AI tools step of Set up this PC manages them.";

        var acts = new List<string>();
        if (group.Marketplaces.Any(tool => !tool.Installed)) acts.Add("adds the marketplace");
        if (group.Marketplaces.Any(tool => tool is { Installed: true, MarketplaceMoved: true })) acts.Add("follows the moved marketplace");
        if (group.Plugins.Count(tool => tool.CanInstall) is > 0 and var installs) acts.Add($"installs {installs}");
        if (group.Plugins.Count(tool => tool is { CanUpdate: true, CanInstall: false }) is > 0 and var updates) acts.Add($"updates {updates}");
        if (group.Plugins.Count(tool => tool.SwitchedOffHosts is not DevToolHosts.None) is > 0 and var switches) acts.Add($"switches on {switches}");
        if (group.Plugins.Count(tool => tool.LeftoverHosts is not DevToolHosts.None) is > 0 and var removals) acts.Add($"removes {removals}");

        return acts.Count == 0 ? $"{counts} Nothing to update." : $"{counts} Update {Join(acts)}.";
    }

    /// <summary>"Claude and herdr".</summary>
    public static string HostNames(DevToolHosts hosts) =>
        Join([.. Enum.GetValues<DevToolHosts>()
            .Where(host => host is DevToolHosts.Copilot or DevToolHosts.Claude or DevToolHosts.ClaudeDesktop or DevToolHosts.Herdr && hosts.HasFlag(host))
            .Select(HostName)]);

    private static string HostName(DevToolHosts host) => host switch
    {
        DevToolHosts.Copilot => "Copilot",
        DevToolHosts.Claude => "Claude",
        DevToolHosts.ClaudeDesktop => "Claude Desktop",
        DevToolHosts.Herdr => "herdr",
        _ => host.ToString()
    };

    /// <summary>Whether the row is a step on this PC rather than something installed.</summary>
    private static bool IsStep(DevToolInfo tool) => tool.IsSetting || tool.Source == DevToolConfiguration.ProviderName(DevToolProvider.Command);

    private static string Absent(DevToolInfo tool) => IsStep(tool) ? "Not done yet" : "Not on this PC";

    private static bool IsVersion(string version) => version.Any(char.IsAsciiDigit);

    private static string Join(IReadOnlyList<string> parts) =>
        parts.Count < 2 ? string.Concat(parts) : $"{string.Join(", ", parts.Take(parts.Count - 1))} and {parts[^1]}";
}
