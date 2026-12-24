using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.Modules.Work.Contracts.Plans;
using Backlog.Modules.Work.Contracts.Plans.DataTransferObjects;
using Backlog.Modules.Work.Contracts.Plans.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Services;

/// <summary>
/// Answers the task side's <see cref="IRoadmapTagSource"/> from the roadmap plan.
/// The join lives in an adapter on purpose: the backlog UI may not reach into the plan
/// side of Work, so it asks its own port and this adapter, which may see both, reads
/// the plan through the handlers of the plan's published use cases.
/// </summary>
public sealed class RoadmapPlanTagSource : IRoadmapTagSource
{
    private readonly IQueryHandler<GetPlan.Query, RoadmapPlanDto> _getPlan;
    private readonly ICommandHandler<PutPlanOnMyDay.Command, Result<PutPlanOnMyDay.Response>> _putPlanOnMyDay;
    private readonly IPlanChangeNotice _changes;

    public RoadmapPlanTagSource(
        IQueryHandler<GetPlan.Query, RoadmapPlanDto> getPlan,
        ICommandHandler<PutPlanOnMyDay.Command, Result<PutPlanOnMyDay.Response>> putPlanOnMyDay,
        IPlanChangeNotice changes)
    {
        ArgumentNullException.ThrowIfNull(getPlan);
        ArgumentNullException.ThrowIfNull(putPlanOnMyDay);
        ArgumentNullException.ThrowIfNull(changes);
        _getPlan = getPlan;
        _putPlanOnMyDay = putPlanOnMyDay;
        _changes = changes;
    }

    /// <summary>The plan's own change notice, which is held across scopes, so a save
    /// from the roadmap band's scope reaches the task list in its own.</summary>
    public event Action? Changed
    {
        add => _changes.Changed += value;
        remove => _changes.Changed -= value;
    }

    public async Task<IReadOnlyList<string>> TagsInUseAsync(CancellationToken cancellationToken = default)
    {
        var plan = await _getPlan.Handle(new GetPlan.Query(), cancellationToken).ConfigureAwait(false);

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var tags = new List<string>();

        // First appearance wins, so the offered order is stable between reads — the
        // plan lists its items in one order and the picker should not shuffle them.
        //
        // Offered wearing the plan sigil, because that is how the backlog stores a
        // tag that names a roadmap item: the plan holds the bare slug, the entry
        // holds `+slug`, and the picker has to offer the value the entry will keep.
        foreach (var item in plan.Items)
        {
            if (string.IsNullOrWhiteSpace(item.Tag)) continue;
            if (seen.Add(item.Tag)) tags.Add("+" + item.Tag);
        }

        return tags;
    }

    public async Task<IReadOnlyDictionary<string, DateOnly>> PlansOnMyDayAsync(CancellationToken cancellationToken = default)
    {
        var plan = await _getPlan.Handle(new GetPlan.Query(), cancellationToken).ConfigureAwait(false);

        var stamps = new Dictionary<string, DateOnly>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in plan.Items)
        {
            if (string.IsNullOrWhiteSpace(item.Tag) || item.MyDayOn is not { } day) continue;

            // A shared tag is one plan; its items take the date together, so they agree
            // unless a device wrote one of them alone. The latest word is the one read.
            if (!stamps.TryGetValue(item.Tag, out var seen) || day > seen) stamps[item.Tag] = day;
        }

        return stamps;
    }

    public async Task<bool> SetPlanMyDayAsync(string planTag, DateOnly? on, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(planTag);

        var put = await _putPlanOnMyDay.Handle(new PutPlanOnMyDay.Command(planTag, on), cancellationToken).ConfigureAwait(false);
        return put is Ok<PutPlanOnMyDay.Response>;
    }
}
