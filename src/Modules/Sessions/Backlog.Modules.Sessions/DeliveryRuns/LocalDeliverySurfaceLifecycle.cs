using Backlog.Modules.Sessions.DeliveryRuns;
using Backlog.Modules.Sessions.Extensions;
using Backlog.Modules.Sessions.FileSystem;
using Backlog.Modules.Sessions.GitHub;
using Backlog.Modules.Sessions.Mcp;
using Backlog.Modules.Sessions.Storage;
using Backlog.Modules.Sessions.Subjects;
using Backlog.Modules.Sessions.Sync;
using Backlog.Modules.Sessions.Transcripts;
using System.Globalization;
using System.Text.Json.Nodes;
using Backlog.Modules.Devbook.Contracts;
using Backlog.Modules.Notifications.Contracts;
using Backlog.Modules.Sessions.Contracts;
using Backlog.SharedKernel;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

using JSdotNet.Domain.Rules;

namespace Backlog.Modules.Sessions.DeliveryRuns;

/// <summary>
/// The <c>delivery.surface.lifecycle@1</c> capability over the run files under this
/// machine's profile. Writes go through <see cref="DeliveryRunStore"/>; <c>list_runs</c>
/// and <c>get_run</c> read back through <see cref="DeliveryRunReader"/>, the pane's reader,
/// rather than projecting what was just written, so the two answers cannot drift.
/// </summary>
internal sealed class LocalDeliverySurfaceLifecycle : IDeliverySurfaceLifecycle
{
    /// <summary>
    /// Starting a run for a skill that has a run in progress in the same worktree continues
    /// that run rather than opening a second
    /// (<c>.devbook/domain/sessions/domain.invariants.md#delivery-run-recording</c>, local ADR
    /// 0079). The effect is the reattach in <see cref="StartRunAsync"/>; a finished run is
    /// never one <see cref="LiveRunAsync"/> finds.
    /// </summary>
    internal static readonly Effect StartingARunUnderWayReattaches =
        Rule.Effect("sessions.delivery-run-recording.starting-a-run-under-way-reattaches");

    /// <summary>A session that picks a run back up is appended to the sessions the run
    /// names, beside the one that started it, and once only. The effect is the append in
    /// <see cref="WithSession"/>.</summary>
    internal static readonly Effect APickedUpRunAddsItsSession =
        Rule.Effect("sessions.delivery-run-recording.a-picked-up-run-adds-its-session");

    /// <summary>An update to a stage index outside the list fixed when the run began is
    /// refused, never ignored, in <see cref="UpdateStageAsync"/>, as the <see cref="Error"/>
    /// this guard enforces. The MCP tool relays it as the
    /// <see cref="ArgumentOutOfRangeException"/> on <c>stageIndex</c> it always published.</summary>
    internal static readonly Guard<(int Index, int Count, string RunId)> AStageOutsideTheListIsRefused =
        Rule.Guard<(int Index, int Count, string RunId)>(
            "sessions.delivery-run-recording.a-stage-outside-the-list-is-refused",
            stage => stage.Index >= 0 && stage.Index < stage.Count,
            stage => $"Run '{stage.RunId}' has {stage.Count} stage(s); there is no stage {stage.Index}.");

    /// <summary>Starting a run with a trigger the delivery engine does not name
    /// (<see cref="DeliveryRunTriggers.All"/>) is refused, in <see cref="StartRunAsync"/>, as
    /// the <see cref="Error"/> this guard enforces; the MCP tool relays it as the
    /// <see cref="ArgumentException"/> on <c>trigger</c> it always published.</summary>
    internal static readonly Guard<string?> AnUnknownTriggerIsRefused =
        Rule.Guard<string?>(
            "sessions.delivery-run-recording.an-unknown-trigger-is-refused",
            trigger => trigger is null || DeliveryRunTriggers.All.Contains(trigger, StringComparer.Ordinal),
            trigger => $"'{trigger}' is not a trigger. Use one of: {string.Join(", ", DeliveryRunTriggers.All)}.");

    /// <summary>A stage is moved only to a status a caller may ask for
    /// (<see cref="DeliveryStageStatuses.Requestable"/>); any other word — <c>pending</c>,
    /// which only a start writes, among them — is refused in <see cref="UpdateStageAsync"/>,
    /// as the <see cref="Error"/> this guard enforces. The MCP tool relays it as the
    /// <see cref="ArgumentException"/> on <c>status</c> it always published.</summary>
    internal static readonly Guard<string> AnUnknownStageStatusIsRefused =
        Rule.Guard<string>(
            "sessions.delivery-run-recording.an-unknown-stage-status-is-refused",
            status => DeliveryStageStatuses.Requestable.Contains(status, StringComparer.Ordinal),
            status => $"'{status}' is not a stage status. Use one of: {string.Join(", ", DeliveryStageStatuses.Requestable)}.");

    /// <summary>A run's trigger, schedule and repository are written once: a reattach fills
    /// in only those an earlier start left out. The guard is asked per field in
    /// <see cref="WithOrigin"/>, with what the run already records.</summary>
    internal static readonly Guard<string?> WhatStartedARunIsNeverRewritten =
        Rule.Guard<string?>(
            "sessions.delivery-run-recording.what-started-a-run-is-never-rewritten",
            recorded => recorded is not { Length: > 0 },
            recorded => $"The run already records '{recorded}'.");

