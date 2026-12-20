using System.Globalization;
using Backlog.Modules.Work.Abstractions.Tasks;
using Backlog.Modules.Work.Abstractions.Tasks.DataTransferObjects;
using Backlog.Modules.Work.Tasks.DomainModels;
using Backlog.Modules.Work.Tasks.Features.DeleteTask;
using Backlog.Modules.Work.Tasks.Features.SaveTaskFromText;
using Backlog.Modules.Work.Tasks.Services;
using Backlog.SharedKernel.Changes;

namespace Backlog.Modules.Work.Tasks.UnitTests;

/// <summary>
/// Completing a repeating entry leaves it completed and creates the next
/// occurrence beside it. These tests drive the real save use case, because the
/// spawn is deliberately part of saving rather than a policy behind an event: this
/// context publishes no domain events yet, and inherited ADR 0006 already declined to put a
/// mediator between a caller and the use case it means.
/// <para>
/// Completing is the tick — the <c>completed:</c> token — and not the status
/// reaching Done. The two are separate facts (<c>.devbook/domain/work/domain.task.md#task</c>),
/// and it is the tick that says the person is finished with this occurrence.
/// </para>
/// </summary>
public sealed class RecurringTaskTests
{
    private const string Open = "!in-progress";
    private const string Ticked = "!in-progress` `completed:2026-08-21";

    [Fact]
    public async Task Completing_a_repeating_entry_creates_exactly_one_successor()
    {
        var store = new InMemoryTaskRepository();

        var id = await Save(store, null, Text(Open));
        await Save(store, id, Text(Ticked));

        var completed = store.Entries[id];
        var successor = store.Successor(id);

        // The finished occurrence stays finished: it is the record of what was
        // done, not a slot to roll forward. Its status is untouched — the tick
        // is the completion, not a lifecycle step.
        Assert.True(completed.IsCompleted);
        Assert.Equal(EntryStatus.InProgress, completed.Status);
        Assert.False(successor.IsCompleted);
        Assert.Equal(EntryStatus.Ready, successor.Status);
        Assert.Equal(new DateOnly(2026, 8, 28), successor.DueOn);
        Assert.Equal(completed.Id, successor.RecurrenceSourceId);
        Assert.Equal(new Recurrence(1, RecurrenceUnit.Week), successor.Recurrence);
    }

    /// <summary>
    /// The save says a successor was created, and which one.
    /// <para>
    /// It has to say so, because nothing else can. The completed entry is the one
    /// the caller already has and nothing on it changed; <c>recurrence_source_id</c>
    /// points backwards and lives on the successor, which is precisely the entry
    /// the caller has not got. A screen that inferred the spawn instead — from a
    /// status reaching done and a repeat being set — would be the spawn rule
    /// reimplemented somewhere it can drift from this one.
    /// </para>
    /// </summary>
    [Fact]
    public async Task The_save_reports_the_successor_it_created()
    {
        var store = new InMemoryTaskRepository();

        var id = await Save(store, null, Text(Open));
        var completion = await SaveResult(store, id, Text(Ticked));

        Assert.Equal(store.Successor(id).Id, completion.SpawnedOccurrenceId);

        // And it is not the entry that was saved, which is the whole point.
        Assert.NotEqual(completion.Entry.Id, completion.SpawnedOccurrenceId);
    }

    [Fact]
    public async Task A_save_that_spawned_nothing_reports_nothing()
    {
        var store = new InMemoryTaskRepository();

        // A create, an ordinary edit, a completion with no repeat on it, and a
        // second save of an entry that was already done: four saves, no spawn, and
        // nothing for a caller to act on.
        var created = await SaveResult(store, null, Text(Open));
        Assert.Null(created.SpawnedOccurrenceId);

        Assert.Null((await SaveResult(store, created.Entry.Id, Text("!ready"))).SpawnedOccurrenceId);

        var plain = await SaveResult(store, null, "# Water the plants\n`task` `!in-progress`\n");
        Assert.Null((await SaveResult(store, plain.Entry.Id, "# Water the plants\n`task` `!in-progress` `completed:2026-08-21`\n")).SpawnedOccurrenceId);

        await SaveResult(store, created.Entry.Id, Text(Ticked));
        Assert.Null((await SaveResult(store, created.Entry.Id, Text(Ticked))).SpawnedOccurrenceId);
    }

