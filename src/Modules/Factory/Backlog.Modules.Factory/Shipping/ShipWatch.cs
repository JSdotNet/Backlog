namespace Backlog.Modules.Factory.Shipping;

/// <summary>
/// The ship flow's watch over one run's pull request (local ADR 0094 §2): from the moment a run
/// at Dark — or at Factory with auto-merge on (§27) — opened it ready for review, for at most <see cref="ShipLimits.WatchDays"/> days. Kept
/// by the Factory beside the run, one file per run — never in the run's own record, which the
/// sequencer is still writing while Report Back and Summary run.
/// </summary>
public sealed class ShipWatch
{
    /// <summary>The run whose pull request this is.</summary>
    public required string RunId { get; init; }

    /// <summary>The repository, as <c>owner/name</c>.</summary>
    public required string Repository { get; init; }

    /// <summary>The run's entry, which every ship request names beside its target.</summary>
    public Guid? EntryId { get; init; }

    /// <summary>The pull request's number.</summary>
    public required int PullRequest { get; init; }

    /// <summary>The pull request's address, for the notice a stop raises.</summary>
    public string? Url { get; set; }

    /// <summary>When the watch began: the seven days run from here.</summary>
    public required DateTimeOffset StartedAt { get; init; }

    /// <summary>The head commit last seen on the pull request.</summary>
    public string? Head { get; set; }

    /// <summary>The head commit the reviewer and every merge check last passed. A push moves the
    /// head away from it, and the change goes through them again before it may merge.</summary>
    public string? ClearedHead { get; set; }

    /// <summary>The rounds spent per event — <c>checks</c>, <c>branch</c>, <c>comments</c> —
    /// each a session queued.</summary>
    public Dictionary<string, int> Rounds { get; init; } = new(StringComparer.Ordinal);

    /// <summary>The event a queued session is working on, or null while none is.</summary>
    public ShipPending? Pending { get; set; }

    /// <summary>Review activity up to here has been answered or predates the watch: only a
    /// trusted comment after it raises a comments event.</summary>
    public DateTimeOffset CommentsSeenUntil { get; set; }

    /// <summary>Every <c>event@head</c> a block finished with an outcome other than
    /// <c>rerun</c> or <c>waiting</c>, so the same failure on the same commit is not queued
    /// twice.</summary>
    public HashSet<string> Handled { get; init; } = new(StringComparer.Ordinal);

    /// <summary>After a block re-ran the checks or left them running, no checks event is raised
    /// before this time, so the pull request state read before the re-run does not queue the
    /// failure again.</summary>
    public DateTimeOffset? ChecksSettleAt { get; set; }

    /// <summary>Every outcome a block reported, in order.</summary>
    public List<ShipStep> Steps { get; init; } = [];

    /// <summary>Why the flow stopped and asked the person, or null while it watches.</summary>
    public string? Stopped { get; set; }

    /// <summary>When it stopped.</summary>
    public DateTimeOffset? StoppedAt { get; set; }

    /// <summary><c>merged</c> or <c>closed</c> once the pull request ended, or null.</summary>
    public string? Ended { get; set; }

    /// <summary>Whether the watch still looks at the pull request.</summary>
    public bool IsWatching => Stopped is null && Ended is null;

    /// <summary>
    /// Whether <c>pr-merge-ready</c> scored <paramref name="head"/> ready: the last time it ran
    /// on that head it reported <c>merge-ready</c>. What the merge queue merges on (local ADR
    /// 0094 §27).
    /// </summary>
    public bool MergeReadyOn(string? head) =>
        Steps.LastOrDefault(step => step.Block == ShipEvents.Blocks[ShipEvents.Ready] && ShipHeads.Same(step.Head, head)) is { Outcome: ShipEvents.MergeReady };
}

/// <summary>How the ship flow and the merge queue compare head commits.</summary>
public static class ShipHeads
{
    /// <summary>Two heads are the same when one is the other's prefix — a short SHA names the
    /// commit a full one does — compared without regard to case, and at least seven long.</summary>
    public static bool Same(string? a, string? b) =>
        !string.IsNullOrWhiteSpace(a)
        && !string.IsNullOrWhiteSpace(b)
        && (a.StartsWith(b, StringComparison.OrdinalIgnoreCase) || b.StartsWith(a, StringComparison.OrdinalIgnoreCase))
        && Math.Min(a.Length, b.Length) >= 7;
}

/// <summary>A ship request queued and not yet answered.</summary>
/// <param name="Event"><c>checks</c>, <c>branch</c>, <c>comments</c> or <c>ready</c>.</param>
/// <param name="Block">The block its brief runs.</param>
/// <param name="Head">The head commit the event saw.</param>
/// <param name="QueuedAt">When it was queued.</param>
public sealed record ShipPending(string Event, string Block, string Head, DateTimeOffset QueuedAt);

