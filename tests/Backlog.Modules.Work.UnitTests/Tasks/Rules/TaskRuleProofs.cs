using Backlog.Modules.Work.Tasks.DomainModels;
using Backlog.Modules.Work.Tasks.DomainModels.Rules;
using JSdotNet.Domain.Testing;

namespace Backlog.Modules.Work.Tasks.UnitTests.Rules;

/// <summary>
/// One proving test per rule in <see cref="TaskRules"/> (local ADR 0079 §4). Each
/// <c>[ProofFact]</c> runs twice: as written, and with its rule knocked out, where it has
/// to fail on an assertion for the rule to read PROVEN. The id is the invariant chapter's
/// <c>rule:</c> in <c>.devbook/domain/work/domain.task.invariants.md</c>.
/// </summary>
public sealed class TaskRuleProofs
{
    private static readonly DateOnly Today = new(2026, 12, 4);

    private static TaskItem NewTask() => new("Write release notes", "body", EntryType.Task);

    private static TaskItem InStatus(EntryStatus status)
    {
        var task = NewTask();
        task.SetStatus(status, Today);
        return task;
    }

    [ProofFact("work.task.status-lifecycle")]
    public void Done_cannot_go_back_to_draft()
    {
        var task = InStatus(EntryStatus.Done);

        var result = task.ChangeStatus(EntryStatus.Draft, Today);

        Assert.True(result is Error { Code: "work.task.status-lifecycle" } or Failure { Error.Code: "work.task.status-lifecycle" });
        Assert.Equal(EntryStatus.Done, task.Status);
    }

    [ProofFact("work.task.first-in-progress-stamps-start")]
    public void The_first_move_into_progress_stamps_the_day_and_a_later_one_keeps_it()
    {
        var task = InStatus(EntryStatus.Ready);

        task.ChangeStatus(EntryStatus.InProgress, Today);
        task.ChangeStatus(EntryStatus.Ready, Today.AddDays(1));
        task.ChangeStatus(EntryStatus.InProgress, Today.AddDays(2));

        Assert.Equal(Today, task.StartedOn);
    }

    [ProofFact("work.task.every-edit-restamps")]
    public void An_edit_moves_the_stamp_even_past_a_clock_that_runs_ahead()
    {
        var task = NewTask();
        var ahead = DateTimeOffset.UtcNow.AddHours(1);
        task.LoadStamps(ahead, deletedAt: null);

        task.SetOrder(7);

        Assert.True(task.UpdatedAt > ahead);
    }

    [ProofFact("work.task.restore-stamps-after-tombstone")]
    public void A_restored_task_is_live_and_stamped_after_its_tombstone()
    {
        var task = NewTask();
        task.MarkDeleted();
        var tombstone = task.DeletedAt!.Value;

        task.Restore();

        Assert.Null(task.DeletedAt);
        Assert.True(task.UpdatedAt > tombstone);
    }

    [ProofFact("work.task.agenda-time-needs-my-day")]
    public void A_task_outside_my_day_drops_the_agenda_time_it_is_given()
    {
        var task = NewTask();

        task.SetAgendaTime(new AgendaTime(new TimeOnly(9, 0), 45));

        Assert.Null(task.AgendaTime);
    }

    [ProofFact("work.task.new-my-day-drops-agenda-time")]
    public void Moving_the_task_to_another_day_drops_its_slot()
    {
        var task = NewTask();
        task.SetInMyDayOn(Today);
        task.SetAgendaTime(new AgendaTime(new TimeOnly(9, 0), 45));

        task.SetInMyDayOn(Today.AddDays(1));

        Assert.Null(task.AgendaTime);
    }

    [ProofFact("work.task.sub-items-change-through-task")]
    public void A_sub_item_added_and_ticked_through_the_task_is_held_done()
    {
        var task = NewTask();

        var step = task.AddSubItem("Draft the outline");
        var ticked = task.ToggleSubItem(step.Id);

        Assert.True(ticked is Ok);
        Assert.Equal(SubItemStatus.Done, Assert.Single(task.SubItems).Status);
    }

