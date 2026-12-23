namespace Backlog.SharedKernel.Mcp;

/// <summary>
/// The request window an agent's access request opens (local ADR 0093 §12, ADR 0098 §2): its
/// surface id and query key, which the MCP channel links to and the shell registers its
/// surface under.
/// </summary>
public static class AgentRequestWindow
{
    /// <summary>The request window's surface id.</summary>
    public const string SurfaceId = "agent-request";

    /// <summary>The query key naming the request the window shows.</summary>
    public const string RequestKey = "request";

    /// <summary>The <c>backlog://window/agent-request?request=…</c> link that opens the window
    /// on <paramref name="requestId"/>: what a request's notification opens.</summary>
    public static string Link(string requestId) =>
        SurfaceLink.Protocol(SurfaceId, new Dictionary<string, string>(StringComparer.Ordinal) { [RequestKey] = requestId });
}

/// <summary>
/// Brings the request window forward (local ADR 0093 §12, ADR 0098): a pop-out on the request,
/// or the one already open on it, focused. The desktop head answers it over its windows.
/// </summary>
public interface IAgentRequestWindows
{
    /// <summary>Opens or focuses the window on <paramref name="requestId"/>; false when nothing
    /// could be shown.</summary>
    Task<bool> ShowAsync(string requestId);
}
