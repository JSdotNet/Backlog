using Backlog.Modules.Calendar.Contracts;
using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.Modules.Work.Contracts.Tasks.DataTransferObjects;

namespace Backlog.Modules.Calendar.UnitTests;

/// <summary>
/// Moving a task's due date from the Calendar (local ADR 0099 §2): sent through Work's own
/// due-date command, its refusal passed on in Work's words, and refused in a host composed
/// without Tasks.
/// </summary>
public sealed class MoveTaskDueHandlerTests
{
    private static readonly DateOnly Monday = new(2026, 11, 16);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Moving_a_task_sets_its_due_date_through_the_tasks_port()
    {
        var task = Entry("Refactor sync", dueOn: Monday);
        var items = new FakeTaskItems(task);
        var handler = new MoveTaskDueHandler(items);

        var refusal = Refusal(await handler.Handle(new MoveTaskDue.Command(task.Id, Monday.AddDays(2)), Ct));

        Assert.Null(refusal);
        Assert.Equal([(task.Id, (DateOnly?)Monday.AddDays(2))], items.DueWrites);
    }

    [Fact]
    public async Task A_refused_due_date_comes_back_in_words()
    {
        var items = new FakeTaskItems { Refusal = Error.NotFound("entry.not_found", "That entry no longer exists.") };
        var handler = new MoveTaskDueHandler(items);

        var refusal = Refusal(await handler.Handle(new MoveTaskDue.Command(Guid.NewGuid(), Monday), Ct));

        Assert.Equal("That entry no longer exists.", refusal);
    }

    [Fact]
    public async Task Without_tasks_a_move_is_refused()
    {
        var refusal = Refusal(await new MoveTaskDueHandler().Handle(new MoveTaskDue.Command(Guid.NewGuid(), Monday), Ct));

        Assert.Equal("There are no tasks on this Calendar.", refusal);
    }

    /// <summary>The refusal in words, or null for a write that landed.</summary>
    private static string? Refusal(Result result) => result is Failure { Error: var error } ? error.Message : null;

    private static TaskView Entry(string title, DateOnly? dueOn = null, IReadOnlyList<PlannedHoursDto>? hours = null) =>
        FakeTaskItems.Entry(title, dueOn, hours: hours);
}
