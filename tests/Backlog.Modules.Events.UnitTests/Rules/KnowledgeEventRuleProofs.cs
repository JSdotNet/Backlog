using Backlog.Modules.Events.Abstractions;
using Backlog.Modules.Events.DomainModels;
using Backlog.Modules.Events.DomainModels.Rules;
using JSdotNet.Domain.Testing;

namespace Backlog.Modules.Events.UnitTests.Rules;

/// <summary>
/// One proving test per rule in <see cref="KnowledgeEventRules"/> (local ADR 0079 §4). Each
/// <c>[ProofFact]</c> runs twice: as written, and with its rule knocked out, where it has to fail
/// on an assertion for the rule to read PROVEN. The id is the invariant chapter's <c>rule:</c> in
/// <c>.devbook/domain/events/domain.invariants.md#knowledge-event</c>.
/// </summary>
public sealed class KnowledgeEventRuleProofs
{
    private static readonly MapPoint Nieuwegein = Made(MapPoint.Create(52.0302, 5.0880));

    [ProofFact("events.knowledge-event.has-a-title")]
    public void Renaming_to_a_blank_title_is_refused_and_keeps_the_title()
    {
        var techorama = InState(KnowledgeEventState.Spotted);

        var result = techorama.Rename("   ");

        Assert.True(result is Error { Code: "events.knowledge-event.has-a-title" } or Failure { Error: { Code: "events.knowledge-event.has-a-title" } });
        Assert.Equal("Techorama", techorama.Title);
    }

    [ProofFact("events.knowledge-event.end-not-before-start")]
    public void An_end_before_the_start_is_refused_and_the_dates_stay_empty()
    {
        var techorama = InState(KnowledgeEventState.Spotted);

        var result = techorama.SetDates(Day(2027, 10, 28), Day(2027, 10, 26), DateSource.Typed);

        Assert.True(result is Error { Code: "events.knowledge-event.end-not-before-start" } or Failure { Error: { Code: "events.knowledge-event.end-not-before-start" } });
        Assert.Null(techorama.End);
    }

    [ProofFact("events.knowledge-event.dates-name-their-source")]
    public void A_start_without_a_date_source_is_refused()
    {
        var techorama = InState(KnowledgeEventState.Spotted);

        var result = techorama.SetDates(Day(2027, 10, 26), end: null, source: null);

        Assert.True(result is Error { Code: "events.knowledge-event.dates-name-their-source" } or Failure { Error: { Code: "events.knowledge-event.dates-name-their-source" } });
        Assert.Null(techorama.Start);
    }

    [ProofFact("events.knowledge-event.state-moves-only-forward")]
    public void A_going_event_cannot_move_back_to_spotted()
    {
        var techorama = InState(KnowledgeEventState.Going);

        var result = techorama.MoveTo(KnowledgeEventState.Spotted);

        Assert.True(result is Error { Code: "events.knowledge-event.state-moves-only-forward" } or Failure { Error: { Code: "events.knowledge-event.state-moves-only-forward" } });
        Assert.Equal(KnowledgeEventState.Going, techorama.State);
    }

    [ProofFact("events.knowledge-event.skipped-only-before-attended")]
    public void An_attended_event_cannot_be_skipped()
    {
        var techorama = InState(KnowledgeEventState.Attended);

        var result = techorama.Skip("Too far");

        Assert.True(result is Error { Code: "events.knowledge-event.skipped-only-before-attended" } or Failure { Error: { Code: "events.knowledge-event.skipped-only-before-attended" } });
        Assert.Equal(KnowledgeEventState.Attended, techorama.State);
    }

