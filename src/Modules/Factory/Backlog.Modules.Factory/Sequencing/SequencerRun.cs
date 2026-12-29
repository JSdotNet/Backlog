using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Backlog.Modules.Factory.Contracts;
using Backlog.Modules.Factory.Autonomy;

namespace Backlog.Modules.Factory.Sequencing;

/// <summary>
/// One delivery run the Factory sequences: what <c>start_run</c> pinned — the configuration
/// version and its text, the repository, the entry, the effective level and the target branch —
/// and where the run stands in its lane. Kept in the Factory's own store, one file per run.
/// </summary>
/// <remarks>Rule: local ADR 0094 §22</remarks>
public sealed class SequencerRun
{
    /// <summary>The run id the surface's <c>start_run</c> answered.</summary>
    public required string RunId { get; init; }

    /// <summary>The worktree the run works in, as <c>start_run</c> named it.</summary>
    public required string Worktree { get; init; }

    /// <summary>The repository, as <c>owner/name</c>.</summary>
    public required string Repository { get; init; }

    /// <summary>The repository's registry alias, the key of its configuration.</summary>
    public required string RepositoryAlias { get; init; }

    /// <summary>The Backlog entry the run works, or null for a run started from none.</summary>
    public Guid? EntryId { get; init; }

    /// <summary>The version the run follows: the commit <c>start_run</c> pinned the
    /// configuration file at. A run pinned while Backlog versioned the configuration itself kept
    /// a number, which reads here as <c>v&lt;n&gt;</c> (<see cref="IsLegacy"/>).</summary>
    [JsonConverter(typeof(PinnedVersionConverter))]
    public required string Version { get; init; }

    /// <summary>Where the pinned configuration lives in the repository: the path
    /// <c>get_configuration</c> answered as <c>configuration</c>.</summary>
    public string ConfigurationPath { get; init; } = FactoryConfigurationFile.Path;

    /// <summary>The configuration file's text at <see cref="Version"/>, as the run follows it.</summary>
    public required string Configuration { get; init; }

    /// <summary>The effective autonomy level the run started with: the lower of the
    /// repository's level and its committed ceiling, or a lower one its brief holds it to, by its
    /// devbook name. It only ever falls.</summary>
    public required string Level { get; set; }

    /// <summary>The committed ceiling read from the worktree at <c>start_run</c>, by name.</summary>
    public required string Ceiling { get; init; }

    /// <summary>The branch the run's work merges into, fixed at Update Base, or null while
    /// unknown — which makes every target condition apply.</summary>
    public string? TargetBranch { get; set; }

    /// <summary>The repository's default branch, or null while unknown.</summary>
    public string? DefaultBranch { get; set; }

    /// <summary>The flow the run follows — <c>flow-code</c> or <c>flow-spec</c> — which with the
    /// kind picks the lane, or null when <c>start_run</c> named none: the kind alone picks it
    /// then, the two flows' kinds never overlapping.</summary>
    public string? Flow { get; set; }

    /// <summary>The kind Scope derived, or null before Scope.</summary>
    public string? Kind { get; set; }

    /// <summary>The lane the kind picked, or null before Scope.</summary>
    public string? Lane { get; set; }

    /// <summary>The step the run stands at: <c>update-base</c>, <c>scope</c>, or a step id of
    /// <see cref="Lane"/>. Empty once the run is done.</summary>
    public string Current { get; set; } = SequencerSteps.UpdateBase;

    /// <summary>The pair the run stands at — a step set <c>together</c> or <c>sliced</c> with
    /// the one before it — or null when it stands at one step. While a pair is open,
    /// <see cref="Current"/> names the step of the pair the run entered it by.</summary>
    public SequencerPair? At { get; set; }

    /// <summary>The last step that ended, an <c>inform</c> the run passed included, or null before
    /// the first: a <c>continue</c> step runs in its session only when it is the step before.</summary>
    public string? Ended { get; set; }

    /// <summary>Whether the run passed its last step.</summary>
    public bool Done { get; set; }

    /// <summary>Why the run ended other than at its last edge — <c>escalate</c> when Scope
    /// escalated — or null.</summary>
    public string? Reason { get; set; }