    [Fact]
    public async Task A_late_completion_still_advances_from_the_original_due_date()
    {
        var store = new InMemoryTaskRepository();

        // Due years ago and only now ticked off. The repeat is anchored to the due
        // date rather than to the completion, so a schedule does not drift by
        // however late the person was — and the successor's date says nothing
        // about today.
        const string overdue = "# Weekly review\n`task` `{0}` `due:2020-01-03` `repeat:weekly`\n";

        var id = await Save(store, null, string.Format(CultureInfo.InvariantCulture, overdue, Open));
        await Save(store, id, string.Format(CultureInfo.InvariantCulture, overdue, Ticked));

        Assert.Equal(new DateOnly(2020, 1, 10), store.Successor(id).DueOn);
    }

    [Fact]
    public async Task Completing_a_non_repeating_entry_creates_nothing()
    {
        var store = new InMemoryTaskRepository();

        var id = await Save(store, null, "# Water the plants\n`task` `!in-progress` `due:2026-08-21`\n");
        await Save(store, id, "# Water the plants\n`task` `!in-progress` `completed:2026-08-21` `due:2026-08-21`\n");

        Assert.Single(store.Entries);
    }

    /// <summary>
    /// The guard is on the step, not on the state: an entry that was already Done
    /// spawns nothing. Without that, every keystroke on a finished repeating entry
    /// would leave another successor behind it.
    /// </summary>
    [Fact]
    public async Task Saving_an_entry_that_is_already_done_does_not_spawn_a_second_successor()
    {
        var store = new InMemoryTaskRepository();

        var id = await Save(store, null, Text(Open));
        await Save(store, id, Text(Ticked));
        await Save(store, id, Text(Ticked));
        await Save(store, id, Text(Ticked) + "\nAnd a note typed afterwards.\n");

        Assert.Equal(2, store.Entries.Count);
    }

    /// <summary>
    /// An untick leaves the successor in place — unticking clears the day and
    /// nothing else — and the tick after it finds that successor and makes no
    /// second one. The successor's id is derived from the occurrence it follows,
    /// which is also what lets the replica merge spawn the same task on another
    /// machine.
    /// </summary>
    [Fact]
    public async Task Unticking_and_ticking_again_keeps_the_one_successor()
    {
        var store = new InMemoryTaskRepository();

        var id = await Save(store, null, Text(Open));
        await Save(store, id, Text(Ticked));
        await Save(store, id, Text(Open));

        var successor = store.Successor(id);
        Assert.Equal(OccurrenceSpawning.SuccessorId(id), successor.Id);
        Assert.False(store.Entries[id].IsCompleted);

        var again = await SaveResult(store, id, Text(Ticked));

        Assert.Null(again.SpawnedOccurrenceId);
        Assert.Equal(2, store.Entries.Count);
    }

    /// <summary>Requirement "A deleted successor is not spawned again",
    /// .devbook/domain/work/requirements.task.md.</summary>
    [Fact]
    public async Task The_person_stops_a_repeat()
    {
        // Given a weekly task whose next occurrence the person deleted
        var store = new InMemoryTaskRepository();
        var id = await Save(store, null, Text(Open));
        await Save(store, id, Text(Ticked));
        var successor = store.Successor(id);
        await new DeleteTaskCommandHandler(store).Handle(new DeleteTaskCommand(successor.Id), TestContext.Current.CancellationToken);

        // When the person unticks the weekly task and ticks it off again
        await Save(store, id, Text(Open));
        var again = await SaveResult(store, id, Text(Ticked));

        // Then no next occurrence comes back
        Assert.Null(again.SpawnedOccurrenceId);
        Assert.DoesNotContain(store.Entries.Values, entry => entry.Id != id && entry.DeletedAt is null);
    }

