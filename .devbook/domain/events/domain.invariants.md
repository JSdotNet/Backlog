# Invariants

```meta
type: invariants
```

What each aggregate and domain service on [`domain.md`](domain.md) enforces, one chapter each,
with the unit tests that prove it. Every invariant but "A request never changes" is a named
rule in code (local ADR 0079). Its `rule:` is the rule's id, which for a rule that refuses is
the code of the error it refuses with. The `[ProofFact]` that proves it comes first in
`tests:`.

## Knowledge Event

```meta
type: invariants
related: [.devbook/domain/events/domain.md#knowledge-event]
```

> The rules a knowledge event holds its fields, its lifecycle and its links to,
> including those of the value objects it owns.

### Invariant: A knowledge event has a title

```meta
type: invariant
rule: events.knowledge-event.has-a-title
tests: [unit:dotnet:Backlog.Modules.Events.UnitTests.Rules.KnowledgeEventRuleProofs.Renaming_to_a_blank_title_is_refused_and_keeps_the_title, unit:dotnet:Backlog.Modules.Events.UnitTests.KnowledgeEventInvariantTests.A_knowledge_event_without_a_title_is_refused, unit:dotnet:Backlog.Modules.Events.UnitTests.KnowledgeEventInvariantTests.Renaming_to_a_blank_title_is_refused_and_keeps_the_title, unit:dotnet:Backlog.Modules.Events.UnitTests.KnowledgeEventInvariantTests.A_title_alone_makes_a_spotted_event_with_every_other_field_empty, unit:dotnet:Backlog.Modules.Events.UnitTests.Rules.EventCommandRuleProofs.An_event_is_not_added_without_a_title, unit:dotnet:Backlog.Modules.Events.UnitTests.Rules.EventCommandRuleProofs.An_event_is_not_renamed_to_nothing, unit:dotnet:Backlog.Modules.Events.UnitTests.Rules.EventCommandRuleProofs.An_event_is_not_spotted_without_a_title, unit:dotnet:Backlog.Modules.Events.UnitTests.Rules.EventCommandRuleProofs.An_event_with_every_field_is_not_added_without_a_title]
```

A knowledge event has a title that is not empty, kept trimmed (`events.knowledge-event.has-a-title`).

Enforced at: `KnowledgeEventFieldRules.HasATitle`, in `Create()` and `Rename()` (`events.knowledge-event.has-a-title`); the validation step of the handler pipeline asks it before the handler of `AddKnowledgeEvent`, `AddDetailedKnowledgeEvent`, `SpotKnowledgeEvent` and `RenameKnowledgeEvent` runs

### Invariant: The end is not before the start

```meta
type: invariant
rule: events.knowledge-event.end-not-before-start
tests: [unit:dotnet:Backlog.Modules.Events.UnitTests.Rules.KnowledgeEventRuleProofs.An_end_before_the_start_is_refused_and_the_dates_stay_empty, unit:dotnet:Backlog.Modules.Events.UnitTests.KnowledgeEventInvariantTests.An_end_before_the_start_is_refused, unit:dotnet:Backlog.Modules.Events.UnitTests.KnowledgeEventInvariantTests.An_end_on_the_start_day_is_accepted_whatever_the_times, unit:dotnet:Backlog.Modules.Events.UnitTests.KnowledgeEventInvariantTests.An_end_without_a_start_is_refused, unit:dotnet:Backlog.Modules.Events.UnitTests.KnowledgeEventInvariantTests.A_start_without_an_end_is_accepted_and_lasts_its_start_day, unit:dotnet:Backlog.Modules.Events.UnitTests.Rules.EventCommandRuleProofs.Dates_typed_with_an_end_before_the_start_are_refused, unit:dotnet:Backlog.Modules.Events.UnitTests.Rules.EventCommandRuleProofs.An_event_is_not_added_with_an_end_before_its_start]
```

An event's end date is on or after its start date, and an end needs a start (`events.knowledge-event.end-not-before-start`).
The days are compared, not the times: an end on the start day is in order whatever its time.

Enforced at: `KnowledgeEventFieldRules.EndNotBeforeStart`, in `SetDates()` (`events.knowledge-event.end-not-before-start`); the validation step of the handler pipeline asks it before the handler of `SetEventDates` and `AddDetailedKnowledgeEvent` runs

### Invariant: Dates name their source

```meta
type: invariant
rule: events.knowledge-event.dates-name-their-source
tests: [unit:dotnet:Backlog.Modules.Events.UnitTests.Rules.KnowledgeEventRuleProofs.A_start_without_a_date_source_is_refused, unit:dotnet:Backlog.Modules.Events.UnitTests.KnowledgeEventInvariantTests.A_start_without_a_date_source_is_refused, unit:dotnet:Backlog.Modules.Events.UnitTests.KnowledgeEventInvariantTests.A_date_source_without_dates_is_refused, unit:dotnet:Backlog.Modules.Events.UnitTests.KnowledgeEventInvariantTests.No_dates_and_no_source_clears_the_dates]
```

