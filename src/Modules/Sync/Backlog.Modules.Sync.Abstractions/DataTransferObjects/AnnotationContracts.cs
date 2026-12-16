namespace Backlog.Modules.Sync.Abstractions.DataTransferObjects;

/// <summary>
/// One remark on a Devbook chapter as it crosses the wire — what the desktop's
/// annotation store holds, field for field, and nothing the replica has to
/// understand. No owner and no device id: both come from the caller's validated token.
/// </summary>
/// <remarks>Decision: local ADR 0011 §The record and the port</remarks>
/// <param name="RepositoryAlias">Which repository the chapter is in, as its
/// registry alias.</param>
/// <param name="ChapterPath">The chapter, repository-relative and forward-slashed
/// — <c>.devbook/domain/devbook/features.md</c>.</param>
/// <param name="BlockIndex">Which rendered block the remark hangs off, from zero.</param>
/// <param name="Body">What was said. Markdown, and possibly empty while a fresh
/// remark is still being typed — the desktop does not push an empty one.</param>
/// <param name="Author">Who said it, as the writing machine's own label. A
/// display name, never an identity: the device id is that, and the service
/// stamps it.</param>
/// <param name="CreatedAt">When the remark was first made, on the device that
/// made it.</param>
/// <param name="Resolved">Whether it has been dealt with. A resolved remark
/// stays visible and quiet rather than disappearing.</param>
/// <param name="BlockHash">A short digest of what the anchored block said, so
/// the receiving device can tell whether <paramref name="BlockIndex"/> still
/// names the right block in its own copy of the chapter. Optional and trailing:
/// a payload without one deserializes to null and anchors by index alone.</param>
/// <param name="Kind">What the remark is: one of
/// <see cref="AnnotationRecordLimits.Kinds"/>. Optional and trailing: a payload
/// without it reads as a <c>comment</c>.</param>
/// <param name="Branch">The branch the chapter was read from when the remark was
/// left, or null for the default branch.</param>
/// <param name="Quote">The passage the reader had selected inside the block when
/// the remark was left, as plain text, or null when nothing was. Context for the
/// reader, never part of the anchor. Optional and trailing; a tombstone carries none.</param>
public sealed record AnnotationPayload(
    string RepositoryAlias,
    string ChapterPath,
    int BlockIndex,
    string Body,
    string Author,
    DateTimeOffset CreatedAt,
    bool Resolved,
    string? BlockHash = null,
    string? Kind = null,
    string? Branch = null,
    string? Quote = null);

/// <summary>
/// One remark's state at one moment, as a device pushes it or pulls it. The
/// same shape as <see cref="TaskChange"/> and under the same rule: whole
/// document last-write-wins, and a deletion travels as a tombstone with
/// <see cref="DeletedAt"/> set rather than as an absence a device that has been
/// offline could not tell from "never seen".
/// </summary>
public sealed record AnnotationChange(Guid Id, DateTimeOffset UpdatedAt, DateTimeOffset? DeletedAt, AnnotationPayload Annotation);

/// <summary>
/// A change as it comes back out of the replica: the change itself, the device
/// that wrote it, and the store's own ordering stamp — see
/// <see cref="TaskChangeRecord"/> for why both are on the way out and neither
/// on the way in.
/// </summary>
public sealed record AnnotationChangeRecord(AnnotationChange Change, Guid DeviceId, long ServerTimestamp);

/// <summary>A batch of changes from one device.</summary>
public sealed record PushAnnotationsRequest(IReadOnlyList<AnnotationChange> Annotations);

/// <summary>How many changes the replica took. No per-item result, because a
/// whole-document upsert has nothing to reject.</summary>
public sealed record PushAnnotationsResponse(int Accepted);

/// <summary>One page of the owner's annotation feed, and where to resume. The
/// contract is <see cref="PullTasksResponse"/>'s: <paramref name="Since"/> is
/// always fresh, and only <paramref name="HasMore"/> being false ends a
/// client's loop.</summary>
public sealed record PullAnnotationsResponse(IReadOnlyList<AnnotationChangeRecord> Annotations, string Since, bool HasMore);
