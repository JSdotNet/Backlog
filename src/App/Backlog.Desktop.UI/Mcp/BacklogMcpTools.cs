using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Brain.Adapters.Mcp;
using Backlog.Modules.Devbook.Adapters.Mcp;
using Backlog.Modules.Events.Adapters.Mcp;
using Backlog.Modules.Factory.Adapters.Mcp;
using Backlog.Modules.Work.Adapters.Goals.Mcp;
using Backlog.Modules.Inbox.Adapters.Mcp;
using Backlog.Modules.Notifications.Adapters.Mcp;
using Backlog.Modules.Repositories.Adapters.Mcp;
using Backlog.Modules.Sessions.Adapters.Mcp;
using Backlog.Modules.Work.Adapters.Mcp;
using Backlog.SharedKernel;

namespace Backlog.Desktop.UI.Mcp;

/// <summary>
/// The MCP channel's catalog: every context's tool group, composed here from the set each
/// module's adapters project ships (local ADR 0074 §2), and the channel's own groups, which
/// <see cref="McpToolCatalog"/> adds.
/// <para>
/// The MCP server is a channel (local ADR 0073 §6), so it composes the tool groups the way the
/// desktop shell composes the modules' screens (ADR 0067). A context's tools live under
/// <c>src/Modules/&lt;Context&gt;/…Adapters/Mcp</c>; adding a context's group to the server is
/// one line in <see cref="Sets"/>. Both hosts — the desktop listener and the web harness —
/// register the server through <see cref="Extensions.BacklogMcpServerRegistration"/>, which
/// reads this one catalog, so the two cannot list different tools.
/// </para>
/// <para>
/// <c>McpToolNameSetTests</c> pins the names this composes, so a tool renamed or dropped on
/// the way from one project to another is a failing test rather than a skill that stops
/// finding its tool.
/// </para>
/// </summary>
public static class BacklogMcpTools
{
    /// <summary>Each module's tool set, in the order a host registers them.</summary>
    public static IReadOnlyList<McpToolSet> Sets { get; } =
    [
        WorkMcpTools.Tools,
        NotificationsMcpTools.Tools,
        DevbookMcpTools.Tools,
        BrainMcpTools.Tools,
        SessionsMcpTools.Tools,
        GoalsMcpTools.Tools,
        InboxMcpTools.Tools,
        EventsMcpTools.Tools,
        FactoryMcpTools.Tools,
        RepositoriesMcpTools.Tools,
    ];

    /// <summary>The composed catalog: <see cref="Sets"/> and the channel's own groups.</summary>
    public static McpToolCatalog Catalog { get; } = new(Sets);

    /// <summary>Every group, in the order a host should register them.</summary>
    public static IReadOnlyList<McpToolGroup> Groups => Catalog.Groups;

    /// <summary>Every tool name the server publishes. What a <c>tools/list</c> with every
    /// flag on has to come back with.</summary>
    public static IReadOnlyList<string> ToolNames => Catalog.ToolNames;

    /// <summary>Whether a tool belongs in <c>tools/list</c> right now
    /// (<see cref="McpToolCatalog.IsExposed"/>).</summary>
    public static bool IsExposed(string toolName, IAppFeatureSettings features) =>
        Catalog.IsExposed(toolName, features);

    /// <summary>Whether a call to a tool may be dispatched right now
    /// (<see cref="McpToolCatalog.IsCallable"/>).</summary>
    public static bool IsCallable(string toolName, IAppFeatureSettings features) =>
        Catalog.IsCallable(toolName, features);
}
