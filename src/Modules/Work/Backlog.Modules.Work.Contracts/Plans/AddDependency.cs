using JSdotNet.Domain.Rules;
using JSdotNet.Validation;
using Microsoft.Extensions.Validation;

namespace Backlog.Modules.Work.Contracts.Plans;

/// <summary>The <c>AddDependency</c> use case's request, published so the screens and the other modules
/// send it to the <c>ICommandHandler</c> they inject; its handler is the module's
/// <c>AddDependencyHandler</c> (local ADR 0085 §6, §7).</summary>
public static class AddDependency
{
    /// <summary>
    /// Records that one thing on the plan has to land before another can; either end may be planned
    /// work or a milestone. Refused when either end is unknown, when a node would wait on itself, or
    /// when the edge would close a cycle — and a refused dependency leaves the stored plan as it was.
    /// </summary>
    /// <remarks>Rule: .devbook/domain/work/domain.plan.invariants.md#invariant-a-cycle-is-refused</remarks>
    /// <param name="NodeId">The thing that waits.</param>
    /// <param name="DependsOnId">The thing it waits for.</param>
    [ValidatableType]
    public sealed record Command(Guid NodeId, [Rule<DependencyToAddIsNotOnItself>] Guid DependsOnId);
}

/// <summary>
/// Asks <see cref="PlanFieldRules.NothingWaitsForItself"/> about the two ends of a new dependency.
/// </summary>
public sealed class DependencyToAddIsNotOnItself : RuleAdapter<AddDependency.Command, (Guid Waiting, Guid DependsOn)>
{
    /// <inheritdoc />
    protected override Guard<(Guid Waiting, Guid DependsOn)> Guard => PlanFieldRules.NothingWaitsForItself;

    /// <inheritdoc />
    protected override bool TryMap(AddDependency.Command model, out (Guid Waiting, Guid DependsOn) input)
    {
        ArgumentNullException.ThrowIfNull(model);
        input = (model.NodeId, model.DependsOnId);
        return true;
    }
}
