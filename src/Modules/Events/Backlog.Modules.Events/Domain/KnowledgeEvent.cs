using Backlog.Modules.Events.Contracts;
using Backlog.Modules.Events.Contracts.Rules;
using Backlog.Modules.Events.Domain.Rules;
using JSdotNet.Domain.Entities;

namespace Backlog.Modules.Events.Domain;

/// <summary>
/// One edition of something the person attends to learn; the consistency boundary for its decision
/// and its harvest. Every mutator returns a <see cref="Result"/>: a refusal is an <see cref="Error"/>
/// whose code is the <see cref="KnowledgeEventRules"/> rule id, never an exception (local ADR 0079).
/// </summary>
/// <remarks>
/// Term: .devbook/domain/events/domain.md#knowledge-event
/// Invariant: .devbook/domain/events/domain.invariants.md#knowledge-event
/// </remarks>
public sealed class KnowledgeEvent : AggregateRoot<Guid>
{
    private readonly List<KeyDate> _keyDates;
    private readonly List<NoteLink> _notes;
    private readonly List<EventTaskLink> _tasks;

    private KnowledgeEvent(Guid id, string title, List<KeyDate> keyDates, List<NoteLink> notes, List<EventTaskLink> tasks)
        : base(id)
    {
        Title = title;
        _keyDates = keyDates;
        _notes = notes;
        _tasks = tasks;
    }

    /// <summary>The only field a new event needs; never empty.</summary>
    public string Title { get; private set; }

    /// <summary>The Event Series it is an edition of, by id, or null.</summary>
    public Guid? Series { get; private set; }

    public EventDate? Start { get; private set; }

    /// <summary>The last day, or null: an event with a start and no end lasts its start day.</summary>
    public EventDate? End { get; private set; }

    /// <summary>Where the dates came from; set exactly when there is a start.</summary>
    public DateSource? DateSource { get; private set; }

    public Place? Place { get; private set; }

    /// <summary>The edition's page, or null.</summary>
    public string? Link { get; private set; }

    public KnowledgeEventState State { get; private set; } = KnowledgeEventState.Spotted;

    /// <summary>Why it was skipped; set once it is Skipped.</summary>
    public SkipReason? SkipReason { get; private set; }

    /// <summary>What the person wants to learn there, in free text, or null.</summary>
    public string? WhatToLearn { get; private set; }

    public IReadOnlyList<KeyDate> KeyDates => _keyDates;

    public TicketState? Ticket { get; private set; }

    public Cost? Cost { get; private set; }

    public IReadOnlyList<NoteLink> Notes => _notes;

    public IReadOnlyList<EventTaskLink> Tasks => _tasks;

    /// <summary>Whether one of its task links has the purpose Harvest: what keeps a second harvest
    /// task from being linked, keeps the event from being removed, and tells the policy it filed.</summary>
    public bool HoldsHarvestTask => _tasks.Exists(task => task.Purpose == TaskPurpose.Harvest);

    /// <summary>Whether it was worth it; only once it is Attended or Harvested.</summary>
    public Verdict? Verdict { get; private set; }

    /// <summary>Whether the person removed it. A removed event is kept as a tombstone so the
    /// removal replicates; every reader but replication leaves it out.</summary>
    public bool IsRemoved { get; private set; }

    /// <summary>A new Spotted event with only a title, trimmed. Refused for a blank title
    /// (<see cref="KnowledgeEventFieldRules.HasATitle"/>).</summary>
    public static Result<KnowledgeEvent> Create(Guid id, string title)
    {
        var trimmed = title?.Trim() ?? string.Empty;
        var refusedVerdict = KnowledgeEventFieldRules.HasATitle.Enforce(trimmed);
        if (refusedVerdict is Failure refusedFailure) return refusedFailure;

        var created = new KnowledgeEvent(id, trimmed, [], [], []);
        created.Changed();
        return created;
    }

