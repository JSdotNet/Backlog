using Backlog.Modules.Events.Abstractions;
using Backlog.Modules.Events.DomainModels;

namespace Backlog.Modules.Events.UnitTests;

/// <summary>
/// One test or more per rule of <c>.devbook/domain/events/domain.invariants.md#knowledge-event</c>
/// that the aggregate itself enforces, named after the invariant it proves. The value objects'
/// rules are in <see cref="KnowledgeEventValueTests"/>.
/// </summary>
public sealed class KnowledgeEventInvariantTests
{
    // --- A knowledge event has a title --------------------------------------------------

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void A_knowledge_event_without_a_title_is_refused(string title)
    {
        var result = KnowledgeEvent.Create(Guid.NewGuid(), title);

        Assert.Equal("events.knowledge-event.has-a-title", Assert.IsType<Failure>(result.Value).Error.Code);
    }

    [Fact]
    public void A_title_alone_makes_a_spotted_event_with_every_other_field_empty()
    {
        var id = Guid.NewGuid();

        var spotted = Assert.IsType<Ok<KnowledgeEvent>>(KnowledgeEvent.Create(id, "  dotNET Friday  ").Value).Value;

        Assert.Equal(id, spotted.Id);
        Assert.Equal("dotNET Friday", spotted.Title);
        Assert.Equal(KnowledgeEventState.Spotted, spotted.State);
        Assert.Null(spotted.Series);
        Assert.Null(spotted.Start);
        Assert.Null(spotted.End);
        Assert.Null(spotted.DateSource);
        Assert.Null(spotted.Place);
        Assert.Null(spotted.Link);
        Assert.Null(spotted.SkipReason);
        Assert.Null(spotted.WhatToLearn);
        Assert.Empty(spotted.KeyDates);
        Assert.Null(spotted.Ticket);
        Assert.Null(spotted.Cost);
        Assert.Empty(spotted.Notes);
        Assert.Empty(spotted.Tasks);
        Assert.Null(spotted.Verdict);
    }

    [Fact]
    public void Renaming_to_a_blank_title_is_refused_and_keeps_the_title()
    {
        var spotted = Spotted();

        var result = spotted.Rename(" ");

        Assert.Equal("events.knowledge-event.has-a-title", Assert.IsType<Failure>(result.Value).Error.Code);
        Assert.Equal("Techorama", spotted.Title);
    }

    [Fact]
    public void Renaming_trims_the_new_title()
    {
        var spotted = Spotted();

        Assert.IsType<Ok>(spotted.Rename("  Techorama 2026 ").Value);
        Assert.Equal("Techorama 2026", spotted.Title);
    }

    // --- The end is not before the start ------------------------------------------------

    [Fact]
    public void An_end_before_the_start_is_refused()
    {
        var spotted = Spotted();

        var result = spotted.SetDates(Day(2026, 10, 28), Day(2026, 10, 26), DateSource.EventPage);

        Assert.Equal("events.knowledge-event.end-not-before-start", Assert.IsType<Failure>(result.Value).Error.Code);
        Assert.Null(spotted.Start);
    }

    [Fact]
    public void An_end_on_the_start_day_is_accepted_whatever_the_times()
    {
        var spotted = Spotted();
        var afternoon = Assert.IsType<Ok<EventDate>>(EventDate.Create(new DateOnly(2026, 11, 20), new TimeOnly(16, 30), TimeSpan.FromHours(1)).Value).Value;
        var noon = Assert.IsType<Ok<EventDate>>(EventDate.Create(new DateOnly(2026, 11, 20), new TimeOnly(12, 0), TimeSpan.FromHours(1)).Value).Value;

        Assert.IsType<Ok>(spotted.SetDates(afternoon, noon, DateSource.Typed).Value);
        Assert.Equal(noon, spotted.End);
    }

