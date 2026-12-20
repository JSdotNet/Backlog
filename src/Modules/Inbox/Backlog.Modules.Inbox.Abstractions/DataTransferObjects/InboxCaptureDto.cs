namespace Backlog.Modules.Inbox.Abstractions.DataTransferObjects;

/// <summary>
/// A capture as a channel hands it to the module — the sync client with a replica document, or a source monitor with a feed entry.
/// <paramref name="Id"/> is the capture's own id, which the item reuses (.devbook/domain/inbox/domain.invariants.md#invariant-a-synced-item-keeps-the-captures-id).
/// <paramref name="WithdrawnAt"/> is the replica tombstone stamp, null while live. <paramref name="SourceUrl"/> and <paramref name="BodyMd"/>
/// are those of <c>.devbook/domain/capture/domain.md#itemcaptured</c>; null reads the title. <paramref name="ReplicaBacked"/> is false for a
/// capture the replica never held, so no tombstone is pushed for it. <paramref name="Tags"/> (with or without <c>#</c>) and <paramref name="Person"/>
/// (<c>@name</c> or bare) are what the channel said beyond the text. <paramref name="Kind"/> (a content-kind slug, kept as written) and <paramref name="ListId"/>
/// (a list the caller checked exists) are an import manifest's facts (local ADR 0100). <paramref name="Attachments"/> are the files the capture names,
/// metadata only (local ADR 0087 §9); null or empty for none. <paramref name="Event"/> is what an event page capture found
/// (<c>.devbook/domain/inbox/domain.md#event-facts</c>), null for every other channel. Kind, list and event never touch an item already here.</summary>
public sealed record InboxCaptureDto(
    Guid Id,
    string Title,
    string Channel,
    DateTimeOffset CapturedAt,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? WithdrawnAt,
    string? SourceUrl = null,
    string? BodyMd = null,
    bool ReplicaBacked = true,
    IReadOnlyList<string>? Tags = null,
    string? Person = null,
    string? Kind = null,
    Guid? ListId = null,
    IReadOnlyList<InboxCaptureAttachmentDto>? Attachments = null,
    InboxEventFactsDto? Event = null);