    [Fact]
    public void The_successor_id_is_the_same_for_the_same_occurrence_and_differs_between_occurrences()
    {
        var occurrence = Guid.NewGuid();

        Assert.Equal(OccurrenceSpawning.SuccessorId(occurrence), OccurrenceSpawning.SuccessorId(occurrence));
        Assert.NotEqual(OccurrenceSpawning.SuccessorId(occurrence), OccurrenceSpawning.SuccessorId(Guid.NewGuid()));
        Assert.NotEqual(occurrence, OccurrenceSpawning.SuccessorId(occurrence));
        Assert.Equal(8, OccurrenceSpawning.SuccessorId(occurrence).Version);
    }

    [Fact]
    public async Task A_successor_carries_the_repeat_and_leaves_the_occurrence_behind()
    {
        var store = new InMemoryTaskRepository();

        const string body =
            "# Weekly review\n"
            + "`task` `*high` `{0}` `@repos` `#review` `due:2026-08-21` "
            + "`remind:2026-08-21T09:00` `repeat:weekly` `myday:2026-08-19` `after:a1b2c3`\n"
            + "\n"
            + "## Read last week's notes\n";

        var id = await Save(store, null, string.Format(CultureInfo.InvariantCulture, body, Open));
        store.Entries[id].RecordUsage("copy");
        store.Entries[id].AddProjectionRef(new ProjectionRef("org/repo", "42", "issue"));

        await Save(store, id, string.Format(CultureInfo.InvariantCulture, body, Ticked));

        var successor = store.Successor(id);

        // What the repeat is of comes across.
        Assert.Equal("Weekly review", successor.Title);
        Assert.Equal(Priority.High, successor.Priority);
        Assert.Equal("repos", successor.Area);
        Assert.Equal(["review"], successor.Tags);
        Assert.Equal(["a1b2c3"], successor.DependsOn);
        Assert.Equal("Read last week's notes", Assert.Single(successor.SubItems).Title);
        Assert.Equal(SubItemStatus.Pending, Assert.Single(successor.SubItems).Status);

        // What was about the occurrence rather than the repeat does not.
        Assert.Null(successor.RemindAt);
        Assert.Null(successor.InMyDayOn);
        Assert.Empty(successor.ProjectionRefs);
        Assert.Empty(successor.UsageEvents);
    }

    /// <summary>The chapters a repeat points at are part of what it is of: next
    /// week's review reads the same chapter as this week's.</summary>
    [Fact]
    public async Task A_successor_points_at_the_same_devbook_chapters()
    {
        var store = new InMemoryTaskRepository();

        var id = await Save(store, null, Text(Open));
        store.Entries[id].SetDevbookReferences([".devbook/domain/tasks/domain.md#task"]);

        await Save(store, id, Text(Ticked));

        Assert.Equal([".devbook/domain/tasks/domain.md#task"], store.Successor(id).DevbookReferences);
    }

    [Fact]
    public async Task A_completed_repeat_with_no_due_date_spawns_an_undated_successor()
    {
        var store = new InMemoryTaskRepository();

        // Nothing to anchor the repeat to. Substituting today would make the
        // schedule depend on the moment somebody happened to tick the entry off.
        var id = await Save(store, null, "# Tidy up\n`task` `!in-progress` `repeat:weekly`\n");
        await Save(store, id, "# Tidy up\n`task` `!in-progress` `completed:2026-08-21` `repeat:weekly`\n");

        var successor = store.Successor(id);

        Assert.Null(successor.DueOn);
        Assert.Equal(EntryStatus.Ready, successor.Status);
    }

    /// <summary>The status reaching Done is the work being over, not the person
    /// being finished with the occurrence: nothing spawns until they tick it.
    /// Ticking a Done occurrence then spawns exactly as ticking an open one does.</summary>
    [Fact]
    public async Task Reaching_Done_spawns_nothing_until_the_entry_is_ticked()
    {
        var store = new InMemoryTaskRepository();

        var id = await Save(store, null, Text(Open));
        await Save(store, id, Text("!done"));

        Assert.Single(store.Entries);
        Assert.Equal(EntryStatus.Done, store.Entries[id].Status);

        await Save(store, id, Text("!done` `completed:2026-08-25"));

        Assert.Equal(2, store.Entries.Count);
        Assert.Equal(EntryStatus.Done, store.Entries[id].Status);
        Assert.Equal(new DateOnly(2026, 8, 28), store.Successor(id).DueOn);
    }

