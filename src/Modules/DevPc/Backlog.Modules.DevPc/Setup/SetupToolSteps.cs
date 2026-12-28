using Backlog.Modules.DevPc.Contracts;

namespace Backlog.Modules.DevPc.Setup;

/// <summary>
/// The few steps the list's marketplaces, plugins, MCP servers and command-line tools become in a setup run:
/// one per plugin repository, one for the servers and one for the command-line tools.
/// </summary>
/// <remarks>Rule: .devbook/domain/dev-pc-management/requirements.md#requirement-the-review-shows-the-ai-tools-as-a-few-steps</remarks>
internal static class SetupToolSteps
{
    /// <summary>The key of the step that registers the MCP servers.</summary>
    public const string McpServersKey = "mcp-servers";

    /// <summary>The key of the step that installs the command-line tools.</summary>
    public const string CliToolsKey = "cli-tools";

    /// <summary>One such step before its needs are resolved.</summary>
    /// <param name="Key">The step's key.</param>
    /// <param name="Name">The step's name.</param>
    /// <param name="Rows">Every row it is about, in the order it acts on them.</param>
    /// <param name="Taken">The rows the run acts on; empty when nothing is left to do.</param>
    /// <param name="ToCome">The keys of the missing programs its rows need, without which the listing may not know them.</param>
    public sealed record Draft(string Key, string Name, IReadOnlyList<DevToolInfo> Rows, IReadOnlyList<DevToolInfo> Taken, IReadOnlyList<string> ToCome)
    {
        /// <summary>Whether every row that is on here was found in place, so the step is done already; not while a
        /// command-line tool the person installs by hand is missing.</summary>
        public bool InPlace => Taken.Count == 0
            && Rows.Any(IsOn)
            && Rows.Where(IsOn).All(IsInPlace)
            && !Rows.Any(row => row.Kind is DevToolKind.CliTool && DevToolStates.Of(row) is DevToolState.Missing);

        /// <summary>Whether the step brings Claude the plugin <paramref name="need"/> names, by its name or key: it is
        /// on for Claude, which does not have it, or nobody could look yet. An update of it brings nothing new.</summary>
        /// <param name="need">The plugin, by its name or key.</param>
        /// <param name="programs">The keys of the programs the asking step needs. While one the plugin needs too is
        /// missing, a listing that calls the plugin installed is not believed.</param>
        /// <remarks>Rule: .devbook/domain/dev-pc-management/requirements.md#requirement-claudes-rules-come-after-the-plugins-that-bring-them</remarks>
        public bool Brings(string need, IReadOnlyList<string> programs) => Taken.Any(row => IsPlugin(row, need)
            && row.EnabledHosts.HasFlag(DevToolHosts.Claude)
            && (row.HostStates.FirstOrDefault(state => state.Host is DevToolHosts.Claude) is { } claude
                ? !claude.Installed || ToCome.Intersect(programs, StringComparer.OrdinalIgnoreCase).Any()
                : !row.Installed || ToCome.Count > 0));

        /// <summary>The part of the setup guide the step's rows name; null when none does.</summary>
        public string? GuideHeading => Taken.Concat(Rows).Select(row => row.Setup?.GuideHeading).FirstOrDefault(heading => heading is not null);
    }

    /// <summary>The steps of <paramref name="tools"/>, those with nothing left to do included.</summary>
    /// <param name="tools">The listing of this PC against the list.</param>
    /// <param name="toCome">The key of the missing program a need names, which the run or the person still has to install; else null.</param>
    public static IReadOnlyList<Draft> Of(IReadOnlyList<DevToolInfo> tools, Func<string, string?> toCome)
    {
        // The AI tools script installs a repository's plugins while it is a step, so they make no second one.
        var plugins = DevToolPluginGroup.Of(tools)
            .Where(group => group.Plugins.All(plugin => plugin.ManagedByScript is null))
            .Select(group => DraftOf($"plugins:{group.Name}", $"Plugins from {group.Name}", [.. group.Marketplaces, .. group.Plugins]));

        return
        [
            .. plugins,
            DraftOf(McpServersKey, "MCP servers", [.. tools.Where(tool => tool.Kind is DevToolKind.McpServer)]),
            DraftOf(CliToolsKey, "Command-line tools", [.. tools.Where(tool => tool.Kind is DevToolKind.CliTool)])
        ];

        Draft DraftOf(string key, string name, IReadOnlyList<DevToolInfo> rows)
        {
            // While the program that answers for these rows is still to come, a listing reads them as in place or
            // unknown, so every one that is on is taken whatever it says.
            var missing = rows.Where(IsOn).SelectMany(row => row.Setup?.Needs ?? []).Select(toCome).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase).ToList();

            return new Draft(key, name, rows, [.. rows.Where(row => IsOutstanding(row) || (missing.Count > 0 && IsOn(row)))], missing);
        }
    }

    /// <summary>The row as the step keeps it, with what the run does to it.</summary>
    public static SetupStepRow RowOf(DevToolInfo tool) =>
        new(tool.Key, tool.Name) { Installs = IsOn(tool), TakenOff = tool.LeftoverHosts };

    /// <summary>Whether <paramref name="tool"/> is the plugin <paramref name="need"/> names, by its name or key.</summary>
    public static bool IsPlugin(DevToolInfo tool, string need) =>
        tool.Kind is DevToolKind.Plugin
        && (string.Equals(tool.Name, need, StringComparison.OrdinalIgnoreCase) || string.Equals(tool.Key, need, StringComparison.OrdinalIgnoreCase));

    private static bool IsOutstanding(DevToolInfo tool) =>
        tool.Kind is DevToolKind.Plugin or DevToolKind.Marketplace
            ? DevToolPluginGroup.InUpdate(tool)
            : DevToolStates.Of(tool) is DevToolState.Update || (DevToolStates.Of(tool) is DevToolState.Missing && IsOn(tool));

    /// <summary>Whether the app has something to install for <paramref name="tool"/> here: not when it is off, a
    /// plugin on for herdr alone, which the herdr step installs, or a command-line tool that names no way to install it.</summary>
    private static bool IsOn(DevToolInfo tool) => tool.ConfiguredEnabled && tool.Kind switch
    {
        DevToolKind.Plugin => (tool.EnabledHosts & ~DevToolHosts.Herdr) is not DevToolHosts.None,
        DevToolKind.CliTool => tool.Installable,
        _ => true
    };

    /// <summary>Whether the listing found <paramref name="tool"/> as the list has it. An MCP server its command
    /// registers has no version to compare: it is in place when a host answered for its registration, the states
    /// after the first, and has it.</summary>
    private static bool IsInPlace(DevToolInfo tool) =>
        DevToolStates.Of(tool) is DevToolState.Current
        || tool is { Kind: DevToolKind.McpServer, Installed: true, HostStates.Count: > 1 };
}
