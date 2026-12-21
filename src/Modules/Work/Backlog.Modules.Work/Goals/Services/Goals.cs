using Backlog.Modules.Work.Abstractions.Goals;
using Backlog.Modules.Work.Abstractions.Goals.DataTransferObjects;
using Backlog.Modules.Work.Abstractions.Goals.Services;
using Backlog.Modules.Work.Goals.Features.AttachWork;
using Backlog.Modules.Work.Goals.Features.ListGoals;
using Backlog.Modules.Work.Goals.Features.SetGoal;
using Backlog.SharedKernel;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Goals.Services;

/// <summary>
/// The published <see cref="IGoals"/> port over the module's goal handlers. Goals are always
/// on: no feature switch stands in front of them (local ADR 0097 §9).
/// <para>
/// <see cref="Changed"/> is held on <see cref="GoalChangeNotice"/>, the singleton raised after
/// every goal a command changed and every copy the sync pulled, so a screen holding this scoped
/// port hears a goal changed through another scope or pulled by the sync.
/// </para>
/// </summary>
/// <remarks>Each use case arrives as the handler interface the module registers it under
/// (local ADR 0085 §6), so no concrete handler is named here.</remarks>
public sealed class Goals(
    IQueryHandler<ListGoalsQuery, IReadOnlyList<GoalSummaryDto>> list,
    IQueryHandler<GetGoalQuery, Result<GoalDto>> get,
    IQueryHandler<FindGoalOfQuery, Result<GoalDto?>> findGoalOf,
    ICommandHandler<CreateGoalCommand, Result<GoalDto>> create,
    ICommandHandler<EditGoalCommand, Result<GoalDto>> edit,
    ICommandHandler<DeleteGoalCommand, Result> delete,
    ICommandHandler<MoveGoalCommand, Result> move,
    ICommandHandler<AttachToGoalCommand, Result<GoalDto>> attach,
    ICommandHandler<DetachFromGoalCommand, Result<GoalDto>> detach,
    GoalChangeNotice? notice = null)
    : IGoals
{
    public event Action? Changed
    {
        add
        {
            if (notice is not null) notice.Changed += value;
        }
        remove
        {
            if (notice is not null) notice.Changed -= value;
        }
    }

    public async Task<Result<IReadOnlyList<GoalSummaryDto>>> ListAsync(
        DateOnly? windowStart = null,
        DateOnly? windowEnd = null,
        CancellationToken cancellationToken = default) =>
        Result.Success(await list.Handle(new ListGoalsQuery(windowStart, windowEnd), cancellationToken).ConfigureAwait(false));

    public Task<Result<GoalDto>> GetAsync(Guid goalId, CancellationToken cancellationToken = default) =>
        get.Handle(new GetGoalQuery(goalId), cancellationToken);

    public Task<Result<GoalDto?>> FindGoalOfAsync(GoalItemDto item, CancellationToken cancellationToken = default) =>
        findGoalOf.Handle(new FindGoalOfQuery(item), cancellationToken);

    public Task<Result<GoalDto>> CreateAsync(SetGoalRequest request, CancellationToken cancellationToken = default) =>
        create.Handle(new CreateGoalCommand(request), cancellationToken);

    public Task<Result<GoalDto>> EditAsync(Guid goalId, SetGoalRequest request, CancellationToken cancellationToken = default) =>
        edit.Handle(new EditGoalCommand(goalId, request), cancellationToken);

    public Task<Result> DeleteAsync(Guid goalId, CancellationToken cancellationToken = default) =>
        delete.Handle(new DeleteGoalCommand(goalId), cancellationToken);

    public Task<Result> MoveAsync(Guid goalId, int toIndex, CancellationToken cancellationToken = default) =>
        move.Handle(new MoveGoalCommand(goalId, toIndex), cancellationToken);

    public Task<Result<GoalDto>> AttachAsync(
        Guid goalId,
        GoalItemDto item,
        bool moveFromOtherGoal = false,
        CancellationToken cancellationToken = default) =>
        attach.Handle(new AttachToGoalCommand(goalId, item, moveFromOtherGoal), cancellationToken);

    public Task<Result<GoalDto>> DetachAsync(Guid goalId, GoalItemDto item, CancellationToken cancellationToken = default) =>
        detach.Handle(new DetachFromGoalCommand(goalId, item), cancellationToken);
}
