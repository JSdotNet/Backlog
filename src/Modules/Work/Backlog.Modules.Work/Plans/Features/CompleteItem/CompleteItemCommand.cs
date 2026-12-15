using Backlog.Modules.Work.Abstractions.Plans;
using Backlog.Modules.Work.Abstractions.Plans.DataTransferObjects;
using Backlog.Modules.Work.Plans.DomainModels;
using Backlog.Modules.Work.Plans.Services;
using Backlog.SharedKernel.Handlers;

using JSdotNet.Domain.Rules;

namespace Backlog.Modules.Work.Plans.Features.CompleteItem;

/// <summary>
/// Records the day an item's work was done, for work no task carries.
/// <para>
/// An item gathered tasks says it is finished when they are; one that gathered none has
/// nothing to say it, so a person does. The day is the caller's — today, as the person
/// sees it — rather than read from a clock here, so the command stays a plain record of
/// what was said. The clock only refuses a day that has not come yet: work cannot be done
/// in the future, and a finished bar dated ahead would release what waits on it early.
/// </para>
/// </summary>
public sealed record CompleteItemCommand(Guid ItemId, DateOnly On);

public sealed class CompleteItemCommandHandler(IRoadmapPlanRepository plans, RoadmapPlanGate gate, TimeProvider clock)
    : ICommandHandler<CompleteItemCommand, Result<RoadmapItemDto>>
{
    /// <summary>
    /// Work cannot be completed on a day that has not come yet, judged against today on
    /// this handler's clock (local ADR 0079). A finished bar dated ahead would release what
    /// waits on it early.
    /// </summary>
    public static readonly Guard<(DateOnly On, DateOnly Today)> ACompletionDayIsNotAfterToday =
        Rule.Guard<(DateOnly On, DateOnly Today)>(
            "work.plan.a-completion-day-is-not-after-today",
            day => day.On <= day.Today,
            day => $"Work cannot be completed on {day.On:d MMM yyyy}: that day has not come yet.");

    public async Task<Result<RoadmapItemDto>> Handle(
        CompleteItemCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var today = DateOnly.FromDateTime(clock.GetLocalNow().DateTime);
        var completionDay = ACompletionDayIsNotAfterToday.Enforce((command.On, today));
        if (completionDay is Error future) return Result.Failure<RoadmapItemDto>(future);
        if (completionDay is Failure afterToday) return afterToday;

        using var held = await gate.EnterAsync(cancellationToken);
        var plan = await plans.LoadAsync(cancellationToken);
        var completed = plan.CompleteItem(command.ItemId, command.On);
        return completed switch
        {
            Ok<RoadmapItem>(var item) => await SavedAsync(item),
            Error error => error,
            Failure failure => failure,
        };

        async Task<Result<RoadmapItemDto>> SavedAsync(RoadmapItem item)
        {
            await plans.SaveAsync(plan, cancellationToken);
            return Result.Success(item.ToDto());
        }
    }
}
