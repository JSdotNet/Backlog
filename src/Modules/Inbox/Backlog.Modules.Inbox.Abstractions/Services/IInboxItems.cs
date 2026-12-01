using Backlog.Modules.Inbox.Abstractions.DataTransferObjects;
using Backlog.SharedKernel.Results;

namespace Backlog.Modules.Inbox.Abstractions.Services;

/// <summary>
/// Everything the pane may do to the inbox, in one port — the service contract
/// ADR 0005 asks a module to publish, a plain delegation to the feature slices
/// behind it, exactly as <c>ITaskItems</c> is for Tasks.
/// <para>
/// Note what is not here. Receiving a capture from the replica is
/// <see cref="IInboxIntake"/>, because the caller is the sync client and not a
/// screen; draining acknowledgements is <see cref="IInboxCaptureOutbox"/> for
/// the same reason. And there is no "mark triaged": in this product triage
/// <em>is</em> routing, deferring or archiving, so an item becomes
/// <see cref="InboxStatus.Triaged"/> as part of <see cref="RouteToBacklogAsync"/>
/// and never on its own.
/// </para>
/// </summary>
public interface IInboxItems
{
    /// <summary>Every item, list and group, in one read.</summary>
    Task<InboxSnapshotDto> GetSnapshotAsync(CancellationToken cancellationToken = default);

    /// <summary>Captures a thought typed straight into the desktop. The one
    /// path into the inbox that involves no other device, and therefore the one
    /// a person can use offline. <paramref name="notes"/> is what was written
    /// beneath the title and becomes the item's body; null or blank is a bare
    /// one-line capture. <paramref name="channel"/> is the capture source it is
    /// filed under and defaults to the domain's word for "by hand".
    /// <paramref name="sourceUrl"/> is the link the capture is about when the
    /// caller names one — an assistant's <c>capture_to_inbox</c> does; null reads
    /// it off the title. Fails with <c>inbox.item.needs_title</c> for a blank
    /// title and <c>inbox.capture.source_not_a_link</c> for a link that is no
    /// http or https address.</summary>
    Task<Result<InboxItemDto>> CaptureAsync(
        string title,
        string? notes = null,
        string channel = InboxEnumMap.ManualChannel,
        string? sourceUrl = null,
        CancellationToken cancellationToken = default);

    /// <summary>Replaces the item's tags. Bare names; a name that reads as a
    /// person (<c>@bob</c>) is refused, because a person is a source, not a tag.</summary>
    Task<Result> SetTagsAsync(Guid id, IReadOnlyList<string> tags, CancellationToken cancellationToken = default);

    /// <summary>Replaces the repositories the item will be routed to.</summary>
    Task<Result> AssignRepositoriesAsync(Guid id, IReadOnlyList<string> repoIds, CancellationToken cancellationToken = default);

    /// <summary>Re-points every item assigned to <paramref name="oldId"/> at
    /// <paramref name="newId"/> after a repository rename, and answers how many
    /// moved. Routing records are left as written. Idempotent.</summary>
    Task<Result<int>> RenameRepositoryAsync(string oldId, string newId, CancellationToken cancellationToken = default);

    /// <summary>Files the item in a list, or back in the unfiled inbox with
    /// null. Filing is not triage: it is allowed in every state, archived
    /// included.</summary>
    Task<Result> MoveToListAsync(Guid id, Guid? listId, CancellationToken cancellationToken = default);

    /// <summary>Changes a note's title and body: the edit the reader makes on
    /// the desktop, which reaches the phone on the next sync
    /// (<c>.devbook/domain/inbox/features.md#notes-on-the-desktop</c>). Only an
    /// item of kind <c>note</c>, and not once it is archived. Fails with
    /// <c>inbox.item.not_a_note</c> for any other kind and with
    /// <c>inbox.item.needs_title</c> for a blank title.</summary>
    Task<Result> EditNoteAsync(Guid id, string title, string? bodyMd, CancellationToken cancellationToken = default);

    /// <summary>Dismisses the item. Terminal, and the only terminal state an
    /// item reaches without leaving anything behind in another context.</summary>
    Task<Result> ArchiveAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Dismisses the item as the same capture as
    /// <paramref name="duplicateOf"/>, and records which — "Archive as duplicate
    /// of…". Only an open item; never itself. When the other item is itself a
    /// duplicate, the root of its chain is recorded instead. Fails with
    /// <c>inbox.duplicate.not_found</c> when the other item is gone, and with
    /// <c>inbox.duplicate.circular</c> when its chain leads back to this one.</summary>
    Task<Result> ArchiveAsDuplicateAsync(Guid id, Guid duplicateOf, CancellationToken cancellationToken = default);

