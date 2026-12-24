using Backlog.Modules.Work.Contracts.Goals;
using Backlog.Modules.Work.Contracts.Goals.DataTransferObjects;
using Backlog.Modules.Work.Goals.Extensions;
using JSdotNet.Domain.Testing;
using JSdotNet.Validation;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Work.UnitTests.Goals.Rules;

/// <summary>
/// The boundary proof for each <c>[Rule&lt;T&gt;]</c> on a Goals command (local ADRs 0079 and 0085 §12):
/// the command is validated by <see cref="CommandValidator"/> over the services <c>AddGoalsModule()</c>
/// registers, the step the handler pipeline runs before the handler. With the rule knocked out the
/// command passes, so the test fails.
/// Where a record several commands carry holds the rule, the proof runs each of them.
/// </summary>
public sealed class GoalCommandRuleProofs
{
    private static async Task IsRefusedAsync(string rule, string message, params object[] commands)
    {
        await using var services = new ServiceCollection().AddGoalsModule().BuildServiceProvider();

        foreach (var command in commands)
        {
            var result = await CommandValidator.ValidateAsync(command, services, TestContext.Current.CancellationToken);

            var refused = Assert.IsType<Failure>(result.Value);
            Assert.Equal([(rule, message)], refused.Errors.Select(error => (error.Code, error.Message)));
        }
    }

    [ProofFact("work.goal.has-a-title", Adapter = typeof(GoalToCreateHasATitle))]
    public Task A_goal_is_not_created_without_a_title() =>
        IsRefusedAsync(
            "work.goal.has-a-title",
            "A goal needs a title.",
            new CreateGoal.Command("   ", null, null));

    [ProofFact("work.goal.outcome-is-one-line", Adapter = typeof(GoalToCreateOutcomeIsOneLine))]
    public Task A_goal_is_not_created_with_an_outcome_of_two_lines() =>
        IsRefusedAsync(
            "work.goal.outcome-is-one-line",
            "A goal's outcome is one line.",
            new CreateGoal.Command("Launch", "One\nTwo", null));

    [ProofFact("work.goal.has-a-title", Adapter = typeof(EditedGoalHasATitle))]
    public Task A_goal_is_not_edited_to_no_title() =>
        IsRefusedAsync(
            "work.goal.has-a-title",
            "A goal needs a title.",
            new EditGoal.Command(Guid.NewGuid(), "", null, null));

    [ProofFact("work.goal.outcome-is-one-line", Adapter = typeof(EditedGoalOutcomeIsOneLine))]
    public Task A_goal_is_not_edited_to_an_outcome_of_two_lines() =>
        IsRefusedAsync(
            "work.goal.outcome-is-one-line",
            "A goal's outcome is one line.",
            new EditGoal.Command(Guid.NewGuid(), "Launch", "One\rTwo", null));

    [ProofFact("work.goal.pull-request-names-its-repository", Adapter = typeof(PullRequestToAttachNamesItsRepository))]
    public Task A_pull_request_without_its_repository_is_neither_attached_nor_detached() =>
        IsRefusedAsync(
            "work.goal.pull-request-names-its-repository",
            "A pull request is named by its repository and a number above zero.",
            new AttachToGoal.Command(Guid.NewGuid(), GoalItemDto.ForPullRequest("  ", 12)),
            new AttachToGoal.Command(Guid.NewGuid(), GoalItemDto.ForPullRequest("JSdotNet/Backlog", 0)),
            new DetachFromGoal.Command(Guid.NewGuid(), GoalItemDto.ForPullRequest("  ", 12)));

    [ProofFact("work.impediment.has-a-title", Adapter = typeof(ImpedimentToRaiseHasATitle))]
    public Task An_impediment_is_not_raised_without_a_title() =>
        IsRefusedAsync(
            "work.impediment.has-a-title",
            "An impediment needs a title.",
            new RaiseImpediment.Command(null),
            new RaiseImpediment.Command("  "));

    [ProofFact("work.impediment.held-back-item-names-its-identity", Adapter = typeof(HeldBackItemToLinkNamesItsIdentity))]
    public Task An_item_without_its_whole_identity_is_neither_raised_with_linked_nor_unlinked() =>
        IsRefusedAsync(
            "work.impediment.held-back-item-names-its-identity",
            "Name a held-back task by its id, a pull request by its repository and number, and a plan by its tag.",
            new RaiseImpediment.Command("Bank files", [HeldBackItemDto.ForTask(Guid.NewGuid()), HeldBackItemDto.ForPlan(" + ")]),
            new HoldBackItem.Command(Guid.NewGuid(), HeldBackItemDto.ForPullRequest(" ", 3)),
            new HoldBackItem.Command(Guid.NewGuid(), new HeldBackItemDto((HeldBackKind)42, Guid.NewGuid())),
            new ReleaseItem.Command(Guid.NewGuid(), HeldBackItemDto.ForTask(Guid.Empty)));
}
