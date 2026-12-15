using Backlog.Modules.Work.Abstractions.Plans;
using Backlog.Modules.Work.Abstractions.Plans.DataTransferObjects;
using Backlog.Modules.Work.Plans.DomainModels;
using Backlog.Modules.Work.Plans.Features.CompleteItem;
using Backlog.Modules.Work.Plans.Services;
using JSdotNet.Domain.Testing;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.Work.Plans.UnitTests.Rules;

/// <summary>
/// One proving test per rule the <see cref="RoadmapPlan"/> enforces (local ADR 0079 §4): the
/// rules in <c>RoadmapPlanRules</c>, the completion day's on <see cref="CompleteItemCommandHandler"/>
/// and Plan Sequencing's on <see cref="PlanSequencing"/>. Each <c>[ProofFact]</c> runs twice: as
/// written, and with its rule knocked out, where it has to fail on an assertion for the rule to
/// read PROVEN. The id is the invariant chapter's <c>rule:</c> in
/// <c>.devbook/domain/work/domain.plan.invariants.md</c> or <c>domain.invariants.md</c>.
/// </summary>
public sealed class RoadmapPlanRuleProofs
{
    private static DateOnly Day(int day) => new(2026, 3, day);

    private static PlannedWindow Window(int start, int end) => PlannedWindow.Of(Day(start), Day(end));

    private static RoadmapItem Added(RoadmapPlan plan, string title, PlannedWindow? window = null, PlanningTag? tag = null) =>
        Assert.IsType<Ok<RoadmapItem>>(plan.AddItem(title, window ?? Window(2, 6), tag: tag).Value).Value;

    [ProofFact("work.plan.a-cycle-is-refused")]
    public void A_dependency_that_closes_a_cycle_is_refused_and_the_plan_is_left_as_it_was()
    {
        var plan = RoadmapPlan.Empty();
        var draft = Added(plan, "Draft");
        var review = Added(plan, "Review");
        plan.AddDependency(review.Id, draft.Id);

        var added = plan.AddDependency(draft.Id, review.Id);

        Assert.True(added.Value is Error { Code: "work.plan.a-cycle-is-refused", Type: ErrorType.Conflict } or Failure { Error.Code: "work.plan.a-cycle-is-refused", Error.Type: ErrorType.Conflict });
        Assert.Empty(draft.Dependencies.All);
    }

    [ProofFact("work.plan.a-dependency-names-a-node")]
    public void A_dependency_on_something_not_in_the_plan_is_refused()
    {
        var plan = RoadmapPlan.Empty();
        var draft = Added(plan, "Draft");

        var added = plan.AddDependency(draft.Id, Guid.NewGuid());

        Assert.True(added.Value is Error { Code: "work.plan.a-dependency-names-a-node", Type: ErrorType.NotFound } or Failure { Error.Code: "work.plan.a-dependency-names-a-node", Error.Type: ErrorType.NotFound });
        Assert.Empty(draft.Dependencies.All);
    }

    [ProofFact("work.plan.nothing-waits-for-itself")]
    public void Nothing_can_wait_for_itself()
    {
        var plan = RoadmapPlan.Empty();
        var draft = Added(plan, "Draft");

        var added = plan.AddDependency(draft.Id, draft.Id);

        Assert.True(added.Value is Error { Code: "work.plan.nothing-waits-for-itself" } or Failure { Error.Code: "work.plan.nothing-waits-for-itself" });
        Assert.Empty(draft.Dependencies.All);
    }

    [ProofFact("work.plan.a-dependency-declared-twice-is-one")]
    public void Declaring_the_same_dependency_twice_succeeds_and_holds_it_once()
    {
        var plan = RoadmapPlan.Empty();
        var draft = Added(plan, "Draft");
        var review = Added(plan, "Review");
        plan.AddDependency(review.Id, draft.Id);

        var again = plan.AddDependency(review.Id, draft.Id);

        Assert.IsType<Ok>(again.Value);
        Assert.Equal(new[] { draft.Id }, review.Dependencies.All);
    }

    [ProofFact("work.plan.every-item-has-a-tag")]
    public void An_item_added_without_a_tag_gets_one_from_its_title()
    {
        var plan = RoadmapPlan.Empty();

        var item = Added(plan, "Write release notes");

        Assert.Equal("write-release-notes", item.Tag?.Value);
    }

