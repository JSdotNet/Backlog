using Backlog.Modules.Work.Abstractions.Plans.DataTransferObjects;
using Backlog.Modules.Work.Abstractions.Plans.Services;
using Backlog.SharedKernel;

namespace Backlog.Modules.Work.Abstractions.Plans;

/// <summary>
/// The window an effort sizes: the hours it needs, counted forward through the person's
/// working week from its start. One formula for the import that stores a window and for every
/// reader that draws or reports one still sized by its effort. A day counts whole; a start on a
/// day not worked moves to the next worked day; a week with no working hours reads as
/// <see cref="WorkingHours.Default"/>.
/// <para>Here so the roadmap view, Insights and the MCP tool reach it. A pace or week change
/// never writes a window: that write would overwrite another PC's edit.</para></summary>
/// <remarks>Rule: .devbook/domain/work/features.plan.md#placing-a-plan-in-time (local ADR 0019 §1)</remarks>
public static class EffortWindow
{
    /// <summary>The first worked day on or after <paramref name="day"/> — where a window
    /// from <paramref name="day"/> starts.</summary>
    public static DateOnly FirstWorkedDay(DateOnly day, WorkingHours week)
    {
        ArgumentNullException.ThrowIfNull(week);
        return week.FirstWorkedDay(day);
    }

    /// <summary>
    /// The last day of a window from <paramref name="start"/> that a gathered total
    /// needs at <paramref name="velocity"/>, counted in <paramref name="week"/>
    /// (<see cref="WorkingHours.LastDayOf(DateOnly, decimal, decimal)"/>). The effort is
    /// multiplied by the week's length before dividing by the pace, so 4 points at 4 a week is
    /// exactly one week of hours rather than a hair over it.
    /// </summary>
    /// <param name="gatheredEffort">The story points gathered; zero or less is nothing
    /// estimated, which needs one working week.</param>
    /// <param name="velocity">Story points per working week; always positive.</param>
    public static DateOnly EndFrom(DateOnly start, int gatheredEffort, decimal velocity, WorkingHours week)
    {
        ArgumentNullException.ThrowIfNull(week);
        if (velocity <= 0) throw new ArgumentOutOfRangeException(nameof(velocity), velocity, "Velocity is always positive.");

        return gatheredEffort <= 0
            ? week.LastDayOf(start, week.Effective.PerWeek)
            : week.LastDayOf(start, gatheredEffort, velocity);
    }

    /// <summary>The longest a forecast of work in flight is drawn, in calendar days —
    /// ten years, so a stray estimate cannot stretch a bar across the calendar.</summary>
    public const int LongestForecastDays = 3650;

    /// <summary>
    /// Where the work left on an item already in flight should be done: the
    /// <paramref name="openEffort"/> left, counted from <paramref name="openFrom"/> at
    /// <paramref name="velocity"/> through the working week, the way a window is. Unlike
    /// a window, nothing left is not a default week: the open work ends on the first
    /// worked day it can be drawn on. Never more than <see cref="LongestForecastDays"/>.
    /// </summary>
    /// <param name="velocity">Story points per working week; always positive.</param>
    public static DateOnly ForecastEnd(DateOnly openFrom, int openEffort, decimal velocity, WorkingHours week)
    {
        ArgumentNullException.ThrowIfNull(week);

        var end = openEffort <= 0
            ? week.FirstWorkedDay(openFrom)
            : EndFrom(openFrom, openEffort, velocity, week);

        var latest = Math.Min((long)openFrom.DayNumber + LongestForecastDays - 1, DateOnly.MaxValue.DayNumber);
        return end.DayNumber > latest ? DateOnly.FromDayNumber((int)latest) : end;
    }

    /// <summary>Whether <paramref name="item"/>'s end is derived when it is read — the
    /// import placed it by its effort, and nobody has placed it since.</summary>
    public static bool IsDerived(RoadmapItemDto item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return item.PlacedByImport is ImportPlacement.Effort;
    }

