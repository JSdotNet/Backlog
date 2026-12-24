using JSdotNet.Domain.Rules;

namespace Backlog.Modules.Factory.Shipping;

/// <summary>
/// The rules the merge queue merges by, one per ruled invariant of
/// <c>.devbook/domain/factory/domain.invariants.md#merge-queue</c> (local ADR 0079) but the level's, which is
/// <see cref="Autonomy.AutonomyLevels.MergesOnlyAtDarkOrFactoryWithAutoMerge"/>. Each is asked through
/// <see cref="Guard{T}.Check"/>; a merge one refuses waits for a later look.
/// </summary>
public static class MergeQueueRules
{
    /// <summary>Asked with a run's watch and its pull request's head as just read.</summary>
    /// <remarks>Invariant: .devbook/domain/factory/domain.invariants.md#invariant-only-a-head-scored-merge-ready-merges</remarks>
    public static readonly Guard<(ShipWatch Watch, string Head)> OnlyAHeadScoredMergeReadyMerges =
        Rule.Guard<(ShipWatch Watch, string Head)>(
            "factory.merge-queue.only-a-head-scored-merge-ready-merges",
            pull => ShipHeads.Same(pull.Watch.ClearedHead, pull.Head) && pull.Watch.MergeReadyOn(pull.Head),
            pull => $"The head {pull.Head} is not cleared and scored merge-ready.");

    /// <summary>Asked with the merges already made into the target branch.</summary>
    /// <remarks>Invariant: .devbook/domain/factory/domain.invariants.md#invariant-one-merge-at-a-time-per-target-branch</remarks>
    public static readonly Guard<IReadOnlyCollection<QueuedMerge>> OneMergeAtATimePerTarget = Rule.Guard<IReadOnlyCollection<QueuedMerge>>(
        "factory.merge-queue.one-merge-at-a-time-per-target",
        into => into.All(merge => merge.WatchEnded || merge.TargetGreenAt is not null),
        "The last merge into the target has not read green there yet.");

    /// <summary>Asked with the target branch's checks as just read.</summary>
    /// <remarks>Invariant: .devbook/domain/factory/domain.invariants.md#invariant-nothing-merges-onto-a-target-that-is-not-green</remarks>
    public static readonly Guard<TargetChecks> NothingMergesOntoATargetThatIsNotGreen = Rule.Guard<TargetChecks>(
        "factory.merge-queue.nothing-merges-onto-a-target-that-is-not-green",
        checks => checks == TargetChecks.Green,
        checks => $"The target's checks read {checks}.");

    /// <summary>Asked with the merges the repository had today and its limit.</summary>
    /// <remarks>Invariant: .devbook/domain/factory/domain.invariants.md#invariant-at-most-the-repositorys-merges-a-day</remarks>
    public static readonly Guard<(int Today, int Limit)> AtMostTheRepositorysMergesADay = Rule.Guard<(int Today, int Limit)>(
        "factory.merge-queue.at-most-the-repositorys-merges-a-day",
        merges => merges.Today < merges.Limit,
        merges => $"The repository had its {merges.Limit} merges today.");
}