/// <summary>One outcome a ship block reported with <c>complete_step</c>.</summary>
public sealed record ShipStep(string Event, string Block, string Head, string Outcome, string? Output, DateTimeOffset At);

/// <summary>The ship flow's events, the block each runs, and the outcomes each block reports
/// (devbook's engine contract, <b>Ship blocks</b>).</summary>
public static class ShipEvents
{
    /// <summary>A required check failed.</summary>
    public const string Checks = "checks";

    /// <summary>The branch is behind its base, or conflicts with it.</summary>
    public const string Branch = "branch";

    /// <summary>Someone the repository trusts commented.</summary>
    public const string Comments = "comments";

    /// <summary>Nothing blocks a cleared head with green checks that <c>pr-merge-ready</c> has
    /// not scored yet: the score the merge queue waits on (local ADR 0094 §27).</summary>
    public const string Ready = "ready";

    /// <summary>The outcome by which <c>pr-merge-ready</c> scores a head ready to merge.</summary>
    public const string MergeReady = "merge-ready";

    /// <summary>The block each event runs.</summary>
    public static IReadOnlyDictionary<string, string> Blocks { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        [Checks] = "fix-pr-checks",
        [Branch] = "update-pr-branch",
        [Comments] = "pr-merge-ready",
        [Ready] = "pr-merge-ready",
    };

    /// <summary>Each block's closed outcome set; any block may also end <c>blocked</c>.</summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<string>> Outcomes { get; } = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal)
    {
        ["fix-pr-checks"] = ["pushed", "rerun", "waiting", "spent", "needs-person", "superseded"],
        ["update-pr-branch"] = ["updated", "current", "spent", "needs-person", "superseded"],
        ["pr-merge-ready"] = ["merge-ready", "answered", "waiting", "spent", "needs-person", "superseded"],
    };

    /// <summary>The outcomes that stop the flow and ask the person: the block's own limit
    /// reached, work no block may do, or a stop that is no outcome.</summary>
    public static IReadOnlySet<string> Stopping { get; } = new HashSet<string>(["spent", "needs-person", "blocked"], StringComparer.Ordinal);

    /// <summary>What a person reads for an event.</summary>
    public static string Label(string @event) => @event switch
    {
        Checks => "failing checks",
        Branch => "branch updates",
        Comments => "review comments",
        Ready => "merge readiness",
        _ => @event,
    };
}

/// <summary>
/// The ship flow's limits (local ADR 0094 §2): rounds per event and the days in all, from the
/// pinned configuration's <c>ship</c> section where it sets them. Three rounds on checks, three on
/// comments — and three on branch updates — and seven days by default; no configuration may
/// watch longer than seven days.
/// </summary>
/// <param name="Budgets">Rounds per event.</param>
/// <param name="WatchDays">Days the watch runs from ready for review.</param>
public sealed record ShipLimits(IReadOnlyDictionary<string, int> Budgets, int WatchDays)
{
    /// <summary>The most days a watch runs.</summary>
    public const int MostDays = 7;

    /// <summary>The rounds an event gets when the configuration names none.</summary>
    public const int DefaultBudget = 3;

    /// <summary>Three rounds each, seven days.</summary>
    public static ShipLimits Default { get; } = new(
        new Dictionary<string, int>(StringComparer.Ordinal)
        {
            [ShipEvents.Checks] = DefaultBudget,
            [ShipEvents.Branch] = DefaultBudget,
            [ShipEvents.Comments] = DefaultBudget,
            [ShipEvents.Ready] = DefaultBudget,
        },
        MostDays);

    /// <summary>The budget for <paramref name="event"/>.</summary>
    public int Budget(string @event) => Budgets.GetValueOrDefault(@event, DefaultBudget);

    /// <summary>The limits a configuration's <c>ship</c> section sets, over the defaults. A
    /// budget below one, or days outside one to seven, reads as the default.</summary>
    public static ShipLimits From(System.Text.Json.Nodes.JsonObject? ship)
    {
        if (ship is null) return Default;

        var budgets = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var @event in ShipEvents.Blocks.Keys)
        {
            budgets[@event] = Int(ship[@event]?["budget"]) is { } budget && budget >= 1 ? budget : DefaultBudget;
        }

        var days = Int(ship["watchDays"]) is { } watch && watch >= 1 && ShipWatchRules.AWatchLastsAtMostSevenDays.Check(watch) ? watch : MostDays;

        return new ShipLimits(budgets, days);
    }

    private static int? Int(System.Text.Json.Nodes.JsonNode? node)
    {
        try
        {
            return node is System.Text.Json.Nodes.JsonValue value && value.TryGetValue<int>(out var number) ? number : null;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }
}
