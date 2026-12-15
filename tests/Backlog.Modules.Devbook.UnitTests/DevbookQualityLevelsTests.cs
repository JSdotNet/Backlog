namespace Backlog.Modules.Devbook.UnitTests;

/// <summary>
/// The levels the Quality tab reads a claim against: the testing level each flag
/// blocks from — a copy of devbook's <c>BLOCKS_FROM</c>, which <c>trace.json</c> does
/// not carry — the level names, the levels a kind of claim is expected at, and the
/// flags a chapter raises with no trace to read.
/// </summary>
public sealed class DevbookQualityLevelsTests
{
    [Fact]
    public void The_blocks_from_table_is_devbooks_own_in_its_order()
    {
        // Verbatim from .devbook/_tools/devbook-meta/trace.mjs BLOCKS_FROM: a change
        // upstream must be copied here, and this list is where it shows.
        (string Flag, int Level)[] expected =
        [
            ("no test linked", 2), ("wrong level", 2), ("linked test missing", 2), ("skipped", 2), ("failed", 2),
            ("name drift", 3), ("no run", 3), ("stale run", 3),
            ("vacuous", 4), ("miswired", 4), ("inconclusive", 4)
        ];

        Assert.Equal(expected, DevbookQualityLevels.BlocksFromTable.Select(entry => (entry.Flag, entry.Level)));
        Assert.All(expected, entry => Assert.Equal(entry.Level, DevbookQualityLevels.BlocksFrom(entry.Flag)));
    }

    [Fact]
    public void A_flag_devbook_does_not_list_blocks_no_level()
    {
        Assert.Null(DevbookQualityLevels.BlocksFrom("flaky"));
    }

    [Fact]
    public void The_four_testing_levels_are_named_as_the_ladder_shows_them()
    {
        Assert.Equal(["Foundation", "Traceable", "Reviewable", "Guarded"], Enumerable.Range(1, 4).Select(DevbookQualityLevels.Name));
    }

    [Fact]
    public void Test_levels_run_from_unit_to_e2e_and_quality_is_measured_by_count_or_bench()
    {
        Assert.Equal(["unit", "seam", "integration", "e2e"], DevbookQualityLevels.TestLevels);
        Assert.Equal(["count", "bench"], DevbookQualityLevels.QualityLevels);
    }

    [Theory]
    [InlineData("domain", DevbookQualityKind.Requirement, new[] { "seam", "integration", "e2e" })]
    [InlineData("domain", DevbookQualityKind.Invariant, new[] { "unit" })]
    [InlineData("arc42", DevbookQualityKind.Quality, new[] { "count", "bench" })]
    public void A_claim_is_expected_at_the_levels_its_folder_and_kind_imply(string folder, DevbookQualityKind kind, string[] levels)
    {
        Assert.Equal(levels, DevbookQualityLevels.Expected(folder, kind));
    }

    [Fact]
    public void A_flag_is_an_error_from_the_level_it_blocks_and_a_warning_below_it()
    {
        Assert.Equal("warning", DevbookQualityLevels.Severity("no run", testingLevel: 2));
        Assert.Equal("error", DevbookQualityLevels.Severity("no run", testingLevel: 3));
        Assert.Equal("warning", DevbookQualityLevels.Severity("flaky", testingLevel: 4));
    }

    [Fact]
    public void A_claim_with_no_link_and_no_journey_has_no_test_linked()
    {
        var flags = DevbookQualityLevels.CheckFlags([], journeyCount: 0, ["seam", "integration", "e2e"], testingLevel: 2);

        Assert.Equal([new DevbookTraceFlag("no test linked", "error")], flags);
    }

    [Fact]
    public void A_requirement_linked_only_at_unit_is_at_the_wrong_level()
    {
        var flags = DevbookQualityLevels.CheckFlags(["unit"], journeyCount: 0, ["seam", "integration", "e2e"], testingLevel: 1);

        Assert.Equal([new DevbookTraceFlag("wrong level", "warning")], flags);
    }

    [Fact]
    public void A_quality_scenario_is_held_to_no_level_so_the_check_flags_none_of_its_links()
    {
        var expected = DevbookQualityLevels.CheckExpected("arc42", DevbookQualityKind.Quality);

        Assert.Empty(expected);
        Assert.Empty(DevbookQualityLevels.CheckFlags([], journeyCount: 0, expected, testingLevel: 2));
        Assert.Empty(DevbookQualityLevels.CheckFlags(["integration"], journeyCount: 0, expected, testingLevel: 2));
        Assert.Equal(["count", "bench"], DevbookQualityLevels.Expected("arc42", DevbookQualityKind.Quality));
    }

    [Fact]
    public void A_proved_by_journey_counts_as_e2e()
    {
        Assert.Empty(DevbookQualityLevels.CheckFlags(["unit"], journeyCount: 1, ["seam", "integration", "e2e"], testingLevel: 1));
        Assert.Empty(DevbookQualityLevels.CheckFlags([], journeyCount: 1, ["seam", "integration", "e2e"], testingLevel: 1));
    }

    [Fact]
    public void The_run_flags_the_viewer_passes_through_take_the_severity_of_the_testing_level()
    {
        var flags = DevbookQualityLevels.CheckFlags(["seam"], journeyCount: 1, ["seam", "integration", "e2e"], testingLevel: 3, carried: ["no run", "stale run"]);

        Assert.Equal([new DevbookTraceFlag("no run", "error"), new DevbookTraceFlag("stale run", "error")], flags);
    }
}
