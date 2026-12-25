namespace Backlog.Modules.Work.UI.Tasks;

/// <summary>
/// How the Board's columns and the rail's plans were left on this device, kept by the host beside the view the
/// shell reopens on. The List layout keeps no grouping choice: it always draws the plan
/// rail (local ADR 0097 §13). The Calendar's range is the Calendar's own view choice
/// (local ADR 0099 §1).
/// </summary>
public interface ITasksViewPreferences
{
    /// <summary>What the Board's columns are grouped by.</summary>
    TaskBoardGrouping BoardGrouping { get; }

    void SetBoardGrouping(TaskBoardGrouping grouping);

    /// <summary>The order of the rail's plans and which of them are for later.</summary>
    PlanArrangement PlanArrangement { get; }

    void SetPlanArrangement(PlanArrangement arrangement);
}