    /// <summary>Records that the item is already the task
    /// <paramref name="taskId"/> — "Link to task…": the item is routed to that
    /// task and nothing is created. Only an open item. Fails with
    /// <c>inbox.link.task_not_found</c> for a task the backlog no longer has.</summary>
    Task<Result> LinkToTaskAsync(Guid id, Guid taskId, CancellationToken cancellationToken = default);

    /// <summary>Folds the item into the backlog task <paramref name="taskId"/> it
    /// repeats — "Merge into a task": the item's title, then its link when it has
    /// one, then its notes are written on the task as one comment, and the item is
    /// archived as a duplicate of the task (<c>DuplicateOf</c> names it,
    /// <c>DuplicateOfTask</c> says so). Only an open item. Fails with
    /// <c>inbox.merge.task_not_found</c> for a task the backlog no longer has,
    /// and with Tasks' <c>comment.not_prose</c> when a line of the item would
    /// become structure on the task; either way nothing is written.</summary>
    Task<Result> MergeIntoTaskAsync(Guid id, Guid taskId, CancellationToken cancellationToken = default);

    /// <summary>What the item already has to do with the rest of the backlog:
    /// the other items that look like the same capture and the tasks that carry
    /// it, each with the reason, and the open tasks "Link to task…" can offer.
    /// Asked for any item, decided ones included.</summary>
    Task<Result<InboxRelationsDto>> RelatedAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Deletes the item for good, from any state. Unlike archiving
    /// nothing is kept, except — for an item from the replica the phone may
    /// still be offering — the acknowledgement that tells it to stop, and for
    /// any other item its id, so a feed or an import cannot bring it back.</summary>
    Task<Result> DeleteAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Puts the item aside until <paramref name="until"/>, or with no
    /// date until a person returns it. On an item already deferred it changes
    /// the review date.</summary>
    Task<Result> DeferAsync(Guid id, DateOnly? until, CancellationToken cancellationToken = default);

    /// <summary>Returns a deferred item to the queue now, whatever its review
    /// date.</summary>
    Task<Result> ResurfaceAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Takes an archive back — Archive, "Archive as duplicate of…" or
    /// "Merge into a task": the item is unprocessed again and <c>DuplicateOf</c>
    /// is cleared. A merge's comment stays on the task. Only an archived item;
    /// the session undo history is the one caller.</summary>
    Task<Result> RestoreAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Takes a route back: the item is unprocessed again and no longer
    /// routed. With <paramref name="deleteTasks"/> the entries the route made are
    /// deleted first — all or none, refused with
    /// <c>inbox.undo.task_started</c> ("Can't undo — <i>title</i> has started")
    /// when any of them is no longer a draft or ready, which leaves the item
    /// routed. Without it — undoing "Link to task…" — the task is left alone.
    /// Only a routed item; the session undo history is the one caller.</summary>
    Task<Result> ReturnToInboxAsync(Guid id, bool deleteTasks, CancellationToken cancellationToken = default);

    /// <summary>Takes Done now back: as
    /// <see cref="ReturnToInboxAsync(Guid, bool, CancellationToken)"/> with its
    /// entries deleted, where the one entry Done now made — born Done and ticked —
    /// does not count as started. Archived still refuses.</summary>
    Task<Result> ReturnDoneNowToInboxAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Takes Create plan back when it started a project note: as
    /// <see cref="ReturnToInboxAsync(Guid, bool, CancellationToken)"/> with its
    /// entries deleted, and the Roadmap Item the plan laid out removed with them —
    /// refused, with nothing changed, once a person has edited that item
    /// (<c>inbox.undo.plan_edited</c>) or a task has started. The project note
    /// stays in the Brain.</summary>
    Task<Result> ReturnPlanToInboxAsync(Guid id, CancellationToken cancellationToken = default) =>
        ReturnToInboxAsync(id, deleteTasks: true, cancellationToken);

    /// <summary>The resurface sweep: every deferred item whose review date is
    /// today or earlier becomes unprocessed. Answers how many moved. The pane
    /// runs it when it opens; nothing schedules it.</summary>
    Task<Result<int>> ResurfaceDueAsync(CancellationToken cancellationToken = default);

