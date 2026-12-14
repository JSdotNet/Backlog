namespace Backlog.Modules.Devbook.Quality;

/// <summary>One segment of a kind's stacked bar: the claims whose highest linked level
/// is <see cref="Level"/>, or — when <see cref="NoTest"/> — the claims that link no test.</summary>
/// <param name="Level">One of <see cref="DevbookQualityLevels.SegmentLevels"/>, or
/// <see cref="DevbookQualityLevels.NoTest"/>.</param>
/// <param name="BelowLevel">Whether the level is below the lowest one the kind is expected
/// at: the segment is drawn hatched.</param>
/// <param name="NoTest">Whether the segment counts the claims that link no test: it is
/// drawn in the fault tone.</param>
public sealed record DevbookQualitySegment(string Level, int Count, bool BelowLevel, bool NoTest);

/// <summary>
/// One kind's stacked bar in a boundary's summary: its claims counted by their highest
/// linked level, lowest first, then those that link no test. A segment with no claim is
/// left out.
/// </summary>
public sealed record DevbookQualityKindLevels(DevbookQualityKind Kind, IReadOnlyList<DevbookQualitySegment> Segments)
{
    /// <summary>How many claims of the kind the boundary holds.</summary>
    public int Total => Segments.Sum(segment => segment.Count);

    /// <summary>How many are linked below the level their kind is expected at.</summary>
    public int BelowLevelCount => Segments.Where(segment => segment.BelowLevel).Sum(segment => segment.Count);

    /// <summary>How many link no test at all.</summary>
    public int NoTestCount => Segments.Where(segment => segment.NoTest).Sum(segment => segment.Count);

    /// <summary>The bar of one kind's claims; null when there is none.</summary>
    internal static DevbookQualityKindLevels? Of(DevbookQualityKind kind, IReadOnlyList<DevbookQualityClaim> claims)
    {
        if (claims.Count == 0) return null;

        var segments = new List<DevbookQualitySegment>();
        foreach (var level in DevbookQualityLevels.SegmentLevels.Append(DevbookQualityLevels.NoTest))
        {
            var at = claims.Where(claim => claim.Segment == level).ToList();
            if (at.Count == 0) continue;

            var noTest = level == DevbookQualityLevels.NoTest;
            segments.Add(new DevbookQualitySegment(level, at.Count, !noTest && at.Any(claim => claim.IsBelowLevel), noTest));
        }

        return new DevbookQualityKindLevels(kind, segments);
    }
}