    /// <summary>How often the run passed each step since it last entered its lane: the map's
    /// figures, never a budget.</summary>
    public Dictionary<string, int> Passes { get; init; } = new(StringComparer.Ordinal);

    /// <summary>What each budgeted step has spent, by step id: one per hand-back (or the ready
    /// check's <c>missing</c>) that led to a step before it. An unpaired step's count closes with
    /// its unit of work, on any other outcome; a paired step's counts for the whole run.</summary>
    public Dictionary<string, int> Spent { get; init; } = new(StringComparer.Ordinal);

    /// <summary>The last outcome each block reported, by its phase (or <c>ready</c>): what the
    /// stand-in reads as the run's own merge checks.</summary>
    public Dictionary<string, string> PhaseOutcomes { get; init; } = new(StringComparer.Ordinal);

    /// <summary>Every step the run passed over: a step whose <c>when</c> skips the run's kind,
    /// and a gate whose condition did not match.</summary>
    public List<SkippedStep> Skipped { get; init; } = [];

    /// <summary>Every <c>inform</c> notification gate the run passed, which holds nothing.</summary>
    public List<string> Informed { get; init; } = [];

    /// <summary>The answer each gate holds for its current visit, by step id. Cleared when the
    /// run reaches the gate again, so a revise round asks afresh.</summary>
    public Dictionary<string, GateDecision> Decisions { get; init; } = new(StringComparer.Ordinal);

    /// <summary>When the run reached the gate it stands at, or null when it stands at none.</summary>
    public DateTimeOffset? GateReachedAt { get; set; }

    /// <summary>The question a gate raised for its current visit, by step id: an <c>ask</c>'s
    /// waiting question, or the question a fact gate parked with. Cleared with the gate's answer
    /// when the run reaches the gate again.</summary>
    public Dictionary<string, string> GateQuestions { get; init; } = new(StringComparer.Ordinal);

    /// <summary>The gate visit — its <see cref="GateReachedAt"/> — the project manager hold below was
    /// read for, or null while none was: a later visit reads the hold afresh (local ADR 0094 §17).</summary>
    public DateTimeOffset? ProjectManagerHoldFor { get; set; }

    /// <summary>Until when the decision gate the run stands at is held for the repository's
    /// project manager, who answers it first (local ADR 0094 §17), or when that hold was released; null
    /// when no project manager that decides gates was checked in as the run reached it. While it holds, the gate is routed nowhere else.</summary>
    public DateTimeOffset? ProjectManagerHoldUntil { get; set; }

    /// <summary>The gate visit — its <see cref="GateReachedAt"/> — whose Personal Validation
    /// question, held back for the project manager, was put to the person once the hold ended
    /// undecided, or null while none was (local ADR 0094 §17).</summary>
    public DateTimeOffset? ProjectManagerHoldReleasedFor { get; set; }

    /// <summary>Whether the parked-run watch cleared the gate the run parked at and owes it a
    /// resume session — kept until one is queued or refused for good.</summary>
    public bool ResumeDue { get; set; }

    /// <summary>When the Factory queued the session that resumes the run from a parked gate whose
    /// fact cleared, or null while it queued none.</summary>
    public DateTimeOffset? ResumeQueuedAt { get; set; }

    /// <summary>Why the Factory queued no resume session for a gate that cleared on a parked run,
    /// or null.</summary>
    public string? ResumeNote { get; set; }

    /// <summary>Whether the run already moved its entry to the configuration's
    /// <c>entry.onStart</c> status.</summary>
    public bool EntryMoved { get; set; }

    /// <summary>When <c>start_run</c> pinned the run.</summary>
    public DateTimeOffset StartedAt { get; init; }

    /// <summary>When the run last reported <c>blocked</c> through <c>complete_step</c>, or null
    /// when it has not, or has moved on since: a blocked run is a failure the repository's
    /// failures in a row count (local ADR 0094 §27).</summary>
    public DateTimeOffset? BlockedAt { get; set; }

    /// <summary>When the run passed its last step, or null while it has not.</summary>
    public DateTimeOffset? DoneAt { get; set; }

