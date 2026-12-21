using Backlog.Modules.Work.Contracts.Goals;
using Backlog.Modules.Work.Goals.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Goals;

/// <summary>The handler of the <c>ListGoals</c> use case, whose request and answer
/// <c>Backlog.Modules.Work.Contracts</c> publishes for the screens that send it (local ADR 0085 §6,
/// §7). It projects the goals through the read port and counts each one's items from the current
/// state of its work (<see cref="GoalSummaries"/>); it loads no goal.</summary>
public sealed class ListGoalsHandler(IGoalReads reads, GoalSummaries summaries)
    : IQueryHandler<ListGoals.Query, IReadOnlyList<ListGoals.Summary>>
{
    public async Task<IReadOnlyList<ListGoals.Summary>> Handle(ListGoals.Query query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        var all = await reads.ListAsync(cancellationToken).ConfigureAwait(false);
        DayWindow? window = query is { WindowStart: { } first, WindowEnd: { } last } ? new DayWindow(first, last) : null;

        return await summaries.CountAsync(all, window, cancellationToken).ConfigureAwait(false);
    }
}
