using System.ComponentModel;
using System.Security.Claims;
using System.Text.Json.Nodes;
using Backlog.SharedKernel.Mcp;
using Backlog.Modules.Factory.Sequencing;
using Backlog.Modules.Factory.Shipping;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Backlog.Modules.Factory.Adapters.Mcp;

/// <summary>
/// The repositories the sequencer tools resolve a caller's <c>owner/name</c> against: the
/// registry's alias — the key of a factory configuration — and its <c>owner/name</c>, or null
/// for a repository the registry does not know.
/// </summary>
/// <param name="resolve">Resolves an <c>owner/name</c> or an alias.</param>
public sealed class SequencerRepositories(Func<string, (string Alias, string FullName)?> resolve)
{
    /// <summary>The registry's alias and <c>owner/name</c> for <paramref name="repository"/>.</summary>
    public (string Alias, string FullName)? Resolve(string repository) =>
        string.IsNullOrWhiteSpace(repository) ? null : resolve(repository.Trim());
}

/// <summary>
/// Five of devbook's <c>delivery.sequencer@1</c> operations (local ADR 0081 §4), behind the
/// <c>factory</c> flag and the <c>factory:sequence</c> scope of the Backlog delivery grant. The
/// sixth, <c>start_run</c>, is the delivery surface's own tool with the optional
/// <c>configuration</c> and <c>entryId</c>. A thin door onto <see cref="FactorySequencing"/>:
/// a refusal there reaches the caller with its code.
/// <para>
/// None of these writes an autonomy level: <c>get_configuration</c> reads the record, and a
/// run's level can only fall (§3).
/// </para>
/// </summary>
[McpServerToolType]
public sealed class SequencerTools(FactorySequencing sequencing, SequencerRepositories repositories, ShipFlow shipping)
{
    internal const string GetConfiguration = "get_configuration";
    internal const string NextStep = "next_step";
    internal const string CompleteStep = "complete_step";
    internal const string WaitGate = "wait_gate";
    internal const string DecideGate = "decide_gate";
    internal const string ListHeldGates = "list_held_gates";

    /// <summary>The names, as the catalog lists them: the five operations, and the gates held for
    /// a project manager (local ADR 0080 §3).</summary>
    internal static IReadOnlyList<string> All { get; } = [GetConfiguration, NextStep, CompleteStep, WaitGate, DecideGate, ListHeldGates];

    /// <summary><c>get_configuration</c>.</summary>
    [McpServerTool(Name = GetConfiguration, Title = "Read a repository's factory configuration", ReadOnly = true, Idempotent = true, Destructive = false, OpenWorld = false)]
    [Description(
        "The factory configuration Backlog keeps for a repository (delivery.sequencer@1): { configuration, version, start, "
        + "entry, lanes, ship, autonomy: { level, switches } } — the shared start, each lane with its flow, kinds and steps, "
        + "and the autonomy level and switches that apply — or { none: true } when Backlog holds none, on which the run "
        + "follows the built-in order. The configuration is per repository, so an entry never changes the answer. "
        + "Read-only: nothing here changes a level.")]
    public JsonObject ReadConfiguration(
        [Description("The repository, as owner/name.")]
        string repository)
    {
        // The operation's optional entryId is not declared: the configuration is per repository
        // (local ADR 0081 §4), and an argument the schema does not name is left unbound.
        if (repositories.Resolve(repository) is not { } resolved) return new JsonObject { ["none"] = true };

        return sequencing.GetConfiguration(resolved.Alias) ?? new JsonObject { ["none"] = true };
    }

    /// <summary><c>next_step</c>.</summary>
    [McpServerTool(Name = NextStep, Title = "Read the step a run stands at", ReadOnly = true, Idempotent = true, Destructive = false, OpenWorld = false)]
    [Description(
        "The step the run stands at: { step, phase, stageIndex, budgetLeft, fields }, { together: [implement, review] }, "
        + "{ gate }, or { done: true }, with the run's pinned version, lane, target branch and level. Safe to repeat: a "
        + "resumed run finds its place this way.")]
    public Task<JsonObject> NextStepAsync(
        [Description("The run id start_run answered with. Omit it for a ship block, which names its brief instead.")]
        string? runId = null,
        [Description("A ship block's brief: the repository, as owner/name. With pullRequest and head, in place of runId.")]
        string? repository = null,
        [Description("A ship block's brief: the pull request's number.")]
        int? pullRequest = null,
        [Description("A ship block's brief: the head commit the event saw.")]
        string? head = null,
        CancellationToken cancellationToken = default) =>
        Ship(repository, pullRequest, head) is { } brief
            ? Guard(() => shipping.NextStepAsync(brief.Repository, brief.PullRequest, brief.Head, cancellationToken))
            : Guard(() => sequencing.NextStepAsync(RunId(runId), cancellationToken));

