namespace Backlog.Modules.Work.UI.Tasks;

/// <summary>
/// How the person arranged the plan rail: the order of its plans and which of them are for
/// later. Plans are named by <see cref="TasksDesktopState.PlanKey"/>. A named plan the rail
/// does not show keeps its place, so a narrower repository scope loses nothing.
/// </summary>
/// <remarks>Rule: .devbook/domain/work/requirements.task.md#requirement-the-person-orders-the-plans-on-the-rail</remarks>
/// <param name="Order">The placed plans, first to last. A plan not named follows them.</param>
/// <param name="Later">The plans marked for later, in no order of their own.</param>
public sealed record PlanArrangement(IReadOnlyList<string> Order, IReadOnlyList<string> Later)
{
    /// <summary>Nothing arranged: the plans in the order they come.</summary>
    public static PlanArrangement None { get; } = new([], []);

    /// <summary>Whether the plan <paramref name="tag"/>, <c>+</c> optional, is for later.</summary>
    public bool IsLater(string tag) => Later.Contains(TasksDesktopState.PlanKey(tag), StringComparer.Ordinal);

    /// <summary>The plans in the person's order, those for later apart.</summary>
    public (IReadOnlyList<PlanRailPlan> Active, IReadOnlyList<PlanRailPlan> Later) Arrange(IReadOnlyList<PlanRailPlan> plans)
    {
        ArgumentNullException.ThrowIfNull(plans);

        var ordered = plans.OrderBy(plan => PlaceOf(TasksDesktopState.PlanKey(plan.Tag))).ToList();

        return ([.. ordered.Where(plan => !IsLater(plan.Tag))], [.. ordered.Where(plan => IsLater(plan.Tag))]);
    }

    /// <summary>The arrangement with <paramref name="tag"/> in the place, and the group, of
    /// <paramref name="target"/>: behind it when it came from above, before it when it came
    /// from below. Unchanged when either is not among <paramref name="plans"/>.</summary>
    /// <param name="plans">The plans the rail shows.</param>
    /// <param name="tag">The plan that moves.</param>
    /// <param name="target">The plan whose place it takes.</param>
    public PlanArrangement Place(IReadOnlyList<PlanRailPlan> plans, string tag, string target)
    {
        var shown = Shown(plans);
        var (key, targetKey) = (TasksDesktopState.PlanKey(tag), TasksDesktopState.PlanKey(target));
        var (from, to) = (shown.IndexOf(key), shown.IndexOf(targetKey));
        if (from < 0 || to < 0 || from == to) return this;

        var order = Order.Concat(shown).Distinct(StringComparer.Ordinal).Where(name => name != key).ToList();
        order.Insert(order.IndexOf(targetKey) + (from < to ? 1 : 0), key);

        return (this with { Order = order }).WithLater(tag, IsLater(target));
    }

    /// <summary>The arrangement with <paramref name="tag"/> first of the plans for later.</summary>
    public PlanArrangement PlaceFirstForLater(IReadOnlyList<PlanRailPlan> plans, string tag)
    {
        var key = TasksDesktopState.PlanKey(tag);
        var first = Arrange(plans).Later.FirstOrDefault(plan => TasksDesktopState.PlanKey(plan.Tag) != key);

        return PlaceBeside(plans, key, first, after: false).WithLater(tag, true);
    }

    /// <summary>The arrangement with <paramref name="tag"/> brought back from later, last of
    /// the other plans.</summary>
    public PlanArrangement PlaceLastActive(IReadOnlyList<PlanRailPlan> plans, string tag)
    {
        var key = TasksDesktopState.PlanKey(tag);
        var last = Arrange(plans).Active.LastOrDefault(plan => TasksDesktopState.PlanKey(plan.Tag) != key);

        return PlaceBeside(plans, key, last, after: true).WithLater(tag, false);
    }

    /// <summary>Whether <paramref name="plans"/> are listed the same under <paramref name="other"/>.</summary>
    public bool DrawsAs(PlanArrangement other, IReadOnlyList<PlanRailPlan> plans)
    {
        ArgumentNullException.ThrowIfNull(other);

        var (mine, theirs) = (Arrange(plans), other.Arrange(plans));

        return mine.Active.SequenceEqual(theirs.Active) && mine.Later.SequenceEqual(theirs.Later);
    }

    /// <summary>The arrangement with <paramref name="tag"/> marked for later or brought back.
    /// Its place in the order stands, so a plan brought back returns to where it was.</summary>
    public PlanArrangement WithLater(string tag, bool later)
    {
        if (IsLater(tag) == later) return this;

        var key = TasksDesktopState.PlanKey(tag);

        return this with { Later = later ? [.. Later, key] : [.. Later.Where(name => name != key)] };
    }

    /// <summary>The order with <paramref name="key"/> next to <paramref name="neighbour"/>;
    /// as it is when there is none.</summary>
    private PlanArrangement PlaceBeside(IReadOnlyList<PlanRailPlan> plans, string key, PlanRailPlan? neighbour, bool after)
    {
        if (neighbour is null) return this;

        var order = Order.Concat(Shown(plans)).Distinct(StringComparer.Ordinal).Where(name => name != key).ToList();
        order.Insert(order.IndexOf(TasksDesktopState.PlanKey(neighbour.Tag)) + (after ? 1 : 0), key);

        return this with { Order = order };
    }

    private List<string> Shown(IReadOnlyList<PlanRailPlan> plans)
    {
        var (active, later) = Arrange(plans);

        return [.. active.Concat(later).Select(plan => TasksDesktopState.PlanKey(plan.Tag))];
    }

    private int PlaceOf(string key)
    {
        for (var index = 0; index < Order.Count; index++)
        {
            if (string.Equals(Order[index], key, StringComparison.Ordinal)) return index;
        }

        return int.MaxValue;
    }
}