An event with a start carries a date source, and one with no dates carries none (`events.knowledge-event.dates-name-their-source`).
Setting no dates and no source clears them.

Enforced at: `KnowledgeEventRules.DatesNameTheirSource`, in `SetDates()` (`events.knowledge-event.dates-name-their-source`)

### Invariant: The state moves only forward

```meta
type: invariant
rule: events.knowledge-event.state-moves-only-forward
tests: [unit:dotnet:Backlog.Modules.Events.UnitTests.Rules.KnowledgeEventRuleProofs.A_going_event_cannot_move_back_to_spotted, unit:dotnet:Backlog.Modules.Events.UnitTests.KnowledgeEventInvariantTests.Every_forward_move_is_accepted_skips_included, unit:dotnet:Backlog.Modules.Events.UnitTests.KnowledgeEventInvariantTests.A_backward_or_same_state_move_is_refused, unit:dotnet:Backlog.Modules.Events.UnitTests.KnowledgeEventInvariantTests.Skipped_is_reached_only_by_skipping_never_by_a_move]
```

An event moves only to a state later than its own on the path Spotted, Considering, Going, Attended, Harvested, and may skip states on the way (`events.knowledge-event.state-moves-only-forward`).
No backward move exists in the first version.
Skipped is not on that path, so a move to it is refused the same way. Skipping with a reason is the only way in.

Enforced at: `KnowledgeEventRules.StateMovesOnlyForward`, in `MoveTo()` (`events.knowledge-event.state-moves-only-forward`)

### Invariant: An event is skipped only before it is attended

```meta
type: invariant
rule: events.knowledge-event.skipped-only-before-attended
tests: [unit:dotnet:Backlog.Modules.Events.UnitTests.Rules.KnowledgeEventRuleProofs.An_attended_event_cannot_be_skipped, unit:dotnet:Backlog.Modules.Events.UnitTests.KnowledgeEventInvariantTests.A_spotted_considering_or_going_event_is_skipped, unit:dotnet:Backlog.Modules.Events.UnitTests.KnowledgeEventInvariantTests.An_attended_event_cannot_be_skipped]
```

An event moves to Skipped only from Spotted, Considering or Going (`events.knowledge-event.skipped-only-before-attended`).
An Attended event happened, so it is not skipped.

Enforced at: `KnowledgeEventRules.SkippedOnlyBeforeAttended`, in `Skip()` (`events.knowledge-event.skipped-only-before-attended`)

### Invariant: A skipped event has a reason

```meta
type: invariant
rule: events.knowledge-event.skipped-has-a-reason
tests: [unit:dotnet:Backlog.Modules.Events.UnitTests.Rules.KnowledgeEventRuleProofs.Skipping_without_a_reason_is_refused_and_leaves_the_state, unit:dotnet:Backlog.Modules.Events.UnitTests.KnowledgeEventInvariantTests.Skipping_without_a_reason_is_refused_and_leaves_the_state, unit:dotnet:Backlog.Modules.Events.UnitTests.KnowledgeEventInvariantTests.A_skipped_event_keeps_its_reason]
```

A Skipped event carries a skip reason that is not empty, kept trimmed (`events.knowledge-event.skipped-has-a-reason`). A refused skip leaves the event as it was.

Enforced at: `KnowledgeEventRules.SkippedHasAReason`, in `Skip()` (`events.knowledge-event.skipped-has-a-reason`)

### Invariant: Harvested and Skipped are final

```meta
type: invariant
rule: events.knowledge-event.harvested-and-skipped-are-final
tests: [unit:dotnet:Backlog.Modules.Events.UnitTests.Rules.KnowledgeEventRuleProofs.A_skipped_event_is_refused_as_final_and_not_skipped_again, unit:dotnet:Backlog.Modules.Events.UnitTests.KnowledgeEventInvariantTests.A_harvested_or_skipped_event_moves_to_no_other_state, unit:dotnet:Backlog.Modules.Events.UnitTests.KnowledgeEventInvariantTests.A_harvested_or_skipped_event_is_not_skipped_again]
```

A Harvested or Skipped event moves to no other state (`events.knowledge-event.harvested-and-skipped-are-final`).
This refusal comes before every other: a final event is refused as final, never as a backward move or as one that cannot be skipped.

Enforced at: `KnowledgeEventRules.HarvestedAndSkippedAreFinal`, in `MoveTo()` and `Skip()`, before every other rule there (`events.knowledge-event.harvested-and-skipped-are-final`)

### Invariant: Only an event with no harvest task is removed

