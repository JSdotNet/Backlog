using System.ComponentModel;
using System.Text.Json;
using System.Text.Json.Nodes;

using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Sessions.Abstractions;

using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace Backlog.Modules.Sessions.Adapters.Mcp;

/// <summary>
/// The delivery engine's <c>delivery.surface.lifecycle@1</c> capability, as the
/// eight tools a flow reaches it by. Every <c>Name</c> is a
/// <see cref="DeliverySurfaceOperations"/> constant, the wire contract's one spelling.
/// <para>
/// Addressed by worktree, not repository: a run belongs to the checkout a flow runs in,
/// and the caller names it (local ADR 0012 §4). The port's refusals pass through: a
/// rule's <see cref="Error"/> (local ADR 0079 §3) is raised as the
/// <see cref="ArgumentException"/> on the argument it judged (<see cref="Relayed"/>).
/// </para>
/// <para>
/// <c>runContext</c> and <c>execution</c> bind as <see cref="JsonElement"/>, not
/// <see cref="System.Text.Json.Nodes.JsonObject"/>, so a non-object reaches this layer
/// and fails with an <see cref="McpException"/> naming the argument.
/// </para>
/// </summary>
/// <remarks>Rule: .devbook/domain/sessions/domain.invariants.md#delivery-run-recording</remarks>
[McpServerToolType]
public sealed class SurfaceTools(IDeliverySurfaceLifecycle surface, IDeliveryRunSequencer? sequencer = null)
{
    internal const string OpenDashboard = DeliverySurfaceOperations.OpenDashboard;
    internal const string StartRun = DeliverySurfaceOperations.StartRun;
    internal const string RecordPrompt = DeliverySurfaceOperations.RecordPrompt;
    internal const string SetRunContext = DeliverySurfaceOperations.SetRunContext;
    internal const string UpdateStage = DeliverySurfaceOperations.UpdateStage;
    internal const string FinishRun = DeliverySurfaceOperations.FinishRun;
    internal const string ListRuns = DeliverySurfaceOperations.ListRuns;
    internal const string GetRun = DeliverySurfaceOperations.GetRun;

    /// <summary>
    /// Say whether the run surface is there to watch. Takes no arguments and hands out no
    /// URL: Backlog is the surface, open or not running. It never navigates; a window
    /// changes only on the person's click.
    /// </summary>
    [McpServerTool(
        Name = OpenDashboard,
        Title = "Show the run surface",
        ReadOnly = false,
        Idempotent = true,
        Destructive = false,
        OpenWorld = false)]
    [Description(
        "Reports whether Backlog's Sessions pane is available for the person to watch the run in — available, or "
        + "not attached to a running window, or switched off. It never changes what the window shows: the person "
        + "opens the pane themselves. It never answers with a "
        + "URL: this application is the surface rather than a page to open, so a caller that wanted a link has "
        + "already got its answer. Call it once per session.")]
    public async Task<SurfaceOpenedPayload> OpenDashboardAsync(
        [Description("Your Claude session id, so this write joins your session's change set. Optional.")]
        string? sessionId = null,
        CancellationToken cancellationToken = default)
    {
        var opened = await surface.OpenDashboardAsync(cancellationToken).ConfigureAwait(false);

        return Projections.SurfaceOpened(opened);
    }

