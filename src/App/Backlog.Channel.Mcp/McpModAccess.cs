using System.Collections.Frozen;
using System.Security.Claims;

using Backlog.SharedKernel.Mcp;

namespace Backlog.Channel.Mcp;

/// <summary>
/// The fixed tool list a herdr mods grant (<see cref="McpScopes.HerdrMods"/>) may call: the reads
/// a herdr mod draws and its few writes. Every other tool, every route but <c>/mcp</c> and
/// <c>request_access</c> are refused for that grant. Tools whose own scope is
/// <see cref="McpScopes.HerdrMods"/> are listed too, so this one list says what the grant can do.
/// </summary>
/// <remarks>
/// Rule: local ADR 0093 §11; local ADR 0094 §19. String literals because the modules keep their
/// tool names internal; <c>McpModAccessTests</c> fails on a name no module serves. The mods that
/// call these tools are in JSdotNet/herdr-ide, which checks this list weekly.
/// </remarks>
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
        "devbook_read_chapter", "devbook_list_contexts", "devbook_list_chapters", "devbook_list_notes", "list_annotations",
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
    /// holding <see cref="McpScopes.HerdrMods"/>, is not the tokenless caller of local ADR 0093 §13,
    /// and the tool is one of <see cref="Tools"/>, spelled exactly. False says only that this
    /// grant does not admit the call; the tool's own policy may still.</summary>
    public static bool Admits(ClaimsPrincipal? user, string? toolName) =>
        toolName is not null
        && Tools.Contains(toolName)
        && McpScopePolicies.CallerOf(user) is not null
        && !McpScopePolicies.IsUnauthenticated(user)
        && McpScopePolicies.ScopesOf(user).Contains(McpScopes.HerdrMods);
}