    [Fact]
    public void An_end_without_a_start_is_refused()
    {
        var result = Spotted().SetDates(start: null, Day(2026, 10, 28), DateSource.Typed);

        Assert.Equal("events.knowledge-event.end-not-before-start", Assert.IsType<Failure>(result.Value).Error.Code);
    }

    [Fact]
    public void A_start_without_an_end_is_accepted_and_lasts_its_start_day()
    {
        var spotted = Spotted();

        Assert.IsType<Ok>(spotted.SetDates(Day(2026, 10, 26), end: null, DateSource.EventPage).Value);
        Assert.Equal(Day(2026, 10, 26), spotted.Start);
        Assert.Null(spotted.End);
        Assert.Equal(DateSource.EventPage, spotted.DateSource);
    }

    // --- Dates name their source --------------------------------------------------------

    [Fact]
    public void A_start_without_a_date_source_is_refused()
    {
        var result = Spotted().SetDates(Day(2026, 10, 26), Day(2026, 10, 28), source: null);

        Assert.Equal("events.knowledge-event.dates-name-their-source", Assert.IsType<Failure>(result.Value).Error.Code);
    }

    [Fact]
    public void A_date_source_without_dates_is_refused()
    {
        var result = Spotted().SetDates(start: null, end: null, DateSource.Typed);

        Assert.Equal("events.knowledge-event.dates-name-their-source", Assert.IsType<Failure>(result.Value).Error.Code);
    }

    [Fact]
    public void No_dates_and_no_source_clears_the_dates()
    {
        var spotted = Spotted();
        spotted.SetDates(Day(2026, 10, 26), Day(2026, 10, 28), DateSource.EventPage);

        Assert.IsType<Ok>(spotted.SetDates(start: null, end: null, source: null).Value);
        Assert.Null(spotted.Start);
        Assert.Null(spotted.End);
        Assert.Null(spotted.DateSource);
    }

    // --- The state moves only forward ---------------------------------------------------

    public static TheoryData<KnowledgeEventState, KnowledgeEventState> ForwardMoves() => new()
    {
        { KnowledgeEventState.Spotted, KnowledgeEventState.Considering },
        { KnowledgeEventState.Spotted, KnowledgeEventState.Going },
        { KnowledgeEventState.Spotted, KnowledgeEventState.Attended },
        { KnowledgeEventState.Spotted, KnowledgeEventState.Harvested },
        { KnowledgeEventState.Considering, KnowledgeEventState.Going },
        { KnowledgeEventState.Considering, KnowledgeEventState.Attended },
        { KnowledgeEventState.Considering, KnowledgeEventState.Harvested },
        { KnowledgeEventState.Going, KnowledgeEventState.Attended },
        { KnowledgeEventState.Going, KnowledgeEventState.Harvested },
        { KnowledgeEventState.Attended, KnowledgeEventState.Harvested },
    };

    public static TheoryData<KnowledgeEventState, KnowledgeEventState> BackwardOrSameMoves() => new()
    {
        { KnowledgeEventState.Spotted, KnowledgeEventState.Spotted },
        { KnowledgeEventState.Considering, KnowledgeEventState.Spotted },
        { KnowledgeEventState.Considering, KnowledgeEventState.Considering },
        { KnowledgeEventState.Going, KnowledgeEventState.Spotted },
        { KnowledgeEventState.Going, KnowledgeEventState.Considering },
        { KnowledgeEventState.Going, KnowledgeEventState.Going },
        { KnowledgeEventState.Attended, KnowledgeEventState.Spotted },
        { KnowledgeEventState.Attended, KnowledgeEventState.Considering },
        { KnowledgeEventState.Attended, KnowledgeEventState.Going },
        { KnowledgeEventState.Attended, KnowledgeEventState.Attended },
    };

    [Theory]
    [MemberData(nameof(ForwardMoves))]
    public void Every_forward_move_is_accepted_skips_included(KnowledgeEventState from, KnowledgeEventState to)
    {
        var knowledgeEvent = At(from);

        Assert.IsType<Ok>(knowledgeEvent.MoveTo(to).Value);
        Assert.Equal(to, knowledgeEvent.State);
    }