    /// <summary><c>complete_step</c>.</summary>
    [McpServerTool(Name = CompleteStep, Title = "Report a step's outcome and take its edge", ReadOnly = false, Idempotent = false, Destructive = false, OpenWorld = false)]
    [Description(
        "Reports the outcome of the step the run stands at — one of its block's closed set, or blocked — and answers the "
        + "next step as next_step does, with skipped: every gate passed over because its condition did not match, each "
        + "with its condition and why. Backlog takes the edge: after Scope, into the lane that claims the kind; past a "
        + "step whose when does not hold; to the next gate when a budget is spent. The first step moves the entry to the "
        + "configuration's entry.onStart. A gate's outcome must be the answer wait_gate or decide_gate recorded.")]
    public Task<JsonObject> CompleteStepAsync(
        [Description("The step id next_step answered, e.g. update-base, scope, implement — or a ship block, e.g. fix-pr-checks.")]
        string step,
        [Description("The block's outcome, e.g. updated, scoped, built, clean, green, ready, approve; a ship block's, e.g. pushed, updated, merge-ready, spent.")]
        string outcome,
        [Description("The run id start_run answered with. Omit it for a ship block, which names its brief instead.")]
        string? runId = null,
        [Description("Optional. What the step did, as the stage's output says it; after a ship block's push, the new head.")]
        string? output = null,
        [Description("Optional, on scope. The kind Scope derived — a flow-code kind such as feature or defect, or a flow-spec folder. Omitted, the kind the run recorded with set_run_context is read.")]
        string? kind = null,
        [Description("A ship block's brief: the repository, as owner/name. With pullRequest and head, in place of runId.")]
        string? repository = null,
        [Description("A ship block's brief: the pull request's number.")]
        int? pullRequest = null,
        [Description("A ship block's brief: the head commit the event saw.")]
        string? head = null,
        CancellationToken cancellationToken = default) =>
        Ship(repository, pullRequest, head) is { } brief
            ? Guard(() => shipping.CompleteStepAsync(brief.Repository, brief.PullRequest, brief.Head, step, outcome, output, cancellationToken))
            : Guard(() => sequencing.CompleteStepAsync(RunId(runId), step, outcome, output, kind, cancellationToken));

    /// <summary><c>wait_gate</c>.</summary>
    [McpServerTool(Name = WaitGate, Title = "Wait for a gate's answer", ReadOnly = false, Idempotent = true, Destructive = false, OpenWorld = false)]
    [Description(
        "Waits up to 50 seconds for the gate the run stands at. A decision gate answers { decision, note, choice, "
        + "followUpEntryId, by }: decision approve, revise or decline — the Personal Validation question's Approve and "
        + "Approve + follow-up read approve, Revise revise, Reject decline — and by person, session or stand-in (with "
        + "provider and model). At an effective factory or dark level the reviewer and every merge check answer Personal "
        + "Validation unless a switch sends it to the person. A notification ask is answered by the person's reply to its "
        + "waiting question. A fact gate (dependencies, no-impediment, pr-checks, in-iteration) answers { cleared: true, "
        + "note } once its fact clears, or { parked: true, note } once its timeout ran out — then park the run: Backlog "
        + "asks the person and queues a session to resume it when the fact clears. { pending: true } means nothing "
        + "answered yet: call again.")]
    public Task<JsonObject> WaitGateAsync(
        [Description("The run id start_run answered with.")]
        string runId,
        [Description("The gate's step id, as next_step answered it.")]
        string gate,
        CancellationToken cancellationToken = default) =>
        Guard(() => sequencing.WaitGateAsync(runId, gate, cancellationToken));

