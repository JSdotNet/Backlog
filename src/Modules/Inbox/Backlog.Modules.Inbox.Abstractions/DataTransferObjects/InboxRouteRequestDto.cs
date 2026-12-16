namespace Backlog.Modules.Inbox.Abstractions.DataTransferObjects;

/// <summary>
/// The published language of <c>ItemTriaged</c> when the route is Tasks (<c>.devbook/domain/inbox/domain.md#itemtriaged</c>),
/// in the Inbox's own words; the entry text is Work's grammar (local ADR 0002), known only to the
/// <see cref="Services.IInboxBacklogTarget"/> adapter.
/// </summary>
/// <param name="InboxItemId">The item being routed; stamped on every entry as its <c>SourceInboxId</c>.</param>
/// <param name="Tags">Bare names, no <c>#</c>; never a person (.devbook/domain/inbox/domain.invariants.md#invariant-a-person-is-never-a-tag).</param>
/// <param name="RepoIds">Registry ids (<c>owner/name</c>), one entry each. Empty means one entry with no repository.</param>
/// <param name="AttachmentPath">The item's attachment folder when it arrived with files, else null; every entry points at it.</param>
/// <param name="AfterItems">In a batch, the other items of the batch this one comes after, as item ids, since entry ids are known
/// only once the document is written. Null or empty on a single route.</param>
/// <param name="AfterTasks">In a batch, the backlog tasks this one comes after, as <see cref="DependencyTarget.After"/> values. Null or empty on a single route.</param>
/// <param name="EntryType">On a single route, one of <see cref="InboxEntryTypes.All"/>, lower-case; null for a task, and always in a batch.</param>
/// <param name="Attached">The captures archived as duplicates of this item at any distance, as title and link, oldest first;
/// the captures themselves are not changed. Null or empty when there are none.</param>
/// <param name="DueOn">On a single route, the due date every entry is given; null for none, and always null in a batch.</param>
/// <param name="InMyDayOn">On a single route, the day every entry is picked for in My Day; null for none, and always null in a batch.</param>
/// <param name="CompletedOn">On Done now, the day the one entry is ticked off and made Done (local ADR 0054); null otherwise.</param>
/// <param name="WaitingFor">On Waiting for, who every entry waits on and the optional follow-up day (local ADR 0054 §4); null otherwise.</param>
public sealed record InboxRouteRequestDto(
    Guid InboxItemId,
    string Title,
    string BodyMd,
    string? SourceUrl,
    IReadOnlyList<string> Tags,
    IReadOnlyList<string> RepoIds,
    string? AttachmentPath = null,
    IReadOnlyList<Guid>? AfterItems = null,
    IReadOnlyList<string>? AfterTasks = null,
    string? EntryType = null,
    IReadOnlyList<InboxAttachedDuplicateDto>? Attached = null,
    DateOnly? DueOn = null,
    DateOnly? InMyDayOn = null,
    DateOnly? CompletedOn = null,
    InboxWaitingForDto? WaitingFor = null);

/// <summary>A capture archived as a duplicate of the item being routed, as the
/// route carries it: what it was called and the link it arrived with, if
/// any.</summary>
public sealed record InboxAttachedDuplicateDto(string Title, string? SourceUrl);