    /// <summary>
    /// Rehydration from storage. Trusted, as every stored aggregate is: the rules held when it
    /// was written, so none is checked again. Blank texts read as absent; <paramref name="removed"/>
    /// restores a tombstone.
    /// </summary>
    public static KnowledgeEvent Restore(
        Guid id,
        string title,
        Guid? series,
        EventDate? start,
        EventDate? end,
        DateSource? dateSource,
        Place? place,
        string? link,
        KnowledgeEventState state,
        string? skipReason,
        string? whatToLearn,
        IEnumerable<KeyDate> keyDates,
        TicketState? ticket,
        Cost? cost,
        IEnumerable<NoteLink> notes,
        IEnumerable<EventTaskLink> tasks,
        string? verdict,
        bool removed = false)
    {
        ArgumentNullException.ThrowIfNull(keyDates);
        ArgumentNullException.ThrowIfNull(notes);
        ArgumentNullException.ThrowIfNull(tasks);

        // Distinct: links stored before a Brain path compared case-blind may name one note
        // twice; the first stands, so each chip removes the link it shows.
        return new KnowledgeEvent(id, title, [.. keyDates], [.. notes.Distinct()], [.. tasks])
        {
            Series = series,
            Start = start,
            End = end,
            DateSource = dateSource,
            Place = place,
            Link = Blank(link),
            State = state,
            SkipReason = Blank(skipReason) is { } reason ? new SkipReason(reason) : null,
            WhatToLearn = Blank(whatToLearn),
            Ticket = ticket,
            Cost = cost,
            Verdict = Blank(verdict) is { } text ? new Verdict(text) : null,
            IsRemoved = removed
        };
    }

    /// <summary>Names the Event Series this is an edition of, or clears it. No rule refuses it.</summary>
    public Result SetSeries(Guid? series)
    {
        Series = series;
        Changed();
        return Result.Success();
    }

    /// <summary>
    /// Sets where the event happens, or clears it. A place whose address differs from the one the
    /// event held is Not looked up yet with no point, whatever lookup it came with
    /// (<see cref="KnowledgeEventRules.ChangedAddressIsNotLookedUp"/>); one whose address is
    /// unchanged keeps the event's lookup and point. No rule refuses it.
    /// </summary>
    public Result SetPlace(Place? place)
    {
        var current = Place;
        Place = place;
        if (place?.Address is not { } address)
        {
            Changed();
            return Result.Success();
        }

        if (current is { Address: { } held, Lookup: { } lookup } && held == address)
        {
            Place = place.WithLookup(lookup, current.Point);
        }
        else
        {
            KnowledgeEventRules.ChangedAddressIsNotLookedUp.Apply(this, place, static (knowledgeEvent, changed) =>
                knowledgeEvent.Place = changed.WithLookup(AddressLookup.NotLookedUpYet, point: null));
        }

        Changed();
        return Result.Success();
    }

    /// <summary>
    /// Records what geocoding answered for <paramref name="address"/>: Placed with its
    /// <paramref name="point"/>, Address not found, or Not looked up yet when no answer came back
    /// (local ADR 0101 §10). An answer for an address the event does not hold any more
    /// (<see cref="KnowledgeEventRules.LookupLandsOnItsAddress"/>) or one that would move the lookup
    /// back (<see cref="KnowledgeEventRules.LookupNeverMovesBack"/>) succeeds and changes nothing.
    /// Refused when the point disagrees with the answer (<see cref="Place.PointWhenPlaced"/>).
    /// </summary>
    public Result RecordLookup(Address address, AddressLookup lookup, MapPoint? point)
    {
        ArgumentNullException.ThrowIfNull(address);
        if (!Enum.IsDefined(lookup))
            throw new ArgumentOutOfRangeException(nameof(lookup), lookup, "An address is placed, not found, or not looked up yet.");

        var mismatchVerdict = Place.PointWhenPlaced.Enforce((address, lookup, point));
        if (mismatchVerdict is Failure mismatchFailure) return mismatchFailure;

        if (Place is { Lookup: { } current } place
            && KnowledgeEventRules.LookupLandsOnItsAddress.Check((place.Address, address))
            && KnowledgeEventRules.LookupNeverMovesBack.Check((current, lookup)))
        {
            Place = place.WithLookup(lookup, point);
        }

        Changed();
        return Result.Success();
    }