    /// <summary>A run finishes only on <c>done</c>, <c>blocked</c>, <c>parked</c> or
    /// <c>cancelled</c> (<see cref="DeliveryRunStatuses"/>); any other word is refused in
    /// <see cref="FinishRunAsync"/>, as the <see cref="Error"/> this guard enforces; the MCP
    /// tool relays it as the <see cref="ArgumentException"/> on <c>status</c> it always
    /// published. A start writes <see cref="DeliveryRunStatuses.InProgress"/> and nothing
    /// else.</summary>
    internal static readonly Guard<string> ARecordedRunIsWrittenInOneStatusVocabulary =
        Rule.Guard<string>(
            "sessions.delivery-run-recording.one-status-vocabulary",
            DeliveryRunStatuses.IsFinal,
            status => $"'{status}' is not a status a run can finish on. Use one of: {string.Join(", ", DeliveryRunStatuses.All.Where(DeliveryRunStatuses.IsFinal))}.");

    private readonly DeliveryRunStore _store;
    private readonly DeliveryRunReader _reader;
    private readonly ISessionsSurfaceActivator? _shell;
    private readonly IDevbookSyncVerdicts? _verdicts;
    private readonly Func<NotificationPublishing?>? _notifications;
    private readonly ILogger _logger;
    private readonly ISessionRepositoryResolver? _repositories;
    private readonly Func<ISessionPullRequestStates?>? _pullRequests;
    private readonly TimeProvider _clock;
    private readonly DeliveryRunWrites _writes;
    private readonly Func<IDeliveryRunSequencer?>? _sequencer;

    /// <summary>What a host composes: the dashboards' folders, this device's identity, and
    /// each optional collaborator — the window, the chapter verdict store, Notifications,
    /// the clone resolver, pull request states, the Sessions pane's change signal and the
    /// sequencer that holds a gate for a project manager — null where the host composed none.
    /// The clock is the system's unless a test passes one.</summary>
    internal LocalDeliverySurfaceLifecycle(
        IDeviceIdentitySource identity,
        ISessionsSurfaceActivator? shell = null,
        IDevbookSyncVerdicts? verdicts = null,
        Func<NotificationPublishing?>? notifications = null,
        ILogger? logger = null,
        ISessionRepositoryResolver? repositories = null,
        Func<ISessionPullRequestStates?>? pullRequests = null,
        TimeProvider? clock = null,
        IDeliveryRunChangeSignal? changes = null,
        Func<IDeliveryRunSequencer?>? sequencer = null)
        : this(
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude"),
            IdOf(identity),
            identity.Current.Name,
            shell,
            verdicts,
            notifications,
            logger,
            repositories,
            pullRequests,
            clock,
            changes,
            sequencer)
    {
    }

    /// <summary>Every input named, so the writing can be tested against a fixture —
    /// the shape <see cref="LocalDeliveryRunSource"/> has, for the same reason.</summary>
    internal LocalDeliverySurfaceLifecycle(
        string home,
        string environmentId,
        string environment,
        ISessionsSurfaceActivator? shell = null,
        IDevbookSyncVerdicts? verdicts = null,
        Func<NotificationPublishing?>? notifications = null,
        ILogger? logger = null,
        ISessionRepositoryResolver? repositories = null,
        Func<ISessionPullRequestStates?>? pullRequests = null,
        TimeProvider? clock = null,
        IDeliveryRunChangeSignal? changes = null,
        Func<IDeliveryRunSequencer?>? sequencer = null)
    {
        _store = new DeliveryRunStore(home);
        _reader = new DeliveryRunReader(home, environmentId, environment);
        _shell = shell;
        _verdicts = verdicts;
        _notifications = notifications;
        _logger = logger ?? NullLogger.Instance;
        _repositories = repositories;
        _pullRequests = pullRequests;
        _clock = clock ?? TimeProvider.System;
        _writes = new DeliveryRunWrites(_store, changes);
        _sequencer = sequencer;
    }

    /// <summary>The signal this lifecycle raises, so the registration can be shown to hand
    /// it the one every window listens on.</summary>
    internal IDeliveryRunChangeSignal? Changes => _writes.Changes;

    private static string IdOf(IDeviceIdentitySource identity)
    {
        ArgumentNullException.ThrowIfNull(identity);

        return identity.Current.Id.ToString();
    }

    public async Task<DeliverySurfaceOpened> OpenDashboardAsync(CancellationToken cancellationToken = default)
    {
        var activation = _shell is null
            ? DeliverySurfaceActivation.Unattached
            : await _shell.ActivateAsync(cancellationToken).ConfigureAwait(false);

        // No URL, in any branch. The engine's reporting contract asks a surface to be
        // surfaced — inline where the host renders it, as a link otherwise — and this
        // host renders it inline by being the application. A caller that was handed an
        // address here would open a second window onto the thing it is already talking
        // to.
        return new DeliverySurfaceOpened(activation, activation switch
        {
            DeliverySurfaceActivation.Available =>
                "Backlog is open; this run appears in its Sessions pane as it is recorded. The window is left where the person has it.",
            DeliverySurfaceActivation.Disabled =>
                "Backlog is open but the Sessions area is switched off in Settings, so the run is recorded without a pane to watch it in.",
            _ =>
                "Backlog is not showing a window, so there is nothing to bring forward; the run is recorded and appears in the Sessions pane when it is opened."
        });
    }

