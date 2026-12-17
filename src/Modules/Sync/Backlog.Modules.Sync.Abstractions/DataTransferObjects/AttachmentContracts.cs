using System.Text.Json;
using System.Text.Json.Serialization;

namespace Backlog.Modules.Sync.Abstractions.DataTransferObjects;

/// <summary>
/// Metadata of one file a capture names, never its bytes. <paramref name="Id"/> is minted by
/// the client, which uploads the bytes under it through <c>PUT /api/sync/attachments/{id}</c>
/// before it posts the capture. <paramref name="Sha256"/> is the lowercase hex digest of the
/// bytes; the service checks it against what it stored.
/// </summary>
/// <remarks>Decision: local ADR 0014 §The capture document</remarks>
public sealed record AttachmentMetadata(Guid Id, string Name, string ContentType, long SizeBytes, string Sha256)
{
    /// <summary>What this build has no member for, carried through as it
    /// arrived — see <see cref="TaskPayload.Unrecognised"/>. The record travels
    /// inside the task document, so it keeps the same rule as every other part of
    /// that document.</summary>
    [JsonExtensionData]
    public IDictionary<string, JsonElement>? Unrecognised { get; init; }
}

/// <summary>
/// What the attachment store holds under one id: the type it will be served
/// with, how many bytes, and their digest. The answer to an upload, and what a
/// repeated upload is compared with. The file name is not here: it belongs to
/// the capture that names the attachment, not to the bytes.
/// </summary>
public sealed record StoredAttachment(Guid Id, string ContentType, long SizeBytes, string Sha256);
