
namespace Backlog.Modules.Work.Abstractions.Goals;

/// <summary>
/// Every way working with goals and impediments can be refused, named once. A refusal a named
/// rule makes answers with that rule's id as its code — the <c>rule:</c> of its invariant in
/// <c>.devbook/domain/work/domain.goal.invariants.md</c> or
/// <c>domain.impediment.invariants.md</c> (local ADR 0079) — so a screen, an MCP client and a
/// skill match on the rule rather than on a message. The rest keep the codes the module has
/// always published, because no invariant names them.
/// <para>
/// The factories live here, not beside the rules, because the UI and the adapters reference
/// only this assembly. Each keeps the error type and message it always had: a refusal that was a
/// conflict stays one, which a <c>Guard</c>'s own validation error could not say.
/// </para>
/// </summary>
public static class GoalsErrors
{
    // --- Goals (.devbook/domain/work/domain.goal.invariants.md#goal) ---------------

    public static Error PlanTagRequired() =>
        Error.Validation("work.plan_tag_required", "Name the plan by its plan tag.");

    public static Error GoalNotFound(Guid goalId) =>
        Error.NotFound("work.goal_not_found", $"There is no goal {goalId}.");

    public static Error GoalWithoutTitle() =>
        Error.Validation("work.goal.has-a-title", "A goal needs a title.");

    public static Error OutcomeNotOneLine() =>
        Error.Validation("work.goal.outcome-is-one-line", "A goal's outcome is one line.");

    public static Error PullRequestWithoutRepository() =>
        Error.Validation(
            "work.goal.pull-request-names-its-repository",
            "A pull request is named by its repository and a number above zero.");

    public static Error TaskRequired() =>
        Error.Validation("work.task_required", "Name the task by its id.");

    public static Error AttachmentKindNotAllowed(GoalAttachmentKind kind) =>
        Error.Validation("work.attachment_kind_not_allowed", $"A goal holds plans, tasks and pull requests, not '{kind}'.");

    /// <summary>The code <see cref="ItemInOtherGoal"/> refuses with — the rule id a screen
    /// matches on to offer the move instead.</summary>
    public const string ItemInOtherGoalCode = "work.goal.item-belongs-to-one-goal";

    /// <summary>The item is another goal's (<c>.devbook/domain/work/requirements.goals.md#requirement-an-item-belongs-to-at-most-one-goal</c>);
    /// the message names that goal, as the requirement asks.</summary>
    public static Error ItemInOtherGoal(string goalTitle) =>
        Error.Conflict(ItemInOtherGoalCode, $"Already in {goalTitle}");

    // --- Impediments (.devbook/domain/work/domain.impediment.invariants.md#impediment) ---

    public static Error ImpedimentNotFound(Guid impedimentId) =>
        Error.NotFound("work.impediment_not_found", $"There is no impediment {impedimentId}.");

    /// <summary>An edit the phone asked for that the impediment did not take: it already says
    /// so, or the field no longer says what the phone saw.</summary>
    public static Error ImpedimentEditNotApplied(Guid impedimentId) =>
        Error.Conflict("work.impediment_edit_not_applied", $"Impediment {impedimentId} did not take the edit from the phone.");

    /// <summary>A held-back item that does not name its whole identity: a task without its
    /// id, a pull request without its repository or a number above zero, or a plan without a
    /// tag (<c>.devbook/domain/work/domain.impediment.invariants.md#invariant-a-held-back-item-names-its-whole-identity</c>).</summary>
    public static Error HeldBackItemWithoutIdentity() =>
        Error.Validation(
            "work.impediment.held-back-item-names-its-identity",
            "Name a held-back task by its id, a pull request by its repository and number, and a plan by its tag.");

    public static Error ImpedimentWithoutTitle() =>
        Error.Validation("work.impediment.has-a-title", "An impediment needs a title.");

    /// <summary>A move the state order does not allow: backwards, to the state it is in, or
    /// skipping a state other than Escalated.</summary>
    public static Error ImpedimentMoveNotAllowed(ImpedimentState from, ImpedimentState to) =>
        Error.Conflict(
            "work.impediment.moves-forward",
            $"An impediment moves forward from New to Reported, Escalated and Being handled; {from} cannot move to {to}.");

    public static Error ImpedimentResolved() =>
        Error.Conflict(
            "work.impediment.resolved-stays-resolved",
            "A resolved impediment stays resolved. Raise a new one when the blocker comes back.");

    /// <summary>A move dated before the impediment's last step: its history's days never go
    /// backwards.</summary>
    public static Error ImpedimentMoveBeforeLastStep(DateOnly lastStep) =>
        Error.Validation(
            "work.impediment.every-move-is-recorded",
            $"The impediment's last step was on {lastStep:d MMM yyyy}, so a move cannot be dated before it.");
}
