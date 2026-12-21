using Backlog.Modules.Work.Goals;
using Backlog.Modules.Work.Goals.Domain;
using Backlog.Modules.Work.Goals.Services;

namespace Backlog.Modules.Work.UnitTests.Goals;

/// <summary>
/// The rules a goal holds itself and its attachments to
/// (<c>.devbook/domain/work/domain.goal.invariants.md#goal</c>), and the one rule across goals
/// (<c>#goal-assignment</c>), one test or more per invariant.
/// </summary>
public sealed class GoalInvariantTests
{
    // --- Invariant: A goal has a title -------------------------------------------

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void A_goal_without_a_title_is_refused(string? title)
    {
        Assert.Equal("work.goal.has-a-title", Assert.IsType<Failure>(Goal.Create(NewId(), title, null, MakeGoal.Due).Value).Error.Code);

        var goal = MakeGoal.Named();
        Assert.Equal("work.goal.has-a-title", Assert.IsType<Failure>(goal.Rename(title).Value).Error.Code);
        Assert.Equal("Customers get paid faster", goal.Title);
    }

    [Fact]
    public void A_title_is_kept_trimmed()
    {
        Assert.Equal("Customers get paid faster", Assert.IsType<Ok<Goal>>(Goal.Create(NewId(), "  Customers get paid faster ", null, MakeGoal.Due).Value).Value.Title);
    }

    // --- A due date is optional (domain.md#goal) ---------------------------------

    [Fact]
    public void A_goal_without_a_due_date_is_set_without_one()
    {
        var goal = Goal.Create(NewId(), "Customers get paid faster", null, null);

        Assert.Null(Assert.IsType<Ok<Goal>>(goal.Value).Value.DueDate);
    }

    [Fact]
    public void A_due_date_can_be_cleared_and_set_again()
    {
        var goal = MakeGoal.Named();

        goal = Assert.IsType<Ok<Goal>>(goal.ChangeDueDate(null).Value).Value;
        Assert.Null(goal.DueDate);

        goal = Assert.IsType<Ok<Goal>>(goal.ChangeDueDate(new DateOnly(2026, 11, 6)).Value).Value;
        Assert.Equal(new DateOnly(2026, 11, 6), goal.DueDate);
    }

    // --- Invariant: An outcome is one line ---------------------------------------

    [Theory]
    [InlineData("Invoices settle\nin a day")]
    [InlineData("Invoices settle\r\nin a day")]
    public void An_outcome_of_more_than_one_line_is_refused(string outcome)
    {
        Assert.Equal("work.goal.outcome-is-one-line", Assert.IsType<Failure>(Goal.Create(NewId(), "T", outcome, MakeGoal.Due).Value).Error.Code);
        Assert.Equal("work.goal.outcome-is-one-line", Assert.IsType<Failure>(MakeGoal.Named().ChangeOutcome(outcome).Value).Error.Code);
    }

    [Fact]
    public void A_blank_outcome_is_none()
    {
        var goal = Assert.IsType<Ok<Goal>>(Goal.Create(NewId(), "T", "Invoices settle in a day", MakeGoal.Due).Value).Value;
        Assert.Equal("Invoices settle in a day", goal.Outcome);

        Assert.Null(Assert.IsType<Ok<Goal>>(goal.ChangeOutcome("  ").Value).Value.Outcome);
    }

    // --- Invariant: An item is attached to a goal once ---------------------------

    [Fact]
    public void Attaching_an_item_again_changes_nothing_and_keeps_its_first_day()
    {
        var task = Guid.NewGuid();
        var goal = MakeGoal.Named("G", MakeGoal.Task(task));

        goal = Attached(goal, Assert.IsType<Ok<GoalAttachment>>(GoalAttachment.ForTask(task, MakeGoal.Today.AddDays(3)).Value).Value);
        goal = Attached(goal, Assert.IsType<Ok<GoalAttachment>>(GoalAttachment.ForPlan("BANK-integration", MakeGoal.Today).Value).Value);
        goal = Attached(goal, Assert.IsType<Ok<GoalAttachment>>(GoalAttachment.ForPlan("+bank-integration", MakeGoal.Today).Value).Value);

        Assert.Equal(2, goal.Attachments.Length);
        Assert.Equal(MakeGoal.Today, goal.Attachments[0].AttachedOn);
    }

