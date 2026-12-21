using Backlog.Modules.Work.Contracts.Goals;
using Backlog.Modules.Work.Contracts.Goals.DataTransferObjects;
using Backlog.Modules.Work.Goals.Domain;
using Backlog.Modules.Work.Goals.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Goals;

/// <summary>The handler of the <c>FindGoalOf</c> use case, whose request <c>Backlog.Modules.Work.Contracts</c>
/// publishes (local ADR 0085 §6, §7). It reads the goals through the read port and tells the one
/// holding the item by kind and identity, as the goal itself does (<see cref="GoalAssignment.HolderOf(IEnumerable{GoalDto}, GoalAttachment)"/>).</summary>
public sealed class FindGoalOfHandler(IGoalReads reads)
    : IQueryHandler<FindGoalOf.Query, Result<GoalDto?>>
{
    public async Task<Result<GoalDto?>> Handle(FindGoalOf.Query query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        return GoalAssignment.AttachmentOf(query.Item, DateOnly.MinValue) switch
        {
            Ok<GoalAttachment>(var item) => Result.Success(
                GoalAssignment.HolderOf(await reads.ListAsync(cancellationToken).ConfigureAwait(false), item)),
            Failure failure => failure,
        };
    }
}
