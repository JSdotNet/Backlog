using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Brain.Adapters.Mcp;
using Backlog.Modules.Devbook.Adapters.Mcp;
using Backlog.Modules.Events.Adapters.Mcp;
using Backlog.Modules.Factory.Adapters.Mcp;
using Backlog.Modules.Work.Goals.Mcp;
using Backlog.Modules.Inbox.Adapters.Mcp;
using Backlog.Modules.Notifications.Adapters.Mcp;
using Backlog.Modules.Repositories.Adapters.Mcp;
using Backlog.Modules.Sessions.Adapters.Mcp;
using Backlog.Modules.Work.Mcp;
using Backlog.Modules.Work.Plans.Mcp;
using Backlog.Modules.Work.Tasks.Mcp;
using Backlog.SharedKernel;

namespace Backlog.Desktop.UI.Mcp;

/// <summary>
/// The MCP channel's catalog: every context's tool group, composed here from the set each
/// module's adapters ship, from its <c>.Adapters</c> project or its own folders once they folded
/// in (local ADR 0085 §8), and the channel's own groups, which
/// <see cref="McpToolCatalog"/> adds. Adding a context's group is one line in <see cref="Sets"/>;
/// both hosts read this one catalog, so they cannot list different tools.
/// </summary>
/// <remarks>Decision: local ADR 0085 §2. <c>McpToolNameSetTests</c> pins the composed names.</remarks>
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
