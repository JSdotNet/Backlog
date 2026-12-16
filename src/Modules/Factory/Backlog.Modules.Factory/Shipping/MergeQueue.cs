using System.Globalization;
using Backlog.Modules.Factory.Abstractions;
using Backlog.Modules.Factory.Autonomy;
using Backlog.Modules.Factory.Sequencing;

namespace Backlog.Modules.Factory.Shipping;

/// <summary>
/// Backlog's merge queue (local ADR 0081 §7). No agent merges, at any level: at Dark, and at
/// Factory once the person switches auto-merge on (<see cref="AutonomyLevels.QueueMerges"/>), the
/// queue merges a watched run's pull request once <c>pr-merge-ready</c> scored its head ready, that
/// head is the one the stand-in and every merge check cleared, its checks are green and nothing
/// blocks it — one at a time per target branch, at most the repository's merges a day, through
/// Repositories' merge command and so the repository's own merge method.
/// <para>
/// After each merge it watches the target branch's checks for <see cref="WatchFor"/>. When they
/// turn red it opens a pull request reverting that merge, merges it once its own checks pass, and
/// pauses the repository: nothing merges there and no run starts until the target reads green
/// again. The spot-check share of its merges is set aside for the person as a question with
/// Looks right and Revert. A repository its runs paused for failures in a row merges nothing
/// either, until the person resumes it.
/// </para>
/// </summary>
public sealed class MergeQueue(
    ISequencerRunStore runs,
    IShipWatchStore watches,
    IFactoryAutonomy autonomy,
    IShipPullRequests pullRequests,
    IMergeQueueStore store,
    IMergeQueueActs acts,
    IMergeQueueNotices notices,
    TimeProvider? clock = null,
    Func<double>? draw = null)
{
    /// <summary>How long the target branch is watched after a merge.</summary>
    public static readonly TimeSpan WatchFor = TimeSpan.FromHours(2);

    /// <summary>How long a refused merge waits before the queue tries it again.</summary>
    public static readonly TimeSpan RetryAfter = TimeSpan.FromMinutes(30);

    /// <summary>The spot-check answers, as a merge keeps them.</summary>
    public const string LooksRight = "looks-right";

    /// <inheritdoc cref="LooksRight"/>
    public const string Revert = "revert";

    /// <summary>Raised with what failed — a run id, or a repository and number — when one step
    /// of a look failed; the look goes on with the next.</summary>
    public event Action<string, Exception>? Failed;

    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private readonly Func<double> _draw = draw ?? Random.Shared.NextDouble;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Dictionary<string, DateTimeOffset> _refused = new(StringComparer.Ordinal);

    /// <summary>
    /// One look: follows every merge still open — its target's checks, its revert, its
    /// spot-check — lifts a pause whose target reads green again, then merges what is ready.
    /// </summary>
    public async Task TickAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            foreach (var merge in store.List().Where(merge => merge.IsOpen))
            {
                cancellationToken.ThrowIfCancellationRequested();
                await TryAsync($"{merge.Repository}#{merge.PullRequest}", () => FollowAsync(merge, cancellationToken)).ConfigureAwait(false);
            }

            foreach (var pause in store.Pauses())
            {
                cancellationToken.ThrowIfCancellationRequested();
                await TryAsync(pause.Repository, () => LiftAsync(pause, cancellationToken)).ConfigureAwait(false);
            }

            var merges = store.List().ToList();
            foreach (var run in runs.List().OrderBy(run => run.StartedAt))
            {
                cancellationToken.ThrowIfCancellationRequested();
                await TryAsync(run.RunId, () => MergeAsync(run, merges, cancellationToken)).ConfigureAwait(false);
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task TryAsync(string what, Func<Task> step)
    {
        try
        {
            await step().ConfigureAwait(false);
        }
        catch (Exception failed) when (failed is not OperationCanceledException)
        {
            Failed?.Invoke(what, failed);
        }
    }

    /// <summary>Merges the run's pull request when it is ready and every limit allows it, and
    /// adds the merge to <paramref name="merges"/>.</summary>
    private async Task MergeAsync(SequencerRun run, List<QueuedMerge> merges, CancellationToken cancellationToken)
    {
        if (watches.Find(run.RunId) is not { IsWatching: true, Pending: null } watch) return;

        // The level is read at each look, so lowering it stops the next merge; auto-merge, the
        // merges a day and the spot check are the run's pinned file's.
        var policy = run.WithPinnedPolicy(autonomy.Get(run.RepositoryAlias));
        if (!AutonomyLevels.QueueMerges(EffectiveLevel(run), policy.AutoMerge)) return;
        if (store.Find(run.Repository) is not null) return;
        if (merges.Any(merge => merge.RunId == run.RunId)) return;
        if ((run.TargetBranch ?? run.DefaultBranch) is not { Length: > 0 } target) return;

        var now = _clock.GetUtcNow();

        // One at a time per target branch: the next merge waits until the last one's checks on
        // the target read green, or its watch ended.
        if (merges.Any(merge => !merge.WatchEnded && merge.TargetGreenAt is null && SameTarget(merge, run.Repository, target))) return;

        var limit = policy.Limits.MergesPerDay;
        var today = Day(now);
        if (merges.Count(merge => SameRepository(merge.Repository, run.Repository) && Day(merge.MergedAt) == today) >= limit) return;

        if (_refused.TryGetValue(run.RunId, out var refusedAt) && now - refusedAt < RetryAfter) return;

        var pull = await pullRequests.ReadAsync(watch.Repository, watch.PullRequest, cancellationToken).ConfigureAwait(false);
        if (pull is not { IsOpen: true, ChecksGreen: true, Behind: false, Conflicts: false, Head: { } head }) return;
        if (!ShipHeads.Same(watch.ClearedHead, head) || !watch.MergeReadyOn(head)) return;

        // Only onto a green target: a red one would blame this merge for what was already broken.
        if (await acts.ReadTargetAsync(watch.Repository, target, cancellationToken).ConfigureAwait(false) != TargetChecks.Green) return;

        if (await acts.MergeAsync(watch.Repository, watch.PullRequest, head, cancellationToken).ConfigureAwait(false) is { } refusal)
        {
            _refused[run.RunId] = now;
            Failed?.Invoke(run.RunId, new InvalidOperationException(refusal));
            return;
        }

        _refused.Remove(run.RunId);

        var share = policy.Switches.SpotCheckShare;
        var merge = new QueuedMerge
        {
            RunId = run.RunId,
            Repository = watch.Repository,
            EntryId = run.EntryId,
            PullRequest = watch.PullRequest,
            Url = pull.Url,
            Target = target,
            Head = head,
            MergedAt = now,
            WatchUntil = now + WatchFor,
            SpotCheck = share > 0 && _draw() * 100 < share,
        };

        merges.Add(merge);
        store.Save(merge);

        if (merge.SpotCheck)
        {
            merge.SpotCheckHandle = await notices.SpotCheckAsync(NoticeOf(merge), cancellationToken).ConfigureAwait(false);
            store.Save(merge);
        }
    }

    /// <summary>One merge's next step: its target watched, its spot-check read, its revert
    /// merged once green.</summary>
    private async Task FollowAsync(QueuedMerge merge, CancellationToken cancellationToken)
    {
        var now = _clock.GetUtcNow();

        // Past its two hours — the desktop may have been closed through them — the watch ends
        // without a read, so a red that came later is never blamed on this merge.
        if (!merge.WatchEnded && now >= merge.WatchUntil) merge.WatchEnded = true;

        if (!merge.WatchEnded)
        {
            var checks = await acts.ReadTargetAsync(merge.Repository, merge.Target, cancellationToken).ConfigureAwait(false);

            // A red target is blamed on the newest merge into it still watched; an older one in
            // its window is left standing.
            if (checks == TargetChecks.Red && IsNewestOnTarget(merge))
            {
                merge.TargetRedAt = now;
                merge.WatchEnded = true;
                var reason = $"The checks on {merge.Target} turned red within {WatchFor.TotalHours.ToString(CultureInfo.InvariantCulture)} hours of merging {merge.Repository}#{merge.PullRequest}.";
                // Landed on a failures pause, the red target's pause goes beneath it, so the
                // person's Resume still comes first (local ADR 0081 §7).
                store.Pause(new RepositoryPause(merge.Repository, merge.Target, merge.PullRequest, reason, now));
                var held = store.Find(merge.Repository)?.Cause ?? PauseCause.TargetRed;
                if (merge.RevertReason is null) await RevertAsync(merge, reason, cancellationToken).ConfigureAwait(false);
                store.Save(merge);

                if (merge.SpotCheckHandle is { } handle && merge.SpotCheckAnswer is null)
                {
                    merge.SpotCheckAnswer = Revert;
                    await notices.CloseSpotCheckAsync(handle, "The merge turned its target red and was reverted.", cancellationToken).ConfigureAwait(false);
                }

                store.Save(merge);
                await notices.PausedAsync(NoticeOf(merge), Told(merge, reason), held, cancellationToken).ConfigureAwait(false);
                return;
            }

            if (checks == TargetChecks.Green) merge.TargetGreenAt ??= now;
        }

        if (merge.SpotCheckHandle is { } asked && merge.SpotCheckAnswer is null)
        {
            switch (await notices.ReadSpotCheckAsync(asked, cancellationToken).ConfigureAwait(false))
            {
                case SpotCheckAnswer.LooksRight:
                    merge.SpotCheckAnswer = LooksRight;
                    break;
                case SpotCheckAnswer.Revert:
                    merge.SpotCheckAnswer = Revert;
                    if (merge.RevertReason is null) await RevertAsync(merge, "The person asked to revert it at the spot-check.", cancellationToken).ConfigureAwait(false);
                    break;
            }
        }

        if (merge.RevertPullRequest is { } revert && merge.RevertEnded is null && merge.RevertRefused is null)
        {
            await MergeRevertAsync(merge, revert, cancellationToken).ConfigureAwait(false);
        }

        store.Save(merge);
    }

    private async Task RevertAsync(QueuedMerge merge, string reason, CancellationToken cancellationToken)
    {
        merge.RevertReason = reason;
        var (number, refusal) = await acts.OpenRevertAsync(merge.Repository, merge.PullRequest, cancellationToken).ConfigureAwait(false);
        merge.RevertPullRequest = number;
        merge.RevertRefused = number is null ? refusal ?? "GitHub opened no revert." : null;
    }

    /// <summary>Merges the revert once its own checks pass; a refused merge is left to the
    /// person, never tried again.</summary>
    private async Task MergeRevertAsync(QueuedMerge merge, int revert, CancellationToken cancellationToken)
    {
        var pull = await pullRequests.ReadAsync(merge.Repository, revert, cancellationToken).ConfigureAwait(false);
        if (pull is null) return;

        if (!pull.IsOpen)
        {
            merge.RevertEnded = pull.IsMerged ? "merged" : "closed";
            return;
        }

        if (!pull.ChecksGreen || pull.Conflicts) return;

        if (await acts.MergeAsync(merge.Repository, revert, pull.Head ?? string.Empty, cancellationToken).ConfigureAwait(false) is { } refusal)
        {
            merge.RevertRefused = refusal;
            return;
        }

        merge.RevertEnded = "merged";
    }

    /// <summary>Lifts a red target's pause once the target branch reads green again. A pause for
    /// failures in a row is the person's to lift, never the queue's.</summary>
    private async Task LiftAsync(RepositoryPause pause, CancellationToken cancellationToken)
    {
        if (pause.Cause != PauseCause.TargetRed) return;
        if (await acts.ReadTargetAsync(pause.Repository, pause.Target, cancellationToken).ConfigureAwait(false) != TargetChecks.Green) return;

        // Lifted only while it is still a red target's: a failures pause that landed on it since
        // keeps it beneath, and the person's Resume is what lifts that one.
        if (store.Resume(pause.Repository, PauseCause.TargetRed, _clock.GetUtcNow()) is not { } lifted) return;
        await notices.ResumedAsync(lifted, cancellationToken).ConfigureAwait(false);
    }

    private bool IsNewestOnTarget(QueuedMerge merge) =>
        !store.List().Any(other => other.RunId != merge.RunId
            && !other.WatchEnded
            && other.MergedAt > merge.MergedAt
            && SameTarget(other, merge.Repository, merge.Target));

    private static string Told(QueuedMerge merge, string reason) =>
        merge.RevertPullRequest is { } revert
            ? $"{reason} Backlog opened #{revert.ToString(CultureInfo.InvariantCulture)} to revert it and merges it once its checks pass."
            : $"{reason} Backlog could not open a revert ({merge.RevertRefused}); revert it by hand.";

    private static MergeNotice NoticeOf(QueuedMerge merge) =>
        new(merge.Repository, merge.PullRequest, merge.Url, merge.Target, merge.RunId);

    private AutonomyLevel EffectiveLevel(SequencerRun run)
    {
        var pinned = AutonomyLevels.Parse(run.Level) ?? AutonomyLevels.DefaultCeiling;
        var now = autonomy.Get(run.RepositoryAlias).Level;
        return now < pinned ? now : pinned;
    }

    /// <summary>The calendar day <paramref name="at"/> falls on where this desktop is.</summary>
    private DateTime Day(DateTimeOffset at) => TimeZoneInfo.ConvertTime(at, _clock.LocalTimeZone).Date;

    private static bool SameRepository(string a, string b) => string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);

    private static bool SameTarget(QueuedMerge merge, string repository, string target) =>
        SameRepository(merge.Repository, repository) && string.Equals(merge.Target, target, StringComparison.Ordinal);
}
