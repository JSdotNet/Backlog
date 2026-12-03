using Backlog.Modules.Inbox.Abstractions;
using Backlog.Modules.Inbox.Abstractions.DataTransferObjects;
using Backlog.Modules.Inbox.Abstractions.Services;
using Backlog.Modules.Inbox.DomainModels;
using Backlog.SharedKernel.Handlers;
using Backlog.SharedKernel.Results;

namespace Backlog.Modules.Inbox.Features.RouteToBacklog;

/// <summary>Turns an item into backlog entries — one per assigned repository, or
/// one untargeted entry — and records where they went. <c>ItemTriaged</c> with
/// the route set to Tasks, realised as a call on
/// <see cref="IInboxBacklogTarget"/> rather than an event.
/// <paramref name="EntryType"/> is the kind of entry to make, one of
/// <see cref="InboxTriagePassDto.EntryTypes"/> compared case-insensitively, or
/// null for a task. <paramref name="Schedule"/> is the due date and My Day
/// chosen beside Move to backlog, given to every entry; null for neither.
/// <paramref name="DoneNow"/> is the Done now decision (local ADR 0054): one
/// entry, made Done and ticked today, however many repositories the item names —
/// the work is already over, so there is nothing to fan out.
/// <paramref name="WaitingFor"/> is the Waiting for decision (local ADR 0054 §4):
/// the plain route, every entry made with who it waits on and the optional
/// follow-up date.
/// <paramref name="PlanTag"/> is "Add to an existing plan…": the existing plan's
/// <c>+tag</c>, its sigil optional, given to every entry; null for none.</summary>
public sealed record RouteToBacklogCommand(
    Guid Id,
    string? EntryType = null,
    InboxRouteScheduleDto? Schedule = null,
    bool DoneNow = false,
    InboxWaitingForDto? WaitingFor = null,
    string? PlanTag = null);

