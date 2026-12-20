using Backlog.Desktop.UI.Mcp;

namespace Backlog.HostComposition.UnitTests;

/// <summary>
/// The MCP tool names the channel serves, pinned.
/// <para>
/// Each context's tool group moved out of <c>Backlog.Infrastructure.Mcp</c> into that
/// context's <c>.Adapters/Mcp</c>, and the channel now composes them (local ADR 0074 §2). A
/// tool name is a wire contract with every skill, hook and flow that calls it, and a stored
/// value the ADR's §6 keeps unchanged — so a group left out of the composition, or a name
/// spelled differently on the way, would be a tool that silently stops answering. This list
/// is the set the server published before the move, written out rather than read off the
/// catalog: a test that compared the catalog with itself would assert nothing.
/// </para>
/// </summary>
public class McpToolNameSetTests
{
    private static readonly string[] Pinned =
    [
        // Work: the backlog, the tracker and the planned work.
        "list_entries", "get_plan_items",
        "find_item", "read_item", "transition", "set_blocked", "comment", "link_change", "link_session",
        "create_item", "set_devbook_references", "list_devbook_references",
        "get_planned_work", "get_roadmap",
        "start_session",

        // Notifications: the change journal's two, and notify, ask and their answers.
        "list_change_sets", "propose_restore",
        "notify", "ask", "get_answer", "close",
        "list_needs_you", "answer_question",
        "clear_notifications",

        // Devbook: chapters and notes, the Brain's capture and reviews, the decision
        // operations and the sync directions.
        "devbook_list_contexts", "devbook_list_chapters", "devbook_read_chapter", "list_annotations", "resolve_annotation",
        "capture_note", "list_brain_reviews",
        "devbook_get_state", "devbook_set_state", "devbook_list_notes", "devbook_post_note", "devbook_resolve_note",
        "devbook_remove_resolved_notes",
        "list_sync_directions",

        // Sessions: the inventory, the delivery surface, usage, schedules, the queue and the
        // check-in.
        "list_sessions",
        "open_dashboard", "start_run", "record_prompt", "set_run_context", "update_stage", "finish_run",
        "list_runs", "get_run",
        "list_run_usage",
        "report_schedule_run",
        "claim_session_request", "mark_session_request", "list_session_requests",
        "claim_delivery", "mark_delivery", "list_deliveries",
        "set_dispatch_paused",
        "get_agent_limits", "set_kill_switch", "resume_repository",
        "check_in",
        "record_digest", "list_digest",

        // Goals: impediments and goals.
        "raise_impediment", "set_impediment_state", "link_to_impediment", "unlink_from_impediment",
        "list_goals", "read_iterations", "create_goal", "update_goal", "attach_to_goal", "detach_from_goal",
        "delete_goal",

        // Factory: the sequencer, behind the factory flag (start_run is the surface's).
        "get_configuration", "next_step", "complete_step", "wait_gate", "decide_gate", "list_held_gates",

        // Repositories: Backlog's repositories, for the herdr New session view.
        "list_repositories",

        // Inbox and Events.
        "list_inbox_items", "read_inbox_item", "archive_inbox_item", "capture_to_inbox",
        "add_knowledge_event",

        // The channel's own: the surface windows and the agent grants.
        "open_window",
        "request_access", "list_agent_requests", "grant_agent", "edit_agent_scopes", "revoke_agent",
    ];

    [Fact]
    public void The_channel_serves_exactly_the_pinned_tool_names()
    {
        Assert.Equal(
            Pinned.Order(StringComparer.Ordinal),
            BacklogMcpTools.ToolNames.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void No_tool_name_is_published_twice()
    {
        Assert.Equal(
            BacklogMcpTools.ToolNames.Count,
            BacklogMcpTools.ToolNames.Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    /// <summary>The former names an installed plugin may still call (local ADR 0073 §10): each
    /// stands for a pinned tool and is no tool of its own.</summary>
    [Fact]
    public void The_channel_answers_exactly_the_pinned_former_names_and_publishes_none_of_them()
    {
        var pinned = new Dictionary<string, string>
        {
            ["list_knowledge_contexts"] = "devbook_list_contexts",
            ["list_knowledge_chapters"] = "devbook_list_chapters",
            ["read_knowledge_chapter"] = "devbook_read_chapter",
        };

        Assert.Equivalent(pinned, BacklogMcpTools.Catalog.FormerNames, strict: true);
        Assert.Empty(BacklogMcpTools.ToolNames.Intersect(pinned.Keys, StringComparer.OrdinalIgnoreCase));
        Assert.All(pinned.Values, name => Assert.Contains(name, Pinned));
    }

    /// <summary>The scope table names every pinned tool but <c>request_access</c>, which no
    /// scope serves (local ADR 0058 §5): a tool dropped from its module's scopes would reach
    /// no grant.</summary>
    [Fact]
    public void Every_pinned_tool_but_the_requester_has_a_scope()
    {
        Assert.All(
            Pinned.Where(name => !McpToolScopes.RequesterTools.Contains(name)),
            name => Assert.NotNull(McpToolScopes.ScopeOf(name)));
        Assert.Equal(["request_access"], McpToolScopes.RequesterTools);
    }
}
