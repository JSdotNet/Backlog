using Backlog.Infrastructure.Mcp;
using Backlog.SharedKernel.Mcp;

namespace Backlog.Modules.Work.Adapters.Goals.Mcp;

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
    public const string GoalChanges = "IGoals.Changed, held on GoalChangeNotice, raised for GoalChanged: the Goals view and goal attachments";

    /// <summary>The notice an impediment write raises.</summary>
    public const string ImpedimentChanges = "IImpediments.Changed, held on ImpedimentSaved: the Goals view and the stand-up's impediments";

    /// <summary>
    /// The impediment tools beside <c>set_blocked</c> — raise, move, and link and unlink what
    /// an impediment holds back: Work's, beside its tasks, so their own group (local ADR 0097 §5, ADR 0097 §12).
    /// </summary>
    public static McpToolGroup Impediments { get; } = new(
        FeatureKey: null,
        typeof(ImpedimentTools),
        [ImpedimentTools.RaiseImpediment, ImpedimentTools.SetImpedimentState, ImpedimentTools.LinkToImpediment, ImpedimentTools.UnlinkFromImpediment]);

    /// <summary>
    /// The goal tools: read the goals and the iterations they are read over, set, edit and
    /// delete one, attach and detach its work. Beside <see cref="Impediments"/> rather than in
    /// it: a goal and an impediment are two things a model is told about.
    /// </summary>
    public static McpToolGroup Goals { get; } = new(
        FeatureKey: null,
        typeof(GoalTools),
        [
            GoalTools.ListGoals,
            GoalTools.ReadIterations,
            GoalTools.CreateGoal,
            GoalTools.UpdateGoal,
            GoalTools.AttachToGoal,
            GoalTools.DetachFromGoal,
            GoalTools.DeleteGoal
        ]);

    /// <summary>The goal groups, scopes and notices.</summary>
    public static McpToolSet Tools { get; } = new(
        [Impediments, Goals],
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            [GoalTools.ListGoals] = McpScopes.WorkRead,
            [GoalTools.ReadIterations] = McpScopes.WorkRead,

            [GoalTools.CreateGoal] = McpScopes.WorkWrite,
            [GoalTools.UpdateGoal] = McpScopes.WorkWrite,
            [GoalTools.AttachToGoal] = McpScopes.WorkWrite,
            [GoalTools.DetachFromGoal] = McpScopes.WorkWrite,
            [ImpedimentTools.RaiseImpediment] = McpScopes.WorkWrite,
            [ImpedimentTools.SetImpedimentState] = McpScopes.WorkWrite,
            [ImpedimentTools.LinkToImpediment] = McpScopes.WorkWrite,
            [ImpedimentTools.UnlinkFromImpediment] = McpScopes.WorkWrite,

            // Deleting a goal is hard to undo: Windows Hello asks the person (local ADR 0093 §17).
            [GoalTools.DeleteGoal] = McpScopes.WorkAdmin,
        },
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [GoalTools.CreateGoal] = GoalChanges,
            [GoalTools.UpdateGoal] = GoalChanges,
            [GoalTools.AttachToGoal] = GoalChanges,
            [GoalTools.DetachFromGoal] = GoalChanges,
            [GoalTools.DeleteGoal] = GoalChanges,

            [ImpedimentTools.RaiseImpediment] = ImpedimentChanges,
            [ImpedimentTools.SetImpedimentState] = ImpedimentChanges,
            [ImpedimentTools.LinkToImpediment] = ImpedimentChanges,
            [ImpedimentTools.UnlinkFromImpediment] = ImpedimentChanges,
        });
}
