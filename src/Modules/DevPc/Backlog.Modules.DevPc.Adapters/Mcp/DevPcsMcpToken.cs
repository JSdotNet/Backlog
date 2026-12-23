using System.Security.Cryptography;

using Backlog.Modules.DevPc.Abstractions;

namespace Backlog.Modules.DevPc.Adapters.Mcp;

/// <summary>
/// The bearer token Dev PCs' MCP server takes: 32 random bytes, made the first time it is asked for
/// and kept in <see cref="DevPcsFolders.McpTokenPath"/> on this PC alone. Never written into a list or
/// into Claude's settings; Claude reads it through the headers script the registration names.
/// </summary>
public static class DevPcsMcpToken
{
    /// <summary>The listener and Settings may both ask first, and must be answered the same token.</summary>
    private static readonly Lock Gate = new();

    /// <summary>The token in <paramref name="folders"/>, made and kept there when there is none.</summary>
    /// <exception cref="IOException">The file could not be read or written.</exception>
    public static string GetOrCreate(DevPcsFolders folders)
    {
        ArgumentNullException.ThrowIfNull(folders);

        var path = folders.McpTokenPath;

        lock (Gate)
        {
            if (File.Exists(path) && File.ReadAllText(path).Trim() is { Length: > 0 } kept) return kept;

            var token = Base64UrlOf(RandomNumberGenerator.GetBytes(32));

            Directory.CreateDirectory(folders.Root);
            var temporary = $"{path}.{Guid.NewGuid():N}.tmp";
            File.WriteAllText(temporary, token);
            File.Move(temporary, path, overwrite: true);

            return token;
        }
    }

    private static string Base64UrlOf(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
