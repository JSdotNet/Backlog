using Own = Backlog.Modules.Events.Abstractions;
using OwnDto = Backlog.Modules.Events.Abstractions.DataTransferObjects;
using Wire = Backlog.Modules.Sync.Abstractions.DataTransferObjects.KnowledgeEvents;

namespace Backlog.Modules.Events.Adapters.Sync;

/// <summary>
/// Events' replica shapes to and from the exchange's wire copies (local ADR 0078 §1), field for
/// field and enum member for member. Every enum is mapped by a switch with no default arm, so a
/// member added to either side fails the build (CS8509) until it is given its wire token.
/// <para>
/// A document read off the wire can hold a null where a list element belongs
/// (<c>"keyDates":[null]</c>); it is passed through as null, never dereferenced, so Events' own
/// rule refuses the copy as unreadable and the exchange skips it and moves its cursor on.
/// Internal: Events' tests and Sync's exchange tests see it through <c>InternalsVisibleTo</c>.
/// </para>
/// </summary>
internal static class KnowledgeEventWireMap
{
    public static Wire.KnowledgeEventReplicaDto ToWire(OwnDto.KnowledgeEventReplicaDto copy)
    {
        ArgumentNullException.ThrowIfNull(copy);

        return new(
            copy.Id,
            copy.Title,
            ToWire(copy.State),
            ToWire(copy.Start),
            ToWire(copy.End),
            copy.DateSource is { } source ? ToWire(source) : null,
            copy.Venue,
            copy.Online,
            copy.Link,
            [.. copy.KeyDates.Select(date => new Wire.EventKeyDateReplicaDto(date.Date, date.Label))],
            copy.WhatToLearn,
            copy.SeriesId,
            [.. copy.Notes.Select(note => new Wire.EventNoteLinkReplicaDto(ToWire(note.Kind), note.Reference, note.Title))],
            copy.SkipReason,
            copy.Ticket is { } ticket ? ToWire(ticket) : null,
            copy.Cost is { } cost ? new Wire.EventCostReplicaDto(cost.Amount, cost.Currency) : null,
            [.. copy.Tasks.Select(task => new Wire.EventTaskLinkReplicaDto(task.TaskId, ToWire(task.Purpose)))],
            copy.Verdict,
            copy.UpdatedAt,
            copy.Removed,
            copy.Address is { } address ? new Wire.EventAddressReplicaDto(address.Street, address.Postcode, address.Town, address.Country) : null,
            copy.Lookup is { } lookup ? ToWire(lookup) : null,
            copy.Point is { } point ? new Wire.EventMapPointReplicaDto(point.Latitude, point.Longitude) : null);
    }

    public static OwnDto.KnowledgeEventReplicaDto ToEvents(Wire.KnowledgeEventReplicaDto copy)
    {
        ArgumentNullException.ThrowIfNull(copy);

        return new(
            copy.Id,
            copy.Title,
            ToEvents(copy.State),
            ToEvents(copy.Start),
            ToEvents(copy.End),
            copy.DateSource is { } source ? ToEvents(source) : null,
            copy.Venue,
            copy.Online,
            copy.Link,
            [.. copy.KeyDates.Select(date => date is null ? null! : new OwnDto.EventKeyDateReplicaDto(date.Date, date.Label))],
            copy.WhatToLearn,
            copy.SeriesId,
            [.. copy.Notes.Select(note => note is null ? null! : new OwnDto.EventNoteLinkReplicaDto(ToEvents(note.Kind), note.Reference, note.Title))],
            copy.SkipReason,
            copy.Ticket is { } ticket ? ToEvents(ticket) : null,
            copy.Cost is { } cost ? new OwnDto.EventCostReplicaDto(cost.Amount, cost.Currency) : null,
            [.. copy.Tasks.Select(task => task is null ? null! : new OwnDto.EventTaskLinkReplicaDto(task.TaskId, ToEvents(task.Purpose)))],
            copy.Verdict,
            copy.UpdatedAt,
            copy.Removed,
            copy.Address is { } address ? new OwnDto.EventAddressReplicaDto(address.Street, address.Postcode, address.Town, address.Country) : null,
            copy.Lookup is { } lookup ? ToEvents(lookup) : null,
            copy.Point is { } point ? new OwnDto.EventMapPointReplicaDto(point.Latitude, point.Longitude) : null);
    }

    public static Wire.EventSeriesReplicaDto ToWire(OwnDto.EventSeriesReplicaDto copy)
    {
        ArgumentNullException.ThrowIfNull(copy);
        return new(copy.Id, copy.Name, copy.Organiser, copy.Link, copy.UpdatedAt);
    }

    public static OwnDto.EventSeriesReplicaDto ToEvents(Wire.EventSeriesReplicaDto copy)
    {
        ArgumentNullException.ThrowIfNull(copy);
        return new(copy.Id, copy.Name, copy.Organiser, copy.Link, copy.UpdatedAt);
    }

    public static OwnDto.EventAttachmentRequestDto ToEvents(Wire.EventAttachmentRequestDto request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return new(request.RequestId, request.EventId, request.NoteId, request.NoteTitle);
    }

