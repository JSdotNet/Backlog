using System.Text.Json;

using Backlog.SharedKernel;

namespace Backlog.Infrastructure.Mcp.UnitTests;

/// <summary>
/// Every module's tool set, composed the way the channel composes them
/// (<c>Backlog.Desktop.UI.Mcp.BacklogMcpTools</c>), with the group of each module named as the
/// tests here read it. The channel's own composition is held to the same names by
/// <c>McpToolNameSetTests</c> in <c>Backlog.HostComposition.UnitTests</c>.
/// </summary>
internal static class BacklogMcpTools
{
    public static McpToolCatalog Catalog { get; } = new(
    [
        WorkMcpTools.Tools,
        NotificationsMcpTools.Tools,
        DevbookMcpTools.Tools,
        BrainMcpTools.Tools,
        SessionsMcpTools.Tools,
        GoalsMcpTools.Tools,
        InboxMcpTools.Tools,
        EventsMcpTools.Tools,
        RepositoriesMcpTools.Tools,
    ]);

    public static IReadOnlyList<McpToolGroup> Groups => Catalog.Groups;

    public static IReadOnlyList<string> ToolNames => Catalog.ToolNames;

    public static IReadOnlyList<McpToolGroup> Work => WorkMcpTools.Work;

    public static IReadOnlyList<string> WorkToolNames => [.. WorkMcpTools.Work.SelectMany(group => group.ToolNames)];

    public static IReadOnlyList<McpToolGroup> Tracker => WorkMcpTools.Tracker;

    public static IReadOnlyList<string> TrackerToolNames => WorkMcpTools.TrackerToolNames;

    public static IReadOnlyList<McpToolGroup> Roadmap => WorkMcpTools.Roadmap;

    public static IReadOnlyList<McpToolGroup> Devbook => DevbookMcpTools.Devbook;

    public static IReadOnlyList<McpToolGroup> Brain => BrainMcpTools.Brain;

    public static McpToolGroup Sessions => SessionsMcpTools.Sessions;

    public static IReadOnlyList<McpToolGroup> Surface => SessionsMcpTools.Surface;

    public static IReadOnlyList<string> SurfaceToolNames => SessionsMcpTools.SurfaceToolNames;

    public static McpToolGroup Usage => SessionsMcpTools.Usage;

    public static McpToolGroup Schedules => SessionsMcpTools.Schedules;

    public static IReadOnlyList<McpToolGroup> SessionRequests => SessionsMcpTools.SessionRequests;

    public static McpToolGroup Loops => SessionsMcpTools.Loops;

    public static IReadOnlyList<McpToolGroup> Digest => SessionsMcpTools.Digest;

    public static IReadOnlyList<McpToolGroup> Impediments => GoalsMcpTools.Impediments;

    public static IReadOnlyList<McpToolGroup> Goals => GoalsMcpTools.Goals;

    public static IReadOnlyList<McpToolGroup> Notifications => NotificationsMcpTools.Notifications;

    public static IReadOnlyList<McpToolGroup> Inbox => InboxMcpTools.Inbox;

    public static McpToolGroup Events => EventsMcpTools.Events;

    public static McpToolGroup Repositories => RepositoriesMcpTools.Repositories;

    public static McpToolGroup Windows => ChannelMcpTools.Windows;

    public static bool IsExposed(string toolName, IAppFeatureSettings features) => Catalog.IsExposed(toolName, features);

    public static bool IsCallable(string toolName, IAppFeatureSettings features) => Catalog.IsCallable(toolName, features);
}

/// <summary>The composed scopes, as <see cref="BacklogMcpTools.Catalog"/> holds them.</summary>
internal static class McpToolScopes
{
    public static IReadOnlyDictionary<string, string> All => BacklogMcpTools.Catalog.Scopes;

    public static IReadOnlySet<string> RequesterTools => BacklogMcpTools.Catalog.RequesterTools;

    public static string? ScopeOf(string? toolName) => BacklogMcpTools.Catalog.ScopeOf(toolName);

    public static (string Argument, string Scope)? ArgumentScopeOf(string? toolName, IDictionary<string, JsonElement>? arguments) =>
        BacklogMcpTools.Catalog.ArgumentScopeOf(toolName, arguments);
}

/// <summary>The composed refresh notices, and the two the tests name.</summary>
internal static class McpRefreshMap
{
    public const string EventsPaneChanged = EventsMcpTools.EventsPaneChanged;

    public const string SessionsNotRefreshedYet = SessionsMcpTools.SessionsNotRefreshedYet;

    public static IReadOnlyDictionary<string, string> Notices => BacklogMcpTools.Catalog.RefreshNotices;
}
