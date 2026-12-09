using System.Globalization;
using System.Text.RegularExpressions;
using Backlog.Modules.Work.Abstractions.Tasks;
using Backlog.Modules.Work.Abstractions.Tasks.Services;

namespace Backlog.Modules.Work.UI.Tasks;

/// <summary>The three groups the Plans view reads the selected plan in (local ADR 0072 §3).</summary>
public enum PlanSection
{
    /// <summary>In a session.</summary>
    Now,

    /// <summary>Ready to pick up, queued with the plan while it is queued.</summary>
    Next,

    /// <summary>Still waiting on another entry, or not yet ready itself.</summary>
    Waiting,

    /// <summary>Finished, or merged into the plan branch.</summary>
    Done
}

/// <summary>One entry of the selected plan, in its group.</summary>
/// <param name="Row">The entry.</param>
/// <param name="State">The state its plan's run gives it.</param>
/// <param name="Section">The group it reads under.</param>
/// <param name="Number">How a line names it: <c>#14</c> off a numbered title, else the title.</param>
public sealed record PlanSectionEntry(EntryRow Row, PlanEntryState State, PlanSection Section, string Number);

/// <summary>One wave of Later's waiting entries: the waiting entries of that wave of the
/// plan (<see cref="PlanWaves"/>), each with the card's detail.</summary>
/// <param name="Number">The wave, from 1.</param>
/// <param name="Entries">Its waiting entries, in the store's order.</param>
public sealed record PlanLaterWave(int Number, IReadOnlyList<PlanWaveEntry> Entries)
{
    /// <summary>The wave's heading: <c>Wave 3 · 4 waiting · 18 pts</c>, the points left
    /// out when none of its entries is sized.</summary>
    public string Heading
    {
        get
        {
            var points = Entries.Sum(entry => entry.Entry.Row.PreviewEffort ?? 0);
            var heading = $"Wave {Number.ToString(CultureInfo.InvariantCulture)} · {Entries.Count.ToString(CultureInfo.InvariantCulture)} waiting";

            return points == 0 ? heading : $"{heading} · {points.ToString(CultureInfo.InvariantCulture)} {(points == 1 ? "pt" : "pts")}";
        }
    }
}

/// <summary>The selected plan, expanded: its heading and its Now, Next and Later groups.</summary>
/// <param name="Tag">The plan tag, <c>+</c> and all.</param>
/// <param name="Name">The plan's name, the tag without its sigil.</param>
/// <param name="Entries">Every entry of the plan with its group, in the store's order.</param>
/// <param name="PointsLeft">The effort of the entries not yet done.</param>
/// <param name="RunState">The plan's run state, as its rail row reads it.</param>
/// <param name="UnlockLine">Later's waiting line.</param>
/// <param name="DoneLine">Later's done line.</param>
/// <param name="LaterWaves">Later's waiting entries by wave, the empty waves left out.</param>
/// <param name="Repositories">Each entry's repositories as its row names them, by task id;
/// empty for a plan whose entries name one repository or none.</param>
public sealed record PlanSectionsView(
    string Tag,
    string Name,
    IReadOnlyList<PlanSectionEntry> Entries,
    int PointsLeft,
    PlanRunState RunState,
    string UnlockLine,
    string DoneLine,
    IReadOnlyList<PlanLaterWave> LaterWaves,
    IReadOnlyDictionary<string, string>? Repositories = null)
{
    /// <summary>The repositories a row names, or null when it names none: only in a
    /// plan whose entries span more than one.</summary>
    public string? RepositoryOf(EntryRow row) =>
        Repositories is not null && row is not null && Repositories.TryGetValue(row.TaskId, out var label) ? label : null;

    /// <summary>The entries in a session.</summary>
    public IReadOnlyList<PlanSectionEntry> Now => [.. Entries.Where(entry => entry.Section is PlanSection.Now)];

    /// <summary>The ready entries.</summary>
    public IReadOnlyList<PlanSectionEntry> Next => [.. Entries.Where(entry => entry.Section is PlanSection.Next)];

    /// <summary>The waiting entries, Later's first line.</summary>
    public IReadOnlyList<PlanSectionEntry> Waiting => [.. Entries.Where(entry => entry.Section is PlanSection.Waiting)];

    /// <summary>The done entries, Later's second line.</summary>
    public IReadOnlyList<PlanSectionEntry> Done => [.. Entries.Where(entry => entry.Section is PlanSection.Done)];

    /// <summary>All the plan's entries.</summary>
    public int Total => Entries.Count;

    /// <summary>The plan branch its work lands on.</summary>
    public string Branch => PlanEntryState.PlanBranchPrefix + Name;

    /// <summary>The heading's count: <c>8 of 24 · 71 pts left</c>.</summary>
    public string ProgressText =>
        $"{Done.Count} of {Total} · {PointsLeft.ToString(CultureInfo.InvariantCulture)} {(PointsLeft == 1 ? "pt" : "pts")} left";

    /// <summary>The heading's run state, or empty when it has none to say.</summary>
    public string RunStateText => RunState switch
    {
        PlanRunState.Running => "Plan session running · unattended",
        PlanRunState.Queued => "Queued",
        _ => string.Empty,
    };

    /// <summary>The bar's three segments, each 0 to 100 of the plan's entries.</summary>
    public (int Done, int Now, int Next) BarPercents => Total == 0
        ? (0, 0, 0)
        : (Percent(Done.Count), Percent(Now.Count), Percent(Next.Count));

    private int Percent(int count) => (int)Math.Round(count * 100.0 / Total, MidpointRounding.AwayFromZero);
}

