using Backlog.Mobile.UI.Tasks;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects;

using Microsoft.Extensions.Time.Testing;

namespace Backlog.Mobile.UI.UnitTests;

/// <summary>
/// A step ticked off on a task's own page, as the reader meets it from Today: the
/// count moves and the step is written as the status of the task's sub-item
/// (.devbook/domain/work/requirements.task.md#requirement-a-step-ticked-on-the-phone-ticks-the-tasks-sub-item).
/// </summary>
public sealed class TaskPageStepTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 7, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 10, 7);

    private static readonly Guid Id = Guid.Parse("0199b6a0-0000-7000-8000-0000000000ba");
    private static readonly Guid First = Guid.Parse("0199b6a0-0000-7000-8000-0000000000b1");
    private static readonly Guid Second = Guid.Parse("0199b6a0-0000-7000-8000-0000000000b2");
    private static readonly Guid Third = Guid.Parse("0199b6a0-0000-7000-8000-0000000000b3");

    /// <summary>Requirement "A step ticked on the phone ticks the task's sub-item",
    /// .devbook/domain/work/requirements.task.md.</summary>
    [Fact]
    public void From_the_task_s_page()
    {
        // Given the phone shows the page of a task in today's My Day with three steps,
        // reading "0 of 3"
        var tasks = new ScriptedTaskService(TestTasks.Task(
            "Write sync conflict tests", Now, inMyDayOn: Today, id: Id,
            contentMd: """
                ## List the conflict cases

                ## Cover the offline-edit case

                ## Run the suite
                """,
            subItems:
            [
                new SubItemPayload(First, "List the conflict cases", "pending", null, 0),
                new SubItemPayload(Second, "Cover the offline-edit case", "pending", null, 1),
                new SubItemPayload(Third, "Run the suite", "pending", null, 2)
            ]));
        using var host = ShellHost.Paired(clock: new FakeTimeProvider(Now), tasks: tasks);
        var app = host.Open($"tasks/{Id}");

        app.WaitForAssertion(() => Assert.Equal("0 of 3", app.Find("[data-testid='task-detail-steps-count']").TextContent));
        tasks.State = InboxServiceState.Unreachable;

        // When the reader ticks off the first step
        app.FindAll("[data-testid='task-detail-step-box'] input")[0].Change(true);

        // Then the page reads "1 of 3" and the first step is ticked off — the status of
        // the task's first sub-item
        app.WaitForAssertion(() =>
        {
            Assert.Equal("1 of 3", app.Find("[data-testid='task-detail-steps-count']").TextContent);
            Assert.Equal(
                ["true", "false", "false"],
                app.FindAll("[data-testid='task-detail-step']").Select(step => step.GetAttribute("data-done")));
        });
        var row = host.Service<TaskViewProjection>().Find(Id)!;
        Assert.Equal(["done", "pending", "pending"], row.Task.SubItems.OrderBy(step => step.Order).Select(step => step.Status));
    }
}
