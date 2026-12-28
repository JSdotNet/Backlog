using System.Text.Json.Nodes;

using Backlog.Modules.DevPc.Contracts;
using Backlog.SharedKernel.Storage;

namespace Backlog.Modules.DevPc.Mcp;

/// <summary>
/// Dev PCs' MCP server in Claude's user settings (local ADR 0103 §6): the user-scope <c>dev-pcs</c>
/// entry of <c>.claude.json</c>, an HTTP server at the listener's address whose <c>Authorization</c>
/// header Claude asks <see cref="DevPcsFolders.McpHeadersScriptPath"/> for, so the token is never
/// written into the file. Every other entry, and the rest of the file, is the person's.
/// </summary>
/// <param name="folders">Where the token and the headers script are kept.</param>
/// <param name="claudeConfigPath">Claude's <c>.claude.json</c>; the user's own in the app, a folder of
/// the harness's own there.</param>
/// <param name="endpoint">The address the entry names.</param>
public sealed class DevPcsClaudeRegistration(DevPcsFolders folders, string claudeConfigPath, Func<Uri> endpoint) : IDevPcsClaudeRegistration
{
    /// <summary>The name the server is registered under in Claude.</summary>
    public const string ServerName = DevPcsMcpServerRegistration.ServerName;

    private const string ServersName = "mcpServers";

    /// <summary>The script Claude runs for the header: it reads the token file beside it and prints
    /// the header as JSON, the shape Claude's <c>headersHelper</c> asks for.</summary>
    internal const string HeadersScript = """
        // Written by Dev PCs. Prints the Authorization header for Dev PCs' MCP server from the token
        // kept beside this script, so the token never goes into Claude's settings.
        import { readFileSync } from "node:fs";
        import { dirname, join } from "node:path";
        import { fileURLToPath } from "node:url";

        const token = readFileSync(join(dirname(fileURLToPath(import.meta.url)), "mcp-token"), "utf8").trim();
        process.stdout.write(JSON.stringify({ Authorization: `Bearer ${token}` }));

        """;

    /// <summary>The user's own <c>.claude.json</c>.</summary>
    public static string UserClaudeConfigPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude.json");

    /// <summary>The command the entry names for the header.</summary>
    public string HeadersHelper => $"node \"{folders.McpHeadersScriptPath.Replace('\\', '/')}\"";

    public async Task<DevPcsClaudeOutcome> DescribeAsync(CancellationToken ct = default)
    {
        var (root, problem) = await LinkedJsonFile.ReadAsync(claudeConfigPath, ct).ConfigureAwait(false);
        if (problem is not null) return new DevPcsClaudeOutcome(DevPcsClaudeState.Failed, problem);

        if ((root![ServersName] as JsonObject)?[ServerName] is not { } server)
        {
            return new DevPcsClaudeOutcome(DevPcsClaudeState.NotRegistered, "Claude does not know Dev PCs' MCP server yet.");
        }

        return JsonNode.DeepEquals(server, Server()) && await OwnFilesStandAsync(ct).ConfigureAwait(false)
            ? new DevPcsClaudeOutcome(DevPcsClaudeState.Registered, $"Claude reaches Dev PCs at {endpoint().AbsoluteUri}.")
            : new DevPcsClaudeOutcome(DevPcsClaudeState.PointsElsewhere, "Claude has a dev-pcs server that does not reach this app. Register again to point it here.");
    }

    public async Task<DevPcsClaudeOutcome> RegisterAsync(CancellationToken ct = default)
    {
        try
        {
            DevPcsMcpToken.GetOrCreate(folders);
            Directory.CreateDirectory(folders.Root);
            await File.WriteAllTextAsync(folders.McpHeadersScriptPath, HeadersScript, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new DevPcsClaudeOutcome(DevPcsClaudeState.Failed, $"Dev PCs' own files could not be written: {ex.Message}");
        }

        var problem = await EditAsync(PutServer, createWhenAbsent: true, ct).ConfigureAwait(false);
        return problem is null ? await DescribeAsync(ct).ConfigureAwait(false) : new DevPcsClaudeOutcome(DevPcsClaudeState.Failed, problem);
    }

    public async Task<DevPcsClaudeOutcome> RemoveAsync(CancellationToken ct = default)
    {
        var problem = await EditAsync(TakeServer, createWhenAbsent: false, ct).ConfigureAwait(false);
        return problem is null ? await DescribeAsync(ct).ConfigureAwait(false) : new DevPcsClaudeOutcome(DevPcsClaudeState.Failed, problem);
    }

    /// <summary>Whether the token and the headers script the entry relies on are both there, the script as written here.</summary>
    private async Task<bool> OwnFilesStandAsync(CancellationToken ct)
    {
        try
        {
            return File.Exists(folders.McpTokenPath)
                && File.Exists(folders.McpHeadersScriptPath)
                && await File.ReadAllTextAsync(folders.McpHeadersScriptPath, ct).ConfigureAwait(false) == HeadersScript;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>The entry Dev PCs writes. Never a token.</summary>
    private JsonObject Server() => new()
    {
        ["type"] = "http",
        ["url"] = endpoint().AbsoluteUri,
        ["headersHelper"] = HeadersHelper
    };

    private bool PutServer(JsonObject root)
    {
        if (root[ServersName] is null) root[ServersName] = new JsonObject();
        if (root[ServersName] is not JsonObject servers) throw new InvalidOperationException($"\"{ServersName}\" is not a JSON object.");

        var wanted = Server();
        if (JsonNode.DeepEquals(servers[ServerName], wanted)) return false;

        servers[ServerName] = wanted;
        return true;
    }

    /// <summary>Takes the entry out, and <c>mcpServers</c> with it when it held only that.</summary>
    private static bool TakeServer(JsonObject root)
    {
        if (root[ServersName] is not JsonObject servers || !servers.Remove(ServerName)) return false;

        if (servers.Count == 0) root.Remove(ServersName);
        return true;
    }

    /// <summary>Runs <paramref name="edit"/> on the file. Answers null, or why the file was left as it was.</summary>
    private async Task<string?> EditAsync(Func<JsonObject, bool> edit, bool createWhenAbsent, CancellationToken ct)
    {
        try
        {
            return await LinkedJsonFile.EditAsync(claudeConfigPath, edit, createWhenAbsent, ct).ConfigureAwait(false);
        }
        catch (InvalidOperationException ex)
        {
            return $"{claudeConfigPath}: {ex.Message} It was left as it was.";
        }
    }
}
