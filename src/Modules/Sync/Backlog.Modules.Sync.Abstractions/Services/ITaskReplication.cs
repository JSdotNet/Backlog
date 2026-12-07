using Backlog.Modules.Sync.Abstractions.DataTransferObjects;

namespace Backlog.Modules.Sync.Abstractions.Services;

/// <summary>What <see cref="ITaskReplication.ApplyAsync"/> did with one task document.</summary>
public enum TaskReplicaOutcome
{
    /// <summary>The copy was a later version than this device's, or this device held none,
    /// and it was written.</summary>
    Written,

    /// <summary>This device already holds that version or a later one. Nothing was written:
    /// the document is this device's own echo, a replayed page, or older.</summary>
    Held,

    /// <summary>The document does not read as a task — a token this build does not know,
    /// a value the aggregate refuses. Nothing was written.</summary>
    Unreadable,
}

/// <summary>What one task document came to: the outcome, and the title and deletion the
/// activity log names it by when it was written.</summary>
public sealed record TaskReplicaResult(TaskReplicaOutcome Outcome, string Title, bool Deleted)
{
    /// <summary>Nothing written: an echo, a replay, or an older copy.</summary>
    public static TaskReplicaResult Held(TaskChange change) =>
        new(TaskReplicaOutcome.Held, change?.Task.Title ?? string.Empty, change?.DeletedAt is not null);

    /// <summary>Nothing written: the document does not read as a task.</summary>
    public static TaskReplicaResult Unreadable(TaskChange change) =>
        new(TaskReplicaOutcome.Unreadable, change?.Task.Title ?? string.Empty, change?.DeletedAt is not null);
}

/// <summary>
/// The Work documents that ride the task feed beside tasks, one member per document the exchange
/// routes apart (local ADR 0018, 0032, 0035, 0036). The exchange reads the kind token and names the
/// document; Work maps it.
/// </summary>
public enum TaskFeedDocument
{
    /// <summary>The roadmap plan, one document under <see cref="DataTransferObjects.TaskFeed.TaskFeedKinds.PlanId"/>.</summary>
    Plan,

    /// <summary>The planning pace, one document under <see cref="DataTransferObjects.TaskFeed.TaskFeedKinds.PaceId"/>.</summary>
    Pace,

    /// <summary>The My Day preferences, one document.</summary>
    MyDayPreferences,

    /// <summary>The iteration settings, one document.</summary>
    IterationSettings,

    /// <summary>A goal, one document per goal.</summary>
    Goal,

    /// <summary>An impediment, one document per impediment.</summary>
    Impediment,

    /// <summary>The stand-up context a desktop writes for the phone; a desktop takes nothing
    /// from it, so it is only ever listed.</summary>
    StandUpContext,
}

/// <summary>What Work did with one of its whole documents the exchange offered it.</summary>
public enum TaskFeedDocumentOutcome
{
    /// <summary>The copy was later than the local one, or there was none, and it replaced it
    /// whole.</summary>
    Taken,

    /// <summary>The copy carries the stamp the local one already has. Nothing was written.</summary>
    Echo,

    /// <summary>The copy is older than the local one and was refused. Nothing was written.</summary>
    Refused,

    /// <summary>The copy does not read as the document it claims to be. The local one was left
    /// as it was.</summary>
    Unreadable,

    /// <summary>This head keeps no such document, so it is skipped and left on the replica for
    /// a build that does (local ADR 0078, decision Q3).</summary>
    NotKept,
}

/// <summary>What Work did with an <c>impediment-edit</c> the phone asked for. The member names
/// are Work's answers, so the exchange's log reads as it did.</summary>
public enum ImpedimentEditRequestOutcome
{
    /// <summary>The impediment was changed and saved.</summary>
    Applied,

    /// <summary>The impediment already says what the edit asks for. Nothing was written.</summary>
    Unchanged,

    /// <summary>The field no longer says what the phone saw, so the newer change stands.</summary>
    Stale,

    /// <summary>The impediment refused the change. Nothing was written.</summary>
    Refused,