    /// <summary>
    /// <paramref name="item"/> as it reads on <paramref name="today"/>: when the projection
    /// keeps it up, laid out part by part from the later of today and <paramref name="floor"/>
    /// (<see cref="RoadmapProjection.One"/>); anything else handed back as stored.
    /// </summary>
    /// <remarks>Rule: .devbook/domain/work/requirements.plan.md#requirement-a-plan-sized-by-its-effort-keeps-up-with-its-work</remarks>
    /// <param name="floor">The day after the item's latest predecessor ends; today when not
    /// given. A reader holding the whole plan reads it through
    /// <see cref="RoadmapProjection.Project"/> instead, which works the floors out.</param>
    public static RoadmapItemDto Derive(
        RoadmapItemDto item,
        RoadmapItemRollupDto? rollup,
        PacesInUseDto paces,
        DateOnly today,
        DateOnly? floor = null) =>
        RoadmapProjection.One(item, rollup, paces, today, floor).Item;

    /// <summary>Every item of <paramref name="items"/> as it reads on
    /// <paramref name="today"/>, each after what it waits on as that now stands
    /// (<see cref="RoadmapProjection.Project"/>).</summary>
    public static IReadOnlyList<RoadmapItemDto> Derive(
        IReadOnlyList<RoadmapItemDto> items,
        IReadOnlyDictionary<Guid, RoadmapItemRollupDto> rollups,
        PacesInUseDto paces,
        DateOnly today,
        IReadOnlyList<RoadmapMilestoneDto>? milestones = null) =>
        RoadmapProjection.Project(items, rollups, paces, today, milestones);

    /// <summary>
    /// The plan with every window sized by its effort read as the projection lays it out on
    /// <paramref name="today"/> — for a reader that reports the plan rather than draws it.
    /// Only the items sized by their effort are gathered, because gathering walks the
    /// backlog per item, and the paces are read once; a plan with none reads nothing more.
    /// <para>
    /// The contradictions are left as the plan worked them out, over the stored
    /// windows.
    /// </para>
    /// </summary>
    public static Task<RoadmapPlanDto> WithDerivedWindowsAsync(
        this RoadmapPlanDto plan,
        IRoadmapItemRollup rollups,
        IPlanningVelocity velocity,
        DateOnly today,
        CancellationToken cancellationToken = default) =>
        plan.WithDerivedWindowsAsync(rollups, velocity, today, _ => true, cancellationToken);

    /// <summary>
    /// The plan with the windows of the items <paramref name="reading"/> picks read as the
    /// projection lays them out on <paramref name="today"/> — for a reader that reports one
    /// slice of the plan. Each is still read after what it waits on: the predecessors it
    /// reaches are projected with it, and only the items sized by their effort among them
    /// are gathered. Every other item is handed back as stored.
    /// </summary>
    public static async Task<RoadmapPlanDto> WithDerivedWindowsAsync(
        this RoadmapPlanDto plan,
        IRoadmapItemRollup rollups,
        IPlanningVelocity velocity,
        DateOnly today,
        Func<RoadmapItemDto, bool> reading,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(rollups);
        ArgumentNullException.ThrowIfNull(velocity);
        ArgumentNullException.ThrowIfNull(reading);

        var reached = Reached(plan.Items, reading);
        var sized = reached.Where(IsDerived).ToList();
        if (sized.Count == 0) return plan;

        var gathered = await rollups.GatherPlanAsync(plan with { Items = sized }, cancellationToken).ConfigureAwait(false);
        var paces = await velocity.ReadPacesInUseAsync(cancellationToken).ConfigureAwait(false);

        var read = Derive(reached, gathered, paces, today, plan.Milestones).ToDictionary(item => item.Id);
        return plan with { Items = [.. plan.Items.Select(item => read.GetValueOrDefault(item.Id, item))] };
    }

    /// <summary>The items <paramref name="reading"/> picks and every item they wait on,
    /// directly or not, in the plan's order.</summary>
    private static List<RoadmapItemDto> Reached(IReadOnlyList<RoadmapItemDto> items, Func<RoadmapItemDto, bool> reading)
    {
        var byId = items.DistinctBy(item => item.Id).ToDictionary(item => item.Id);
        var reached = new HashSet<Guid>();
        var pending = new Stack<Guid>(items.Where(reading).Select(item => item.Id));

        while (pending.Count > 0)
        {
            var id = pending.Pop();
            if (!reached.Add(id)) continue;

            foreach (var waited in byId[id].DependsOn.Where(byId.ContainsKey)) pending.Push(waited);
        }

        return [.. items.Where(item => reached.Contains(item.Id)).DistinctBy(item => item.Id)];
    }
}
