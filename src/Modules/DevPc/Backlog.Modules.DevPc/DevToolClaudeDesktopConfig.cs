using System.Text.Json.Nodes;
using Backlog.Modules.DevPc.Abstractions;

namespace Backlog.Modules.DevPc;

/// <summary>
/// The Claude desktop app's own MCP server list, which is a file and not a CLI: nothing of
/// Claude Desktop's is on PATH, so editing <c>claude_desktop_config.json</c> is the whole mechanism.
/// </summary>
/// <remarks>The file is the app's entire settings store, so everything here reads the document
/// it was given and puts one property back; serialising a fresh document would wipe the rest.</remarks>
public static class DevToolClaudeDesktopConfig
{
    /// <summary>The file every path candidate below ends in.</summary>
    public const string FileName = "claude_desktop_config.json";

    /// <summary>Where the servers live in it.</summary>
    public const string ServersPropertyName = "mcpServers";

    /// <summary>What has to happen before a change here is live: the app reads the file once at
    /// startup, and closing the window leaves the process in the tray holding the list it started with.</summary>
    public const string RestartRequired = "Quit Claude Desktop from the tray and relaunch it for this to take effect.";

    /// <summary>
    /// Where the config might be, best first: the roaming path, its MSIX <c>LocalCache</c>
    /// redirection, then <c>Claude-Data</c>. A machine can have more than one on disk, so the
    /// order is the answer. Takes the two roots so the order is testable without Claude installed.
    /// </summary>
    public static IReadOnlyList<string> ConfigPathCandidates(string appDataRoaming, string appDataLocal) =>
    [
        Path.Combine(appDataRoaming, "Claude", FileName),
        Path.Combine(appDataLocal, "Packages", "Claude_pzs8sxrjxfjjc", "LocalCache", "Roaming", "Claude", FileName),
        Path.Combine(appDataLocal, "Claude-Data", FileName)
    ];

    /// <summary>
    /// What the config says one server is, or <see langword="null"/> when it says nothing. An
    /// absent <c>mcpServers</c> is zero servers, not a broken file: the app omits it until the first one.
    /// </summary>
    public static DevToolClaudeDesktopServer? ReadServer(JsonNode? root, string name)
    {
        if (root?[ServersPropertyName] is not JsonObject servers || servers[name] is not JsonObject entry)
        {
            return null;
        }

        var command = entry["command"] is JsonValue value && value.TryGetValue<string>(out var text) ? text : string.Empty;
        var args = new List<string>();

        if (entry["args"] is JsonArray declared)
        {
            foreach (var argument in declared)
            {
                if (argument is JsonValue item && item.TryGetValue<string>(out var argumentText))
                {
                    args.Add(argumentText);
                }
            }
        }

        return new DevToolClaudeDesktopServer(command, args);
    }

    /// <summary>
    /// Puts one server into the document and hands the whole document back, every other key
    /// in it being the person's own settings.
    /// </summary>
    /// <remarks>Only <c>command</c>, <c>args</c> and <c>env</c> are written, and only when set: the
    /// app's validator takes stdio servers alone and silently strips any other property.</remarks>
    public static JsonObject MergeServer(
        JsonObject root,
        string name,
        string command,
        IReadOnlyList<string>? args = null,
        IReadOnlyDictionary<string, string>? env = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(command);

        if (root[ServersPropertyName] is not JsonObject servers)
        {
            servers = [];
            root[ServersPropertyName] = servers;
        }

        var entry = new JsonObject { ["command"] = command };

        if (args is { Count: > 0 })
        {
            var values = new JsonArray();
            foreach (var argument in args)
            {
                values.Add(argument);
            }

            entry["args"] = values;
        }

        if (env is { Count: > 0 })
        {
            var values = new JsonObject();
            foreach (var pair in env)
            {
                values[pair.Key] = pair.Value;
            }

            entry["env"] = values;
        }

        servers[name] = entry;

        return root;
    }

    /// <summary>
    /// Takes one server out of the document, leaving everything else exactly as
    /// it was — including an <c>mcpServers</c> that is now empty.
    ///
    /// <para>The empty object stays rather than being tidied away. It is the
    /// difference between "this machine has no servers registered" and "this
    /// machine has never registered one", and only one of those is a config a
    /// person has been editing.</para>
    /// </summary>
    public static JsonObject RemoveServer(JsonObject root, string name)
    {
        if (root[ServersPropertyName] is JsonObject servers)
        {
            servers.Remove(name);
        }

        return root;
    }
}

/// <summary>One entry of the Claude desktop app's server list, in the only shape
/// its own validator accepts: a command, and the arguments it is given. There is
/// no transport to read — the file holds stdio servers and nothing else.</summary>
public sealed record DevToolClaudeDesktopServer(string Command, IReadOnlyList<string> Args)
{
    /// <summary>The registration as one line, which is what the row compares
    /// against the catalog's own command. The arguments are part of it: a
    /// registration pointing at the right executable with the wrong arguments is
    /// a registration that does not work, and the command alone cannot say
    /// so.</summary>
    public string CommandLine => string.Join(' ', new[] { Command }.Concat(Args));
}