    [Theory]
    [MemberData(nameof(BackwardOrSameMoves))]
    public void A_backward_or_same_state_move_is_refused(KnowledgeEventState from, KnowledgeEventState to)
    {
        var knowledgeEvent = At(from);

        Assert.Equal("events.knowledge-event.state-moves-only-forward", Assert.IsType<Failure>(knowledgeEvent.MoveTo(to).Value).Error.Code);
        Assert.Equal(from, knowledgeEvent.State);
    }

    [Theory]
    [InlineData(KnowledgeEventState.Spotted)]
    [InlineData(KnowledgeEventState.Considering)]
    [InlineData(KnowledgeEventState.Going)]
    [InlineData(KnowledgeEventState.Attended)]
    public void Skipped_is_reached_only_by_skipping_never_by_a_move(KnowledgeEventState from)
    {
        var knowledgeEvent = At(from);

        var refused = Assert.IsType<Failure>(knowledgeEvent.MoveTo(KnowledgeEventState.Skipped).Value).Error;

        Assert.Equal("events.knowledge-event.state-moves-only-forward", refused.Code);
        Assert.Equal("Skipped is reached by skipping the event, with a reason.", refused.Message);
        Assert.Equal(from, knowledgeEvent.State);
    }

    // --- Only a Spotted, Considering or Going event is skipped --------------------------

    [Theory]
    [InlineData(KnowledgeEventState.Spotted)]
    [InlineData(KnowledgeEventState.Considering)]
    [InlineData(KnowledgeEventState.Going)]
    public void A_spotted_considering_or_going_event_is_skipped(KnowledgeEventState from)
    {
        var knowledgeEvent = At(from);

        Assert.IsType<Ok>(knowledgeEvent.Skip("Cancelled by the organiser").Value);
        Assert.Equal(KnowledgeEventState.Skipped, knowledgeEvent.State);
        Assert.Equal("Cancelled by the organiser", knowledgeEvent.SkipReason?.Text);
    }

    [Fact]
    public void An_attended_event_cannot_be_skipped()
    {
        var attended = At(KnowledgeEventState.Attended);

        Assert.Equal("events.knowledge-event.skipped-only-before-attended", Assert.IsType<Failure>(attended.Skip("Changed my mind").Value).Error.Code);
        Assert.Equal(KnowledgeEventState.Attended, attended.State);
        Assert.Null(attended.SkipReason);
    }

    // --- A skipped event has a reason ---------------------------------------------------

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Skipping_without_a_reason_is_refused_and_leaves_the_state(string reason)
    {
        var spotted = Spotted();

        Assert.Equal("events.knowledge-event.skipped-has-a-reason", Assert.IsType<Failure>(spotted.Skip(reason).Value).Error.Code);
        Assert.Equal(KnowledgeEventState.Spotted, spotted.State);
        Assert.Null(spotted.SkipReason);
    }

    [Fact]
    public void A_skipped_event_keeps_its_reason()
    {
        var spotted = Spotted();

        spotted.Skip("  Too far to travel  ");

        Assert.Equal("Too far to travel", spotted.SkipReason?.Text);
    }

    // --- Harvested and Skipped are final ------------------------------------------------

    public static TheoryData<KnowledgeEventState, KnowledgeEventState> MovesOutOfAFinalState()
    {
        var moves = new TheoryData<KnowledgeEventState, KnowledgeEventState>();

        foreach (var final in new[] { KnowledgeEventState.Harvested, KnowledgeEventState.Skipped })
        {
            foreach (var target in Enum.GetValues<KnowledgeEventState>())
            {
                moves.Add(final, target);
            }
        }

        return moves;
    }

