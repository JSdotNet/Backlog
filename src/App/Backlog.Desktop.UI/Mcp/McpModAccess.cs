using System.Collections.Frozen;
using System.Security.Claims;

using Backlog.SharedKernel.Mcp;

namespace Backlog.Desktop.UI.Mcp;

/// <summary>
/// The fixed tool list a herdr mods grant (<see cref="McpScopes.HerdrMods"/>) may call (local ADR
/// 0058 §4): the reads a herdr mod draws — entries, plans with their progress, goals, the session
/// queue and the answers waiting delivery, the sessions, the delivery runs and the devbook's
/// chapters, notes and records' workflow state, Backlog's repositories, and Backlog's limits on the orchestrating agents — and the few writes it
/// offers: a Devbook note, answering a question, starting a session, pausing the dispatch queue,
/// the kill switch and resuming a paused repository (local ADR 0080 §5–§6). Nothing else: every other tool, every route
/// but <c>/mcp</c> itself and <c>request_access</c> are refused to that grant.
/// <para>
/// The names are string literals because the modules keep their tool-name constants internal; a
/// name here that no module serves is a failing test (<c>McpModAccessTests</c>), not a hole. The
/// tools whose own scope is <see cref="McpScopes.HerdrMods"/> — <c>list_needs_you</c>,
/// <c>answer_question</c>, <c>start_session</c>, <c>set_dispatch_paused</c>, <c>get_agent_limits</c>,
/// <c>set_kill_switch</c>, <c>resume_repository</c> — pass their scope's
/// policy anyway; they are listed so this one list says what the grant can do.
/// </para>
/// <para>
/// The diff-line note route, <see cref="ChangeNoteEndpoint"/>, requires <see cref="McpScopes.HerdrMods"/>
/// itself: <see cref="McpScopePolicies.RoutePolicy"/> refuses a route to a principal without that
/// route's scope, so nothing here admits it.
/// </para>
/// </summary>
public static class McpModAccess
{
    /// <summary>The tools a herdr mod reads through.</summary>
    public static IReadOnlySet<string> ReadTools { get; } = new[]
    {
        "find_item", "read_item", "list_entries",
        "get_plan_items", "get_planned_work", "get_roadmap",
        "list_goals",
        "list_session_requests", "list_deliveries",
        "list_sessions",
        "list_runs", "get_run",
        "read_knowledge_chapter", "list_knowledge_contexts", "list_knowledge_chapters", "devbook_list_notes", "list_annotations",
        "devbook_get_state",
        "list_needs_you",
        "list_repositories",
        "get_agent_limits",
    }.ToFrozenSet(StringComparer.Ordinal);

    /// <summary>The tools a herdr mod writes through.</summary>
    public static IReadOnlySet<string> WriteTools { get; } = new[]
    {
        "devbook_post_note", "answer_question", "start_session", "set_dispatch_paused",
        "set_kill_switch", "resume_repository",
    }.ToFrozenSet(StringComparer.Ordinal);

    /// <summary><see cref="ReadTools"/> and <see cref="WriteTools"/>.</summary>
    public static IReadOnlySet<string> Tools { get; } = ReadTools.Union(WriteTools).ToFrozenSet(StringComparer.Ordinal);

    /// <summary>Whether <paramref name="user"/> may call <paramref name="toolName"/> on its herdr
    /// mods grant alone: it is an authenticated caller (<see cref="McpScopePolicies.CallerOf"/>)
    /// holding <see cref="McpScopes.HerdrMods"/>, is not the tokenless caller of local ADR 0059,
    /// and the tool is one of <see cref="Tools"/>, spelled exactly. False says only that this
    /// grant does not admit the call; the tool's own policy may still.</summary>
    public static bool Admits(ClaimsPrincipal? user, string? toolName) =>
        toolName is not null
        && Tools.Contains(toolName)
        && McpScopePolicies.CallerOf(user) is not null
        && !McpScopePolicies.IsUnauthenticated(user)
        && McpScopePolicies.ScopesOf(user).Contains(McpScopes.HerdrMods);
}