    private static Wire.EventDateReplicaDto? ToWire(OwnDto.EventDateReplicaDto? date) =>
        date is null ? null : new(date.Date, date.Time, date.UtcOffset);

    private static OwnDto.EventDateReplicaDto? ToEvents(Wire.EventDateReplicaDto? date) =>
        date is null ? null : new(date.Date, date.Time, date.UtcOffset);

    private static Wire.KnowledgeEventState ToWire(Own.KnowledgeEventState state) => state switch
    {
        Own.KnowledgeEventState.Spotted => Wire.KnowledgeEventState.Spotted,
        Own.KnowledgeEventState.Considering => Wire.KnowledgeEventState.Considering,
        Own.KnowledgeEventState.Going => Wire.KnowledgeEventState.Going,
        Own.KnowledgeEventState.Attended => Wire.KnowledgeEventState.Attended,
        Own.KnowledgeEventState.Harvested => Wire.KnowledgeEventState.Harvested,
        Own.KnowledgeEventState.Skipped => Wire.KnowledgeEventState.Skipped,
    };

    private static Own.KnowledgeEventState ToEvents(Wire.KnowledgeEventState state) => state switch
    {
        Wire.KnowledgeEventState.Spotted => Own.KnowledgeEventState.Spotted,
        Wire.KnowledgeEventState.Considering => Own.KnowledgeEventState.Considering,
        Wire.KnowledgeEventState.Going => Own.KnowledgeEventState.Going,
        Wire.KnowledgeEventState.Attended => Own.KnowledgeEventState.Attended,
        Wire.KnowledgeEventState.Harvested => Own.KnowledgeEventState.Harvested,
        Wire.KnowledgeEventState.Skipped => Own.KnowledgeEventState.Skipped,
    };

    private static Wire.TicketState ToWire(Own.TicketState ticket) => ticket switch
    {
        Own.TicketState.NotBought => Wire.TicketState.NotBought,
        Own.TicketState.Bought => Wire.TicketState.Bought,
        Own.TicketState.NotNeeded => Wire.TicketState.NotNeeded,
    };

    private static Own.TicketState ToEvents(Wire.TicketState ticket) => ticket switch
    {
        Wire.TicketState.NotBought => Own.TicketState.NotBought,
        Wire.TicketState.Bought => Own.TicketState.Bought,
        Wire.TicketState.NotNeeded => Own.TicketState.NotNeeded,
    };

    private static Wire.DateSource ToWire(Own.DateSource source) => source switch
    {
        Own.DateSource.Typed => Wire.DateSource.Typed,
        Own.DateSource.EventPage => Wire.DateSource.EventPage,
    };

    private static Own.DateSource ToEvents(Wire.DateSource source) => source switch
    {
        Wire.DateSource.Typed => Own.DateSource.Typed,
        Wire.DateSource.EventPage => Own.DateSource.EventPage,
    };

    private static Wire.AddressLookup ToWire(Own.AddressLookup lookup) => lookup switch
    {
        Own.AddressLookup.Placed => Wire.AddressLookup.Placed,
        Own.AddressLookup.NotFound => Wire.AddressLookup.NotFound,
        Own.AddressLookup.NotLookedUpYet => Wire.AddressLookup.NotLookedUpYet,
    };

    private static Own.AddressLookup ToEvents(Wire.AddressLookup lookup) => lookup switch
    {
        Wire.AddressLookup.Placed => Own.AddressLookup.Placed,
        Wire.AddressLookup.NotFound => Own.AddressLookup.NotFound,
        Wire.AddressLookup.NotLookedUpYet => Own.AddressLookup.NotLookedUpYet,
    };

    private static Wire.TaskPurpose ToWire(Own.TaskPurpose purpose) => purpose switch
    {
        Own.TaskPurpose.Prep => Wire.TaskPurpose.Prep,
        Own.TaskPurpose.Harvest => Wire.TaskPurpose.Harvest,
        Own.TaskPurpose.Linked => Wire.TaskPurpose.Linked,
    };

    private static Own.TaskPurpose ToEvents(Wire.TaskPurpose purpose) => purpose switch
    {
        Wire.TaskPurpose.Prep => Own.TaskPurpose.Prep,
        Wire.TaskPurpose.Harvest => Own.TaskPurpose.Harvest,
        Wire.TaskPurpose.Linked => Own.TaskPurpose.Linked,
    };

    private static Wire.NoteLinkKind ToWire(Own.NoteLinkKind kind) => kind switch
    {
        Own.NoteLinkKind.Brain => Wire.NoteLinkKind.Brain,
        Own.NoteLinkKind.Talk => Wire.NoteLinkKind.Talk,
    };

    private static Own.NoteLinkKind ToEvents(Wire.NoteLinkKind kind) => kind switch
    {
        Wire.NoteLinkKind.Brain => Own.NoteLinkKind.Brain,
        Wire.NoteLinkKind.Talk => Own.NoteLinkKind.Talk,
    };
}