```meta
type: invariant
rule: events.knowledge-event.removed-only-without-harvest-task
tests: [unit:dotnet:Backlog.Modules.Events.UnitTests.Rules.KnowledgeEventRuleProofs.An_event_with_a_harvest_task_cannot_be_removed, unit:dotnet:Backlog.Modules.Events.UnitTests.KnowledgeEventInvariantTests.An_event_without_a_harvest_task_is_removed_from_any_state, unit:dotnet:Backlog.Modules.Events.UnitTests.KnowledgeEventInvariantTests.An_event_with_a_harvest_task_cannot_be_removed, unit:dotnet:Backlog.Modules.Events.UnitTests.KnowledgeEventInvariantTests.Removing_a_removed_event_changes_nothing]
```

An event is removed, from any state, only while none of its Event Task Links has the purpose Harvest (`events.knowledge-event.removed-only-without-harvest-task`).
A refused removal leaves the event as it was, and removing a removed event changes nothing.

Enforced at: `KnowledgeEventRules.RemovedOnlyWithoutHarvestTask`, in `Remove()` (`events.knowledge-event.removed-only-without-harvest-task`)

### Invariant: A verdict waits for the event

```meta
type: invariant
rule: events.knowledge-event.verdict-waits-for-the-event
tests: [unit:dotnet:Backlog.Modules.Events.UnitTests.Rules.KnowledgeEventRuleProofs.A_verdict_before_the_event_is_attended_is_refused, unit:dotnet:Backlog.Modules.Events.UnitTests.KnowledgeEventInvariantTests.A_verdict_before_the_event_is_attended_is_refused, unit:dotnet:Backlog.Modules.Events.UnitTests.KnowledgeEventInvariantTests.An_attended_or_harvested_event_takes_a_verdict, unit:dotnet:Backlog.Modules.Events.UnitTests.KnowledgeEventInvariantTests.A_blank_verdict_clears_it, unit:dotnet:Backlog.Modules.Events.UnitTests.KnowledgeEventInvariantTests.Clearing_a_verdict_waits_for_the_event_too]
```

An event takes a verdict only once it is Attended or Harvested (`events.knowledge-event.verdict-waits-for-the-event`).
A blank verdict clears it, and clearing waits for the event too. A verdict is kept trimmed.

Enforced at: `KnowledgeEventRules.VerdictWaitsForTheEvent`, in `SetVerdict()` (`events.knowledge-event.verdict-waits-for-the-event`)

### Invariant: An event holds at most one harvest task

```meta
type: invariant
rule: events.knowledge-event.at-most-one-harvest-task
tests: [unit:dotnet:Backlog.Modules.Events.UnitTests.Rules.KnowledgeEventRuleProofs.A_second_harvest_task_is_refused, unit:dotnet:Backlog.Modules.Events.UnitTests.KnowledgeEventInvariantTests.The_first_harvest_task_is_linked, unit:dotnet:Backlog.Modules.Events.UnitTests.KnowledgeEventInvariantTests.A_second_harvest_task_is_refused, unit:dotnet:Backlog.Modules.Events.UnitTests.KnowledgeEventInvariantTests.Linking_the_same_harvest_task_again_changes_nothing, unit:dotnet:Backlog.Modules.Events.UnitTests.KnowledgeEventInvariantTests.A_harvest_link_through_link_task_keeps_the_same_rule, unit:dotnet:Backlog.Modules.Events.UnitTests.KnowledgeEventInvariantTests.A_task_already_linked_is_not_made_a_second_harvest_task, unit:dotnet:Backlog.Modules.Events.UnitTests.KnowledgeEventInvariantTests.Prep_and_linked_tasks_sit_beside_the_harvest_task]
```

At most one of an event's Event Task Links has the purpose Harvest (`events.knowledge-event.at-most-one-harvest-task`).

Enforced at: `KnowledgeEventRules.AtMostOneHarvestTask`, in `LinkHarvestTask()` and `LinkTask()` (`events.knowledge-event.at-most-one-harvest-task`)

### Invariant: A note or task is linked once

```meta
type: invariant
rule: events.knowledge-event.note-or-task-linked-once
tests: [unit:dotnet:Backlog.Modules.Events.UnitTests.Rules.KnowledgeEventRuleProofs.Linking_a_note_twice_leaves_one_link, unit:dotnet:Backlog.Modules.Events.UnitTests.KnowledgeEventInvariantTests.Linking_a_note_twice_leaves_one_link, unit:dotnet:Backlog.Modules.Events.UnitTests.KnowledgeEventInvariantTests.Linking_a_task_twice_leaves_one_link_whatever_its_purpose, unit:dotnet:Backlog.Modules.Events.UnitTests.KnowledgeEventInvariantTests.A_task_already_linked_for_another_purpose_becomes_the_harvest_task, unit:dotnet:Backlog.Modules.Events.UnitTests.KnowledgeEventValueTests.Two_note_links_naming_the_same_note_are_equal_whatever_their_titles, unit:dotnet:Backlog.Modules.Events.UnitTests.KnowledgeEventValueTests.A_brain_note_and_a_talk_note_with_the_same_reference_are_different_notes, unit:dotnet:Backlog.Modules.Events.UnitTests.KnowledgeEventValueTests.Two_task_links_naming_the_same_task_are_equal_whatever_their_purposes, unit:dotnet:Backlog.Modules.Events.UnitTests.KnowledgeEventRelinkTests.Replacing_with_a_note_already_linked_keeps_it_once]
```