/// <summary>
/// The order of the two writes is the decision here. Tasks is asked first and
/// the item is only marked routed once Tasks has answered with ids, so a
/// failure on the far side leaves the item exactly as it was — unrouted, still
/// in the queue, and free to be tried again. The reverse order would leave an
/// item claiming entries that were never made. The cost is the opposite gap: a
/// crash between the two writes leaves entries with a source id and an item that
/// does not know about them, which the person can see in the backlog and which
/// routing again would only duplicate. The aggregate refuses a second routing,
/// so that case surfaces as an error rather than a second set of entries.
/// <para>
/// An item that arrived with files hands its folder to every entry it becomes,
/// as the entry's attachment, so the file goes where the work goes. The folder,
/// not the files: a task points at one place (Work's <c>Attachment</c>), and the
/// item's folder holds exactly its files. Handed on whether or not every file
/// arrived — the folder is still where they belong, and a Retry on the item
/// fills it in.
/// </para>
/// <para>
/// The captures archived as duplicates of the item, at any distance down the
/// chain — "keep one, attach the other" — go with it as facts, title and link, and the adapter writes them on
/// the entry. Read at route time rather than copied onto the kept item when the
/// duplicate was archived: only a note changes after it is captured
/// (<c>domain.md#content-kind</c>), and the restore that undoes the archive
/// clears the link, so an undone attach is simply no longer carried.
/// </para>
/// </summary>
public sealed class RouteToBacklogCommandHandler(
    IInboxItemRepository items,
    IInboxBacklogTarget target,
    TimeProvider clock,
    IInboxAttachmentFiles? attachmentFiles = null)
    : ICommandHandler<RouteToBacklogCommand, Result<InboxRoutedDto>>
{
    public async Task<Result<InboxRoutedDto>> Handle(
        RouteToBacklogCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        // The type goes into entry text as a word, so only the vocabulary's own
        // words get that far.
        var entryType = InboxTriagePassDto.EntryTypeOf(command.EntryType);
        if (entryType is null && !string.IsNullOrWhiteSpace(command.EntryType)) return InboxErrors.UnknownEntryType(command.EntryType.Trim());

        // Who it waits on goes into entry text as a token's value, so a blank one
        // — no waiting-for at all — or one a backtick would break is refused
        // before anything is made.
        if (command.WaitingFor is { IsValid: false }) return InboxErrors.WaitingForWhoRequired;

        // The plan's tag goes into entry text as a token too, so only a tag
        // the grammar reads as one gets that far.
        string? planTag = null;
        if (command.PlanTag is not null && (planTag = InboxPlanTag.Existing(command.PlanTag)) is null) return InboxErrors.PlanTagInvalid;

        var item = await items.GetAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (item is null) return InboxErrors.ItemNotFound;

        // The item and the home it goes to are one change set (local ADR 0071 §2).
        using var change = TriageChangeSet.Begin(item.Title);

        // Refused before Tasks is asked, so an item that cannot take the
        // routing costs no entries. The same guard the aggregate applies below;
        // stated here because "route twice" is the one mistake a double-click
        // makes and it should make no entry.
        if (Refusal(item) is { } refused) return refused;

        var today = DateOnly.FromDateTime(clock.GetLocalNow().DateTime);
        var request = RequestFor(item, attachmentFiles) with
        {
            EntryType = entryType,
            Attached = await AttachedAsync(item, cancellationToken).ConfigureAwait(false),
            DueOn = command.Schedule?.DueOn,
            // My Day is today's choice, so it is dated here, on the reader's
            // local calendar, rather than by whoever asked.
            InMyDayOn = command.Schedule is { AddToMyDay: true } ? today : null,
            WaitingFor = command.WaitingFor is { } waitingFor
                ? new InboxWaitingForDto(waitingFor.Who.Trim().ReplaceLineEndings(" "), waitingFor.FollowUpOn)
                : null,
            PlanTag = planTag,
        };

        // Done now: one task, ticked off today on the same local calendar. The
        // item's first repository, when it names any, is where it is recorded;
        // the rest are not fanned out to, because nothing is left to do there.
        if (command.DoneNow)
        {
            request = request with
            {
                RepoIds = request.RepoIds.Count > 0 ? [request.RepoIds[0]] : [],
                CompletedOn = today,
            };
        }

        var created = await target.CreateTasksAsync(request, cancellationToken).ConfigureAwait(false);
        return created switch
        {
            Ok<IReadOnlyList<Guid>>(var taskIds) => await RoutedAsync(taskIds).ConfigureAwait(false),
            Error error => error,
        };

        async Task<Result<InboxRoutedDto>> RoutedAsync(IReadOnlyList<Guid> taskIds)
        {
            // The repositories the entries went to: every one the item names, or —
            // for Done now — the one its single entry was made in.
            item.RouteToBacklog(taskIds, [.. request.RepoIds], clock.GetUtcNow());

            await items.SaveAsync(item, cancellationToken).ConfigureAwait(false);

            return new InboxRoutedDto(item.Id, taskIds);
        }
    }

    private async Task<IReadOnlyList<InboxAttachedDuplicateDto>> AttachedAsync(InboxItem kept, CancellationToken cancellationToken) =>
        AttachedTo(kept.Id, await items.ListAsync(cancellationToken).ConfigureAwait(false));

    /// <summary>
    /// The captures archived as duplicates of <paramref name="keptId"/>, at any
    /// distance, oldest capture first. Archiving names the root only for the
    /// item archived; a kept item archived later as another's duplicate keeps
    /// its own duplicates pointing at it, so the links are walked down from the
    /// root — every archived item whose chain reaches it. A seen-set stops a
    /// loop only a hand-edited store could hold, as the archive's own root walk
    /// does. A link to a task is not a duplicate of an item and is not followed.
    /// Shared with the batch route, so the kept item carries them whichever way
    /// it leaves.
    /// </summary>
    internal static IReadOnlyList<InboxAttachedDuplicateDto> AttachedTo(Guid keptId, IReadOnlyList<InboxItem> all)
    {
        var children = all
            .Where(item => item.DuplicateOf is not null && !item.DuplicateOfTask && item.Status is InboxStatus.Archived)
            .ToLookup(item => item.DuplicateOf!.Value);

        var seen = new HashSet<Guid> { keptId };
        var found = new List<InboxItem>();
        var pending = new Queue<Guid>([keptId]);

        while (pending.TryDequeue(out var parent))
        {
            foreach (var child in children[parent])
            {
                if (!seen.Add(child.Id)) continue;

                found.Add(child);
                pending.Enqueue(child.Id);
            }
        }

        return [.. found
            .OrderBy(item => item.CapturedAt)
            .ThenBy(item => item.Id)
            .Select(item => new InboxAttachedDuplicateDto(item.Title, item.SourceUrl))];
    }

    /// <summary>Why the item cannot be routed — already routed, or archived —
    /// or null when it can. Shared with the batch route, so a selection refuses
    /// an item for exactly the reasons a single route does.</summary>
    internal static Error? Refusal(InboxItem item)
    {
        if (item.IsRouted) return InboxErrors.InvalidTransition(
            new InvalidInboxTransitionException(item.Status, "routed again").Message);
        if (item.Status is InboxStatus.Archived) return InboxErrors.InvalidTransition(
            new InvalidInboxTransitionException(item.Status, "routed").Message);

        return null;
    }

    /// <summary>The item's facts as Tasks is handed them, attachment folder
    /// included. Shared with the batch route, so an item routed in a batch
    /// becomes exactly the entries it would have become on its own.</summary>
    internal static InboxRouteRequestDto RequestFor(InboxItem item, IInboxAttachmentFiles? attachmentFiles) =>
        new(
            item.Id,
            item.Title,
            item.BodyMd,
            item.SourceUrl,
            [.. item.Tags.Select(tag => tag.Name)],
            [.. item.RepoIds],
            AttachmentFolder(item, attachmentFiles));

    /// <summary>The folder an item hands on as its tasks' attachment, or null
    /// when it arrived with no files or the host keeps none. Shared with Create
    /// plan, so the files go where the work goes whichever door it leaves by.</summary>
    internal static string? AttachmentFolder(InboxItem item, IInboxAttachmentFiles? attachmentFiles) =>
        item.Attachments.Count > 0 ? attachmentFiles?.FolderFor(item.Id) : null;
}
