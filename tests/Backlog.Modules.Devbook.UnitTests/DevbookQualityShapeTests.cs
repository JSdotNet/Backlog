namespace Backlog.Modules.Devbook.UnitTests;

/// <summary>
/// The shape card of a boundary's summary: the one test-suite shape its linked levels
/// make — unit-only, ice-cream cone, hourglass, repeat proof — or none.
/// </summary>
public sealed class DevbookQualityShapeTests
{
    private static DevbookQualityClaim Claim(params string[] linked) =>
        new($".domain/work/requirements.md#{Guid.NewGuid():N}", "claim", DevbookQualityKind.Requirement, "work", linked, ["seam", "integration", "e2e"], [], DevbookProofRung.Linked, Traced: true);

    private static DevbookQualityShapeKind ShapeOf(params DevbookQualityClaim[] claims) =>
        DevbookQualityShape.Of(new DevbookQualityBoundary("work", "work", claims, testingLevel: 1)).Kind;

    [Fact]
    public void Every_linked_claim_proved_by_unit_alone_is_unit_only()
    {
        Assert.Equal(DevbookQualityShapeKind.UnitOnly, ShapeOf(Claim("unit"), Claim("unit"), Claim()));
    }

    [Fact]
    public void More_than_half_the_linked_claims_reaching_e2e_at_most_is_an_ice_cream_cone()
    {
        Assert.Equal(DevbookQualityShapeKind.IceCreamCone, ShapeOf(Claim("e2e"), Claim("e2e"), Claim("integration")));
    }

    [Fact]
    public void Exactly_half_reaching_e2e_is_no_ice_cream_cone()
    {
        Assert.NotEqual(DevbookQualityShapeKind.IceCreamCone, ShapeOf(Claim("e2e"), Claim("integration")));
    }

    [Fact]
    public void Units_and_e2e_with_nothing_at_the_seam_is_an_hourglass()
    {
        Assert.Equal(DevbookQualityShapeKind.Hourglass, ShapeOf(Claim("unit"), Claim("unit"), Claim("e2e"), Claim("integration")));
    }

    [Fact]
    public void A_quarter_of_the_linked_claims_proved_at_more_than_one_level_is_repeat_proof()
    {
        Assert.Equal(DevbookQualityShapeKind.RepeatProof, ShapeOf(Claim("seam", "integration"), Claim("seam"), Claim("seam"), Claim("integration")));
    }

    [Fact]
    public void A_suite_with_no_pattern_or_no_link_has_no_shape()
    {
        Assert.Equal(DevbookQualityShapeKind.None, ShapeOf(Claim("seam"), Claim("integration"), Claim("seam")));
        Assert.Equal(DevbookQualityShapeKind.None, ShapeOf(Claim(), Claim()));
        Assert.Equal(DevbookQualityShapeKind.None, ShapeOf());
    }

    [Fact]
    public void An_ice_cream_cone_wins_over_an_hourglass_and_repeat_proof()
    {
        Assert.Equal(DevbookQualityShapeKind.IceCreamCone, ShapeOf(Claim("unit", "e2e"), Claim("e2e"), Claim("unit")));
    }

    [Fact]
    public void Every_shape_explains_itself_in_one_sentence()
    {
        var shapes = Enum.GetValues<DevbookQualityShapeKind>().Select(DevbookQualityShape.For).ToList();

        Assert.All(shapes, shape => Assert.False(string.IsNullOrWhiteSpace(shape.Name)));
        Assert.All(shapes, shape => Assert.EndsWith(".", shape.Explanation));
        Assert.Contains("keep the lowest", DevbookQualityShape.For(DevbookQualityShapeKind.RepeatProof).Explanation, StringComparison.OrdinalIgnoreCase);
    }
}
