using Backlog.Modules.Work.Abstractions.Tasks.DataTransferObjects;
using Backlog.Modules.Work.Tasks.Extensions;
using Backlog.Modules.Work.Tasks.Features.SetPlannedHours;
using JSdotNet.Domain.Testing;
using JSdotNet.Validation;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Work.UnitTests.Tasks.Rules;

/// <summary>
/// The boundary proof for each <c>[Rule&lt;T&gt;]</c> on a Tasks command (local ADRs 0079 and 0085
/// §12): the command is validated by <see cref="CommandValidator"/> over the services
/// <c>AddTasksModule()</c> registers, the step the handler pipeline runs before the handler. With
/// the rule knocked out the command passes, so the test fails.
/// </summary>
public sealed class TaskCommandRuleProofs
{
    private static async Task<Result> ValidateAsync(object command)
    {
        await using var services = new ServiceCollection().AddTasksModule().BuildServiceProvider();
        return await CommandValidator.ValidateAsync(command, services, TestContext.Current.CancellationToken);
    }

    [ProofFact("work.task.planned-hours-within-a-day", Adapter = typeof(PlannedHoursWithinADayOnCommand))]
    public async Task The_set_planned_hours_command_refuses_a_figure_of_more_than_a_day()
    {
        var command = new SetPlannedHoursCommand(
            Guid.NewGuid(),
            [new PlannedHoursDto(new DateOnly(2026, 12, 4), 3m), new PlannedHoursDto(new DateOnly(2026, 12, 5), 25m)]);

        var result = await ValidateAsync(command);

        var refused = Assert.IsType<Failure>(result.Value);
        Assert.Equal(
            [("work.task.planned-hours-within-a-day", "Planned hours of 25 are not more than 0 and at most 24.")],
            refused.Errors.Select(error => (error.Code, error.Message)));
    }
}