    // --- The same four acts across a selection ------------------------------
    //
    // Overloads, not new commands: each runs the single-item command above once
    // per item, so there is one rule per act and one place it is enforced. An
    // item the command refuses is named in the result and does not stop the
    // rest.

    /// <summary>Gives each item its own tag set — per item, because adding a tag
    /// to a selection keeps every item's other tags, so no two items need the
    /// same list.</summary>
    Task<InboxBatchResultDto> SetTagsAsync(
        IReadOnlyDictionary<Guid, IReadOnlyList<string>> tagsByItem,
        CancellationToken cancellationToken = default);

    Task<InboxBatchResultDto> AssignRepositoriesAsync(
        IReadOnlyList<Guid> ids,
        IReadOnlyList<string> repoIds,
        CancellationToken cancellationToken = default);

    Task<InboxBatchResultDto> MoveToListAsync(
        IReadOnlyList<Guid> ids,
        Guid? listId,
        CancellationToken cancellationToken = default);

    Task<InboxBatchResultDto> ArchiveAsync(
        IReadOnlyList<Guid> ids,
        CancellationToken cancellationToken = default);

    /// <summary>Deletes each item for good, as <see cref="DeleteAsync(Guid, CancellationToken)"/>
    /// does one — what that leaves behind, each item here leaves too.</summary>
    Task<InboxBatchResultDto> DeleteAsync(
        IReadOnlyList<Guid> ids,
        CancellationToken cancellationToken = default);

    /// <summary>Turns the item into backlog entries — one per assigned
    /// repository, or one untargeted entry — and records where they went. An
    /// item routes exactly once.
    /// <para>
    /// <paramref name="entryType"/> is the kind of entry to make: one of
    /// <see cref="InboxTriagePassDto.EntryTypes"/>, compared case-insensitively,
    /// or null for a task. Any other word fails with
    /// <c>inbox.route.unknown_entry_type</c> before the backlog is asked. The
    /// captures archived as the item's duplicates go with it, title and link,
    /// written on every entry it becomes.
    /// </para>
    /// <para>
    /// <paramref name="schedule"/>, when it sets anything, gives every entry
    /// the due date it names and puts every entry in today's My Day when it
    /// asks; null or empty leaves the entries exactly as a plain route makes
    /// them.
    /// </para></summary>
    Task<Result<InboxRoutedDto>> RouteToBacklogAsync(
        Guid id,
        string? entryType = null,
        InboxRouteScheduleDto? schedule = null,
        CancellationToken cancellationToken = default);

    /// <summary>Done now (local ADR 0054, the two-minute rule): routes the item to
    /// one task created already ticked — Done, <c>completed:</c> today — carrying
    /// the item's id as its provenance, as Move to backlog does. One task however
    /// many repositories the item names: its first, or none. An item routes
    /// exactly once, and a failure on the Tasks side leaves it open.</summary>
    Task<Result<InboxRoutedDto>> RouteDoneNowAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>"Add to an existing plan…": routes the item as
    /// <see cref="RouteToBacklogAsync(Guid, string?, InboxRouteScheduleDto?, CancellationToken)"/>
    /// does — one entry per repository, saved one by one, never imported —
    /// every entry carrying <paramref name="planTag"/>, an existing plan's
    /// <c>+tag</c> (<see cref="IBacklogPlanSource"/>), so it joins that plan
    /// and leaves the plan's other entries as they are. A tag entry text cannot
    /// carry answers <see cref="InboxErrors.PlanTagInvalidCode"/> and routes
    /// nothing. Its undo is Move to backlog's.</summary>
    Task<Result<InboxRoutedDto>> RouteToPlanAsync(Guid id, string planTag, CancellationToken cancellationToken = default);

    /// <summary>Waiting for (local ADR 0054 §4): routes the item as
    /// <see cref="RouteToBacklogAsync(Guid, string?, InboxRouteScheduleDto?, CancellationToken)"/>
    /// does — one task per repository, with <paramref name="schedule"/>'s due date
    /// and My Day — every task carrying <paramref name="waitingFor"/>: who it
    /// waits on and the optional follow-up date. A blank who, or one with a
    /// backtick, answers <see cref="InboxErrors.WaitingForWhoRequiredCode"/> and
    /// routes nothing. Its undo is Move to backlog's.</summary>
    Task<Result<InboxRoutedDto>> RouteWaitingForAsync(
        Guid id,
        InboxWaitingForDto waitingFor,
        InboxRouteScheduleDto? schedule = null,
        CancellationToken cancellationToken = default);