    public async Task<Result<DeliveryRunStarted>> StartRunAsync(
        string worktree,
        string skillId,
        string title,
        IReadOnlyList<string> stages,
        string? changeKind = null,
        string? sessionId = null,
        string? trigger = null,
        string? schedule = null,
        string? repository = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(skillId);
        ArgumentNullException.ThrowIfNull(stages);

        if (AnUnknownTriggerIsRefused.Enforce(trigger) is Failure { Error: var refused })
        {
            return refused;
        }

        // Reattach before starting. The engine calls start_run on every session that
        // picks the work back up, and a second file for the same skill in the same
        // worktree would not be a second run — it would be the same run, listed twice,
        // with the stages split between the two.
        var live = StartingARunUnderWayReattaches.Apply(
            (JsonObject?)null,
            await LiveRunAsync(worktree, skillId, cancellationToken).ConfigureAwait(false),
            static (_, found) => found);

        if (live is { } resumed)
        {
            var id = Text(resumed, "id")!;

            // A session picking the run back up — a handoff — is one more session that
            // drove it. Appended, never replacing the one that started it; re-read under
            // the gate, because the listing above was read without it.
            using (await _store.LockAsync(worktree, id, cancellationToken).ConfigureAwait(false))
            {
                resumed = await _store.ReadAsync(worktree, id, cancellationToken).ConfigureAwait(false) ?? resumed;

                var changed = WithSession(resumed, sessionId);

                changed |= WithOrigin(resumed, trigger, schedule, repository);

                if (changed)
                {
                    resumed["updatedAt"] = Now();
                    await WriteAsync(worktree, id, resumed, cancellationToken).ConfigureAwait(false);
                }
            }

            return new DeliveryRunStarted(id, Resumed: true, SessionTitle(resumed));
        }

        var runId = NewRunId();
        var now = Now();

        var run = new JsonObject
        {
            ["id"] = runId,
            ["skillId"] = skillId,
            ["title"] = string.IsNullOrWhiteSpace(title) ? skillId : title,
            ["status"] = DeliveryRunStatuses.InProgress,
            ["changeKind"] = changeKind,
            ["approval"] = new JsonObject
            {
                ["personalValidation"] = null,
                ["decidedAt"] = null,
                ["note"] = null
            },
            ["originalPrompt"] = string.Empty,
            ["promptHistory"] = new JsonArray(),
            ["githubIssue"] = null,
            ["startedAt"] = now,
            ["updatedAt"] = now,

            // The whole list at once, every stage pending. A surface that grew its
            // stage list one call at a time could never show what is still to come,
            // and update_stage addressing a stage by index only means anything
            // against a list that was fixed when the run began.
            ["stages"] = new JsonArray([.. stages.Select(Pending)]),
            ["summary"] = string.Empty,
            ["sessionIds"] = new JsonArray()
        };

        WritePhaseDoneCounts(run);

        WithSession(run, sessionId);
        WithOrigin(run, trigger, schedule, repository);

        await WriteAsync(worktree, runId, run, cancellationToken).ConfigureAwait(false);

        return new DeliveryRunStarted(runId, Resumed: false, SessionTitle(run));
    }

    /// <summary>Adds a session id to the run's <c>sessionIds</c> when it is not there
    /// yet, and says whether anything changed.</summary>
    private static bool WithSession(JsonObject run, string? sessionId)
    {
        if (string.IsNullOrWhiteSpace(sessionId)) return false;

        if (run["sessionIds"] is not JsonArray ids)
        {
            run["sessionIds"] = ids = new JsonArray();
        }

        if (ids.Any(id => string.Equals(id?.GetValue<string>(), sessionId, StringComparison.Ordinal))) return false;

        var count = ids.Count;
        APickedUpRunAddsItsSession.Apply(ids, sessionId, static (named, session) => named.Add(session));

        return ids.Count != count;
    }

    /// <summary>
    /// Writes what started the run — the trigger, the schedule, the repository — where
    /// the run does not say yet, and says whether anything changed.
    /// <para>
    /// Only where absent, so a reattach fills in what an earlier start left out and never
    /// rewrites what it said: a scheduled run a person picks back up was still fired by
    /// its schedule. A field stays out of the file while unknown, as it is on every run
    /// from before the argument existed, so the reader treats both alike.
    /// </para>
    /// </summary>
    private static bool WithOrigin(JsonObject run, string? trigger, string? schedule, string? repository)
    {
        var changed = false;

        foreach (var (name, value) in new[] { ("trigger", trigger), ("schedule", schedule), ("repo", repository) })
        {
            if (string.IsNullOrWhiteSpace(value) || !WhatStartedARunIsNeverRewritten.Check(Text(run, name))) continue;

            run[name] = value.Trim();
            changed = true;
        }

        return changed;
    }