    /// <summary>Sets the edition's page, trimmed; a blank one clears it. No rule refuses it.</summary>
    public Result SetLink(string? link)
    {
        Link = Blank(link);
        Changed();
        return Result.Success();
    }

    /// <summary>Sets what the person wants to learn, trimmed; a blank one clears it. No rule refuses it.</summary>
    public Result SetWhatToLearn(string? whatToLearn)
    {
        WhatToLearn = Blank(whatToLearn);
        Changed();
        return Result.Success();
    }

    /// <summary>Replaces the key dates, in the order given; none clears them. No rule refuses it:
    /// each key date held its own rule when it was made.</summary>
    public Result SetKeyDates(IEnumerable<KeyDate> keyDates)
    {
        ArgumentNullException.ThrowIfNull(keyDates);

        var replacement = keyDates.ToList();
        if (replacement.Exists(keyDate => keyDate is null)) throw new ArgumentException("A key date list holds no null.", nameof(keyDates));

        _keyDates.Clear();
        _keyDates.AddRange(replacement);
        Changed();
        return Result.Success();
    }

    /// <summary>Sets whether the person holds a ticket, or clears it. No rule refuses it.</summary>
    public Result SetTicket(TicketState? ticket)
    {
        if (ticket is { } state && !Enum.IsDefined(state))
            throw new ArgumentOutOfRangeException(nameof(ticket), ticket, "A ticket is not bought, bought, or not needed.");

        Ticket = ticket;
        Changed();
        return Result.Success();
    }

    /// <summary>Sets what going costs, or clears it. No rule refuses it: the cost held its own
    /// rule when it was made.</summary>
    public Result SetCost(Cost? cost)
    {
        Cost = cost;
        Changed();
        return Result.Success();
    }

    /// <summary>Changes the title, trimmed. Refused for a blank one
    /// (<see cref="KnowledgeEventFieldRules.HasATitle"/>).</summary>
    public Result Rename(string title)
    {
        var trimmed = title?.Trim() ?? string.Empty;
        var refusedVerdict = KnowledgeEventFieldRules.HasATitle.Enforce(trimmed);
        if (refusedVerdict is Failure refusedFailure) return refusedFailure;

        Title = trimmed;
        Changed();
        return Result.Success();
    }

    /// <summary>
    /// Sets the start, the end and where they came from, as <paramref name="dates"/> asks, or clears all
    /// three. Refused, in this order, for a start and then an end that is no date
    /// (<see cref="EventDate.Create"/>), for an end with no start or an end on an earlier calendar day than
    /// the start (<see cref="KnowledgeEventFieldRules.EndNotBeforeStart"/>) — times on the same day are not
    /// compared — and for a start with no source or a source with no dates
    /// (<see cref="KnowledgeEventRules.DatesNameTheirSource"/>).
    /// </summary>
    public Result SetDates(IEventDatesSpec dates)
    {
        ArgumentNullException.ThrowIfNull(dates);

        if (dates.Source is { } named && !Enum.IsDefined(named))
            throw new ArgumentOutOfRangeException(nameof(dates), dates.Source, "Dates are typed or read from the event page.");

        return DateOf(dates.Start) switch
        {
            Ok<EventDate?>(var start) => DateOf(dates.End) switch
            {
                Ok<EventDate?>(var end) => SetDates(start, end, dates.Source),
                Failure endFailure => endFailure,
            },
            Failure startFailure => startFailure,
        };
    }

    private Result SetDates(EventDate? start, EventDate? end, DateSource? source)
    {
        var outOfOrderVerdict = KnowledgeEventFieldRules.EndNotBeforeStart.Enforce((start?.Date, end?.Date));
        if (outOfOrderVerdict is Failure outOfOrderFailure) return outOfOrderFailure;

        var mismatchVerdict = KnowledgeEventRules.DatesNameTheirSource.Enforce((start, source));
        if (mismatchVerdict is Failure mismatchFailure) return mismatchFailure;

        Start = start;
        End = end;
        DateSource = source;
        Changed();
        return Result.Success();
    }

