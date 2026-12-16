namespace Backlog.Modules.Insights.Abstractions;

/// <summary>
/// How far back a part looks, in whole weeks: a closed set, so two readings taken apart
/// stay comparable. Never persisted, so the numeric values mean nothing outside the process.
/// </summary>
/// <remarks>Rule: .devbook/domain/insights/requirements.md#requirement-the-window-opens-on-twelve-weeks</remarks>
public enum InsightsPeriod
{
    FourWeeks,
    EightWeeks,
    TwelveWeeks,
    TwentySixWeeks
}

/// <summary>
/// What the Insights view is currently looking at: some repositories or all of them, one
/// machine or all of them, over one of the four windows.
/// <para>
/// Query state, never persisted. <see cref="Repositories"/> is <see cref="RepositoryFocus.All"/>
/// and <see cref="MachineId"/> null for no focus; the repositories are the shell's scope,
/// a set, and a part that names one takes its anchor.
/// </para>
/// <para>
/// A part states which focus it cannot follow rather than ignoring it quietly
/// (<c>InsightsPartBase.FollowsRepository</c> and <c>FollowsMachine</c>).
/// </para>
/// </summary>
public sealed record InsightsScope(
    RepositoryFocus? Repositories = null,
    InsightsPeriod Period = InsightsPeriod.TwelveWeeks,
    string? MachineId = null)
{
    /// <summary>What the Insights view opens on: every repository, every machine, over a
    /// quarter.</summary>
    public static InsightsScope Default { get; } = new();

    /// <summary>
    /// The widest any period reaches back: twenty-six weeks, the longest member of
    /// <see cref="InsightsPeriod"/>. A source read back to this once answers every
    /// period, and the machine filter, by derivation.
    /// </summary>
    public static TimeSpan Horizon { get; } = TimeSpan.FromDays(7 * 26);

    /// <summary>The repositories in focus. Never null: a caller that passes none
    /// gets <see cref="RepositoryFocus.All"/>, so "not narrowed" has one spelling.</summary>
    public RepositoryFocus Repositories { get; init; } = Repositories ?? RepositoryFocus.All;

    /// <summary>True when no repository is in focus.</summary>
    public bool IsAllRepositories => Repositories.IsAll;

    /// <summary>True when no single machine is in focus.</summary>
    public bool IsAllMachines => string.IsNullOrWhiteSpace(MachineId);

    /// <summary>The window as whole weeks.</summary>
    public int Weeks => Period switch
    {
        InsightsPeriod.FourWeeks => 4,
        InsightsPeriod.EightWeeks => 8,
        InsightsPeriod.TwentySixWeeks => 26,
        _ => 12
    };

    /// <summary>
    /// The window as a half-open instant range ending at <paramref name="now"/>,
    /// aligned to the start of a day so two calls a minute apart bucket
    /// identically. A caller passes its own clock: nothing in this module reads
    /// one, so a test can ask for a fixed window.
    /// </summary>
    public (DateTimeOffset From, DateTimeOffset To) Window(DateTimeOffset now)
    {
        var to = new DateTimeOffset(now.Date, now.Offset);
        return (to.AddDays(-7 * Weeks), now);
    }
}