    public async Task RecordPromptAsync(
        string worktree,
        string runId,
        string prompt,
        string? kind = null,
        string? label = null,
        CancellationToken cancellationToken = default)
    {
        using var held = await HoldAsync(worktree, runId, cancellationToken).ConfigureAwait(false);
        var run = await RequiredAsync(worktree, runId, cancellationToken).ConfigureAwait(false);

        var history = run["promptHistory"] as JsonArray;

        if (history is null)
        {
            history = [];
            run["promptHistory"] = history;
        }

        var first = history.Count == 0;

        history.Add(new JsonObject
        {
            ["kind"] = kind ?? (first ? "initial" : "follow-up"),
            ["label"] = label ?? (first ? "Initial prompt" : $"Prompt {history.Count + 1}"),
            ["prompt"] = prompt,
            ["createdAt"] = Now()
        });

        // The first prompt is also the run's originalPrompt, which is not bookkeeping:
        // it is the field the reader scans for a Backlog plan-item marker, and so the
        // only reason a run ever links back to the entry it was started from.
        if (first) run["originalPrompt"] = prompt;

        await SaveAsync(worktree, runId, run, cancellationToken).ConfigureAwait(false);
    }

    public async Task SetRunContextAsync(
        string worktree,
        string runId,
        string? changeKind = null,
        string? approval = null,
        string? approvalNote = null,
        string? model = null,
        JsonObject? runContext = null,
        CancellationToken cancellationToken = default)
    {
        using var held = await HoldAsync(worktree, runId, cancellationToken).ConfigureAwait(false);
        var run = await RequiredAsync(worktree, runId, cancellationToken).ConfigureAwait(false);

        // Every argument absent leaves what was there. This is called once per fact as
        // the run learns it — the change kind in Stage 0, the approval at each gate,
        // the model when it resolves — and a call that nulled the two it was not about
        // would erase the gate decision every time the model was recorded.
        if (changeKind is not null) run["changeKind"] = changeKind;

        if (approval is not null || approvalNote is not null)
        {
            if (run["approval"] is not JsonObject decided)
            {
                decided = [];
                run["approval"] = decided;
            }

            if (approval is not null)
            {
                decided["personalValidation"] = approval;
                decided["decidedAt"] = Now();

                // A decision taken here is no notification's answer: what an earlier
                // answer chose, and the follow-up it filed, do not describe it.
                decided.Remove("choice");
                decided.Remove("followUpEntryId");
            }

            if (approvalNote is not null) decided["note"] = approvalNote;
        }

        if (model is not null)
        {
            if (run["tokenUsage"] is not JsonObject usage)
            {
                usage = [];
                run["tokenUsage"] = usage;
            }

            // The models list and nothing else. The rest of tokenUsage is measured
            // consumption, which a tool call cannot report: it arrives from the
            // session's hooks through DeliveryRunTelemetry, and a run whose session
            // forwards none keeps it empty. An absent bucket reads as zero, which is
            // true; an invented one would not be.
            var models = usage["models"] as JsonArray;

            if (models is null)
            {
                models = [];
                usage["models"] = models;
            }

            if (!models.Any(known => known is JsonValue text && text.TryGetValue<string>(out var seen) && string.Equals(seen, model, StringComparison.Ordinal)))
            {
                models.Add(model);
            }
        }

        if (runContext is not null)
        {
            if (run["runContext"] is not JsonObject kept)
            {
                kept = [];
                run["runContext"] = kept;
            }

            // One level deep, as the collector merges it: a key the call names is
            // replaced whole, never merged into. The phase map arrives resolved, and
            // a stale phase left over from an earlier map would describe a binding
            // the run does not have. Cloned because a node belongs to one parent, and
            // the caller's object is still the caller's.
            foreach (var (key, value) in runContext)
            {
                kept[key] = value?.DeepClone();
            }
        }

        await SaveAsync(worktree, runId, run, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<DeliveryStageUpdated>> UpdateStageAsync(
        string worktree,
        string runId,
        int stageIndex,
        string status,
        string? output = null,
        IReadOnlyList<DeliveryStageLink>? links = null,
        IReadOnlyList<DeliveryScenario>? scenarios = null,
        DeliveryMonitoring? monitoring = null,
        JsonObject? execution = null,
        IReadOnlyList<DeliveryScenarioEvidence>? evidence = null,
        CancellationToken cancellationToken = default)
    {
        if (AnUnknownStageStatusIsRefused.Enforce(status) is Failure { Error: var unknown })
        {
            return unknown;
        }

        // Read before the run's gate: the sequencer takes a lock of its own, and holds it while
        // it writes a decision onto this run.
        var heldUntil = await ProjectManagerHoldAsync(worktree, runId, stageIndex, status, cancellationToken).ConfigureAwait(false);

        using var held = await HoldAsync(worktree, runId, cancellationToken).ConfigureAwait(false);
        var run = await RequiredAsync(worktree, runId, cancellationToken).ConfigureAwait(false);
        var stages = run["stages"] as JsonArray ?? [];

        // Out of range is refused rather than ignored. A caller that is one stage off
        // is reporting the wrong stage for the rest of the run, and a silent no-op
        // leaves it doing that with a surface that looks merely stalled.
        if (AStageOutsideTheListIsRefused.Enforce((stageIndex, stages.Count, runId)) is Failure { Error: var outside })
        {
            return outside;
        }

        if (stages[stageIndex] is not JsonObject stage)
        {
            stage = Pending($"Stage {stageIndex + 1}");
            stages[stageIndex] = stage;
        }

        var now = Now();
        var done = string.Equals(status, DeliveryStageStatuses.Done, StringComparison.Ordinal);
        var doneCount = Count(stage, "doneCount") + (done ? 1 : 0);
        var previousStatus = Text(stage, "status");

        stage["status"] = status;
        stage["updatedAt"] = now;
        stage["doneCount"] = doneCount;

        if (output is not null) stage["output"] = output;

        if (string.Equals(status, DeliveryStageStatuses.InProgress, StringComparison.Ordinal))
        {
            // A stage from an older run file may have started before without recording when;
            // stamping this pass as its first would be false, so it keeps none.
            if (Text(stage, "firstStartedAt") is null && Text(stage, "startedAt") is null && doneCount == 0)
            {
                stage["firstStartedAt"] = now;
            }

            // Restamped on every pass, not only the first. A stage repeated after
            // requested changes is a new attempt, and a duration measured from the
            // first attempt would report the wait for the gate as time spent working.
            stage["startedAt"] = now;
            stage["completedAt"] = null;
            stage["durationMs"] = null;
        }
        else
        {
            stage["completedAt"] = now;
            stage["durationMs"] = Elapsed(Text(stage, "startedAt"), now);
        }

        if (links is not null)
        {
            stage["links"] = new JsonArray([.. links.Select(link => (JsonNode)new JsonObject
            {
                ["label"] = link.Label,
                ["url"] = link.Url,
                ["description"] = link.Description
            })]);
        }

        if (scenarios is not null)
        {
            stage["scenarios"] = new JsonArray([.. scenarios.Select(scenario => (JsonNode)new JsonObject
            {
                ["name"] = scenario.Name,
                ["status"] = scenario.Status,
                ["notes"] = scenario.Notes,
                ["evidence"] = new JsonArray([.. (scenario.Evidence ?? []).Select(path => (JsonNode)JsonValue.Create(path)!)])
            })]);
        }

        if (evidence is not null)
        {
            stage["evidence"] = new JsonArray([.. evidence.Select(part => (JsonNode)new JsonObject
            {
                ["stem"] = part.Stem,
                ["part"] = part.Part,
                ["outcome"] = part.Outcome,
                ["runAt"] = part.RunAt
            })]);
        }

        if (monitoring is not null)
        {
            stage["monitoring"] = new JsonObject
            {
                ["summary"] = monitoring.Summary,
                ["findings"] = new JsonArray([.. (monitoring.Findings ?? []).Select(finding => (JsonNode)JsonValue.Create(finding)!)])
            };
        }

        // Replaced whole rather than merged, unlike the run context: an execution
        // describes one pass of the stage, and a re-run delegated to another agent is
        // a different pass rather than an amendment to the first.
        if (execution is not null) stage["execution"] = execution.DeepClone();

        // The gate asks the person in a notification on its first report with a handoff —
        // unless the sequencer holds it for the project manager — or closes the question once
        // the gate moved on at the desktop, recorded on the run in the same write. What this
        // call passes, not what the stage holds: an earlier attempt's links and output are
        // still on it.
        await ValidationQuestions.OnStageAsync(
            run, Text(stage, "name") ?? string.Empty, previousStatus, status, output, links, worktree, runId, _notifications, _logger, _repositories, _pullRequests, _clock, heldUntil, cancellationToken).ConfigureAwait(false);

        WritePhaseDoneCounts(run);

        await SaveAsync(worktree, runId, run, cancellationToken).ConfigureAwait(false);

        return new DeliveryStageUpdated(runId, stageIndex, status, doneCount, SessionTitle(run));
    }

    public async Task<bool> AskHeldValidationAsync(string worktree, string runId, CancellationToken cancellationToken = default)
    {
        using var held = await HoldAsync(worktree, runId, cancellationToken).ConfigureAwait(false);

        if (await _store.ReadAsync(worktree, runId, cancellationToken).ConfigureAwait(false) is not { } run) return true;

        var before = run.ToJsonString();
        var settled = await ValidationQuestions.AskHeldAsync(run, worktree, runId, _notifications, _logger, _repositories, _pullRequests, _clock, cancellationToken).ConfigureAwait(false);

        if (!string.Equals(before, run.ToJsonString(), StringComparison.Ordinal))
        {
            await SaveAsync(worktree, runId, run, cancellationToken).ConfigureAwait(false);
        }

        return settled;
    }

    /// <summary>
    /// Until when the sequencer holds the gate a report moves into progress for the repository's
    /// project manager (local ADR 0094 §17), or null: no sequencer, another stage or status, or a
    /// hold that cannot be read — which asks the person as before.
    /// </summary>
    private async Task<DateTimeOffset?> ProjectManagerHoldAsync(string worktree, string runId, int stageIndex, string status, CancellationToken cancellationToken)
    {
        if (!string.Equals(status, DeliveryStageStatuses.InProgress, StringComparison.Ordinal) || _sequencer?.Invoke() is not { } sequencer) return null;

        var run = await _store.ReadAsync(worktree, runId, cancellationToken).ConfigureAwait(false);
        var stage = run?["stages"] is JsonArray stages && stageIndex >= 0 && stageIndex < stages.Count ? stages[stageIndex] as JsonObject : null;
        if (stage is null || !DeliveryRunStageResolution.IsGate(Text(stage, "name"))) return null;

        return await ValidationQuestions.HoldOfAsync(sequencer, worktree, runId, _logger, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result> FinishRunAsync(
        string worktree,
        string runId,
        string status,
        string? summary = null,
        IReadOnlyList<DeliverySyncUnitVerdict>? verdicts = null,
        JsonObject? quality = null,
        CancellationToken cancellationToken = default)
    {
        if (ARecordedRunIsWrittenInOneStatusVocabulary.Enforce(status) is Failure { Error: var unknown })
        {
            return unknown;
        }

        string? repository;

        using (await HoldAsync(worktree, runId, cancellationToken).ConfigureAwait(false))
        {
            var run = await RequiredAsync(worktree, runId, cancellationToken).ConfigureAwait(false);

            run["status"] = status;

            if (summary is not null) run["summary"] = summary;

            // Kept on the run verbatim, in the keys the sweep's report block uses, so
            // the run file says what the run found whether or not anything else keeps
            // chapter verdicts.
            if (verdicts is { Count: > 0 }) run["verdicts"] = VerdictNodes(verdicts);

            // The run's Quality Facts as the flow closed them: cumulative, so they
            // replace whatever an earlier call sent rather than merging into it.
            // Cloned because a node belongs to one parent.
            if (quality is not null) run["quality"] = quality.DeepClone();

            await SaveAsync(worktree, runId, run, cancellationToken).ConfigureAwait(false);

            repository = Text(run, "repo");
        }

        // The run's end, whatever status it finished on: done, blocked, parked, or
        // cancelled for a run abandoned. Every question about it closes — outside the
        // gate, before anything else that could throw — and a run reopened later reopens
        // none of them.
        await SessionSubjectEnds.CloseAsync(
            _notifications,
            SessionSubjectEnds.Run(runId),
            SessionNotificationSubjects.RunEndedReason,
            _logger,
            cancellationToken).ConfigureAwait(false);

        // Outside the run's gate: the chapter store has a gate of its own, and holding
        // one while waiting on the other is how two writers come to wait on each other.
        if (verdicts is { Count: > 0 } && _verdicts is not null && !string.IsNullOrWhiteSpace(repository))
        {
            await _verdicts
                .RecordAsync(ChapterVerdicts(repository, runId, verdicts), cancellationToken)
                .ConfigureAwait(false);
        }

        return Result.Success();
    }

    /// <summary>The verdict rows as the run file keeps them: the report block's own
    /// keys, so a run file reads like the brief that closed it.</summary>
    private static JsonArray VerdictNodes(IReadOnlyList<DeliverySyncUnitVerdict> verdicts) =>
        new([.. verdicts.Select(unit => (JsonNode)new JsonObject
        {
            ["unit"] = unit.Unit,
            ["kind"] = unit.Kind,
            ["sync"] = unit.Sync,
            ["syncFrom"] = unit.SyncFrom,
            ["verdict"] = unit.Verdict,
            ["action"] = unit.Action,
            ["link"] = unit.Link,
            ["chapters"] = new JsonArray([.. (unit.Chapters ?? []).Select(chapter => (JsonNode)new JsonObject
            {
                ["chapter"] = chapter.Chapter,
                ["verdict"] = chapter.Verdict,
                ["evidence"] = chapter.Evidence
            })])
        })]);

    /// <summary>
    /// One verdict per chapter a unit row names, for the chapter store.
    /// <para>
    /// The unit's root chapter is filed too where the row's chapters leave it out, with
    /// the unit's verdict standing in for its own: the root is where a reader looks for
    /// the unit, and a unit whose root the sweep did not list would otherwise have
    /// nowhere to show. A run that named no repository files nothing — a verdict that
    /// cannot say which repository it is about matches no chapter.
    /// </para>
    /// </summary>
    private IReadOnlyList<DevbookSyncVerdict> ChapterVerdicts(
        string repository,
        string runId,
        IReadOnlyList<DeliverySyncUnitVerdict> verdicts)
    {
        var recordedAt = _clock.GetUtcNow();
        var filed = new List<DevbookSyncVerdict>();

        foreach (var unit in verdicts.Where(unit => !string.IsNullOrWhiteSpace(unit.Unit)))
        {
            var (rootPath, rootAnchor) = DevbookSyncChapters.Split(unit.Unit);
            var chapters = (unit.Chapters ?? []).Where(chapter => !string.IsNullOrWhiteSpace(chapter.Chapter)).ToList();

            if (!chapters.Any(chapter => DevbookSyncChapters.Same(chapter.Chapter, rootPath, rootAnchor)))
            {
                chapters.Insert(0, new DeliverySyncChapterVerdict(unit.Unit, unit.Verdict, Evidence: null));
            }

            foreach (var chapter in chapters)
            {
                var (path, anchor) = DevbookSyncChapters.Split(chapter.Chapter);

                if (path.Length == 0) continue;

                filed.Add(new DevbookSyncVerdict(
                    repository,
                    path,
                    anchor,
                    chapter.Verdict,
                    chapter.Evidence,
                    unit.Unit,
                    unit.Kind,
                    unit.Verdict,
                    unit.Action,
                    unit.Link,
                    recordedAt,
                    runId,
                    unit.Sync,
                    unit.SyncFrom));
            }
        }

        return filed;
    }

    /// <summary>
    /// The first half of taking the answer to a run's Personal Validation question, under the
    /// run's gate: decides what it asks (<see cref="ValidationQuestions.Decide"/>), and records
    /// it at once unless a follow-up has to be filed first. Nothing for a run that is gone, a
    /// replayed answer, or one to a question the run moved past. A follow-up is filed by the
    /// caller after this returns — the gate is not held while another store is awaited — and
    /// recorded through <see cref="RecordValidationAnswerAsync"/>.
    /// </summary>
    internal async Task<ValidationAnswerStep> DecideValidationAnswerAsync(string worktree, string runId, NotificationAnswer answer, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(answer);

        using var held = await HoldAsync(worktree, runId, cancellationToken).ConfigureAwait(false);

        if (await _store.ReadAsync(worktree, runId, cancellationToken).ConfigureAwait(false) is not { } run) return ValidationAnswerStep.Nothing;

        var step = ValidationQuestions.Decide(run, answer);
        if (step.Kind is not ValidationAnswerKind.Record) return step;

        var recorded = ValidationQuestions.Record(run, answer, clock: _clock);

        if (recorded is not ValidationRecord.Unchanged)
        {
            await SaveAsync(worktree, runId, run, cancellationToken).ConfigureAwait(false);
        }

        return step with { Recorded = recorded };
    }

    /// <summary>
    /// Records the answer to a run's Personal Validation question as its gate decision, with
    /// the follow-up filed for it, under the run's gate — re-checked there, because the gate
    /// was let go while the follow-up was filed: a replay or a question the run moved past
    /// changes nothing, and a decision the desktop took meanwhile stands
    /// (<see cref="ValidationQuestions.Record"/>).
    /// </summary>
    internal async Task<ValidationRecord> RecordValidationAnswerAsync(
        string worktree,
        string runId,
        NotificationAnswer answer,
        Guid? followUpEntryId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(answer);

        using var held = await HoldAsync(worktree, runId, cancellationToken).ConfigureAwait(false);

        if (await _store.ReadAsync(worktree, runId, cancellationToken).ConfigureAwait(false) is not { } run) return ValidationRecord.Unchanged;

        var recorded = ValidationQuestions.Record(run, answer, followUpEntryId, _clock);

        if (recorded is not ValidationRecord.Unchanged)
        {
            await SaveAsync(worktree, runId, run, cancellationToken).ConfigureAwait(false);
        }

        return recorded;
    }

    public async Task<IReadOnlyList<DeliveryRun>> ListRunsAsync(string worktree, CancellationToken cancellationToken = default)
    {
        var key = DeliveryRunWorktrees.KeyOf(worktree);

        if (key is null) return [];

        var catalog = await _reader.ReadAsync(cancellationToken).ConfigureAwait(false);

        return
        [
            .. catalog.Runs
                .Where(run => string.Equals(run.Worktree, key, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(run => run.UpdatedAt)
        ];
    }

    public async Task<DeliveryRun?> GetRunAsync(string worktree, string runId, CancellationToken cancellationToken = default)
    {
        var key = DeliveryRunWorktrees.KeyOf(worktree);

        if (key is null) return null;

        var catalog = await _reader.ReadAsync(cancellationToken).ConfigureAwait(false);

        return DeliveryRunReader.Find(catalog.Runs, key, runId);
    }

    public IDeliveryRunWatch GetRunWatch(string worktree, string runId) =>
        _reader.Watch(DeliveryRunWorktrees.KeyOf(worktree), runId);

    /// <summary>The run still under way for one skill in one worktree, or null. Where
    /// more than one somehow qualifies the most recently updated wins, which is the
    /// one a session that just resumed is about to continue.</summary>
    private async Task<JsonObject?> LiveRunAsync(string worktree, string skillId, CancellationToken cancellationToken)
    {
        var runs = await _store.ReadAllAsync(worktree, cancellationToken).ConfigureAwait(false);

        return runs
            .Where(run => Text(run, "id") is { Length: > 0 })
            .Where(run => string.Equals(Text(run, "skillId"), skillId, StringComparison.Ordinal))
            .Where(run => string.Equals(Text(run, "status"), DeliveryRunStatuses.InProgress, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(run => Text(run, "updatedAt") ?? string.Empty, StringComparer.Ordinal)
            .FirstOrDefault();
    }

    /// <summary>The run file held against the hook telemetry writing beside this class —
    /// see <see cref="DeliveryRunStore.LockAsync"/>. Argument checks first, so a blank id
    /// is the caller's error rather than a gate on a file named <c>.json</c>.</summary>
    private Task<IDisposable> HoldAsync(string worktree, string runId, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(runId);

        return _store.LockAsync(worktree, runId, cancellationToken);
    }

    private async Task<JsonObject> RequiredAsync(string worktree, string runId, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(runId);

        return await _store.ReadAsync(worktree, runId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException($"There is no run '{runId}' recorded for '{worktree}'.");
    }

    private Task SaveAsync(string worktree, string runId, JsonObject run, CancellationToken cancellationToken)
    {
        run["updatedAt"] = Now();

        return WriteAsync(worktree, runId, run, cancellationToken);
    }

    /// <summary>
    /// The one way this class writes a run file: through the module's
    /// <see cref="DeliveryRunWrites"/>, which raises the change signal once the write has
    /// landed, so every write is announced and nothing else is. Still under the run's gate
    /// where the caller holds it, which costs nothing: a listener only queues its re-read.
    /// </summary>
    private Task WriteAsync(string worktree, string runId, JsonObject run, CancellationToken cancellationToken) =>
        _writes.WriteAsync(worktree, runId, run, cancellationToken);

    /// <summary>A stage as the run begins: named, pending, and nothing claimed about
    /// it yet.</summary>
    private static JsonObject Pending(string name) => new()
    {
        ["name"] = name,
        ["status"] = DeliveryStageStatuses.Pending,
        ["output"] = string.Empty,
        ["agents"] = new JsonArray(),
        ["firstStartedAt"] = null,
        ["startedAt"] = null,
        ["completedAt"] = null,
        ["updatedAt"] = null,
        ["doneCount"] = 0,
        ["durationMs"] = null
    };

    /// <summary>
    /// The per-stage done counts, mirrored under the key the format keeps them in.
    /// <para>
    /// Redundant here, and written anyway. The reader falls back to these keys for
    /// stage names only when a stage has none, which never happens in a file this
    /// class wrote — but the field is part of the shape, and a run recorded here that
    /// is missing something every imported run carries is a difference waiting to be
    /// found by whatever reads these files next.
    /// </para>
    /// </summary>
    private static void WritePhaseDoneCounts(JsonObject run)
    {
        var counts = new JsonObject();

        foreach (var stage in (run["stages"] as JsonArray ?? []).OfType<JsonObject>())
        {
            var name = Text(stage, "name");

            if (string.IsNullOrWhiteSpace(name)) continue;

            counts[name] = Count(stage, "doneCount");
        }

        run["phaseDoneCounts"] = counts;
    }

    /// <summary>
    /// The session title the run's <c>destinations</c> name, or null, which leaves the
    /// host's own title alone. Never composed here: a second title grammar in the session
    /// list is worse than none.
    /// </summary>
    private static string? SessionTitle(JsonObject run) =>
        run["destinations"] is JsonObject destinations ? Text(destinations, "sessionTitle") : null;

    /// <summary>
    /// A string property, or null where it is absent or is not a string.
    /// <para>
    /// The reader has the same pair of helpers and for the same reason, which is
    /// worth repeating here because it is easy to think a writer is exempt from it:
    /// these files sit in a person's profile in plain JSON, and a hand-edit that
    /// turns a status into a number would otherwise take down every operation on
    /// that run rather than the one field.
    /// </para>
    /// </summary>
    private static string? Text(JsonObject run, string name) =>
        run[name] is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    /// <summary>A whole number, or zero where it is absent or is not one.</summary>
    private static int Count(JsonObject owner, string name) =>
        owner[name] is JsonValue value && value.TryGetValue<int>(out var number) ? number : 0;

    /// <summary>A run id in the shape both dashboards write: the word, the moment in
    /// base 36, and enough randomness that two runs started in the same millisecond
    /// are still two files.</summary>
    private string NewRunId() =>
        $"run-{Base36(_clock.GetUtcNow().ToUnixTimeMilliseconds())}-{Base36(Random.Shared.NextInt64(0, 2_176_782_336))}";

    private static string Base36(long value)
    {
        const string Digits = "0123456789abcdefghijklmnopqrstuvwxyz";

        if (value <= 0) return "0";

        var text = new Stack<char>();

        while (value > 0)
        {
            text.Push(Digits[(int)(value % 36)]);
            value /= 36;
        }

        return new string([.. text]);
    }

    /// <summary>Milliseconds between two stamps, or null where the first is missing or
    /// unreadable — an unknown duration, never a zero one.</summary>
    private static JsonNode? Elapsed(string? startedAt, string finishedAt)
    {
        if (!DateTimeOffset.TryParse(startedAt, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var start)) return null;
        if (!DateTimeOffset.TryParse(finishedAt, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var finish)) return null;

        return JsonValue.Create((long)Math.Max(0, (finish - start).TotalMilliseconds));
    }

    /// <summary>The stamp format every run file uses: UTC, to the millisecond, with
    /// the Z the JavaScript writers put there.</summary>
    private string Now() =>
        _clock.GetUtcNow().ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture);
}