    /// <summary>When the run ended — passed its last step, or stopped blocked — or null while it
    /// runs. A run kept before these times were recorded never reads as ended.</summary>
    [JsonIgnore]
    public DateTimeOffset? EndedAt => Done ? DoneAt : BlockedAt;

    /// <summary>Whether the run was pinned on a configuration version Backlog numbered itself,
    /// before the configuration moved into the repository: its text commits no policy.</summary>
    [JsonIgnore]
    public bool IsLegacy => Version.StartsWith('v');

    /// <summary>
    /// <paramref name="record"/> with the policy the run follows: the limits, switches, reviewer
    /// and auto-merge its pinned file commits under <c>autonomy</c> — an edit merged since never
    /// reaches it. The level and the protected paths stay the record's, each person's own. A
    /// legacy run's text commits no policy, so it keeps the record's.
    /// </summary>
    public AutonomyRecord WithPinnedPolicy(AutonomyRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);

        if (IsLegacy) return record;

        JsonObject? pinned;
        try
        {
            pinned = JsonNode.Parse(Configuration) as JsonObject;
        }
        catch (JsonException)
        {
            pinned = null;
        }

        return AutonomyPolicy.From(pinned).ApplyTo(record);
    }
}

/// <summary>Reads a run's pinned version: the commit as a string, or a number a run kept before
/// the configuration moved into the repository, as <c>v&lt;n&gt;</c>.</summary>
internal sealed class PinnedVersionConverter : JsonConverter<string>
{
    /// <inheritdoc />
    public override string Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => reader.TokenType switch
    {
        JsonTokenType.String => reader.GetString() ?? string.Empty,
        JsonTokenType.Number => $"v{reader.GetInt64()}",
        _ => throw new JsonException($"A run's version is a commit or a number, not {reader.TokenType}."),
    };

    /// <inheritdoc />
    public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options) => writer.WriteStringValue(value);
}

/// <summary>
/// A step the run passed over: a step whose <c>when</c> skips the run's kind, or a gate whose
/// condition did not match, which is never an approval. On the wire <c>{ step, when }</c> or
/// <c>{ step, gate, condition }</c>; <see cref="Reason"/> stays on the run for the map.
/// </summary>
/// <param name="Step">The step id.</param>
/// <param name="When">The step's <c>when</c>, for a step its kind skips; otherwise null.</param>
/// <param name="Gate">The gate's kind, such as <c>personal-validation</c>; otherwise null.</param>
/// <param name="Condition">The gate's <c>appliesWhen</c> as written; otherwise null.</param>
/// <param name="Reason">Why the run passed it, in a sentence.</param>
public sealed record SkippedStep(string Step, JsonObject? When, string? Gate, JsonNode? Condition, string Reason)
{
    /// <summary>The measured size, where a small change passed Personal Validation; otherwise null.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public SmallChangeSize? Small { get; init; }

    /// <summary>The entry as <c>complete_step</c>'s <c>skipped</c> lists it.</summary>
    public JsonObject ToAnswer()
    {
        if (When is not null) return new JsonObject { ["step"] = Step, ["when"] = When.DeepClone() };

        var answer = new JsonObject { ["step"] = Step, ["gate"] = Gate, ["condition"] = Condition?.DeepClone() };
        if (Small is { } small)
        {
            var size = new JsonObject { ["files"] = small.Files, ["lines"] = small.Lines };
            if (small.Head is { } head) size["head"] = head;
            answer["small"] = size;
        }

        return answer;
    }
}

/// <summary>How large a small change was.</summary>
/// <param name="Files">The files it touched.</param>
/// <param name="Lines">Lines added plus lines removed.</param>
/// <param name="Head">The commit it was measured at, or null when not told.</param>
public sealed record SmallChangeSize(int Files, int Lines, string? Head);

/// <summary>A pair the run stands at: <paramref name="Step"/> set <c>together</c> or
/// <c>sliced</c> with <paramref name="Previous"/>, the one phase step before it that leads
/// straight to it.</summary>
/// <param name="Previous">The previous step's id.</param>
/// <param name="Step">The paired step's id.</param>
/// <param name="Mode"><c>together</c> or <c>sliced</c>.</param>
public sealed record SequencerPair(string Previous, string Step, string Mode)
{
    /// <summary>Whether <paramref name="stepId"/> is one of the pair's two steps.</summary>
    public bool Holds(string? stepId) => stepId == Previous || stepId == Step;
}

