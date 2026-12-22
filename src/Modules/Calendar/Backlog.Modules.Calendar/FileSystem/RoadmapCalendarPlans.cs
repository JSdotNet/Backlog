using Backlog.Modules.Calendar.Contracts.DataTransferObjects;
using Backlog.Modules.Work.Contracts.Plans;
using Backlog.Modules.Work.Contracts.Plans.DataTransferObjects;
using Backlog.Modules.Work.Contracts.Plans.Services;
using Backlog.SharedKernel;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Calendar.FileSystem;

/// <summary>
/// ADAPTER — answers <see cref="ICalendarPlanReads"/> (local ADR 0099 §2) from Work's plan
/// handlers and abstractions. A window started on a day is the module's
/// <see cref="StartShelfPlanHandler"/>. <see cref="Changed"/> follows the plan, its gathered work and the pace.
/// </summary>
public sealed class RoadmapCalendarPlans : ICalendarPlanReads, ICalendarPlanChanges, IDisposable
{
    private readonly IQueryHandler<GetPlan.Query, RoadmapPlanDto> _getPlan;
    private readonly IPlanChangeNotice _planChanges;
    private readonly IRoadmapItemRollup _rollups;
    private readonly IPlanningVelocity _velocity;
    private readonly IImportedPlanSource _imported;
    private readonly IRoadmapWorkChanges? _work;
    private readonly IPlanningPace? _pace;

    public RoadmapCalendarPlans(
        IQueryHandler<GetPlan.Query, RoadmapPlanDto> getPlan,
        IPlanChangeNotice planChanges,
        IRoadmapItemRollup rollups,
        IPlanningVelocity velocity,
        IImportedPlanSource imported,
        IRoadmapWorkChanges? work = null,
        IPlanningPace? pace = null)
    {
        ArgumentNullException.ThrowIfNull(getPlan);
        ArgumentNullException.ThrowIfNull(planChanges);
        ArgumentNullException.ThrowIfNull(rollups);
        ArgumentNullException.ThrowIfNull(velocity);
        ArgumentNullException.ThrowIfNull(imported);

        _getPlan = getPlan;
        _planChanges = planChanges;
        _rollups = rollups;
        _velocity = velocity;
        _imported = imported;
        _work = work;
        _pace = pace;
        _planChanges.Changed += OnPlanChanged;
        if (_work is not null) _work.Changed += OnPlanChanged;
        if (_pace is not null) _pace.Changed += OnPlanChanged;
    }

    public event Action? Changed;

    public async Task<CalendarPlansDto> ReadAsync(DateOnly today, CancellationToken cancellationToken = default)
    {
        var plan = await _getPlan.Handle(new GetPlan.Query(), cancellationToken).ConfigureAwait(false);
        var gathered = plan.Items.Count == 0
            ? new Dictionary<Guid, RoadmapItemRollupDto>()
            : await _rollups.GatherPlanAsync(plan, cancellationToken).ConfigureAwait(false);
        var paces = await _velocity.ReadPacesInUseAsync(cancellationToken).ConfigureAwait(false);

        var read = EffortWindow.Derive(plan.Items, gathered, paces, today, plan.Milestones);
        var imported = await _imported.ListAsync(cancellationToken).ConfigureAwait(false);

        return new CalendarPlansDto(
            [
                .. read.Select(item =>
                {
                    var rollup = gathered.GetValueOrDefault(item.Id) ?? RoadmapItemRollupDto.Empty;
                    return new CalendarPlanWindowDto(
                        item.Id,
                        item.Title,
                        item.Tag,
                        item.Start,
                        item.End,
                        item.RepositoryAliases,
                        rollup.DoneEffort,
                        rollup.TotalEffort);
                })
            ],
            [.. plan.Milestones.Select(milestone => new CalendarMilestoneDto(milestone.Id, milestone.Title, milestone.On))],
            [
                .. RoadmapShelf.Unplanned(imported, plan).Select(candidate => new CalendarShelfPlanDto(
                    candidate.Tag,
                    RoadmapShelf.TitleOf(candidate.Tag),
                    candidate.RepositoryAliases,
                    candidate.TaskCount,
                    candidate.TotalEffort,
                    candidate.UnestimatedCount))
            ]);
    }

    private void OnPlanChanged() => Changed?.Invoke();

    public void Dispose()
    {
        _planChanges.Changed -= OnPlanChanged;
        if (_work is not null) _work.Changed -= OnPlanChanged;
        if (_pace is not null) _pace.Changed -= OnPlanChanged;
    }
}
