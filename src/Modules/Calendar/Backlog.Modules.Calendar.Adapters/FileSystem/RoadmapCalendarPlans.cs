using Backlog.Modules.Calendar.Abstractions.DataTransferObjects;
using Backlog.Modules.Calendar.Abstractions.Services;
using Backlog.Modules.Work.Contracts.Plans;
using Backlog.Modules.Work.Contracts.Plans.DataTransferObjects;
using Backlog.Modules.Work.Contracts.Plans.Services;
using Backlog.SharedKernel;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Calendar.Adapters.FileSystem;

/// <summary>
/// ADAPTER — answers <see cref="ICalendarPlans"/> (local ADR 0099 §2) from Work's plan
/// handlers and abstractions. A window started on a day goes through
/// <see cref="ImportPlanItems"/>, the shelf's own door, so the roadmap places it. <see cref="Changed"/> follows the plan, its gathered work and the pace.
/// </summary>
/// <remarks>Rule: .devbook/domain/calendar/requirements.md#requirement-a-shelf-plan-starts-where-it-is-dropped</remarks>
public sealed class RoadmapCalendarPlans : ICalendarPlans, IDisposable
{
    private readonly IQueryHandler<GetPlan.Query, RoadmapPlanDto> _getPlan;
    private readonly ICommandHandler<ImportPlanItems.Command, Result<ImportPlanItems.Response>> _import;
    private readonly IPlanChangeNotice _planChanges;
    private readonly IRoadmapItemRollup _rollups;
    private readonly IPlanningVelocity _velocity;
    private readonly IImportedPlanSource _imported;
    private readonly IRoadmapWorkChanges? _work;
    private readonly IPlanningPace? _pace;

    public RoadmapCalendarPlans(
        IQueryHandler<GetPlan.Query, RoadmapPlanDto> getPlan,
        ICommandHandler<ImportPlanItems.Command, Result<ImportPlanItems.Response>> import,
        IPlanChangeNotice planChanges,
        IRoadmapItemRollup rollups,
        IPlanningVelocity velocity,
        IImportedPlanSource imported,
        IRoadmapWorkChanges? work = null,
        IPlanningPace? pace = null)
    {
        ArgumentNullException.ThrowIfNull(getPlan);
        ArgumentNullException.ThrowIfNull(import);
        ArgumentNullException.ThrowIfNull(planChanges);
        ArgumentNullException.ThrowIfNull(rollups);
        ArgumentNullException.ThrowIfNull(velocity);
        ArgumentNullException.ThrowIfNull(imported);

        _getPlan = getPlan;
        _import = import;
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

    public async Task<string?> StartAsync(string tag, DateOnly start, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tag);

        var bare = tag.StartsWith('+') ? tag[1..] : tag;

        // Only a plan still on the shelf: one an item already carries is planned, and a
        // drop must never re-place that item's window.
        var plan = await _getPlan.Handle(new GetPlan.Query(), cancellationToken).ConfigureAwait(false);
        var shelf = RoadmapShelf.Unplanned(await _imported.ListAsync(cancellationToken).ConfigureAwait(false), plan);
        var imported = shelf.FirstOrDefault(candidate => RoadmapShelf.SameTag(candidate.Tag, bare));
        if (imported is null) return $"+{bare} is no longer waiting on the shelf.";

        // The entry the roadmap's own shelf builds, with the day the person chose: the
        // same import, so the window is the one the roadmap places.
        var entry = new PlanImportEntryDto(
            Title: RoadmapShelf.TitleOf(imported.Tag),
            Tag: imported.Tag,
            RepositoryAliases: imported.RepositoryAliases,
            Start: start);

        var result = await _import.Handle(new ImportPlanItems.Command([entry], [imported.Effort]), cancellationToken)
            .ConfigureAwait(false);

        return result switch { Failure { Error: var error } => error.Message, _ => null };
    }

    private void OnPlanChanged() => Changed?.Invoke();

    public void Dispose()
    {
        _planChanges.Changed -= OnPlanChanged;
        if (_work is not null) _work.Changed -= OnPlanChanged;
        if (_pace is not null) _pace.Changed -= OnPlanChanged;
    }
}