    [Fact]
    public async Task An_entry_typed_in_as_already_done_spawns_nothing()
    {
        var store = new InMemoryTaskRepository();

        // A create has no previous status for the save to have moved the entry
        // from, so nothing was completed here — an entry arriving finished is a
        // record of something done rather than an occurrence just now finishing.
        await Save(store, null, Text(Ticked));

        Assert.Single(store.Entries);
    }

    [Theory]
    [InlineData("daily", "2026-08-22")]
    [InlineData("weekly", "2026-08-28")]
    [InlineData("monthly", "2026-09-21")]
    [InlineData("yearly", "2027-08-21")]
    [InlineData("2w", "2026-09-04")]
    // 21 August 2026 is a Friday, so the next working day is the Monday.
    [InlineData("weekdays", "2026-08-24")]
    public async Task The_successor_falls_due_on_the_next_date_the_repeat_produces(string repeat, string expected)
    {
        var store = new InMemoryTaskRepository();

        var id = await Save(store, null, Text(Open, repeat));
        await Save(store, id, Text(Ticked, repeat));

        Assert.Equal(DateOnly.Parse(expected, CultureInfo.InvariantCulture), store.Successor(id).DueOn);
    }

    /// <summary>The last day of a month repeating monthly clamps to the last day
    /// of a shorter one, because the alternative is a date that does not
    /// exist.</summary>
    [Fact]
    public async Task A_monthly_repeat_on_the_thirty_first_clamps_to_a_shorter_month()
    {
        var store = new InMemoryTaskRepository();

        var id = await Save(store, null, "# Pay the invoice\n`task` `!in-progress` `due:2026-01-31` `repeat:monthly`\n");
        await Save(store, id, "# Pay the invoice\n`task` `!in-progress` `completed:2026-08-21` `due:2026-01-31` `repeat:monthly`\n");

        Assert.Equal(new DateOnly(2026, 2, 28), store.Successor(id).DueOn);
    }

    /// <summary>The successor is the system's change set, not the tick's (local ADR
    /// 0086 §7), so taking back the person's tick is a decision apart from the spawn.</summary>
    [Fact]
    public async Task The_successor_is_saved_under_a_system_change_set_of_its_own()
    {
        var store = new InMemoryTaskRepository();
        var id = await Save(store, null, Text(Open));

        using (ChangeContext.Begin(ChangeActor.Person, "ticking"))
        {
            await Save(store, id, Text(Ticked));
        }

        var tick = store.SavedUnder[id];
        var spawn = store.SavedUnder[store.Successor(id).Id];

        Assert.Equal(ChangeActor.Person, tick?.Actor);
        Assert.Equal(ChangeActor.System, spawn?.Actor);
        Assert.NotEqual(tick!.Id, spawn!.Id);
    }
    private static string Text(string statusToken, string repeat = "weekly") =>
        $"# Weekly review\n`task` `{statusToken}` `due:2026-08-21` `repeat:{repeat}`\n";

    private static async Task<Guid> Save(InMemoryTaskRepository store, Guid? id, string rawText) =>
        (await SaveResult(store, id, rawText)).Entry.Id;

    private static async Task<SavedTaskDto> SaveResult(InMemoryTaskRepository store, Guid? id, string rawText)
    {
        // A registry that knows nothing, because none of these entries names a
        // repository: what is under test is the spawn, and resolution has to be
        // handed something either way.
        var result = await new SaveTaskFromTextCommandHandler(store, new FakeRepositoryDirectory())
            .Handle(new SaveTaskFromTextCommand(id, rawText, 0));

        var ok = Assert.IsType<Ok<SavedTaskDto>>(result.Value);
        return ok.Value;
    }
}
