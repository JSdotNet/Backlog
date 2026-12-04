using System.Collections.Concurrent;
using System.Text.Json.Nodes;
using Backlog.Modules.Factory.Abstractions;
using Backlog.Modules.Factory.Autonomy;

namespace Backlog.Modules.Factory.Sequencing;

/// <summary>How long <c>wait_gate</c> holds one call, and how often it looks again.</summary>
/// <param name="MaxWait">At most this long per call; 50 seconds, as the session-request wait
/// route holds (local ADR 0079 §4).</param>
/// <param name="Poll">How often the answers are read again while waiting.</param>
/// <param name="ReviewEvery">How often the stand-in reviewer is asked again while its answer
/// leaves the gate waiting — the draft's checks still running.</param>
public sealed record SequencerWaitOptions(TimeSpan MaxWait, TimeSpan Poll, TimeSpan ReviewEvery)
{
    /// <summary>50 seconds, read again every second, the reviewer asked again each minute.</summary>
    public static SequencerWaitOptions Default { get; } = new(TimeSpan.FromSeconds(50), TimeSpan.FromSeconds(1), TimeSpan.FromMinutes(1));
}

/// <summary>
/// Backlog's answer to devbook's <c>delivery.sequencer@1</c> (local ADR 0079): it answers each
/// repository's configuration, pins what a run starts with, takes every edge, and holds every
/// gate. The MCP tools are a thin door onto it.
/// <para>
/// Nothing here writes an autonomy level: the record is read, and a run's level can only fall.
/// </para>
/// </summary>
public sealed class FactorySequencing(
    IFactoryConfigurations configurations,
    IFactoryAutonomy autonomy,
    ISequencerRunStore runs,
    IRunWorkspace workspace,
    IRunRecords records,
    IEntryStatusMover entries,
    IStandInReviewer reviewer,
    TimeProvider? clock = null,
    SequencerWaitOptions? wait = null)
{
    /// <summary>The stage a block reports under, by its phase id, as the flows name them.</summary>
    private static readonly Dictionary<string, string> StageNames = new(StringComparer.Ordinal)
    {
        ["phase-update-base"] = "Update Base",
        ["phase-scope"] = "Scope",
        ["phase-plan"] = "Plan",
        ["phase-implement"] = "Implement",
        ["phase-review"] = "Review",
        ["phase-build-test"] = "Build & Test",
        ["phase-verify"] = "Verify",
        ["phase-spec-check"] = "Spec Check",
        ["phase-drafting"] = "Drafting",
        ["phase-check-review"] = "Check Review",
        ["ready"] = "Ready",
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

    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private readonly SequencerWaitOptions _wait = wait ?? SequencerWaitOptions.Default;
    private readonly SemaphoreSlim _gate = new(1, 1);

    /// <summary>
    /// <c>get_configuration</c>: the repository's live configuration — its shared start, lanes,
    /// version — and the autonomy level and switches that apply, or null for <c>none</c>, on
    /// which a run follows the built-in order. Read-only: no level changes here.
    /// </summary>
    public JsonObject? GetConfiguration(string repositoryAlias)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(repositoryAlias);

        if (configurations.Get(repositoryAlias) is not { } record) return null;

        var live = LaneWalker.Parse(record.Live.Configuration);
        var held = autonomy.Get(repositoryAlias);

        return new JsonObject
        {
            ["configuration"] = repositoryAlias,
            ["version"] = record.Live.Number,
            ["start"] = live["start"]?.DeepClone(),
            ["entry"] = live["entry"]?.DeepClone(),
            ["lanes"] = live["lanes"]?.DeepClone(),
            ["ship"] = live["ship"]?.DeepClone(),
            ["autonomy"] = new JsonObject
            {
                ["level"] = AutonomyLevels.Name(held.Level),
                ["switches"] = new JsonObject
                {
                    ["protectedAreas"] = held.Switches.ProtectedAreas,
                    ["devbookChanges"] = held.Switches.DevbookChanges,
                    ["specApproval"] = held.Switches.SpecApproval,
                    ["spotCheck"] = $"{held.Switches.SpotCheckShare}%",
                },
            },
        };
    }

    /// <summary>
    /// <c>start_run</c>'s sequencing half: pins the live version and its text, the target branch,
    /// the entry and the effective level — the lower of the repository's level and the ceiling
    /// the worktree commits — and answers the pinned facts with the first step. A run already
    /// pinned answers what it pinned, so a resumed session reattaches.
    /// </summary>
    /// <exception cref="SequencerRefusal">The repository holds no configuration, or
    /// <paramref name="configuration"/> names another.</exception>
    public async Task<JsonObject> StartAsync(
        string worktree,
        string runId,
        string repository,
        string repositoryAlias,
        string configuration,
        Guid? entryId,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(worktree);
        ArgumentException.ThrowIfNullOrWhiteSpace(runId);
        ArgumentException.ThrowIfNullOrWhiteSpace(repositoryAlias);

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (runs.Find(runId) is { } pinned) return await AnswerAsync(pinned, [], resumed: true, cancellationToken).ConfigureAwait(false);

            if (!string.Equals(configuration, repositoryAlias, StringComparison.Ordinal))
            {
                throw new SequencerRefusal(
                    "sequencer.configuration_mismatch",
                    $"The configuration '{configuration}' is not the one get_configuration answers for {repository}: '{repositoryAlias}'.");
            }

            var record = configurations.Get(repositoryAlias)
                ?? throw new SequencerRefusal("sequencer.no_configuration", $"Backlog holds no factory configuration for {repository}: follow the built-in order.");

            var ceiling = AutonomyLevels.ReadCeiling(await workspace.ReadStackConfigAsync(worktree, cancellationToken).ConfigureAwait(false));
            var level = AutonomyLevels.Effective(autonomy.Get(repositoryAlias).Level, ceiling);
            var branches = await workspace.ReadBranchesAsync(worktree, cancellationToken).ConfigureAwait(false);

            var run = new SequencerRun
            {
                RunId = runId,
                Worktree = worktree,
                Repository = repository,
                RepositoryAlias = repositoryAlias,
                EntryId = entryId,
                Version = record.Live.Number,
                Configuration = record.Live.Configuration,
                Level = AutonomyLevels.Name(level),
                Ceiling = AutonomyLevels.Name(ceiling),
                TargetBranch = branches.TargetBranch,
                DefaultBranch = branches.DefaultBranch,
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
    /// configuration's <c>entry.onStart</c> once, and answers the next step with every gate it
    /// passed over as <c>skipped</c>.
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
            var facts = new GateFacts(run.TargetBranch, run.DefaultBranch, changed);

            var skipped = LaneWalker.Complete(run, configuration, step, outcome, kind, facts, _clock.GetUtcNow());

            if (!run.EntryMoved && run.EntryId is { } entryId && configuration["entry"]?["onStart"]?.GetValue<string>() is { } onStart)
            {
                // Once per run: a refusal is the lifecycle's, and the run goes on without it.
                _ = await entries.MoveAsync(entryId, onStart, cancellationToken).ConfigureAwait(false);
                run.EntryMoved = true;
            }

            runs.Save(run);
            return await AnswerAsync(run, skipped, resumed: null, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// <c>wait_gate</c>: holds until the gate the run stands at has an answer, at most
    /// <see cref="SequencerWaitOptions.MaxWait"/>. The first answer wins: one recorded in chat
    /// through <c>decide_gate</c>, a person's through the Personal Validation question or at the
    /// desktop, or — at an effective Factory or Dark — the stand-in's. Answers
    /// <c>{ decision, note, choice, followUpEntryId, by }</c>, or <c>{ pending: true }</c> when
    /// nothing answered yet, on which the runner calls again.
    /// </summary>
    public async Task<JsonObject> WaitGateAsync(string runId, string gate, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(gate);

        var deadline = _clock.GetUtcNow() + _wait.MaxWait;

        while (true)
        {
            if (await TryAnswerGateAsync(runId, gate, cancellationToken).ConfigureAwait(false) is { } answer) return answer;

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
    /// decided.
    /// </summary>
    public async Task<JsonObject> DecideGateAsync(string runId, string gate, string decision, string? note, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(gate);
        ArgumentException.ThrowIfNullOrWhiteSpace(decision);

        if (decision is not (SequencerSteps.Approve or SequencerSteps.Revise or SequencerSteps.Decline))
        {
            throw new SequencerRefusal("sequencer.unknown_decision", $"'{decision}' is not a decision: approve, revise or decline.");
        }

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var run = Require(runId);
            var gateObject = RequireGate(run, gate);
            var kind = LaneWalker.GateKind(gateObject);

            if (kind is not (SequencerSteps.PersonalValidation or "approval"))
            {
                // A notification ask is held by a later change; until then wait_gate parks it.
                throw new SequencerRefusal("sequencer.not_a_decision", $"The gate '{gate}' is a {kind} gate, which Backlog does not take a decision on.");
            }

            if (run.Decisions.TryGetValue(gate, out var held)) return DecisionAnswer(gate, held);

            var recorded = new GateDecision(decision, note, null, null, SequencerSteps.BySession, null, null, _clock.GetUtcNow());
            run.Decisions[gate] = recorded;
            runs.Save(run);

            if (kind == SequencerSteps.PersonalValidation && decision != SequencerSteps.Revise)
            {
                await records.RecordApprovalAsync(
                    run.Worktree,
                    run.RunId,
                    decision == SequencerSteps.Approve ? "approved" : "rejected",
                    note ?? "Decided in the session's chat.",
                    cancellationToken).ConfigureAwait(false);
            }

            return DecisionAnswer(gate, recorded);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>One look at the gate's answers; null when none has come.</summary>
    private async Task<JsonObject?> TryAnswerGateAsync(string runId, string gate, CancellationToken cancellationToken)
    {
        SequencerRun run;

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            run = Require(runId);
            var gateObject = RequireGate(run, gate);
            var kind = LaneWalker.GateKind(gateObject);

            if (run.Decisions.TryGetValue(gate, out var held)) return DecisionAnswer(gate, held);

            if (kind is not (SequencerSteps.PersonalValidation or "approval"))
            {
                // A notification ask and the fact gates are held at run time by a later change;
                // until then the run parks, as an unattended gate does, rather than waiting on
                // something nothing watches.
                var parked = new GateDecision(
                    SequencerSteps.Parked,
                    $"Backlog does not hold {kind} gates yet, so the run parks here.",
                    null, null, null, null, null, _clock.GetUtcNow());
                run.Decisions[gate] = parked;
                runs.Save(run);
                return DecisionAnswer(gate, parked);
            }

            // Both decision gates take the person's answer on the run's record (§5); only
            // Personal Validation has a stand-in.
            var record = await records.ReadAsync(run.Worktree, run.RunId, cancellationToken).ConfigureAwait(false);
            if (PersonAnswer(record?.Approval, run.GateReachedAt) is { } person) return Record(run, gate, person);

            if (kind != SequencerSteps.PersonalValidation || EffectiveLevel(run) < AutonomyLevel.Factory) return null;
        }
        finally
        {
            _gate.Release();
        }

        // The stand-in reads git and asks a reviewer on another provider: both slow, so outside
        // the lock every other run's step waits on.
        if (await StandInAnswerAsync(run, cancellationToken).ConfigureAwait(false) is not { } standIn) return null;

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            // The run may have moved, or been answered, while the stand-in was asked.
            var current = Require(runId);
            if (current.Done || current.Current != gate || current.GateReachedAt != run.GateReachedAt) return null;
            if (current.Decisions.TryGetValue(gate, out var held)) return DecisionAnswer(gate, held);

            return Record(current, gate, standIn);
        }
        finally
        {
            _gate.Release();
        }
    }

    private JsonObject Record(SequencerRun run, string gate, GateDecision decision)
    {
        run.Decisions[gate] = decision;
        runs.Save(run);
        _reviews.TryRemove(ReviewKey(run), out _);
        return DecisionAnswer(gate, decision);
    }

    private static string ReviewKey(SequencerRun run) => $"{run.RunId}@{run.GateReachedAt:O}";

    /// <summary>The run's level at this gate: the pinned one, or the repository's own when the
    /// person has lowered it since — a run never gains autonomy in flight.</summary>
    private AutonomyLevel EffectiveLevel(SequencerRun run)
    {
        var pinned = AutonomyLevels.Parse(run.Level) ?? AutonomyLevels.DefaultCeiling;
        var now = autonomy.Get(run.RepositoryAlias).Level;
        return now < pinned ? now : pinned;
    }

    private async Task<GateDecision?> StandInAnswerAsync(SequencerRun run, CancellationToken cancellationToken)
    {
        var configuration = LaneWalker.Parse(run.Configuration);
        var record = autonomy.Get(run.RepositoryAlias);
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
    /// A person's answer on the run's record, mapped onto the engine's decisions (local ADR 0079
    /// §5): Approve and Approve + follow-up to approve, Revise to revise, Reject to decline. Only
    /// an answer decided since the run reached the gate counts — an earlier round's does not —
    /// and a stand-in's answer the runner echoed onto the record is no person's.
    /// </summary>
    internal static GateDecision? PersonAnswer(RunApproval? approval, DateTimeOffset? reachedAt)
    {
        if (approval?.DecidedAt is not { } decidedAt) return null;
        if (reachedAt is { } since && decidedAt < since) return null;
        if (approval.Note?.TrimStart().StartsWith("by: stand-in", StringComparison.OrdinalIgnoreCase) == true) return null;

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

        if (decision.By == SequencerSteps.ByStandIn)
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

    /// <summary>The run's place as the runner reads it, with the pinned facts, the stage index
    /// the run's own record gives the step, and the gates this move passed over.</summary>
    private async Task<JsonObject> AnswerAsync(SequencerRun run, IReadOnlyList<SkippedGate> skipped, bool? resumed, CancellationToken cancellationToken)
    {
        var configuration = LaneWalker.Parse(run.Configuration);
        var answer = LaneWalker.Describe(run, configuration);

        if (answer.ContainsKey("step") || answer.ContainsKey("together"))
        {
            var record = await records.ReadAsync(run.Worktree, run.RunId, cancellationToken).ConfigureAwait(false);
            var stages = record?.Stages ?? [];

            foreach (var step in answer["together"] is JsonArray together ? together.OfType<JsonObject>() : [answer])
            {
                var phase = step["phase"]?.GetValue<string>() ?? string.Empty;
                var colon = phase.IndexOf(':', StringComparison.Ordinal);
                var basePhase = colon > 0 ? phase[..colon] : phase;

                if (!StageNames.TryGetValue(basePhase, out var name)) continue;

                for (var index = 0; index < stages.Count; index++)
                {
                    if (!string.Equals(stages[index], name, StringComparison.OrdinalIgnoreCase)) continue;

                    step["stageIndex"] = index;
                    break;
                }
            }
        }

        answer["runId"] = run.RunId;
        answer["configuration"] = run.RepositoryAlias;
        answer["version"] = run.Version;
        answer["lane"] = run.Lane;
        answer["kind"] = run.Kind;
        answer["targetBranch"] = run.TargetBranch;
        answer["level"] = run.Level;
        answer["skipped"] = new JsonArray([.. skipped.Select(Skipped)]);
        answer["skippedSoFar"] = new JsonArray([.. run.Skipped.Select(Skipped)]);

        if (resumed is { } wasResumed) answer["resumed"] = wasResumed;

        return answer;
    }

    private static JsonObject Skipped(SkippedGate gate) => new()
    {
        ["step"] = gate.Step,
        ["gate"] = gate.Gate,
        ["condition"] = gate.Condition,
        ["reason"] = gate.Reason,
    };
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
