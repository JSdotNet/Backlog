using System.Text.Json;

using Backlog.Modules.Sessions.Abstractions;
using Backlog.SharedKernel.Mcp;

namespace Backlog.Infrastructure.Mcp;

/// <summary>
/// Which scope each served tool requires (local ADR 0058 §4), beside the group table that says
/// which flag lists it (<see cref="BacklogMcpTools"/>).
/// <para>
/// <b>Per tool, not per group, because a group is a flag's unit and a scope is not.</b> The
/// tracker group holds reads and writes behind one switch; §4 gives them two scopes. So the
/// table names every tool, and a test holds it to <see cref="BacklogMcpTools.ToolNames"/>
/// both ways: a tool with no scope here is one no grant can call, which is fallback-deny doing
/// its job on a tool somebody forgot to map.
/// </para>
/// <para>
/// No tool requires <see cref="McpScopes.DevbookDecide"/>: approving and accepting are not
/// served over MCP at all (§7). <see cref="McpScopes.TelemetryWrite"/> has no tool: it guards a
/// route. <see cref="McpScopes.InboxCapture"/> is <c>capture_to_inbox</c> alone — write-only, so
/// the Inbox's reads and its archive are the backlog's <c>work:read</c> and <c>work:write</c>. <see cref="McpScopes.AgentsGrant"/>
/// guards the granting tools, whose rules the host enforces beyond the scope.
/// </para>
/// </summary>
public static class McpToolScopes
{
    private static readonly Dictionary<string, string> ByTool = Build();

    /// <summary>Every served tool and the scope it requires.</summary>
    public static IReadOnlyDictionary<string, string> All => ByTool;