    /// <summary>
    /// Begin a run, or reattach to the one already under way for this skill in
    /// this worktree.
    /// <para>
    /// Reattaching rather than refusing is the engine's rule and the reason this
    /// is marked idempotent: a resumed session calls it again with the same
    /// arguments and has to get the run it left, not a second one beside it.
    /// </para>
    /// </summary>
    [McpServerTool(
        Name = StartRun,
        Title = "Start or reattach to a run",
        ReadOnly = false,
        Idempotent = true,
        Destructive = false,
        OpenWorld = false)]
    [Description(
        "Starts tracking a run and declares its stages in order, or reattaches to the run already in progress for "
        + "the same skill in the same worktree and answers resumed:true — continue from the first stage that is "
        + "not done rather than starting over. Pass every stage the flow will run, including the shared closing "
        + "phases, because stages are addressed by their index in this list.")]
    public async Task<RunStartedPayload> StartRunAsync(
        [Description("The full path of the worktree the run is running in.")]
        string worktree,
        [Description("The flow's skill id, e.g. flow-code. What a reattach matches on, with the worktree.")]
        string skillId,
        [Description("A short title for the run, as the pane lists it.")]
        string title,
        [Description("The stage names, in the order the flow runs them. Stages are addressed by index into this list.")]
        IReadOnlyList<string> stages,
        [Description("Optional. The change kind, when it is already known: new-functionality, bug-fix, dependency-update or none.")]
        string? changeKind = null,
        [Description("Optional. The host's session id, so the run and the session it ran in join by identity rather than by time.")]
        string? sessionId = null,
        [Description("Optional. What started the run: attended when a person did, scheduled when a schedule fired it. Omitted reads as attended.")]
        string? trigger = null,
        [Description("Optional. The catalog name of the schedule that fired the run, e.g. devbook-pull-sweep. Scheduled runs are grouped by it.")]
        string? schedule = null,
        [Description("Optional. The repository the run works in, as owner/name. A scheduled run sends it.")]
        string? repo = null,
        [Description("Optional. The configuration get_configuration answered, when the run follows the repository's factory configuration (delivery.sequencer@1): \".devbook/factory.json\". Send repo and version with it. The run is then pinned on the file at that commit, the lane Scope picks, the target branch and the autonomy level, and the answer carries sequencer: the pinned facts and the first step.")]
        string? configuration = null,
        [Description("Optional, with configuration. The version get_configuration answered: the commit the run is pinned at.")]
        string? version = null,
        [Description("Optional. The Backlog entry the run works, as a GUID, when it follows a configuration.")]
        Guid? entryId = null,
        CancellationToken cancellationToken = default)
    {
        var started = await surface
            .StartRunAsync(worktree, skillId, title, stages, changeKind, sessionId, trigger, schedule, repo, cancellationToken)
            .ConfigureAwait(false) switch
        {
            Ok<DeliveryRunStarted>(var value) => value,
            Failure { Error: var refused } => throw Relayed(refused, nameof(trigger)),
        };

        if (string.IsNullOrWhiteSpace(configuration) || sequencer is null) return Projections.RunStarted(started);

        // The run is recorded either way; pinning it on the configuration is the sequencer's,
        // and a refusal there is the caller's to see — a run never falls back mid-run, so it
        // must not start believing it follows a configuration it does not.
        var sequenced = await sequencer
            .StartAsync(worktree, started.RunId, repo, skillId, configuration, version, entryId, cancellationToken)
            .ConfigureAwait(false);

        if (sequenced?.Refusal is { } refusal) throw new McpException(refusal);

        return Projections.RunStarted(started) with { Sequencer = sequenced?.Answer };
    }

    /// <summary>Append a prompt to the run's history. The first one recorded
    /// becomes the run's original prompt.</summary>
    [McpServerTool(
        Name = RecordPrompt,
        Title = "Record a prompt against a run",
        ReadOnly = false,
        Idempotent = false,
        Destructive = false,
        OpenWorld = false)]
    [Description(
        "Appends a prompt to the run's history — the request the run was started from, and each one after it. The "
        + "first recorded becomes the run's original prompt. Appends rather than replaces, so calling it twice with "
        + "the same text records it twice.")]
    public Task RecordPromptAsync(
        [Description("The full path of the worktree the run is running in.")]
        string worktree,
        [Description("The run id start_run answered with.")]
        string runId,
        [Description("The prompt text.")]
        string prompt,
        [Description("Optional. What kind of prompt it is, e.g. user or revise.")]
        string? kind = null,
        [Description("Optional. A short label for the prompt, as the pane lists it.")]
        string? label = null,
        [Description("Your Claude session id, so this write joins your session's change set. Optional.")]
        string? sessionId = null,
        CancellationToken cancellationToken = default) =>
        surface.RecordPromptAsync(worktree, runId, prompt, kind, label, cancellationToken);