/// <summary>The answer a gate holds, in the engine's terms (local ADR 0094 §26).</summary>
/// <param name="Decision"><c>approve</c>, <c>revise</c> or <c>decline</c> for a decision gate;
/// <c>cleared</c> or <c>parked</c> for a fact gate.</param>
/// <param name="Note">The words behind it: the person's, the stand-in's findings, or why it parked.</param>
/// <param name="Choice">The Personal Validation answer — <c>approve</c>, <c>approve-follow-up</c>, <c>revise</c> or <c>reject</c> — or null.</param>
/// <param name="FollowUpEntryId">The entry Approve + follow-up filed, or null.</param>
/// <param name="By"><c>person</c>, <c>session</c>, <c>stand-in</c> or <c>project-manager</c>; null for a fact.
/// On the wire a project manager's reads <c>stand-in</c> with <c>delegated</c>.</param>
/// <param name="Provider">The provider that judged it — the stand-in reviewer's or the project manager's — or null.</param>
/// <param name="Model">The model that judged it, or null.</param>
/// <param name="At">When the answer was recorded.</param>
/// <param name="Queued">The person's queue approval a project manager decided under; null for
/// every other answer, and where the record holds none.</param>
public sealed record GateDecision(
    string Decision,
    string? Note,
    string? Choice,
    Guid? FollowUpEntryId,
    string? By,
    string? Provider,
    string? Model,
    DateTimeOffset At,
    RunQueueApproval? Queued = null);

/// <summary>The words the sequencer uses on the wire, spelled once.</summary>
public static class SequencerSteps
{
    /// <summary>The shared start's first step.</summary>
    public const string UpdateBase = "update-base";

    /// <summary>The shared start's second step, and the edge that goes back to it.</summary>
    public const string Scope = "scope";

    /// <summary>The Personal Validation gate.</summary>
    public const string PersonalValidation = "personal-validation";

    /// <summary>The <c>approval</c> gate, answered as Personal Validation is.</summary>
    public const string Approval = "approval";

    /// <summary>A notification gate that asks and holds, as <see cref="LaneWalker.GateKind"/> names it.</summary>
    public const string NotificationAsk = "notification ask";

    /// <summary>A notification gate that informs and holds nothing.</summary>
    public const string NotificationInform = "notification inform";

    /// <summary>A person answered, through the question or at the desktop.</summary>
    public const string ByPerson = "person";

    /// <summary>A person answered in chat, recorded by <c>decide_gate</c>.</summary>
    public const string BySession = "session";

    /// <summary>The reviewer and every merge check answered, at Factory or Dark.</summary>
    public const string ByStandIn = "stand-in";

    /// <summary>The repository's project manager answered, delegated, inside the person's queue
    /// approval (local ADR 0094 §17). Kept on the run's record; on the wire it is
    /// <c>delegated.to</c>, the engine having no such <c>by</c>.</summary>
    public const string ByProjectManager = "project-manager";

    /// <summary>The engine's three decisions.</summary>
    public const string Approve = "approve";

    /// <inheritdoc cref="Approve"/>
    public const string Revise = "revise";

    /// <inheritdoc cref="Approve"/>
    public const string Decline = "decline";

    /// <summary>A fact gate's two outcomes.</summary>
    public const string Cleared = "cleared";

    /// <inheritdoc cref="Cleared"/>
    public const string Parked = "parked";

    /// <summary>The outcome any block may end with, which stops the run and is never an edge.</summary>
    public const string Blocked = "blocked";

    /// <summary>The gate a run under way stands at while its repository is paused (local ADR
    /// 0094 §27); <c>decide_gate</c> with <see cref="Approve"/> on it is the person's Resume.</summary>
    public const string Pause = "pause";

    /// <summary>The pause gate's answer while the pause stays in force.</summary>
    public const string Held = "held";
}
