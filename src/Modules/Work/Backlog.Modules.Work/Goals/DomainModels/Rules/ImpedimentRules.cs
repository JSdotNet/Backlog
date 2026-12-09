using Backlog.Modules.Work.Abstractions.Goals;
using JSdotNet.Domain.Rules;

namespace Backlog.Modules.Work.Goals.DomainModels.Rules;

/// <summary>
/// The rules the <see cref="Impediment"/> enforces, one per invariant of
/// <c>.devbook/domain/work/domain.impediment.invariants.md#impediment</c> that the aggregate holds
/// (local ADR 0079). Each id is the chapter's <c>rule:</c> and the <c>[ProofFact]</c> that proves
/// it; the rule a <see cref="HeldBackItem"/> holds is declared on that type, and the Stand-up
/// Reading's on <see cref="HeldBackItems"/>.
/// <para>
/// A refusal answers through <see cref="GoalsErrors"/> with the rule's id as its code, and the
/// error type and message the module has always published: the MCP tools and the skills that
/// call them match on the id.
/// </para>
/// </summary>
public static class ImpedimentRules
{
    /// <summary>An impediment's title is not blank.</summary>
    public static readonly Guard<string?> HasATitle = Rule.Guard<string?>(
        "work.impediment.has-a-title",
        title => !string.IsNullOrWhiteSpace(title),
        "An impediment needs a title.");

    /// <summary>A new impediment is in state New, and its history opens with that step.</summary>
    public static readonly Effect StartsNew = Rule.Effect("work.impediment.starts-new");

    /// <summary>An impediment moves only from New to Reported, from Reported to Escalated or
    /// Being handled, and from Escalated to Being handled. Resolving is
    /// <see cref="AnyOpenMayBeResolved"/>'s.</summary>
    public static readonly Guard<(ImpedimentState From, ImpedimentState To)> MovesForward =
        Rule.Guard<(ImpedimentState From, ImpedimentState To)>(
            "work.impediment.moves-forward",
            move => move.To != ImpedimentState.Resolved && ImpedimentMoves.Allows(move.From, move.To),
            move => $"An impediment moves forward; {move.From} cannot move to {move.To}.");

    /// <summary>An impediment in any state but Resolved may move to Resolved, whatever the
    /// state order says.</summary>
    public static readonly Effect AnyOpenMayBeResolved = Rule.Effect("work.impediment.any-open-may-be-resolved");

    /// <summary>A resolved impediment moves to no other state.</summary>
    public static readonly Guard<ImpedimentState> ResolvedStaysResolved = Rule.Guard<ImpedimentState>(
        "work.impediment.resolved-stays-resolved",
        state => state != ImpedimentState.Resolved,
        "A resolved impediment stays resolved.");

    /// <summary>The history's days never go backwards: a move dated before the last step is
    /// refused. That each move adds one state change is <see cref="Impediment.MoveTo"/>'s own.</summary>
    public static readonly Guard<(DateOnly LastStep, DateOnly On)> EveryMoveIsRecorded =
        Rule.Guard<(DateOnly LastStep, DateOnly On)>(
            "work.impediment.every-move-is-recorded",
            move => move.On >= move.LastStep,
            move => $"A move on {move.On:yyyy-MM-dd} comes before the last step on {move.LastStep:yyyy-MM-dd}.");

    /// <summary>An impediment holds back each item at most once by its kind and identity:
    /// linking it again changes nothing.</summary>
    public static readonly Guard<(Impediment Impediment, HeldBackItem Item)> HoldsBackAnItemOnce =
        Rule.Guard<(Impediment Impediment, HeldBackItem Item)>(
            "work.impediment.holds-back-an-item-once",
            link => !link.Impediment.Holds(link.Item),
            link => $"{link.Impediment.Title} holds back {link.Item} already.");

    /// <summary>Releasing an item the impediment does not hold back changes nothing.</summary>
    public static readonly Guard<bool> ReleaseOfNothingChangesNothing = Rule.Guard<bool>(
        "work.impediment.release-of-nothing-changes-nothing",
        held => held,
        "The impediment does not hold that item back, so nothing changed.");
}
