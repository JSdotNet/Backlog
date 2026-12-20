using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects.KnowledgeEvents;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects.TaskFeed;
using Backlog.Modules.Sync.Abstractions.Services;
using Backlog.SharedKernel;
using Backlog.SharedKernel.Replication;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Backlog.Modules.Sync.Adapters;

/// <summary>
/// What applying one page did: how many documents were written, and how many
/// this build could not read. Counted apart because nothing applied is an
/// up-to-date device, while anything skipped will not land until this build reads it.
/// </summary>
public readonly record struct TaskMergeOutcome(int Applied, int Skipped);

/// <summary>
/// The task feed's pull: one page reduced to a winner per document by <see cref="Wins"/>,
/// and each winner routed by its kind token to the context that owns it. This class routes
/// and never looks inside a task. A document this build cannot read is skipped, never thrown.
/// </summary>
/// <remarks>A throw would leave the pull cursor on this page, replaying it on every sync, so one
/// unreadable document would stop this device receiving anything. Whether a winner replaces the
/// local copy is Work's rule: local ADR 0085 §10. Decision: local ADR 0005 §The sync model
/// Routing: .devbook/domain/sync/context.md#inbound-dependents-known, local ADR 0032 §3, local ADR 0036 §4</remarks>
public sealed partial class TaskFeedMerge(
    ITaskReplication tasks,
    INoteReplication? notes = null,
    ILogger<TaskFeedMerge>? log = null,
    SyncActivityLog? activity = null,
    IGitHubSettingsReplication? github = null,
    PhoneRequestRetirements? retirements = null,
    TimeProvider? time = null,
    IEventReplication? events = null)
{
    /// <summary>Where a task and every one of Work's documents go — the plan, the pace, goals,
    /// impediments, the My Day preferences, the iteration settings and the phone's impediment
    /// edits: Work's answer to the exchange, which says
    /// <see cref="TaskFeedDocumentOutcome.NotKept"/> for a document this head keeps none of.</summary>
    private readonly ITaskReplication _tasks = tasks ?? throw new ArgumentNullException(nameof(tasks));

    /// <summary>Where the repository registry and the GitHub accounts go, or null on
    /// a head that keeps no GitHub settings — the phone, or a build from before the
    /// port.</summary>
    private readonly IGitHubSettingsReplication? _github = github;

    /// <summary>Where a capture or a note goes: the Inbox's answer, which says
    /// <see cref="NoteIntakeOutcome.NotKept"/> on a head without an inbox store; null
    /// on a head that composes no Inbox half at all. Either way the document ends as
    /// Held — counted neither applied nor skipped, and logged by no line — and stays on
    /// the replica for a device that keeps it.</summary>
    private readonly INoteReplication? _notes = notes;

    /// <summary>Where the tombstone of an edit Work answered waits for the push, or null
    /// on a head that sends none — the edit then stays on the replica, and the next desktop
    /// refuses it as stale.</summary>
    private readonly PhoneRequestRetirements? _retirements = retirements;

    /// <summary>Where an attachment request the phone wrote is applied: Events' answer, which
    /// says <see cref="AttachmentRequestOutcome.NotKept"/> on a head that applies none and
    /// <see cref="AttachmentRequestOutcome.AreaOff"/> while the <c>events</c> area is off; null
    /// on a head that composes no Events half at all, which leaves the request on the replica
    /// for one that has it.</summary>
    private readonly IEventReplication? _events = events;

    private readonly TimeProvider _time = time ?? TimeProvider.System;

    /// <summary>Optional so a test can build one in a line, and defaulted rather
    /// than left null so the skip path below cannot itself be the thing that
    /// throws. A host that has logging gets it injected.</summary>
    private readonly ILogger _log = log ?? NullLogger<TaskFeedMerge>.Instance;

    /// <summary>Where a document that was actually written is recorded by name,
    /// or null on a head with nowhere to show one. Recorded here and not by the
    /// session that pulled the page, because this is the one place that knows
    /// the difference between a document that arrived and one that was kept —
    /// an echo of this device's own push arrives too, and a log that listed it
    /// as received would say the backlog moved when it did not.</summary>
    private readonly SyncActivityLog? _activity = activity;

    /// <summary>
    /// Whether <paramref name="inbound"/> is the later of two records for the
    /// same task: server stamp, then device stamp, then device id, each descending.
    /// Equal on all three is the same write twice, and neither wins.
    /// </summary>
    /// <remarks>Static and pure so both devices' tie-breaks can be asserted on their own.
    /// Decision: local ADR 0005 §The sync model</remarks>
    public static bool Wins(TaskChangeRecord inbound, TaskChangeRecord against)
    {
        ArgumentNullException.ThrowIfNull(inbound);
        ArgumentNullException.ThrowIfNull(against);

        if (inbound.ServerTimestamp != against.ServerTimestamp)
        {
            return inbound.ServerTimestamp > against.ServerTimestamp;
        }

        if (inbound.Change.UpdatedAt != against.Change.UpdatedAt)
        {
            return inbound.Change.UpdatedAt > against.Change.UpdatedAt;
        }

        // Ordinal on the canonical "D" form: an ordering, not a meaning. Culture
        // rules over hex digits would be a comparison whose answer could differ
        // between two machines, which is the one thing a tie-break may not do.
        return string.Compare(
            inbound.DeviceId.ToString("D"),
            against.DeviceId.ToString("D"),
            StringComparison.Ordinal) > 0;
    }

    /// <summary>
    /// Applies a page of the change feed, and answers how many documents it
    /// wrote and how many it could not read. The page is reduced to one winner per
    /// task by <see cref="Wins"/> before anything is read, so an intermediate state
    /// never reaches disk. Nothing about this device's own progress is consulted.
    /// </summary>
    public async Task<TaskMergeOutcome> ApplyAsync(
        IReadOnlyList<TaskChangeRecord> page,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(page);

        var applied = 0;
        var skipped = 0;

        // What the page wrote, recorded once when it stops, so the footer redraws
        // once per page. In a finally because a write that throws part way leaves
        // the ones before it written, and the log should still say so. A local
        // rather than a field: the merge must stay safe for concurrent pages.
        var moved = new List<SyncActivityEntry>();

        try
        {
            // A page's impediment edits go after its other documents: an edit a closed desktop
            // never retired then meets the latest copy of its impediment, and a change made
            // since stands, rather than the edit stamping over it (local ADR 0035 §8). Stable,
            // so edits keep the order they were asked in.
            foreach (var record in Winners(page).OrderBy(record => WorkFeedRoutes.IsImpedimentEdit(record.Change)))
            {
                switch (await ApplyOneAsync(record, moved, cancellationToken).ConfigureAwait(false))
                {
                    case ApplyOutcome.Written:
                        applied++;
                        break;

                    case ApplyOutcome.Unreadable:
                        skipped++;
                        break;

                    default:
                        break;
                }
            }
        }
        finally
        {
            _activity?.RecordRange(moved);
        }

        return new TaskMergeOutcome(applied, skipped);
    }

    /// <summary>One record per task, each the later of whatever the page held for
    /// it.</summary>
    private static IEnumerable<TaskChangeRecord> Winners(IReadOnlyList<TaskChangeRecord> page)
    {
        var winners = new Dictionary<Guid, TaskChangeRecord>();

        foreach (var record in page)
        {
            if (!winners.TryGetValue(record.Change.Id, out var standing) || Wins(record, standing))
            {
                winners[record.Change.Id] = record;
            }
        }

        return winners.Values;
    }

    /// <summary>Adds a document this page wrote to <paramref name="moved"/>, for
    /// <see cref="ApplyAsync"/> to record with the rest of the page. Nothing on a
    /// head with no activity log.</summary>
    private void Moved(
        List<SyncActivityEntry> moved, SyncDirection direction, SyncItemKind kind, string id, string title, string? note = null)
    {
        if (_activity is not null) moved.Add(_activity.Entry(direction, kind, id, title, note));
    }

    /// <summary>
    /// Routes one record by its kind token and counts what its owner did with it. A pull may
    /// never move a document backwards: each owner refuses a copy that is not a later version,
    /// so a replayed page — a run that died after applying it but before saving its cursor —
    /// writes nothing.
    /// </summary>
    private async Task<ApplyOutcome> ApplyOneAsync(
        TaskChangeRecord record,
        List<SyncActivityEntry> moved,
        CancellationToken cancellationToken)
    {
        // Only a document carrying the capture kind token takes this branch. A
        // `task` document with the phone's name in sourceInboxId goes down the
        // task path below as the draft task it claims to be, deliberately not
        // special-cased: a rule to tell them apart would burden every merge.
        if (IsCapture(record.Change))
        {
            // Held rather than Unreadable on a head without an inbox: nothing
            // is wrong with the document, this head simply has nowhere to put it.
            if (_notes is null) return ApplyOutcome.Held;

            var intake = await _notes.ReceiveCaptureAsync(record.Change, cancellationToken).ConfigureAwait(false);

            // The Inbox decides by id and status and parses no token, but the
            // aggregate behind it still has invariants — a title, for one — and
            // the push endpoint validates nothing. Refused there means skipped
            // here, for the reason the task path gives: a throw would leave the
            // cursor on this page and replay it for ever.
            if (intake is { Outcome: NoteIntakeOutcome.Unreadable, Refusal: var refusal })
            {
                LogCaptureSkipped(_log, refusal, record.Change.Id);

                return ApplyOutcome.Unreadable;
            }

            // Received, Withdrawn and Updated wrote something; AlreadyKnown and Ignored
            // are the capture's echo or replay, and a replayed page writes
            // nothing — the same idempotency the task path keeps below. NotKept is
            // a head with nowhere to put it.
            switch (intake.Outcome)
            {
                case NoteIntakeOutcome.Received:
                    Moved(
                        moved, SyncDirection.Received, SyncItemKind.Capture, record.Change.Id.ToString("D"), record.Change.Task.Title);
                    return ApplyOutcome.Written;

                case NoteIntakeOutcome.Withdrawn:
                    Moved(
                        moved, SyncDirection.Received, SyncItemKind.Capture, record.Change.Id.ToString("D"), record.Change.Task.Title, "withdrawn");
                    return ApplyOutcome.Written;

                // The phone reworded a capture still open here.
                case NoteIntakeOutcome.Updated:
                    Moved(
                        moved, SyncDirection.Received, SyncItemKind.Capture, record.Change.Id.ToString("D"), record.Change.Task.Title, "edited");
                    return ApplyOutcome.Written;

                default:
                    return ApplyOutcome.Held;
            }
        }

        if (IsNote(record.Change))
        {
            return await ApplyNoteAsync(record, moved, cancellationToken).ConfigureAwait(false);
        }

        if (WorkFeedRoutes.KindOf(record.Change.Task.Type) is { } document)
        {
            return await ApplyWorkDocumentAsync(record, document, moved, cancellationToken).ConfigureAwait(false);
        }

        if (GitHubReplicaDocuments.KindOf(record.Change.Task.Type) is { } settings)
        {
            return await ApplyGitHubSettingsAsync(record, settings, moved, cancellationToken).ConfigureAwait(false);
        }

        if (RetiredReplicaDocuments.IsRetired(record.Change))
        {
            LogRetiredDocumentDropped(_log, record.Change.Task.Type, record.Change.Id);

            return ApplyOutcome.Held;
        }

        if (WorkFeedRoutes.IsImpedimentEdit(record.Change))
        {
            return await ApplyImpedimentEditAsync(record, moved, cancellationToken).ConfigureAwait(false);
        }

        if (EventAttachmentReplicaDocuments.Is(record.Change))
        {
            return await ApplyEventAttachmentAsync(record, moved, cancellationToken).ConfigureAwait(false);
        }

        // Everything else is a task, and a task is Work's: its adapters read the document and
        // its rule decides whether it replaces the local copy (ITaskReplication).
        var result = await _tasks.ApplyAsync(record.Change, cancellationToken).ConfigureAwait(false);

        if (result.Outcome != TaskReplicaOutcome.Written)
        {
            return result.Outcome == TaskReplicaOutcome.Unreadable ? ApplyOutcome.Unreadable : ApplyOutcome.Held;
        }

        Moved(
            moved, SyncDirection.Received, SyncItemKind.Task, record.Change.Id.ToString("D"), result.Title,
            result.Deleted ? "deleted" : null);

        return ApplyOutcome.Written;
    }

    /// <summary>
    /// Hands one of Work's whole documents to Work's port and counts what it answered — the
    /// one rule every such document keeps: a taken copy is work applied, an unreadable one is
    /// skipped with the local copy left as it is, and an echo or an older copy is held. On a
    /// head that keeps no such document (<see cref="TaskFeedDocumentOutcome.NotKept"/>) it is
    /// skipped, not held, as an older build that cannot parse the token reports it anyway.
    /// </summary>
    /// <remarks>The stand-up context is the phone's and never a task: local ADR 0035 §8</remarks>
    private async Task<ApplyOutcome> ApplyWorkDocumentAsync(
        TaskChangeRecord record,
        TaskFeedDocument document,
        List<SyncActivityEntry> moved,
        CancellationToken cancellationToken)
    {
        if (document == TaskFeedDocument.StandUpContext) return ApplyOutcome.Held;

        var outcome = await _tasks.ApplyDocumentAsync(document, record.Change, cancellationToken).ConfigureAwait(false);

        // A switch expression with no default arm, so an outcome Work adds fails the build
        // until the exchange knows what to do with it (CS8509).
        return outcome switch
        {
            TaskFeedDocumentOutcome.NotKept => NotKept(),
            TaskFeedDocumentOutcome.Taken => Taken(),
            TaskFeedDocumentOutcome.Unreadable => DoesNotRead(),
            TaskFeedDocumentOutcome.Echo or TaskFeedDocumentOutcome.Refused => ApplyOutcome.Held,
        };

        // Which line names a document this head keeps no port for; none for the stand-up
        // context, which never reaches the port. No default arm, so a document Work adds fails
        // the build until it has its line (CS8509).
        ApplyOutcome NotKept()
        {
            Action<ILogger, string, Guid>? skipped = document switch
            {
                TaskFeedDocument.Plan or TaskFeedDocument.Pace => LogSkippedNoRoadmap,
                TaskFeedDocument.MyDayPreferences => LogSkippedNoMyDay,
                TaskFeedDocument.IterationSettings => LogSkippedNoIterationSettings,
                TaskFeedDocument.Goal => LogSkippedNoGoals,
                TaskFeedDocument.Impediment => LogSkippedNoImpediments,
                TaskFeedDocument.StandUpContext => null,
            };

            if (skipped is null) return ApplyOutcome.Held;

            skipped(_log, record.Change.Task.Type, record.Change.Id);
            return ApplyOutcome.Unreadable;
        }

        ApplyOutcome Taken()
        {
            Moved(moved, SyncDirection.Received, WorkFeedRoutes.ItemKindOf(document), record.Change.Id.ToString("D"), record.Change.Task.Title);
            return ApplyOutcome.Written;
        }

        ApplyOutcome DoesNotRead()
        {
            LogDocumentDoesNotReadAs(_log, record.Change.Task.Type, record.Change.Id, WorkFeedRoutes.ReadsAs(document));
            return ApplyOutcome.Unreadable;
        }
    }

    /// <summary>
    /// Hands a note document to the Inbox's note port and counts what it answered.
    /// Held, not skipped, on a head without the port, as a capture is: nothing is
    /// wrong with the document. A note the Inbox cannot take is skipped rather
    /// than thrown on, for the reason the task path gives.
    /// </summary>
    private async Task<ApplyOutcome> ApplyNoteAsync(TaskChangeRecord record, List<SyncActivityEntry> moved, CancellationToken cancellationToken)
    {
        if (_notes is null) return ApplyOutcome.Held;

        var intake = await _notes.ReceiveNoteAsync(record.Change, cancellationToken).ConfigureAwait(false);

        if (intake is { Outcome: NoteIntakeOutcome.Unreadable, Refusal: var refusal })
        {
            LogNoteSkipped(_log, refusal, record.Change.Id);

            return ApplyOutcome.Unreadable;
        }

        var id = record.Change.Id.ToString("D");
        var title = record.Change.Task.Title;

        switch (intake.Outcome)
        {
            case NoteIntakeOutcome.Received:
                Moved(moved, SyncDirection.Received, SyncItemKind.Note, id, title);
                return ApplyOutcome.Written;

            case NoteIntakeOutcome.Updated:
                Moved(moved, SyncDirection.Received, SyncItemKind.Note, id, title, "edited");
                return ApplyOutcome.Written;

            case NoteIntakeOutcome.Withdrawn:
                Moved(moved, SyncDirection.Received, SyncItemKind.Note, id, title, "archived");
                return ApplyOutcome.Written;

            default:
                return ApplyOutcome.Held;
        }
    }

    /// <summary>
    /// Offers again every impediment edit a pull deferred because this desktop did not hold
    /// its impediment yet — the session calls it once a pull has finished, when the
    /// impediment may have arrived. One still unknown is deferred again, for the life of the
    /// process; one Work answers is retired as any other. An attachment request deferred
    /// for an event this desktop did not hold yet, or met while the <c>events</c> area was off,
    /// is offered again the same way: the event arrives on its own feed and the area may be
    /// switched on later, so a later cycle's retry is the one that finds it — in a later run
    /// too, since an attachment request is held durably.
    /// </summary>
    public async Task<int> RetryDeferredRequestsAsync(CancellationToken cancellationToken = default)
    {
        if (_retirements?.TakeDeferred() is not { Count: > 0 } deferred) return 0;

        var applied = 0;
        var moved = new List<SyncActivityEntry>();

        try
        {
            foreach (var change in deferred)
            {
                var record = new TaskChangeRecord(change, Guid.Empty, 0);
                var outcome = EventAttachmentReplicaDocuments.Is(change)
                    ? await ApplyEventAttachmentAsync(record, moved, cancellationToken).ConfigureAwait(false)
                    : await ApplyImpedimentEditAsync(record, moved, cancellationToken).ConfigureAwait(false);

                if (outcome == ApplyOutcome.Written) applied++;
            }
        }
        finally
        {
            _activity?.RecordRange(moved);
        }

        return applied;
    }

    /// <summary>
    /// Hands an impediment edit the phone asked for to Work, which applies it through its
    /// impediment features, and queues the edit's tombstone once Work has answered it —
    /// applied, already so, stale or refused alike, since none of those answers changes on a
    /// second asking (local ADR 0035 §8). A retired edit, or one on a head that applies none, is
    /// left alone: another desktop may still apply it.
    /// </summary>
    private async Task<ApplyOutcome> ApplyImpedimentEditAsync(
        TaskChangeRecord record,
        List<SyncActivityEntry> moved,
        CancellationToken cancellationToken)
    {
        if (record.Change.DeletedAt is not null) return ApplyOutcome.Held;

        var result = await _tasks.ApplyImpedimentEditAsync(record.Change, cancellationToken).ConfigureAwait(false);

        // A switch expression with no default arm, so an outcome Work adds fails the build
        // until the exchange knows what to do with it (CS8509).
        return result.Outcome switch
        {
            ImpedimentEditRequestOutcome.NotKept => ApplyOutcome.Held,
            ImpedimentEditRequestOutcome.Unreadable => Unreadable(),

            // An impediment this desktop has not got yet may arrive later in the same pull: the
            // edit is kept and offered again once the pull is done (RetryDeferredRequestsAsync).
            ImpedimentEditRequestOutcome.Unknown => Deferred(),
            ImpedimentEditRequestOutcome.Unchanged
                or ImpedimentEditRequestOutcome.Stale
                or ImpedimentEditRequestOutcome.Refused => RetiredNotApplied(),
            ImpedimentEditRequestOutcome.Applied => Applied(),
        };

        ApplyOutcome Unreadable()
        {
            LogImpedimentEditUnreadable(_log, record.Change.Task.Type, record.Change.Id);
            return ApplyOutcome.Unreadable;
        }

        ApplyOutcome Deferred()
        {
            LogImpedimentEditDeferred(_log, record.Change.Id, result.ImpedimentId);

            _retirements?.Defer(record.Change);
            return ApplyOutcome.Held;
        }

        ApplyOutcome RetiredNotApplied()
        {
            _retirements?.Add(PhoneRequestTombstone.Of(record.Change, _time.GetUtcNow()));
            LogImpedimentEditNotApplied(_log, record.Change.Id, result.Outcome);

            return ApplyOutcome.Held;
        }

        ApplyOutcome Applied()
        {
            _retirements?.Add(PhoneRequestTombstone.Of(record.Change, _time.GetUtcNow()));
            Moved(moved, SyncDirection.Received, SyncItemKind.Impediment, result.ImpedimentId.ToString("D"), record.Change.Task.Title, "edited on the phone");

            return ApplyOutcome.Written;
        }
    }

    /// <summary>
    /// Hands an attachment request the phone wrote to Events, and queues the request's tombstone
    /// once Events has answered it. A retired request, or one on a head without Events, is left
    /// alone; one met while the <c>events</c> area is off is deferred, durably, through
    /// <see cref="PhoneRequestRetirements"/>.
    /// </summary>
    /// <remarks>Rule: .devbook/domain/events/domain.md#attachment-request</remarks>
    private async Task<ApplyOutcome> ApplyEventAttachmentAsync(
        TaskChangeRecord record,
        List<SyncActivityEntry> moved,
        CancellationToken cancellationToken)
    {
        if (record.Change.DeletedAt is not null)
        {
            // Another desktop answered it, or this one did and the tombstone echoed back.
            _retirements?.Release(record.Change.Id);
            return ApplyOutcome.Held;
        }

        if (_events is null) return ApplyOutcome.Held;

        var result = await _events.ApplyAttachmentRequestAsync(record.Change, cancellationToken).ConfigureAwait(false);

        // A switch expression with no default arm, so an outcome Events adds fails the build
        // until the exchange knows what to do with it (CS8509).
        return result.Outcome switch
        {
            AttachmentRequestOutcome.NotKept => ApplyOutcome.Held,
            AttachmentRequestOutcome.AreaOff => Deferred(),
            AttachmentRequestOutcome.Unreadable => LetGo(),

            // The event may reach this desktop on its own feed later: the request is kept and
            // offered again after each pull (RetryDeferredRequestsAsync).
            AttachmentRequestOutcome.UnknownEvent => DeferredForTheEvent(),
            AttachmentRequestOutcome.AlreadyAttached
                or AttachmentRequestOutcome.Incomplete
                or AttachmentRequestOutcome.RemovedEvent => RetiredUnattached(),
            AttachmentRequestOutcome.Attached => Attached(),
        };

        ApplyOutcome Deferred()
        {
            _retirements?.Defer(record.Change);
            return ApplyOutcome.Held;
        }

        ApplyOutcome LetGo()
        {
            LogAttachmentRequestUnreadable(_log, record.Change.Task.Type, record.Change.Id);

            // Held while the area was off, it reads no better on the next retry: let it go, so
            // it is not offered on every cycle. The replica still has it for a newer build.
            _retirements?.Release(record.Change.Id);
            return ApplyOutcome.Unreadable;
        }

        ApplyOutcome DeferredForTheEvent()
        {
            LogAttachmentRequestDeferred(_log, record.Change.Id, result.Request?.EventId ?? Guid.Empty);
            return Deferred();
        }

        ApplyOutcome RetiredUnattached()
        {
            _retirements?.Add(EventAttachmentReplicaDocuments.Retire(record.Change, _time.GetUtcNow()));
            LogAttachmentRequestAttachedNothing(_log, record.Change.Id, result.Outcome);

            return ApplyOutcome.Held;
        }

        ApplyOutcome Attached()
        {
            _retirements?.Add(EventAttachmentReplicaDocuments.Retire(record.Change, _time.GetUtcNow()));
            Moved(moved, SyncDirection.Received, SyncItemKind.Note, (result.Request?.NoteId ?? Guid.Empty).ToString("D"), record.Change.Task.Title, "attached to an event");

            return ApplyOutcome.Written;
        }
    }

    /// <summary>
    /// Hands a GitHub settings document to its port and counts what it answered,
    /// exactly as <see cref="ApplyWorkDocumentAsync"/> does for Work's.
    /// </summary>
    private async Task<ApplyOutcome> ApplyGitHubSettingsAsync(
        TaskChangeRecord record,
        GitHubReplicaDocument document,
        List<SyncActivityEntry> moved,
        CancellationToken cancellationToken)
    {
        if (_github is null)
        {
            LogSkippedNoGitHubSettings(_log, record.Change.Task.Type, record.Change.Id);

            return ApplyOutcome.Unreadable;
        }

        var outcome = await _github
            .ApplyAsync(
                document,
                new GitHubReplicaCopyDto(record.Change.Task.ContentMd ?? string.Empty, record.Change.UpdatedAt),
                cancellationToken)
            .ConfigureAwait(false);

        return Counted(outcome, record, moved, SyncItemKind.GitHubSettings, "that document");
    }

    /// <summary>
    /// Counts what the GitHub settings port answered, on the rule <see cref="ApplyWorkDocumentAsync"/> keeps:
    /// a taken copy is work applied, an unreadable one is skipped with the local copy left
    /// as it is, and an echo or an older copy is held — the local one stands, as it does
    /// for a task.
    /// </summary>
    /// <param name="readsAs">What the document should have read as, for the log.</param>
    private ApplyOutcome Counted(
        ReplicaOutcome outcome,
        TaskChangeRecord record,
        List<SyncActivityEntry> moved,
        SyncItemKind kind,
        string readsAs)
    {
        switch (outcome)
        {
            case ReplicaOutcome.Taken:
                Moved(moved, SyncDirection.Received, kind, record.Change.Id.ToString("D"), record.Change.Task.Title);
                return ApplyOutcome.Written;

            case ReplicaOutcome.Unreadable:
                LogDocumentDoesNotReadAs(_log, record.Change.Task.Type, record.Change.Id, readsAs);
                return ApplyOutcome.Unreadable;

            default:
                return ApplyOutcome.Held;
        }
    }

    /// <summary>Whether a document is a capture: the Inbox's, routed by the token
    /// the service writes on one.</summary>
    private static bool IsCapture(TaskChange change) =>
        string.Equals(change.Task.Type, TaskFeedKinds.Capture, StringComparison.Ordinal);

    /// <summary>Whether a document is a note: the Inbox's, routed by its token.</summary>
    private static bool IsNote(TaskChange change) =>
        string.Equals(change.Task.Type, TaskFeedKinds.Note, StringComparison.Ordinal);

    /// <summary>What became of one record. Three outcomes rather than a bool,
    /// because "this device already holds something it has not sent" and "this
    /// build cannot read the document" are two different things to say to
    /// somebody reading a sync summary.</summary>
    private enum ApplyOutcome
    {
        /// <summary>The local copy stands.</summary>
        Held,

        /// <summary>The inbound document was written.</summary>
        Written,

        /// <summary>The document carries something this build has no member for,
        /// so it was left where it is.</summary>
        Unreadable,
    }

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Skipping capture {CaptureId} from the replica: the inbox could not take the document. "
            + "It will be offered again the next time the replica hands it out.")]
    private static partial void LogCaptureSkipped(ILogger logger, Exception? exception, Guid captureId);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Dropping {Kind} document {DocumentId} from the replica: this build no longer keeps that kind.")]
    private static partial void LogRetiredDocumentDropped(ILogger logger, string kind, Guid documentId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Skipping {Kind} document {DocumentId} from the replica: this head keeps no roadmap.")]
    private static partial void LogSkippedNoRoadmap(ILogger logger, string kind, Guid documentId);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Skipping note {NoteId} from the replica: the inbox could not take the document. "
            + "It will be offered again the next time the replica hands it out.")]
    private static partial void LogNoteSkipped(ILogger logger, Exception? exception, Guid noteId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Skipping {Kind} document {DocumentId} from the replica: this head keeps no goals.")]
    private static partial void LogSkippedNoGoals(ILogger logger, string kind, Guid documentId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Skipping {Kind} document {DocumentId} from the replica: this head keeps no impediments.")]
    private static partial void LogSkippedNoImpediments(ILogger logger, string kind, Guid documentId);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Skipping {Kind} document {DocumentId} from the replica: this build cannot read the edit. "
            + "It is left on the replica.")]
    private static partial void LogImpedimentEditUnreadable(ILogger logger, string kind, Guid documentId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Deferring impediment edit {DocumentId}: this desktop holds no impediment {ImpedimentId} yet.")]
    private static partial void LogImpedimentEditDeferred(ILogger logger, Guid documentId, Guid impedimentId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Impediment edit {DocumentId} from the phone was not applied ({Outcome}).")]
    private static partial void LogImpedimentEditNotApplied(ILogger logger, Guid documentId, ImpedimentEditRequestOutcome outcome);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Skipping {Kind} document {DocumentId} from the replica: this build cannot read the request. "
            + "It is left on the replica.")]
    private static partial void LogAttachmentRequestUnreadable(ILogger logger, string kind, Guid documentId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Deferring attachment request {DocumentId}: this desktop holds no knowledge event {EventId} yet.")]
    private static partial void LogAttachmentRequestDeferred(ILogger logger, Guid documentId, Guid eventId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Attachment request {DocumentId} from the phone attached nothing ({Outcome}).")]
    private static partial void LogAttachmentRequestAttachedNothing(ILogger logger, Guid documentId, AttachmentRequestOutcome outcome);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Skipping {Kind} document {DocumentId} from the replica: this head keeps no My Day preferences.")]
    private static partial void LogSkippedNoMyDay(ILogger logger, string kind, Guid documentId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Skipping {Kind} document {DocumentId} from the replica: this head keeps no iteration settings.")]
    private static partial void LogSkippedNoIterationSettings(ILogger logger, string kind, Guid documentId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Skipping {Kind} document {DocumentId} from the replica: this head keeps no GitHub settings.")]
    private static partial void LogSkippedNoGitHubSettings(ILogger logger, string kind, Guid documentId);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Skipping {Kind} document {DocumentId} from the replica: it does not read as {ReadsAs}. "
            + "The local copy is left as it is.")]
    private static partial void LogDocumentDoesNotReadAs(ILogger logger, string kind, Guid documentId, string readsAs);
}
