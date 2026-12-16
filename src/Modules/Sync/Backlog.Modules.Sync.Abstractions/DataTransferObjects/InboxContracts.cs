namespace Backlog.Modules.Sync.Abstractions.DataTransferObjects;

/// <summary>
/// Capture pushed from a device into the sync layer.
/// <para>
/// <paramref name="Title"/> and <paramref name="Source"/> are required; the rest
/// are optional and default to null. Every field is bounded at the edge that
/// accepts it — see <c>InboxEndpoints</c> — because a capture becomes a task
/// document, and an unbounded field is a document Cosmos refuses.
/// </para>
/// <para>
/// <paramref name="Id"/> is the client's own id for the capture, minted before
/// the first attempt and sent on every retry, so a retry after a timed-out 201
/// is answered 200 with the stored capture; null lets the service mint it.
/// </para>
/// <para>
/// <paramref name="Tags"/> are names, with or without the <c>#</c>.
/// <paramref name="Person"/> is who the thought is about or from, with or
/// without the <c>@</c>; a tag that reads as a person is refused.
/// </para>
/// <para>
/// <paramref name="Attachments"/> names files already uploaded through
/// <c>PUT /api/sync/attachments/{id}</c>; a capture naming one this owner has
/// not uploaded, or whose size or digest differs, is refused.
/// </para>
/// <para>
/// <paramref name="CapturedAt"/> is when the capture was made on the device;
/// the service keeps it within bounds of its own clock. Null stamps the capture
/// when it arrives.
/// </para>
/// </summary>
/// <remarks>Rule: .devbook/domain/inbox/domain.invariants.md#invariant-a-person-is-never-a-tag; decision: local ADR 0014 §The capture document</remarks>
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
/// An unsynced capture awaiting pickup by the desktop. No owner id: the service
/// reads the owner out of the caller's token (<see cref="SyncClaims"/>).
/// <para>
/// <paramref name="BodyMd"/>, <paramref name="Tags"/> and <paramref name="Person"/>
/// are optional, so a reader that knows only the first four reads the record
/// whole. The person is split back out of the <c>@name</c> tag it travels as.
/// <paramref name="Attachments"/> is the metadata of the files the capture
/// names; the bytes are fetched one by one from the attachment store.
/// </para>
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