    /// <summary>To Brain: writes the item into the person's Brain as a new note
    /// — into <paramref name="folder"/>, a destination
    /// <see cref="ListBrainDestinationsAsync"/> listed, or the inbox area when it
    /// is null — keeping its title and body, and records that it went there. An
    /// item routes exactly once, whichever way. A Brain that is not set up or
    /// cannot be written fails with <c>inbox.brain.unavailable</c>, in words that
    /// say what to do, and the item stays open.</summary>
    Task<Result<InboxBrainRoutedDto>> RouteToBrainAsync(Guid id, string? folder = null, CancellationToken cancellationToken = default);

    /// <summary>Where To Brain can file an item, in the order its destination
    /// picker lists them, the inbox area first; empty while the Brain cannot take
    /// a note.</summary>
    Task<IReadOnlyList<InboxBrainDestinationDto>> ListBrainDestinationsAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<InboxBrainDestinationDto>>([]);

    /// <summary>To Event: makes the item a Spotted knowledge event in Events, from
    /// its title, link and found dates and place, and records that it went there.
    /// Refused with <c>inbox.events.unavailable</c> while the Events area is off;
    /// a failure on Events' side answers <c>inbox.events.not_made</c> and the item
    /// stays open.</summary>
    Task<Result<InboxEventRoutedDto>> RouteToEventAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult<Result<InboxEventRoutedDto>>(InboxErrors.EventsUnavailable);

    /// <summary>Routes several items as one batch — one plan import whose
    /// entries share a new plan tag. It overloads the single route by name, but
    /// unlike the selection acts above it does not run the single-item command
    /// once per item: Tasks is asked once, for one document.
    /// <para>
    /// Items already routed or archived, or gone, are refused before Tasks is
    /// asked, and named. So is any item the backlog side cannot put into the
    /// document — notes that would split it, a repository the workspace does not
    /// know — with its own reason, while the rest still go. The ones sent go
    /// together or, when Tasks refuses the document, not at all, each named with
    /// <c>inbox.batch.refused</c>. An item whose entries were made but which
    /// could not be saved as routed is named with <c>inbox.batch.save_failed</c>
    /// and those entries.
    /// </para>
    /// <para>
    /// With <paramref name="listId"/> the tag is the list's name
    /// (<c>+reading-1a2b3c4d</c>), otherwise <c>+inbox-batch-…</c>; the list is
    /// only where the name comes from, and is left as it is. With
    /// <paramref name="planTitle"/> — a plan the person named — the tag is the
    /// title's, ahead of the list's. Fails whole only when
    /// <paramref name="listId"/> names no list.
    /// </para>
    /// <para>
    /// <paramref name="choices"/> are the "Before you route" panel's: the tag
    /// <see cref="ProposeBatchAsync"/> minted, a repository per item, and the
    /// dependencies left on, which become <c>after:</c> tokens and put the
    /// document in dependency order. A set of dependencies that loops fails the
    /// whole batch with <c>inbox.batch.dependency_loop</c> before Tasks is asked.
    /// Without choices the batch goes as it always did.
    /// </para></summary>
    Task<Result<InboxBatchRoutedDto>> RouteToBacklogAsync(
        IReadOnlyList<Guid> ids,
        Guid? listId = null,
        InboxBatchRouteChoicesDto? choices = null,
        string? planTitle = null,
        CancellationToken cancellationToken = default);

    /// <summary>What routing these items as one batch would do, without doing
    /// it: the plan tag the import would write — minted now, and handed back on
    /// the route — the items that can go, the dependencies the Inbox can see
    /// between them and on the backlog's open tasks, each with the text that
    /// stated it, and the items that cannot go and why. For a list, also how
    /// many of its items are deferred and stay behind. The tag is named after
    /// <paramref name="planTitle"/> when given, else the list, else
    /// <c>inbox-batch</c>. Fails only when <paramref name="listId"/> names no
    /// list.</summary>
    Task<Result<InboxBatchProposalDto>> ProposeBatchAsync(
        IReadOnlyList<Guid> ids,
        Guid? listId = null,
        string? planTitle = null,
        CancellationToken cancellationToken = default);

