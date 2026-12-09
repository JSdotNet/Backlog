using System.Globalization;

using Backlog.Modules.Work.Abstractions.Goals;
using Backlog.Modules.Work.Abstractions.Goals.DataTransferObjects;
using Backlog.Modules.Work.Abstractions.Plans.DataTransferObjects;
using Backlog.UI.Components.Roadmap;

namespace Backlog.Modules.Work.UI.Roadmap;

/// <summary>
/// What the Goals band is drawn from, read in process: the Stand-up Reading's goals — the
/// same reading the Goals view draws, in the person's goal order (<see cref="GoalOrder"/>),
/// each with its due day, <c>done/total</c>, standing and landing date — the goals'
/// attachments, and the open impediments.
/// </summary>
/// <param name="Goals">The stand-up's goals, in goal order.</param>
/// <param name="Attachments">Every goal as stored, for what it holds; matched by id.</param>
/// <param name="Impediments">The impediments; only the open ones mark a bar.</param>
public sealed record RoadmapGoalsReading(
    IReadOnlyList<StandUpGoalDto> Goals,
    IReadOnlyList<GoalDto> Attachments,
    IReadOnlyList<ImpedimentDto> Impediments)
{
    /// <summary>No goal and no impediment: the band is not drawn and no bar is marked.</summary>
    public static RoadmapGoalsReading Empty { get; } = new([], [], []);
}

/// <summary>
/// The Goals band (local ADR 0075 §4,
/// <c>.devbook/domain/work/features.plan.md#the-goals-band</c>): a band below the milestones'
/// Dates band with one row per goal, in goal order, and the marks the goals and the open
/// impediments put on the plan bars.
/// <list type="bullet">
/// <item>A goal's <b>span</b> runs from the earliest start among the bars of the plans it
/// holds — or, holding no plan on the Roadmap, the day its first item was attached — to its
/// due day as Goal Forecast works it out. It is locked: a due day changes in the goal's
/// editor, never on the timeline.</item>
/// <item>The span says the title and <c>done/total</c>; <b>At risk</b> is a chip on it that
/// reads the words, in the warning colour, so it never reads as an impediment's ⚠.</item>
/// <item>The <b>landing date</b> is a marker on the goal's row; none without one.</item>
/// <item>Each bar of a plan a goal holds by its tag carries the goal's mark,
/// <c>◆n</c> by the goal's place in the band; a plan's entry another goal holds as a task
/// changes nothing on it. Selecting the span picks out those bars.</item>
/// <item>A plan an open impediment holds back — by its tag or through one of its entries —
/// carries a warning titled with the first-raised such impediment.</item>
/// </list>
/// With no goal the band is not drawn, and with nothing else on the chart neither is it.
/// Pure: the same reading draws the same band.
/// </summary>
public static class RoadmapGoalsBand
{
    /// <summary>The band's group id.</summary>
    public const string GroupId = "(goals)";

    /// <summary>The band's title in the chart's sidebar.</summary>
    public const string GroupTitle = "Goals";

    /// <summary>What a goal's span id starts with; a goal's id follows it.</summary>
    public const string BarPrefix = "goal:";

    /// <summary>What a goal's landing marker's id starts with.</summary>
    public const string LandingPrefix = "goal-lands:";

    private const string RowPrefix = "goals::";

    /// <summary>The band's first row, which carries its name alone and holds nothing — so
    /// the narrow sidebar gives every goal's row to the goal's title rather than squeezing
    /// the band's name in front of the first one. A goal row, so nothing is placed on it.</summary>
    public const string NameRowId = RowPrefix + "(name)";

    /// <summary>The span id of the goal <paramref name="goalId"/>.</summary>
    public static string BarIdOf(Guid goalId) => BarPrefix + goalId.ToString("N", CultureInfo.InvariantCulture);

    /// <summary>The landing marker id of the goal <paramref name="goalId"/>.</summary>
    public static string LandingIdOf(Guid goalId) => LandingPrefix + goalId.ToString("N", CultureInfo.InvariantCulture);

    /// <summary>The row id of the goal <paramref name="goalId"/>.</summary>
    public static string RowIdOf(Guid goalId) => RowPrefix + goalId.ToString("N", CultureInfo.InvariantCulture);