    /// <summary>
    /// The tools served under no scope that a requester may call: <c>request_access</c> alone,
    /// because an agent that lacks a scope is the one that must ask for it (local ADR 0058 §5).
    /// A requester holds a scope beyond <see cref="McpScopes.SinglePurpose"/>, so a grant made
    /// for one route or hook asks for nothing. Named here, beside the table, so a tool reaches
    /// no caller by being forgotten: one in neither still meets the fallback-deny.
    /// </summary>
    public static IReadOnlySet<string> RequesterTools { get; } =
        new HashSet<string>([AccessTools.RequestAccess], StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The scope <paramref name="toolName"/> requires, or null for a tool this table does not
    /// name — which the call filter refuses rather than lets through. Matched without regard
    /// to case, for the reason <see cref="BacklogMcpTools.IsCallable"/> gives: a refusal must
    /// not rest on how loosely a dispatcher matches names.
    /// </summary>
    public static string? ScopeOf(string? toolName) =>
        toolName is not null && ByTool.TryGetValue(toolName, out var scope) ? scope : null;

    /// <summary>
    /// The arguments that need a scope beyond their tool's, and the scope: <c>images</c> on
    /// <c>notify</c> and <c>ask</c> needs <see cref="McpScopes.RunsWrite"/> (local ADR 0039 §8).
    /// Reporting a run already lets a caller send evidence screenshots, so that scope gains no new
    /// reach, and the Question hook's grant, which holds <see cref="McpScopes.NotifyAsk"/> alone,
    /// cannot attach.
    /// </summary>
    public static IReadOnlyList<(string Tool, string Argument, string Scope)> ArgumentScopes { get; } =
    [
        (NotificationTools.Notify, NotificationTools.ImagesArgument, McpScopes.RunsWrite),
        (NotificationTools.Ask, NotificationTools.ImagesArgument, McpScopes.RunsWrite),
    ];

    /// <summary>
    /// The argument of a call to <paramref name="toolName"/> that needs a scope beyond
    /// <see cref="ScopeOf"/>, as the caller spelled it, and that scope; or null when its
    /// <paramref name="arguments"/> need none. An argument counts when it is present and is neither
    /// null nor an empty array, so a client that sends <c>images: []</c> is held to the tool's own
    /// scope, as one that leaves it out. Tool and argument are both matched without regard to case:
    /// <c>Images</c> needs the scope <c>images</c> does, whatever the SDK's binder makes of it,
    /// which refuses too much rather than too little.
    /// </summary>
    public static (string Argument, string Scope)? ArgumentScopeOf(string? toolName, IDictionary<string, JsonElement>? arguments)
    {
        if (toolName is null || arguments is null) return null;

        foreach (var (tool, argument, scope) in ArgumentScopes)
        {
            if (!string.Equals(tool, toolName, StringComparison.OrdinalIgnoreCase)) continue;

            foreach (var (name, value) in arguments)
            {
                if (string.Equals(name, argument, StringComparison.OrdinalIgnoreCase) && Carries(value)) return (name, scope);
            }
        }

        return null;

        static bool Carries(JsonElement value) => value.ValueKind switch
        {
            JsonValueKind.Undefined or JsonValueKind.Null => false,
            JsonValueKind.Array => value.GetArrayLength() > 0,
            _ => true,
        };
    }

    private static Dictionary<string, string> Build()
    {
        var table = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        void Map(string scope, params IEnumerable<string> tools)
        {
            foreach (var tool in tools) table.Add(tool, scope);
        }

        Map(McpScopes.WorkRead,
            TrackerTools.FindItem, TrackerTools.ReadItem, TrackerTools.ListDevbookReferences,
            ChangeTools.ListChangeSets,
            WorkTools.ListEntries, WorkTools.GetPlanItems,
            RoadmapTools.GetPlannedWork, RoadmapTools.GetRoadmap,
            GoalTools.ListGoals, GoalTools.ReadIterations,
            InboxTools.ListInboxItems, InboxTools.ReadInboxItem);

        Map(McpScopes.WorkWrite,
            TrackerTools.CreateItem, TrackerTools.Comment, TrackerTools.Transition, TrackerTools.SetBlocked,
            TrackerTools.SetDevbookReferences,
            ChangeTools.ProposeRestore,
            GoalTools.CreateGoal, GoalTools.UpdateGoal, GoalTools.AttachToGoal, GoalTools.DetachFromGoal,
            ImpedimentTools.RaiseImpediment, ImpedimentTools.SetImpedimentState,
            ImpedimentTools.LinkToImpediment, ImpedimentTools.UnlinkFromImpediment,
            DevbookTools.CaptureNote,
            InboxTools.ArchiveInboxItem,
            EventTools.AddKnowledgeEvent);

        Map(McpScopes.WorkAdmin, GoalTools.DeleteGoal);

        Map(McpScopes.DevbookRead,
            DevbookTools.ListKnowledgeContexts, DevbookTools.ReadKnowledgeChapter, DevbookTools.ListAnnotations,
            DecisionTools.GetState, DecisionTools.ListNotes,
            SyncDirectionTools.ListSyncDirections,
            DevbookTools.ListBrainReviews);

        // devbook_set_state is a write because over MCP it sets draft and nothing else (§7).
        Map(McpScopes.DevbookWrite,
            DevbookTools.ResolveAnnotation,
            DecisionTools.PostNote, DecisionTools.ResolveNote, DecisionTools.SetState);

        // The sessions inventory rides with the run tools: it reads what the delivery
        // surface reports into, behind the same flag.
        Map(McpScopes.RunsWrite,
            [.. DeliverySurfaceOperations.All,
            TrackerTools.LinkChange, TrackerTools.LinkSession,
            UsageTools.ListRunUsage,
            SessionTools.ListSessions,
            ScheduleTools.ReportScheduleRun, LoopTools.CheckIn]);

        // A capture into the Inbox, write-only: its reads and its archive are the backlog's.
        Map(McpScopes.InboxCapture, InboxTools.CaptureToInbox);

        Map(McpScopes.NotifyAsk,
            NotificationTools.Notify, NotificationTools.Ask, NotificationTools.GetAnswer, NotificationTools.Close);

        Map(McpScopes.UiOpen, WindowTools.OpenWindow);

        Map(McpScopes.AgentsGrant,
            GrantTools.ListAgentRequests, GrantTools.GrantAgent, GrantTools.EditAgentScopes, GrantTools.RevokeAgent);

        Map(McpScopes.SessionsDispatch,
            SessionRequestTools.ClaimSessionRequest, SessionRequestTools.MarkSessionRequest,
            SessionRequestTools.ListSessionRequests,
            SessionRequestTools.ClaimDelivery, SessionRequestTools.MarkDelivery, SessionRequestTools.ListDeliveries);

        return table;
    }
}