/// <summary>
/// The Plans view's main column (local ADR 0072 §3;
/// <c>.devbook/domain/work/requirements.task.md#requirement-the-selected-plan-reads-as-now-next-and-later</c>):
/// the selected plan read as Now, Next and Later. Pure, over the plan entry states the
/// Tasks state already derives.
/// </summary>
public static partial class PlanSections
{
    /// <summary>How many entries Later's waiting line names as next to unlock.</summary>
    public const int UnlockNamed = 3;

    /// <summary>The group a plan entry state reads under. A ready <c>test</c> or
    /// <c>task</c> that waits on no open entry, and a held entry, are Next — their state
    /// says why the run leaves them; one not ready, or waiting on another open entry,
    /// is waiting like any other and keeps its Left for you label.</summary>
    public static PlanSection SectionOf(EntryRow row, PlanEntryState state)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(state);

        return state.State switch
        {
            PlanEntryQueueState.Done or PlanEntryQueueState.Landed => PlanSection.Done,
            PlanEntryQueueState.InPlanSession => PlanSection.Now,
            PlanEntryQueueState.Ready or PlanEntryQueueState.QueuedWithPlan or PlanEntryQueueState.HeldForYou => PlanSection.Next,
            PlanEntryQueueState.LeftForYou when row.PreviewStatus is EntryStatus.Ready && !state.WaitsOnOpen => PlanSection.Next,
            _ => PlanSection.Waiting,
        };
    }

    /// <summary>The selected plan, expanded.</summary>
    /// <param name="plan">The plan as its rail row reads it.</param>
    /// <param name="states">Its entries with their states, in the store's order.</param>
    /// <param name="dependsOn">What an entry waits on, as resolved task ids.</param>
    /// <param name="aliasOf">A repository's configured alias, or null for one this
    /// workspace does not know.</param>
    public static PlanSectionsView Build(
        PlanRailPlan plan,
        IReadOnlyList<(EntryRow Row, PlanEntryState State)> states,
        Func<EntryRow, IReadOnlyList<string>> dependsOn,
        Func<string, string?>? aliasOf = null)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(states);
        ArgumentNullException.ThrowIfNull(dependsOn);

        var entries = states
            .Select(pair => new PlanSectionEntry(pair.Row, pair.State, SectionOf(pair.Row, pair.State), NumberOf(pair.Row.PreviewTitle)))
            .ToList();

        var pointsLeft = entries.Where(entry => entry.Section is not PlanSection.Done).Sum(entry => entry.Row.PreviewEffort ?? 0);
        var branch = PlanEntryState.PlanBranchPrefix + plan.Name;

        return new PlanSectionsView(
            plan.Tag,
            plan.Name,
            entries,
            pointsLeft,
            plan.State,
            UnlockLine(entries, dependsOn),
            DoneLine(entries, branch),
            LaterWaves(entries, dependsOn, branch),
            RepositoryLabels(entries, aliasOf ?? (_ => null)));
    }

    /// <summary>
    /// Which repository each entry is for, by task id, as its row names it: the
    /// configured alias, else the name after the owner, several joined by commas. Empty
    /// unless the plan's entries name more than one repository between them, so a plan
    /// in one repository reads as it always has. Repositories are told apart by their
    /// alias when configured, else by the name as written — so <c>acme/app</c> and
    /// <c>other/app</c> are two, even though both read <c>app</c>. An entry naming none is
    /// left out.
    /// </summary>
    /// <param name="entries">The plan's entries.</param>
    /// <param name="aliasOf">A repository's configured alias, or null.</param>
    public static IReadOnlyDictionary<string, string> RepositoryLabels(
        IReadOnlyList<PlanSectionEntry> entries,
        Func<string, string?> aliasOf)
    {
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentNullException.ThrowIfNull(aliasOf);

        var names = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        var repositories = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in entries)
        {
            var labels = new List<string>();
            foreach (var repo in entry.Row.PreviewRepoIds)
            {
                if (string.IsNullOrWhiteSpace(repo)) continue;

                var alias = aliasOf(repo);
                repositories.Add(alias ?? repo.Trim());

                var label = alias ?? ShortName(repo);
                if (label.Length > 0 && !labels.Contains(label, StringComparer.OrdinalIgnoreCase)) labels.Add(label);
            }

            names.TryAdd(entry.Row.TaskId, labels);
        }

        if (repositories.Count < 2) return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        return names
            .Where(pair => pair.Value.Count > 0)
            .ToDictionary(pair => pair.Key, pair => string.Join(", ", pair.Value), StringComparer.OrdinalIgnoreCase);
    }

    private static string ShortName(string repo)
    {
        var trimmed = repo.Trim();
        var slash = trimmed.LastIndexOf('/');

        return slash < 0 ? trimmed : trimmed[(slash + 1)..];
    }

    /// <summary>
    /// Later's waiting entries by wave (local ADR 0072 §3, §7): each wave of the plan's
    /// waves that still holds a waiting entry, with those entries alone, so Later reads
    /// the rest of the plan in the order its dependencies release it.
    /// </summary>
    public static IReadOnlyList<PlanLaterWave> LaterWaves(
        IReadOnlyList<PlanSectionEntry> entries,
        Func<EntryRow, IReadOnlyList<string>> dependsOn,
        string branch)
    {
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentNullException.ThrowIfNull(dependsOn);

        if (!entries.Any(entry => entry.Section is PlanSection.Waiting)) return [];

        return [.. PlanWaves.Build(entries, dependsOn, branch)
            .Select(wave => new PlanLaterWave(wave.Number, [.. wave.Entries.Where(card => card.Waiting)]))
            .Where(wave => wave.Entries.Count > 0)];
    }

    /// <summary>
    /// Later's waiting line: <c>10 waiting — next to unlock: #20 when #14 and #17 land</c>.
    /// Next to unlock is a waiting entry every open entry it waits on is itself not
    /// waiting — in a session or ready — so it is one landing away; at most
    /// <see cref="UnlockNamed"/> are named, in the store's order. With none so placed
    /// the line is the count alone.
    /// </summary>
    public static string UnlockLine(IReadOnlyList<PlanSectionEntry> entries, Func<EntryRow, IReadOnlyList<string>> dependsOn)
    {
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentNullException.ThrowIfNull(dependsOn);

        var waiting = entries.Where(entry => entry.Section is PlanSection.Waiting).ToList();
        if (waiting.Count == 0) return "Nothing waiting";

        var byId = new Dictionary<string, PlanSectionEntry>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in entries) byId.TryAdd(entry.Row.TaskId, entry);

        var unlocks = new List<string>();
        foreach (var entry in waiting)
        {
            if (unlocks.Count == UnlockNamed) break;

            var open = dependsOn(entry.Row)
                .Select(id => byId.GetValueOrDefault(id))
                .Where(blocker => blocker is not null && blocker.Section is not PlanSection.Done)
                .Select(blocker => blocker!)
                .ToList();

            if (open.Count == 0 || open.Any(blocker => blocker.Section is PlanSection.Waiting)) continue;

            unlocks.Add($"{entry.Number} when {JoinAnd(open.Select(blocker => blocker.Number))} {(open.Count == 1 ? "lands" : "land")}");
        }

        var count = $"{waiting.Count.ToString(CultureInfo.InvariantCulture)} waiting";

        return unlocks.Count == 0 ? count : $"{count} — next to unlock: {string.Join(", ", unlocks)}";
    }

    /// <summary>
    /// Later's done line: <c>8 done — 6 merged into plan/x · last: #13, PR #1841</c>, the
    /// last being the latest done entry, in the store's order, whose pull request merged
    /// into the plan branch.
    /// </summary>
    public static string DoneLine(IReadOnlyList<PlanSectionEntry> entries, string branch)
    {
        ArgumentNullException.ThrowIfNull(entries);

        var done = entries.Where(entry => entry.Section is PlanSection.Done).ToList();
        if (done.Count == 0) return "Nothing done yet";

        var merged = done
            .Select(entry => (entry, pullRequest: MergedInto(entry.Row, branch)))
            .Where(pair => pair.pullRequest is not null)
            .ToList();

        var count = $"{done.Count.ToString(CultureInfo.InvariantCulture)} done";
        if (merged.Count == 0) return count;

        var (last, number) = merged[^1];

        return $"{count} — {merged.Count.ToString(CultureInfo.InvariantCulture)} merged into {branch} · last: {last.Number}, PR #{number!.Value.ToString(CultureInfo.InvariantCulture)}";
    }

    /// <summary>How a line names an entry: <c>#14</c> off a title numbered
    /// <c>14 - …</c> (the import grammar's step number), else the title itself.</summary>
    public static string NumberOf(string? title)
    {
        if (string.IsNullOrWhiteSpace(title)) return "an entry";

        var match = StepNumber().Match(title);

        return match.Success ? "#" + match.Groups[1].Value : title.Trim();
    }

    /// <summary>"#14", "#14 and #17", "#14, #15 and #17".</summary>
    public static string JoinAnd(IEnumerable<string> parts)
    {
        var list = parts.ToList();

        return list.Count switch
        {
            0 => string.Empty,
            1 => list[0],
            _ => string.Join(", ", list.Take(list.Count - 1)) + " and " + list[^1],
        };
    }

    /// <summary>The number of the pull request of <paramref name="row"/> merged into
    /// <paramref name="branch"/>, or null.</summary>
    private static int? MergedInto(EntryRow row, string branch)
    {
        foreach (var (link, pullRequest) in row.PullRequestStatuses)
        {
            if (pullRequest.State is LinkedPullRequestState.Merged
                && string.Equals(pullRequest.BaseRefName, branch, StringComparison.OrdinalIgnoreCase))
            {
                return link.Number;
            }
        }

        return null;
    }

    [GeneratedRegex(@"^\s*(\d+)\s+-\s+")]
    private static partial Regex StepNumber();
}
