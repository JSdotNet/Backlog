using Backlog.Modules.Sync.Abstractions.DataTransferObjects;

namespace Backlog.Modules.Sync.Abstractions.Services;

/// <summary>What the Inbox did with a capture or a note document the task exchange handed it.</summary>
public enum NoteIntakeOutcome
{
    /// <summary>New here, and filed.</summary>
    Received,

    /// <summary>Taken back: the other device withdrew a capture, or archived a note.</summary>
    Withdrawn,

    /// <summary>A later wording of one this device holds, and written.</summary>
    Updated,

    /// <summary>Held already: the document is an echo or a replay. Nothing was written.</summary>
    AlreadyKnown,

    /// <summary>Nothing to do with it here. Nothing was written.</summary>
    Ignored,

    /// <summary>The Inbox refused the document — a value its aggregate does not take. Nothing
    /// was written; <see cref="NoteIntake.Refusal"/> says why.</summary>
    Unreadable,

    /// <summary>This head keeps no inbox for the document, so it stays on the replica for a
    /// device that does (local ADR 0078, decision Q3).</summary>
    NotKept,
}

/// <summary>One capture or note document's outcome, and the refusal behind an
/// <see cref="NoteIntakeOutcome.Unreadable"/> one, which the exchange logs as it skips it.</summary>
public sealed record NoteIntake(NoteIntakeOutcome Outcome, Exception? Refusal = null)
{
    /// <summary>This head keeps no inbox for the document.</summary>
    public static NoteIntake NotKept { get; } = new(NoteIntakeOutcome.NotKept);
}

/// <summary>
/// An acknowledgement the Inbox holds for the push: this device dealt with a capture, or
/// archived or deleted a note, and the other devices should drop it. The exchange sends each
/// as a tombstone of the document it acknowledges.
/// </summary>
/// <param name="Id">The capture's or the note's id — the document the tombstone retires.</param>
/// <param name="Title">What the activity log names it by.</param>
/// <param name="CapturedAt">When it was first captured, the tombstone's creation stamp.</param>
/// <param name="AcknowledgedAt">When it was dealt with here, the tombstone's stamp.</param>
/// <param name="IsNote">A note's or a meeting's, whose tombstone is a note document so the
/// phone's Inbox drops it; otherwise a capture's.</param>
public sealed record NoteAcknowledgement(Guid Id, string Title, DateTimeOffset CapturedAt, DateTimeOffset AcknowledgedAt, bool IsNote);

/// <summary>
/// The port the task exchange hands captures and notes to, and reads the notes and the
/// acknowledgements it pushes from (local ADR 0078). The Inbox answers it in its adapters: a
/// document is mapped to and from the Inbox's shapes there, and whether a capture or a note is
/// taken, and which copy wins, is the Inbox's rule. The exchange routes by kind token, logs what
/// moved and sends the tombstones; it never looks inside a capture or a note.
/// <para>
/// Registered on every head that replicates tasks; a head with no inbox store behind it answers
/// <see cref="NoteIntakeOutcome.NotKept"/> and lists nothing, so the documents stay on the replica.
/// </para>
/// </summary>
public interface INoteReplication
{
    /// <summary>Offers a capture document another device wrote.</summary>
    Task<NoteIntake> ReceiveCaptureAsync(TaskChange change, CancellationToken cancellationToken = default);

    /// <summary>Offers a note document another device wrote.</summary>
    Task<NoteIntake> ReceiveNoteAsync(TaskChange change, CancellationToken cancellationToken = default);

    /// <summary>The notes edited on this device and not yet pushed, oldest edit first, as the
    /// documents the push sends.</summary>
    Task<IReadOnlyList<TaskChange>> ListPendingNotesAsync(CancellationToken cancellationToken = default);

    /// <summary>Marks <paramref name="pushed"/> — documents <see cref="ListPendingNotesAsync"/>
    /// listed — as answered by the replica, each at the stamp it went out with.</summary>
    Task NotesPushedAsync(IReadOnlyList<TaskChange> pushed, CancellationToken cancellationToken = default);

    /// <summary>The acknowledgements waiting to leave this device.</summary>
    Task<IReadOnlyList<NoteAcknowledgement>> ListPendingAcknowledgementsAsync(CancellationToken cancellationToken = default);

    /// <summary>Marks the acknowledgements of <paramref name="ids"/> as sent.</summary>
    Task AcknowledgementsSentAsync(IReadOnlyList<Guid> ids, CancellationToken cancellationToken = default);
}
