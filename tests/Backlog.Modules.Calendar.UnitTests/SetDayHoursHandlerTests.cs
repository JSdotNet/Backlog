using Backlog.Modules.Calendar.Contracts;
using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.Modules.Work.Contracts.Tasks.DataTransferObjects;

namespace Backlog.Modules.Calendar.UnitTests;

/// <summary>
/// Setting or removing a day's planned hours from the Calendar (local ADR 0099 §2): the day
/// merged into the task's blocks by the rule the Tasks pane writes by, nothing written when the
/// day already reads so, Work's refusal passed on in its words, two quick edits taking turns,
/// and refused in a host composed without Tasks.
/// </summary>
public sealed class SetDayHoursHandlerTests
{
    private static readonly DateOnly Monday = new(2026, 11, 16);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Setting_a_days_hours_adds_its_block_and_keeps_the_other_days()
    {
        var task = Entry("Refactor sync", hours: [new PlannedHoursDto(Monday.AddDays(2), 1m)]);
        var items = new FakeTaskItems(task);
        var handler = new SetDayHoursHandler(items, items);

        Assert.Null(Refusal(await handler.Handle(new SetDayHours.Command(task.Id, Monday, 3m), Ct)));

        var (id, blocks) = Assert.Single(items.HoursWrites);
        Assert.Equal(task.Id, id);
        Assert.Equal([new PlannedHoursDto(Monday, 3m), new PlannedHoursDto(Monday.AddDays(2), 1m)], blocks);
    }

    [Fact]
    public async Task Changing_a_days_hours_replaces_its_block()
    {
        var task = Entry("Refactor sync", hours: [new PlannedHoursDto(Monday, 1m), new PlannedHoursDto(Monday.AddDays(2), 1m)]);
        var items = new FakeTaskItems(task);
        var handler = new SetDayHoursHandler(items, items);

        Refusal(await handler.Handle(new SetDayHours.Command(task.Id, Monday, 4m), Ct));

        Assert.Equal([new PlannedHoursDto(Monday, 4m), new PlannedHoursDto(Monday.AddDays(2), 1m)], Assert.Single(items.HoursWrites).Blocks);
    }

    [Fact]
    public async Task No_hours_removes_the_days_block_and_keeps_the_other_days()
    {
        var task = Entry("Refactor sync", hours: [new PlannedHoursDto(Monday, 1m), new PlannedHoursDto(Monday.AddDays(2), 1m)]);
        var items = new FakeTaskItems(task);
        var handler = new SetDayHoursHandler(items, items);

        Refusal(await handler.Handle(new SetDayHours.Command(task.Id, Monday, null), Ct));

        Assert.Equal([new PlannedHoursDto(Monday.AddDays(2), 1m)], Assert.Single(items.HoursWrites).Blocks);
    }

    [Fact]
    public async Task The_same_figure_again_or_removing_a_block_that_is_not_there_writes_nothing()
    {
        var task = Entry("Refactor sync", hours: [new PlannedHoursDto(Monday, 2m)]);
        var items = new FakeTaskItems(task);
        var handler = new SetDayHoursHandler(items, items);

        Assert.Null(Refusal(await handler.Handle(new SetDayHours.Command(task.Id, Monday, 2m), Ct)));
        Assert.Null(Refusal(await handler.Handle(new SetDayHours.Command(task.Id, Monday.AddDays(1), null), Ct)));

        Assert.Empty(items.HoursWrites);
    }

    [Fact]
    public async Task A_refused_figure_comes_back_in_words()
    {
        var task = Entry("Refactor sync");
        var items = new FakeTaskItems(task) { Refusal = Error.Validation(PlannedHoursRules.WithinADay.Id, "Planned hours of 25 are not more than 0 and at most 24.") };
        var handler = new SetDayHoursHandler(items, items);

        var refusal = Refusal(await handler.Handle(new SetDayHours.Command(task.Id, Monday, 25m), Ct));

        Assert.Equal("Planned hours of 25 are not more than 0 and at most 24.", refusal);
    }

    [Fact]
    public async Task Hours_for_a_task_that_is_gone_are_refused()
    {
        var items = new FakeTaskItems();
        var handler = new SetDayHoursHandler(items, items);

        Assert.Equal("That task no longer exists.", Refusal(await handler.Handle(new SetDayHours.Command(Guid.NewGuid(), Monday, 2m), Ct)));
        Assert.Empty(items.HoursWrites);
    }

    /// <summary>Two quick edits on one task — Monday, then Tuesday — each load and save the
    /// whole list of blocks; the second must see the first, or it saves Monday away.</summary>
    [Fact]
    public async Task Two_hours_edits_in_quick_succession_keep_both_days()
    {
        var task = Entry("Refactor sync");
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var items = new FakeTaskItems(task) { ReadGate = gate.Task };
        var handler = new SetDayHoursHandler(items, items);

        var monday = handler.Handle(new SetDayHours.Command(task.Id, Monday, 2m), Ct);
        var tuesday = handler.Handle(new SetDayHours.Command(task.Id, Monday.AddDays(1), 3m), Ct);
        gate.SetResult();

        Assert.Null(Refusal(await monday));
        Assert.Null(Refusal(await tuesday));
        Assert.Equal(
            [new PlannedHoursDto(Monday, 2m), new PlannedHoursDto(Monday.AddDays(1), 3m)],
            items.HoursWrites[^1].Blocks);
    }

    [Fact]
    public async Task Without_tasks_a_days_hours_are_refused()
    {
        var refusal = Refusal(await new SetDayHoursHandler().Handle(new SetDayHours.Command(Guid.NewGuid(), Monday, 2m), Ct));

        Assert.Equal("There are no tasks on this Calendar.", refusal);
    }

    /// <summary>The refusal in words, or null for a write that landed.</summary>
    private static string? Refusal(Result result) => result is Failure { Error: var error } ? error.Message : null;

    private static TaskView Entry(string title, DateOnly? dueOn = null, IReadOnlyList<PlannedHoursDto>? hours = null) =>
        FakeTaskItems.Entry(title, dueOn, hours: hours);
}
