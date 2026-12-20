namespace Backlog.Modules.Sync.Abstractions.DataTransferObjects.KnowledgeEvents;

// The wire's copies of the Events enums a knowledge event document carries (local ADR 0085 §11).
// Each member travels as its kebab-case name — "going", "event-page", "not-bought" — so a member
// is never renamed and the set is Events' own: Events' adapters map one to the other member by
// member, and a member added on either side fails their build until it is mapped.

/// <summary>Where a knowledge event stands, as the document says it
/// (<c>.devbook/domain/events/domain.md#knowledge-event-state</c>).</summary>
public enum KnowledgeEventState
{
    /// <summary>Found, from a watched page, a colleague or a link.</summary>
    Spotted,

    /// <summary>The person weighs what they would learn and what it costs.</summary>
    Considering,

    /// <summary>Decided.</summary>
    Going,

    /// <summary>The person was there.</summary>
    Attended,

    /// <summary>The takeaways are written up. Final.</summary>
    Harvested,

    /// <summary>Decided against, or called off, with a reason. Final.</summary>
    Skipped
}

/// <summary>Whether the person holds what the event needs to get in
/// (<c>.devbook/domain/events/domain.md#ticket-state</c>).</summary>
public enum TicketState
{
    /// <summary>The event needs a ticket the person does not have yet.</summary>
    NotBought,

    /// <summary>The person holds a ticket or a registration.</summary>
    Bought,

    /// <summary>The event is free and open, or needs no registration.</summary>
    NotNeeded
}

/// <summary>Where a knowledge event's dates came from
/// (<c>.devbook/domain/events/domain.md#date-source</c>).</summary>
public enum DateSource
{
    /// <summary>The person entered them.</summary>
    Typed,

    /// <summary>The capture read them from the edition's page.</summary>
    EventPage
}

/// <summary>What geocoding answered for a place's address
/// (<c>.devbook/domain/events/domain.md#address-lookup</c>).</summary>
public enum AddressLookup
{
    /// <summary>The geocoder found the address; the place holds its map point.</summary>
    Placed,

    /// <summary>The geocoder looked it up and found no usable match.</summary>
    NotFound,

    /// <summary>No answer came back yet.</summary>
    NotLookedUpYet
}

/// <summary>Why an event points at a task (<c>.devbook/domain/events/domain.md#task-purpose</c>).</summary>
public enum TaskPurpose
{
    /// <summary>A task filed from the event, such as booking a hotel.</summary>
    Prep,

    /// <summary>The task the Harvest Task Policy filed.</summary>
    Harvest,

    /// <summary>An existing task the person linked.</summary>
    Linked
}

/// <summary>Which kind of note a note link names (<c>.devbook/domain/events/domain.md#note-link</c>).</summary>
public enum NoteLinkKind
{
    /// <summary>A Brain knowledge note, named by its path from the Brain's root.</summary>
    Brain,

    /// <summary>A Talk note, an Inbox note named by its id.</summary>
    Talk
}