    [Fact]
    public void An_attachment_is_equal_by_kind_and_identity_alone()
    {
        Assert.Equal(
            Assert.IsType<Ok<GoalAttachment>>(GoalAttachment.ForPullRequest("JSdotNet/Backlog", 1338, MakeGoal.Today).Value).Value,
            Assert.IsType<Ok<GoalAttachment>>(GoalAttachment.ForPullRequest("jsdotnet/backlog", 1338, MakeGoal.Today.AddDays(1)).Value).Value);
        Assert.NotEqual(
            Assert.IsType<Ok<GoalAttachment>>(GoalAttachment.ForPullRequest("JSdotNet/Backlog", 1338, MakeGoal.Today).Value).Value,
            Assert.IsType<Ok<GoalAttachment>>(GoalAttachment.ForPullRequest("JSdotNet/Backlog", 1340, MakeGoal.Today).Value).Value);
    }

    // --- Invariant: Detaching an item the goal does not hold changes nothing -------

    [Fact]
    public void Detaching_an_item_the_goal_does_not_hold_changes_nothing()
    {
        var task = Guid.NewGuid();
        var plan = MakeGoal.Plan("bank-integration");
        var goal = MakeGoal.Named("G", MakeGoal.Task(task), plan);

        Assert.IsType<Failure>(goal.Detach(MakeGoal.Task(Guid.NewGuid())).Value);
        Assert.IsType<Failure>(goal.Detach(MakeGoal.Plan("goals-standup")).Value);
        Assert.Equal([MakeGoal.Task(task), plan], goal.Attachments);

        var detached = Assert.IsType<Ok<Goal>>(goal.Detach(MakeGoal.Task(task)).Value).Value;
        Assert.IsType<Failure>(detached.Detach(MakeGoal.Task(task)).Value);
        Assert.Equal([plan], detached.Attachments);
        Assert.Equal([MakeGoal.Task(task), plan], goal.Attachments);
    }

    // --- Invariant: A pull request attachment names its repository ---------------

    [Theory]
    [InlineData(null, 1338)]
    [InlineData(" ", 1338)]
    [InlineData("JSdotNet/Backlog", 0)]
    [InlineData("JSdotNet/Backlog", -4)]
    [InlineData("JSdotNet/Backlog", null)]
    public void A_pull_request_without_a_repository_or_a_number_is_refused(string? repository, int? number)
    {
        Assert.Equal(
            "work.goal.pull-request-names-its-repository",
            Assert.IsType<Failure>(GoalAttachment.ForPullRequest(repository, number, MakeGoal.Today).Value).Error.Code);
    }

    [Fact]
    public void A_plan_needs_its_tag_and_a_task_its_id()
    {
        Assert.Equal("work.plan_tag_required", Assert.IsType<Failure>(GoalAttachment.ForPlan("+", MakeGoal.Today).Value).Error.Code);
        Assert.Equal("work.task_required", Assert.IsType<Failure>(GoalAttachment.ForTask(Guid.Empty, MakeGoal.Today).Value).Error.Code);
        Assert.Equal("bank-integration", Assert.IsType<Ok<GoalAttachment>>(GoalAttachment.ForPlan(" +bank-integration ", MakeGoal.Today).Value).Value.Plan);
    }

    // --- Invariant: An item belongs to at most one goal (Goal Assignment) ---------

