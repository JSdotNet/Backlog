using Backlog.Modules.Inbox.Abstractions;
using Backlog.Modules.Inbox.Abstractions.DataTransferObjects;
using Backlog.Modules.Inbox.Abstractions.Services;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using Backlog.Modules.Sync.Abstractions.Services;

namespace Backlog.Modules.Inbox.Adapters.Sync;

/// <summary>
/// The Inbox's answer to <see cref="INoteReplication"/> (local ADR 0078): a capture or a note
/// document mapped to the Inbox's own shapes and handed to its intake, note and outbox ports,
/// whose rules decide what is taken. Each of the three is optional, as it was to the exchange
/// before: a head that keeps no inbox store composes none, and its documents are answered
/// <see cref="NoteIntakeOutcome.NotKept"/> and stay on the replica.
/// <para>
/// A document the Inbox refuses — its aggregate throws <see cref="FormatException"/> or
/// <see cref="ArgumentException"/> on a value it does not take — is answered
/// <see cref="NoteIntakeOutcome.Unreadable"/> with the refusal, never thrown on, so the
/// exchange skips it and applies the rest of the page.
/// </para>
/// </summary>
public sealed class NoteReplication(
    IInboxIntake? intake = null,
    IInboxNoteReplication? notes = null,
    IInboxCaptureOutbox? outbox = null) : INoteReplication
{
    public async Task<NoteIntake> ReceiveCaptureAsync(TaskChange change, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(change);

        if (intake is null) return NoteIntake.NotKept;

        try
        {
            return Of(await intake.ReceiveAsync(ToCapture(change), cancellationToken).ConfigureAwait(false));
        }
        catch (Exception refusal) when (refusal is FormatException or ArgumentException)
        {
            return new NoteIntake(NoteIntakeOutcome.Unreadable, refusal);
        }
    }

    public async Task<NoteIntake> ReceiveNoteAsync(TaskChange change, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(change);

        if (notes is null) return NoteIntake.NotKept;

        try
        {
            return Of(await notes.ReceiveAsync(NoteReplicaDocuments.ToNote(change), cancellationToken).ConfigureAwait(false));
        }
        catch (Exception refusal) when (refusal is FormatException or ArgumentException)
        {
            return new NoteIntake(NoteIntakeOutcome.Unreadable, refusal);
        }
    }

    public async Task<IReadOnlyList<TaskChange>> ListPendingNotesAsync(CancellationToken cancellationToken = default)
    {
        if (notes is null) return [];

        var pending = await notes.ListPendingAsync(cancellationToken).ConfigureAwait(false);
        return [.. pending.Select(NoteReplicaDocuments.ToChange)];
    }

    /// <summary>Marks the notes pushed by id and the stamp each went out with — all the
    /// Inbox's mark reads — so a note edited again since stays pending.</summary>
    public Task NotesPushedAsync(IReadOnlyList<TaskChange> pushed, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(pushed);

        return notes is null
            ? Task.CompletedTask
            : notes.MarkPushedAsync([.. pushed.Select(NoteReplicaDocuments.ToNote)], cancellationToken);
    }

    public async Task<IReadOnlyList<NoteAcknowledgement>> ListPendingAcknowledgementsAsync(CancellationToken cancellationToken = default)
    {
        if (outbox is null) return [];

        var pending = await outbox.ListPendingAsync(cancellationToken).ConfigureAwait(false);
        return [.. pending.Select(ack => new NoteAcknowledgement(
            ack.CaptureId, ack.Title, ack.CapturedAt, ack.AcknowledgedAt, InboxEnumMap.IsNoteKind(ack.Kind)))];
    }

    public Task AcknowledgementsSentAsync(IReadOnlyList<Guid> ids, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(ids);

        return outbox is null ? Task.CompletedTask : outbox.MarkSentAsync(ids, cancellationToken);
    }

    /// <summary>Member for member, with no default arm, so an outcome the Inbox adds fails the
    /// build (CS8509) until the exchange is told what it means.</summary>
    private static NoteIntake Of(InboxIntakeOutcome outcome) => outcome switch
    {
        InboxIntakeOutcome.Received => new(NoteIntakeOutcome.Received),
        InboxIntakeOutcome.Withdrawn => new(NoteIntakeOutcome.Withdrawn),
        InboxIntakeOutcome.Updated => new(NoteIntakeOutcome.Updated),
        InboxIntakeOutcome.AlreadyKnown => new(NoteIntakeOutcome.AlreadyKnown),
        InboxIntakeOutcome.Ignored => new(NoteIntakeOutcome.Ignored),
    };

    /// <summary>The capture as the Inbox wants it: the document's id, title,
    /// source, stamps, body, tags, person and the files it names, and nothing
    /// else of the task shape around them. The files travel as metadata; the
    /// intake fetches their bytes itself and records a fetch that fails on the
    /// item rather than throwing, so a file can never be why a page stalls. The tombstone stamp travels as <c>WithdrawnAt</c>; a source
    /// the service did not record is filed as unknown rather than dropped.
    /// <para>
    /// The service writes the capture's person among the document's tags as
    /// <c>@name</c> — the task shape has no field for one — and refuses any other
    /// tag carrying the sigil, so the first such tag is the person and the rest
    /// are tags. A second one cannot come from the service, and is dropped
    /// here rather than stored as a tag.
    /// </para></summary>
    private static InboxCaptureDto ToCapture(TaskChange change)
    {
        var tags = change.Task.Tags ?? [];
        var person = tags.FirstOrDefault(tag => tag.StartsWith('@'));

        return new(
            change.Id,
            change.Task.Title,
            change.Task.SourceInboxId ?? "unknown",
            change.Task.CreatedAt,
            change.UpdatedAt,
            change.DeletedAt,
            BodyMd: string.IsNullOrWhiteSpace(change.Task.ContentMd) ? null : change.Task.ContentMd,
            Tags: [.. tags.Where(tag => !tag.StartsWith('@'))],
            Person: person,
            Attachments: change.Task.Attachments is { Count: > 0 } attachments
                ? [.. attachments.Select(attachment => new InboxCaptureAttachmentDto(
                    attachment.Id, attachment.Name, attachment.ContentType, attachment.SizeBytes, attachment.Sha256))]
                : null);
    }
}
