using Backlog.Mobile.UI.Tasks;

namespace Backlog.Mobile.UI.UnitTests;

/// <summary>
/// The Today screen's order on its own: one open list, the timed tasks first by their
/// start and the rest after them in My Day order, then the ticked tasks under Done
/// today (<c>.devbook/domain/work/features.task.md#my-day</c>).
/// </summary>
public sealed class TodayPlanTests
{
    private static readonly DateTimeOffset Stamp = new(2026, 10, 7, 8, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 10, 7);

    [Fact]
    public void Timed_tasks_come_first_by_start_then_untimed_tasks_in_My_Day_order()
    {
        var untimedFirst = Row("Untimed first");
        var late = Row("Late", "15:00", 30);
        var untimedSecond = Row("Untimed second");
        var early = Row("Early", "09:30", 60);

        var plan = TodayPlan.For([untimedFirst, late, untimedSecond, early], Today);

        Assert.Equal(["Early", "Late", "Untimed first", "Untimed second"], plan.Open.Select(row => row.Task.Title));
    }

    [Fact]
    public void Tasks_starting_together_keep_their_My_Day_order()
    {
        var first = Row("First", "10:00", 60);
        var second = Row("Second", "10:00", 15);

        var plan = TodayPlan.For([first, second], Today);

        Assert.Equal(["First", "Second"], plan.Open.Select(row => row.Task.Title));
    }

    [Fact]
    public void A_ticked_task_is_done_whatever_its_status_and_an_unticked_done_task_is_open()
    {
        var ticked = Row("Ticked", "09:00", 30, completedOn: Today, status: "in_progress");
        var unticked = Row("Unticked", status: "done");

        var plan = TodayPlan.For([ticked, unticked], Today);

        Assert.Equal(["Ticked"], plan.Done.Select(row => row.Task.Title));
        Assert.Equal(["Unticked"], plan.Open.Select(row => row.Task.Title));
        Assert.Equal(2, plan.Total);
    }

    [Fact]
    public void An_empty_day_plans_nothing()
    {
        var plan = TodayPlan.For([], Today);

        Assert.Empty(plan.Open);
        Assert.Empty(plan.Done);
        Assert.Equal(0, plan.Total);
    }

    private static TaskViewRow Row(string title, string? at = null, int? minutes = null, DateOnly? completedOn = null, string status = "ready")
    {
        var change = TestTasks.Task(title, Stamp, inMyDayOn: Today, status: status);
        var task = change.Task with { AgendaAt = at, AgendaMinutes = minutes, CompletedOn = completedOn };
        return new TaskViewRow(change.Id, change.UpdatedAt, null, 0, task);
    }
}