    /// <summary>
    /// <paramref name="view"/> with the Goals band and the plan bars' marks.
    /// </summary>
    /// <param name="items">The plan's items, for each bar's tag.</param>
    /// <param name="rollups">Each item's gathered work, for its entries; null when the plan
    /// was read without it — an impediment then marks a plan by its tag alone.</param>
    public static RoadmapTimelineModel With(
        RoadmapTimelineModel view,
        IReadOnlyList<RoadmapItemDto> items,
        IReadOnlyDictionary<Guid, RoadmapItemRollupDto>? rollups,
        RoadmapGoalsReading reading)
    {
        ArgumentNullException.ThrowIfNull(view);
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(reading);

        if (!view.HasAnythingToDraw) return view;

        var tagOf = items.ToDictionary(item => item.Id, item => Bare(item.Tag));
        var open = reading.Impediments.Where(impediment => impediment.IsOpen).OrderBy(impediment => impediment.RaisedOn).ToList();
        var stored = reading.Attachments.ToDictionary(goal => goal.Id);

        // Which goal holds each plan by its tag, and its place in the band: a plan is held
        // by one goal at most, and a task attachment marks no plan.
        var goalOfPlan = new Dictionary<string, (int Place, StandUpGoalDto Goal)>(StringComparer.OrdinalIgnoreCase);
        for (var place = 0; place < reading.Goals.Count; place++)
        {
            var goal = reading.Goals[place];
            foreach (var tag in PlansOf(stored.GetValueOrDefault(goal.Id))) goalOfPlan.TryAdd(tag, (place + 1, goal));
        }

        List<RoadmapBar> Mark(IEnumerable<RoadmapBar> bars) =>
        [
            .. bars.Select(bar =>
            {
                if (RoadmapPlanView.NodeIdOf(bar.Id) is not { } node || !tagOf.TryGetValue(node, out var tag)) return bar;

                var marked = bar;
                var lines = new List<string>();

                if (tag.Length > 0 && goalOfPlan.TryGetValue(tag, out var holder))
                {
                    var title = $"Goal {holder.Place}: {holder.Goal.Title}";
                    marked = marked with { Mark = new RoadmapBarMark($"◆{holder.Place.ToString(CultureInfo.InvariantCulture)}", title) };
                    lines.Add(title);
                }

                var entries = EntriesOf(rollups?.GetValueOrDefault(node));
                if (open.FirstOrDefault(impediment => impediment.HoldsBack.Any(item => HoldsBack(item, tag, entries))) is { } holding)
                {
                    marked = marked with { Warning = holding.Title };
                    lines.Add($"Held back: {holding.Title}");
                }

                return lines.Count == 0 ? bar : marked with { Detail = Join(marked.Detail, lines) };
            })
        ];

        var bars = Mark(view.Bars);
        var hidden = Mark(view.HiddenBars);

        if (reading.Goals.Count == 0) return view with { Bars = bars, HiddenBars = hidden };

        var measured = bars.Concat(hidden).ToList();
        var drawn = bars.Select(bar => bar.Id).ToHashSet(StringComparer.Ordinal);
        var rows = new List<RoadmapRow> { new(NameRowId, string.Empty, RoadmapRowKind.Milestones) };
        var spans = new List<RoadmapBar>();
        var landings = new List<RoadmapMilestone>();
        var picks = new Dictionary<string, IReadOnlyList<string>>(view.PicksOut, StringComparer.Ordinal);

        for (var place = 0; place < reading.Goals.Count; place++)
        {
            var goal = reading.Goals[place];
            var held = PlansOf(stored.GetValueOrDefault(goal.Id)).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var planBars = measured
                .Where(bar => RoadmapPlanView.NodeIdOf(bar.Id) is { } node
                              && tagOf.TryGetValue(node, out var tag) && tag.Length > 0 && held.Contains(tag))
                .ToList();

            var due = goal.DueDate;
            var start = planBars.Count > 0
                ? planBars.Min(bar => bar.Start)
                : FirstAttached(stored.GetValueOrDefault(goal.Id)) ?? due;
            if (start > due) start = due;

            var rowId = RowIdOf(goal.Id);
            var barId = BarIdOf(goal.Id);
            var atRisk = goal.Standing == GoalStanding.AtRisk;
            var count = $"{goal.Progress.Done.ToString(CultureInfo.InvariantCulture)}/{goal.Progress.Total.ToString(CultureInfo.InvariantCulture)}";
            var late = goal.LandsOn is { } lands && lands > due;

            rows.Add(new RoadmapRow(rowId, goal.Title, RoadmapRowKind.Milestones));
            spans.Add(new RoadmapBar(
                barId,
                rowId,
                $"{goal.Title} {count}",
                start,
                due,
                Detail: string.Join('\n', DetailOf(goal, count, late)),
                Locked: true,
                Warning: atRisk ? "At risk" : null,
                WarningInWords: true,
                Mark: new RoadmapBarMark($"◆{(place + 1).ToString(CultureInfo.InvariantCulture)}", $"Goal {(place + 1).ToString(CultureInfo.InvariantCulture)}")));

            if (goal.LandsOn is { } landing)
            {
                landings.Add(new RoadmapMilestone(
                    LandingIdOf(goal.Id),
                    rowId,
                    late ? $"lands {Day(landing)}, after its due day" : $"lands {Day(landing)}",
                    landing,
                    RoadmapMarker.Diamond,
                    Detail: late ? $"{goal.Title} lands after its due day, {Day(due)}" : $"{goal.Title} lands by its due day, {Day(due)}"));
            }

            picks[barId] = [.. planBars.Select(bar => bar.Id).Where(drawn.Contains)];
        }

        var groups = view.Groups.ToList();
        var after = groups.FindIndex(group => group.Id == RoadmapPlanView.MilestoneGroupId);
        groups.Insert(after + 1, new RoadmapGroup(GroupId, GroupTitle, rows));

        return view with
        {
            Groups = groups,
            Bars = [.. spans, .. bars],
            Milestones = [.. view.Milestones, .. landings],
            HiddenBars = hidden,
            PicksOut = picks,
        };
    }

