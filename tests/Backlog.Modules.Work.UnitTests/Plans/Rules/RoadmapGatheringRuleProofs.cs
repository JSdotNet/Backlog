using Backlog.Modules.Work.Abstractions.Plans;
using Backlog.Modules.Work.Abstractions.Plans.DataTransferObjects;
using Backlog.Modules.Work.Abstractions.Tasks;
using Backlog.Modules.Work.Abstractions.Tasks.DataTransferObjects;
using JSdotNet.Domain.Testing;

namespace Backlog.Modules.Work.Plans.UnitTests.Rules;

/// <summary>
/// One proving test per rule of Roadmap Item Gathering and of an item's completion reading
/// (local ADR 0079 §4): the rules <see cref="RoadmapItemRollupBuilder"/>,
/// <see cref="RoadmapItemRollupDto"/>, <see cref="RoadmapGatheredLink"/>,
/// <see cref="RoadmapRollup"/> and <see cref="RoadmapItemCompletion"/> declare. The id is the
/// invariant chapter's <c>rule:</c> in <c>.devbook/domain/work/domain.invariants.md</c> or
/// <c>domain.plan.invariants.md</c>.
/// </summary>
public sealed class RoadmapGatheringRuleProofs
{
    private static readonly DateOnly Done = new(2026, 10, 5);

    private static RoadmapItemDto Item(DateOnly? completedOn = null, Guid? taskId = null) =>
        new(
            Guid.NewGuid(),
            "Ship the thing",
            new DateOnly(2026, 9, 28),
            new DateOnly(2026, 10, 2),
            PlanningPriority.Medium,
            [],
            Lane: null,
            TaskId: taskId,
            DependsOn: [],
            Tag: "sync",
            CompletedOn: completedOn);

    private static TaskItemDto Entry(Guid id, string title, string[] tags, EntryStatus status = EntryStatus.Ready, IReadOnlyList<string>? dependsOn = null) =>
        new(
            id,
            title,
            Body: "",
            EntryType.Task,
            Priority.Medium,
            status,
            Area: null,
            Tags: tags,
            Order: 0,
            TotalSubItems: 0,
            CompletedSubItems: 0,
            Projections: [],
            DependsOn: dependsOn,
            Effort: 1);

    private static RoadmapGatheredLink Link(string key, int? effort = 3, RollupOrigin origin = RollupOrigin.Tag, RoadmapProgress? progress = RoadmapProgress.Ready, params string[] waits) =>
        new(key, key, effort, origin, progress, waits);

    private static EntryProjectionDto Session(string id) => new("owner/repo", id, EntryProjectionDto.SessionTargetType);

    private static DateTimeOffset At(int month, int day) => new(2026, month, day, 12, 0, 0, TimeSpan.Zero);

    private static DateOnly Local(DateTimeOffset instant) => DateOnly.FromDateTime(instant.LocalDateTime);

    [ProofFact("work.plan.gathered-tasks-outrank-a-completion-by-hand")]
    public void An_item_its_open_tasks_carry_is_not_finished_by_a_hand_set_day()
    {
        var rollup = new RoadmapItemRollupDto([Link("task-1")], []);

        Assert.False(RoadmapItemCompletion.IsFinished(Item(Done), rollup));
        Assert.Null(RoadmapItemCompletion.FinishedOn(Item(Done), rollup));
    }

    [ProofFact("work.plan.a-devbook-chapter-does-not-carry-an-item")]
    public void An_item_that_gathered_only_a_chapter_is_finished_by_its_hand_set_day()
    {
        var onlyAChapter = new RoadmapItemRollupDto([], [Link("docs/a.md#b", effort: null, RollupOrigin.Direct, progress: null)]);

        Assert.False(RoadmapItemCompletion.HasTasks(onlyAChapter));
        Assert.True(RoadmapItemCompletion.IsFinished(Item(Done), onlyAChapter));
    }

    [ProofFact("work.roadmap-item-gathering.no-estimate-is-invented")]
    public void Unestimated_work_adds_nothing_to_the_total_and_is_counted_as_unestimated()
    {
        var rollup = new RoadmapItemRollupDto([Link("sized", effort: 3), Link("unsized", effort: null)], []);

        Assert.Equal(3, rollup.TotalEffort);
        Assert.Equal(1, rollup.EstimatedCount);
        Assert.Equal(1, rollup.UnestimatedCount);
    }

    [ProofFact("work.roadmap-item-gathering.something-reached-both-ways-is-counted-once")]
    public void Something_reached_by_name_and_by_tag_is_gathered_once_and_wears_both()
    {
        var merged = RoadmapRollup.Merge([Link("Task-1", origin: RollupOrigin.Direct), Link("task-1", origin: RollupOrigin.Tag)]);

        Assert.Equal(RollupOrigin.Both, Assert.Single(merged).Origin);
    }

    [ProofFact("work.roadmap-item-gathering.unknown-progress-is-never-finished")]
    public void Something_that_registered_no_progress_is_not_done()
    {
        Assert.False(Link("docs/a.md", effort: null, RollupOrigin.Direct, progress: null).IsDone);
    }

    [ProofFact("work.roadmap-item-gathering.nothing-is-placed-before-what-it-waits-on")]
    public void A_step_comes_after_the_one_it_waits_on_whatever_order_it_arrived_in()
    {
        var ordered = RoadmapRollup.InDependencyOrder([Link("review", waits: "draft"), Link("draft")]);

        Assert.Equal(new[] { "draft", "review" }, ordered.Select(link => link.Key));
    }

    [ProofFact("work.roadmap-item-gathering.a-wait-on-work-the-item-did-not-gather-is-dropped")]
    public void A_dependency_on_something_the_item_did_not_gather_is_not_carried()
    {
        var outsider = Guid.NewGuid();

        var rollup = RoadmapItemRollupBuilder.Build(
            Item(),
            [
                Entry(Guid.NewGuid(), "Waits on other work", ["+sync"], dependsOn: [outsider.ToString()]),
                Entry(outsider, "Another plan's work", ["other"])
            ],
            []);

        Assert.Empty(Assert.Single(rollup.BacklogEntries).Waits);
    }

    [ProofFact("work.roadmap-item-gathering.an-entrys-own-dates-win-over-its-sessions")]
    public void A_start_the_entry_recorded_wins_over_its_sessions()
    {
        var id = Guid.NewGuid();
        var recorded = new DateOnly(2026, 9, 10);

        var rollup = RoadmapItemRollupBuilder.Build(
            Item(taskId: id),
            [Entry(id, "Dated", [], EntryStatus.Done) with { Projections = [Session("worked")], StartedOn = recorded }],
            [],
            new Dictionary<string, RoadmapSessionActivity> { ["worked"] = new(At(9, 1), At(9, 30)) });

        var link = Assert.Single(rollup.BacklogEntries);
        Assert.Equal(recorded, link.StartedOn);
        Assert.Equal(Local(At(9, 30)), link.CompletedOn);
    }

    [ProofFact("work.roadmap-item-gathering.a-session-never-ends-open-work")]
    public void A_session_that_ended_does_not_end_open_work()
    {
        var id = Guid.NewGuid();

        var rollup = RoadmapItemRollupBuilder.Build(
            Item(taskId: id),
            [Entry(id, "Worked in sessions", []) with { Projections = [Session("worked")] }],
            [],
            new Dictionary<string, RoadmapSessionActivity> { ["worked"] = new(At(9, 1), At(9, 4)) });

        var link = Assert.Single(rollup.BacklogEntries);
        Assert.Equal(Local(At(9, 1)), link.StartedOn);
        Assert.Null(link.CompletedOn);
    }
}