    /// <summary><c>decide_gate</c>.</summary>
    [McpServerTool(Name = DecideGate, Title = "Record a gate answer given in chat", ReadOnly = false, Idempotent = true, Destructive = false, OpenWorld = false)]
    [Description(
        "Records the person's answer given in the session's chat on the decision gate or notification ask the run "
        + "stands at, by: session, so the notification shows it decided; a fact gate takes no decision. The first "
        + "answer wins: a gate already answered keeps its answer, which this "
        + "returns. Never record a reviewer's or your own judgement here — only the person's words. Under a project "
        + "manager's grant it records the project manager's decision instead, by: project-manager, delegated under "
        + "the person's queue approval: accepted only for its own repository's run whose session came from an entry "
        + "or plan the person queued, and refused (sequencer.not_queued_work) for a fixer's or any other run; "
        + "and only while the gate is held for it — once that hold has ended the gate is the person's, and the "
        + "decision is refused (sequencer.hold_ended): pass the gate on to the person instead.")]
    public Task<JsonObject> DecideGateAsync(
        [Description("The run id start_run answered with.")]
        string runId,
        [Description("The gate's step id, as next_step answered it.")]
        string gate,
        [Description("approve, revise or decline.")]
        string decision,
        [Description("Optional. The person's words; a project manager's, the line of the entry, plan or chapter that settled it.")]
        string? note = null,
        RequestContext<CallToolRequestParams>? request = null,
        CancellationToken cancellationToken = default) =>
        Guard(() => sequencing.DecideGateAsync(runId, gate, decision, note, DeciderOf(request?.User), cancellationToken));

    /// <summary><c>list_held_gates</c>.</summary>
    [McpServerTool(Name = ListHeldGates, Title = "List the gates held for the project manager", ReadOnly = true, Idempotent = true, Destructive = false, OpenWorld = false)]
    [Description(
        "The decision gates a repository's runs stand at that Backlog holds for its project manager first, for one "
        + "of its ticks, before routing them to the person: { repository, gates: [{ runId, gate, kind, entryId, "
        + "reachedAt, heldUntil, approval }] }. approval is the person's queue approval the run carries — what they "
        + "queued and when — or null, where only the person decides the gate. Read-only.")]
    public Task<JsonObject> ListHeldGatesAsync(
        [Description("The repository, as owner/name.")]
        string repository,
        CancellationToken cancellationToken = default) =>
        Guard(() => sequencing.ListHeldGatesAsync(repository, cancellationToken));

    /// <summary>Who calls <c>decide_gate</c>: the project manager of the repository its grant is
    /// bound to (local ADR 0080 §2), or the session recording the person's words.</summary>
    internal static GateDecider DeciderOf(ClaimsPrincipal? user) =>
        McpGrantClaims.BoundRepositoryOf(user) is { } repository ? GateDecider.ProjectManager(repository) : GateDecider.Session;

    /// <summary>A ship block's brief, when the call names all three of its parts; null when it
    /// names none, so the call is a run's. Part of one is refused.</summary>
    private static (string Repository, int PullRequest, string Head)? Ship(string? repository, int? pullRequest, string? head)
    {
        var named = (string.IsNullOrWhiteSpace(repository) ? 0 : 1) + (pullRequest is null ? 0 : 1) + (string.IsNullOrWhiteSpace(head) ? 0 : 1);

        return named switch
        {
            0 => null,
            3 => (repository!.Trim(), pullRequest!.Value, head!.Trim()),
            _ => throw new McpException("sequencer.incomplete_brief: a ship block names repository, pullRequest and head together."),
        };
    }

    private static string RunId(string? runId) =>
        string.IsNullOrWhiteSpace(runId)
            ? throw new McpException("sequencer.no_run: name the runId start_run answered with, or a ship block's brief.")
            : runId;

    /// <summary>A refusal reaches the caller with its code, as the one exception whose message
    /// the SDK hands back.</summary>
    private static async Task<JsonObject> Guard(Func<Task<JsonObject>> call)
    {
        try
        {
            return await call().ConfigureAwait(false);
        }
        catch (SequencerRefusal refusal)
        {
            throw new McpException($"{refusal.Code}: {refusal.Message}");
        }
    }
}