    [Theory]
    [MemberData(nameof(MovesOutOfAFinalState))]
    public void A_harvested_or_skipped_event_moves_to_no_other_state(KnowledgeEventState final, KnowledgeEventState target)
    {
        var knowledgeEvent = At(final);

        Assert.Equal("events.knowledge-event.harvested-and-skipped-are-final", Assert.IsType<Failure>(knowledgeEvent.MoveTo(target).Value).Error.Code);
        Assert.Equal(final, knowledgeEvent.State);
    }

    [Theory]
    [InlineData(KnowledgeEventState.Harvested)]
    [InlineData(KnowledgeEventState.Skipped)]
    public void A_harvested_or_skipped_event_is_not_skipped_again(KnowledgeEventState final)
    {
        var knowledgeEvent = At(final);

        Assert.Equal("events.knowledge-event.harvested-and-skipped-are-final", Assert.IsType<Failure>(knowledgeEvent.Skip("Once more").Value).Error.Code);
        Assert.Equal(final, knowledgeEvent.State);
    }

    // --- Only an event with no harvest task is removed ----------------------------------

    [Theory]
    [InlineData(KnowledgeEventState.Spotted)]
    [InlineData(KnowledgeEventState.Considering)]
    [InlineData(KnowledgeEventState.Going)]
    [InlineData(KnowledgeEventState.Attended)]
    [InlineData(KnowledgeEventState.Harvested)]
    [InlineData(KnowledgeEventState.Skipped)]
    public void An_event_without_a_harvest_task_is_removed_from_any_state(KnowledgeEventState state)
    {
        var knowledgeEvent = At(state);
        knowledgeEvent.LinkTask(EventTaskLink.Create("task-hotel", TaskPurpose.Prep));

        Assert.IsType<Ok>(knowledgeEvent.Remove().Value);
        Assert.True(knowledgeEvent.IsRemoved);
        Assert.Equal(state, knowledgeEvent.State);
    }

    [Fact]
    public void An_event_with_a_harvest_task_cannot_be_removed()
    {
        var going = At(KnowledgeEventState.Going);
        going.LinkHarvestTask("task-harvest");

        Assert.Equal("events.knowledge-event.removed-only-without-harvest-task", Assert.IsType<Failure>(going.Remove().Value).Error.Code);
        Assert.False(going.IsRemoved);
        Assert.Equal("task-harvest", Assert.Single(going.Tasks).TaskId);
    }

    [Fact]
    public void Removing_a_removed_event_changes_nothing()
    {
        var spotted = Spotted();
        spotted.Remove();

        Assert.IsType<Ok>(spotted.Remove().Value);
        Assert.True(spotted.IsRemoved);
        Assert.Equal(KnowledgeEventState.Spotted, spotted.State);
    }

    // --- A verdict waits for the event --------------------------------------------------

    [Theory]
    [InlineData(KnowledgeEventState.Spotted)]
    [InlineData(KnowledgeEventState.Considering)]
    [InlineData(KnowledgeEventState.Going)]
    [InlineData(KnowledgeEventState.Skipped)]
    public void A_verdict_before_the_event_is_attended_is_refused(KnowledgeEventState state)
    {
        var knowledgeEvent = At(state);

        Assert.Equal("events.knowledge-event.verdict-waits-for-the-event", Assert.IsType<Failure>(knowledgeEvent.SetVerdict("Worth it").Value).Error.Code);
        Assert.Null(knowledgeEvent.Verdict);
    }

    [Theory]
    [InlineData(KnowledgeEventState.Attended)]
    [InlineData(KnowledgeEventState.Harvested)]
    public void An_attended_or_harvested_event_takes_a_verdict(KnowledgeEventState state)
    {
        var knowledgeEvent = At(state);

        Assert.IsType<Ok>(knowledgeEvent.SetVerdict("  Worth it for the Aspire talk  ").Value);
        Assert.Equal("Worth it for the Aspire talk", knowledgeEvent.Verdict?.Text);
    }

