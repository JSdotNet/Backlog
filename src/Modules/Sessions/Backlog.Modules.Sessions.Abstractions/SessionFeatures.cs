namespace Backlog.Modules.Sessions.Abstractions;

/// <summary>
/// The feature keys the Sessions context owns. The strings are stored in people's
/// settings files, so they never change. Kept with this context, not the Shell that
/// gates on them: the Shell asks a question about this context.
/// </summary>
public static class SessionFeatures
{
    /// <summary>List the Claude and Copilot sessions an environment has a record of,
    /// grouped by environment or by agent.
    /// <para>
    /// One key for the whole area rather than one per column or per grouping. The
    /// repository's guidance asks for coarse-grained flags over scattered low-level
    /// toggles, and the two things this gates — whether the Insights view offers the
    /// tab, and whether the list may be shown — are the same question asked
    /// twice.
    /// </para></summary>
    public const string Sessions = "sessions";

    /// <summary>Queue a session request from an entry or a plan for a dispatcher to
    /// start, serve it to dispatchers on the MCP listener, and link it when its session
    /// picks the entry up (local ADR 0094 §5). Off by default while the dispatchers are
    /// built: off, the action is not shown, the wait route answers <c>404</c> and the
    /// dispatcher tools leave the endpoint.</summary>
    public const string SessionRequests = "session-requests";
}