    /// <summary>Scenario "A task another goal holds": refused with the other goal's name,
    /// and the task stays where it was.</summary>
    [Fact]
    public void Attaching_an_item_another_goal_holds_is_refused_naming_that_goal()
    {
        var task = Guid.NewGuid();
        var search = MakeGoal.Named("Devbook search ships", MakeGoal.Task(task));
        var paid = MakeGoal.Named("Customers get paid faster");

        var assigned = GoalAssignment.Assign([search, paid], paid, MakeGoal.Task(task));

        var error = Assert.IsType<Failure>(assigned.Value).Error;
        Assert.Equal("work.goal.item-belongs-to-one-goal", error.Code);
        Assert.Equal(ErrorType.Conflict, error.Type);
        Assert.Equal("Already in Devbook search ships", error.Message);
        Assert.True(search.Holds(MakeGoal.Task(task)));
        Assert.Empty(paid.Attachments);
    }

    [Fact]
    public void A_plan_or_a_pull_request_belongs_to_one_goal_too()
    {
        var search = MakeGoal.Named("Devbook search ships", MakeGoal.Plan("+bank-integration"), MakeGoal.PullRequest("JSdotNet/Backlog", 1352));
        var paid = MakeGoal.Named("Customers get paid faster");

        Assert.IsType<Failure>(GoalAssignment.Assign([search, paid], paid, MakeGoal.Plan("bank-integration")).Value);
        Assert.IsType<Failure>(GoalAssignment.Assign([search, paid], paid, MakeGoal.PullRequest("jsdotnet/backlog", 1352)).Value);
    }

    /// <summary>Asked to move it, the item leaves the other goal in the same change, so it
    /// is never in two; the goal it left is answered so it is saved too.</summary>
    [Fact]
    public void Moving_an_item_takes_it_out_of_the_other_goal()
    {
        var task = Guid.NewGuid();
        var search = MakeGoal.Named("Devbook search ships", MakeGoal.Task(task));
        var paid = MakeGoal.Named("Customers get paid faster");

        var assigned = GoalAssignment.Assign([search, paid], paid, MakeGoal.Task(task), move: true);

        var (target, movedFrom) = Assert.IsType<Ok<GoalAssigned>>(assigned.Value).Value;
        Assert.Equal(search, movedFrom);
        Assert.False(movedFrom!.Holds(MakeGoal.Task(task)));
        Assert.True(target.Holds(MakeGoal.Task(task)));
        Assert.True(search.Holds(MakeGoal.Task(task)));
    }

    [Fact]
    public void Attaching_to_the_goal_that_holds_it_already_is_no_conflict()
    {
        var task = Guid.NewGuid();
        var paid = MakeGoal.Named("Customers get paid faster", MakeGoal.Task(task));

        var assigned = GoalAssignment.Assign([paid], paid, MakeGoal.Task(task));

        var (target, movedFrom) = Assert.IsType<Ok<GoalAssigned>>(assigned.Value).Value;
        Assert.Null(movedFrom);
        Assert.Single(target.Attachments);
    }

    /// <summary>A task held directly by one goal while another holds its plan is no
    /// conflict: the rule is over attachments, and the counting gives the entry to the goal
    /// that holds it directly (see <see cref="GoalCountingTests"/>).</summary>
    [Fact]
    public void A_task_another_goal_holds_through_its_plan_may_be_attached_directly()
    {
        var task = Guid.NewGuid();
        var paid = MakeGoal.Named("Customers get paid faster", MakeGoal.Plan("+bank-integration"));
        var search = MakeGoal.Named("Devbook search ships");

        Assert.IsType<Ok<GoalAssigned>>(GoalAssignment.Assign([paid, search], search, MakeGoal.Task(task)).Value);
    }

    private static GoalId NewId() => new(Guid.NewGuid());

    private static Goal Attached(Goal goal, GoalAttachment item) => Assert.IsType<Ok<Goal>>(goal.Attach(item).Value).Value;
}