    [Fact]
    public void A_blank_verdict_clears_it()
    {
        var attended = At(KnowledgeEventState.Attended);
        attended.SetVerdict("Worth it");

        Assert.IsType<Ok>(attended.SetVerdict(" ").Value);
        Assert.Null(attended.Verdict);
    }

    [Fact]
    public void Clearing_a_verdict_waits_for_the_event_too()
    {
        Assert.Equal("events.knowledge-event.verdict-waits-for-the-event", Assert.IsType<Failure>(Spotted().SetVerdict(null).Value).Error.Code);
    }

    // --- An event holds at most one harvest task ----------------------------------------

    [Fact]
    public void The_first_harvest_task_is_linked()
    {
        var going = At(KnowledgeEventState.Going);

        Assert.IsType<Ok>(going.LinkHarvestTask("task-harvest").Value);
        Assert.Equal(EventTaskLink.Create("task-harvest", TaskPurpose.Harvest), Assert.Single(going.Tasks));
        Assert.Equal(TaskPurpose.Harvest, going.Tasks[0].Purpose);
    }

    [Fact]
    public void A_second_harvest_task_is_refused()
    {
        var going = At(KnowledgeEventState.Going);
        going.LinkHarvestTask("task-harvest");

        Assert.Equal("events.knowledge-event.at-most-one-harvest-task", Assert.IsType<Failure>(going.LinkHarvestTask("task-other").Value).Error.Code);
        Assert.Equal("task-harvest", Assert.Single(going.Tasks).TaskId);
    }

    [Fact]
    public void Linking_the_same_harvest_task_again_changes_nothing()
    {
        var going = At(KnowledgeEventState.Going);
        going.LinkHarvestTask("task-harvest");

        Assert.IsType<Ok>(going.LinkHarvestTask("task-harvest").Value);
        Assert.Single(going.Tasks);
    }

    [Fact]
    public void A_task_already_linked_for_another_purpose_becomes_the_harvest_task()
    {
        var going = At(KnowledgeEventState.Going);
        going.LinkTask(EventTaskLink.Create("task-1", TaskPurpose.Linked));

        Assert.IsType<Ok>(going.LinkHarvestTask("task-1").Value);

        Assert.Equal(TaskPurpose.Harvest, Assert.Single(going.Tasks).Purpose);
    }

    [Fact]
    public void A_task_already_linked_is_not_made_a_second_harvest_task()
    {
        var going = At(KnowledgeEventState.Going);
        going.LinkHarvestTask("task-harvest");
        going.LinkTask(EventTaskLink.Create("task-1", TaskPurpose.Prep));

        Assert.Equal("events.knowledge-event.at-most-one-harvest-task", Assert.IsType<Failure>(going.LinkHarvestTask("task-1").Value).Error.Code);
        Assert.Equal(TaskPurpose.Prep, going.Tasks.Single(task => task.TaskId == "task-1").Purpose);
    }

    [Fact]
    public void A_harvest_link_through_link_task_keeps_the_same_rule()
    {
        var going = At(KnowledgeEventState.Going);
        going.LinkHarvestTask("task-harvest");

        var result = going.LinkTask(EventTaskLink.Create("task-other", TaskPurpose.Harvest));

        Assert.Equal("events.knowledge-event.at-most-one-harvest-task", Assert.IsType<Failure>(result.Value).Error.Code);
        Assert.Single(going.Tasks);
    }

    [Fact]
    public void Prep_and_linked_tasks_sit_beside_the_harvest_task()
    {
        var going = At(KnowledgeEventState.Going);
        going.LinkHarvestTask("task-harvest");

        Assert.IsType<Ok>(going.LinkTask(EventTaskLink.Create("task-hotel", TaskPurpose.Prep)).Value);
        Assert.IsType<Ok>(going.LinkTask(EventTaskLink.Create("task-slides", TaskPurpose.Linked)).Value);
        Assert.Equal(["task-harvest", "task-hotel", "task-slides"], going.Tasks.Select(link => link.TaskId));
    }

