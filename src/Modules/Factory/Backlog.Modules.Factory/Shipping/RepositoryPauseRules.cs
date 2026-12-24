using JSdotNet.Domain.Rules;

namespace Backlog.Modules.Factory.Shipping;

/// <summary>
/// The rules two pauses of one repository stack and lift by, one per invariant of
/// <c>.devbook/domain/factory/domain.invariants.md#repository-pause</c> (local ADR 0079).
/// </summary>
public static class RepositoryPauseRules
{
    /// <summary>The pause <see cref="RepositoryPause.Over"/> leaves in force taking the place of
    /// the arriving one alone.</summary>
    /// <remarks>Invariant: .devbook/domain/factory/domain.invariants.md#invariant-a-red-targets-pause-never-replaces-a-failures-pause</remarks>
    public static readonly Effect ARedTargetGoesBeneathAFailuresPause =
        Rule.Effect("factory.repository-pause.a-red-target-goes-beneath-a-failures-pause");

    /// <summary>Asked with the cause of the pause in force and the cause being lifted, by whatever
    /// keeps the pauses, by the merge queue before it reads a target, and by the <c>pause</c> gate
    /// before it resumes.</summary>
    /// <remarks>Invariant: .devbook/domain/factory/domain.invariants.md#invariant-a-green-target-never-lifts-a-failures-pause</remarks>
    public static readonly Guard<(PauseCause Held, PauseCause Lifting)> APauseLiftsOnlyForItsOwnCause =
        Rule.Guard<(PauseCause Held, PauseCause Lifting)>(
            "factory.repository-pause.a-pause-lifts-only-for-its-own-cause",
            pause => pause.Held == pause.Lifting,
            pause => $"The pause is for {pause.Held}, not {pause.Lifting}.");
}
