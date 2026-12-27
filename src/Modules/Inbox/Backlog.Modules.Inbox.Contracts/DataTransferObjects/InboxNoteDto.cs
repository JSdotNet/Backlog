namespace Backlog.Modules.Inbox.Contracts.DataTransferObjects;

/// <summary>
/// A note as it crosses the replica (<c>.devbook/architecture/06-runtime-view.md#mobile-note-sync</c>): an Inbox Item of
/// kind <c>note</c>, reduced to what the phone and the desktop share. <paramref name="Id"/> is the note's id on every
/// device; <paramref name="UpdatedAt"/> its last-write-wins stamp; <paramref name="DeletedAt"/> is set on a tombstone.
/// <paramref name="Channel"/> is the capture source it was made through, <c>mobile</c> on the phone.
/// <paramref name="Attachments"/> name files already in the attachment store, metadata only (local ADR 0087 §9).
/// <paramref name="Kind"/> is <c>note</c> or <c>meeting</c> (<c>.devbook/domain/inbox/domain.md#meeting</c>); it sets the
/// kind of an item the receiving side creates and never changes one it holds.
/// </summary>
public sealed record InboxNoteDto(
    Guid Id,
    string Title,
    string? BodyMd,
    string Channel,
    DateTimeOffset CapturedAt,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? DeletedAt = null,
    IReadOnlyList<string>? Tags = null,
    IReadOnlyList<InboxCaptureAttachmentDto>? Attachments = null,
    string Kind = InboxEnumMap.NoteKind);