    [ProofFact("work.task.progress-follows-sub-items")]
    public void A_task_with_no_sub_items_has_no_progress()
    {
        var task = NewTask();

        Assert.Equal(0d, task.Progress);
    }

    [ProofFact("work.task.projection-refs-change-through-task")]
    public void A_projection_reference_is_added_through_the_task()
    {
        var task = NewTask();

        task.AddProjectionRef(new ProjectionRef("JSdotNet/Backlog", "42", "issue"));

        Assert.Equal(new ProjectionRef("JSdotNet/Backlog", "42", "issue"), Assert.Single(task.ProjectionRefs));
    }

    [ProofFact("work.task.usage-events-change-through-task")]
    public void A_usage_event_is_recorded_through_the_task()
    {
        var task = NewTask();

        var recorded = task.RecordUsage("copied");

        Assert.Equal(recorded, Assert.Single(task.UsageEvents));
    }

    [ProofFact("work.task.one-planned-hours-figure-a-day")]
    public void A_day_holds_one_figure_the_last_one_given_in_date_order()
    {
        var task = NewTask();

        task.SetPlannedHours(
        [
            PlannedHoursBlock.Create(Today, 2m),
            PlannedHoursBlock.Create(Today.AddDays(-1), 1m),
            PlannedHoursBlock.Create(Today, 3m),
        ]);

        Assert.Equal(
            [PlannedHoursBlock.Create(Today.AddDays(-1), 1m), PlannedHoursBlock.Create(Today, 3m)],
            task.PlannedHours);
    }

    [ProofFact("work.task.unlink-removes-the-named-artifact")]
    public void Unlinking_removes_the_named_artifact_whatever_its_case_and_nothing_else()
    {
        var task = NewTask();
        task.AddProjectionRef(new ProjectionRef("JSdotNet/Backlog", "42", "issue"));
        task.AddProjectionRef(new ProjectionRef("JSdotNet/Backlog", "43", "issue"));

        var removed = task.RemoveProjectionRef(new ProjectionRef("jsdotnet/backlog", " 42 ", "Issue"));

        Assert.IsType<Ok>(removed.Value);
        Assert.Equal("43", Assert.Single(task.ProjectionRefs).ExternalId);
    }

    [ProofFact("work.task.unlink-of-nothing-changes-nothing")]
    public void Unlinking_what_the_task_does_not_hold_leaves_its_stamp()
    {
        var task = NewTask();
        task.AddProjectionRef(new ProjectionRef("JSdotNet/Backlog", "42", "issue"));
        var stamp = new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
        task.LoadStamps(stamp, deletedAt: null);

        var removed = task.RemoveProjectionRef(new ProjectionRef("JSdotNet/Backlog", "7", "issue"));

        Assert.Equal("work.task.unlink-of-nothing-changes-nothing", Assert.IsType<Error>(removed.Value).Code);
        Assert.Equal(stamp, task.UpdatedAt);
    }

    [ProofFact("work.task.effort-is-never-negative")]
    public void A_negative_effort_is_refused_and_the_estimate_stays()
    {
        var task = NewTask();
        task.SetEffort(3);

        var result = task.SetEffort(-1);

        Assert.True(result is Error { Code: "work.task.effort-is-never-negative" } or Failure { Error.Code: "work.task.effort-is-never-negative" });
        Assert.Equal(3, task.Effort);
    }

    [ProofFact("work.task.blank-area-is-unfiled")]
    public void A_blank_area_is_unfiled_and_any_other_is_trimmed()
    {
        var task = NewTask();

        task.SetArea("   ");
        var blank = task.Area;
        task.SetArea("  repos ");

        Assert.Null(blank);
        Assert.Equal("repos", task.Area);
    }

    [ProofFact("work.task.plan-id-keeps-its-sigil")]
    public void A_plan_id_is_kept_as_written_sigil_included()
    {
        var task = NewTask();

        task.SetImportPlanId("  +proven-domain-rules ");

        Assert.Equal("+proven-domain-rules", task.ImportPlanId);
    }
}