An event holds each Note Link and each Event Task Link once, so linking one it already holds changes nothing: a note by its kind and reference whatever its title, a task by its id whatever its purpose.
The one change is a task held for Prep or Linked: linked again as the harvest task while the event holds none, it becomes the harvest task.
This is what makes applying an attachment request twice harmless.

Enforced at: `KnowledgeEventRules.NoteOrTaskLinkedOnce`, checked in `LinkNote()`, `LinkTask()` and `ReplaceNoteLink()`; a link already held is a success that changes nothing (`events.knowledge-event.note-or-task-linked-once`)

### Invariant: Only a linked note is replaced

```meta
type: invariant
rule: events.knowledge-event.only-a-linked-note-is-replaced
tests: [unit:dotnet:Backlog.Modules.Events.UnitTests.Rules.KnowledgeEventRuleProofs.Replacing_a_note_the_event_does_not_link_is_refused_and_changes_nothing, unit:dotnet:Backlog.Modules.Events.UnitTests.KnowledgeEventRelinkTests.Replacing_a_note_the_event_does_not_link_is_refused_and_changes_nothing, unit:dotnet:Backlog.Modules.Events.UnitTests.KnowledgeEventRelinkTests.A_missing_link_is_replaced_in_its_place]
```

A Note Link is replaced only when the event holds it, and a refused replacement leaves the links as they were (`events.knowledge-event.only-a-linked-note-is-replaced`).

Enforced at: `KnowledgeEventRules.OnlyALinkedNoteIsReplaced`, in `ReplaceNoteLink()` (`events.knowledge-event.only-a-linked-note-is-replaced`)

### Invariant: A time carries its UTC offset

```meta
type: invariant
rule: events.knowledge-event.time-carries-its-offset
tests: [unit:dotnet:Backlog.Modules.Events.UnitTests.Rules.KnowledgeEventValueRuleProofs.A_time_without_its_utc_offset_is_refused, unit:dotnet:Backlog.Modules.Events.UnitTests.KnowledgeEventValueTests.A_time_without_its_utc_offset_is_refused, unit:dotnet:Backlog.Modules.Events.UnitTests.KnowledgeEventValueTests.A_date_alone_is_an_event_date, unit:dotnet:Backlog.Modules.Events.UnitTests.KnowledgeEventValueTests.A_date_with_a_time_and_its_offset_is_an_event_date, unit:dotnet:Backlog.Modules.Events.UnitTests.KnowledgeEventValueTests.An_offset_without_a_time_is_kept, unit:dotnet:Backlog.Modules.Events.UnitTests.Rules.EventCommandRuleProofs.A_time_without_its_offset_is_refused_at_the_start_and_at_the_end]
```

An event date with a time of day also carries its UTC offset (`events.knowledge-event.time-carries-its-offset`).
An offset with no time is kept.

Enforced at: `KnowledgeEventFieldRules.TimeCarriesItsOffset`, in `EventDate.Create()` (`events.knowledge-event.time-carries-its-offset`); the validation step of the handler pipeline asks it before the handler of `SetEventDates` and `AddDetailedKnowledgeEvent` runs

### Invariant: A place is a venue or online

```meta
type: invariant
rule: events.knowledge-event.place-is-venue-or-online
tests: [unit:dotnet:Backlog.Modules.Events.UnitTests.Rules.KnowledgeEventValueRuleProofs.A_place_that_is_both_a_venue_and_online_is_refused, unit:dotnet:Backlog.Modules.Events.UnitTests.KnowledgeEventValueTests.A_place_that_is_both_a_venue_and_online_is_refused, unit:dotnet:Backlog.Modules.Events.UnitTests.KnowledgeEventValueTests.A_place_that_is_neither_a_venue_nor_online_is_refused, unit:dotnet:Backlog.Modules.Events.UnitTests.KnowledgeEventValueTests.A_blank_venue_is_refused, unit:dotnet:Backlog.Modules.Events.UnitTests.Rules.EventCommandRuleProofs.A_place_that_is_neither_a_venue_nor_online_or_both_is_refused]
```

