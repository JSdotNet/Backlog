using JSdotNet.Domain.Rules;

namespace Backlog.Modules.Factory.Sequencing;

/// <summary>
/// The rules the stand-in decides Personal Validation by, one per invariant of
/// <c>.devbook/domain/factory/domain.invariants.md#stand-in</c> (local ADR 0079). Each is asked through
/// <see cref="Guard{T}.Check"/> by <see cref="StandIn.Evaluate"/>, which answers its own
/// <see cref="StandInVerdict"/>: no rule id reaches a caller.
/// </summary>
public static class StandInRules
{
    /// <summary>Asked with one of the record's switches and whether the change touches what it
    /// guards.</summary>
    /// <remarks>Invariant: .devbook/domain/factory/domain.invariants.md#invariant-a-switch-sends-the-change-to-the-person-first</remarks>
    public static readonly Guard<(bool SwitchOn, bool Touches)> ASwitchSendsTheChangeToThePerson =
        Rule.Guard<(bool SwitchOn, bool Touches)>(
            "factory.stand-in.a-switch-sends-the-change-to-the-person",
            change => !(change.SwitchOn && change.Touches),
            "The change touches what a switch keeps for the person.");

    /// <summary>Asked with the protected-areas switch and the paths the change touches, null when
    /// they could not be read.</summary>
    /// <remarks>Invariant: .devbook/domain/factory/domain.invariants.md#invariant-an-unreadable-change-set-goes-to-the-person</remarks>
    public static readonly Guard<(bool ProtectedAreas, IReadOnlyCollection<string>? ChangedPaths)> AnUnreadableChangeSetGoesToThePerson =
        Rule.Guard<(bool ProtectedAreas, IReadOnlyCollection<string>? ChangedPaths)>(
            "factory.stand-in.an-unreadable-change-set-goes-to-the-person",
            change => !change.ProtectedAreas || change.ChangedPaths is not null,
            "The change set could not be read.");

    /// <summary>Asked with the merge checks <see cref="StandIn.FailingChecks"/> found.</summary>
    /// <remarks>Invariant: .devbook/domain/factory/domain.invariants.md#invariant-a-failing-merge-check-sends-the-change-back</remarks>
    public static readonly Guard<IReadOnlyCollection<string>> AFailingMergeCheckSendsTheChangeBack = Rule.Guard<IReadOnlyCollection<string>>(
        "factory.stand-in.a-failing-merge-check-sends-the-change-back",
        failing => failing.Count == 0,
        failing => $"{failing.Count} merge checks did not pass.");

    /// <summary>Asked with the reviewer's answer, null when none is available.</summary>
    /// <remarks>Invariant: .devbook/domain/factory/domain.invariants.md#invariant-without-a-reviewer-the-run-waits</remarks>
    public static readonly Guard<StandInReview?> WithoutAReviewerTheRunWaits = Rule.Guard<StandInReview?>(
        "factory.stand-in.without-a-reviewer-the-run-waits",
        review => review is not null,
        "No reviewer is available.");
}