    // --- A note or task is linked once --------------------------------------------------

    [Fact]
    public void Linking_a_note_twice_leaves_one_link()
    {
        var going = At(KnowledgeEventState.Going);
        going.LinkNote(NoteLink.Create(NoteLinkKind.Talk, "inbox-7", "Keynote"));

        Assert.IsType<Ok>(going.LinkNote(NoteLink.Create(NoteLinkKind.Talk, "inbox-7", "Keynote, retitled")).Value);
        Assert.Equal("Keynote", Assert.Single(going.Notes).Title);
    }

    [Fact]
    public void A_brain_note_and_a_talk_note_are_both_linked()
    {
        var going = At(KnowledgeEventState.Going);

        going.LinkNote(NoteLink.Create(NoteLinkKind.Brain, "events/techorama.md", "Techorama"));
        going.LinkNote(NoteLink.Create(NoteLinkKind.Talk, "inbox-7", "Keynote"));

        Assert.Equal(2, going.Notes.Count);
    }

    [Theory]
    [InlineData("./events//techorama.md")]
    [InlineData(@"\events\.\techorama.md")]
    public void A_brain_link_stores_its_path_without_dot_segments_or_empty_ones(string spelling) =>
        Assert.Equal("events/techorama.md", NoteLink.Create(NoteLinkKind.Brain, spelling, null).Reference);

    [Fact]
    public void An_event_restored_with_one_brain_note_linked_under_two_spellings_holds_it_once()
    {
        var going = At(KnowledgeEventState.Going);
        var stored = KnowledgeEvent.Restore(
            going.Id, going.Title, null, null, null, null, null, null, going.State, null, null, [], null, null,
            [
                NoteLink.Create(NoteLinkKind.Brain, "Events/Techorama.md", "Techorama"),
                NoteLink.Create(NoteLinkKind.Brain, "events/techorama.md", "Techorama again"),
            ],
            [], null);

        Assert.Equal("Techorama", Assert.Single(stored.Notes).Title);

        stored.UnlinkNote(NoteLink.Create(NoteLinkKind.Brain, "./events/techorama.md", null));

        Assert.Empty(stored.Notes);
    }

    [Fact]
    public void Linking_a_task_twice_leaves_one_link_whatever_its_purpose()
    {
        var going = At(KnowledgeEventState.Going);
        going.LinkTask(EventTaskLink.Create("task-hotel", TaskPurpose.Prep));

        Assert.IsType<Ok>(going.LinkTask(EventTaskLink.Create("task-hotel", TaskPurpose.Linked)).Value);
        Assert.Equal(TaskPurpose.Prep, Assert.Single(going.Tasks).Purpose);
    }

    private static KnowledgeEvent Spotted() => Assert.IsType<Ok<KnowledgeEvent>>(KnowledgeEvent.Create(Guid.NewGuid(), "Techorama").Value).Value;

    /// <summary>An event brought to <paramref name="state"/> the way the person would: by a
    /// forward move, or by skipping it with a reason.</summary>
    private static KnowledgeEvent At(KnowledgeEventState state)
    {
        var knowledgeEvent = Spotted();

        switch (state)
        {
            case KnowledgeEventState.Spotted:
                break;
            case KnowledgeEventState.Skipped:
                Assert.IsType<Ok>(knowledgeEvent.Skip("Not this year").Value);
                break;
            case KnowledgeEventState.Considering or KnowledgeEventState.Going or KnowledgeEventState.Attended or KnowledgeEventState.Harvested:
                Assert.IsType<Ok>(knowledgeEvent.MoveTo(state).Value);
                break;
        }

        return knowledgeEvent;
    }

    private static EventDate Day(int year, int month, int day) =>
        Assert.IsType<Ok<EventDate>>(EventDate.Create(new DateOnly(year, month, day), time: null, utcOffset: null).Value).Value;
}
