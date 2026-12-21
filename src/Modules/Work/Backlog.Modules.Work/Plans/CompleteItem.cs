using Backlog.Modules.Work.Contracts.Plans;
using Backlog.Modules.Work.Plans.Domain;
using Backlog.Modules.Work.Plans.Services;
using Backlog.SharedKernel.Handlers;

using JSdotNet.Domain.Rules;

namespace Backlog.Modules.Work.Plans;

/// <summary>
/// The handler of the <c>CompleteItem</c> use case, whose request and response
/// <c>Backlog.Modules.Work.Contracts</c> publishes (local ADR 0085 §6, §7). An item that gathered
/// tasks says it is finished when they are; one that gathered none has nothing to say it, so a
/// person does. The clock only refuses a day that has not come yet.
/// </summary>
public sealed class CompleteItemHandler(PlanWrites writes, TimeProvider clock)
    : ICommandHandler<CompleteItem.Command, Result<CompleteItem.Response>>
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

    public async Task<Result<CompleteItem.Response>> Handle(CompleteItem.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var today = DateOnly.FromDateTime(clock.GetLocalNow().DateTime);
        var completionDay = ACompletionDayIsNotAfterToday.Enforce((command.On, today));
        if (completionDay is Failure afterToday) return afterToday;

        return await writes.ChangeAsync(plan => plan.CompleteItem(command.ItemId, command.On), cancellationToken).ConfigureAwait(false) switch
        {
            Ok<RoadmapItem>(var item) => new CompleteItem.Response(item.ToDto()),
            Failure failure => failure,
        };
    }
}