    [ProofFact("events.knowledge-event.skipped-has-a-reason")]
    public void Skipping_without_a_reason_is_refused_and_leaves_the_state()
    {
        var techorama = InState(KnowledgeEventState.Considering);

        var result = techorama.Skip("  ");

        Assert.True(result is Error { Code: "events.knowledge-event.skipped-has-a-reason" } or Failure { Error: { Code: "events.knowledge-event.skipped-has-a-reason" } });
        Assert.Equal(KnowledgeEventState.Considering, techorama.State);
        Assert.Null(techorama.SkipReason);
    }

    [ProofFact("events.knowledge-event.harvested-and-skipped-are-final")]
    public void A_skipped_event_is_refused_as_final_and_not_skipped_again()
    {
        var techorama = InState(KnowledgeEventState.Spotted);
        Assert.IsType<Ok>(techorama.Skip("Clashes with a holiday").Value);

        var result = techorama.Skip("Called off");

        Assert.True(result is Error { Code: "events.knowledge-event.harvested-and-skipped-are-final" } or Failure { Error: { Code: "events.knowledge-event.harvested-and-skipped-are-final" } });
        Assert.Equal("Clashes with a holiday", techorama.SkipReason!.Text);
    }

    [ProofFact("events.knowledge-event.removed-only-without-harvest-task")]
    public void An_event_with_a_harvest_task_cannot_be_removed()
    {
        var techorama = InState(KnowledgeEventState.Going);
        Assert.IsType<Ok>(techorama.LinkHarvestTask("harvest-1").Value);

        var result = techorama.Remove();

        Assert.True(result is Error { Code: "events.knowledge-event.removed-only-without-harvest-task" } or Failure { Error: { Code: "events.knowledge-event.removed-only-without-harvest-task" } });
        Assert.False(techorama.IsRemoved);
    }

    [ProofFact("events.knowledge-event.verdict-waits-for-the-event")]
    public void A_verdict_before_the_event_is_attended_is_refused()
    {
        var techorama = InState(KnowledgeEventState.Going);

        var result = techorama.SetVerdict("Worth it");

        Assert.True(result is Error { Code: "events.knowledge-event.verdict-waits-for-the-event" } or Failure { Error: { Code: "events.knowledge-event.verdict-waits-for-the-event" } });
        Assert.Null(techorama.Verdict);
    }

    [ProofFact("events.knowledge-event.at-most-one-harvest-task")]
    public void A_second_harvest_task_is_refused()
    {
        var techorama = InState(KnowledgeEventState.Going);
        Assert.IsType<Ok>(techorama.LinkHarvestTask("harvest-1").Value);

        var result = techorama.LinkHarvestTask("harvest-2");

        Assert.True(result is Error { Code: "events.knowledge-event.at-most-one-harvest-task" } or Failure { Error: { Code: "events.knowledge-event.at-most-one-harvest-task" } });
        Assert.Equal("harvest-1", Assert.Single(techorama.Tasks).TaskId);
    }

    [ProofFact("events.knowledge-event.note-or-task-linked-once")]
    public void Linking_a_note_twice_leaves_one_link()
    {
        var techorama = InState(KnowledgeEventState.Going);
        var note = NoteLink.Create(NoteLinkKind.Brain, "areas/aspire.md", "Aspire");

        Assert.IsType<Ok>(techorama.LinkNote(note).Value);
        Assert.IsType<Ok>(techorama.LinkNote(NoteLink.Create(NoteLinkKind.Brain, "areas/aspire.md", "Aspire, renamed")).Value);

        Assert.Equal("Aspire", Assert.Single(techorama.Notes).Title);
    }

