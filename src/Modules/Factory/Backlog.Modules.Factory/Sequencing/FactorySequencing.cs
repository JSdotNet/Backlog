using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json.Nodes;
using Backlog.Modules.Factory.Contracts;
using Backlog.Modules.Factory.Autonomy;
using Backlog.Modules.Factory.Checking;
using Backlog.Modules.Factory.Shipping;

namespace Backlog.Modules.Factory.Sequencing;

/// <summary>How long <c>wait_gate</c> holds one call, and how often it looks again.</summary>
/// <param name="MaxWait">At most this long per call; 50 seconds, as the session-request wait
/// route holds (local ADR 0094 §25).</param>
/// <param name="Poll">How often the answers are read again while waiting.</param>
/// <param name="ReviewEvery">How often the stand-in reviewer is asked again while its answer
/// leaves the gate waiting — the draft's checks still running.</param>
public sealed record SequencerWaitOptions(TimeSpan MaxWait, TimeSpan Poll, TimeSpan ReviewEvery)
{
    /// <summary>50 seconds, read again every second, the reviewer asked again each minute.</summary>
    public static SequencerWaitOptions Default { get; } = new(TimeSpan.FromSeconds(50), TimeSpan.FromSeconds(1), TimeSpan.FromMinutes(1));
}

/// <summary>
/// Backlog's answer to devbook's <c>delivery.sequencer@1</c>: it answers each repository's
/// configuration, pins what a run starts with, takes every edge, and holds every gate. The MCP
/// tools are a thin door onto it. Nothing here writes an autonomy level: a run's level can only
/// fall.
/// </summary>
/// <remarks>
/// Rule: local ADR 0094 §2, §25, §26 and §27 for the gates, the resumes and the limits; local ADR 0094 §17
/// for the project manager's hold on a decision gate.
/// </remarks>
public sealed class FactorySequencing(
    IFactoryConfigurations configurations,
    IFactoryAutonomy autonomy,
    ISequencerRunStore runs,
    IRunWorkspace workspace,
    IRunRecords records,
    IEntryStatusMover entries,
    IStandInReviewer reviewer,
    TimeProvider? clock = null,
    SequencerWaitOptions? wait = null,
    IGateFacts? gateFacts = null,
    IGateNotices? notices = null,
    IRunResumer? resumer = null,
    IRepositoryPauses? pauses = null,
    IOpenPullRequestCount? openPullRequests = null,
    IMergeQueueNotices? pauseNotices = null,
    IProjectManagerGates? projectManagers = null,
    IFactoryConfigurationFiles? files = null,
    IAgentSpendLimits? spend = null)
{
    private readonly IGateFacts _facts = gateFacts ?? new UnreadableGateFacts();
    private readonly IGateNotices _notices = notices ?? new SilentGateNotices();
    private readonly IRunResumer _resumer = resumer ?? new NoRunResumer();
    private readonly IOpenPullRequestCount _openPullRequests = openPullRequests ?? new UnreadableOpenPullRequestCount();
    private readonly IMergeQueueNotices _pauseNotices = pauseNotices ?? new NoMergeQueueNotices();
    private readonly IProjectManagerGates _projectManagers = projectManagers ?? new NoProjectManagerGates();
    private readonly IAgentSpendLimits _spend = spend ?? new UnreadableAgentSpendLimits();

    /// <summary>The stage a block reports under, by its phase id, as the flows name them.</summary>
    private static readonly Dictionary<string, string> StageNames = new(StringComparer.Ordinal)
    {
        ["phase-update-base"] = "Update Base",
        ["phase-scope"] = "Scope",
        ["phase-plan"] = "Plan",
        ["phase-structure"] = "Structure",
        ["phase-reproduce"] = "Reproduce",
        ["phase-implement"] = "Implement",
        ["phase-review"] = "Review",
        ["phase-build-test"] = "Build & Test",
        ["phase-verify"] = "Verify",
        ["phase-spec-check"] = "Spec Check",
        ["phase-drafting"] = "Drafting",
        ["phase-check-review"] = "Check Review",
        ["ready"] = "Ready",
        ["phase-ready"] = "Ready",
        ["phase-create-pr"] = "Create Pull Request",
        ["phase-report-back"] = "Report Back",
        ["phase-summary"] = "Summary",
    };

    /// <summary>The Personal Validation question's choices (Sessions' notification subjects),
    /// as the run's record keeps them.</summary>
    private const string ApprovedChoice = "approve";
    private const string ApprovedFollowUpChoice = "approve-follow-up";
    private const string RevisedChoice = "revise";
    private const string RejectedChoice = "reject";

    /// <summary>The last stand-in review per gate arrival, so a wait that polls every second
    /// asks the reviewer at most once per <see cref="SequencerWaitOptions.ReviewEvery"/>.</summary>
    private readonly ConcurrentDictionary<string, (DateTimeOffset At, StandInReview? Review)> _reviews = new(StringComparer.Ordinal);

    /// <summary>The last fact reading per gate visit, so a wait that polls every second reads the
    /// fact at most once per <see cref="SequencerWaitOptions.ReviewEvery"/>.</summary>
    private readonly ConcurrentDictionary<string, (DateTimeOffset At, FactReading Reading)> _factReadings = new(StringComparer.Ordinal);

    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private readonly SequencerWaitOptions _wait = wait ?? SequencerWaitOptions.Default;
    private readonly SemaphoreSlim _gate = new(1, 1);

    /// <summary>
    /// <c>get_configuration</c>: the repository's committed <c>.devbook/factory.json</c> at
    /// <paramref name="commit"/>, with the person's level merged into its <c>autonomy</c>;
    /// <c>{ none: true }</c> where that commit holds no file or cannot be read. Read-only (local ADR 0094 §25).
    /// </summary>
    /// <param name="repositoryAlias">The repository's registry alias.</param>
    /// <param name="commit">The commit to read the file at, or null for the tip.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <exception cref="SequencerRefusal">The file at that commit trips a refusal of the
    /// contract — a committed <c>level</c> among them, as <c>shape</c>.</exception>
    public async Task<JsonObject> GetConfigurationAsync(string repositoryAlias, string? commit = null, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(repositoryAlias);

        if (await ReadPinnableAsync(repositoryAlias, worktree: null, commit, cancellationToken).ConfigureAwait(false) is not { } file)
        {
            return new JsonObject { ["none"] = true };
        }

        // The file is checked as committed; the level is each person's and merged in after, so a
        // level the checker would refuse as shape never comes from the person's record.
        var parsed = RequireAccepted(file, repositoryAlias);

        var answer = new JsonObject
        {
            ["configuration"] = FactoryConfigurationFile.Path,
            ["version"] = file.Commit,
        };

        foreach (var (key, value) in parsed)
        {
            if (key is "configuration" or "version" or "autonomy") continue;
            answer[key] = value?.DeepClone();
        }

        var merged = parsed["autonomy"]?.DeepClone() as JsonObject ?? [];
        merged["level"] = AutonomyLevels.Name(autonomy.Get(repositoryAlias).Level);
        answer["autonomy"] = merged;

        return answer;
    }

    /// <summary>
    /// The file a run may pin at <paramref name="commit"/>, or null for none: the run's worktree
    /// first, then the clone's object store, then the tip Backlog reads when its commit is the
    /// one named. No commit reads the tip. A commit no source can read is none, as devbook's
    /// sequencer has it.
    /// </summary>
    private async Task<PinnableFile?> ReadPinnableAsync(string repositoryAlias, string? worktree, string? commit, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(commit))
        {
            var tip = await configurations.ReadAsync(repositoryAlias, cancellationToken).ConfigureAwait(false);
            return Committed(tip) is { } read ? new PinnableFile(read.Configuration!, read.Commit ?? string.Empty) : null;
        }

        commit = commit.Trim();

        if (worktree is not null
            && await BestEffortAsync(() => workspace.ReadFileAtCommitAsync(worktree, commit, FactoryConfigurationFile.Path, cancellationToken)).ConfigureAwait(false) is { } text)
        {
            return new PinnableFile(text, commit);
        }

        var atCommit = files is null
            ? FactoryFileRead.Unreadable
            : await BestEffortAsync(() => files.ReadAtCommitAsync(repositoryAlias, commit, cancellationToken)).ConfigureAwait(false) ?? FactoryFileRead.Unreadable;

        switch (atCommit.Source)
        {
            case FactoryConfigurationSource.Clone or FactoryConfigurationSource.DefaultBranch when atCommit.Text is not null:
                return new PinnableFile(atCommit.Text, commit);
            case FactoryConfigurationSource.None:
                return null;
        }

        // The tip as the map reads it answers for its own commit, which a clone not fetched since
        // does not hold yet.
        var current = await configurations.ReadAsync(repositoryAlias, cancellationToken).ConfigureAwait(false);
        return Committed(current) is { } same && string.Equals(same.Commit, commit, StringComparison.OrdinalIgnoreCase)
            ? new PinnableFile(same.Configuration!, commit)
            : null;
    }

    /// <summary>A read that found a committed file, or null.</summary>
    private static FactoryConfigurationRead? Committed(FactoryConfigurationRead read) =>
        read is { Source: FactoryConfigurationSource.Clone or FactoryConfigurationSource.DefaultBranch, Configuration: not null } ? read : null;

    /// <summary>The file parsed, once the checker accepts it as committed; devbook's sequencer
    /// refuses a file that trips a refusal, naming each.</summary>
    private static JsonObject RequireAccepted(PinnableFile file, string repositoryAlias)
    {
        var refusals = FactoryChecker.Check(file.Text);
        if (!FactoryConfigurationRules.PassesOnlyWithoutARefusal.Check(refusals))
        {
            throw new SequencerRefusal(
                "sequencer.configuration_refused",
                $"{FactoryConfigurationFile.Path} of {repositoryAlias} at {file.Commit} is refused: "
                + $"{string.Join(", ", refusals.Select(refusal => refusal.Code).Distinct(StringComparer.Ordinal))} — see factory-contract.md.");
        }

        return LaneWalker.Parse(file.Text);
    }

    /// <summary>A configuration file's text and the commit it was read at.</summary>
    private sealed record PinnableFile(string Text, string Commit);

    /// <summary>
    /// <c>start_run</c>'s sequencing half: pins the file's text at <paramref name="version"/>, the
    /// target branch, the entry and the effective level (local ADR 0094 §22 and §24), and answers the
    /// pinned facts with the first step. A run already pinned answers what it pinned.
    /// </summary>
    /// <param name="worktree">The worktree the run works in.</param>
    /// <param name="runId">The run id the surface's <c>start_run</c> answered.</param>
    /// <param name="repository">The repository, as <c>owner/name</c>.</param>
    /// <param name="repositoryAlias">The repository's registry alias.</param>
    /// <param name="flow"><c>flow-code</c> or <c>flow-spec</c>, which with Scope's kind picks the lane; any other leaves it to the kind.</param>
    /// <param name="configuration">The file's path, as <c>get_configuration</c> answered.</param>
    /// <param name="version">The commit to pin, as <c>get_configuration</c> answered; null pins the tip.</param>
    /// <param name="entryId">The Backlog entry the run works, or null.</param>
    /// <param name="heldTo">The level the run's brief holds it to, or null: it only ever lowers
    /// the run's level, so a fixer's run at Manual is the person's to approve (local ADR 0094 §17).</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <exception cref="SequencerRefusal">The path is not the file's; the commit holds no file Backlog
    /// can read, or one the checker refuses; <paramref name="heldTo"/> names no level; the repository is paused; or the open pull requests limit
    /// holds (local ADR 0094 §27).</exception>
    public async Task<JsonObject> StartAsync(
        string worktree,
        string runId,
        string repository,
        string repositoryAlias,
        string? flow,
        string configuration,
        string? version,
        Guid? entryId,
        string? heldTo,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(worktree);
        ArgumentException.ThrowIfNullOrWhiteSpace(runId);
        ArgumentException.ThrowIfNullOrWhiteSpace(repositoryAlias);

        var most = AutonomyLevel.Dark;
        if (!string.IsNullOrWhiteSpace(heldTo))
        {
            // Never guessed: a level misread as none would let the run pass what its brief holds.
            most = AutonomyLevels.Parse(heldTo.Trim())
                ?? throw new SequencerRefusal("sequencer.unknown_level", $"'{heldTo}' is not a level: manual, assisted, factory or dark.");
        }

        // The file, the level and the open pull requests are read before the sequencer's lock:
        // each may be a git or GitHub call, and a slow one must never hold every other run's call.
        // A run already pinned reads none of them.
        var ceiling = AutonomyLevel.Assisted;
        var level = AutonomyLevel.Assisted;
        int? open = null;
        PinnableFile? file = null;
        if (runs.Find(runId) is null)
        {
            RequireFilePath(configuration, repository);
            file = await ReadPinnableAsync(repositoryAlias, worktree, version, cancellationToken).ConfigureAwait(false);
            ceiling = AutonomyLevels.ReadCeiling(await workspace.ReadStackConfigAsync(worktree, cancellationToken).ConfigureAwait(false));
            level = AutonomyLevels.InFlight(most, AutonomyLevels.Effective(autonomy.Get(repositoryAlias).Level, ceiling));
            if (level >= AutonomyLevel.Factory) open = await BestEffortAsync(() => _openPullRequests.CountAsync(repository, cancellationToken)).ConfigureAwait(false);
        }

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (runs.Find(runId) is { } pinned)
            {
                // A run pinned before its brief's hold was read is held from here on.
                if (AutonomyLevels.Parse(pinned.Level) is { } was && most < was)
                {
                    pinned.Level = AutonomyLevels.Name(most);
                    runs.Save(pinned);
                }

                return await AnswerAsync(pinned, [], resumed: true, cancellationToken).ConfigureAwait(false);
            }

            var pinnable = file
                ?? throw new SequencerRefusal(
                    "sequencer.no_configuration",
                    $"{repository} commits no {FactoryConfigurationFile.Path} Backlog can read at {version ?? "its tip"}: follow the built-in order.");

            var parsed = RequireAccepted(pinnable, repositoryAlias);

            // A paused repository starts no run until its target reads green again, or — paused
            // for failures in a row — until the person resumes it (local ADR 0094 §27); a run
            // already pinned reattaches above.
            if (pauses?.Find(repository) is { } paused)
            {
                throw new SequencerRefusal(
                    "sequencer.repository_paused",
                    paused.Cause == PauseCause.FailuresInARow
                        ? $"{repository} is paused: {paused.Reason} No run starts until the person resumes it on the Factory map."
                        : $"{repository} is paused: {paused.Reason} No run starts until {paused.Target} is green again.");
            }

            // A level lowered while the count was read applies; a raised one waits for the next run.
            var now = AutonomyLevels.Effective(autonomy.Get(repositoryAlias).Level, ceiling);
            level = AutonomyLevels.InFlight(level, now);

            if (level >= AutonomyLevel.Factory) RequireRoomForPullRequest(repository, level, open, AutonomyPolicy.From(parsed).Limits.OpenPullRequests);
            var branches = await workspace.ReadBranchesAsync(worktree, cancellationToken).ConfigureAwait(false);

            var run = new SequencerRun
            {
                RunId = runId,
                Worktree = worktree,
                Repository = repository,
                RepositoryAlias = repositoryAlias,
                EntryId = entryId,
                Version = pinnable.Commit,
                ConfigurationPath = FactoryConfigurationFile.Path,
                Configuration = pinnable.Text,
                Level = AutonomyLevels.Name(level),
                Ceiling = AutonomyLevels.Name(ceiling),
                TargetBranch = branches.TargetBranch,
                DefaultBranch = branches.DefaultBranch,
                Flow = flow is FactoryBlocks.FlowCode or FactoryBlocks.FlowSpec ? flow : null,
                StartedAt = _clock.GetUtcNow(),
            };

            runs.Save(run);
            return await AnswerAsync(run, [], resumed: false, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>The repository, as <c>owner/name</c>, the run <paramref name="runId"/> was
    /// pinned on, or null when none is pinned under that id.</summary>
    public string? PinnedRepository(string runId) =>
        string.IsNullOrWhiteSpace(runId) ? null : runs.Find(runId)?.Repository;

    /// <summary>A run is pinned on the configuration file only: <c>configuration</c> names its
    /// path, as <c>get_configuration</c> answered it.</summary>
    private static void RequireFilePath(string configuration, string repository)
    {
        if (!string.Equals(configuration?.Trim(), FactoryConfigurationFile.Path, StringComparison.Ordinal))
        {
            throw new SequencerRefusal(
                "sequencer.configuration_mismatch",
                $"The configuration '{configuration}' is not the one get_configuration answers for {repository}: '{FactoryConfigurationFile.Path}'.");
        }
    }

    /// <summary>
    /// The open pull requests limit (§27): at Factory and Dark no run starts while the repository's
    /// open pull requests, and its runs at Factory or Dark still under way that have not opened
    /// theirs yet, are as many as its limit — a merge only lowers the count, so the limit is held
    /// here — nor while the count cannot be read. Called under the sequencer's lock, so two
    /// starts cannot both take the last place.
    /// </summary>
    private void RequireRoomForPullRequest(string repository, AutonomyLevel level, int? open, int limit)
    {
        if (open is not { } opened)
        {
            throw new SequencerRefusal(
                "sequencer.open_pull_requests",
                $"Backlog could not count the pull requests open on {repository}, so no run starts at {AutonomyLevels.Name(level)}: a count that could not be read counts as at the limit.");
        }

        var coming = runs.List().Count(run => SameRepository(run.Repository, repository)
            && !run.Done
            && run.BlockedAt is null
            && EffectiveLevel(run) >= AutonomyLevel.Factory
            && !(run.PhaseOutcomes.TryGetValue("phase-create-pr", out var created) && created == "opened"));

        if (opened + coming >= limit)
        {
            throw new SequencerRefusal(
                "sequencer.open_pull_requests",
                $"{repository} has {opened} pull requests open and {coming} runs under way that will open one, at its limit of {limit}: no run starts at {AutonomyLevels.Name(level)} until one merges or closes.");
        }
    }

    /// <summary><c>next_step</c>: where the run stands. Safe to repeat.</summary>
    public async Task<JsonObject> NextStepAsync(string runId, CancellationToken cancellationToken = default)
    {
        var run = Require(runId);
        return await AnswerAsync(run, [], resumed: null, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// <c>complete_step</c>: records the block's outcome and takes the edge — after Scope into
    /// the lane <paramref name="kind"/> picks (or the kind the run recorded), past a gate whose
    /// condition does not match, which it records with why — moves the entry to the
    /// configuration's <c>entry.onStart</c> once, sends every <c>inform</c> it passed, and answers
    /// the next step with every gate it passed over as <c>skipped</c>.
    /// </summary>
    public async Task<JsonObject> CompleteStepAsync(
        string runId,
        string step,
        string outcome,
        string? output,
        string? kind,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(step);
        ArgumentException.ThrowIfNullOrWhiteSpace(outcome);

        var (answer, informs, paused) = await CompleteAsync(runId, step, outcome, kind, cancellationToken).ConfigureAwait(false);

        // An inform holds nothing: it is sent once the run has moved past it, outside the lock.
        foreach (var notice in informs)
        {
            await BestEffortAsync(() => _notices.InformAsync(notice, cancellationToken)).ConfigureAwait(false);
        }

        if (paused is not null) await BestEffortAsync(() => _pauseNotices.FailuresPausedAsync(paused, cancellationToken)).ConfigureAwait(false);

        return answer;
    }

    private async Task<(JsonObject Answer, IReadOnlyList<GateNotice> Informs, RepositoryPause? Paused)> CompleteAsync(
        string runId,
        string step,
        string outcome,
        string? kind,
        CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var run = Require(runId);
            var configuration = LaneWalker.Parse(run.Configuration);

            if (step == SequencerSteps.UpdateBase && run.TargetBranch is null)
            {
                // Update Base fixes the target: a branch that had no upstream before has one now.
                var branches = await workspace.ReadBranchesAsync(run.Worktree, cancellationToken).ConfigureAwait(false);
                run.TargetBranch = branches.TargetBranch;
                run.DefaultBranch ??= branches.DefaultBranch;
            }

            if (step == SequencerSteps.Scope && string.IsNullOrWhiteSpace(kind))
            {
                kind = SequencerKinds.FromChangeKind(
                    (await records.ReadAsync(run.Worktree, run.RunId, cancellationToken).ConfigureAwait(false))?.ChangeKind);
            }

            var changed = await workspace.ReadChangedPathsAsync(run.Worktree, run.TargetBranch, cancellationToken).ConfigureAwait(false);
            var facts = new GateFacts(run.TargetBranch, run.DefaultBranch, changed) { Size = await SmallSizeAsync(run, cancellationToken).ConfigureAwait(false) };

            var informedBefore = run.Informed.Count;
            var skipped = LaneWalker.Complete(run, configuration, step, outcome, kind, facts, _clock.GetUtcNow());

            if (!run.EntryMoved && run.EntryId is { } entryId && configuration["entry"]?["onStart"]?.GetValue<string>() is { } onStart)
            {
                // Once per run: a refusal is the lifecycle's, and the run goes on without it.
                _ = await entries.MoveAsync(entryId, onStart, cancellationToken).ConfigureAwait(false);
                run.EntryMoved = true;
            }

            runs.Save(run);

            var paused = outcome == SequencerSteps.Blocked ? PauseOnFailures(run) : null;

            var informs = run.Informed
                .Skip(informedBefore)
                .Select(informed => Notice(run, informed, InformGate(configuration, run, informed), "notification inform", fallback: $"The run passed {informed}."))
                .ToList();

            return (await AnswerAsync(run, skipped, resumed: null, cancellationToken).ConfigureAwait(false), informs, paused);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// The failures in a row limit (§27): when a run at an effective Factory or Dark reports
    /// <c>blocked</c> and the repository's runs pinned at Factory or Dark that ended since its last
    /// resume, newest first, end in as many blocked runs as its limit, the repository pauses
    /// until the person resumes it. Runs pinned below Factory never count: a person answers their gate.
    /// A failures pause already in force stays; a red target's goes beneath the new one. Answers
    /// the pause it set, or null.
    /// </summary>
    private RepositoryPause? PauseOnFailures(SequencerRun run)
    {
        // A failures pause already in force stays as it is; a red target's is kept beneath the
        // new one, so the person's Resume still leaves it until the target is green.
        if (pauses is null || EffectiveLevel(run) < AutonomyLevel.Factory || pauses.Find(run.Repository) is { Cause: PauseCause.FailuresInARow }) return null;

        var limit = run.WithPinnedPolicy(autonomy.Get(run.RepositoryAlias)).Limits.PauseAfterFailures;
        var since = pauses.LastResumedAt(run.Repository);
        var failures = runs.List()
            .Where(other => SameRepository(other.Repository, run.Repository)
                && other.EndedAt is { } ended
                && (since is null || ended > since)
                && (AutonomyLevels.Parse(other.Level) ?? AutonomyLevels.DefaultCeiling) >= AutonomyLevel.Factory)
            .OrderByDescending(other => other.EndedAt)
            .TakeWhile(other => !other.Done && other.BlockedAt is not null)
            .Count();

        if (failures < limit) return null;

        var pause = new RepositoryPause(
            run.Repository,
            run.TargetBranch ?? run.DefaultBranch ?? string.Empty,
            0,
            $"Its last {failures} runs stopped blocked, and it pauses after {limit} failures in a row.",
            _clock.GetUtcNow(),
            PauseCause.FailuresInARow);

        pauses.Pause(pause);
        return pause;
    }

    /// <summary>
    /// <c>wait_gate</c>: holds until the gate the run stands at has an answer, at most
    /// <see cref="SequencerWaitOptions.MaxWait"/>. The first answer wins: one recorded in chat
    /// through <c>decide_gate</c>, a person's through the Personal Validation question or at the
    /// desktop, or — at an effective Factory or Dark — the stand-in's. Answers
    /// <c>{ decision, note, choice, followUpEntryId, by }</c>, or <c>{ pending: true }</c> when
    /// nothing answered yet, on which the runner calls again. The <c>pause</c> gate answers
    /// <c>{ cleared: true }</c> once the repository is not paused any more.
    /// </summary>
    public async Task<JsonObject> WaitGateAsync(string runId, string gate, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(gate);

        var deadline = _clock.GetUtcNow() + _wait.MaxWait;

        // One watch per call, since each new one scans every run file at its first read. Opened at
        // the first look that needs it, which has read the run and so knows its worktree.
        IRunRecordWatch? watch = null;
        IRunRecordWatch Watching(SequencerRun run) => watch ??= records.Watch(run.Worktree, run.RunId);

        while (true)
        {
            if (await TryAnswerGateAsync(runId, gate, Watching, cancellationToken).ConfigureAwait(false) is { } answer) return answer;

            var left = deadline - _clock.GetUtcNow();
            if (left <= TimeSpan.Zero)
            {
                return new JsonObject { ["gate"] = gate, ["pending"] = true };
            }

            await Task.Delay(left < _wait.Poll ? left : _wait.Poll, _clock, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// <c>decide_gate</c>: records the person's answer given in chat, <c>by: session</c>, on the
    /// gate the run stands at — the first answer wins, so a gate already answered keeps its
    /// answer — and for Personal Validation records it on the run so its question reads as
    /// decided. On the <c>pause</c> gate, <c>approve</c> is the person's Resume.
    /// </summary>
    public Task<JsonObject> DecideGateAsync(string runId, string gate, string decision, string? note, CancellationToken cancellationToken = default) =>
        DecideGateAsync(runId, gate, decision, note, GateDecider.Session, cancellationToken);

    /// <summary>
    /// <c>decide_gate</c> as <paramref name="decider"/> gives it. The session records the person's
    /// words, <c>by: session</c>. A project manager (local ADR 0094 §17) decides only a gate of its
    /// own repository's run that carries the person's queue approval — never a fixer's, a ship
    /// block's or work nobody queued, which stay the person's and are refused with
    /// <c>sequencer.not_queued_work</c> — and only Personal Validation, from an effective Assisted
    /// up, where alone the engine takes a delegated answer (<c>sequencer.gate_is_the_persons</c>).
    /// Recorded as delegated, "project manager, under your queue approval", it answers
    /// <c>by: stand-in</c> with <c>delegated</c>. It decides only while the gate is held for it:
    /// once the hold has ended the gate is the person's, and its decision is refused with
    /// <c>sequencer.hold_ended</c>, saying to pass the gate on. It approves only with every check
    /// of §17 Backlog can know passing — its session worked on no part of the run, the run's own
    /// checks and its pull request's green, no protected path or decision record touched, the day's
    /// budget and the entry's cap not spent — and an approval is refused, saying to pass the gate
    /// on, with <c>sequencer.judge_not_independent</c>, <c>sequencer.checks_not_green</c>, <c>sequencer.protected_path</c>,
    /// <c>sequencer.decision_record</c> or <c>sequencer.limit_reached</c>, or with
    /// <c>sequencer.unread_fact</c> where one of them cannot be read. Pull request checks still
    /// running, or no pull request open yet, are <c>sequencer.checks_pending</c>, which the project
    /// manager may try again within its hold. A revise or a decline is
    /// never held back by them. The provider and model that judged it are recorded with it, its own
    /// session's where it names none; with neither known, <c>sequencer.judge_unknown</c>.
    /// </summary>
    public async Task<JsonObject> DecideGateAsync(string runId, string gate, string decision, string? note, GateDecider decider, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(gate);
        ArgumentException.ThrowIfNullOrWhiteSpace(decision);
        ArgumentNullException.ThrowIfNull(decider);

        if (decision is not (SequencerSteps.Approve or SequencerSteps.Revise or SequencerSteps.Decline))
        {
            throw new SequencerRefusal("sequencer.unknown_decision", $"'{decision}' is not a decision: approve, revise or decline.");
        }

        if (gate == SequencerSteps.Pause)
        {
            // Resuming a paused repository is the person's: a project manager never lifts it.
            if (decider.ProjectManagerOf is not null)
            {
                throw new SequencerRefusal("sequencer.pause_is_the_persons", "The pause gate is the person's to resume; pass it on to the person.");
            }

            return await DecidePauseAsync(runId, decision, note, cancellationToken).ConfigureAwait(false);
        }

        RunQueueApproval? approval = null;
        SequencerRefusal? notPassed = null;
        (string Provider, string Model)? judge = null;
        SequencerRun? asked = null;

        if (decider.ProjectManagerOf is { } managed)
        {
            // Read before the lock: the queue lives in another context, and the run's place is
            // checked again under it.
            asked = Require(runId);

            if (!SameRepository(asked.Repository, managed))
            {
                throw new SequencerRefusal("sequencer.not_its_repository", $"A project manager for {managed} decides only {managed}'s gates; this run is {asked.Repository}'s.");
            }

            approval = await BestEffortAsync(() => _projectManagers.ApprovalOfAsync(asked.Repository, asked.Worktree, asked.RunId, asked.EntryId, asked.StartedAt, cancellationToken)).ConfigureAwait(false)
                ?? throw new SequencerRefusal(
                    "sequencer.not_queued_work",
                    "A project manager decides a gate only inside work the person queued; this run's session was started from no entry or plan request — a fixer's, a ship block's, or nobody's — so its gate is the person's.");

            var askedKind = LaneWalker.GateKind(RequireGate(asked, gate));
            notPassed = NotDelegable(asked, gate, askedKind);

            if (notPassed is null && askedKind == SequencerSteps.PersonalValidation)
            {
                // A gate nothing has waited on or listed yet has no hold read: read it now, so a
                // decision that comes first is held to the same tick (local ADR 0094 §17).
                await HeldForProjectManagerAsync(asked, gate, cancellationToken).ConfigureAwait(false);

                // Read before the lock too — git, GitHub and the run files are slow — and thrown under
                // it, once the gate is known to be undecided and still held for the project manager.
                var session = await BestEffortAsync(() => _projectManagers.SessionForAsync(asked.Repository, asked.Worktree, asked.RunId, cancellationToken)).ConfigureAwait(false);
                judge = JudgeOf(decider, session);

                if (decision == SequencerSteps.Approve) notPassed = await ApprovalRefusalAsync(asked, session, cancellationToken).ConfigureAwait(false);

                if (judge is null)
                {
                    notPassed ??= new SequencerRefusal(
                        "sequencer.judge_unknown",
                        "Neither the decision nor the project manager's own session says which provider and model judged the gate; name both, or pass it on to the person.");
                }
            }
        }

        string? moot = null;
        JsonObject answer;

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var run = Require(runId);
            var gateObject = RequireGate(run, gate);
            var kind = LaneWalker.GateKind(gateObject);

            if (kind is not (SequencerSteps.PersonalValidation or SequencerSteps.Approval or SequencerSteps.NotificationAsk))
            {
                // A fact gate is never decided: only its fact clears it (§26).
                throw new SequencerRefusal("sequencer.not_a_decision", $"The gate '{gate}' is a {kind} gate, which Backlog does not take a decision on.");
            }

            if (run.Decisions.TryGetValue(gate, out var held)) return DecisionAnswer(gate, held);

            // The level may have been lowered since the reads above.
            if (approval is not null && NotDelegable(run, gate, kind) is { } persons) throw persons;

            if (asked is not null)
            {
                // The person may have answered the question while nothing waited on the gate: the
                // first answer wins.
                var record = await records.ReadAsync(run.Worktree, run.RunId, cancellationToken).ConfigureAwait(false);
                if (PersonAnswer(record?.Approval, run.GateReachedAt) is { } person) return Record(run, gate, person);

                // The reads above judged an earlier visit of this gate.
                if (!StillAt(run, asked, gate))
                {
                    throw new SequencerRefusal("sequencer.not_at_gate", $"The run left the gate '{gate}' and came back while it was being judged: read its held gates again.");
                }
            }

            // The project manager is asked first for one tick (local ADR 0094 §17): once that hold
            // has ended the gate has gone to the person, and a decision now would race theirs.
            if (approval is not null && HoldEnded(run))
            {
                throw new SequencerRefusal(
                    "sequencer.hold_ended",
                    run.ProjectManagerHoldUntil is { } ended
                        ? $"The project manager's hold on the '{gate}' gate ended at {ended:O}, and the gate has gone to the person, whose answer it waits on; pass it on to the person rather than decide it."
                        : $"The '{gate}' gate was not held for a project manager — no project manager that decides gates was checked in when the run reached it — so it went to the person, whose answer it waits on; pass it on to the person rather than decide it.");
            }

            if (notPassed is not null) throw notPassed;

            var recorded = approval is null
                ? new GateDecision(decision, note, null, null, SequencerSteps.BySession, null, null, _clock.GetUtcNow())
                : new GateDecision(decision, DelegatedNote(note, approval), null, null, SequencerSteps.ByProjectManager, judge?.Provider, judge?.Model, _clock.GetUtcNow(), approval);
            run.Decisions[gate] = recorded;
            run.GateQuestions.Remove(gate, out moot);
            runs.Save(run);

            if (kind == SequencerSteps.PersonalValidation && decision != SequencerSteps.Revise)
            {
                await records.RecordApprovalAsync(
                    run.Worktree,
                    run.RunId,
                    decision == SequencerSteps.Approve ? "approved" : "rejected",
                    approval is null ? note ?? "Decided in the session's chat." : $"by: {SequencerSteps.ByProjectManager} — {recorded.Note}",
                    cancellationToken).ConfigureAwait(false);
            }

            answer = DecisionAnswer(gate, recorded);
        }
        finally
        {
            _gate.Release();
        }

        // The waiting question an ask raised is moot once the chat answered it.
        if (moot is not null) await BestEffortAsync(() => _notices.CloseAsync(moot, "Answered in the session.", cancellationToken)).ConfigureAwait(false);

        return answer;
    }

    /// <summary>
    /// Why a project manager may not approve <paramref name="run"/>'s gate, or null when every
    /// check of local ADR 0094 §17 that Backlog can know passes: the project manager's
    /// <paramref name="session"/> worked on no part of the run, the run's own merge checks and its
    /// pull request's checks (ADR 0102) are green, no protected path or decision record is in the
    /// change, and the day's budget and the entry's cap are not spent (§18). A fact that cannot be read refuses:
    /// an approval is never given on a guess. The project manager's own protected globs stay its
    /// own to check.
    /// </summary>
    private async Task<SequencerRefusal?> ApprovalRefusalAsync(SequencerRun run, ProjectManagerSession? session, CancellationToken cancellationToken)
    {
        if (session?.WorkedOnRun is not { } worked)
        {
            return PassOn("sequencer.unread_fact", "The project manager's session could not be told from the sessions that worked on the run, so it cannot be shown to be independent of the build.");
        }

        if (worked) return PassOn("sequencer.judge_not_independent", "The project manager's own session worked on this run, so it does not judge it.");

        var flow = LaneWalker.Flow(LaneWalker.Parse(run.Configuration), run);

        // A spec lane changes the devbook alone, requirements and invariants included, with no
        // code behind it to prove them: local ADR 0094 §26.
        if (flow == "flow-spec") return PassOn("sequencer.decision_record", "The run is on the spec lane: its devbook change has no code behind it, so no evidence to show.");

        var failing = StandIn.FailingChecks(flow, run.PhaseOutcomes);
        if (failing.Count > 0) return PassOn("sequencer.checks_not_green", "These checks of the run did not pass: " + string.Join("; ", failing) + ".");

        var request = new FactGateRequest(FactGates.PrChecks, run.RunId, run.Repository, run.Worktree, run.EntryId, ApprovingReview: false);
        var checks = await BestEffortAsync(() => _facts.ReadAsync(request, cancellationToken)).ConfigureAwait(false);
        if (checks is null) return PassOn("sequencer.unread_fact", "The pull request's checks could not be read.");

        if (checks is { Cleared: false, Pending: true })
        {
            return new SequencerRefusal(
                "sequencer.checks_pending",
                $"The pull request's checks have not answered yet — still running, or no pull request is open yet: {checks.Reason} "
                + "Try again within the hold; once it ends, pass it on to the person.");
        }

        if (!checks.Cleared) return PassOn("sequencer.checks_not_green", $"The pull request's checks are not green: {checks.Reason}");

        var target = run.TargetBranch ?? await TargetReadAgainAsync(run, cancellationToken).ConfigureAwait(false);
        var changed = await BestEffortAsync(() => workspace.ReadChangedPathsAsync(run.Worktree, target, cancellationToken)).ConfigureAwait(false);
        if (changed is null) return PassOn("sequencer.unread_fact", "The change set could not be read, so a protected path or a decision record cannot be ruled out.");

        var guarded = StandIn.AlwaysProtected.Concat(autonomy.Get(run.RepositoryAlias).ProtectedPaths).ToList();
        if (changed.FirstOrDefault(path => guarded.Any(glob => GateConditions.Matches(glob, path))) is { } hit)
        {
            return PassOn("sequencer.protected_path", $"The change touches the protected path '{hit}'.");
        }

        if (changed.FirstOrDefault(StandIn.IsDecisionRecord) is { } record)
        {
            return PassOn("sequencer.decision_record", $"The change touches the decision record or devbook chapter '{record}'.");
        }

        var spend = await BestEffortAsync(() => _spend.ReadAsync(run.EntryId, cancellationToken)).ConfigureAwait(false);
        if (spend is null) return PassOn("sequencer.unread_fact", "The spend against the daily token budget and the entry's per-item cap could not be read.");
        if (spend.BudgetReached) return PassOn("sequencer.limit_reached", "Today's daily token budget is spent.");
        if (spend.CapReached) return PassOn("sequencer.limit_reached", "The entry has spent its per-item cap.");

        return null;

        static SequencerRefusal PassOn(string code, string why) =>
            new(code, $"{why} A project manager approves a gate only with every check passing; pass it on to the person.");
    }

    /// <summary>
    /// The target branch of <paramref name="run"/>, which started with none, read off its worktree
    /// once more and kept on the run, or null while it still reads unknown. A target the run already
    /// holds is never replaced (local ADR 0094 §22).
    /// </summary>
    private async Task<string?> TargetReadAgainAsync(SequencerRun run, CancellationToken cancellationToken)
    {
        var branches = await BestEffortAsync(() => workspace.ReadBranchesAsync(run.Worktree, cancellationToken)).ConfigureAwait(false);
        if (branches?.TargetBranch is not { } target) return null;

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (runs.Find(run.RunId) is not { } current) return target;
            if (current.TargetBranch is { } pinned) return pinned;

            current.TargetBranch = target;
            current.DefaultBranch ??= branches.DefaultBranch;
            runs.Save(current);
            return target;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Why the gate is never a project manager's to decide, or null where it may be: the
    /// engine takes a delegated answer at Personal Validation alone, from an effective Assisted up
    /// (local ADR 0094 §26), and reads any other as no answer.</summary>
    private SequencerRefusal? NotDelegable(SequencerRun run, string gate, string kind)
    {
        // A fact gate is nobody's to decide, which the caller says in its own words.
        if (kind is SequencerSteps.Approval or SequencerSteps.NotificationAsk)
        {
            return new SequencerRefusal(
                "sequencer.gate_is_the_persons",
                $"The '{gate}' gate is a {kind} gate, which the lane added to ask the person; a project manager decides Personal Validation alone. Pass it on to the person.");
        }

        return EffectiveLevel(run) < AutonomyLevel.Assisted
            ? new SequencerRefusal("sequencer.gate_is_the_persons", "At Manual only a person answers a gate; pass it on to the person.")
            : null;
    }

    /// <summary>The provider and model that judged a project manager's decision: those it names,
    /// its own session's for what it leaves out, or null when one stays unknown. A provider other
    /// than its session's never borrows the session's model.</summary>
    internal static (string Provider, string Model)? JudgeOf(GateDecider decider, ProjectManagerSession? session)
    {
        var provider = decider.Provider ?? session?.Provider;
        var model = decider.Model
            ?? (string.Equals(provider, session?.Provider, StringComparison.OrdinalIgnoreCase) ? session?.Model : null);

        return string.IsNullOrWhiteSpace(provider) || string.IsNullOrWhiteSpace(model) ? null : (provider, model);
    }

    /// <summary>The note a project manager's delegated decision is recorded with: what it rests
    /// on, then its own words — the line of the entry, plan or chapter that settled it.</summary>
    internal static string DelegatedNote(string? note, RunQueueApproval approval) =>
        string.IsNullOrWhiteSpace(note)
            ? $"{GateDecider.DelegatedNote} ({approval.What})."
            : $"{GateDecider.DelegatedNote} ({approval.What}): {note.Trim()}";

    /// <summary>
    /// <c>list_held_gates</c>: the Personal Validation gates <paramref name="repository"/>'s runs stand at
    /// that are held for its project manager now (local ADR 0094 §17) — undecided, inside the hold
    /// — each with the queue approval it carries, or null where a project manager may not decide
    /// it: <c>{ gates: [{ runId, gate, kind, entryId, reachedAt, heldUntil, approval }] }</c>.
    /// </summary>
    public async Task<JsonObject> ListHeldGatesAsync(string repository, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(repository);

        var now = _clock.GetUtcNow();
        var gates = new JsonArray();

        foreach (var run in runs.ListOpen())
        {
            if (run.Done || !SameRepository(run.Repository, repository)) continue;
            if (run.ProjectManagerHoldUntil is not { } until || until <= now || run.ProjectManagerHoldFor != HoldKey(run)) continue;
            if (run.Decisions.ContainsKey(run.Current)) continue;

            string kind;

            try
            {
                kind = LaneWalker.GateKind(RequireGate(run, run.Current));
            }
            catch (SequencerRefusal)
            {
                continue;
            }

            if (NotDelegable(run, run.Current, kind) is not null) continue;

            var approval = await BestEffortAsync(() => _projectManagers.ApprovalOfAsync(run.Repository, run.Worktree, run.RunId, run.EntryId, run.StartedAt, cancellationToken)).ConfigureAwait(false);

            gates.Add(new JsonObject
            {
                ["runId"] = run.RunId,
                ["gate"] = run.Current,
                ["kind"] = kind,
                ["entryId"] = run.EntryId?.ToString("D"),
                ["reachedAt"] = run.GateReachedAt,
                ["heldUntil"] = until,
                ["approval"] = approval is null ? null : new JsonObject { ["what"] = approval.What, ["approvedAt"] = approval.ApprovedAt },
            });
        }

        return new JsonObject { ["repository"] = repository.Trim(), ["gates"] = gates };
    }

    /// <summary>
    /// Until when the undecided Personal Validation gate <paramref name="runId"/> stands at is held
    /// for the repository's project manager (local ADR 0094 §17), or null: no such run, a run done
    /// or at another step, a gate decided or never the project manager's, or a hold over. A stage
    /// report read before any <c>wait_gate</c> starts the same hold a wait would.
    /// </summary>
    public async Task<DateTimeOffset?> PersonalValidationHoldAsync(string runId, CancellationToken cancellationToken = default)
    {
        if (runs.Find(runId) is not { Done: false } run || !UndecidedValidation(run)) return null;

        if (!await HeldForProjectManagerAsync(run, run.Current, cancellationToken).ConfigureAwait(false)) return null;

        return runs.Find(runId) is { } held && StillAt(held, run, run.Current) ? held.ProjectManagerHoldUntil : null;
    }

    /// <summary>
    /// The parked-run watch's backstop for a session that stopped waiting: asks the person each
    /// Personal Validation question held back for a project manager whose hold ended undecided.
    /// Answers how many the run records settled.
    /// </summary>
    public async Task<int> ReleaseHeldValidationsAsync(CancellationToken cancellationToken = default)
    {
        var asked = 0;

        foreach (var open in runs.ListOpen())
        {
            if (open.Done || !UndecidedValidation(open)) continue;

            if (await ReleaseHeldValidationAsync(open, open.Current, cancellationToken).ConfigureAwait(false)) asked++;
        }

        return asked;
    }

    /// <summary>
    /// Ends the hold on every undecided Personal Validation gate held for
    /// <paramref name="repository"/>'s project manager, and asks the person each question held back
    /// for it. A hold that already ended with its question still unasked is asked again. Answers how
    /// many holds it ended.
    /// </summary>
    /// <remarks>Rule: local ADR 0094 §17</remarks>
    public async Task<int> ReleaseHoldsAsync(string repository, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(repository);

        var ended = 0;

        foreach (var open in runs.ListOpen())
        {
            if (open.Done || !SameRepository(open.Repository, repository) || !UndecidedValidation(open)) continue;

            if (await EndHoldAsync(open, open.Current, cancellationToken).ConfigureAwait(false)) ended++;

            await ReleaseHeldValidationAsync(open, open.Current, cancellationToken).ConfigureAwait(false);
        }

        return ended;
    }

    /// <summary>Ends the hold read for the run's visit of <paramref name="gate"/> now, when it still
    /// runs and the gate is undecided. Answers whether it did.</summary>
    private async Task<bool> EndHoldAsync(SequencerRun run, string gate, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (runs.Find(run.RunId) is not { Done: false } current || !StillAt(current, run, gate)) return false;
            if (current.Decisions.ContainsKey(gate) || current.ProjectManagerHoldFor != HoldKey(current)) return false;

            var now = _clock.GetUtcNow();
            if (current.ProjectManagerHoldUntil is not { } until || until <= now) return false;

            current.ProjectManagerHoldUntil = now;
            runs.Save(current);
            return true;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Whether the run stands at a Personal Validation gate nobody decided yet.</summary>
    private static bool UndecidedValidation(SequencerRun run)
    {
        if (run.Decisions.ContainsKey(run.Current)) return false;

        try
        {
            return LaneWalker.GateKind(RequireGate(run, run.Current)) == SequencerSteps.PersonalValidation;
        }
        catch (SequencerRefusal)
        {
            return false;
        }
    }

    /// <summary>
    /// Asks the person the Personal Validation question held back while the gate was held for the
    /// project manager, once per gate visit, when that hold ended with no decision recorded; a
    /// gate the project manager decided asks nothing (local ADR 0094 §17). Answers whether the run's
    /// record settled the question (<see cref="IRunRecords.AskHeldValidationAsync"/>). The ask goes through the
    /// run's record outside the lock; one that did not settle is tried again at the next look.
    /// </summary>
    private async Task<bool> ReleaseHeldValidationAsync(SequencerRun run, string gate, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (runs.Find(run.RunId) is not { Done: false } current || !StillAt(current, run, gate)) return false;
            if (current.Decisions.ContainsKey(gate) || current.ProjectManagerHoldUntil is null || !HoldEnded(current)) return false;
            if (current.ProjectManagerHoldReleasedFor == HoldKey(current)) return false;
        }
        finally
        {
            _gate.Release();
        }

        // Stamped only once the question is settled: a publish that failed leaves it held, and a
        // stage report still on its way holds it back later, so the next wait or watch tick asks again.
        var settled = await BestEffortAsync(() => records.AskHeldValidationAsync(run.Worktree, run.RunId, cancellationToken)).ConfigureAwait(false);
        if (!settled) return false;

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (runs.Find(run.RunId) is not { } current || !StillAt(current, run, gate)) return true;

            current.ProjectManagerHoldReleasedFor = HoldKey(current);
            runs.Save(current);
            return true;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>The visit a project manager hold is read for: the run's arrival at its gate.</summary>
    private static DateTimeOffset HoldKey(SequencerRun run) => run.GateReachedAt ?? DateTimeOffset.MinValue;

    /// <summary>Whether the gate's hold for the project manager has been read for this visit and
    /// is over — it ran out, was released, or none was set because no project manager that decides
    /// gates was checked in — so the gate has gone to the person. Read only after <see cref="HeldForProjectManagerAsync"/> has
    /// looked at the visit.</summary>
    private bool HoldEnded(SequencerRun run) =>
        run.ProjectManagerHoldFor == HoldKey(run)
        && (run.ProjectManagerHoldUntil is not { } until || until <= _clock.GetUtcNow());

    /// <summary>
    /// Whether the Personal Validation gate the run stands at is held for the repository's project manager
    /// now (local ADR 0094 §17). The first look of a visit asks whether one is checked in and, if
    /// one is, holds the gate for its tick from the run's arrival; later looks read what was kept.
    /// A project manager that cannot be read holds nothing.
    /// </summary>
    private async Task<bool> HeldForProjectManagerAsync(SequencerRun run, string gate, CancellationToken cancellationToken)
    {
        // At Manual the gate is the person's at once: no project manager may answer it.
        if (EffectiveLevel(run) < AutonomyLevel.Assisted) return false;

        if (run.ProjectManagerHoldFor == HoldKey(run)) return run.ProjectManagerHoldUntil is { } kept && _clock.GetUtcNow() < kept;

        var tick = await BestEffortAsync(() => _projectManagers.TickForAsync(run.Repository, cancellationToken)).ConfigureAwait(false);

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var current = Require(run.RunId);
            if (!StillAt(current, run, gate)) return false;

            if (current.ProjectManagerHoldFor != HoldKey(current))
            {
                current.ProjectManagerHoldFor = HoldKey(current);
                current.ProjectManagerHoldUntil = tick is { } span && span > TimeSpan.Zero
                    ? (current.GateReachedAt ?? _clock.GetUtcNow()) + span
                    : null;
                runs.Save(current);
            }

            return current.ProjectManagerHoldUntil is { } until && _clock.GetUtcNow() < until;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>One look at the gate's answers; null when none has come.
    /// <paramref name="watching"/> answers the waiting call's one watch on the run's record.</summary>
    private async Task<JsonObject?> TryAnswerGateAsync(string runId, string gate, Func<SequencerRun, IRunRecordWatch> watching, CancellationToken cancellationToken)
    {
        if (gate == SequencerSteps.Pause) return PauseOf(Require(runId)) is null ? PauseCleared() : null;

        SequencerRun run;
        JsonObject gateObject;
        string kind;

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            run = Require(runId);
            gateObject = RequireGate(run, gate);
            kind = LaneWalker.GateKind(gateObject);

            // A parked fact gate is looked at again: its fact, or the person, may clear it.
            if (run.Decisions.TryGetValue(gate, out var held) && !(held.Decision == SequencerSteps.Parked && FactGates.Is(kind)))
            {
                return DecisionAnswer(gate, held);
            }

            if (kind is not (SequencerSteps.PersonalValidation or SequencerSteps.Approval or SequencerSteps.NotificationAsk) && !FactGates.Is(kind))
            {
                // A kind the contract does not define holds nothing Backlog watches, so the run
                // parks, as an unattended gate does, rather than waiting on nothing.
                var parked = new GateDecision(
                    SequencerSteps.Parked,
                    $"Backlog holds no {kind} gate, so the run parks here.",
                    null, null, null, null, null, _clock.GetUtcNow());
                run.Decisions[gate] = parked;
                runs.Save(run);
                return DecisionAnswer(gate, parked);
            }
        }
        finally
        {
            _gate.Release();
        }

        // Personal Validation goes to the repository's project manager first, held for one of its
        // ticks (local ADR 0094 §17): nothing routes it onward meanwhile. Every other decision gate
        // is the person's, so it is never held.
        var heldForManager = kind == SequencerSteps.PersonalValidation && await HeldForProjectManagerAsync(run, gate, cancellationToken).ConfigureAwait(false);

        // Its hold over undecided, the question the stage report held back goes to the person.
        if (kind == SequencerSteps.PersonalValidation && !heldForManager) await ReleaseHeldValidationAsync(run, gate, cancellationToken).ConfigureAwait(false);

        // The waiting question and the facts are read through other contexts, outside the lock.
        if (kind == SequencerSteps.NotificationAsk) return await AskAnswerAsync(run, gate, gateObject, cancellationToken).ConfigureAwait(false);
        if (FactGates.Is(kind)) return await FactAnswerAsync(run, gate, gateObject, kind, byWatch: false, cancellationToken).ConfigureAwait(false);

        // The run's record is files on disk, so it is read outside the lock too, and the run is
        // checked again under it.
        var record = await watching(run).ReadAsync(cancellationToken).ConfigureAwait(false);

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var current = Require(runId);
            if (!StillAt(current, run, gate)) return null;
            if (current.Decisions.TryGetValue(gate, out var answered)) return DecisionAnswer(gate, answered);

            run = current;

            // Both decision gates take the person's answer on the run's record (§26); only
            // Personal Validation has a stand-in.
            if (PersonAnswer(record?.Approval, run.GateReachedAt) is { } person) return Record(run, gate, person);

            if (kind != SequencerSteps.PersonalValidation || EffectiveLevel(run) < AutonomyLevel.Factory) return null;

            // The stand-in is asked only once the project manager's hold has ended.
            if (heldForManager) return null;
        }
        finally
        {
            _gate.Release();
        }

        // The stand-in reads git and asks a reviewer on another provider: both slow, so outside
        // the lock every other run's step waits on.
        if (await StandInAnswerAsync(run, cancellationToken).ConfigureAwait(false) is not { } standIn) return null;

        // Read whole once more before the stand-in's answer counts: the watch may have missed a
        // report of the run, and a person's answer in it came first.
        var latest = await records.ReadAsync(run.Worktree, run.RunId, cancellationToken).ConfigureAwait(false);

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            // The run may have moved, or been answered, while the stand-in was asked.
            var current = Require(runId);
            if (!StillAt(current, run, gate)) return null;
            if (current.Decisions.TryGetValue(gate, out var held)) return DecisionAnswer(gate, held);

            return Record(current, gate, PersonAnswer(latest?.Approval, current.GateReachedAt) ?? standIn);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// An <c>ask</c> (§26): the first look asks the waiting question, routed by presence (ADR
    /// 0094 §8); each later look reads its reply, which answers the gate as the person's. Null while
    /// nobody has answered — through the question or <c>decide_gate</c>.
    /// </summary>
    private async Task<JsonObject?> AskAnswerAsync(SequencerRun run, string gate, JsonObject gateObject, CancellationToken cancellationToken)
    {
        if (!run.GateQuestions.TryGetValue(gate, out var question))
        {
            var notice = Notice(run, gate, gateObject, SequencerSteps.NotificationAsk, fallback: $"The run stands at {gate}. Should it continue?");
            var asked = await BestEffortAsync(() => _notices.AskAsync(notice, cancellationToken)).ConfigureAwait(false);
            if (asked is null) return null;

            JsonObject? held = null;
            var kept = false;

            await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                var current = Require(run.RunId);
                if (StillAt(current, run, gate))
                {
                    if (current.Decisions.TryGetValue(gate, out var answered)) held = DecisionAnswer(gate, answered);

                    // Two waits may ask at once; the question kept first is the one read.
                    else if (current.GateQuestions.TryAdd(gate, asked))
                    {
                        runs.Save(current);
                        kept = true;
                    }
                }
            }
            finally
            {
                _gate.Release();
            }

            // A question nobody will read — the other wait's, or one the run moved past — is withdrawn.
            if (!kept) await BestEffortAsync(() => _notices.CloseAsync(asked, "The run no longer waits on it.", cancellationToken)).ConfigureAwait(false);

            return held;
        }

        if (await BestEffortAsync(() => _notices.ReadReplyAsync(question, cancellationToken)).ConfigureAwait(false) is not { } reply) return null;

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var current = Require(run.RunId);
            if (!StillAt(current, run, gate)) return null;
            if (current.Decisions.TryGetValue(gate, out var held)) return DecisionAnswer(gate, held);

            return Record(current, gate, new GateDecision(reply.Decision, reply.Note, null, null, SequencerSteps.ByPerson, null, null, _clock.GetUtcNow()));
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// A fact gate (§26): reads the fact, and answers <c>cleared</c> once it holds no more. While
    /// it holds and the gate's <c>timeout</c> since the run reached it has run out, the run parks
    /// and a question asks the person whether to continue anyway — asked again at a later look
    /// when it could not be asked. A parked gate is cleared by its fact or by the person's
    /// Continue; a fact never counts as anyone's approval. Null while the fact holds inside its
    /// timeout. <paramref name="byWatch"/> marks a clear the parked-run watch made, which owes the
    /// run a resume session; a session's own wait never does, as that session is the resume.
    /// </summary>
    private async Task<JsonObject?> FactAnswerAsync(SequencerRun run, string gate, JsonObject gateObject, string kind, bool byWatch, CancellationToken cancellationToken)
    {
        var reading = await ReadFactAsync(run, kind, gateObject, fresh: byWatch, cancellationToken).ConfigureAwait(false);

        var parkedQuestion = run.Decisions.TryGetValue(gate, out var wasHeld) && wasHeld.Decision == SequencerSteps.Parked
            ? run.GateQuestions.GetValueOrDefault(gate)
            : null;

        var continueAnyway = !reading.Cleared && parkedQuestion is not null
            && await BestEffortAsync(() => _notices.ReadContinueAsync(parkedQuestion, cancellationToken)).ConfigureAwait(false) == true;

        JsonObject answer;
        string? moot = null;
        GateNotice? askToContinue = null;

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var current = Require(run.RunId);
            if (!StillAt(current, run, gate)) return null;

            var held = current.Decisions.GetValueOrDefault(gate);

            // Answered meanwhile — by another wait, or the watch: that answer stands, and a clear
            // this look did not make owes nobody a resume.
            if (held is not null && held.Decision != SequencerSteps.Parked) return byWatch ? null : DecisionAnswer(gate, held);

            var now = _clock.GetUtcNow();

            if (reading.Cleared || continueAnyway)
            {
                var cleared = reading.Cleared
                    ? new GateDecision(SequencerSteps.Cleared, reading.Reason, null, null, null, null, null, now)
                    : new GateDecision(SequencerSteps.Cleared, $"The person chose to continue anyway. {reading.Reason}", null, null, SequencerSteps.ByPerson, null, null, now);

                // Continue answered the question; a fact that cleared on its own makes it moot.
                if (current.GateQuestions.Remove(gate, out var question) && reading.Cleared) moot = question;
                if (byWatch && held is not null) current.ResumeDue = true;
                answer = Record(current, gate, cleared);
            }
            else if (held is not null)
            {
                // A parked gate whose question could not be asked is asked at this look.
                if (!current.GateQuestions.ContainsKey(gate)) askToContinue = ParkedNotice(current, gate, kind, held);
                answer = DecisionAnswer(gate, held);
            }
            else if (Timeout(gateObject) is { } timeout && current.GateReachedAt is { } reached && now - reached >= timeout)
            {
                var parked = new GateDecision(
                    SequencerSteps.Parked,
                    $"The {kind} gate held past its timeout of {timeout}: {reading.Reason}",
                    null, null, null, null, null, now);
                answer = Record(current, gate, parked);
                askToContinue = ParkedNotice(current, gate, kind, parked);
            }
            else
            {
                return null;
            }
        }
        finally
        {
            _gate.Release();
        }

        if (moot is not null) await BestEffortAsync(() => _notices.CloseAsync(moot, "The fact cleared.", cancellationToken)).ConfigureAwait(false);

        if (askToContinue is not null
            && await BestEffortAsync(() => _notices.AskToContinueAsync(askToContinue, cancellationToken)).ConfigureAwait(false) is { } asked)
        {
            var kept = false;

            await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                var current = Require(run.RunId);
                if (StillAt(current, run, gate) && current.GateQuestions.TryAdd(gate, asked))
                {
                    runs.Save(current);
                    kept = true;
                }
            }
            finally
            {
                _gate.Release();
            }

            if (!kept) await BestEffortAsync(() => _notices.CloseAsync(asked, "The run no longer waits on it.", cancellationToken)).ConfigureAwait(false);
        }

        return answer;
    }

    private static GateNotice ParkedNotice(SequencerRun run, string gate, string kind, GateDecision parked) =>
        new(run.RunId, run.Worktree, run.Repository, run.EntryId, gate, kind, parked.Note ?? $"The {kind} gate parked the run.", run.GateReachedAt);

    /// <summary>
    /// The parked-run watch (§2): looks again at every run parked on a fact gate, clears one
    /// whose fact cleared — or whose person said continue — and queues the session that resumes
    /// it, once per gate visit. A resume the queue could not take yet is asked again at the next
    /// look; one it refuses for good is noted on the run. One run that cannot be read never stops
    /// the others. Answers how many sessions it queued.
    /// </summary>
    public async Task<int> ResumeClearedAsync(CancellationToken cancellationToken = default)
    {
        var queued = 0;

        foreach (var open in runs.ListOpen())
        {
            try
            {
                if (await ResumeAsync(open, cancellationToken).ConfigureAwait(false)) queued++;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception)
            {
                // A run whose file went, or that cannot be written, waits for the next look.
            }
        }

        return queued;
    }

    private async Task<bool> ResumeAsync(SequencerRun open, CancellationToken cancellationToken)
    {
        if (open.Lane is null || open.ResumeQueuedAt is not null || !open.Decisions.TryGetValue(open.Current, out var held)) return false;

        if (held.Decision == SequencerSteps.Parked)
        {
            JsonObject gateObject;
            try
            {
                gateObject = RequireGate(open, open.Current);
            }
            catch (SequencerRefusal)
            {
                return false;
            }

            var kind = LaneWalker.GateKind(gateObject);
            if (!FactGates.Is(kind)) return false;

            if ((await FactAnswerAsync(open, open.Current, gateObject, kind, byWatch: true, cancellationToken).ConfigureAwait(false))?[SequencerSteps.Cleared] is null)
            {
                return false;
            }
        }
        else if (!(held.Decision == SequencerSteps.Cleared && open.ResumeDue))
        {
            return false;
        }

        ResumeOutcome outcome;
        if (open.EntryId is not { } entryId)
        {
            outcome = ResumeOutcome.Refused("The run pinned no entry, so no session can resume it.");
        }
        else
        {
            try
            {
                outcome = await _resumer.QueueResumeAsync(open.Repository, entryId, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception exception)
            {
                outcome = ResumeOutcome.Later($"The resume could not be queued: {exception.Message}");
            }
        }

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var current = Require(open.RunId);
            if (!StillAt(current, open, open.Current) || !current.ResumeDue) return false;

            current.ResumeNote = outcome.Note;
            if (outcome.Queued) current.ResumeQueuedAt = _clock.GetUtcNow();
            if (!outcome.TryAgain) current.ResumeDue = false;

            runs.Save(current);
            return outcome.Queued;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>The fact, read at most once per <see cref="SequencerWaitOptions.ReviewEvery"/>
    /// for one gate visit while a session waits on it — every second would read GitHub and every
    /// task as often — and always afresh for the watch.</summary>
    private async Task<FactReading> ReadFactAsync(SequencerRun run, string kind, JsonObject gateObject, bool fresh, CancellationToken cancellationToken)
    {
        var key = $"{run.RunId}@{run.GateReachedAt:O}";
        var now = _clock.GetUtcNow();
        if (!fresh && _factReadings.TryGetValue(key, out var last) && now - last.At < _wait.ReviewEvery) return last.Reading;

        var reading = await ReadFactOnceAsync(run, kind, gateObject, cancellationToken).ConfigureAwait(false);
        _factReadings[key] = (now, reading);
        return reading;
    }

    private async Task<FactReading> ReadFactOnceAsync(SequencerRun run, string kind, JsonObject gateObject, CancellationToken cancellationToken)
    {
        var request = new FactGateRequest(
            kind,
            run.RunId,
            run.Repository,
            run.Worktree,
            run.EntryId,
            gateObject["approvingReview"] is JsonValue value && value.TryGetValue<bool>(out var approving) && approving);

        return await BestEffortAsync(() => _facts.ReadAsync(request, cancellationToken)).ConfigureAwait(false)
            ?? FactReading.Holds($"The {kind} fact could not be read.");
    }

    /// <summary>The gate's <c>timeout</c>, an ISO 8601 duration such as <c>P3D</c>, or null when
    /// it has none or it does not read — the gate then holds until its fact clears.</summary>
    internal static TimeSpan? Timeout(JsonObject gate)
    {
        ArgumentNullException.ThrowIfNull(gate);

        if (gate["timeout"] is not JsonValue value || !value.TryGetValue<string>(out var text) || string.IsNullOrWhiteSpace(text)) return null;

        try
        {
            return System.Xml.XmlConvert.ToTimeSpan(text.Trim());
        }
        catch (FormatException)
        {
            return null;
        }
        catch (OverflowException)
        {
            return null;
        }
    }

    /// <summary>Whether <paramref name="current"/> still stands at <paramref name="gate"/> on the
    /// same visit <paramref name="seen"/> did.</summary>
    private static bool StillAt(SequencerRun current, SequencerRun seen, string gate) =>
        !current.Done && current.Current == gate && current.GateReachedAt == seen.GateReachedAt;

    private static GateNotice Notice(SequencerRun run, string step, JsonObject? gateObject, string kind, string fallback)
    {
        var text = Words(gateObject?["text"]) ?? Words(gateObject?["prompt"]) ?? fallback;
        return new GateNotice(run.RunId, run.Worktree, run.Repository, run.EntryId, step, kind, text, run.GateReachedAt);
    }

    private static string? Words(JsonNode? node) =>
        node is JsonValue value && value.TryGetValue<string>(out var text) && !string.IsNullOrWhiteSpace(text) ? text : null;

    /// <summary>The gate an <c>inform</c> step holds, or null when it cannot be read.</summary>
    private static JsonObject? InformGate(JsonObject configuration, SequencerRun run, string step) =>
        run.Lane is not null && LaneWalker.Lane(configuration, run.Lane)["steps"]?[step] is JsonObject found ? LaneWalker.Gate(found) : null;

    /// <summary>Runs a call into another context that must never stop the run: a failure reads
    /// as nothing.</summary>
    private static async Task<T?> BestEffortAsync<T>(Func<Task<T>> call)
    {
        try
        {
            return await call().ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception)
        {
            return default;
        }
    }

    private static async Task BestEffortAsync(Func<Task> call) =>
        _ = await BestEffortAsync(async () =>
        {
            await call().ConfigureAwait(false);
            return true;
        }).ConfigureAwait(false);


    /// <summary>
    /// The pause that holds <paramref name="run"/> at <c>next_step</c> (local ADR 0094 §27): its
    /// repository's, while the run is under way — one that ended, or stopped blocked, is held by
    /// nothing. Null when it runs on.
    /// </summary>
    private RepositoryPause? PauseOf(SequencerRun run) =>
        run.Done || run.BlockedAt is not null ? null : pauses?.Find(run.Repository);

    /// <summary>The <c>pause</c> gate as <c>next_step</c> answers it.</summary>
    private static JsonObject PauseGate(RepositoryPause paused) => new()
    {
        ["id"] = SequencerSteps.Pause,
        ["kind"] = SequencerSteps.Pause,
        ["cause"] = paused.Cause == PauseCause.FailuresInARow ? "failures-in-a-row" : "target-red",
        ["reason"] = paused.Reason,
    };

    private static JsonObject PauseCleared() => new()
    {
        ["gate"] = SequencerSteps.Pause,
        [SequencerSteps.Cleared] = true,
        ["note"] = "The repository is no longer paused.",
    };

    /// <summary>
    /// <c>decide_gate</c> on the <c>pause</c> gate: <c>approve</c> lifts a failures in a row
    /// pause, as the person's Resume on the Factory map does, and tells them so; a red target's
    /// pause lifts only once the target is green, so it — and any other decision — answers
    /// <c>held</c> with the reason. A repository not paused any more answers <c>cleared</c>.
    /// </summary>
    private async Task<JsonObject> DecidePauseAsync(string runId, string decision, string? note, CancellationToken cancellationToken)
    {
        var run = Require(runId);
        if (PauseOf(run) is not { } paused) return PauseCleared();

        if (decision == SequencerSteps.Approve
            && RepositoryPauseRules.APauseLiftsOnlyForItsOwnCause.Check((paused.Cause, PauseCause.FailuresInARow)))
        {
            // The check and the lift are one step in the store, so a red target's pause that
            // lands between them is never lifted here.
            if (pauses!.Resume(run.Repository, PauseCause.FailuresInARow, _clock.GetUtcNow()) is { } lifted)
            {
                await BestEffortAsync(() => _pauseNotices.ResumedAsync(lifted, cancellationToken)).ConfigureAwait(false);
            }

            if (PauseOf(run) is not { } still)
            {
                return new JsonObject
                {
                    ["gate"] = SequencerSteps.Pause,
                    ["decision"] = SequencerSteps.Approve,
                    ["note"] = note ?? "Resumed in the session's chat.",
                    ["by"] = SequencerSteps.BySession,
                };
            }

            paused = still;
        }

        return new JsonObject
        {
            ["gate"] = SequencerSteps.Pause,
            [SequencerSteps.Held] = true,
            ["note"] = paused.Cause == PauseCause.FailuresInARow
                ? $"{run.Repository} is paused: {paused.Reason} It runs on once the person resumes it."
                : $"{run.Repository} is paused: {paused.Reason} It runs on once {paused.Target} is green again.",
        };
    }

    private JsonObject Record(SequencerRun run, string gate, GateDecision decision)
    {
        run.Decisions[gate] = decision;
        runs.Save(run);
        _reviews.TryRemove(ReviewKey(run), out _);
        return DecisionAnswer(gate, decision);
    }

    private static string ReviewKey(SequencerRun run) => $"{run.RunId}@{run.GateReachedAt:O}";

    private static bool SameRepository(string a, string b) => string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);

    /// <summary>The run's level at this gate: the pinned one, or the repository's own when the
    /// person has lowered it since — a run never gains autonomy in flight.</summary>
    private AutonomyLevel EffectiveLevel(SequencerRun run)
    {
        var pinned = AutonomyLevels.Parse(run.Level) ?? AutonomyLevels.DefaultCeiling;
        return AutonomyLevels.InFlight(pinned, autonomy.Get(run.RepositoryAlias).Level);
    }

    /// <summary>The change's size where the run may pass Personal Validation as a small change,
    /// or null, which holds the gate: at Manual, where the configuration sets no
    /// <c>unlessSmall</c>, and for a change touching a path the repository's record protects.</summary>
    private async Task<ChangeSize?> SmallSizeAsync(SequencerRun run, CancellationToken cancellationToken)
    {
        if (!run.Configuration.Contains($"\"{SmallChange.Key}\"", StringComparison.Ordinal) || EffectiveLevel(run) < AutonomyLevel.Assisted) return null;

        var size = await workspace.ReadChangeSizeAsync(run.Worktree, run.TargetBranch, cancellationToken).ConfigureAwait(false);
        var guarded = autonomy.Get(run.RepositoryAlias).ProtectedPaths;

        return size is null || size.Paths.Any(path => guarded.Any(glob => GateConditions.Matches(glob, path))) ? null : size;
    }

    private async Task<GateDecision?> StandInAnswerAsync(SequencerRun run, CancellationToken cancellationToken)
    {
        var configuration = LaneWalker.Parse(run.Configuration);
        var record = run.WithPinnedPolicy(autonomy.Get(run.RepositoryAlias));
        var changed = await workspace.ReadChangedPathsAsync(run.Worktree, run.TargetBranch, cancellationToken).ConfigureAwait(false);

        // The reviewer is asked only once the switches and the run's own checks leave it to them.
        var verdict = StandIn.Evaluate(LaneWalker.Flow(configuration, run), record, changed, run.PhaseOutcomes, review: null);

        if (verdict.Outcome == StandInOutcome.Wait && changed is not null)
        {
            var key = ReviewKey(run);
            var now = _clock.GetUtcNow();
            StandInReview? review;

            if (_reviews.TryGetValue(key, out var last) && now - last.At < _wait.ReviewEvery)
            {
                review = last.Review;
            }
            else
            {
                review = await reviewer.ReviewAsync(
                    new StandInRequest(run.Repository, run.Worktree, run.RunId, run.EntryId, run.TargetBranch, changed),
                    cancellationToken).ConfigureAwait(false);
                _reviews[key] = (now, review);
            }

            verdict = StandIn.Evaluate(LaneWalker.Flow(configuration, run), record, changed, run.PhaseOutcomes, review);
        }

        return verdict.Outcome switch
        {
            StandInOutcome.Approve => new GateDecision(
                SequencerSteps.Approve, verdict.Reason, null, null, SequencerSteps.ByStandIn, verdict.Provider, verdict.Model, _clock.GetUtcNow()),
            StandInOutcome.Revise => new GateDecision(
                SequencerSteps.Revise, verdict.Reason, null, null, SequencerSteps.ByStandIn, verdict.Provider ?? "backlog", verdict.Model, _clock.GetUtcNow()),
            _ => null,
        };
    }

    /// <summary>
    /// A person's answer on the run's record, mapped onto the engine's decisions (local ADR 0094
    /// §26): Approve and Approve + follow-up to approve, Revise to revise, Reject to decline. Only
    /// an answer decided since the run reached the gate counts — an earlier round's does not —
    /// and a stand-in's answer the runner echoed onto the record, opening <c>by: stand-in</c> or
    /// <c>by: stand-in, delegated</c>, is no person's.
    /// </summary>
    internal static GateDecision? PersonAnswer(RunApproval? approval, DateTimeOffset? reachedAt)
    {
        if (approval?.DecidedAt is not { } decidedAt) return null;
        if (!SequencerRunRules.AnAnswerFromBeforeTheGateDoesNotCount.Check((decidedAt, reachedAt))) return null;
        if (approval.Note?.TrimStart().StartsWith("by: stand-in", StringComparison.OrdinalIgnoreCase) == true) return null;
        if (approval.Note?.TrimStart().StartsWith($"by: {SequencerSteps.ByProjectManager}", StringComparison.OrdinalIgnoreCase) == true) return null;

        // The question's choice says which of its four answers it was — Revise is recorded
        // rejected with the revise choice — and a desktop decision without one reads by itself.
        var decision = approval.Choice switch
        {
            RevisedChoice => SequencerSteps.Revise,
            RejectedChoice => SequencerSteps.Decline,
            ApprovedChoice or ApprovedFollowUpChoice => SequencerSteps.Approve,
            _ => approval.Decision switch
            {
                "approved" => SequencerSteps.Approve,
                "rejected" => SequencerSteps.Decline,
                _ => null,
            },
        };

        return decision is null
            ? null
            : new GateDecision(
                decision,
                approval.Note,
                approval.Choice,
                approval.FollowUpEntryId,
                SequencerSteps.ByPerson,
                null,
                null,
                decidedAt);
    }

    private static JsonObject DecisionAnswer(string gate, GateDecision decision)
    {
        var answer = new JsonObject { ["gate"] = gate };

        if (decision.Decision is SequencerSteps.Cleared or SequencerSteps.Parked)
        {
            answer[decision.Decision] = true;
            answer["note"] = decision.Note;
            return answer;
        }

        answer["decision"] = decision.Decision;
        answer["note"] = decision.Note;
        answer["choice"] = decision.Choice;
        answer["followUpEntryId"] = decision.FollowUpEntryId?.ToString("D");
        answer["by"] = decision.By;

        // The engine's shape for a delegated answer (local ADR 0094 §26): it has no `by` for a
        // project manager. One recorded without its queueing cannot claim the delegation.
        if (decision is { By: SequencerSteps.ByProjectManager, Queued: { } queued })
        {
            answer["by"] = SequencerSteps.ByStandIn;
            answer["delegated"] = new JsonObject
            {
                ["to"] = SequencerSteps.ByProjectManager,
                ["queued"] = queued.What,
                ["at"] = queued.ApprovedAt.ToString("O", CultureInfo.InvariantCulture),
            };
        }

        // The stand-in's reviewer, or what judged a project manager's decision.
        if (decision.By == SequencerSteps.ByStandIn
            || (decision.By == SequencerSteps.ByProjectManager && (decision.Provider is not null || decision.Model is not null)))
        {
            answer["provider"] = decision.Provider;
            answer["model"] = decision.Model;
        }

        return answer;
    }

    private SequencerRun Require(string runId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(runId);

        return runs.Find(runId)
            ?? throw new SequencerRefusal("sequencer.unknown_run", $"Backlog sequences no run '{runId}': start it with start_run and its configuration.");
    }

    private static JsonObject RequireGate(SequencerRun run, string gate)
    {
        if (run.Done || !string.Equals(run.Current, gate, StringComparison.Ordinal) || run.Lane is null)
        {
            throw new SequencerRefusal("sequencer.not_at_gate", $"The run does not stand at the gate '{gate}': call next_step.");
        }

        var configuration = LaneWalker.Parse(run.Configuration);
        var step = LaneWalker.Lane(configuration, run.Lane)["steps"]?[gate] as JsonObject;

        return (step is null ? null : LaneWalker.Gate(step))
            ?? throw new SequencerRefusal("sequencer.not_at_gate", $"The step '{gate}' is not a gate.");
    }

    /// <summary>
    /// The run's place as the runner reads it — the walker's answer as devbook's sequencer gives
    /// it — with Backlog's envelope beside it: the pinned facts, the stage index the run's own
    /// record gives the step (<c>stageIndex</c>, or <c>stageIndexes</c> in the pair's order for a
    /// pair, whose two answers stay as the sequencer gives them), and the steps this move passed
    /// over. While the repository is paused the answer is the <c>pause</c> gate.
    /// </summary>
    private async Task<JsonObject> AnswerAsync(SequencerRun run, IReadOnlyList<SkippedStep> skipped, bool? resumed, CancellationToken cancellationToken)
    {
        // A paused repository holds a run under way at the pause gate until it resumes; the
        // walker's place is kept and answered again then.
        var answer = PauseOf(run) is { } paused
            ? new JsonObject { ["gate"] = PauseGate(paused) }
            : LaneWalker.Describe(run, LaneWalker.Parse(run.Configuration));

        if (answer.ContainsKey("step") || answer.ContainsKey("together"))
        {
            var record = await records.ReadAsync(run.Worktree, run.RunId, cancellationToken).ConfigureAwait(false);
            var stages = record?.Stages ?? [];

            if (answer["together"] is JsonArray together)
            {
                answer["stageIndexes"] = new JsonArray([.. together.OfType<JsonObject>().Select(step => (JsonNode?)StageIndex(step, stages))]);
            }
            else
            {
                answer["stageIndex"] = StageIndex(answer, stages);
            }
        }

        answer["runId"] = run.RunId;
        answer["configuration"] = run.ConfigurationPath;
        answer["version"] = run.Version;
        answer["lane"] = run.Lane;
        answer["kind"] = run.Kind;
        answer["targetBranch"] = run.TargetBranch;
        answer["level"] = run.Level;
        answer["skipped"] = new JsonArray([.. skipped.Select(passed => (JsonNode)passed.ToAnswer())]);
        answer["skippedSoFar"] = new JsonArray([.. run.Skipped.Select(passed => (JsonNode)passed.ToAnswer())]);

        if (resumed is { } wasResumed) answer["resumed"] = wasResumed;

        return answer;
    }

    /// <summary>The index of the stage a step answer's phase reports under in the run's
    /// record, or null when the record names no such stage.</summary>
    private static int? StageIndex(JsonObject step, IReadOnlyList<string> stages)
    {
        var phase = step["phase"]?.GetValue<string>() ?? string.Empty;
        var colon = phase.IndexOf(':', StringComparison.Ordinal);
        var basePhase = colon > 0 ? phase[..colon] : phase;

        if (!StageNames.TryGetValue(basePhase, out var name)) return null;

        for (var index = 0; index < stages.Count; index++)
        {
            if (string.Equals(stages[index], name, StringComparison.OrdinalIgnoreCase)) return index;
        }

        return null;
    }
}

/// <summary>Reads the kind a run recorded into the words Scope picks a lane by.</summary>
public static class SequencerKinds
{
    /// <summary>The kind: a flow's own kind passes through; the surface's older change kinds
    /// read as their flow-code kind; anything else is null.</summary>
    public static string? FromChangeKind(string? changeKind) => changeKind?.Trim() switch
    {
        null or "" or "none" => null,
        "new-functionality" => "feature",
        "bug-fix" => "defect",
        "dependency-update" => "dependency",
        var kind => kind,
    };
}
