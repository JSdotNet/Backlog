using Backlog.Modules.Work.Plans.Domain;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Plans.Services;

/// <summary>
/// The load–change–save every command over the plan shares: under the <see cref="RoadmapPlanGate"/>,
/// load the plan, apply the change, and save it only when the change succeeded — a refused change
/// leaves the stored plan as it was. Each plan it saves is tracked for the command, so the
/// pipeline's events step hands the <see cref="PlanChanged"/> it raised to its handlers once the
/// gate is let go.
/// </summary>
/// <remarks>Decision: local ADR 0086 §6</remarks>
public sealed class PlanWrites(IRoadmapPlanRepository plans, RoadmapPlanGate gate)
{
    /// <summary>Waits until no other writer holds the plan, then holds it until the returned handle
    /// is disposed; for a command whose change is more than one call on the plan.</summary>
    public Task<IDisposable> EnterAsync(CancellationToken cancellationToken = default) => gate.EnterAsync(cancellationToken);

    /// <summary>The stored plan, or an empty one; read inside <see cref="EnterAsync"/>.</summary>
    public Task<RoadmapPlan> LoadAsync(CancellationToken cancellationToken = default) => plans.LoadAsync(cancellationToken);

    /// <summary>Saves <paramref name="plan"/> as a new version and tracks it.</summary>
    public async Task SaveAsync(RoadmapPlan plan, CancellationToken cancellationToken = default)
    {
        await plans.SaveAsync(plan, cancellationToken).ConfigureAwait(false);
        Track(plan);
    }

    /// <summary>Saves <paramref name="plan"/> at the stamp the stored plan already carries
    /// (<see cref="IRoadmapPlanRepository.SaveKeepingStampAsync"/>) and tracks it.</summary>
    public async Task SaveKeepingStampAsync(RoadmapPlan plan, CancellationToken cancellationToken = default)
    {
        await plans.SaveKeepingStampAsync(plan, cancellationToken).ConfigureAwait(false);
        Track(plan);
    }

    /// <summary>Applies <paramref name="change"/> to the stored plan under the gate, and saves the
    /// plan when it succeeded; answers what the change answered.</summary>
    public async Task<Result<T>> ChangeAsync<T>(Func<RoadmapPlan, Result<T>> change, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(change);

        using var held = await gate.EnterAsync(cancellationToken).ConfigureAwait(false);
        var plan = await plans.LoadAsync(cancellationToken).ConfigureAwait(false);
        var changed = change(plan);
        if (changed is Ok<T>) await SaveAsync(plan, cancellationToken).ConfigureAwait(false);
        return changed;
    }

    /// <inheritdoc cref="ChangeAsync{T}"/>
    public async Task<Result> ChangeAsync(Func<RoadmapPlan, Result> change, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(change);

        using var held = await gate.EnterAsync(cancellationToken).ConfigureAwait(false);
        var plan = await plans.LoadAsync(cancellationToken).ConfigureAwait(false);
        var changed = change(plan);
        if (changed is not Failure) await SaveAsync(plan, cancellationToken).ConfigureAwait(false);
        return changed;
    }

    // Tracked after the write, so a plan whose write failed hands no event on. The kind is the one
    // the change journal records a plan revision under.
    private static void Track(RoadmapPlan plan) => UnitOfWork.Track(plan, "work-plan", plan.Id);
}
