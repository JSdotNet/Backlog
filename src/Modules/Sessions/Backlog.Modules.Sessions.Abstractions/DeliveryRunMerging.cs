using JSdotNet.Domain.Rules;

namespace Backlog.Modules.Sessions.Abstractions;

/// <summary>
/// One run, however many surfaces reported it: each surface files the same work under an
/// id of its own. A pure function over the runs it is given, like <see cref="SessionRows"/>,
/// applied by the reader before anything else sees the catalog.
/// <para>
/// <see cref="Window"/> is five minutes: one surface reattaches rather than opening a
/// second run that close, so the window only stops a lone file pairing with a later run's.
/// </para>
/// </summary>
/// <remarks>Rule: .devbook/domain/sessions/domain.session-log.invariants.md#invariant-two-surfaces-reports-of-one-run-are-one-run</remarks>
public static class DeliveryRunMerging
{
    /// <summary>
    /// Two dashboards' files are one delivery run when they name one skill, start within
    /// <see cref="Window"/>, and agree on the session
    /// (<c>.devbook/domain/sessions/domain.session-log.invariants.md#session-log</c>, local ADR 0079). The
    /// effect is a primary taking its partners in <see cref="Merge"/>; without it every file
    /// is a run of its own.
    /// </summary>
    public static readonly Effect TwoSurfacesReportsOfOneRunAreOneRun =
        Rule.Effect("sessions.session-log.two-surfaces-reports-of-one-run-are-one-run");

    /// <summary>A merged run's id, status word, stages and measured figures come from the
    /// first reporter among <c>delivery-surface-dashboard</c>, <c>orch-dashboard</c> and
    /// <c>backlog</c>; the others only fill its blanks. The effect is that ranking, which
    /// decides the primary; without it the dashboards rank by name alone.</summary>
    public static readonly Effect ThePreferredSurfacesFileIsAMergedRunsRecord =
        Rule.Effect("sessions.session-log.the-preferred-surfaces-file-is-a-merged-runs-record");

    /// <summary>A merged run keeps the folder of its <c>backlog</c> file, whichever file is
    /// its record. The effect is that folder taking the primary's in the fold.</summary>
    public static readonly Effect AMergedRunStaysInTheWorktreeTheFlowNamed =
        Rule.Effect("sessions.session-log.a-merged-run-stays-in-the-worktree-the-flow-named");

    /// <summary>How far apart two surfaces' starts of one run may be.</summary>
    public static TimeSpan Window { get; } = TimeSpan.FromMinutes(5);

    /// <summary>The dashboards in the order one is preferred as the record. A dashboard
    /// not listed ranks after every one that is, and alphabetically among its kind.</summary>
    private static readonly string[] Preference = ["delivery-surface-dashboard", "orch-dashboard", NamedFolder];

    /// <summary>The dashboard whose folder is the one the flow named — this product's
    /// own, which <c>start_run</c> hands the worktree — and so the folder a merged run
    /// keeps when its files sit in two.</summary>
    private const string NamedFolder = "backlog";

    /// <summary>The runs with every pair of surfaces' reports folded into one, in the
    /// order given — a merged run sits where its record did.</summary>
    public static IReadOnlyList<DeliveryRun> Merge(IReadOnlyList<DeliveryRun> runs)
    {
        ArgumentNullException.ThrowIfNull(runs);

        if (runs.Count < 2) return runs;

        var taken = new HashSet<DeliveryRun>(ReferenceEqualityComparer.Instance);
        var merged = new Dictionary<DeliveryRun, DeliveryRun>(ReferenceEqualityComparer.Instance);

        // Same skill is the outer condition; the folder and the rest are decided inside
        // the group. Preference first, then the start, so the primary of a pair is
        // always the preferred surface's file, and one surface's own runs are walked
        // oldest first.
        var groups = runs
            .GroupBy(run => run.SkillId)
            .Select(group => group
                .OrderBy(run => Rank(run.Dashboard))
                .ThenBy(run => run.Dashboard, StringComparer.OrdinalIgnoreCase)
                .ThenBy(run => run.StartedAt ?? run.UpdatedAt)
                .ToList());

        foreach (var group in groups)
        {
            foreach (var primary in group)
            {
                if (!taken.Add(primary)) continue;

                // At most one partner per other dashboard: one in the primary's own
                // folder before one in another, then the one whose start is nearest.
                var partners = TwoSurfacesReportsOfOneRunAreOneRun.Apply(new List<DeliveryRun>(), (primary, group, taken), static (_, among) => among.group
                    .Where(candidate => !among.taken.Contains(candidate) && Pairs(among.primary, candidate))
                    .GroupBy(candidate => candidate.Dashboard, StringComparer.OrdinalIgnoreCase)
                    .Select(dashboard => dashboard
                        .OrderBy(candidate => SameFolder(among.primary, candidate) ? 0 : 1)
                        .ThenBy(candidate => Gap(among.primary, candidate))
                        .First())
                    .OrderBy(candidate => Rank(candidate.Dashboard))
                    .ThenBy(candidate => candidate.Dashboard, StringComparer.OrdinalIgnoreCase)
                    .ToList());

                foreach (var partner in partners) taken.Add(partner);

                merged[primary] = partners.Count == 0 ? primary : Fold(primary, partners);
            }
        }

        return [.. runs.Where(merged.ContainsKey).Select(run => merged[run])];
    }

    private static bool Pairs(DeliveryRun a, DeliveryRun b) =>
        !string.Equals(a.Dashboard, b.Dashboard, StringComparison.OrdinalIgnoreCase)
        && a.StartedAt is { } first
        && b.StartedAt is { } second
        && (first - second).Duration() <= Window
        && (SameFolder(a, b) ? SessionsAgree(a, b) : ShareASession(a, b));

