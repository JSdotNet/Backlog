namespace Backlog.Modules.Devbook.UnitTests;

/// <summary>
/// The stacked bars of a boundary's summary: per kind of claim, how many claims reach
/// each level at most, which of those sit below the level their kind is expected at,
/// and how many link no test at all.
/// </summary>
public sealed class DevbookQualityKindLevelsTests
{
    private static DevbookQualityClaim Claim(DevbookQualityKind kind, string[] expected, params string[] linked) =>
        new($".domain/work/x.md#{Guid.NewGuid():N}", "claim", kind, "work", linked, expected, [], DevbookProofRung.Linked, Traced: true);

    private static DevbookQualityClaim Requirement(params string[] linked) => Claim(DevbookQualityKind.Requirement, ["seam", "integration", "e2e"], linked);

    private static DevbookQualityClaim Invariant(params string[] linked) => Claim(DevbookQualityKind.Invariant, ["unit"], linked);

    private static DevbookQualityClaim Scenario(params string[] linked) => Claim(DevbookQualityKind.Quality, ["count", "bench"], linked);

    private static (string Level, int Count, bool BelowLevel, bool NoTest)[] Bar(DevbookQualityKindLevels kind) =>
        [.. kind.Segments.Select(segment => (segment.Level, segment.Count, segment.BelowLevel, segment.NoTest))];

    [Fact]
    public void A_requirement_counts_at_its_highest_linked_level_and_unit_alone_is_below_its_level()
    {
        var boundary = new DevbookQualityBoundary(
            "work",
            "work",
            [Requirement("unit"), Requirement("unit"), Requirement("seam"), Requirement("unit", "e2e"), Requirement()],
            testingLevel: 1);

        var requirements = Assert.Single(boundary.KindLevels);
        Assert.Equal(DevbookQualityKind.Requirement, requirements.Kind);
        Assert.Equal(
            [("unit", 2, true, false), ("seam", 1, false, false), ("e2e", 1, false, false), ("no test", 1, false, true)],
            Bar(requirements));
        Assert.Equal(5, requirements.Total);
        Assert.Equal(2, requirements.BelowLevelCount);
        Assert.Equal(1, requirements.NoTestCount);
    }

    [Fact]
    public void Kinds_run_requirement_invariant_quality_and_a_kind_with_no_claim_is_left_out()
    {
        var boundary = new DevbookQualityBoundary("work", "work", [Invariant("unit"), Requirement("seam")], testingLevel: 1);

        Assert.Equal([DevbookQualityKind.Requirement, DevbookQualityKind.Invariant], boundary.KindLevels.Select(kind => kind.Kind));
    }

    [Fact]
    public void An_invariant_proved_at_unit_is_at_its_level()
    {
        var boundary = new DevbookQualityBoundary("work", "work", [Invariant("unit")], testingLevel: 1);

        Assert.Equal([("unit", 1, false, false)], Bar(Assert.Single(boundary.KindLevels)));
    }

    [Fact]
    public void A_quality_scenario_is_below_its_level_unless_a_count_or_bench_measures_it()
    {
        var boundary = new DevbookQualityBoundary(
            DevbookQuality.ArchitectureKey,
            DevbookQuality.ArchitectureLabel,
            [Scenario("e2e"), Scenario("bench"), Scenario("count", "unit")],
            testingLevel: 1);

        var quality = Assert.Single(boundary.KindLevels);
        Assert.Equal([("e2e", 1, true, false), ("count/bench", 2, false, false)], Bar(quality));
        Assert.Equal(1, quality.BelowLevelCount);
    }

    [Fact]
    public void A_boundary_with_no_claim_draws_no_bar()
    {
        Assert.Empty(new DevbookQualityBoundary("work", "work", [], testingLevel: 1).KindLevels);
    }
}
