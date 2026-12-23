using Backlog.Modules.Work.Contracts.Plans;
using Backlog.Modules.Work.Plans.Extensions;
using JSdotNet.Domain.Testing;
using JSdotNet.Validation;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Work.UnitTests.Plans.Rules;

/// <summary>
/// The boundary proof for each <c>[Rule&lt;T&gt;]</c> on a Plans command (local ADRs 0079 and 0085 §12):
/// the command is validated by <see cref="CommandValidator"/> over the services <c>AddRoadmapModule()</c>
/// registers, the step the handler pipeline runs before the handler. With the rule knocked out the
/// command passes, so the test fails.
/// Where a record several commands carry holds the rule, the proof runs each of them.
/// </summary>
public sealed class PlanCommandRuleProofs
{
    private static async Task IsRefusedAsync(string rule, string message, params object[] commands)
    {
        await using var services = new ServiceCollection().AddRoadmapModule().BuildServiceProvider();

        foreach (var command in commands)
        {
            var result = await CommandValidator.ValidateAsync(command, services, TestContext.Current.CancellationToken);

            var refused = Assert.IsType<Failure>(result.Value);
            Assert.Equal([(rule, message)], refused.Errors.Select(error => (error.Code, error.Message)));
        }
    }

    [ProofFact("work.plan.a-window-does-not-end-before-it-starts", Adapter = typeof(PlannedItemDoesNotEndBeforeItStarts))]
    public Task An_item_is_neither_added_nor_updated_with_a_window_that_ends_before_it_starts() =>
        IsRefusedAsync(
            "work.plan.a-window-does-not-end-before-it-starts",
            $"Planned work cannot end before it starts — {new DateOnly(2026, 12, 3):d MMM yyyy} is before {new DateOnly(2026, 12, 4):d MMM yyyy}.",
            new AddItem.Command("Parser", new DateOnly(2026, 12, 4), new DateOnly(2026, 12, 3)),
            new UpdateItem.Command(Guid.NewGuid(), "Parser", new DateOnly(2026, 12, 4), new DateOnly(2026, 12, 3), PlanningPriority.Medium));

    [ProofFact("work.plan.a-window-does-not-end-before-it-starts", Adapter = typeof(RescheduledItemDoesNotEndBeforeItStarts))]
    public Task An_item_is_not_rescheduled_to_a_window_that_ends_before_it_starts() =>
        IsRefusedAsync(
            "work.plan.a-window-does-not-end-before-it-starts",
            $"Planned work cannot end before it starts — {new DateOnly(2026, 12, 3):d MMM yyyy} is before {new DateOnly(2026, 12, 4):d MMM yyyy}.",
            new RescheduleItem.Command(Guid.NewGuid(), new DateOnly(2026, 12, 4), new DateOnly(2026, 12, 3)));

    [ProofFact("work.plan.nothing-waits-for-itself", Adapter = typeof(DependencyToAddIsNotOnItself))]
    public Task Nothing_is_made_to_wait_for_itself() =>
        IsRefusedAsync(
            "work.plan.nothing-waits-for-itself",
            "Something cannot wait for itself.",
            new AddDependency.Command(Guid.Parse("0f8fad5b-d9cb-469f-a165-70867728950e"), Guid.Parse("0f8fad5b-d9cb-469f-a165-70867728950e")));
}
