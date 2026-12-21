using Backlog.Modules.Work.Abstractions.Goals;
using Backlog.Modules.Work.Abstractions.Goals.DataTransferObjects;
using Backlog.Modules.Work.Goals.Domain;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Goals.Services;

/// <summary>
/// The load–change–save every command over goals shares: under the <see cref="GoalsGate"/>, load every goal, apply the change,
/// and save only the goals it changed, only when it succeeded — a refused change leaves
/// every stored goal as it was. Every goal is loaded because the one-goal rule spans them.
/// A goal is immutable, so a change answers the new versions; each is saved in place of the goal
/// it came from, with the version that goal was loaded at as the expected version, and a save
/// another write overtook refuses the command (<c>work.goal.changed-since-read</c>). Each goal it
/// saves or deletes is tracked for the command, so the pipeline's events step hands the
/// <see cref="GoalChanged"/> it raised to its handlers once the gate is let go.
/// </summary>
/// <remarks>Decision: local ADR 0086 §6; inherited ADR 0015, rule 8</remarks>
public sealed class GoalChanges(IGoalRepository repository, GoalsGate gate)
{
    /// <summary>Changes goal <paramref name="goalId"/>. The change is given every goal and the one
    /// asked for, and answers the new version of each goal it changed — that one, and the goal an
    /// item moved from — to save; the goal answered is that one's new version, or the goal as it
    /// was when the change left it alone.</summary>
    public async Task<Result<GoalDto>> ChangeAsync(
        Guid goalId,
        Func<IReadOnlyList<Goal>, Goal, Result<IReadOnlyList<Goal>>> change,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(change);

        using var held = await gate.EnterAsync(cancellationToken).ConfigureAwait(false);

        var all = await repository.ListAsync(cancellationToken).ConfigureAwait(false);
        var goal = all.FirstOrDefault(candidate => candidate.Id.Value == goalId);
        if (goal is null) return GoalsErrors.GoalNotFound(goalId);

        var changed = change(all, goal);
        return changed switch
        {
            Ok<IReadOnlyList<Goal>>(var next) => await SavedAsync(next).ConfigureAwait(false),
            Failure failure => failure,
        };

        async Task<Result<GoalDto>> SavedAsync(IReadOnlyList<Goal> next)
        {
            // The goal asked for is saved last, as it always was: the goal an item moved from first.
            foreach (var version in next.OrderBy(version => version.Id == goal.Id))
            {
                if (await SaveAsync(version, ExpectedVersion(all, version), cancellationToken).ConfigureAwait(false) is { } stale) return stale;
            }

            return (next.FirstOrDefault(version => version.Id == goal.Id) ?? goal).ToDto();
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
        var goal = all.FirstOrDefault(candidate => candidate.Id.Value == goalId);
        if (goal is null) return Result.Failure(GoalsErrors.GoalNotFound(goalId));

        foreach (var placed in GoalOrdering.MoveTo(all, goal, toIndex))
        {
            if (await SaveAsync(placed, ExpectedVersion(all, placed), cancellationToken).ConfigureAwait(false) is { } stale) return stale;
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
        var placed = GoalOrdering.PlaceNew(all, goal);
        if (await SaveAsync(placed, expectedVersion: 0, cancellationToken).ConfigureAwait(false) is { } stale) return stale;
        return placed.ToDto();
    }

    /// <summary>Deletes a goal under the gate; it raises <see cref="GoalChanged"/> as a save does,
    /// so a sync loop pushes the deletion. Refused for a goal that is not there.</summary>
    public async Task<Result> DeleteAsync(Guid goalId, CancellationToken cancellationToken = default)
    {
        using var held = await gate.EnterAsync(cancellationToken).ConfigureAwait(false);

        if (await repository.GetAsync(new GoalId(goalId), cancellationToken).ConfigureAwait(false) is not { } goal)
        {
            return Result.Failure(GoalsErrors.GoalNotFound(goalId));
        }

        return goal.Delete() switch
        {
            Ok<Goal>(var deleted) => await DeletedAsync(deleted).ConfigureAwait(false),
            Failure failure => failure,
        };

        async Task<Result> DeletedAsync(Goal deleted)
        {
            await repository.DeleteAsync(deleted.Id, cancellationToken).ConfigureAwait(false);
            Track(deleted);
            return Result.Success();
        }
    }

    /// <summary>The version <paramref name="version"/>'s goal was loaded at, among
    /// <paramref name="all"/>; 0 for one not loaded, which is not stored yet.</summary>
    private static uint ExpectedVersion(IReadOnlyList<Goal> all, Goal version) =>
        all.FirstOrDefault(loaded => loaded.Id == version.Id)?.Version ?? 0;

    /// <summary>Saves <paramref name="goal"/> over the version it was loaded at and tracks it; the
    /// refusal when another write moved the stored goal on first, or null.</summary>
    private async Task<Failure?> SaveAsync(Goal goal, uint expectedVersion, CancellationToken cancellationToken)
    {
        if (!await repository.SaveAsync(goal, expectedVersion, cancellationToken).ConfigureAwait(false))
        {
            return Failure.Of(GoalsErrors.GoalChangedSinceRead(goal.Id.Value));
        }

        Track(goal);
        return null;
    }

    // Tracked after the write, so a goal whose write failed hands no event on.
    private static void Track(Goal goal) => UnitOfWork.Track(goal, "goal", goal.Id.ToString());
}
