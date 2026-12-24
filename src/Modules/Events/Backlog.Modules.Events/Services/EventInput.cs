using Backlog.Modules.Events.Contracts;
using Backlog.Modules.Events.Domain;

namespace Backlog.Modules.Events.Services;

/// <summary>The pane's input in the event's own terms: a place, a cost, key dates and a Brain path as the
/// editor sends them, made into the value objects the event takes. Shared by the pane's handlers.</summary>
internal static class EventInput
{
    /// <summary>Sets every field a new event's request carries, in the editor's terms: the dates
    /// typed, the place, link, what to learn, ticket and cost. The first rule that refuses
    /// answers.</summary>
    public static Result Fill(KnowledgeEvent e, NewKnowledgeEventDto request)
    {
        var dated = e.SetDates(new SetEventDates.Command(e.Id, request.Start, request.End));
        if (dated is Failure) return dated;

        var placed = ApplyPlace(e, request.Place);
        if (placed is Failure) return placed;

        var costed = ApplyCost(e, request.Cost);
        if (costed is Failure) return costed;

        var linked = e.SetLink(request.Link);
        if (linked is Failure) return linked;

        var learning = e.SetWhatToLearn(request.WhatToLearn);
        if (learning is Failure) return learning;

        return e.SetTicket(request.Ticket);
    }

    /// <summary>Sets the place, or clears it with null. The lookup and point the caller sent are
    /// not read: an address goes in Not looked up yet, and the event keeps the lookup and point
    /// of one it already held.</summary>
    public static Result ApplyPlace(KnowledgeEvent e, PlaceDto? place)
    {
        if (place is null) return e.SetPlace(null);

        if (place.Address is not { } parts) return Placed(address: null);

        var addressed = AddressOf(parts);
        return addressed switch
        {
            Ok<Address>(var madeAddress) => Placed(madeAddress),
            Failure failure => failure,
        };

        Result Placed(Address? address)
        {
            var made = Place.Create(place.Venue, place.IsOnline, address, address is null ? null : AddressLookup.NotLookedUpYet, point: null);
            return made switch
            {
                Ok<Place>(var placed) => e.SetPlace(placed),
                Failure failure => failure,
            };
        }
    }

    /// <summary>An address as the editor sends its four parts.</summary>
    public static Result<Address> AddressOf(AddressDto parts) => Address.Create(parts.Street, parts.Postcode, parts.Town, parts.Country);

    /// <summary>Sets the cost, or clears it with null.</summary>
    public static Result ApplyCost(KnowledgeEvent e, CostDto? cost)
    {
        if (cost is null) return e.SetCost(null);

        var made = Cost.Create(cost.Amount, cost.Currency);
        return made switch
        {
            Ok<Cost>(var priced) => e.SetCost(priced),
            Failure failure => failure,
        };
    }

    /// <summary>Replaces the key dates; refused whole for the first one a rule refuses.</summary>
    public static Result ApplyKeyDates(KnowledgeEvent e, IReadOnlyList<KeyDateDto> keyDates)
    {
        ArgumentNullException.ThrowIfNull(keyDates);

        var made = new List<KeyDate>(keyDates.Count);
        foreach (var keyDate in keyDates)
        {
            var one = KeyDate.Create(keyDate.Date, keyDate.Label);
            Error? refused = one switch
            {
                Ok<KeyDate>(var madeOne) => Added(madeOne),
                Failure { Error: var error } => error,
            };
            if (refused is { } failed) return failed;
        }

        return e.SetKeyDates(made);

        // Null when the date was made, so the loop goes on.
        Error? Added(KeyDate madeOne)
        {
            made.Add(madeOne);
            return null;
        }
    }

    /// <summary>A Brain note's path as an event stores it (<see cref="NoteLink.BrainPath"/>).
    /// Null for a blank one.</summary>
    public static string? NotePath(string? path) => NoteLink.BrainPath(path);

    /// <summary>The link to the Brain note at <paramref name="path"/>, titled as the Brain has
    /// it, else as given, else by its file name.</summary>
    public static async Task<NoteLink> BrainLinkAsync(IEventBrainNotes brain, string path, string? title, CancellationToken cancellationToken)
    {
        var found = await brain.ResolveAsync([path], cancellationToken).ConfigureAwait(false);
        var named = found.TryGetValue(path, out var note) && note.Title.Length > 0
            ? note.Title
            : string.IsNullOrWhiteSpace(title) ? Path.GetFileNameWithoutExtension(path) : title;

        return NoteLink.Create(NoteLinkKind.Brain, path, named);
    }

    /// <summary>The address a save of the event's place sends: one Not looked up yet — new,
    /// changed, or still waiting on an answer. A Placed or not-found address that did not change
    /// sends nothing (local ADR 0101 §10).</summary>
    public static Address? LookupDue(KnowledgeEvent e) =>
        e.Place is { Lookup: AddressLookup.NotLookedUpYet, Address: { } address } ? address : null;
}
