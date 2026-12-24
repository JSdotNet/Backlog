using Backlog.Modules.Factory.Contracts;
using JSdotNet.Domain.Rules;

namespace Backlog.Modules.Factory.Autonomy;

/// <summary>
/// The rules an autonomy record's level moves by, one per ruled invariant of
/// <c>.devbook/domain/factory/domain.invariants.md#autonomy-record</c> (local ADR 0079) but the effective
/// level's, which is <see cref="AutonomyLevels.ARunAppliesTheLowerOfLevelAndCeiling"/>. Each is asked
/// through <see cref="Guard{T}.Check"/>, and the asker answers its own
/// <see cref="AutonomyChangeOutcome"/>: no rule id reaches a caller.
/// </summary>
public static class AutonomyRecordRules
{
    /// <summary>Asked with the level a raise starts from.</summary>
    /// <remarks>Invariant: .devbook/domain/factory/domain.invariants.md#invariant-a-raise-goes-up-exactly-one-level</remarks>
    public static readonly Guard<AutonomyLevel> ARaiseGoesUpOneLevel = Rule.Guard<AutonomyLevel>(
        "factory.autonomy-record.a-raise-goes-up-one-level",
        level => level != AutonomyLevel.Dark,
        "There is no level above Dark.");

    /// <summary>Asked with the preconditions of the level a raise goes to, before Windows Hello.</summary>
    /// <remarks>Invariant: .devbook/domain/factory/domain.invariants.md#invariant-a-raise-needs-every-precondition-of-its-target</remarks>
    public static readonly Guard<AutonomyPreconditions> ARaiseNeedsEveryPrecondition = Rule.Guard<AutonomyPreconditions>(
        "factory.autonomy-record.a-raise-needs-every-precondition",
        preconditions => preconditions.Missing.Count == 0,
        preconditions => $"{preconditions.Target} needs {string.Join(", ", preconditions.Missing)} first.");

    /// <summary>Asked with a fact of the repository, null when it could not be read.</summary>
    /// <remarks>Invariant: .devbook/domain/factory/domain.invariants.md#invariant-a-fact-that-cannot-be-read-counts-as-missing</remarks>
    public static readonly Guard<bool?> AnUnreadFactCountsAsMissing = Rule.Guard<bool?>(
        "factory.autonomy-record.an-unread-fact-counts-as-missing",
        fact => fact is not null,
        "The fact could not be read.");

    /// <summary>Asked once Windows Hello confirmed, with the level the raise was asked from, the
    /// level the record holds now, and the target's preconditions over that record.</summary>
    /// <remarks>Invariant: .devbook/domain/factory/domain.invariants.md#invariant-a-raise-lands-only-on-the-level-it-was-asked-from</remarks>
    public static readonly Guard<(AutonomyLevel AskedFrom, AutonomyLevel Now, AutonomyPreconditions Preconditions)> ARaiseLandsOnlyWhereItWasAskedFrom =
        Rule.Guard<(AutonomyLevel AskedFrom, AutonomyLevel Now, AutonomyPreconditions Preconditions)>(
            "factory.autonomy-record.a-raise-lands-only-where-it-was-asked-from",
            raise => raise.Now == raise.AskedFrom && raise.Preconditions.Missing.Count == 0,
            "The record changed while Windows Hello was asking.");

    /// <summary>Asked with the level a lower names and the one the record holds.</summary>
    /// <remarks>Invariant: .devbook/domain/factory/domain.invariants.md#invariant-a-lower-never-raises</remarks>
    public static readonly Guard<(AutonomyLevel Target, AutonomyLevel Current)> ALowerNeverRaises =
        Rule.Guard<(AutonomyLevel Target, AutonomyLevel Current)>(
            "factory.autonomy-record.a-lower-never-raises",
            lower => lower.Target < lower.Current,
            lower => $"{lower.Target} is not below {lower.Current}.");

    /// <summary>Asked with the record another device sent and the one this device holds.</summary>
    /// <remarks>Invariant: .devbook/domain/factory/domain.invariants.md#invariant-a-pulled-level-applies-only-when-lower-and-set-later</remarks>
    public static readonly Guard<(AutonomyRecord Arriving, AutonomyRecord Current)> APulledLevelAppliesOnlyWhenLowerAndLater =
        Rule.Guard<(AutonomyRecord Arriving, AutonomyRecord Current)>(
            "factory.autonomy-record.a-pulled-level-applies-only-when-lower-and-later",
            pulled => pulled.Arriving.Level < pulled.Current.Level && pulled.Arriving.LevelSetAt > pulled.Current.LevelSetAt,
            pulled => $"{pulled.Arriving.Level} is not below {pulled.Current.Level}, or was not set later.");
}
