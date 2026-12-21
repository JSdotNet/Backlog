using Backlog.Modules.Work.Contracts.Plans;
using Backlog.Modules.Work.Plans.Domain;
using Backlog.Modules.Work.Plans.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Plans;

/// <summary>
/// The handler of the <c>PutPlanOnMyDay</c> use case, whose request and response
/// <c>Backlog.Modules.Work.Contracts</c> publishes (local ADR 0085 §6, §7). Whether the plan is in
/// a given day's My Day is read later, by the task rule.
/// </summary>
public sealed class PutPlanOnMyDayHandler(PlanWrites writes)
    : ICommandHandler<PutPlanOnMyDay.Command, Result<PutPlanOnMyDay.Response>>
{
    public async Task<Result<PutPlanOnMyDay.Response>> Handle(PutPlanOnMyDay.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var tag = PlanningTag.Of((command.Tag ?? "").TrimStart('+'));

        using var held = await writes.EnterAsync(cancellationToken).ConfigureAwait(false);
        var plan = await writes.LoadAsync(cancellationToken).ConfigureAwait(false);
        var before = plan.ItemsTagged(tag).Select(item => item.MyDayOn).ToList();
        var put = plan.PutPlanOnMyDay(command);
        return put switch
        {
            Ok<IReadOnlyList<RoadmapItem>>(var items) => await PutAsync(items).ConfigureAwait(false),
            Failure failure => failure,
        };

        async Task<Result<PutPlanOnMyDay.Response>> PutAsync(IReadOnlyList<RoadmapItem> items)
        {
            // Nothing moved — the plan was already on that day, or taken off one it was on
            // none of — so nothing is written: the whole document syncs on every save.
            var changed = items.Count != before.Count || items.Where((item, index) => item.MyDayOn != before[index]).Any();
            if (changed) await writes.SaveAsync(plan, cancellationToken).ConfigureAwait(false);

            return new PutPlanOnMyDay.Response([.. items.Select(item => item.ToDto())]);
        }
    }
}
