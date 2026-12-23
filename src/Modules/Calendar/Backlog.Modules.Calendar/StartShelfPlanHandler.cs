using Backlog.Modules.Calendar.Contracts;
using Backlog.Modules.Work.Contracts.Plans;
using Backlog.Modules.Work.Contracts.Plans.DataTransferObjects;
using Backlog.Modules.Work.Contracts.Plans.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Calendar;

/// <summary>
/// Starts a plan still on the shelf on the day it was dropped (local ADR 0099 §2), through
/// <see cref="ImportPlanItems"/>, the shelf's own door, so the roadmap places the window. Only a
/// plan still on the shelf: one an item already carries is planned, and a drop must never
/// re-place that item's window. A host composed without the roadmap has no shelf, so every
/// plan is refused as no longer on it.
/// </summary>
/// <remarks>Rule: .devbook/domain/calendar/requirements.md#requirement-a-shelf-plan-starts-where-it-is-dropped</remarks>
public sealed class StartShelfPlanHandler(
    IQueryHandler<GetPlan.Query, RoadmapPlanDto>? getPlan = null,
    ICommandHandler<ImportPlanItems.Command, Result<ImportPlanItems.Response>>? import = null,
    IImportedPlanSource? imported = null)
    : ICommandHandler<StartShelfPlan.Command, Result>
{
    public async Task<Result> Handle(StartShelfPlan.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentException.ThrowIfNullOrWhiteSpace(command.Tag);

        var bare = command.Tag.StartsWith('+') ? command.Tag[1..] : command.Tag;
        if (getPlan is null || import is null || imported is null) return Result.Failure(CalendarErrors.NotOnTheShelf(bare));

        var plan = await getPlan.Handle(new GetPlan.Query(), cancellationToken).ConfigureAwait(false);
        var shelf = RoadmapShelf.Unplanned(await imported.ListAsync(cancellationToken).ConfigureAwait(false), plan);
        var candidate = shelf.FirstOrDefault(entry => RoadmapShelf.SameTag(entry.Tag, bare));
        if (candidate is null) return Result.Failure(CalendarErrors.NotOnTheShelf(bare));

        // The entry the roadmap's own shelf builds, with the day the person chose: the
        // same import, so the window is the one the roadmap places.
        var entry = new PlanImportEntryDto(
            Title: RoadmapShelf.TitleOf(candidate.Tag),
            Tag: candidate.Tag,
            RepositoryAliases: candidate.RepositoryAliases,
            Start: command.Start);

        var result = await import.Handle(new ImportPlanItems.Command([entry], [candidate.Effort]), cancellationToken)
            .ConfigureAwait(false);

        return result switch { Failure { Error: var error } => Result.Failure(error), _ => Result.Success() };
    }
}
