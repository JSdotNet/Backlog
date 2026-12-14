namespace Backlog.Modules.Devbook.UnitTests;

/// <summary>
/// A boundary of the Quality tab — Architecture, or one bounded context — and what
/// its badge and page count: the claims that block the next testing level, and the
/// claims grouped under the first flag that blocks them.
/// </summary>
public sealed class DevbookQualityBoundaryTests
{
    private static readonly string[] RequirementLevels = ["seam", "integration", "e2e"];

    private static DevbookQualityClaim Claim(string anchor, string boundary = "devbook", params string[] flags) =>
        new(
            $".domain/{boundary}/requirements.md#{anchor}",
            anchor,
            DevbookQualityKind.Requirement,
            boundary,
            ["seam"],
            RequirementLevels,
            [.. flags.Select(flag => new DevbookTraceFlag(flag, "warning"))],
            DevbookProofRung.Linked,
            Traced: true);

    [Fact]
    public void Architecture_comes_first_then_the_contexts_in_the_order_given()
    {
        var boundaries = DevbookQuality.Boundaries(
            [Claim("a", "work"), Claim("b", "brain"), Claim("q", "architecture")],
            testingLevel: 1,
            contextOrder: ["brain", "work"]);

        Assert.Equal(["architecture", "brain", "work"], boundaries.Select(boundary => boundary.Key));
        Assert.Equal("Architecture", boundaries[0].Label);
    }

    [Fact]
    public void Architecture_is_listed_even_with_no_claim()
    {
        var boundaries = DevbookQuality.Boundaries([Claim("a", "work")], testingLevel: 1, contextOrder: ["work"]);

        Assert.Equal("architecture", boundaries[0].Key);
        Assert.Empty(boundaries[0].Claims);
        Assert.Equal(0, boundaries[0].BlockingCount);
    }

    [Fact]
    public void A_claim_outside_architecture_and_the_contexts_given_belongs_to_no_boundary()
    {
        var boundaries = DevbookQuality.Boundaries([Claim("a", "design")], testingLevel: 1, contextOrder: ["work"]);

        Assert.All(boundaries, boundary => Assert.Empty(boundary.Claims));
    }

    [Fact]
    public void The_next_level_is_one_above_the_testing_level_and_never_above_guarded()
    {
        Assert.Equal(2, new DevbookQualityBoundary("work", "work", [], testingLevel: 1).NextLevel);
        Assert.Equal(4, new DevbookQualityBoundary("work", "work", [], testingLevel: 4).NextLevel);
    }

    [Fact]
    public void A_claim_blocks_the_next_level_when_a_flag_blocks_from_it_or_below()
    {
        var boundary = new DevbookQualityBoundary(
            "work",
            "work",
            [Claim("untested", flags: "no test linked"), Claim("unrun", flags: "no run"), Claim("vacuous", flags: "vacuous"), Claim("clean")],
            testingLevel: 2);

        Assert.Equal(["untested", "unrun"], boundary.Claims.Where(boundary.Blocks).Select(claim => claim.Title));
        Assert.Equal(2, boundary.BlockingCount);
    }

    [Fact]
    public void A_flag_devbook_does_not_list_blocks_nothing()
    {
        var boundary = new DevbookQualityBoundary("work", "work", [Claim("flaky", flags: "flaky")], testingLevel: 4);

        Assert.Equal(0, boundary.BlockingCount);
    }

    [Fact]
    public void Claims_are_grouped_under_their_first_blocking_flag_in_blocks_from_order()
    {
        var boundary = new DevbookQualityBoundary(
            "work",
            "work",
            [
                Claim("stale", flags: "stale run"),
                Claim("failed-and-unrun", flags: ["no run", "failed"]),
                Claim("untested", flags: "no test linked"),
                Claim("clean"),
                Claim("also-untested", flags: ["name drift", "no test linked"]),
                Claim("vacuous-only", flags: "vacuous")
            ],
            testingLevel: 2);

        Assert.Equal(
            [
                ("no test linked", new[] { "untested", "also-untested" }),
                ("failed", new[] { "failed-and-unrun" }),
                ("stale run", new[] { "stale" }),
                (DevbookQualityGroup.NothingBlocks, new[] { "clean", "vacuous-only" })
            ],
            boundary.Groups.Select(group => (group.Label, group.Claims.Select(claim => claim.Title).ToArray())));
    }

    [Fact]
    public void The_group_of_claims_nothing_blocks_names_no_flag_and_comes_last()
    {
        var boundary = new DevbookQualityBoundary("work", "work", [Claim("clean"), Claim("untested", flags: "no test linked")], testingLevel: 1);

        var last = boundary.Groups[^1];
        Assert.Null(last.Flag);
        Assert.Null(last.BlocksFrom);
        Assert.Equal("nothing blocks", last.Label);
        Assert.Equal(2, boundary.Groups[0].BlocksFrom);
    }

    [Fact]
    public void Without_a_trace_the_check_flags_alone_count_and_group()
    {
        var untraced = Claim("unlinked", flags: "no test linked") with { Traced = false, LinkedLevels = [], Rung = DevbookProofRung.Unlinked };
        var linked = Claim("linked") with { Traced = false };

        var boundary = DevbookQuality.Boundaries([untraced, linked], testingLevel: 1, contextOrder: ["devbook"])[1];

        Assert.Equal(1, boundary.BlockingCount);
        Assert.Equal(["no test linked", DevbookQualityGroup.NothingBlocks], boundary.Groups.Select(group => group.Label));
        Assert.All(boundary.Claims, claim => Assert.True(claim.Rung <= DevbookProofRung.Linked));
    }
}