    private static bool SameFolder(DeliveryRun a, DeliveryRun b) =>
        string.Equals(a.Worktree, b.Worktree, StringComparison.OrdinalIgnoreCase);

    private static bool SessionsAgree(DeliveryRun a, DeliveryRun b) =>
        (a.SessionIds.Count == 0 && b.SessionIds.Count == 0) || ShareASession(a, b);

    private static bool ShareASession(DeliveryRun a, DeliveryRun b) =>
        a.SessionIds.Intersect(b.SessionIds, StringComparer.Ordinal).Any();

    private static TimeSpan Gap(DeliveryRun a, DeliveryRun b) =>
        ((a.StartedAt ?? a.UpdatedAt) - (b.StartedAt ?? b.UpdatedAt)).Duration();

    private static int Rank(string dashboard)
    {
        return ThePreferredSurfacesFileIsAMergedRunsRecord.Apply(0, dashboard, static (_, name) =>
        {
            var index = Array.FindIndex(Preference, preferred => string.Equals(preferred, name, StringComparison.OrdinalIgnoreCase));
            return index < 0 ? Preference.Length : index;
        });
    }

    private static DeliveryRun Fold(DeliveryRun primary, IReadOnlyList<DeliveryRun> others)
    {
        // The folder the caller named, where the pair disagree about it: the backlog
        // surface is handed the worktree by the flow, the dashboard server keys by its
        // own working directory, which is the main checkout whichever worktree ran.
        var folder = AMergedRunStaysInTheWorktreeTheFlowNamed.Apply(primary, others.Prepend(primary), static (kept, reports) =>
            reports.FirstOrDefault(run => string.Equals(run.Dashboard, NamedFolder, StringComparison.OrdinalIgnoreCase)) ?? kept);

        return primary with
        {
            Worktree = folder.Worktree,
            WorktreeName = folder.WorktreeName,
            ChangeKind = string.IsNullOrWhiteSpace(primary.ChangeKind)
                ? others.Select(other => other.ChangeKind).FirstOrDefault(kind => !string.IsNullOrWhiteSpace(kind))
                : primary.ChangeKind,
            References = References(primary, others),
            StartedAt = primary.StartedAt ?? others.Select(other => other.StartedAt).FirstOrDefault(start => start is not null),
            UpdatedAt = others.Select(other => other.UpdatedAt).Append(primary.UpdatedAt).Max(),
            Stages = primary.Stages.Count > 0 ? primary.Stages : First(others, other => other.Stages),
            TokenUsage = primary.TokenUsage ?? others.Select(other => other.TokenUsage).FirstOrDefault(usage => usage is not null),
            Context = primary.Context ?? others.Select(other => other.Context).FirstOrDefault(context => context is not null),
            InsightsByCategory = primary.InsightsByCategory.Count > 0 ? primary.InsightsByCategory : First(others, other => other.InsightsByCategory),
            InsightsByServer = primary.InsightsByServer.Count > 0 ? primary.InsightsByServer : First(others, other => other.InsightsByServer),
            SessionIds = [.. primary.SessionIds.Concat(others.SelectMany(other => other.SessionIds)).Distinct(StringComparer.Ordinal)],
            Trigger = primary.Trigger ?? others.Select(other => other.Trigger).FirstOrDefault(trigger => trigger is not null),
            Schedule = primary.Schedule ?? others.Select(other => other.Schedule).FirstOrDefault(schedule => schedule is not null),
            Repository = primary.Repository ?? others.Select(other => other.Repository).FirstOrDefault(repository => repository is not null),
            Verdicts = primary.Verdicts.Count > 0 ? primary.Verdicts : First(others, other => other.Verdicts),
            Quality = primary.Quality ?? others.Select(other => other.Quality).FirstOrDefault(quality => quality is not null),
            Approval = LatestApproval(primary, others),
            Surfaces = [primary.Dashboard, .. others.Select(other => other.Dashboard)],
            RunIds = [primary.Id, .. others.Select(other => other.Id)]
        };
    }

    /// <summary>The gate decision taken last, whichever file recorded it: a notification
    /// answer lands on the backlog surface's file only, while the dashboard's still holds
    /// what the flow set when the gate opened. The record's own wins a tie.</summary>
    private static DeliveryRunApproval? LatestApproval(DeliveryRun primary, IEnumerable<DeliveryRun> others)
    {
        var latest = primary.Approval;

        foreach (var approval in others.Select(other => other.Approval).OfType<DeliveryRunApproval>())
        {
            if (latest is null || (approval.DecidedAt ?? DateTimeOffset.MinValue) > (latest.DecidedAt ?? DateTimeOffset.MinValue))
            {
                latest = approval;
            }
        }

        return latest;
    }

    private static IReadOnlyList<T> First<T>(IEnumerable<DeliveryRun> others, Func<DeliveryRun, IReadOnlyList<T>> of) =>
        others.Select(of).FirstOrDefault(list => list.Count > 0) ?? [];

    /// <summary>The primary's references, then every one of the others' it did not
    /// already name — the same item once, whichever file recorded it.</summary>
    private static IReadOnlyList<DeliveryRunReference> References(DeliveryRun primary, IEnumerable<DeliveryRun> others)
    {
        var references = new List<DeliveryRunReference>(primary.References);
        var seen = new HashSet<string>(primary.References.Select(KeyOf), StringComparer.OrdinalIgnoreCase);

        foreach (var reference in others.SelectMany(other => other.References))
        {
            if (seen.Add(KeyOf(reference))) references.Add(reference);
        }

        return references;
    }

    private static string KeyOf(DeliveryRunReference reference) =>
        $"{reference.Kind}|{reference.Url ?? reference.Label}";
}
