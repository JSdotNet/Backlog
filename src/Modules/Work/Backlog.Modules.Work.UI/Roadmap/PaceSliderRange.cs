namespace Backlog.Modules.Work.UI.Roadmap;

/// <summary>
/// The line a lane's pace slider runs along, in story points a week: from the lower to the
/// higher of the lane's measured pace and the typed pace, or from half the typed pace to
/// double it when the two match or nothing was measured. Stepped a whole point; both ends
/// rounded outward onto whole points, the line reaching the pace in use and starting at one
/// point at least, since a pace of zero has no length to draw.
/// </summary>
/// <remarks>Term: .devbook/domain/work/context.md#story-points-a-week</remarks>
internal readonly record struct PaceSliderRange(decimal Min, decimal Max, decimal Step)
{
    /// <summary>A whole point a week: the one figure the slider sets.</summary>
    public const decimal WholePoint = 1m;

    public static PaceSliderRange Of(decimal? twoWeek, decimal typed, decimal current)
    {
        var low = typed / 2m;
        var high = typed * 2m;

        if (twoWeek is { } measured && measured != typed)
        {
            low = Math.Min(measured, typed);
            high = Math.Max(measured, typed);
        }

        low = Math.Min(low, current);
        high = Math.Max(high, current);

        var min = Math.Max(WholePoint, Math.Floor(low));
        var max = Math.Ceiling(high);

        // One step at least, so there is a line to move along.
        if (max <= min) max = min + WholePoint;

        return new PaceSliderRange(min, max, WholePoint);
    }
}
