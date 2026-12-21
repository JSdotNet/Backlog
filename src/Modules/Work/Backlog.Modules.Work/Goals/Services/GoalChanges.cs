using Backlog.Modules.Work.Abstractions.Goals;
using Backlog.Modules.Work.Abstractions.Goals.DataTransferObjects;
using Backlog.Modules.Work.Goals.Domain;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Goals.Services;

/// <summary>
/// The load–change–save every command over goals shares: under the <see cref="GoalsGate"/>, load every goal, apply the change,
/// and save only the goals it changed, only when it succeeded — a refused change leaves
/// every stored goal as it was. Every goal is loaded because the one-goal rule spans them.
/// Each goal it saves or deletes is tracked for the command, so the pipeline's events step hands
/// the <see cref="GoalChanged"/> it raised to its handlers once the gate is let go.
/// </summary>
/// <remarks>Decision: local ADR 0086 §6</remarks>
public sealed class GoalChanges(IGoalRepository repository, GoalsGate gate)
{
    /// <summary>Changes goal <paramref name="goalId"/>. The change answers the goals it
    /// changed besides that one — the goal an item moved from — to save with it.</summary>
    public async Task<Result<GoalDto>> ChangeAsync(
        Guid goalId,
        Func<IReadOnlyList<Goal>, Goal, Result<IReadOnlyList<Goal>>> change,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(change);

        using var held = await gate.EnterAsync(cancellationToken).ConfigureAwait(false);

        var all = await repository.ListAsync(cancellationToken).ConfigureAwait(false);
        var goal = all.FirstOrDefault(candidate => candidate.Id == goalId);
        if (goal is null) return GoalsErrors.GoalNotFound(goalId);

        var changed = change(all, goal);
        return changed switch
        {
            Ok<IReadOnlyList<Goal>>(var others) => await SavedAsync(goal, others).ConfigureAwait(false),
            Failure failure => failure,
        };

        async Task<Result<GoalDto>> SavedAsync(Goal goal, IReadOnlyList<Goal> others)
        {
            foreach (var other in others.Where(other => other.Id != goal.Id))
            {
                await SaveAsync(other, cancellationToken).ConfigureAwait(false);
            }

            await SaveAsync(goal, cancellationToken).ConfigureAwait(false);
            return goal.ToDto();
        }
    }

    /// <summary>Puts goal <paramref name="goalId"/> at <paramref name="toIndex"/> in the
    /// person's order (<see cref="GoalOrdering.MoveTo"/>) and saves the goals that took a new
    /// rank — the one that moved, and its neighbours only when they had no room left. A goal
    /// moved to the place it holds saves nothing and announces nothing.</summary>
    public async Task<Result> MoveAsync(Guid goalId, int toIndex, CancellationToken cancellationToken = default)
    {
        using var held = await gate.EnterAsync(cancellationToken).ConfigureAwait(false);

        var all = await repository.ListAsync(cancellationToken).ConfigureAwait(false);
        var goal = all.FirstOrDefault(candidate => candidate.Id == goalId);
        if (goal is null) return Result.Failure(GoalsErrors.GoalNotFound(goalId));

        var placed = GoalOrdering.MoveTo(all, goal, toIndex);
        if (placed.Count == 0) return Result.Success();

        foreach (var changed in placed)
        {
            await SaveAsync(changed, cancellationToken).ConfigureAwait(false);
        }

        return Result.Success();
    }

    /// <summary>Saves a new goal under the gate and announces it. It lands last in the
    /// person's order (<see cref="GoalOrdering.PlaceNew"/>), in the same one write.</summary>
    public async Task<Result<GoalDto>> AddAsync(Goal goal, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(goal);

        using var held = await gate.EnterAsync(cancellationToken).ConfigureAwait(false);
        var all = await repository.ListAsync(cancellationToken).ConfigureAwait(false);
        GoalOrdering.PlaceNew(all, goal);
        await SaveAsync(goal, cancellationToken).ConfigureAwait(false);
        return goal.ToDto();
    }

    /// <summary>Deletes a goal under the gate; it raises <see cref="GoalChanged"/> as a save does,
    /// so a sync loop pushes the deletion. Refused for a goal that is not there.</summary>
    public async Task<Result> DeleteAsync(Guid goalId, CancellationToken cancellationToken = default)
    {
        using var held = await gate.EnterAsync(cancellationToken).ConfigureAwait(false);

        if (await repository.GetAsync(goalId, cancellationToken).ConfigureAwait(false) is not { } goal)
        {
            return Result.Failure(GoalsErrors.GoalNotFound(goalId));
        }

        _ = goal.Delete(); // Never refused: a goal can always be deleted.
        await repository.DeleteAsync(goalId, cancellationToken).ConfigureAwait(false);
        Track(goal);
        return Result.Success();
    }

    private async Task SaveAsync(Goal goal, CancellationToken cancellationToken)
    {
        await repository.SaveAsync(goal, cancellationToken).ConfigureAwait(false);
        Track(goal);
    }

    // Tracked after the write, so a goal whose write failed hands no event on.
    private static void Track(Goal goal) =>
        UnitOfWork.Track(goal, "goal", goal.Id.ToString("D", System.Globalization.CultureInfo.InvariantCulture));
}