    /// <summary>
    /// Persist the gating state a later phase reads back.
    /// <para>
    /// This is the operation that makes an approval survive a session: the
    /// engine's rule is that a pull request is created only when the persisted
    /// approval says <c>approved</c>, and a conversation's memory of an approval
    /// is not persistence.
    /// </para>
    /// </summary>
    [McpServerTool(
        Name = SetRunContext,
        Title = "Persist a run's gating state",
        ReadOnly = false,
        Idempotent = true,
        Destructive = false,
        OpenWorld = false)]
    [Description(
        "Persists the state a later phase reads back: the change kind that selects validation depth, the Personal "
        + "Validation decision and the wording behind it, the resolved model, and the run context — the resolved "
        + "phase map, tracker, policy, gates and where each came from. Every argument is optional and only the ones "
        + "supplied are written, so a later call recording an approval does not erase the change kind an earlier one "
        + "recorded. A later runContext replaces the top-level keys it names and keeps the rest.")]
    public Task SetRunContextAsync(
        [Description("The full path of the worktree the run is running in.")]
        string worktree,
        [Description("The run id start_run answered with.")]
        string runId,
        [Description("Optional. new-functionality, bug-fix, dependency-update or none.")]
        string? changeKind = null,
        [Description("Optional. The Personal Validation decision: pending, approved or rejected.")]
        string? approval = null,
        [Description("Optional. The user's own wording for that decision.")]
        string? approvalNote = null,
        [Description("Optional. The model resolved for the run.")]
        string? model = null,
        [Description("Optional. A JSON object: the run context, e.g. phases, tracker, policy, gates and origins. Kept verbatim; anything but an object is refused.")]
        JsonElement? runContext = null,
        [Description("Your Claude session id, so this write joins your session's change set. Optional.")]
        string? sessionId = null,
        CancellationToken cancellationToken = default) =>
        surface.SetRunContextAsync(
            worktree,
            runId,
            changeKind,
            approval,
            approvalNote,
            model,
            ObjectOrRefuse(runContext, nameof(runContext)),
            cancellationToken);

    /// <summary>
    /// Move one stage, addressed by its index in the list the run was started
    /// with.
    /// <para>
    /// Not idempotent, and that is the adapter's behaviour rather than a caution:
    /// the completion count increments on every transition to <c>done</c>, so a
    /// stage re-run after requested changes is visibly a second pass rather than
    /// the same one restated.
    /// </para>
    /// </summary>
    [McpServerTool(
        Name = UpdateStage,
        Title = "Update one stage of a run",
        ReadOnly = false,
        Idempotent = false,
        Destructive = false,
        OpenWorld = false)]
    [Description(
        "Moves one stage of a run, addressed by its index in the stage list start_run was given, and answers with "
        + "the stage's new status and how many times it has completed. An index outside that list is refused rather "
        + "than ignored, as is a status outside pending, in_progress, done, blocked and skipped. Each transition to "
        + "done counts, so a stage re-run after requested changes reads as a second pass. An execution replaces the "
        + "stage's earlier one whole; a call without one keeps it. A verify stage may pass evidence, one entry per "
        + "journey part it ran.")]
    public async Task<StageUpdatedPayload> UpdateStageAsync(
        [Description("The full path of the worktree the run is running in.")]
        string worktree,
        [Description("The run id start_run answered with.")]
        string runId,
        [Description("The stage's index in the list start_run was given, from zero.")]
        int stageIndex,
        [Description("pending, in_progress, done, blocked or skipped.")]
        string status,
        [Description("Optional. What the stage did and produced, as the pane shows it.")]
        string? output = null,
        [Description("Optional. Links to show against the stage — the started application, a review target.")]
        IReadOnlyList<StageLinkInput>? links = null,
        [Description("Optional. QA scenarios and how each one went.")]
        IReadOnlyList<ScenarioInput>? scenarios = null,
        [Description("Optional. What a runtime monitor observed while the stage ran.")]
        MonitoringInput? monitoring = null,
        [Description("Optional. A JSON object: how the stage ran — mode, agent, runner, skill, model, effort, mcp, fallback, qualifier, runs of { agent, model, effort, slice, round }, and the pass's counts: round (the implement-review round, from 1), blockers (Review's open blockers) and defectsFound (Verify's defects review had passed). Kept verbatim; anything but an object is refused.")]
        JsonElement? execution = null,
        [Description("Optional. The journey parts a verify stage ran, one per part, read from the journey's run.json beside its scenarios file, .devbook/domain/<context>/scenarios/<journey>/run.json: the journey's anchor as stem, the part's anchor, its outcome (passed, failed or not-run) and the run's ranAt. Shown per part against the stage.")]
        IReadOnlyList<EvidenceInput>? evidence = null,
        [Description("Your Claude session id, so this write joins your session's change set. Optional.")]
        string? sessionId = null,
        CancellationToken cancellationToken = default)
    {
        // Before the port, so a refused execution leaves the stage as it was rather
        // than half-moved.
        var executed = ObjectOrRefuse(execution, nameof(execution));

        var updated = await surface
            .UpdateStageAsync(
                worktree,
                runId,
                stageIndex,
                status,
                output,
                Projections.StageLinks(links),
                Projections.Scenarios(scenarios),
                Projections.Monitoring(monitoring),
                executed,
                Projections.Evidence(evidence),
                cancellationToken)
            .ConfigureAwait(false) switch
        {
            Ok<DeliveryStageUpdated>(var value) => value,
            Failure { Error: var refused } when refused.Code == LocalDeliverySurfaceLifecycle.AnUnknownStageStatusIsRefused.Id
                => throw Relayed(refused, nameof(status)),
            Failure { Error: var refused } => throw Relayed(refused, nameof(stageIndex), stageIndex),
        };

        return Projections.StageUpdated(updated);
    }

