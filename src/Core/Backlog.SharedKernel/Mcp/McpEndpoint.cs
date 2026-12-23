using System.Globalization;
using System.Net;

namespace Backlog.SharedKernel.Mcp;

/// <summary>
/// Where the desktop MCP listener serves its endpoint: what both hosts serve and every screen
/// that shows the address names, so the two cannot disagree.
/// </summary>
public static class McpEndpoint
{
    /// <summary>
    /// Where the endpoint is served from, under whichever address the host listens on; it
    /// matches the path in the repository's <c>.mcp.json</c>.
    /// </summary>
    /// <remarks>Decision: local ADR 0093 §3.</remarks>
    public const string Path = "/mcp";

    /// <summary>The whole address, for a given port: loopback, that port, and <see cref="Path"/>.</summary>
    /// <remarks>
    /// Never <c>localhost</c>: it can resolve to <c>::1</c> while the listener holds the v4
    /// address, and the request guard refuses a non-loopback <c>Origin</c>.
    /// </remarks>
    public static Uri Uri(int port) =>
        new($"http://{IPAddress.Loopback}:{port.ToString(CultureInfo.InvariantCulture)}{Path}");
}