    /// <summary>A date as a source wrote it, as the event holds one; none for none.</summary>
    private static Result<EventDate?> DateOf(EventDateDto? date)
    {
        if (date is null) return Result.Success<EventDate?>(null);

        return EventDate.Create(date.Date, date.Time, date.UtcOffset) switch
        {
            Ok<EventDate>(var made) => Result.Success<EventDate?>(made),
            Failure failure => failure,
        };
    }

    /// <summary>
    /// Moves the event to a later state on the path Spotted, Considering, Going, Attended,
    /// Harvested, skipping states on the way if need be. Refused from Harvested or Skipped
    /// (<see cref="KnowledgeEventRules.HarvestedAndSkippedAreFinal"/>), and for the same or an
    /// earlier state (<see cref="KnowledgeEventRules.StateMovesOnlyForward"/>). Skipped is no
    /// later state on that path: <see cref="Skip"/> is the only way in.
    /// </summary>
    public Result MoveTo(KnowledgeEventState target)
    {
        if (!Enum.IsDefined(target))
            throw new ArgumentOutOfRangeException(nameof(target), target, "A knowledge event moves to one of its six states.");

        var finalVerdict = KnowledgeEventRules.HarvestedAndSkippedAreFinal.Enforce(State);
        if (finalVerdict is Failure finalFailure) return finalFailure;

        var backwardVerdict = KnowledgeEventRules.StateMovesOnlyForward.Enforce((State, target));
        if (backwardVerdict is Failure backwardFailure) return backwardFailure;

        State = target;
        Changed();
        return Result.Success();
    }

    /// <summary>
    /// Decides against the event, or records that it was called off, for
    /// <paramref name="reason"/>, trimmed: from Spotted, Considering or Going. Refused from
    /// Harvested or Skipped (<see cref="KnowledgeEventRules.HarvestedAndSkippedAreFinal"/>), from
    /// Attended (<see cref="KnowledgeEventRules.SkippedOnlyBeforeAttended"/>), and for a blank
    /// reason (<see cref="KnowledgeEventRules.SkippedHasAReason"/>). A refusal leaves the event as
    /// it was.
    /// </summary>
    public Result Skip(string reason)
    {
        var finalVerdict = KnowledgeEventRules.HarvestedAndSkippedAreFinal.Enforce(State);
        if (finalVerdict is Failure finalFailure) return finalFailure;

        var tooLateVerdict = KnowledgeEventRules.SkippedOnlyBeforeAttended.Enforce(State);
        if (tooLateVerdict is Failure tooLateFailure) return tooLateFailure;

        var trimmed = reason?.Trim() ?? string.Empty;
        var noReasonVerdict = KnowledgeEventRules.SkippedHasAReason.Enforce(trimmed);
        if (noReasonVerdict is Failure noReasonFailure) return noReasonFailure;

        State = KnowledgeEventState.Skipped;
        SkipReason = new SkipReason(trimmed);
        Changed();
        return Result.Success();
    }

    /// <summary>
    /// Removes an event added by mistake, from any state. Refused while one of its task links
    /// has the purpose Harvest (<see cref="KnowledgeEventRules.RemovedOnlyWithoutHarvestTask"/>),
    /// leaving the event as it was; removing a removed event changes nothing. The event stays
    /// stored, marked removed, so the removal reaches the other devices like any other write.
    /// </summary>
    public Result Remove()
    {
        var keptVerdict = KnowledgeEventRules.RemovedOnlyWithoutHarvestTask.Enforce(HoldsHarvestTask);
        if (keptVerdict is Failure keptFailure) return keptFailure;

        IsRemoved = true;
        Changed();
        return Result.Success();
    }

    /// <summary>
    /// Writes whether the event was worth it, trimmed, or clears it for a blank one. Refused, a
    /// clear included, until the event is Attended or Harvested
    /// (<see cref="KnowledgeEventRules.VerdictWaitsForTheEvent"/>).
    /// </summary>
    public Result SetVerdict(string? verdict)
    {
        var tooEarlyVerdict = KnowledgeEventRules.VerdictWaitsForTheEvent.Enforce(State);
        if (tooEarlyVerdict is Failure tooEarlyFailure) return tooEarlyFailure;

        Verdict = string.IsNullOrWhiteSpace(verdict) ? null : new Verdict(verdict.Trim());
        Changed();
        return Result.Success();
    }