    [ProofFact("work.plan.a-hand-move-hands-the-window-to-the-person")]
    public void Moving_an_imported_window_by_hand_clears_its_import_provenance()
    {
        var plan = RoadmapPlan.Empty();
        var imported = Assert.IsType<Ok<RoadmapItem>>(
            plan.AddImportedItem("Draft", PlanningTag.Of("draft"), Window(2, 6), ImportPlacement.Effort).Value).Value;

        plan.Reschedule(imported.Id, Window(9, 13));

        Assert.Null(imported.PlacedByImport);
    }

    [ProofFact("work.plan.the-importer-never-moves-a-window-a-person-placed")]
    public void An_import_may_not_move_a_window_a_person_placed()
    {
        var plan = RoadmapPlan.Empty();
        var placed = Added(plan, "Draft", Window(2, 6));

        var moved = plan.PlaceByImport(placed.Id, Window(16, 20), ImportPlacement.Effort);

        Assert.True(moved.Value is Error { Code: "work.plan.the-importer-never-moves-a-window-a-person-placed", Type: ErrorType.Conflict } or Failure { Error.Code: "work.plan.the-importer-never-moves-a-window-a-person-placed", Error.Type: ErrorType.Conflict });
        Assert.Equal(Window(2, 6), placed.Window);
    }

    [ProofFact("work.plan.a-completion-day-is-not-after-today")]
    public async Task The_complete_command_refuses_a_day_after_today_and_saves_nothing()
    {
        var plans = new OnePlan();
        var item = Added(plans.Plan, "Write the launch post");
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 3, 10, 12, 0, 0, TimeSpan.Zero));

        var result = await new CompleteItemCommandHandler(plans, new RoadmapPlanGate(), clock)
            .Handle(new CompleteItemCommand(item.Id, Day(11)), TestContext.Current.CancellationToken);

        Assert.True(result.Value is Error { Code: "work.plan.a-completion-day-is-not-after-today" } or Failure { Error.Code: "work.plan.a-completion-day-is-not-after-today" });
        Assert.Equal(0, plans.Saves);
        Assert.Null(item.CompletedOn);
    }

    [ProofFact("work.plan.completing-again-replaces-the-completion-day")]
    public void Completing_a_completed_item_again_keeps_only_the_newest_day()
    {
        var plan = RoadmapPlan.Empty();
        var item = Added(plan, "Draft");
        plan.CompleteItem(item.Id, Day(5));

        plan.CompleteItem(item.Id, Day(8));

        Assert.Equal(Day(8), item.CompletedOn);
    }

    [ProofFact("work.plan.reopening-clears-the-completion-day")]
    public void Reopening_an_item_clears_its_completion_day()
    {
        var plan = RoadmapPlan.Empty();
        var item = Added(plan, "Draft");
        plan.CompleteItem(item.Id, Day(5));

        plan.ReopenItem(item.Id);

        Assert.Null(item.CompletedOn);
    }

    [ProofFact("work.plan.every-item-carrying-the-tag-takes-the-date")]
    public void Putting_a_plan_on_my_day_dates_every_item_that_carries_its_tag()
    {
        var plan = RoadmapPlan.Empty();
        var tag = PlanningTag.Of("launch");
        var post = Added(plan, "Write the post", tag: tag);
        var video = Added(plan, "Record the video", tag: tag);

        plan.PutPlanOnMyDay(tag, Day(10));

        Assert.Equal(Day(10), post.MyDayOn);
        Assert.Equal(Day(10), video.MyDayOn);
    }

    [ProofFact("work.plan-sequencing.a-contradiction-is-reported-never-corrected")]
    public void Work_opening_before_what_it_waits_on_closes_is_accepted_and_reported()
    {
        var plan = RoadmapPlan.Empty();
        var draft = Added(plan, "Draft", Window(2, 10));
        var review = Added(plan, "Review", Window(5, 12));

        var added = plan.AddDependency(review.Id, draft.Id);

        Assert.IsType<Ok>(added.Value);
        var contradiction = Assert.Single(plan.Contradictions());
        Assert.Equal((review.Id, draft.Id), (contradiction.NodeId, contradiction.DependsOnId));
    }

    private sealed class OnePlan : IRoadmapPlanRepository
    {
        public RoadmapPlan Plan { get; } = RoadmapPlan.Empty();

        public int Saves { get; private set; }

        public Task<RoadmapPlan> LoadAsync(CancellationToken cancellationToken = default) => Task.FromResult(Plan);

        public Task SaveAsync(RoadmapPlan plan, CancellationToken cancellationToken = default)
        {
            Saves++;
            return Task.CompletedTask;
        }
    }
}