    /// <summary>Whether <paramref name="rowId"/> is a goal's row, on which nothing is placed.</summary>
    public static bool IsGoalRow(string? rowId) => rowId is not null && rowId.StartsWith(RowPrefix, StringComparison.Ordinal);

    /// <summary>Whether <paramref name="barId"/> is a goal's span or landing marker, which
    /// no editor opens.</summary>
    public static bool IsGoal(string? barId) =>
        barId is not null && (barId.StartsWith(BarPrefix, StringComparison.Ordinal) || barId.StartsWith(LandingPrefix, StringComparison.Ordinal));

    private static IEnumerable<string> DetailOf(StandUpGoalDto goal, string count, bool late)
    {
        if (goal.Standing == GoalStanding.AtRisk) yield return "At risk";
        yield return $"{count} done";
        yield return goal.DueIsIterationEnd ? $"Due {Day(goal.DueDate)}, the end of next" : $"Due {Day(goal.DueDate)}";
        yield return goal.LandsOn switch
        {
            { } lands when late => $"Lands {Day(lands)}, after its due day",
            { } lands => $"Lands {Day(lands)}",
            _ => "No landing date",
        };
        yield return "The due day is changed in the goal's editor";
    }

    /// <summary>The bare tags of the plans <paramref name="goal"/> holds.</summary>
    private static IEnumerable<string> PlansOf(GoalDto? goal) =>
        goal is null
            ? []
            : goal.Attachments
                .Where(attachment => attachment.Item.Kind == GoalAttachmentKind.Plan)
                .Select(attachment => Bare(attachment.Item.PlanTag))
                .Where(tag => tag.Length > 0);

    private static DateOnly? FirstAttached(GoalDto? goal) =>
        goal is { Attachments.Count: > 0 } ? goal.Attachments.Min(attachment => attachment.AttachedOn) : null;

    /// <summary>The ids of the backlog entries an item gathered.</summary>
    private static HashSet<Guid> EntriesOf(RoadmapItemRollupDto? rollup)
    {
        var ids = new HashSet<Guid>();
        if (rollup is null) return ids;

        foreach (var entry in rollup.BacklogEntries)
        {
            if (Guid.TryParse(entry.Key, out var id)) ids.Add(id);
        }

        return ids;
    }

    private static bool HoldsBack(HeldBackItemDto item, string tag, HashSet<Guid> entries) => item.Kind switch
    {
        HeldBackKind.Plan => tag.Length > 0 && string.Equals(Bare(item.PlanTag), tag, StringComparison.OrdinalIgnoreCase),
        HeldBackKind.Task => item.TaskId is { } id && entries.Contains(id),
        _ => false,
    };

    private static string Bare(string? tag) => (tag ?? string.Empty).Trim().TrimStart('+');

    private static string Day(DateOnly day) => day.ToString("d MMM", CultureInfo.InvariantCulture);

    private static string Join(string? detail, IEnumerable<string> lines) =>
        string.Join('\n', new[] { detail }.Concat(lines).Where(line => !string.IsNullOrWhiteSpace(line)));
}
