using Backlog.Modules.Events.Abstractions;
using Backlog.Modules.Events.DomainModels;
using Backlog.Modules.Events.Services;
using JSdotNet.Domain.Testing;

namespace Backlog.Modules.Events.UnitTests.Rules;

/// <summary>
/// One proving test per rule the Harvest Task Policy declares (local ADR 0079 §4), over the
/// in-memory store, the task target and the Talk notes at the boundary, on the fixture's day,
/// Tuesday 10 November 2026. Each id is the <c>rule:</c> of its invariant in
/// <c>.devbook/domain/events/domain.invariants.md#harvest-task-policy</c>.
/// </summary>
public sealed class HarvestTaskPolicyRuleProofs : EventsPaneFixture
{
    private static readonly DateOnly Today = new(2026, 11, 10);

    private static readonly Guid Keynote = Guid.Parse("6f1c2d3e-0000-4000-8000-000000000001");

    private HarvestTaskPolicy Policy => new(Store, Tasks);

    [ProofFact("events.harvest-task-policy.due-only-when-going-past-its-end")]
    public async Task A_going_event_is_not_due_on_its_last_day()
    {
        await Saved(KnowledgeEventState.Going, new(2026, 11, 8), new(2026, 11, 10));

        await Policy.FileDueAsync(Today, Token);

        Assert.Empty(Tasks.Filed);
    }

    [ProofFact("events.harvest-task-policy.filed-under-the-derived-id")]
    public async Task A_derived_task_already_held_is_linked_and_not_filed_again()
    {
        var id = Guid.NewGuid();
        var harvest = HarvestTaskPolicy.HarvestTaskId(id).ToString("D");
        Tasks.Held[harvest] = new EventTaskFactsDto(harvest, "Harvest Techorama Belgium", "Draft");
        await Saved(KnowledgeEventState.Going, new(2026, 11, 7), new(2026, 11, 9), id);

        await Policy.FileDueAsync(Today, Token);

        Assert.Empty(Tasks.Filed);
        Assert.Equal(harvest, Assert.Single((await Store.GetAsync(id, Token))!.Tasks).TaskId);
    }

    [ProofFact("events.harvest-task-policy.harvested-completes-only-its-harvest-task")]
    public async Task Harvested_completes_no_prep_or_linked_task()
    {
        var prep = Tasks.Hold("Book hotel");
        var harvest = Tasks.Hold("Harvest Techorama Belgium");
        var id = await Saved(
            KnowledgeEventState.Attended, new(2026, 11, 7), new(2026, 11, 9), Guid.NewGuid(),
            EventTaskLink.Create(prep, TaskPurpose.Prep),
            EventTaskLink.Create(harvest, TaskPurpose.Harvest));

        await Pane.MoveToAsync(id, KnowledgeEventState.Harvested, Token);

        Assert.Equal([harvest], Tasks.Completed);
    }

    [ProofFact("events.harvest-task-policy.talk-note-leaves-inbox-once-linked")]
    public async Task A_brain_link_that_is_not_saved_leaves_the_inbox_note()
    {
        TalkNotes.Inbox[Keynote] = ("Keynote Aspire", "Dashboards first.");
        var id = await Saved(KnowledgeEventState.Attended, new(2026, 11, 7), new(2026, 11, 9), Guid.NewGuid());
        var e = (await Store.GetAsync(id, Token))!;
        Assert.IsType<Ok>(e.LinkNote(NoteLink.Create(NoteLinkKind.Talk, Keynote.ToString("D"), "Keynote Aspire")).Value);
        await Store.SaveAsync(e, Token);
        TalkNotes.OnFiling = () => Store.FailNextSave = true;

        await Pane.MoveToAsync(id, KnowledgeEventState.Harvested, Token);

        Assert.Empty(TalkNotes.Archived);
        Assert.Equal(NoteLinkKind.Talk, Assert.Single((await Store.GetAsync(id, Token))!.Notes).Kind);
    }

    /// <summary>A Techorama Belgium event from <paramref name="start"/> to <paramref name="end"/>,
    /// moved to <paramref name="state"/> and linking <paramref name="tasks"/>, saved straight into
    /// the store under <paramref name="id"/> or a new one.</summary>
    private async Task<Guid> Saved(KnowledgeEventState state, DateOnly start, DateOnly end, Guid? id = null, params EventTaskLink[] tasks)
    {
        var e = Assert.IsType<Ok<KnowledgeEvent>>(KnowledgeEvent.Create(id ?? Guid.NewGuid(), "Techorama Belgium").Value).Value;
        Assert.IsType<Ok>(e.SetDates(Day(start), Day(end), DateSource.Typed).Value);
        Assert.IsType<Ok>(e.MoveTo(state).Value);
        foreach (var task in tasks) Assert.IsType<Ok>(e.LinkTask(task).Value);

        await Store.SaveAsync(e, Token);
        return e.Id;
    }

    private static EventDate Day(DateOnly day) => Assert.IsType<Ok<EventDate>>(EventDate.Create(day, null, null).Value).Value;
}
