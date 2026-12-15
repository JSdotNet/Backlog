namespace Backlog.Modules.Factory.Sequencing;

/// <summary>
/// One delivery run the Factory sequences (local ADR 0081 §1): what <c>start_run</c> pinned —
/// the configuration version and its text, the repository, the entry, the effective autonomy
/// level and the target branch — and where the run stands in its lane. Kept by the Factory in
/// its own store, one file per run, and never read by another context.
/// <para>
/// The configuration's text is pinned with its number, so an edit on the Factory page, a revert
/// or a pulled version never reaches a run in flight. The level is pinned too and can only fall:
/// a lower level the person sets reaches the run at its next gate, a higher one never does.
/// </para>
/// </summary>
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

    /// <summary>The configuration version the run follows.</summary>
    public required int Version { get; init; }

    /// <summary>That version's configuration, as JSON text.</summary>
    public required string Configuration { get; init; }

    /// <summary>The effective autonomy level the run started with: the lower of the
    /// repository's level and its committed ceiling, by its devbook name.</summary>
    public required string Level { get; init; }

    /// <summary>The committed ceiling read from the worktree at <c>start_run</c>, by name.</summary>
    public required string Ceiling { get; init; }

    /// <summary>The branch the run's work merges into, fixed at Update Base, or null while
    /// unknown — which makes every target condition apply.</summary>
    public string? TargetBranch { get; set; }

    /// <summary>The repository's default branch, or null while unknown.</summary>
    public string? DefaultBranch { get; set; }

    /// <summary>The kind Scope derived, or null before Scope.</summary>
    public string? Kind { get; set; }

    /// <summary>The lane the kind picked, or null before Scope.</summary>
    public string? Lane { get; set; }

    /// <summary>The step the run stands at: <c>update-base</c>, <c>scope</c>, or a step id of
    /// <see cref="Lane"/>. Empty once the run is done.</summary>
    public string Current { get; set; } = SequencerSteps.UpdateBase;

    /// <summary>Whether the run passed its last step.</summary>
    public bool Done { get; set; }

    /// <summary>How often the run passed each step within the current unit of work — Review's
    /// rounds in the current slice, the ready check's returns.</summary>
    public Dictionary<string, int> Passes { get; init; } = new(StringComparer.Ordinal);

    /// <summary>The last outcome each block reported, by its phase (or <c>ready</c>): what the
    /// stand-in reads as the run's own merge checks.</summary>
    public Dictionary<string, string> PhaseOutcomes { get; init; } = new(StringComparer.Ordinal);

    /// <summary>Every gate the run passed over because its condition did not match.</summary>
    public List<SkippedGate> Skipped { get; init; } = [];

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
    /// read for, or null while none was: a later visit reads the hold afresh (local ADR 0080 §3).</summary>
    public DateTimeOffset? ProjectManagerHoldFor { get; set; }

    /// <summary>Until when the decision gate the run stands at is held for the repository's
    /// project manager, who answers it first (local ADR 0080 §3); null when no project manager was
    /// checked in as the run reached it. While it holds, the gate is routed nowhere else.</summary>
    public DateTimeOffset? ProjectManagerHoldUntil { get; set; }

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
    /// failures in a row count (local ADR 0081 §7).</summary>
    public DateTimeOffset? BlockedAt { get; set; }

    /// <summary>When the run passed its last step, or null while it has not.</summary>
    public DateTimeOffset? DoneAt { get; set; }

    /// <summary>When the run ended — passed its last step, or stopped blocked — or null while it
    /// runs. A run kept before these times were recorded never reads as ended.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public DateTimeOffset? EndedAt => Done ? DoneAt : BlockedAt;
}

/// <summary>A gate the run passed over because its condition did not match the run (local ADR
/// 0081 §5). It is never an approval: the run's <c>approval</c> stays <c>pending</c>.</summary>
/// <param name="Step">The gate's step id.</param>
/// <param name="Gate">The gate's kind, such as <c>personal-validation</c>.</param>
/// <param name="Condition">The condition as the configuration wrote it.</param>
/// <param name="Reason">Why it did not match, in a sentence.</param>
public sealed record SkippedGate(string Step, string Gate, string Condition, string Reason);

/// <summary>
/// The answer a gate holds (local ADR 0081 §5), in the engine's terms.
/// </summary>
/// <param name="Decision"><c>approve</c>, <c>revise</c> or <c>decline</c> for a decision gate;
/// <c>cleared</c> or <c>parked</c> for a fact gate.</param>
/// <param name="Note">The words behind it: the person's for Revise and Approve + follow-up, the
/// stand-in's findings, or why a gate parked.</param>
/// <param name="Choice">The answer the Personal Validation question gave — <c>approve</c>,
/// <c>approve-follow-up</c>, <c>revise</c> or <c>reject</c> — or null.</param>
/// <param name="FollowUpEntryId">The entry Approve + follow-up filed, or null.</param>
/// <param name="By"><c>person</c>, <c>session</c>, <c>stand-in</c> or <c>project-manager</c>; null for a fact.</param>
/// <param name="Provider">The stand-in reviewer's provider, or null.</param>
/// <param name="Model">The stand-in reviewer's model, or null.</param>
/// <param name="At">When the answer was recorded.</param>
public sealed record GateDecision(
    string Decision,
    string? Note,
    string? Choice,
    Guid? FollowUpEntryId,
    string? By,
    string? Provider,
    string? Model,
    DateTimeOffset At);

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
    /// approval (local ADR 0080 §3).</summary>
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
}
