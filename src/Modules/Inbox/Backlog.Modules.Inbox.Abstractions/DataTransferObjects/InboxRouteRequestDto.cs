namespace Backlog.Modules.Inbox.Abstractions.DataTransferObjects;

/// <summary>
/// The published language of <c>ItemTriaged</c> when the route is Tasks
/// (<c>.devbook/domain/inbox/domain.md</c>): everything the Tasks context needs to make
/// an entry out of an inbox item, in the Inbox's own words.
/// <para>
/// No entry text here. How a title, some tags and a repository become a
/// metadata line is Tasks' grammar (local ADR 0002), and the adapter that
/// answers <see cref="Services.IInboxBacklogTarget"/> is the thing allowed to
/// know it — the module hands over facts and never composes a line of markdown.
/// </para>
/// </summary>
/// <param name="InboxItemId">The item being routed; the adapter stamps it on
/// every entry it creates as the entry's <c>SourceInboxId</c>.</param>
/// <param name="Tags">Bare names, no <c>#</c>. Person tags are never here — the
/// aggregate refuses them as tags.</param>
/// <param name="RepoIds">Registry ids (<c>owner/name</c>), one entry each. Empty
/// means one entry with no repository.</param>
/// <param name="AttachmentPath">The item's attachment folder when it arrived
/// with files, else null. Every entry made from the item points at it, so the
/// files go where the work goes.</param>
/// <param name="AfterItems">In a batch, the other items of the same batch this
/// one comes after — dependencies the person confirmed. Ids, not entry ids: which
/// of the target's entries the dependency names is known only once the adapter
/// has written the document, and a target left out of it is no dependency.
/// Null or empty on a single route.</param>
/// <param name="AfterTasks">In a batch, the tasks already in the backlog this
/// one comes after, each as the value its <c>after:</c> token is written with
/// (<see cref="DependencyTarget.After"/>). Null or empty on a single route.</param>
/// <param name="EntryType">On a single route, the kind of entry to make — one
/// of <see cref="InboxTriagePassDto.EntryTypes"/>, lower-case, as the triage
/// pass read it. Null for the target's own default, a task; always null in a
/// batch.</param>
/// <param name="Attached">The captures archived as duplicates of this item,
/// at any distance down the chain — "keep one, attach the other" — as their
/// title and link, oldest capture first; on a single route and in a batch
/// alike. The captures themselves are not changed: they stay what arrived, and
/// the adapter writes these as prose on the entry. Null or empty when there
/// are none.</param>
/// <param name="DueOn">On a single route, the due date every entry is given;
/// null for none, and always null in a batch.</param>
/// <param name="InMyDayOn">On a single route, the day every entry is picked
/// for in My Day — today, when the person asked for it; null for none, and
/// always null in a batch.</param>
/// <param name="CompletedOn">On Done now, the day the one entry is ticked off —
/// today — and the entry is made Done rather than a draft: the two-minute rule
/// (local ADR 0054). Null for every other route, and always null in a batch.</param>
/// <param name="WaitingFor">On Waiting for, who every entry waits on and the
/// optional day to follow up (local ADR 0054 §4); null for every other route,
/// and always null in a batch.</param>
/// <param name="PlanTag">On "Add to an existing plan…", the existing plan's tag
/// with its sigil — <c>+sync-polish</c> — which every entry carries to belong to
/// it. Null for every other route, and always null on a batch's items: a batch
/// carries its own tag on <see cref="InboxBatchRouteRequestDto"/>.</param>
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
    InboxWaitingForDto? WaitingFor = null,
    string? PlanTag = null);

/// <summary>A capture archived as a duplicate of the item being routed, as the
/// route carries it: what it was called and the link it arrived with, if
/// any.</summary>
public sealed record InboxAttachedDuplicateDto(string Title, string? SourceUrl);