    /// <summary>The argument as the object the port takes, or null where it was left
    /// out or sent as JSON null — both say nothing about it. A string holding the JSON
    /// text of an object is that object: <see cref="ToolArguments"/> decodes such a
    /// string for every other argument, but leaves this one alone because its schema
    /// names no type, so it is decoded here. Anything else is refused by name; see the
    /// class's last paragraph for why here and why this exception.</summary>
    private static JsonObject? ObjectOrRefuse(JsonElement? argument, string name) => argument switch
    {
        null or { ValueKind: JsonValueKind.Null or JsonValueKind.Undefined } => null,
        { ValueKind: JsonValueKind.Object } element => JsonObject.Create(element),
        { ValueKind: JsonValueKind.String } element when EncodedObject(element.GetString()) is { } decoded => decoded,
        { } element => throw McpFailure.From(Error.Validation(
            $"{name}.not-an-object",
            $"{name} must be a JSON object; it was sent as {Kind(element.ValueKind)}."))
    };

    private static JsonObject? EncodedObject(string? text)
    {
        try
        {
            return string.IsNullOrWhiteSpace(text) ? null : JsonNode.Parse(text) as JsonObject;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string Kind(JsonValueKind kind) => kind switch
    {
        JsonValueKind.Array => "an array",
        JsonValueKind.String => "a string",
        JsonValueKind.Number => "a number",
        _ => "a boolean"
    };

    /// <summary>Close a run with a final status and a summary.</summary>
    [McpServerTool(
        Name = FinishRun,
        Title = "Close a run",
        ReadOnly = false,
        Idempotent = true,
        Destructive = false,
        OpenWorld = false)]
    [Description(
        "Closes a run with its final status — done, blocked, parked or cancelled — and a summary of what it "
        + "delivered. A run only leaves in_progress through this call, so a flow that stops without it leaves a run "
        + "that later reads as abandoned rather than finished.")]
    public async Task FinishRunAsync(
        [Description("The full path of the worktree the run is running in.")]
        string worktree,
        [Description("The run id start_run answered with.")]
        string runId,
        [Description("done, blocked, parked or cancelled.")]
        string status,
        [Description("Optional. What the run delivered.")]
        string? summary = null,
        [Description("Optional. A devbook sync sweep's verdicts: the units rows of its devbook-sync-report block, verbatim. Backlog keeps the latest verdict per chapter. Omit for a run that verified nothing.")]
        IReadOnlyList<SyncUnitVerdictInput>? verdicts = null,
        [Description("Optional. A JSON object: the run's Quality Facts as totals — reviewRounds { reportedBy, total, slices[{ slice, rounds }] }, blockers { reportedBy, rule { open, fixed }, bug { open, fixed }, rounds[{ slice, round, rule, bug }] } and escapedDefects { total, items[{ foundAt, summary }] }. Kept verbatim, replacing an earlier one; anything but an object is refused.")]
        JsonElement? quality = null,
        [Description("Your Claude session id, so this write joins your session's change set. Optional.")]
        string? sessionId = null,
        CancellationToken cancellationToken = default)
    {
        // Before the port, so a refused quality leaves the run open rather than
        // finished without it.
        var facts = ObjectOrRefuse(quality, nameof(quality));

        var finished = await surface
            .FinishRunAsync(worktree, runId, status, summary, Projections.Verdicts(verdicts), facts, cancellationToken)
            .ConfigureAwait(false);

        if (finished is Failure { Error: var refused }) throw Relayed(refused, nameof(status));
    }

    /// <summary>
    /// A delivery-run rule's refusal as the exception this edge published before the port
    /// returned a result: the <see cref="ArgumentException"/> on the argument the rule
    /// judged, with the rule's message — an <see cref="ArgumentOutOfRangeException"/> where
    /// the argument is an index, carrying the value refused. The SDK answers either with
    /// "An error occurred invoking '&lt;tool&gt;'.", as it always did; a rule id is the code
    /// inside the domain only (local ADR 0079 §3), so it does not cross. An error no
    /// delivery-run rule raised is no argument's fault, and crosses as an
    /// <see cref="McpFailure"/>.
    /// </summary>
    private static Exception Relayed(Error refused, string argument, int? index = null)
    {
        if (refused.Code == LocalDeliverySurfaceLifecycle.AStageOutsideTheListIsRefused.Id && index is { } actual)
        {
            return new ArgumentOutOfRangeException(argument, actual, refused.Message);
        }

        if (refused.Code == LocalDeliverySurfaceLifecycle.AnUnknownTriggerIsRefused.Id
            || refused.Code == LocalDeliverySurfaceLifecycle.AnUnknownStageStatusIsRefused.Id
            || refused.Code == LocalDeliverySurfaceLifecycle.ARecordedRunIsWrittenInOneStatusVocabulary.Id)
        {
            return new ArgumentException(refused.Message, argument);
        }

        return McpFailure.From(refused);
    }

    /// <summary>Every run this machine has recorded for one worktree.</summary>
    [McpServerTool(
        Name = ListRuns,
        Title = "List the runs of a worktree",
        ReadOnly = true,
        Idempotent = true,
        OpenWorld = false)]
    [Description(
        "The runs recorded for one worktree, newest first — the ones this application recorded and the ones it "
        + "imported from a dashboard, which read alike. Read-only.")]
    public async Task<RunsPayload> ListRunsAsync(
        [Description("The full path of the worktree to list runs for.")]
        string worktree,
        CancellationToken cancellationToken = default)
    {
        var runs = await surface.ListRunsAsync(worktree, cancellationToken).ConfigureAwait(false);

        return Projections.Runs(worktree, runs);
    }

    /// <summary>One run in full, or null when the worktree has no run by that
    /// id.</summary>
    [McpServerTool(
        Name = GetRun,
        Title = "Read one run",
        ReadOnly = true,
        Idempotent = true,
        OpenWorld = false)]
    [Description(
        "One run of one worktree, with its stages in order. Answers with nothing when no run of that id is "
        + "recorded there — an absent run is an answer rather than a failure, which is how a caller checks before "
        + "reattaching. Read-only.")]
    public async Task<RunPayload?> GetRunAsync(
        [Description("The full path of the worktree the run is recorded in.")]
        string worktree,
        [Description("The run id.")]
        string runId,
        CancellationToken cancellationToken = default)
    {
        var run = await surface.GetRunAsync(worktree, runId, cancellationToken).ConfigureAwait(false);

        return run is null ? null : Projections.Run(run);
    }
}
