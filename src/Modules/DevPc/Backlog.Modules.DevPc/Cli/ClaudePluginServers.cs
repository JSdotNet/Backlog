using System.Text.Json;
using System.Text.Json.Nodes;

namespace Backlog.Modules.DevPc.Cli;

/// <summary>Finds the installed Claude plugin that brings an MCP server of its own, which
/// <c>claude mcp get</c> does not answer for under the server's plain name.</summary>
internal static class ClaudePluginServers
{
    /// <summary>The name of the first plugin whose files declare <paramref name="server"/>, or
    /// <see langword="null"/>. A file that is absent or unreadable declares none.</summary>
    /// <param name="server">The server's name, as the list registers it.</param>
    /// <param name="plugins">The plugins Claude has switched on, by id, with the folder each loads from.</param>
    public static string? ProviderOf(string server, IEnumerable<(string Id, string Folder)> plugins) =>
        plugins
            .Where(plugin => Declares(plugin.Folder, server))
            .Select(plugin => plugin.Id.Split('@')[0])
            .FirstOrDefault();

    private static bool Declares(string folder, string server)
    {
        var declared = Read(Path.Combine(folder, ".claude-plugin", "plugin.json"))?["mcpServers"];
        var inManifest = declared is JsonValue value && value.TryGetValue<string>(out var file)
            ? Servers(Read(Path.Combine(folder, file)))
            : declared as JsonObject;

        return Has(inManifest, server) || Has(Servers(Read(Path.Combine(folder, ".mcp.json"))), server);
    }

    /// <summary>The servers of an <c>.mcp.json</c>, which holds them under <c>mcpServers</c> or bare.</summary>
    private static JsonObject? Servers(JsonObject? file) => file?["mcpServers"] as JsonObject ?? file;

    private static bool Has(JsonObject? servers, string server) =>
        servers?.Any(entry => entry.Value is JsonObject && entry.Key.Equals(server, StringComparison.OrdinalIgnoreCase)) == true;

    private static JsonObject? Read(string path)
    {
        try
        {
            return File.Exists(path) ? JsonNode.Parse(File.ReadAllText(path)) as JsonObject : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }
}
