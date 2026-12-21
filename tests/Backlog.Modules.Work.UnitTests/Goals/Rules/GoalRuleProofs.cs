using Backlog.Modules.Work.Goals.Domain;
using Backlog.Modules.Work.Goals.Domain.Rules;
using Backlog.Modules.Work.Goals.Services;
using JSdotNet.Domain.Testing;

namespace Backlog.Modules.Work.UnitTests.Goals.Rules;

/// <summary>
/// One proving test per rule a goal holds — <see cref="GoalRules"/>, the rule
/// <see cref="GoalAttachment"/> declares and the one <see cref="GoalAssignment"/> declares across
/// goals (local ADR 0079 §4). Each <c>[ProofFact]</c> runs twice: as written, and with its rule
/// knocked out, where it has to fail on an assertion for the rule to read PROVEN. The id is the
/// invariant chapter's <c>rule:</c> in <c>.devbook/domain/work/domain.goal.invariants.md</c>.
/// </summary>
public sealed class GoalRuleProofs
{
    [ProofFact("work.goal.has-a-title")]
    public void A_blank_title_is_refused_and_the_goal_keeps_its_own()
    {
        var goal = MakeGoal.Named();

        var renamed = goal.Rename("   ");

        Assert.Equal("work.goal.has-a-title", Assert.IsType<Failure>(renamed.Value).Error.Code);
        Assert.Equal("Customers get paid faster", goal.Title);
        Assert.Equal("work.goal.has-a-title", Assert.IsType<Failure>(Goal.Create(new GoalId(Guid.NewGuid()), "   ", null, MakeGoal.Due).Value).Error.Code);
    }

    [ProofFact("work.goal.outcome-is-one-line")]
    public void An_outcome_of_two_lines_is_refused_and_the_outcome_stays()
    {
        var goal = MakeGoal.Named();

        var changed = goal.ChangeOutcome("Invoices are paid\nwithin a week");

        Assert.Equal("work.goal.outcome-is-one-line", Assert.IsType<Failure>(changed.Value).Error.Code);
        Assert.Null(goal.Outcome);
    }

    [ProofFact("work.goal.item-attached-once")]
    public void Attaching_an_item_again_keeps_one_attachment_and_its_first_day()
    {
        var goal = MakeGoal.Named();
        var first = MakeGoal.Plan("bank-integration");

        goal = Assert.IsType<Ok<Goal>>(goal.Attach(first).Value).Value;
        goal = Assert.IsType<Ok<Goal>>(goal.Attach(Assert.IsType<Ok<GoalAttachment>>(GoalAttachment.ForPlan("+BANK-integration", MakeGoal.Today.AddDays(3)).Value).Value).Value).Value;

        Assert.Equal(MakeGoal.Today, Assert.Single(goal.Attachments).AttachedOn);
    }

    /// <summary>A detach of what the goal does not hold answers the rule's error and leaves its
    /// attachments as they were; with the rule knocked out it answers success.</summary>
    [ProofFact("work.goal.detach-of-nothing-changes-nothing")]
    public void Detaching_an_item_the_goal_does_not_hold_answers_that_nothing_changed()
    {
        var held = MakeGoal.Task(Guid.NewGuid());
        var goal = MakeGoal.Named("Customers get paid faster", held);

        var detached = goal.Detach(MakeGoal.Task(Guid.NewGuid()));

        Assert.Equal("work.goal.detach-of-nothing-changes-nothing", Assert.IsType<Failure>(detached.Value).Error.Code);
        Assert.Equal([held], goal.Attachments);
    }

    [ProofFact("work.goal.pull-request-names-its-repository")]
    public void A_pull_request_without_a_repository_or_a_positive_number_is_refused()
    {
        var withoutRepository = GoalAttachment.ForPullRequest("  ", 412, MakeGoal.Today);
        var withoutNumber = GoalAttachment.ForPullRequest("acme/payments", 0, MakeGoal.Today);

        Assert.Equal("work.goal.pull-request-names-its-repository", Assert.IsType<Failure>(withoutRepository.Value).Error.Code);
        Assert.Equal("work.goal.pull-request-names-its-repository", Assert.IsType<Failure>(withoutNumber.Value).Error.Code);
    }

    [ProofFact("work.goal.item-belongs-to-one-goal")]
    public void Attaching_an_item_another_goal_holds_is_refused_and_moving_it_takes_it_out()
    {
        var task = MakeGoal.Task(Guid.NewGuid());
        var holder = MakeGoal.Named("Customers get paid faster", task);
        var target = MakeGoal.Named("Month-end closes in a day");
        IReadOnlyList<Goal> all = [holder, target];

        var refused = GoalAssignment.Assign(all, target, task);

        Assert.Equal("work.goal.item-belongs-to-one-goal", Assert.IsType<Failure>(refused.Value).Error.Code);
        Assert.False(target.Holds(task));

        var moved = GoalAssignment.Assign(all, target, task, move: true);

        var (attachedTo, movedFrom) = Assert.IsType<Ok<GoalAssigned>>(moved.Value).Value;
        Assert.Equal(holder, movedFrom);
        Assert.False(movedFrom!.Holds(task));
        Assert.True(attachedTo.Holds(task));
    }
}
