using Backlog.Modules.Work.Abstractions.Goals;
using Backlog.Modules.Work.Abstractions.Goals.DataTransferObjects;
using Backlog.Modules.Work.Abstractions.Plans;
using Backlog.Modules.Work.Abstractions.Plans.DataTransferObjects;
using Backlog.Modules.Work.UI.Roadmap;
using Backlog.UI.Components.Roadmap;

namespace Backlog.Modules.Work.UI.UnitTests;

/// <summary>
/// <see cref="RoadmapGoalsBand"/> as a pure function of the chart and the goals reading:
/// what only a constructed rollup reaches — an impediment holding a plan back through one
/// of its entries — and the band left off a chart with nothing on it.
/// </summary>
public class RoadmapGoalsBandTests
{
    private static readonly Guid GoalId = Guid.Parse("6f1b7c1e-5d58-4f3a-9a52-1c3b0c6e2a11");
    private static readonly Guid ItemId = Guid.Parse("11111111-2222-4333-8444-555555555555");
    private static readonly Guid EntryId = Guid.Parse("99999999-8888-4777-8666-555555555555");

    private static DateOnly Day(int month, int day) => new(2026, month, day);

    private static RoadmapItemDto Item() =>
        new(ItemId, "Bank files", Day(12, 1), Day(12, 15), PlanningPriority.Medium, ["backlog"], null, null, [], Tag: "bank-files");

    private static RoadmapTimelineModel Chart() =>
        new(
            [new RoadmapGroup("backlog", "JSdotNet/Backlog", [new RoadmapRow("backlog::lane", "Lane")])],
            [new RoadmapBar(ItemId.ToString(), "backlog::lane", "Bank files", Day(12, 1), Day(12, 15))],
            [],
            []);

    private static RoadmapGoalsReading Reading(params ImpedimentDto[] impediments) =>
        new(
            [new StandUpGoalDto(GoalId, "Customers get paid faster", Day(12, 18), new GoalProgressDto(1, 3, 0, 0, 2, 0), GoalStanding.AtRisk, null)],
            [new GoalDto(GoalId, "Customers get paid faster", null, Day(12, 18), [new(GoalItemDto.ForPlan("bank-files"), Day(11, 20))])],
            impediments);

    private static IReadOnlyDictionary<Guid, RoadmapItemRollupDto> Rollups() =>
        new Dictionary<Guid, RoadmapItemRollupDto>
        {
            [ItemId] = new([new RoadmapGatheredLink(EntryId.ToString(), "Get the sample files", 2, RollupOrigin.Tag)], []),
        };

    private static ImpedimentDto HoldingEntry(string title) =>
        new(Guid.NewGuid(), title, ImpedimentState.New, null, null, null, null,
            [new ImpedimentStateChangeDto(ImpedimentState.New, Day(11, 24), null)],
            [HeldBackItemDto.ForTask(EntryId)]);

    [Fact]
    public void A_plan_an_open_impediment_holds_back_through_one_of_its_entries_carries_its_warning()
    {
        var drawn = RoadmapGoalsBand.With(Chart(), [Item()], Rollups(), Reading(HoldingEntry("Bank sample files missing")));

        var plan = drawn.Bars.Single(bar => bar.Id == ItemId.ToString());
        Assert.Equal("Bank sample files missing", plan.Warning);
        Assert.Equal("◆1", plan.Mark?.Text);
    }

    [Fact]
    public void Without_the_rollup_an_entry_impediment_marks_nothing()
    {
        var drawn = RoadmapGoalsBand.With(Chart(), [Item()], null, Reading(HoldingEntry("Bank sample files missing")));

        Assert.Null(drawn.Bars.Single(bar => bar.Id == ItemId.ToString()).Warning);
    }

    [Fact]
    public void Selecting_a_span_picks_out_the_bars_of_the_plans_it_holds()
    {
        var drawn = RoadmapGoalsBand.With(Chart(), [Item()], Rollups(), Reading());

        Assert.Equal([ItemId.ToString()], drawn.PickedBy(RoadmapGoalsBand.BarIdOf(GoalId)));
        Assert.Empty(drawn.PickedBy(ItemId.ToString()));
    }

    [Fact]
    public void A_chart_with_nothing_on_it_gets_no_band()
    {
        var drawn = RoadmapGoalsBand.With(RoadmapTimelineModel.Empty, [], null, Reading());

        Assert.False(drawn.HasAnythingToDraw);
    }

    [Fact]
    public void With_no_milestones_the_band_comes_first()
    {
        var drawn = RoadmapGoalsBand.With(Chart(), [Item()], null, Reading());

        Assert.Equal([RoadmapGoalsBand.GroupId, "backlog"], drawn.Groups.Select(group => group.Id));
        Assert.All(drawn.Groups[0].RowList, row => Assert.Equal(RoadmapRowKind.Milestones, row.Kind));
    }
}
