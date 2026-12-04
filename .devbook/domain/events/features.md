# Features

```meta
type: features
```

> What Events lets the person do, in the context's own language. What each feature
> guarantees is in [`requirements.md`](requirements.md). The Events pane, prep tasks,
> the To Event route, the Calendar's events layer, the harvest task and Events on the
> phone are built. Every feature
> sits behind the [Events area](context.md#events-area) flag.

## Events pane

```meta
type: feature
feature-flag: .devbook/domain/events/context.md#events-area
related: [.devbook/domain/events/requirements.md#events-pane, .devbook/domain/events/domain.md#knowledge-event, .devbook/domain/events/requirements.md#requirement-an-open-pane-shows-a-change-made-elsewhere, .devbook/arc42/08-crosscutting-concepts.md#change-notices]
```

The desktop's place to keep track of knowledge events: add one, decide on it, and
link what it produced. The pane's left column holds the [Events map](#events-map)
above a list of the events by date, and picking an event opens it in the editor.

The list keeps [Upcoming, then Past, by date](requirements.md#requirement-the-pane-lists-events-by-date-upcoming-then-past),
whatever an event's state: a Skipped one keeps its date, and one marked Attended
before its last day is still Upcoming. Each row's mark
shows the state's tone, and an upcoming event on the map also shows its
[Map number](domain.md#map-number).

[An event added or changed elsewhere shows in an open pane](requirements.md#requirement-an-open-pane-shows-a-change-made-elsewhere),
in the main window and in a popped-out one: over MCP, through the To Event route, or
in another window.

### Adding an event

```meta
type: sub-feature
```

The person [adds an event by its title alone](requirements.md#requirement-an-event-needs-only-a-title), and
fills in the rest when they know it. Dates typed here carry the date source Typed. Beside
the dates the pane shows where they came from, Typed or Event page, because a listing
and the event's own page can disagree.

### Events map

```meta
type: sub-feature
related: [.devbook/domain/events/domain.md#map-point, .devbook/domain/events/domain.md#address, .devbook/domain/events/requirements.md#requirement-upcoming-events-on-the-map-are-numbered-in-date-order, .devbook/arc42/adr/0061-the-events-map-uses-online-tiles-and-geocodes-an-address-on-save.md]
```

```mermaid
flowchart LR
    Save["The person saves a new or changed address"] --> Look["Geocode it once"]
    Look -->|found| Point["Store the map point on the event"]
    Look -->|not found| None["Store no point: Address not found"]
    Look -->|offline, no key or failed| Later["Store no point: Not looked up yet"]
    Later -->|next save or Look up now| Look
    None -->|Look up now| Look
    Point --> Draw["The map draws a pin from the stored point"]
```

A map of where the events are, above the list. The map reads the
[Map Point](domain.md#map-point) stored on each event. It uses online map tiles,
so it needs a connection, and [says so when offline](requirements.md#requirement-the-map-says-when-it-is-offline). Sending the address and the
map's view to third parties is [the online map decision](../../arc42/adr/0061-the-events-map-uses-online-tiles-and-geocodes-an-address-on-save.md).

**Pins.** Each event with a point and a state other than Skipped has a pin. An
upcoming event's pin carries its [Map number](domain.md#map-number), the same as
its row, so the numbers follow the dates. A past event's pin is grey and
unnumbered. A numbered event out of view [shows on the map's edge](requirements.md#requirement-a-numbered-event-out-of-view-shows-on-the-maps-edge).

**Picking.** [Picking a pin or a row selects the event in both](requirements.md#requirement-picking-a-pin-or-a-row-selects-the-event-in-both).
The legend names the tones in words: Going, Spotted or considering, Past.

**Not on the map.** A row says why its event has no pin: *Online*, *No venue
yet* for an event with no address, *Address not found*, or *Address not looked
up yet*. Not found means the
geocoder looked and found nothing; not looked up yet means it was never asked,
because the app was offline, had no map key, or the call failed. The editor's
venue field says the same, or gives the event's number when it is on the map,
and offers *Look up now* for an address not looked up yet or not found. Nothing retries in the
background: the next save, *Look up now*, or the person first saving the map key
looks it up.

The person can hide the map and resize it against the list. Whether it shows,
its height and its zoom last for the session only.

### Add an event over MCP

```meta
type: sub-feature
depends-on: [.devbook/domain/events/features.md#adding-an-event]
related: [.devbook/arc42/adr/0012-backlog-is-an-mcp-server-inside-the-desktop-app.md, .devbook/domain/events/requirements.md#requirement-an-assistant-adds-an-event-in-one-write, .devbook/domain/events/requirements.md#requirement-the-mcp-tool-is-withdrawn-while-the-area-is-off, .devbook/domain/inbox/features.md#work-the-queue-over-mcp]
tests: [unit:dotnet:Backlog.Modules.Events.Adapters.UnitTests.Mcp.EventToolsTests, integration:dotnet:Backlog.Modules.Events.UnitTests.EventsPaneAddTests, integration:dotnet:Backlog.HostComposition.UnitTests.McpServerCompositionTests.An_event_added_over_mcp_reaches_an_events_pane_open_in_another_scope]
```

Let an assistant add an event it hears of, such as a conference named in a mail,
without opening the pane. The app's MCP server carries one Events tool,
`add_knowledge_event`, behind the [Events area](context.md#events-area) flag. It
does what [Adding an event](#adding-an-event) does, [in one write](requirements.md#requirement-an-assistant-adds-an-event-in-one-write).

Only the title is required. The call may also name the series, the start and end
in ISO 8601, online or a venue, the link, what to learn, the ticket state and the
cost. A series name joins the series of that name, whatever its case, and an unknown
name starts one. The tool answers the new event's id, title, state, series and dates.
Calling it twice adds two events.

A rule the pane would refuse is refused with its code, and nothing is written: no
event and no series. So is a name two series share, a date that is not ISO 8601,
and an unknown ticket word. A time with no offset takes this desktop's offset for
that day, as the pane does.

### Deciding on an event

```meta
type: sub-feature
related: [.devbook/domain/events/domain.md#knowledge-event-state]
```

The person moves an event forward as they decide: Considering, Going, Attended,
Harvested. A move may skip states, so a dotNET Friday afternoon goes from Spotted
straight to Going. A Spotted, Considering or Going event can be Skipped, and the
pane asks why. A Going one is Skipped when it is called off or the person gives up
the ticket.

While deciding, the person records what they want to learn, the key dates, the
ticket state and the cost. They also record the place: online, or a venue name
and its address, which puts the event on the [Events map](#events-map). A cost needs its currency: emptying the currency of a saved
cost keeps the cost as it was, and the field says a currency is needed.

### Removing an event

```meta
type: sub-feature
related: [.devbook/domain/events/requirements.md#requirement-an-event-added-by-mistake-can-be-removed, .devbook/domain/events/domain.invariants.md#invariant-only-an-event-with-no-harvest-task-is-removed]
```

The person removes an event added by mistake, such as a second copy of an item
routed To Event twice, once they confirm. The pane offers no remove for an event
with a harvest task, because its harvest is worth keeping. A Going one that was
called off is Skipped instead.

[Removing takes nothing with it](requirements.md#requirement-an-event-added-by-mistake-can-be-removed), and
the series stays too. A removed event cannot be brought back
in the first version.

### Event series

```meta
type: sub-feature
related: [.devbook/domain/events/domain.md#event-series]
```

The person names the series an event belongs to, or starts a new one with its
name, organiser and link. An event opened in the pane lists the series' other
editions.

### Linking notes

```meta
type: sub-feature
related: [.devbook/domain/events/domain.md#note-link, .devbook/domain/brain/domain.md#knowledge-note]
```

The person links Brain notes holding the takeaways, and Talk notes taken on the
phone. Each link opens its note: a Brain note in the Devbook on the Brain side, a
Talk note in the Inbox, in the list it is filed in. A host with no Inbox shows a Talk note without the jump. A Talk note
is linked from the Inbox only until the event is harvested, which files it into the
Brain ([Harvest task](#harvest-task)). The note picker narrows its
list to the notes whose title or path holds what is typed. A Brain path names one
note whatever its case, and with or without `./`, so a note is never linked twice. A
Brain note no longer at its path shows as missing, and the person can link it again.
A wrong link can be removed. Once the event is Attended, the person writes the
verdict.

## To Event route

```meta
type: feature
feature-flag: .devbook/domain/events/context.md#events-area
related: [.devbook/domain/events/requirements.md#to-event-route, .devbook/domain/inbox/features.md#route-to-event, .devbook/domain/capture/features.md#event-page-monitor]
tests: [unit:dotnet:Backlog.Modules.Events.UnitTests.SpotKnowledgeEventTests, unit:dotnet:Backlog.Modules.Events.UnitTests.EventsModuleRegistrationTests.The_published_contract_resolves_over_the_hosts_repositories]
```

Discovery runs through the Inbox. A capture source in Capture reads the event
pages it watches and brings each new edition into the Inbox as an item. In triage
the person routes it **To Event**, and Events makes it a Spotted knowledge event.

The event takes the item's title and link, and the dates and place the capture
found, as [the requirements](requirements.md#to-event-route) say. A found date a rule would refuse
never refuses the route: an end before the start is dropped, and a time with no offset
keeps its day.

Events takes the route through `IKnowledgeEvents`, its published contract in
`Backlog.Modules.Events.Abstractions`.

The route is the Inbox's [Route to Event](../inbox/features.md#route-to-event),
which also picks the event's Series. The watched pages are Capture's
[event page monitor](../capture/features.md#event-page-monitor). Undoing the route
leaves the event it made, and the person [removes it](#removing-an-event) in the pane.

## Prep tasks

```meta
type: feature
feature-flag: .devbook/domain/events/context.md#events-area
related: [.devbook/domain/events/requirements.md#prep-tasks, .devbook/domain/events/domain.md#event-task-link, .devbook/domain/brain/features.md#brain-scope]
```

From an event the person files the work going takes: book the hotel, ask about the
training budget, pick the talks. A prep task is filed with no repository, so it
lands under the [Brain scope](../brain/features.md#brain-scope), and the event links
it by id. The person can also link a task that already exists.

[The event lists its tasks](requirements.md#requirement-the-event-lists-its-tasks-with-their-status), and
[the task shows nothing of the event](requirements.md#requirement-a-task-does-not-show-its-event).

## Harvest task

```meta
type: feature
feature-flag: .devbook/domain/events/context.md#events-area
related: [.devbook/domain/events/requirements.md#harvest-task, .devbook/domain/events/domain.md#harvest-task-policy, .devbook/domain/events/context.md#desktop-clock, .devbook/arc42/adr/0073-the-bounded-contexts-are-redrawn.md, .devbook/domain/brain/domain.md#knowledge-note]
```

The day after a Going event ends, a task `Harvest <event title>` appears under the
Brain scope, linked to the event. It reminds the person to write up the takeaways.
Marking the event Harvested completes the task. No notification is raised: the
task is the reminder.

Marking the event Harvested also
[files its Talk notes into the Brain](requirements.md#requirement-harvested-files-the-talk-notes-into-the-brain)
(local ADR 0073 §8). When `tend-brain` later files a note away, its link shows as missing,
as any moved Brain note does.

The [Harvest Task Policy](domain.md#harvest-task-policy) does the work. An event the
person marked Attended before its end day passed gets no harvest task in the first
version.

## Events on the Calendar

```meta
type: feature
feature-flag: .devbook/domain/events/context.md#events-area
related: [.devbook/domain/events/requirements.md#events-on-the-calendar, .devbook/domain/calendar/features.md#calendar-view, .devbook/domain/calendar/domain.md#calendar-layer, .devbook/arc42/adr/0055-calendar-is-a-surface-of-its-own-that-reads-layers.md]
```

The Calendar shows the decided events beside the tasks and plans, under a
**Show events** choice beside **Show plans**. Each event spans its days: filled
while Going or later, outlined while Considering. Its key dates mark their own day.
Spotted and Skipped events stay off it, so nothing reaches the Calendar unasked.

The events are the Calendar's Events [layer](../calendar/domain.md#calendar-layer),
read from Events' read contract through a port the Calendar owns (local ADR 0055).
The layer changes no event: an event is not dragged to another day there.

## Events on the phone

```meta
type: feature
feature-flag: .devbook/domain/events/context.md#events-area
related: [.devbook/domain/events/requirements.md#events-on-the-phone, .devbook/arc42/adr/0026-the-brain-is-a-personal-devbook-outside-any-repository.md]
```

An **Events** tab appears once the phone holds an event, and leaves again when a
desktop turns the [Events area](context.md#events-area) off. A person still on the
Events list, or following a link to an event, then reads that Events are off. It lists the upcoming
events, soonest first, then the undated ones. Skipped and removed events, and those
whose last day has passed, stay off the list.

At the venue the person opens the event on the phone: its state, series, dates,
place, link, key dates, what they wanted to learn, and its notes. A Talk note the phone holds opens from the event. A Brain note
link reads as its title only, because the phone cannot see the Brain.

### Attach a Talk note

```meta
type: sub-feature
related: [.devbook/domain/capture/features.md#talk-note, .devbook/domain/events/domain.md#attachment-request, .devbook/domain/events/requirements.md#requirement-a-talk-note-is-attached-through-a-desktop]
```

From an event's page on the phone, the person picks one of the phone's
[Talk notes](../capture/features.md#talk-note) or meetings and attaches it to that
event. The page offers, newest first, the notes and meetings the phone holds that
the event does not list yet. A note whose request waits or was sent is not offered
again, and a refused one is. A skipped event offers nothing to attach, because
nobody takes notes at an event they skipped. The note's own page has no picker.

The phone sends an [Attachment Request](domain.md#attachment-request), and the note
itself does not change. Until a desktop applies it, the event's page says whether
its request is waiting to send, sent, not sent with the reason and a retry, or
refused with the reason. A note attached to two events shows each request on its
own event, and a sent request's line is still there when the person comes back to
the event. Once a desktop applies it, the event lists the note. The note reads
"Attached to" with each event that lists it, and where a request still on the
phone stands.
