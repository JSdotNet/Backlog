using Backlog.Modules.Insights.Abstractions.Insights;
using Backlog.Modules.Insights.Abstractions.Services;

namespace Backlog.Modules.Insights.Services;

/// <summary>
/// What full marks is worth per week, for the two inputs counted in whole items.
/// </summary>
/// <remarks>
/// Rates rather than totals, so one baseline serves every window. Each is the reader's
/// own best recent block divided by its weeks; a zero, for no history, makes the input
/// drop out, and there is no constant to fall back to.
/// Rule: .devbook/domain/insights/context.md#runtime
/// </remarks>
internal sealed record ProductivityTargets(
    decimal MergedPerWeek,
    decimal ClosedPerWeek)
{
    /// <summary>No history at all. Every volume input drops out; the quality score
    /// is unaffected, because its inputs never needed a target.</summary>
    internal static ProductivityTargets None { get; } = new(0m, 0m);
}

/// <summary>
/// How the two productivity scores are worked out, and what each is made of.
/// </summary>
/// <remarks>
/// <para>
/// The weighted, weight-normalised mean of the metrics library's <c>MetricScoring.Score</c>,
/// restated because this module may not reference a UI library; a unit test holds the
/// two equal. Weights are normalised by their total, so all 1 gives a plain average.
/// </para>
/// Rule: .devbook/domain/insights/context.md#runtime
/// </remarks>
internal static class ProductivityScoring
{
    /// <summary>The scale every score is on. Not a percentage of anything — 0 is
    /// "none of the inputs moved" and 100 is "every input at full marks".</summary>
    internal const decimal MaxScore = 100m;

    /// <summary>
    /// How far above the reader's own record full marks sits.
    /// </summary>
    /// <remarks>
    /// At exactly your record you read 0.8, not 1.0, so there is somewhere left to go; a
    /// bar at the record itself would read full marks for everybody at their best.
    /// </remarks>
    private const decimal GrowthHeadroom = 1.25m;

    /// <summary>Where a change stops being one somebody can hold in their head. In
    /// the label as well as here, because that is what makes it arguable on screen —
    /// the same reason every other number in this file reaches the card.</summary>
    private const int SmallChangedLines = 400;

    /// <summary>And how many files that same change touches.</summary>
    private const int FewChangedFiles = 10;

    /// <summary>How quickly a first review has to arrive to count as prompt.</summary>
    private static readonly TimeSpan PromptReview = TimeSpan.FromDays(1);

    internal static decimal Score(IReadOnlyList<ProductivityScoreInput>? inputs)
    {
        if (inputs is null || inputs.Count == 0) return 0m;

        var totalWeight = inputs.Sum(input => input.Weight);

        if (totalWeight <= 0m) return 0m;

        var weighted = inputs.Sum(input => input.Normalized * input.Weight);

        return Math.Round(weighted / totalWeight * MaxScore, 1, MidpointRounding.AwayFromZero);
    }

    /// <summary>One score from its inputs: the figure and the composition together,
    /// so the card cannot show one without the other.</summary>
    internal static ProductivityScore ScoreOf(IReadOnlyList<ProductivityScoreInput> inputs) =>
        new(Score(inputs), inputs);

    /// <summary>
    /// The volume inputs behind a score for one window of activity: merged pull
    /// requests and closed issues, weighted 3-2, each against the reader's own record.
    /// </summary>
    /// <remarks>
    /// An input whose full marks works out to zero is left out rather than scored as
    /// zero. That is what happens to a volume input with no history to target it
    /// against, and it is safe precisely because the weights are normalised by their
    /// total — which is also why no constant is needed for the case.
    /// </remarks>
    internal static IReadOnlyList<ProductivityScoreInput> VolumeInputsFor(
        IReadOnlyList<ActivityPullRequest> pullRequests,
        IReadOnlyList<ActivityIssue> issues,
        int weeks,
        ProductivityTargets? targets = null)
    {
        ArgumentNullException.ThrowIfNull(pullRequests);
        ArgumentNullException.ThrowIfNull(issues);

        var against = targets ?? ProductivityTargets.None;

        var candidates = new List<ProductivityScoreInput>
        {
            new(
                "Pull requests merged",
                pullRequests.Count,
                FullMarks(against.MergedPerWeek, weeks),
                3m),
            new(
                "Issues closed",
                issues.Count,
                FullMarks(against.ClosedPerWeek, weeks),
                2m)
        };

        return [.. candidates.Where(input => input.Max > 0m)];
    }

    /// <summary>
    /// The quality inputs behind a score for one window of activity: up to five
    /// proportions, weighted 2-1-1-1-1.
    /// </summary>
    /// <remarks>
    /// An input whose eligible set is empty is left out rather than scored as zero.
    /// A window with no reviewed pull request has nothing to say about review
    /// promptness, and scoring that silence as a nil would drag the whole figure
    /// down for an absence of evidence.
    /// </remarks>
    internal static IReadOnlyList<ProductivityScoreInput> QualityInputsFor(
        IReadOnlyList<ActivityPullRequest> pullRequests)
    {
        ArgumentNullException.ThrowIfNull(pullRequests);

        var reviewed = pullRequests.Where(pr => pr.FirstReviewedAt is not null).ToList();
        var timed = reviewed.Where(pr => pr.ReviewTurnaround is not null).ToList();

        // Only the pull requests whose size was actually read. One whose diff could
        // not be fetched carries a zero that is not a small change, so it belongs to
        // neither the numerator nor the denominator: the input is a proportion of
        // what could be read, and the card shows that denominator.
        var sized = pullRequests.Where(pr => pr.SizeKnown).ToList();

        // Only the pull requests whose branch was synced with its base at all. A
        // branch that never synced cannot have hit a conflict syncing, and one
        // whose commits could not be read has nothing to say either way; both
        // stay out of the numerator and the denominator alike.
        var synced = pullRequests.Where(pr => pr.WasSynced).ToList();

        var candidates = new List<ProductivityScoreInput>
        {
            new(
                "First review within a day",
                timed.Count(pr => pr.ReviewTurnaround <= PromptReview),
                timed.Count,
                2m),
            new(
                "Merged without post-review churn",
                reviewed.Count(pr => !pr.HasChurn),
                reviewed.Count,
                1m),
            new(
                "Merged without a conflicted sync",
                synced.Count(pr => !pr.HasConflictedSync),
                synced.Count,
                1m),
            new(
                $"Merged under {SmallChangedLines} changed lines",
                sized.Count(pr => pr.ChangedLines <= SmallChangedLines),
                sized.Count,
                1m),
            new(
                $"Merged touching {FewChangedFiles} files or fewer",
                sized.Count(pr => pr.ChangedFiles <= FewChangedFiles),
                sized.Count,
                1m)
        };

        return [.. candidates.Where(input => input.Max > 0m)];
    }

    /// <summary>
    /// One volume input's full marks: the reader's own best rate, over this window,
    /// with room to grow. Zero rate in, zero out — and an input whose full marks is
    /// zero is dropped rather than scored, which is how "no history" reaches the
    /// screen as an absent input instead of as a nil.
    /// </summary>
    internal static decimal FullMarks(decimal ratePerWeek, int weeks) =>
        ratePerWeek <= 0m ? 0m : ratePerWeek * weeks * GrowthHeadroom;
}