A place is either in person, with a venue name or an address or both, or online, never both and never neither (`events.knowledge-event.place-is-venue-or-online`).
A blank venue name counts as none.

Enforced at: `KnowledgeEventFieldRules.VenueOrOnline`, in `Place.Create()` (`events.knowledge-event.place-is-venue-or-online`); the validation step of the handler pipeline asks it before the handler of `SetEventPlace` and `AddDetailedKnowledgeEvent` runs

### Invariant: An online place has no address and no point

```meta
type: invariant
rule: events.knowledge-event.online-place-has-no-address
tests: [unit:dotnet:Backlog.Modules.Events.UnitTests.Rules.KnowledgeEventValueRuleProofs.An_online_place_with_an_address_is_refused, unit:dotnet:Backlog.Modules.Events.UnitTests.KnowledgeEventValueTests.An_online_place_with_an_address_is_refused, unit:dotnet:Backlog.Modules.Events.UnitTests.KnowledgeEventValueTests.An_online_place_with_a_lookup_or_a_point_is_refused, unit:dotnet:Backlog.Modules.Events.UnitTests.Rules.EventCommandRuleProofs.An_online_place_with_an_address_is_refused]
```

An online place carries no address, no address lookup and no map point (`events.knowledge-event.online-place-has-no-address`).

Enforced at: `KnowledgeEventFieldRules.OnlineHasNoAddress`, in `Place.Create()` (`events.knowledge-event.online-place-has-no-address`); the validation step of the handler pipeline asks it before the handler of `SetEventPlace` and `AddDetailedKnowledgeEvent` runs

### Invariant: A point exists exactly when the address is placed

```meta
type: invariant
rule: events.knowledge-event.point-when-placed
tests: unit:dotnet:Backlog.Modules.Events.UnitTests.Rules.KnowledgeEventValueRuleProofs.A_placed_lookup_without_a_point_is_refused
```

A place carries an address lookup exactly when it carries an address, and a map point exactly when that lookup is Placed (`events.knowledge-event.point-when-placed`).
A point is dropped with its address, so a venue name alone is never on the map, and Address not found and Not looked up yet never carry one.

Enforced at: `Place.PointWhenPlaced`, in `Place.Create()` and `RecordLookup()` (`events.knowledge-event.point-when-placed`)

### Invariant: A changed address is not looked up yet

```meta
type: invariant
rule: events.knowledge-event.changed-address-is-not-looked-up
tests: unit:dotnet:Backlog.Modules.Events.UnitTests.Rules.KnowledgeEventRuleProofs.A_new_address_is_not_looked_up_yet_whatever_lookup_it_came_with
```

