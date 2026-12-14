namespace Backlog.Modules.Devbook.Quality;

/// <summary>The test-suite shapes the Quality tab names, after the test playbook.</summary>
public enum DevbookQualityShapeKind
{
    /// <summary>None of the shapes below.</summary>
    None,

    /// <summary>Every linked claim is proved at unit alone.</summary>
    UnitOnly,

    /// <summary>Most linked claims are proved end to end at most.</summary>
    IceCreamCone,

    /// <summary>Units and e2e, and nothing at the seam.</summary>
    Hourglass,

    /// <summary>Many claims are proved at more than one level.</summary>
    RepeatProof
}

/// <summary>
/// The shape card of a boundary's summary: the one shape its claims' linked levels make,
/// with the sentence the card explains it in.
/// </summary>
public sealed record DevbookQualityShape(DevbookQualityShapeKind Kind, string Name, string Explanation)
{
    /// <summary>An ice-cream cone holds more than this share of linked claims at e2e at most.</summary>
    public const double IceCreamConeShare = 0.5;

    /// <summary>Repeat proof holds at least this share of linked claims at more than one level.</summary>
    public const double RepeatProofShare = 0.25;

    /// <summary>
    /// The boundary's shape, over its linked claims, first match wins: unit-only when
    /// every linked claim reaches unit alone; an ice-cream cone when e2e is the highest
    /// level of more than half; an hourglass when some reach unit and some e2e but none
    /// the seam; repeat proof when a quarter or more link more than one level. A
    /// boundary with no linked claim has no shape.
    /// </summary>
    public static DevbookQualityShape Of(DevbookQualityBoundary boundary)
    {
        ArgumentNullException.ThrowIfNull(boundary);

        var linked = boundary.Claims.Where(claim => claim.IsLinked).ToList();
        if (linked.Count == 0) return For(DevbookQualityShapeKind.None);

        bool Reaches(string level) => linked.Any(claim => claim.Levels.Contains(level));

        var kind =
            linked.All(claim => claim.Levels is ["unit"]) ? DevbookQualityShapeKind.UnitOnly
            : linked.Count(claim => claim.Segment == DevbookQualityLevels.E2e) > IceCreamConeShare * linked.Count ? DevbookQualityShapeKind.IceCreamCone
            : Reaches("unit") && Reaches(DevbookQualityLevels.E2e) && !Reaches("seam") ? DevbookQualityShapeKind.Hourglass
            : linked.Count(claim => claim.Levels.Count > 1) >= RepeatProofShare * linked.Count ? DevbookQualityShapeKind.RepeatProof
            : DevbookQualityShapeKind.None;

        return For(kind);
    }

    /// <summary>The card of one shape: its name and its one-sentence explanation.</summary>
    public static DevbookQualityShape For(DevbookQualityShapeKind kind) => kind switch
    {
        DevbookQualityShapeKind.UnitOnly => new(kind, "unit-only",
            "Requirements are proved by one type alone, so nothing reaches the product's surface."),
        DevbookQualityShapeKind.IceCreamCone => new(kind, "ice-cream cone",
            "Mostly e2e: the suite is slow, and a red run does not say which rule broke."),
        DevbookQualityShapeKind.Hourglass => new(kind, "hourglass",
            "Units and e2e but no seam into the app, so requirements are proved only in the browser."),
        DevbookQualityShapeKind.RepeatProof => new(kind, "repeat proof",
            "The same rule is proved at several levels: keep the lowest."),
        DevbookQualityShapeKind.None => new(kind, "no shape found",
            "The linked levels make none of the known shapes.")
    };
}
