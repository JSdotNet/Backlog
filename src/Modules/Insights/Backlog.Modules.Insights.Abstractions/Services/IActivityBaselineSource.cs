namespace Backlog.Modules.Insights.Abstractions.Services;

/// <summary>One contiguous stretch of time the baseline is asked about.</summary>
/// <param name="From">When the block opens, inclusive.</param>
/// <param name="To">When it closes, exclusive of the next block's start.</param>
public sealed record ActivityWindow(DateTimeOffset From, DateTimeOffset To);

/// <summary>
/// How much work one block held: merged pull requests and closed issues, counted
/// across every repository the block was asked about.
/// <para>
/// Counts and nothing else. There is no pull request here to look inside, and that
/// is the point of the whole port — see <see cref="IActivityBaselineSource"/>.
/// </para>
/// </summary>
public sealed record ActivityVolume(
    DateTimeOffset From,
    DateTimeOffset To,
    int MergedPullRequests,
    int ClosedIssues);

/// <summary>
/// A whole baseline: one row per block, in the order the blocks were asked for.
/// <para>
/// <see cref="Complete"/> false means at least one block could not be counted, so
/// at least one row is a floor and so is anything derived from the highest of them.
/// Reported rather than thrown: a half-year of history with one gap in it is worth
/// scoring against, and an exception is not.
/// </para>
/// </summary>
public sealed record ActivityBaseline(IReadOnlyList<ActivityVolume> Blocks, bool Complete)
{
    public static ActivityBaseline Empty { get; } = new([], true);
}

/// <summary>
/// PORT — how much the person merged and closed in each of a series of past blocks,
/// so the score can be read against their own record rather than against a number
/// somebody picked. Whose work is not a parameter, as on <see cref="IActivitySource"/>.
/// <para>
/// A second port, not a mode of <see cref="IActivitySource"/>: that one reads inside each
/// pull request and is affordable only over a recent window; this one counts at a fixed
/// price per block. The caller chooses the blocks.
/// </para>
/// </summary>
public interface IActivityBaselineSource
{
    /// <summary>
    /// Merged pull request and closed issue counts per block, for the signed-in
    /// person's own work in the given repositories. An empty repository list or an
    /// empty block list answers <see cref="ActivityBaseline.Empty"/> rather than
    /// asking anybody anything.
    /// </summary>
    Task<ActivityBaseline> GetBaselineAsync(
        IReadOnlyList<InsightsRepository> repositories,
        IReadOnlyList<ActivityWindow> blocks,
        CancellationToken cancellationToken = default);
}