    /// <summary>Asks the plan drafter for the order it reads into a batch, as
    /// dependencies between its items (<see cref="DependencyTier.Inferred"/>)
    /// the person keeps or turns off in the panel. Nothing is routed; asked only
    /// when the person asks, since every ask is a model call.
    /// <paramref name="planTag"/> is the tag <see cref="ProposeBatchAsync"/>
    /// minted and <paramref name="repositories"/> the panel's per-item choices —
    /// the repositories the answer may name. Fails with
    /// <c>inbox.plan.not_configured</c> when <see cref="PlanDrafterAvailability"/>
    /// says so, <c>inbox.plan.failed</c> when the drafter could not answer, and
    /// <c>inbox.order.unknown_repository</c> or <c>inbox.order.unknown_item</c>
    /// when its answer named something outside the batch — refused whole.</summary>
    Task<Result<IReadOnlyList<ProposedDependency>>> InferBatchOrderAsync(
        IReadOnlyList<Guid> ids,
        string planTag,
        IReadOnlyDictionary<Guid, IReadOnlyList<string>>? repositories = null,
        CancellationToken cancellationToken = default);

    /// <summary>Asks the plan drafter for an import plan about the item, hands
    /// the plan to Tasks' import, and records the entries it produced as the
    /// item's routing. Fails with <c>inbox.plan.not_configured</c> when
    /// <see cref="PlanDrafterAvailability"/> says so. With
    /// <paramref name="startProjectNote"/> it also starts the plan's project note
    /// in the Brain, which the plan references; refused with
    /// <c>inbox.brain.unavailable</c> and the Brain's reason while
    /// <see cref="BrainUnavailableReason"/> says so, before anything is drafted.</summary>
    Task<Result<InboxRoutedDto>> CreatePlanAsync(Guid id, bool startProjectNote = false, CancellationToken cancellationToken = default);

    /// <summary>Fetches one of the item's files again — the act behind Retry on a
    /// file row whose download failed. A file already on this machine with the
    /// right digest is not fetched; a failure is recorded on the file and
    /// answered, so the row shows the new reason.</summary>
    Task<Result> RetryAttachmentAsync(Guid id, Guid attachmentId, CancellationToken cancellationToken = default);

    /// <summary>Retry on a recording row whose transcription failed three times (local
    /// ADR 0049 §6): clears the file's failure record and queues the note, so the
    /// recording is sent again. Refused with <c>inbox.transcription.unavailable</c> on a
    /// host that transcribes nothing.</summary>
    Task<Result> RetryTranscriptionAsync(Guid id, Guid attachmentId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Result.Failure(InboxErrors.TranscriptionUnavailable));

    /// <summary>The bytes of one downloaded file — what a thumbnail is drawn
    /// from. Fails with <c>inbox.attachment.not_downloaded</c> for a file that
    /// is not on this machine.</summary>
    Task<Result<byte[]>> ReadAttachmentAsync(Guid id, Guid attachmentId, CancellationToken cancellationToken = default);

    /// <summary>Opens one downloaded file with whatever this machine opens that
    /// kind of file with.</summary>
    Task<Result> OpenAttachmentAsync(Guid id, Guid attachmentId, CancellationToken cancellationToken = default);

    /// <summary>What Classification proposes for the item — tags, repositories,
    /// a destination — less the ones the reader turned down for it. Proposals
    /// only: each is applied, if at all, through the act it names. Empty for an
    /// item already routed or archived.</summary>
    Task<Result<IReadOnlyList<InboxSuggestionDto>>> SuggestAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>What Classification proposes for each of several items, by id —
    /// what the list's "suggested" markers read. An id with no item is left out.
    /// The default asks <see cref="SuggestAsync"/> once per id; the module's own
    /// port reads the backlog's tags and the rules once for the lot.</summary>
    async Task<Result<IReadOnlyDictionary<Guid, IReadOnlyList<InboxSuggestionDto>>>> SuggestManyAsync(IReadOnlyList<Guid> ids, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(ids);

        var answers = new Dictionary<Guid, IReadOnlyList<InboxSuggestionDto>>();
        foreach (var id in ids.Distinct())
        {
            var answer = await SuggestAsync(id, cancellationToken).ConfigureAwait(false);
            if (answer is Ok<IReadOnlyList<InboxSuggestionDto>>(var suggestions)) answers[id] = suggestions;
        }

        return Result.Success<IReadOnlyDictionary<Guid, IReadOnlyList<InboxSuggestionDto>>>(answers);
    }

