namespace Backlog.Modules.Sync.Abstractions.DataTransferObjects;

/// <summary>
/// Capture pushed from a device into the sync layer. <c>InboxEndpoints</c> bounds every field.
/// <paramref name="Id"/> is the client's own id, sent on every retry, so a retry of a stored
/// capture is answered 200 with it; null lets the service mint one. <paramref name="Tags"/> are
/// names with or without the <c>#</c>, <paramref name="Person"/> with or without the <c>@</c>.
/// <paramref name="Attachments"/> names files already uploaded. <paramref name="CapturedAt"/> is
/// when the device made the capture, refused when too far from the service's clock; null stamps it
/// on arrival.
/// </summary>
/// <remarks>Rule: .devbook/domain/inbox/domain.invariants.md#invariant-a-person-is-never-a-tag
/// Rule: .devbook/domain/sync/requirements.md#requirement-a-captures-time-is-near-the-services-clock
/// Decision: local ADR 0014 §The capture document</remarks>
public sealed record CaptureRequest(
    string Title,
    string Source,
    Guid? Id = null,
    string? BodyMd = null,
    IReadOnlyList<string>? Tags = null,
    string? Person = null,
    IReadOnlyList<AttachmentMetadata>? Attachments = null,
    DateTimeOffset? CapturedAt = null);

/// <summary>
/// The phone rewording one of its captures before the desktop decides it, sent
/// to <c>PUT /api/sync/inbox/{id}</c>. The new <paramref name="Title"/> and
/// <paramref name="BodyMd"/> replace the stored ones whole; a null body means the
/// capture has none. Nothing else a capture said can change, so the request has
/// no field for it. Both are bounded as a new capture's are, at the edge.
/// </summary>
public sealed record CaptureEditRequest(string Title, string? BodyMd = null);

/// <summary>
/// An unsynced capture awaiting pickup by the desktop. It names no owner: the service reads that
/// from the caller's token (<see cref="SyncClaims"/>). <paramref name="Person"/> is split back out
/// of the <c>@name</c> tag it travels as. <paramref name="Attachments"/> is metadata only; the
/// bytes are fetched one by one from the attachment store.
/// </summary>
public sealed record InboxItem(
    Guid Id,
    string Title,
    string Source,
    DateTimeOffset CapturedAt,
    string? BodyMd = null,
    IReadOnlyList<string>? Tags = null,
    string? Person = null,
    IReadOnlyList<AttachmentMetadata>? Attachments = null);
