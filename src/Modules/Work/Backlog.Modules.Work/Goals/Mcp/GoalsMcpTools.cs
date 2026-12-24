using Backlog.Infrastructure.Mcp;
using Backlog.SharedKernel.Mcp;

namespace Backlog.Modules.Work.Goals.Mcp;

/// <summary>
/// Work's goal MCP tool groups — the goals and the impediments — with the scope each tool
/// requires and the notice each write raises. Part of Work's inbound surface, shipped from
/// its adapters (local ADR 0085 §8, ADR 0097 §12); the channel composes it into the catalog.
/// Always listed: goals have no switch of their own — goals, impediments and the stand-up
/// are always on (local ADR 0097 §9).
/// </summary>
public static class GoalsMcpTools
{
    /// <summary>The notice a goal write raises.</summary>
    public const string GoalChanges = "IGoalChangeNotice, held on GoalChangeNotice, raised for GoalChanged: the Goals view and goal attachments";

    /// <summary>The notice an impediment write raises.</summary>
    public const string ImpedimentChanges = "IImpedimentChangeNotice, held on ImpedimentSaved: the Goals view and the stand-up's impediments";

    /// <summary>
    /// The impediment tools beside <c>set_blocked</c> — raise, move, and link and unlink what
    /// an impediment holds back: Work's, beside its tasks, so their own groups, one per use case
    /// (local ADR 0097 §5, ADR 0097 §12, local ADR 0085 §8).
    /// </summary>
    public static IReadOnlyList<McpToolGroup> Impediments { get; } =
    [
        Group(typeof(RaiseImpedimentForAgent.Tool), RaiseImpedimentForAgent.Tool.Name),
        Group(typeof(SetImpedimentState.Tool), SetImpedimentState.Tool.Name),
        Group(typeof(LinkToImpediment.Tool), LinkToImpediment.Tool.Name),
        Group(typeof(UnlinkFromImpediment.Tool), UnlinkFromImpediment.Tool.Name),
    ];

    /// <summary>
    /// The goal tools: read the goals and the iterations they are read over, set, edit and
    /// delete one, attach and detach its work. Beside <see cref="Impediments"/> rather than in
    /// them: a goal and an impediment are two things a model is told about.
    /// </summary>
    public static IReadOnlyList<McpToolGroup> Goals { get; } =
    [
        Group(typeof(ListGoalsForAgent.Tool), ListGoalsForAgent.Tool.Name),
        Group(typeof(ReadIterations.Tool), ReadIterations.Tool.Name),
        Group(typeof(CreateGoalForAgent.Tool), CreateGoalForAgent.Tool.Name),
        Group(typeof(UpdateGoal.Tool), UpdateGoal.Tool.Name),
        Group(typeof(AttachToGoalForAgent.Tool), AttachToGoalForAgent.Tool.Name),
        Group(typeof(DetachFromGoalForAgent.Tool), DetachFromGoalForAgent.Tool.Name),
        Group(typeof(DeleteGoalForAgent.Tool), DeleteGoalForAgent.Tool.Name),
    ];

    /// <summary>The goal groups, scopes and notices.</summary>
    public static McpToolSet Tools { get; } = new(
        [.. Impediments, .. Goals],
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            [ListGoalsForAgent.Tool.Name] = McpScopes.WorkRead,
            [ReadIterations.Tool.Name] = McpScopes.WorkRead,

            [CreateGoalForAgent.Tool.Name] = McpScopes.WorkWrite,
            [UpdateGoal.Tool.Name] = McpScopes.WorkWrite,
            [AttachToGoalForAgent.Tool.Name] = McpScopes.WorkWrite,
            [DetachFromGoalForAgent.Tool.Name] = McpScopes.WorkWrite,
            [RaiseImpedimentForAgent.Tool.Name] = McpScopes.WorkWrite,
            [SetImpedimentState.Tool.Name] = McpScopes.WorkWrite,
            [LinkToImpediment.Tool.Name] = McpScopes.WorkWrite,
            [UnlinkFromImpediment.Tool.Name] = McpScopes.WorkWrite,

            // Deleting a goal is hard to undo: Windows Hello asks the person (local ADR 0093 §17).
            [DeleteGoalForAgent.Tool.Name] = McpScopes.WorkAdmin,
        },
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [CreateGoalForAgent.Tool.Name] = GoalChanges,
            [UpdateGoal.Tool.Name] = GoalChanges,
            [AttachToGoalForAgent.Tool.Name] = GoalChanges,
            [DetachFromGoalForAgent.Tool.Name] = GoalChanges,
            [DeleteGoalForAgent.Tool.Name] = GoalChanges,

            [RaiseImpedimentForAgent.Tool.Name] = ImpedimentChanges,
            [SetImpedimentState.Tool.Name] = ImpedimentChanges,
            [LinkToImpediment.Tool.Name] = ImpedimentChanges,
            [UnlinkFromImpediment.Tool.Name] = ImpedimentChanges,
        });

    private static McpToolGroup Group(Type tool, string name) => new(FeatureKey: null, tool, [name]);
}
