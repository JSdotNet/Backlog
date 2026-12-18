using Backlog.Modules.Work.Plans.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Plans.Features.AddDependency;

/// <summary>
/// Records that one thing on the plan has to land before another can; either end may be
/// planned work or a milestone. A refused dependency leaves the stored plan as it was.
/// </summary>
/// <remarks>Rule: .devbook/domain/work/domain.plan.invariants.md#invariant-a-cycle-is-refused</remarks>
/// <param name="NodeId">The thing that waits.</param>
/// <param name="DependsOnId">The thing it waits for.</param>
public sealed record AddDependencyCommand(Guid NodeId, Guid DependsOnId);

public sealed class AddDependencyCommandHandler(IRoadmapPlanRepository plans, RoadmapPlanGate gate)
    : ICommandHandler<AddDependencyCommand, Result>
{
    public async Task<Result> Handle(AddDependencyCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        using var held = await gate.EnterAsync(cancellationToken);
        var plan = await plans.LoadAsync(cancellationToken);
        var added = plan.AddDependency(command.NodeId, command.DependsOnId);

        if (added is Failure) return added;

        await plans.SaveAsync(plan, cancellationToken);
        return Result.Success();
    }
}
