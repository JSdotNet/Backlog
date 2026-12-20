using Backlog.Modules.Events.Abstractions;
using JSdotNet.Domain.Rules;

namespace Backlog.Modules.Events.DomainModels.Rules;

/// <summary>
/// The rules the <see cref="KnowledgeEvent"/> enforces, one per invariant of
/// <c>.devbook/domain/events/domain.invariants.md#knowledge-event</c> that the aggregate holds
/// (local ADR 0079). Each id is the chapter's <c>rule:</c> and the <c>[ProofFact]</c> that proves
/// it, and the code of the <see cref="Error"/> a guard refuses with. The rules the event's value
/// objects hold are declared on those types.
/// </summary>
public static class KnowledgeEventRules
{
    /// <summary>A knowledge event has a title that is not empty, kept trimmed.</summary>
    public static readonly Guard<string> HasATitle = Rule.Guard<string>(
        "events.knowledge-event.has-a-title",
        title => title.Length > 0,
        "A knowledge event needs a title.");

    /// <summary>An end is on or after the start's day, and an end needs a start; times on one day are not compared.</summary>
    public static readonly Guard<(EventDate? Start, EventDate? End)> EndNotBeforeStart =
        Rule.Guard<(EventDate? Start, EventDate? End)>(
            "events.knowledge-event.end-not-before-start",
            dates => dates.End is null || (dates.Start is not null && dates.End.Date >= dates.Start.Date),
            "An event ends on or after its start, and an end needs a start.");

    /// <summary>An event with a start names where its dates came from, and one with no dates names no source.</summary>
    public static readonly Guard<(EventDate? Start, DateSource? Source)> DatesNameTheirSource =
        Rule.Guard<(EventDate? Start, DateSource? Source)>(
            "events.knowledge-event.dates-name-their-source",
            dates => (dates.Start is null) == (dates.Source is null),
            "An event with a start names where its dates came from, and one with no dates names no source.");

    /// <summary>
    /// The state moves only to a later state on the path Spotted, Considering, Going, Attended,
    /// Harvested, skips allowed. Skipped is off that path, so a move to it is refused the same way.
    /// </summary>
    public static readonly Guard<(KnowledgeEventState From, KnowledgeEventState To)> StateMovesOnlyForward =
        Rule.Guard<(KnowledgeEventState From, KnowledgeEventState To)>(
            "events.knowledge-event.state-moves-only-forward",
            move => PathPosition(move.To) is { } to && !(to <= PathPosition(move.From)),
            move => move.To == KnowledgeEventState.Skipped
                ? "Skipped is reached by skipping the event, with a reason."
                : $"The event is {move.From} and moves only forward, never to {move.To}.");

    /// <summary>An event is skipped only from Spotted, Considering or Going.</summary>
    public static readonly Guard<KnowledgeEventState> SkippedOnlyBeforeAttended = Rule.Guard<KnowledgeEventState>(
        "events.knowledge-event.skipped-only-before-attended",
        state => state is KnowledgeEventState.Spotted or KnowledgeEventState.Considering or KnowledgeEventState.Going,
        state => $"Only a Spotted, Considering or Going event is skipped, and this one is {state}.");

    /// <summary>A skipped event carries a reason that is not empty, kept trimmed.</summary>
    public static readonly Guard<string> SkippedHasAReason = Rule.Guard<string>(
        "events.knowledge-event.skipped-has-a-reason",
        reason => reason.Length > 0,
        "A skipped event needs a reason.");

    /// <summary>A Harvested or Skipped event moves to no other state; this refusal comes before every other.</summary>
    public static readonly Guard<KnowledgeEventState> HarvestedAndSkippedAreFinal = Rule.Guard<KnowledgeEventState>(
        "events.knowledge-event.harvested-and-skipped-are-final",
        state => state is not (KnowledgeEventState.Harvested or KnowledgeEventState.Skipped),
        state => $"The event is {state}, which is final.");

