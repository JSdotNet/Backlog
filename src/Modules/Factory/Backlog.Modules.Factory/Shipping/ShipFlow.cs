using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Backlog.Modules.Factory.Abstractions;
using Backlog.Modules.Factory.Autonomy;
using Backlog.Modules.Factory.Sequencing;

namespace Backlog.Modules.Factory.Shipping;

/// <summary>
/// The ship flow (local ADR 0081 §6): for a run at Dark that opened its pull request ready for
/// review, it watches that pull request for at most seven days, from the state Repositories
/// already reads, and queues one session request per event — failing checks, a branch behind
/// or in conflict, a comment from someone the repository trusts — with a fixed brief naming the
/// block, the repository, the number and the head commit. A push moves the head, so the change
/// goes through the reviewer and every merge check again before it may merge. When a limit is
/// spent — three rounds on checks, three on comments, three on branch updates, seven days in all
/// — or a block cannot go on, the flow stops and a notice asks the person.
/// <para>
/// At Factory with auto-merge on (§7) the watch runs too, because the merge queue merges only a
/// head it cleared and scored, but it only clears and scores: an event or a push queues no
/// session — Dark is Factory plus the ship flow — and stops the watch with a notice, so the
/// person takes the pull request.
/// </para>
/// <para>
/// It never merges: what it leaves for the merge queue is <see cref="ShipWatch.ClearedHead"/>, the
/// head the reviewer and every merge check passed, once <c>pr-merge-ready</c> scored it ready —
/// the <see cref="ShipEvents.Ready"/> event asks for that score when nothing else blocks.
/// </para>
/// </summary>
public sealed partial class ShipFlow(
    ISequencerRunStore runs,
    IShipWatchStore watches,
    IFactoryAutonomy autonomy,
    IRunRecords records,
    IRunWorkspace workspace,
    IStandInReviewer reviewer,
    IShipPullRequests pullRequests,
    IShipSessionQueue queue,
    IShipNotices notices,
    TimeProvider? clock = null,
    IRepositoryPauses? pauses = null)
{
    /// <summary>How long a queued event may go unanswered before the flow looks again: a session
    /// that never reported spent its round all the same.</summary>
    public static readonly TimeSpan PendingFor = TimeSpan.FromHours(6);

    /// <summary>How long checks a block re-ran or left running get before a failure counts
    /// again: longer than the pull request state Backlog keeps, so a read from before the re-run
    /// cannot queue it.</summary>
    public static readonly TimeSpan ChecksSettleFor = TimeSpan.FromMinutes(10);

    /// <summary>Raised with the run id when one run's look failed; the look goes on with the
    /// next run.</summary>
    public event Action<string, Exception>? Failed;

    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private readonly SemaphoreSlim _gate = new(1, 1);

    /// <summary>
    /// One look over every sequenced run: starts a watch on a run whose pull request is open for
    /// review where the merge queue merges — at Dark, or at Factory with auto-merge on — and
    /// takes each watch one step: an event queued, a limit spent, a push sent back through the
    /// reviewer, a stop at Factory, or the pull request ended. A run that fails to read is left
    /// for the next look.
    /// </summary>
    public async Task TickAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            foreach (var run in runs.List())
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    await WatchAsync(run, cancellationToken).ConfigureAwait(false);
                }
                catch (Exception failed) when (failed is not OperationCanceledException)
                {
                    // One run's failure — an unreadable configuration, a store or git error —
                    // leaves that run for the next look and never stops the others.
                    Failed?.Invoke(run.RunId, failed);
                }
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// <c>next_step</c> addressed by a ship brief: the step the event queued for that head, with
    /// the rounds the block may still make — or <c>{ stale }</c> when no event waits on that
    /// head, on which the block stops with no change.
    /// </summary>
    public async Task<JsonObject> NextStepAsync(string repository, int pullRequest, string head, CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var (watch, run) = RequireWatch(repository, pullRequest);

            if (watch.Pending is not { } pending)
            {
                return Stale(watch, head, "No ship event waits on this pull request.");
            }

            if (!ShipHeads.Same(pending.Head, head))
            {
                return Stale(watch, head, $"The event waits on head {pending.Head}, not {head}: a newer event carries the newer head.");
            }

            var limits = Limits(run);
            var spent = watch.Rounds.GetValueOrDefault(pending.Event);

            return new JsonObject
            {
                ["step"] = pending.Block,
                ["ship"] = true,
                ["event"] = pending.Event,
                ["repository"] = watch.Repository,
                ["pullRequest"] = watch.PullRequest,
                ["head"] = pending.Head,
                ["budgetLeft"] = Math.Max(1, limits.Budget(pending.Event) - spent + 1),
                ["runId"] = watch.RunId,
            };
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// <c>complete_step</c> addressed by a ship brief: records the block's outcome, answers the
    /// event, and stops the flow on <c>spent</c>, <c>needs-person</c> or <c>blocked</c> with a
    /// notice. Review activity until now counts as answered, so the block's own replies raise no
    /// event. A new head the block pushed is read on the next look and goes through the reviewer
    /// and every merge check again.
    /// </summary>
    /// <exception cref="SequencerRefusal">No watch, a stale head or step, or an outcome the block
    /// does not report.</exception>
    public async Task<JsonObject> CompleteStepAsync(
        string repository,
        int pullRequest,
        string head,
        string step,
        string outcome,
        string? output,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(step);
        ArgumentException.ThrowIfNullOrWhiteSpace(outcome);

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var (watch, _) = RequireWatch(repository, pullRequest);

            if (watch.Pending is not { } pending || !ShipHeads.Same(pending.Head, head) || !string.Equals(Block(step), pending.Block, StringComparison.Ordinal))
            {
                throw new SequencerRefusal(
                    "sequencer.ship_stale",
                    $"No {Block(step)} event waits on {watch.Repository}#{watch.PullRequest} at {head}: call next_step with the brief.");
            }

            if (outcome != SequencerSteps.Blocked && !ShipEvents.Outcomes[pending.Block].Contains(outcome, StringComparer.Ordinal))
            {
                throw new SequencerRefusal(
                    "sequencer.unknown_outcome",
                    $"'{outcome}' is not an outcome of {pending.Block}: {string.Join(", ", ShipEvents.Outcomes[pending.Block])} or blocked.");
            }

            var now = _clock.GetUtcNow();
            watch.Steps.Add(new ShipStep(pending.Event, pending.Block, pending.Head, outcome, output, now));
            watch.Pending = null;

            // Only the comments block answers comments: one a trusted reviewer wrote while
            // another block ran still raises its event on the next look.
            if (pending.Event == ShipEvents.Comments) watch.CommentsSeenUntil = now;

            // Checks re-run or still running settle before they count again; any other outcome
            // answers the event on this head.
            if (outcome is "rerun" or "waiting") watch.ChecksSettleAt = now + ChecksSettleFor;
            else watch.Handled.Add(HandledKey(pending.Event, pending.Head));

            if (ShipEvents.Stopping.Contains(outcome))
            {
                await StopAsync(watch, outcome switch
                {
                    "spent" => $"{pending.Block} spent its rounds on {watch.Repository}#{watch.PullRequest} with work left.",
                    "needs-person" => $"{pending.Block} found work no block may do on {watch.Repository}#{watch.PullRequest}.",
                    _ => $"{pending.Block} could not go on with {watch.Repository}#{watch.PullRequest}.",
                } + (string.IsNullOrWhiteSpace(output) ? string.Empty : " See the session's output."), now, cancellationToken).ConfigureAwait(false);
            }
            else
            {
                watches.Save(watch);
            }

            return new JsonObject
            {
                ["recorded"] = true,
                ["step"] = pending.Block,
                ["outcome"] = outcome,
                ["stopped"] = watch.Stopped,
                ["watching"] = watch.IsWatching,
            };
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task WatchAsync(SequencerRun run, CancellationToken cancellationToken)
    {
        var now = _clock.GetUtcNow();
        var watch = watches.Find(run.RunId);

        if (watch is { IsWatching: false }) return;

        // The watch runs wherever the merge queue merges, since the queue merges only a head
        // the watch cleared and scored (local ADR 0081 §7). Elsewhere the run ends at ready for
        // review and merging is the person's; a level lowered since stops a watch already
        // running without a notice — the person set it. Auto-merge is the run's pinned file's:
        // an edit merged since reaches the next run.
        var level = EffectiveLevel(run);
        if (!AutonomyLevels.QueueMerges(level, run.WithPinnedPolicy(autonomy.Get(run.RepositoryAlias)).AutoMerge))
        {
            if (watch is not null)
            {
                watch.Stopped = "The repository is no longer at Dark, nor at Factory with auto-merge on, so merging is the person's.";
                watch.StoppedAt = now;
                watches.Save(watch);
            }

            return;
        }

        // Dark is Factory plus the ship flow: only there do events and pushes queue a session
        // that fixes them. At Factory the watch only clears and scores.
        var fixes = level == AutonomyLevel.Dark;

        if (watch is null)
        {
            if (!run.PhaseOutcomes.TryGetValue("phase-create-pr", out var opened) || opened != "opened") return;
            if (await PullRequestOfAsync(run, cancellationToken).ConfigureAwait(false) is not { } number) return;

            watch = new ShipWatch
            {
                RunId = run.RunId,
                Repository = run.Repository,
                EntryId = run.EntryId,
                PullRequest = number,
                StartedAt = now,
                CommentsSeenUntil = now,
            };
        }

        var limits = Limits(run);
        var pull = await pullRequests.ReadAsync(watch.Repository, watch.PullRequest, cancellationToken).ConfigureAwait(false);

        // A pull request that merged or closed ends the watch, past its days or not.
        if (pull is { IsOpen: false })
        {
            watch.Url = pull.Url;
            watch.Ended = pull.IsMerged ? "merged" : "closed";
            watch.Pending = null;
            watches.Save(watch);
            return;
        }

        if (now - watch.StartedAt > TimeSpan.FromDays(limits.WatchDays))
        {
            await StopAsync(watch, $"The {limits.WatchDays.ToString(CultureInfo.InvariantCulture)} days the ship flow watches {watch.Repository}#{watch.PullRequest} are spent.", now, cancellationToken).ConfigureAwait(false);
            return;
        }

        if (pull is null)
        {
            watches.Save(watch);
            return;
        }

        watch.Url = pull.Url;

        if (string.IsNullOrWhiteSpace(pull.Head))
        {
            watches.Save(watch);
            return;
        }

        // The head the run validated is cleared: it passed Personal Validation and every merge
        // check to reach ready for review. Any head after it is a push.
        if (watch.Head is null) watch.ClearedHead ??= pull.Head;
        watch.Head = pull.Head;

        if (watch.Pending is { } pending)
        {
            // A push answers the event; a session that never reported spent its round.
            if (ShipHeads.Same(pending.Head, pull.Head) && now - pending.QueuedAt < PendingFor)
            {
                watches.Save(watch);
                return;
            }

            watch.Pending = null;
        }

        // At Factory a push is nobody's to review again: the person takes the pull request.
        if (!fixes && !ShipHeads.Same(watch.ClearedHead, pull.Head))
        {
            await StopAsync(watch, $"A push moved {watch.Repository}#{watch.PullRequest} past the head the stand-in cleared. {AtFactory}", now, cancellationToken).ConfigureAwait(false);
            return;
        }

        if (await EventAsync(watch, pull, cancellationToken).ConfigureAwait(false) is { } found)
        {
            if (!fixes)
            {
                await StopAsync(watch, $"{Happened(found.Event)} on {watch.Repository}#{watch.PullRequest}. {AtFactory}", now, cancellationToken).ConfigureAwait(false);
                return;
            }

            await QueueAsync(run, watch, limits, found.Event, pull.Head, found.CommentAt, now, cancellationToken).ConfigureAwait(false);
            return;
        }

        if (pull.ChecksGreen && !ShipHeads.Same(watch.ClearedHead, pull.Head))
        {
            await ReviewAgainAsync(run, watch, pull.Head, now, cancellationToken).ConfigureAwait(false);
            return;
        }

        // Nothing blocks a cleared head with green checks: pr-merge-ready scores it, once per
        // head, and the merge queue merges what it scored ready (local ADR 0081 §7). A repository
        // the queue paused merges nothing, so nothing is scored there until it resumes.
        if (pull.ChecksGreen
            && pauses?.Find(watch.Repository) is null
            && !watch.MergeReadyOn(pull.Head)
            && !watch.Handled.Contains(HandledKey(ShipEvents.Ready, pull.Head))
            && !(watch.ChecksSettleAt > now))
        {
            await QueueAsync(run, watch, limits, ShipEvents.Ready, pull.Head, null, now, cancellationToken).ConfigureAwait(false);
            return;
        }

        watches.Save(watch);
    }

    /// <summary>The event that blocks the pull request now, first one first: a branch behind or
    /// in conflict before failing checks — a stale base fails checks that integration clears —
    /// then a trusted comment. An event already handled on this head is not raised again.</summary>
    private async Task<(string Event, DateTimeOffset? CommentAt)?> EventAsync(ShipWatch watch, ShipPullRequest pull, CancellationToken cancellationToken)
    {
        if ((pull.Conflicts || pull.Behind) && !watch.Handled.Contains(HandledKey(ShipEvents.Branch, pull.Head!))) return (ShipEvents.Branch, null);
        if (pull.ChecksFailing
            && !watch.Handled.Contains(HandledKey(ShipEvents.Checks, pull.Head!))
            && !(watch.ChecksSettleAt > _clock.GetUtcNow()))
        {
            return (ShipEvents.Checks, null);
        }

        var comment = await pullRequests.LatestTrustedCommentAsync(watch.Repository, watch.PullRequest, watch.CommentsSeenUntil, cancellationToken).ConfigureAwait(false);
        return comment is { } at ? (ShipEvents.Comments, at) : null;
    }

    private async Task QueueAsync(
        SequencerRun run,
        ShipWatch watch,
        ShipLimits limits,
        string @event,
        string head,
        DateTimeOffset? commentAt,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var budget = limits.Budget(@event);

        if (watch.Rounds.GetValueOrDefault(@event) >= budget)
        {
            await StopAsync(watch, $"The {budget.ToString(CultureInfo.InvariantCulture)} rounds on {ShipEvents.Label(@event)} for {watch.Repository}#{watch.PullRequest} are spent.", now, cancellationToken).ConfigureAwait(false);
            return;
        }

        if (run.EntryId is not { } entryId)
        {
            await StopAsync(watch, $"The run behind {watch.Repository}#{watch.PullRequest} names no entry, so Backlog cannot queue a ship session for it.", now, cancellationToken).ConfigureAwait(false);
            return;
        }

        var block = ShipEvents.Blocks[@event];
        var refusal = await queue.QueueAsync(new ShipRequest(watch.Repository, entryId, block, watch.PullRequest, head), cancellationToken).ConfigureAwait(false);

        if (refusal is not null)
        {
            await StopAsync(watch, refusal, now, cancellationToken).ConfigureAwait(false);
            return;
        }

        watch.Rounds[@event] = watch.Rounds.GetValueOrDefault(@event) + 1;
        watch.Pending = new ShipPending(@event, block, head, now);
        if (commentAt is { } at) watch.CommentsSeenUntil = at;
        watches.Save(watch);
    }

    /// <summary>A push: the reviewer and every merge check again, on the new head. Approved, the
    /// head is cleared for the merge queue; a switch sends it to the person, and a reviewer who
    /// does not approve stops the flow — both with a notice. With no reviewer yet it waits.</summary>
    private async Task ReviewAgainAsync(SequencerRun run, ShipWatch watch, string head, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var configuration = LaneWalker.Parse(run.Configuration);
        var record = run.WithPinnedPolicy(autonomy.Get(run.RepositoryAlias));
        var changed = await workspace.ReadChangedPathsAsync(run.Worktree, run.TargetBranch, cancellationToken).ConfigureAwait(false);
        var flow = LaneWalker.Flow(configuration, run);

        var verdict = StandIn.Evaluate(flow, record, changed, run.PhaseOutcomes, review: null);

        if (verdict.Outcome == StandInOutcome.Wait && changed is not null)
        {
            var review = await reviewer.ReviewAsync(
                new StandInRequest(run.Repository, run.Worktree, run.RunId, run.EntryId, run.TargetBranch, changed),
                cancellationToken).ConfigureAwait(false);
            verdict = StandIn.Evaluate(flow, record, changed, run.PhaseOutcomes, review);
        }

        switch (verdict.Outcome)
        {
            case StandInOutcome.Approve:
                watch.ClearedHead = head;
                watches.Save(watch);
                break;
            case StandInOutcome.ToPerson:
                await StopAsync(watch, $"A push to {watch.Repository}#{watch.PullRequest} now comes to the person: {verdict.Reason}", now, cancellationToken).ConfigureAwait(false);
                break;
            case StandInOutcome.Revise:
                await StopAsync(watch, $"After a push to {watch.Repository}#{watch.PullRequest} the merge checks did not pass: {verdict.Reason}", now, cancellationToken).ConfigureAwait(false);
                break;
            default:
                watches.Save(watch);
                break;
        }
    }

    private async Task StopAsync(ShipWatch watch, string reason, DateTimeOffset now, CancellationToken cancellationToken)
    {
        watch.Stopped = reason;
        watch.StoppedAt = now;
        watch.Pending = null;
        watches.Save(watch);

        await notices.StoppedAsync(
            new ShipStop(watch.RunId, watch.Repository, watch.PullRequest, watch.Url, watch.EntryId, reason),
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The pull request Create Pull Request recorded in the run's own repository.</summary>
    private async Task<int?> PullRequestOfAsync(SequencerRun run, CancellationToken cancellationToken)
    {
        var record = await records.ReadAsync(run.Worktree, run.RunId, cancellationToken).ConfigureAwait(false);

        foreach (var url in record?.LinkUrls ?? [])
        {
            var match = PullRequestAddress().Match(url.Trim());
            if (!match.Success) continue;
            if (!string.Equals(match.Groups["repository"].Value, run.Repository, StringComparison.OrdinalIgnoreCase)) continue;
            if (int.TryParse(match.Groups["number"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number > 0) return number;
        }

        return null;
    }

    private AutonomyLevel EffectiveLevel(SequencerRun run)
    {
        var pinned = AutonomyLevels.Parse(run.Level) ?? AutonomyLevels.DefaultCeiling;
        var now = autonomy.Get(run.RepositoryAlias).Level;
        return now < pinned ? now : pinned;
    }

    private static ShipLimits Limits(SequencerRun run) =>
        ShipLimits.From(LaneWalker.Parse(run.Configuration)["ship"] as JsonObject);

    private (ShipWatch Watch, SequencerRun Run) RequireWatch(string repository, int pullRequest)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(repository);

        var watch = watches.List()
            .Where(candidate => candidate.PullRequest == pullRequest
                && string.Equals(candidate.Repository, repository.Trim(), StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(candidate => candidate.IsWatching)
            .ThenByDescending(candidate => candidate.StartedAt)
            .FirstOrDefault()
            ?? throw new SequencerRefusal("sequencer.no_ship", $"Backlog watches no pull request {repository}#{pullRequest}.");

        if (!watch.IsWatching)
        {
            throw new SequencerRefusal("sequencer.ship_stopped", $"The ship flow on {repository}#{pullRequest} has ended: {watch.Stopped ?? watch.Ended}.");
        }

        var run = runs.Find(watch.RunId)
            ?? throw new SequencerRefusal("sequencer.unknown_run", $"Backlog sequences no run '{watch.RunId}' any more.");

        return (watch, run);
    }

    private static JsonObject Stale(ShipWatch watch, string head, string reason) => new()
    {
        ["stale"] = true,
        ["ship"] = true,
        ["repository"] = watch.Repository,
        ["pullRequest"] = watch.PullRequest,
        ["head"] = head,
        ["reason"] = reason,
    };

    /// <summary>A block named with or without its plugin.</summary>
    private static string Block(string step)
    {
        var colon = step.LastIndexOf(':');
        return (colon >= 0 ? step[(colon + 1)..] : step).Trim();
    }

    /// <summary>What a stop at Factory tells the person: the queue merges there, but nothing
    /// fixes a pull request — that is Dark's ship flow.</summary>
    private const string AtFactory = "At Factory the ship flow fixes nothing, so the pull request comes to the person.";

    /// <summary>An event, as the person reads what happened.</summary>
    private static string Happened(string @event) => @event switch
    {
        ShipEvents.Checks => "A check failed",
        ShipEvents.Branch => "The branch fell behind its base or conflicts with it",
        ShipEvents.Comments => "Someone the repository trusts commented",
        _ => $"A {ShipEvents.Label(@event)} event came",
    };

    private static string HandledKey(string @event, string head) => $"{@event}@{head.ToLowerInvariant()}";

    [GeneratedRegex(@"^https?://(?:www\.)?github\.com/(?<repository>[\w.-]+/[\w.-]+)/pull/(?<number>\d{1,9})(?:[/?#].*)?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PullRequestAddress();
}
