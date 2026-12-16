using Backlog.Modules.Work.Abstractions.Plans;
using Backlog.Modules.Work.Plans.DomainModels;
using Backlog.SharedKernel;

namespace Backlog.Modules.Work.Plans.Services;

/// <summary>
/// Where an import places an item's window: plain arithmetic over the dates the plan
/// holds, the effort the tasks registered, the reader's pace and working week — nothing
/// is estimated here. The end is the <c>due:</c>, else where the effort runs out
/// (<see cref="EffortWindow"/>).
/// </summary>
/// <remarks>Rule: .devbook/domain/work/features.plan.md#placing-a-plan-in-time (local ADR 0013 §4, local ADR 0019)</remarks>
public static class ImportedPlanPlacement
{
    /// <summary>The day after the latest of <paramref name="predecessorEnds"/>, or
    /// <paramref name="today"/> when the item waits on nothing. Not yet moved to a
    /// worked day: <see cref="Place"/> does that, for every caller alike. The keep-up
    /// projection's own rule (<see cref="RoadmapProjection.StartAfter"/>), so the import
    /// and the projection floor an item alike.</summary>
    public static DateOnly StartAfter(IEnumerable<DateOnly> predecessorEnds, DateOnly today) =>
        RoadmapProjection.StartAfter(predecessorEnds, today);

    /// <summary>
    /// The window from the first worked day on or after <paramref name="start"/>
    /// (local ADR 0019 §1), and the rule that placed it. A <paramref name="due"/> before that
    /// gives a one-day window on the due date; the plan reports the contradiction, never corrects it.
    /// </summary>
    /// <param name="gatheredEffort">The story points the plan's tasks registered;
    /// zero when nothing estimated was gathered.</param>
    /// <param name="velocity">Story points per working week; always positive.</param>
    /// <param name="week">The working week the effort is counted through.</param>
    public static (PlannedWindow Window, ImportPlacement Placement) Place(
        DateOnly start,
        DateOnly? due,
        int gatheredEffort,
        decimal velocity,
        WorkingHours week)
    {
        ArgumentNullException.ThrowIfNull(week);

        var from = EffortWindow.FirstWorkedDay(start, week);

        if (due is { } end)
        {
            return (end < from ? PlannedWindow.Of(end, end) : PlannedWindow.Of(from, end), ImportPlacement.DueDate);
        }

        // The one formula every reader derives such a window with, so what the import
        // stores is what the roadmap draws until the effort, the pace or the week changes.
        return (PlannedWindow.Of(from, EffortWindow.EndFrom(from, gatheredEffort, velocity, week)), ImportPlacement.Effort);
    }
}