    /// <summary>An event is removed only while none of its task links has the purpose Harvest.</summary>
    public static readonly Guard<bool> RemovedOnlyWithoutHarvestTask = Rule.Guard<bool>(
        "events.knowledge-event.removed-only-without-harvest-task",
        holdsHarvestTask => !holdsHarvestTask,
        "The event holds its harvest task, so it is kept.");

    /// <summary>A verdict, a clear included, waits until the event is Attended or Harvested.</summary>
    public static readonly Guard<KnowledgeEventState> VerdictWaitsForTheEvent = Rule.Guard<KnowledgeEventState>(
        "events.knowledge-event.verdict-waits-for-the-event",
        state => state is KnowledgeEventState.Attended or KnowledgeEventState.Harvested,
        state => $"A verdict waits until the event is Attended, and this one is {state}.");

    /// <summary>At most one of the event's task links has the purpose Harvest.</summary>
    public static readonly Guard<(bool HoldsHarvestTask, TaskPurpose Purpose)> AtMostOneHarvestTask =
        Rule.Guard<(bool HoldsHarvestTask, TaskPurpose Purpose)>(
            "events.knowledge-event.at-most-one-harvest-task",
            link => !(link.HoldsHarvestTask && link.Purpose == TaskPurpose.Harvest),
            "The event already holds its harvest task.");

    /// <summary>
    /// A note or a task the event already links is linked once: linking it again changes nothing.
    /// Checked, never enforced: a link already held is a success that leaves the links alone.
    /// </summary>
    public static readonly Guard<bool> NoteOrTaskLinkedOnce = Rule.Guard<bool>(
        "events.knowledge-event.note-or-task-linked-once",
        alreadyLinked => !alreadyLinked,
        "The event already links it.");

    /// <summary>A note link is replaced only when the event holds it.</summary>
    public static readonly Guard<bool> OnlyALinkedNoteIsReplaced = Rule.Guard<bool>(
        "events.knowledge-event.only-a-linked-note-is-replaced",
        linked => linked,
        "The event does not link that note.");

    /// <summary>
    /// A place whose address differs from the one the event held is Not looked up yet with no map
    /// point, whatever lookup it came with.
    /// </summary>
    public static readonly Effect ChangedAddressIsNotLookedUp = Rule.Effect("events.knowledge-event.changed-address-is-not-looked-up");

    /// <summary>
    /// A geocoder answer lands only on the address it was asked for: one for an address the event
    /// does not hold any more changes nothing. Checked, never enforced.
    /// </summary>
    public static readonly Guard<(Address? Held, Address Asked)> LookupLandsOnItsAddress =
        Rule.Guard<(Address? Held, Address Asked)>(
            "events.knowledge-event.lookup-lands-on-its-address",
            answer => answer.Held is not null && answer.Held == answer.Asked,
            "The event no longer holds the address that was looked up.");

    /// <summary>
    /// A geocoder answer never moves the lookup back: Placed leaves only when the address
    /// changes, and Address not found only on a match (local ADR 0101 §10). Checked, never enforced.
    /// </summary>
    public static readonly Guard<(AddressLookup Held, AddressLookup Answer)> LookupNeverMovesBack =
        Rule.Guard<(AddressLookup Held, AddressLookup Answer)>(
            "events.knowledge-event.lookup-never-moves-back",
            answer => answer is not ((AddressLookup.Placed, not AddressLookup.Placed) or (AddressLookup.NotFound, AddressLookup.NotLookedUpYet)),
            answer => $"An answer of {answer.Answer} would move a lookup that is {answer.Held} back.");

    /// <summary>Where a state sits on the forward path, or null for Skipped, which is off it.</summary>
    private static int? PathPosition(KnowledgeEventState state) => state switch
    {
        KnowledgeEventState.Spotted => 0,
        KnowledgeEventState.Considering => 1,
        KnowledgeEventState.Going => 2,
        KnowledgeEventState.Attended => 3,
        KnowledgeEventState.Harvested => 4,
        KnowledgeEventState.Skipped => null
    };
}