    /// <summary>This device holds no impediment by that id yet. Nothing was written; it may
    /// arrive later in the same pull.</summary>
    Unknown,

    /// <summary>The document does not read as an edit. Nothing was written.</summary>
    Unreadable,

    /// <summary>This head applies no impediment edit, so the edit stays on the replica for a
    /// desktop that does (local ADR 0078, decision Q3).</summary>
    NotKept,
}

/// <summary>An impediment edit's outcome, and the impediment it names — <see cref="Guid.Empty"/>
/// where Work could not read one — so the exchange can name it in what it logs.</summary>
public sealed record ImpedimentEditRequestResult(ImpedimentEditRequestOutcome Outcome, Guid ImpedimentId = default)
{
    /// <summary>This head applies no impediment edit.</summary>
    public static ImpedimentEditRequestResult NotKept { get; } = new(ImpedimentEditRequestOutcome.NotKept);

    /// <summary>The document does not read as an edit.</summary>
    public static ImpedimentEditRequestResult Unreadable { get; } = new(ImpedimentEditRequestOutcome.Unreadable);
}

/// <summary>
/// The port the task exchange reads this device's tasks and Work's whole documents from and hands
/// other devices' copies to (local ADR 0074 §2, ADR 0078). Work answers it in its adapters: the
/// wire shape is mapped there, and which copy wins is Work's rule (<c>TaskReplicaMerge</c> and the
/// document replications in <c>Backlog.Modules.Work</c>). The exchange routes the task feed by
/// kind, keeps the cursor, the watermarks and the per-document marks, retires the phone's edits,
/// and never looks inside a document.
/// <para>
/// One port for every Work document rather than one per kind: a head that keeps no such
/// document answers <see cref="TaskFeedDocumentOutcome.NotKept"/>, lists nothing, and says it
/// does not <see cref="Keeps"/> it, so the exchange logs and counts it as it did a head composed
/// without that document's port.
/// </para>
/// </summary>
public interface ITaskReplication
{
    /// <summary>Raised after a task or one of Work's documents was written on this machine by a
    /// local change — never for a copy this port took — so the sync loop can push it within
    /// seconds rather than on its next tick. It may arrive on any thread.</summary>
    event Action? Changed;

    /// <summary>Every task changed on this device after <paramref name="watermark"/>,
    /// tombstones included, as the documents the push sends, in the order the store lists
    /// them.</summary>
    Task<IReadOnlyList<TaskChange>> ListChangedSinceAsync(
        DateTimeOffset watermark,
        CancellationToken cancellationToken = default);

    /// <summary>Offers a task document that arrived from another device. Written when it is
    /// a later version than this device's copy, or this device holds none; never moves a
    /// task backwards.</summary>
    Task<TaskReplicaResult> ApplyAsync(TaskChange change, CancellationToken cancellationToken = default);

    /// <summary>Whether this head keeps <paramref name="document"/> — what the exchange asks
    /// before it replays the feed once for a kind this build learned to take.</summary>
    bool Keeps(TaskFeedDocument document);

    /// <summary>Every copy of <paramref name="document"/> this device holds, as the documents the
    /// push sends — none for a document never saved here, or not kept on this head.</summary>
    Task<IReadOnlyList<TaskChange>> ListDocumentsAsync(
        TaskFeedDocument document,
        CancellationToken cancellationToken = default);

    /// <summary>Offers a copy of <paramref name="document"/> that arrived from another device. A
    /// later stamp is taken whole; an equal one is an echo and an older one is refused, neither
    /// writing anything.</summary>
    Task<TaskFeedDocumentOutcome> ApplyDocumentAsync(
        TaskFeedDocument document,
        TaskChange change,
        CancellationToken cancellationToken = default);

    /// <summary>Applies an <c>impediment-edit</c> the phone asked for, through Work's impediment
    /// features, while the field it changes still says what the phone saw.</summary>
    Task<ImpedimentEditRequestResult> ApplyImpedimentEditAsync(
        TaskChange change,
        CancellationToken cancellationToken = default);
}