    /// <summary>Turns a suggestion down for the item, by its key, so it is never
    /// offered for that item again. Idempotent.</summary>
    Task<Result> DismissSuggestionAsync(Guid id, string key, CancellationToken cancellationToken = default);

    /// <summary>Whether "Create plan" can be offered, and why not when it cannot.
    /// Read by the pane on render so the control is shown disabled with its
    /// reason rather than hidden — unavailability never hides an act.</summary>
    (bool Available, string? Reason) PlanDrafterAvailability { get; }

    /// <summary>Why To Brain cannot be taken right now — no Brain folder set, one
    /// missing, a host without a Brain — in the words the route would refuse in;
    /// null while the Brain can take a note. Read by the pane on render so To Brain
    /// is shown disabled with its reason rather than refused once pressed.</summary>
    string? BrainUnavailableReason => null;

    /// <summary>Whether To Event is offered: while the Events area is on. Read by
    /// the pane on render; while false, To Event is not shown at all and its key
    /// does nothing, because the whole area is withdrawn.</summary>
    bool ToEventOffered => false;

    /// <summary>The notes waiting in the Brain's inbox area, for the queue health
    /// bar (<c>features.md#queue-health-bar</c>); null while no Brain is set or
    /// readable, so nothing is shown. A folder walk, answered off the render thread.</summary>
    Task<InboxBrainUnfiledDto?> BrainUnfiledNotesAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<InboxBrainUnfiledDto?>(null);

    /// <summary>Whether a triage advisor is registered and can run. Unlike
    /// <see cref="PlanDrafterAvailability"/> there is no reason to show: while it
    /// is false every AI triage surface is hidden, not disabled (local ADR 0023 §4).</summary>
    bool TriageAdvisorAvailable { get; }

    /// <summary>The AI cards for one unprocessed item opened in triage: at most
    /// one duplicate and one plan grouping, and the repositories it would go
    /// to, held to what the inbox and the backlog hold. <paramref name="repositories"/>
    /// are the ones configured in Settings. One model call per ask. Fails with
    /// <c>inbox.triage.not_configured</c> when <see cref="TriageAdvisorAvailable"/>
    /// is false and <c>inbox.triage.failed</c> when the advisor could not answer.</summary>
    Task<Result<InboxTriageAdviceDto>> AdviseTriageAsync(
        Guid id,
        IReadOnlyList<string>? repositories = null,
        CancellationToken cancellationToken = default);

    /// <summary>The AI triage pass over the unprocessed items of
    /// <paramref name="ids"/>: plans, duplicate pairs, single routes, list
    /// filings, archives, and the items it could not place. A proposal only —
    /// nothing changes. Fails as <see cref="AdviseTriageAsync"/> does.</summary>
    Task<Result<InboxTriagePassDto>> ProposeTriagePassAsync(
        IReadOnlyList<Guid> ids,
        IReadOnlyList<string>? repositories = null,
        CancellationToken cancellationToken = default);

    Task<Result<InboxListDto>> CreateListAsync(string name, Guid? groupId = null, CancellationToken cancellationToken = default);

    Task<Result> RenameListAsync(Guid listId, string name, CancellationToken cancellationToken = default);

    /// <summary>Deletes the list outright; the items in it return to the
    /// unfiled inbox. Lists are local organisation and nothing syncs them, so
    /// there is no tombstone to leave.</summary>
    Task<Result> DeleteListAsync(Guid listId, CancellationToken cancellationToken = default);

    Task<Result> MoveListToGroupAsync(Guid listId, Guid? groupId, CancellationToken cancellationToken = default);

    Task<Result<InboxGroupDto>> CreateGroupAsync(string name, CancellationToken cancellationToken = default);

    Task<Result> RenameGroupAsync(Guid groupId, string name, CancellationToken cancellationToken = default);

    /// <summary>Dissolves the group: its lists move to the top level and the
    /// group is deleted.</summary>
    Task<Result> UngroupAsync(Guid groupId, CancellationToken cancellationToken = default);

    /// <summary>Seeds the starter groups and lists into an organiser that has
    /// none. Idempotent; the pane calls it on every start.</summary>
    Task EnsureDefaultOrganizerAsync(CancellationToken cancellationToken = default);
}
