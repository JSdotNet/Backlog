using Backlog.Modules.Work.Tasks.DomainModels;
using Backlog.Modules.Work.Tasks.Services;
using JSdotNet.Domain.Testing;

namespace Backlog.Modules.Work.Tasks.UnitTests.Rules;

/// <summary>
/// One proving test per Task invariant a type other than the aggregate enforces, declared
/// on that type (local ADR 0079): <see cref="PlannedHoursBlock"/>, <see cref="AgendaTime"/>,
/// <see cref="EntryTextParser"/> and the text save's <c>TaskEntryFields</c>.
/// </summary>
public sealed class TaskValueRuleProofs
{
    private static readonly DateOnly Today = new(2026, 10, 7);

    [ProofFact("work.task.planned-hours-within-a-day")]
    public void A_figure_of_none_or_more_than_a_day_is_refused()
    {
        Assert.Null(PlannedHoursBlock.TryCreate(Today, 0m));
        Assert.Null(PlannedHoursBlock.TryCreate(Today, 24.5m));
        Assert.Equal(24m, PlannedHoursBlock.TryCreate(Today, 24m)!.Hours);
    }

    [ProofFact("work.task.planned-hours-in-quarters")]
    public void A_figure_is_kept_in_quarters_of_an_hour()
    {
        Assert.Equal(2.5m, PlannedHoursBlock.TryCreate(Today, 2.4m)!.Hours);
    }

    [ProofFact("work.task.agenda-duration-is-positive")]
    public void An_agenda_duration_of_no_minutes_is_refused()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new AgendaTime(new TimeOnly(9, 0), 0));
    }

    [ProofFact("work.task.start-alone-is-thirty-minutes")]
    public void A_start_alone_runs_for_thirty_minutes()
    {
        Assert.Equal(30, new AgendaTime(new TimeOnly(9, 0)).DurationMinutes);
    }

    [ProofFact("work.task.duration-needs-a-start")]
    public void A_duration_without_a_start_is_refused_as_unreadable()
    {
        var parsed = EntryTextParser.Parse("# Standup\n`task` `myday:2026-10-07` `for:45m`\n");

        Assert.Null(parsed.AgendaTime);
        Assert.Contains(new EntryTextParser.UnreadableToken("for", "45m"), parsed.Unreadable!);
    }

    [ProofFact("work.task.my-day-move-drops-carried-slot")]
    public void A_text_save_that_moves_my_day_drops_the_slot_carried_along()
    {
        var task = new TaskItem("Standup", string.Empty, EntryType.Task);
        task.SetInMyDayOn(Today);
        task.SetAgendaTime(new AgendaTime(new TimeOnly(10, 45), 45));

        TaskEntryFields.ApplyToExisting(
            task,
            EntryTextParser.Parse("# Standup\n`task` `myday:2026-10-08` `at:10:45` `for:45m`\n"));

        Assert.Equal(Today.AddDays(1), task.InMyDayOn);
        Assert.Null(task.AgendaTime);
    }
}
