namespace Backlog.Modules.Sync.Abstractions.DataTransferObjects.KnowledgeEvents;

/// <summary>
/// An attachment request as it arrives from the phone: attach the Inbox note
/// <paramref name="NoteId"/> to the knowledge event <paramref name="EventId"/> as a Talk note.
/// Plain data, with no serialization attribute; <see cref="EventAttachmentReplicaDocuments"/>
/// writes and reads it on the task feed, and Events' adapters map it to Events' own request.
/// </summary>
/// <remarks>Term: .devbook/domain/events/domain.md#attachment-request; decision: local ADR 0085 §11</remarks>
/// <param name="RequestId">The request's own id: the document it travelled as.</param>
/// <param name="EventId">The knowledge event, or <see cref="Guid.Empty"/> when the document named none.</param>
/// <param name="NoteId">The Inbox note, or <see cref="Guid.Empty"/> when the document named none.</param>
/// <param name="NoteTitle">The note's title as the phone showed it, kept on the link.</param>
public sealed record EventAttachmentRequestDto(Guid RequestId, Guid EventId, Guid NoteId, string? NoteTitle);
