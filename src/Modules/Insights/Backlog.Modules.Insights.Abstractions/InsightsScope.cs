namespace Backlog.Modules.Insights.Abstractions;

/// <summary>
/// How far back a part looks, in whole weeks.
/// <para>
/// Weeks rather than days, and a closed set rather than a number: a productivity
/// figure over a single day is mostly noise about which day of the week it was,
/// and an arbitrary window would make two readings taken a fortnight apart
/// incomparable. Four weeks is "recently", eight "the last two months", twelve
/// "this quarter" and twenty-six "the last half year".
/// </para>
/// <para>
/// Never persisted — the scope is a field of the pane, forgotten when it closes — so
/// the members' numeric values carry no meaning outside this process. The names are
/// kept stable all the same.
/// </para>
/// </summary>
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
/// This is query state, not a preference. Nothing persists it — closing the
/// Insights view forgets it, which is the whole reason the surface has no settings:
/// there is no saved arrangement to get out of step with the code.
/// </para>
/// <para>
/// <see cref="Repositories"/> is <see cref="RepositoryFocus.All"/> for "all
/// repositories" and <see cref="MachineId"/> is null for "all machines". Each is
/// the absence of a focus rather than a special repository or machine called all,
/// so a part that scopes by one of them can branch on it and a part that cannot
/// scope at all — every cost part, and every GitHub-backed part where the machine
/// is concerned — can ignore it without pretending.
/// </para>
/// <para>
/// The repositories are a set, not one alias, because the focus is the shell's
/// repository scope and that scope takes several at once. A part that can only
/// name one takes the set's anchor.
/// </para>
/// <para>
/// The two focuses are independent and neither part of the surface honours both.
/// GitHub does not report which machine a pull request was worked from, and Claude
/// records no repository against a session, so a dimension a part cannot answer for
/// is stated on that part rather than quietly ignored — see
/// <c>InsightsPartBase.FollowsRepository</c> and <c>FollowsMachine</c>.
/// </para>
/// <para>
/// <see cref="MachineId"/> is appended last on purpose: it keeps every existing
/// positional construction meaning what it already meant.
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
    /// period by derivation, which is what lets the period control move without a read
    /// — and it is here rather than in the one derivation that used to keep it so the
    /// machine filter, which asks the same source, reads exactly as far back as the
    /// figures it narrows.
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
