using Backlog.Modules.Work.Abstractions.Plans;
using Backlog.Modules.Work.Plans.DomainModels;

namespace Backlog.Modules.Work.Plans.UnitTests;

/// <summary>
/// <c>placed_by_import</c> on the aggregate (ADR 0013, ruling 5): set by an import,
/// cleared the moment a person moves the window, and never overruled after that.
/// </summary>
public class PlanImportProvenanceTests
{
    private static readonly DateOnly Monday = new(2026, 3, 2);

    private static (RoadmapPlan Plan, RoadmapItem Item) Imported()
    {
        var plan = RoadmapPlan.Empty();
        var item = Assert.IsType<Ok<RoadmapItem>>(plan.AddImportedItem(
            "Imported", PlanningTag.Of("imported"), PlannedWindow.Of(Monday, Monday.AddDays(4)), ImportPlacement.Effort).Value).Value;
        return (plan, item);
    }

    [Fact]
    public void AnImportedItem_CarriesItsTagAndTheRuleThatPlacedIt()
    {
        var (_, item) = Imported();

        Assert.Equal("imported", item.Tag.Value);
        Assert.Equal(ImportPlacement.Effort, item.PlacedByImport);
    }

    [Fact]
    public void AnItemAddedByHand_IsNotPlacedByImport()
    {
        var plan = RoadmapPlan.Empty();

        var item = Assert.IsType<Ok<RoadmapItem>>(plan.AddItem("By hand", PlannedWindow.Of(Monday, Monday)).Value).Value;

        Assert.Null(item.PlacedByImport);
    }

    [Fact]
    public void Rescheduling_ClearsIt()
    {
        var (plan, item) = Imported();

        plan.Reschedule(item.Id, PlannedWindow.Of(Monday.AddDays(7), Monday.AddDays(11)));

        Assert.Null(item.PlacedByImport);
    }

    [Fact]
    public void ALaneOnlyDrop_KeepsIt_BecauseNoDateWasOverruled()
    {
        var (plan, item) = Imported();

        plan.Reschedule(item.Id, item.Window, PlanningLane.Of("platform"));

        Assert.Equal(ImportPlacement.Effort, item.PlacedByImport);
    }

    [Fact]
    public void TheImporterMayReplaceItsOwnWindow()
    {
        var (plan, item) = Imported();
        var due = PlannedWindow.Of(Monday, Monday.AddDays(20));

        var placed = plan.PlaceByImport(item.Id, due, ImportPlacement.DueDate);

        Assert.IsType<Ok<RoadmapItem>>(placed.Value);
        Assert.Equal(due, item.Window);
        Assert.Equal(ImportPlacement.DueDate, item.PlacedByImport);
    }

    [Fact]
    public void TheImporterMayNotMoveAWindowAPersonPlaced()
    {
        var (plan, item) = Imported();
        var chosen = PlannedWindow.Of(Monday.AddDays(7), Monday.AddDays(11));
        plan.Reschedule(item.Id, chosen);

        var placed = plan.PlaceByImport(item.Id, PlannedWindow.Of(Monday, Monday), ImportPlacement.Effort);

        Assert.IsType<Failure>(placed.Value);
        Assert.Equal("work.plan.the-importer-never-moves-a-window-a-person-placed", Assert.IsType<Failure>(placed.Value).Error.Code);
        Assert.Equal(chosen, item.Window);
    }

    [Fact]
    public void ClearingDependencies_EmptiesTheSet_SoAReimportReplacesRatherThanMerges()
    {
        var plan = RoadmapPlan.Empty();
        var a = Assert.IsType<Ok<RoadmapItem>>(plan.AddItem("A", PlannedWindow.Of(Monday, Monday)).Value).Value;
        var b = Assert.IsType<Ok<RoadmapItem>>(plan.AddItem("B", PlannedWindow.Of(Monday, Monday)).Value).Value;
        plan.AddDependency(b.Id, a.Id);

        Assert.IsType<Ok>(plan.ClearDependencies(b.Id).Value);

        Assert.Empty(b.Dependencies.All);
    }
}