    // An exception is no refusal: the rule's answer is the Error, so a throw with the rule off
    // is recorded and asserted on rather than let out of the test.
    [ProofFact("events.knowledge-event.only-a-linked-note-is-replaced")]
    public void Replacing_a_note_the_event_does_not_link_is_refused_and_changes_nothing()
    {
        var techorama = InState(KnowledgeEventState.Going);
        var linked = NoteLink.Create(NoteLinkKind.Brain, "areas/aspire.md", "Aspire");
        Assert.IsType<Ok>(techorama.LinkNote(linked).Value);
        Result? result = null;

        var thrown = Record.Exception(() => result = techorama.ReplaceNoteLink(
            NoteLink.Create(NoteLinkKind.Brain, "areas/elsewhere.md", null),
            NoteLink.Create(NoteLinkKind.Brain, "areas/moved.md", null)));

        Assert.Null(thrown);
        Assert.True(result is Error { Code: "events.knowledge-event.only-a-linked-note-is-replaced" } or Failure { Error: { Code: "events.knowledge-event.only-a-linked-note-is-replaced" } });
        Assert.Equal(linked, Assert.Single(techorama.Notes));
    }

    [ProofFact("events.knowledge-event.changed-address-is-not-looked-up")]
    public void A_new_address_is_not_looked_up_yet_whatever_lookup_it_came_with()
    {
        var meetup = InState(KnowledgeEventState.Spotted);
        var placedElsewhere = Made(Place.Create("4Dotnet", online: false, AddressIn("Nieuwegein"), AddressLookup.Placed, Nieuwegein));

        Assert.IsType<Ok>(meetup.SetPlace(placedElsewhere).Value);

        Assert.Equal(AddressLookup.NotLookedUpYet, meetup.Place!.Lookup);
        Assert.Null(meetup.Place.Point);
    }

    [ProofFact("events.knowledge-event.lookup-lands-on-its-address")]
    public void A_stale_answer_for_an_address_since_changed_is_ignored()
    {
        var meetup = InState(KnowledgeEventState.Spotted);
        Assert.IsType<Ok>(meetup.SetPlace(PlaceAt("Nieuwegein")).Value);
        Assert.IsType<Ok>(meetup.SetPlace(PlaceAt("Antwerpen")).Value);

        Assert.IsType<Ok>(meetup.RecordLookup(AddressIn("Nieuwegein"), AddressLookup.Placed, Nieuwegein).Value);

        Assert.Equal(AddressLookup.NotLookedUpYet, meetup.Place!.Lookup);
        Assert.Null(meetup.Place.Point);
    }

    [ProofFact("events.knowledge-event.lookup-never-moves-back")]
    public void A_late_answer_that_did_not_place_leaves_a_placed_address_on_the_map()
    {
        var meetup = InState(KnowledgeEventState.Spotted);
        Assert.IsType<Ok>(meetup.SetPlace(PlaceAt("Nieuwegein")).Value);
        Assert.IsType<Ok>(meetup.RecordLookup(AddressIn("Nieuwegein"), AddressLookup.Placed, Nieuwegein).Value);

        Assert.IsType<Ok>(meetup.RecordLookup(AddressIn("Nieuwegein"), AddressLookup.NotFound, point: null).Value);

        Assert.Equal(AddressLookup.Placed, meetup.Place!.Lookup);
        Assert.Equal(Nieuwegein, meetup.Place.Point);
    }

    /// <summary>A Techorama event moved straight to <paramref name="state"/>, which every state
    /// but Skipped is reached by from Spotted.</summary>
    private static KnowledgeEvent InState(KnowledgeEventState state)
    {
        var techorama = Made(KnowledgeEvent.Create(Guid.NewGuid(), "Techorama"));
        if (state != KnowledgeEventState.Spotted) Assert.IsType<Ok>(techorama.MoveTo(state).Value);
        return techorama;
    }

    private static EventDate Day(int year, int month, int day) => Made(EventDate.Create(new DateOnly(year, month, day), null, null));

    private static Address AddressIn(string town) => Made(Address.Create("Kon. Wilhelminalaan", null, town, "NL"));

    private static Place PlaceAt(string town) =>
        Made(Place.Create("4Dotnet", online: false, AddressIn(town), AddressLookup.NotLookedUpYet, point: null));

    private static T Made<T>(Result<T> result) => Assert.IsType<Ok<T>>(result.Value).Value;
}
