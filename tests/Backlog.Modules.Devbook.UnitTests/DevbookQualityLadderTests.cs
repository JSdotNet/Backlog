namespace Backlog.Modules.Devbook.UnitTests;

/// <summary>
/// The testing-level ladder of a boundary's summary: L1 Foundation to L4 Guarded, the
/// repository's level marked, and for each level above it the flags, with counts, that
/// block it.
/// </summary>
public sealed class DevbookQualityLadderTests
{
    private static DevbookQualityClaim Claim(params string[] flags) =>
        new(
            $".domain/work/requirements.md#{Guid.NewGuid():N}",
            "claim",
            DevbookQualityKind.Requirement,
            "work",
            ["seam"],
            ["seam", "integration", "e2e"],
            [.. flags.Select(flag => new DevbookTraceFlag(flag, "warning"))],
            DevbookProofRung.Linked,
            Traced: true);

    private static readonly DevbookQualityBoundary Work = new(
        "work",
        "work",
        [Claim("no test linked"), Claim("no run", "failed"), Claim("vacuous"), Claim()],
        testingLevel: 2);

    [Fact]
    public void The_ladder_names_four_levels_and_marks_the_current_one()
    {
        var ladder = DevbookQualityLadder.For(Work, testingLevel: 2);

        Assert.Equal(
            [
                (1, "Foundation", DevbookQualityLevelState.Reached),
                (2, "Traceable", DevbookQualityLevelState.Current),
                (3, "Reviewable", DevbookQualityLevelState.Next),
                (4, "Guarded", DevbookQualityLevelState.Ahead)
            ],
            ladder.Select(step => (step.Level, step.Name, step.State)));
    }

    [Fact]
    public void Each_level_above_the_current_lists_the_flags_that_block_it_with_their_counts()
    {
        var ladder = DevbookQualityLadder.For(Work, testingLevel: 2);

        Assert.Equal(
            [("no test linked", 2, 1), ("failed", 2, 1), ("no run", 3, 1)],
            ladder[2].Blockers.Select(blocker => (blocker.Flag, blocker.BlocksFrom, blocker.Count)));
        Assert.Equal(2, ladder[2].ClaimCount);

        Assert.Equal(["no test linked", "failed", "no run", "vacuous"], ladder[3].Blockers.Select(blocker => blocker.Flag));
        Assert.Equal(3, ladder[3].ClaimCount);
    }

    [Fact]
    public void A_level_reached_lists_no_blocker()
    {
        var ladder = DevbookQualityLadder.For(Work, testingLevel: 2);

        Assert.All(ladder.Take(2), step => Assert.Empty(step.Blockers));
        Assert.All(ladder.Take(2), step => Assert.Equal(0, step.ClaimCount));
    }

    [Fact]
    public void At_guarded_there_is_no_next_level()
    {
        var ladder = DevbookQualityLadder.For(Work, testingLevel: 4);

        Assert.Equal(
            [DevbookQualityLevelState.Reached, DevbookQualityLevelState.Reached, DevbookQualityLevelState.Reached, DevbookQualityLevelState.Current],
            ladder.Select(step => step.State));
    }

    [Fact]
    public void A_repository_at_foundation_reads_traceable_as_next()
    {
        var ladder = DevbookQualityLadder.For(Work, testingLevel: 1);

        Assert.Equal(DevbookQualityLevelState.Next, ladder[1].State);
        Assert.Equal(["no test linked", "failed"], ladder[1].Blockers.Select(blocker => blocker.Flag));
    }
}