    /// <summary>Links <paramref name="taskId"/> as the event's one harvest task. The same task
    /// again changes nothing; a different one while a harvest task is linked is refused
    /// (<see cref="KnowledgeEventRules.AtMostOneHarvestTask"/>).</summary>
    public Result LinkHarvestTask(string taskId) => LinkTask(EventTaskLink.Create(taskId, TaskPurpose.Harvest));

    /// <summary>
    /// Links a task. A task already linked, by id, is held once
    /// (<see cref="KnowledgeEventRules.NoteOrTaskLinkedOnce"/>): linking it again changes nothing
    /// and succeeds, which is what makes linking twice harmless — except that a task held for
    /// another purpose becomes the harvest task when it is linked as one and the event holds none
    /// yet. A second harvest task is refused (<see cref="KnowledgeEventRules.AtMostOneHarvestTask"/>).
    /// </summary>
    public Result LinkTask(EventTaskLink link)
    {
        ArgumentNullException.ThrowIfNull(link);

        var held = _tasks.FindIndex(task => task.Equals(link));
        var becomesHarvest = held >= 0 && link.Purpose == TaskPurpose.Harvest && _tasks[held].Purpose != TaskPurpose.Harvest;
        if (!KnowledgeEventRules.NoteOrTaskLinkedOnce.Check(held >= 0 && !becomesHarvest))
        {
            Changed();
            return Result.Success();
        }

        var secondVerdict = KnowledgeEventRules.AtMostOneHarvestTask.Enforce((HoldsHarvestTask, link.Purpose));
        if (secondVerdict is Failure secondFailure) return secondFailure;

        if (held >= 0) _tasks[held] = link;
        else _tasks.Add(link);
        Changed();
        return Result.Success();
    }

    /// <summary>Links a note. A note already linked — the same kind and reference, whatever its
    /// title — changes nothing (<see cref="KnowledgeEventRules.NoteOrTaskLinkedOnce"/>), so
    /// applying an attachment request twice is harmless.</summary>
    public Result LinkNote(NoteLink link)
    {
        ArgumentNullException.ThrowIfNull(link);

        if (KnowledgeEventRules.NoteOrTaskLinkedOnce.Check(_notes.Contains(link))) _notes.Add(link);
        Changed();
        return Result.Success();
    }

    /// <summary>
    /// Points a link at another note, in the same place in the list: how a Brain note that
    /// moved is linked again. A replacement the event already links is kept once
    /// (<see cref="KnowledgeEventRules.NoteOrTaskLinkedOnce"/>), so the replaced link just goes.
    /// Refused when the event does not link <paramref name="linked"/>
    /// (<see cref="KnowledgeEventRules.OnlyALinkedNoteIsReplaced"/>).
    /// </summary>
    public Result ReplaceNoteLink(NoteLink linked, NoteLink replacement)
    {
        ArgumentNullException.ThrowIfNull(linked);
        ArgumentNullException.ThrowIfNull(replacement);

        var at = _notes.IndexOf(linked);
        var notLinkedVerdict = KnowledgeEventRules.OnlyALinkedNoteIsReplaced.Enforce(at >= 0);
        if (notLinkedVerdict is Failure notLinkedFailure) return notLinkedFailure;

        var held = _notes.IndexOf(replacement);
        if (KnowledgeEventRules.NoteOrTaskLinkedOnce.Check(held >= 0 && held != at)) _notes[at] = replacement;
        else _notes.RemoveAt(at);

        Changed();
        return Result.Success();
    }

    /// <summary>Removes a note link. A note the event does not link changes nothing; no rule
    /// refuses it.</summary>
    public Result UnlinkNote(NoteLink link)
    {
        ArgumentNullException.ThrowIfNull(link);

        _notes.Remove(link);
        Changed();
        return Result.Success();
    }

    private static string? Blank(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    // One KnowledgeEventChanged until the events are dequeued, however many behaviours the command ran.
    private void Changed()
    {
        if (!DomainEvents.OfType<KnowledgeEventChanged>().Any()) Raise(new KnowledgeEventChanged());
    }
}