When the event's place takes an address that differs from the one it held, its address lookup is Not looked up yet and it carries no map point, whatever lookup the new place came with. An unchanged address keeps its lookup and point.
So a point found for an old address never lands on a new one. When the save geocodes the changed address is the requirement [An address is geocoded once, when it is saved](requirements.md#requirement-an-address-is-geocoded-once-when-it-is-saved).

Enforced at: `KnowledgeEventRules.ChangedAddressIsNotLookedUp`, applied in `SetPlace()` (`events.knowledge-event.changed-address-is-not-looked-up`)

### Invariant: A lookup answer lands only on the address it was asked for

```meta
type: invariant
rule: events.knowledge-event.lookup-lands-on-its-address
tests: [unit:dotnet:Backlog.Modules.Events.UnitTests.Rules.KnowledgeEventRuleProofs.A_stale_answer_for_an_address_since_changed_is_ignored, unit:dotnet:Backlog.Modules.Events.UnitTests.KnowledgeEventFieldTests.A_stale_answer_for_an_address_since_changed_is_ignored, unit:dotnet:Backlog.Modules.Events.UnitTests.KnowledgeEventFieldTests.An_answer_for_an_event_with_no_address_is_ignored]
```

A geocoder answer for an address the event no longer holds, because it changed, was cleared or went online while the call ran, changes nothing.
So a point found for one address never lands on another.

Enforced at: `KnowledgeEventRules.LookupLandsOnItsAddress`, checked in `RecordLookup()` (`events.knowledge-event.lookup-lands-on-its-address`)

### Invariant: A lookup answer never moves the lookup back

```meta
type: invariant
rule: events.knowledge-event.lookup-never-moves-back
tests: [unit:dotnet:Backlog.Modules.Events.UnitTests.Rules.KnowledgeEventRuleProofs.A_late_answer_that_did_not_place_leaves_a_placed_address_on_the_map, unit:dotnet:Backlog.Modules.Events.UnitTests.KnowledgeEventFieldTests.A_late_answer_that_did_not_place_leaves_a_placed_address_on_the_map, unit:dotnet:Backlog.Modules.Events.UnitTests.KnowledgeEventFieldTests.A_retry_that_got_no_answer_leaves_an_address_not_found, unit:dotnet:Backlog.Modules.Events.UnitTests.KnowledgeEventFieldTests.A_retry_that_finds_an_address_not_found_places_it]
```

An answer that did not place leaves a Placed address on the map, and an answer that got nothing back leaves an address Address not found.
Placed leaves only when the address changes, and Address not found only on a match, per [the online map decision](../../architecture/adr/0101-events-its-own-context-and-its-map.md).

Enforced at: `KnowledgeEventRules.LookupNeverMovesBack`, checked in `RecordLookup()` (`events.knowledge-event.lookup-never-moves-back`)

### Invariant: An address has a part

```meta
type: invariant
rule: events.knowledge-event.address-has-a-part
tests: [unit:dotnet:Backlog.Modules.Events.UnitTests.Rules.KnowledgeEventValueRuleProofs.An_address_with_every_part_blank_is_refused, unit:dotnet:Backlog.Modules.Events.UnitTests.Rules.EventCommandRuleProofs.An_address_of_blank_parts_is_refused]
```

An address has at least one of street, postcode, town and country that is not blank, each kept trimmed (`events.knowledge-event.address-has-a-part`).

Enforced at: `KnowledgeEventFieldRules.AddressHasAPart`, in `Address.Create()` (`events.knowledge-event.address-has-a-part`); the validation step of the handler pipeline asks it before the handler of `SetEventPlace` and `AddDetailedKnowledgeEvent` runs

### Invariant: A map point lies on the globe

```meta
type: invariant
rule: events.knowledge-event.map-point-lies-on-the-globe
tests: unit:dotnet:Backlog.Modules.Events.UnitTests.Rules.KnowledgeEventValueRuleProofs.A_latitude_past_the_pole_is_refused
```

A map point's latitude is from -90 to 90 degrees and its longitude from -180 to 180 degrees, both included (`events.knowledge-event.map-point-lies-on-the-globe`).

Enforced at: `MapPoint.LiesOnTheGlobe`, in `MapPoint.Create()` (`events.knowledge-event.map-point-lies-on-the-globe`)

### Invariant: A key date has a label

```meta
type: invariant
rule: events.knowledge-event.key-date-has-a-label
tests: [unit:dotnet:Backlog.Modules.Events.UnitTests.Rules.KnowledgeEventValueRuleProofs.A_key_date_without_a_label_is_refused, unit:dotnet:Backlog.Modules.Events.UnitTests.KnowledgeEventValueTests.A_key_date_without_a_label_is_refused, unit:dotnet:Backlog.Modules.Events.UnitTests.KnowledgeEventValueTests.A_key_date_keeps_its_date_and_its_label_trimmed, unit:dotnet:Backlog.Modules.Events.UnitTests.Rules.EventCommandRuleProofs.A_key_date_without_a_label_is_refused]
```

A key date carries a date and a label that is not empty (`events.knowledge-event.key-date-has-a-label`).

Enforced at: `KnowledgeEventFieldRules.KeyDateHasALabel`, in `KeyDate.Create()` (`events.knowledge-event.key-date-has-a-label`); the validation step of the handler pipeline asks it before the handler of `SetEventKeyDates` runs

### Invariant: A cost is not negative and names its currency

```meta
type: invariant
rule: events.knowledge-event.cost-not-negative-with-currency
tests: [unit:dotnet:Backlog.Modules.Events.UnitTests.Rules.KnowledgeEventValueRuleProofs.A_negative_cost_is_refused, unit:dotnet:Backlog.Modules.Events.UnitTests.KnowledgeEventValueTests.A_negative_cost_is_refused, unit:dotnet:Backlog.Modules.Events.UnitTests.KnowledgeEventValueTests.A_cost_without_a_currency_is_refused, unit:dotnet:Backlog.Modules.Events.UnitTests.KnowledgeEventValueTests.A_free_event_costs_zero, unit:dotnet:Backlog.Modules.Events.UnitTests.Rules.EventCommandRuleProofs.A_cost_without_its_currency_is_refused]
```

A cost's amount is zero or more, and it names its currency (`events.knowledge-event.cost-not-negative-with-currency`).

Enforced at: `KnowledgeEventFieldRules.CostNotNegativeWithCurrency`, in `Cost.Create()` (`events.knowledge-event.cost-not-negative-with-currency`); the validation step of the handler pipeline asks it before the handler of `SetEventCost` and `AddDetailedKnowledgeEvent` runs

## Event Series

```meta
type: invariants
related: [.devbook/domain/events/domain.md#event-series]
```

> The rules an event series holds itself to.

### Invariant: A series has a name

```meta
type: invariant
rule: events.event-series.has-a-name
tests: [unit:dotnet:Backlog.Modules.Events.UnitTests.Rules.EventSeriesRuleProofs.Renaming_a_series_to_a_blank_name_is_refused_and_keeps_the_name, unit:dotnet:Backlog.Modules.Events.UnitTests.EventSeriesInvariantTests.A_series_without_a_name_is_refused, unit:dotnet:Backlog.Modules.Events.UnitTests.EventSeriesInvariantTests.Renaming_to_a_blank_name_is_refused_and_keeps_the_name, unit:dotnet:Backlog.Modules.Events.UnitTests.EventSeriesInvariantTests.Renaming_trims_the_new_name, unit:dotnet:Backlog.Modules.Events.UnitTests.Rules.EventCommandRuleProofs.A_series_is_not_started_without_a_name]
```

An event series has a name that is not empty, kept trimmed (`events.event-series.has-a-name`).

Enforced at: `EventSeriesRules.HasAName`, in `Create()` and `Rename()` (`events.event-series.has-a-name`); the validation step of the handler pipeline asks it before the handler of `StartEventSeries` runs

## Attachment Request

```meta
type: invariants
related: [.devbook/domain/events/domain.md#attachment-request]
```

> The rules an attachment request holds itself to.

### Invariant: A request names one event and one Talk note

```meta
type: invariant
rule: events.attachment-request.names-one-event-and-one-note
tests: [unit:dotnet:Backlog.Modules.Events.UnitTests.Rules.AttachmentRequestRuleProofs.A_request_without_an_event_is_refused, unit:dotnet:Backlog.Modules.Events.UnitTests.AttachmentRequestInvariantTests.A_request_without_an_event_is_refused, unit:dotnet:Backlog.Modules.Events.UnitTests.AttachmentRequestInvariantTests.A_request_without_a_note_is_refused, unit:dotnet:Backlog.Modules.Events.UnitTests.AttachmentRequestInvariantTests.A_request_naming_one_event_and_one_note_keeps_both_and_the_title_trimmed]
```

An attachment request names exactly one knowledge event and one Inbox note (`events.attachment-request.names-one-event-and-one-note`).

Enforced at: `AttachmentRequestRules.NamesOneEventAndOneNote`, in `Create()` (`events.attachment-request.names-one-event-and-one-note`)

### Invariant: A request never changes

```meta
type: invariant
tests: [unit:dotnet:Backlog.Modules.Events.UnitTests.AttachmentRequestInvariantTests.A_request_offers_no_way_to_change_it, unit:dotnet:Backlog.Modules.Events.UnitTests.AttachmentRequestInvariantTests.Linking_a_request_leaves_it_as_it_was]
```

An attachment request is written once and never changed. A desktop applies it whole, then deletes it.

Enforced at: structure — the type itself, which has no mutator; no rule guards it, since there is no change to refuse

## Harvest Task Policy

```meta
type: invariants
related: [.devbook/domain/events/domain.md#harvest-task-policy]
```

> The rules the Harvest Task Policy will not let a caller break. What it promises
> the person is in [`requirements.md`](requirements.md#harvest-task).

### Invariant: Only a Going event past its end day is due

```meta
type: invariant
rule: events.harvest-task-policy.due-only-when-going-past-its-end
tests: [unit:dotnet:Backlog.Modules.Events.UnitTests.Rules.HarvestTaskPolicyRuleProofs.A_going_event_is_not_due_on_its_last_day, unit:dotnet:Backlog.Modules.Events.UnitTests.HarvestTaskPolicyTests.A_going_event_gets_its_harvest_task_the_day_after_it_ends, unit:dotnet:Backlog.Modules.Events.UnitTests.HarvestTaskPolicyTests.A_going_event_is_not_due_on_its_last_day, unit:dotnet:Backlog.Modules.Events.UnitTests.HarvestTaskPolicyTests.A_going_event_without_dates_is_never_due, unit:dotnet:Backlog.Modules.Events.UnitTests.HarvestTaskPolicyTests.An_event_with_only_a_start_is_due_the_day_after_its_start, unit:dotnet:Backlog.Modules.Events.UnitTests.HarvestTaskPolicyTests.Only_a_going_event_is_due, unit:dotnet:Backlog.Modules.Events.UnitTests.HarvestTaskPolicyTests.A_removed_event_is_never_due]
```

The policy files a harvest task only for an event that is Going and whose end day is before the desktop's local date.
An event with a start and no end ends on its start day, and an event with no dates or a removed event is never due.

Enforced at: `HarvestTaskPolicy.DueOnlyWhenGoingPastItsEnd`, checked in `IsDue()`, behind `FileDueAsync()` (`events.harvest-task-policy.due-only-when-going-past-its-end`)

### Invariant: An event's harvest task is filed under the id derived from it

```meta
type: invariant
rule: events.harvest-task-policy.filed-under-the-derived-id
tests: [unit:dotnet:Backlog.Modules.Events.UnitTests.Rules.HarvestTaskPolicyRuleProofs.A_derived_task_already_held_is_linked_and_not_filed_again, unit:dotnet:Backlog.Modules.Events.UnitTests.HarvestTaskPolicyTests.The_harvest_task_is_filed_under_the_id_derived_from_the_event, unit:dotnet:Backlog.Modules.Events.UnitTests.HarvestTaskPolicyTests.A_derived_task_already_held_is_linked_and_not_filed_again, unit:dotnet:Backlog.Modules.Events.UnitTests.HarvestTaskPolicyTests.A_derived_task_deleted_here_is_linked_and_not_filed_again, unit:dotnet:Backlog.Modules.Work.UnitTests.Tasks.CreateTaskIfAbsentTests.A_task_held_live_is_left_as_it_is, unit:dotnet:Backlog.Modules.Work.UnitTests.Tasks.CreateTaskIfAbsentTests.A_task_held_deleted_stays_deleted]
```

The policy files an event's harvest task only under the id derived from the event's id, and files none while a task
with that id is held, live or deleted; it links that id either way.

Enforced at: `HarvestTaskPolicy.FiledUnderTheDerivedId`, applied in `FileOneAsync()`, behind `FileDueAsync()`; the task target files none under an id it holds (`events.harvest-task-policy.filed-under-the-derived-id`)

### Invariant: Harvested completes only the event's own harvest task

```meta
type: invariant
rule: events.harvest-task-policy.harvested-completes-only-its-harvest-task
tests: [unit:dotnet:Backlog.Modules.Events.UnitTests.Rules.HarvestTaskPolicyRuleProofs.Harvested_completes_no_prep_or_linked_task, unit:dotnet:Backlog.Modules.Events.UnitTests.HarvestTaskPolicyTests.Marking_the_event_harvested_completes_its_open_harvest_task, unit:dotnet:Backlog.Modules.Events.UnitTests.HarvestTaskPolicyTests.Harvested_completes_no_prep_or_linked_task, unit:dotnet:Backlog.Modules.Events.UnitTests.HarvestTaskPolicyTests.An_event_without_a_harvest_task_completes_nothing_when_harvested, unit:dotnet:Backlog.Modules.Events.UnitTests.HarvestTaskPolicyTests.Another_move_completes_no_harvest_task]
```

Marking an event Harvested completes the task its Harvest Event Task Link names, and no other task.

Enforced at: `HarvestTaskPolicy.HarvestedCompletesOnlyItsHarvestTask`, checked in `OnHarvestedAsync()` (`events.harvest-task-policy.harvested-completes-only-its-harvest-task`)

### Invariant: A Talk note leaves the Inbox only once its Brain link is saved

```meta
type: invariant
rule: events.harvest-task-policy.talk-note-leaves-inbox-once-linked
tests: [unit:dotnet:Backlog.Modules.Events.UnitTests.Rules.HarvestTaskPolicyRuleProofs.A_brain_link_that_is_not_saved_leaves_the_inbox_note, unit:dotnet:Backlog.Modules.Events.UnitTests.HarvestTalkNotesTests.The_inbox_note_is_archived_once_the_brain_link_is_saved, unit:dotnet:Backlog.Modules.Events.UnitTests.HarvestTalkNotesTests.With_no_brain_set_the_talk_note_and_its_link_stay, unit:dotnet:Backlog.Modules.Events.UnitTests.HarvestTalkNotesTests.A_talk_note_the_inbox_no_longer_holds_keeps_its_link, unit:dotnet:Backlog.Modules.Events.UnitTests.HarvestTalkNotesTests.A_filing_that_throws_keeps_that_link_and_the_other_notes_still_move, unit:dotnet:Backlog.Modules.Events.UnitTests.HarvestTalkNotesTests.Another_move_files_no_talk_note, unit:dotnet:Backlog.Modules.Events.UnitTests.HarvestTalkNotesTests.A_brain_link_that_is_not_saved_leaves_the_talk_link_and_the_inbox_note, unit:dotnet:Backlog.Modules.Events.UnitTests.HarvestTalkNotesTests.A_cancel_after_the_first_note_is_written_still_finishes_the_pass, integration:dotnet:Backlog.Desktop.UI.UnitTests.HarvestTalkNoteRetryTests.A_talk_note_that_cannot_be_written_stays_in_the_inbox_unlinked_and_is_logged_once]
```

Marking an event Harvested archives a Talk note in the Inbox only after the note is written into the Brain and the
event's link to it is a saved Brain link. A Talk note the Brain did not take keeps its link and
stays in the Inbox.

Enforced at: `HarvestTaskPolicy.TalkNoteLeavesInboxOnceLinked`, checked in `OnHarvestedAsync()` (`events.harvest-task-policy.talk-note-leaves-inbox-once-linked`)
