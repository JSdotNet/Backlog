using Backlog.Modules.Work.Abstractions.Tasks.Services;
using Backlog.Modules.Events.Abstractions;
using Backlog.Modules.Events.Abstractions.Services;
using Backlog.Modules.Inbox.Abstractions.DataTransferObjects;
using Backlog.Modules.Inbox.Abstractions.Services;
using Backlog.Modules.Work.Abstractions.Goals.Services;
using Backlog.Modules.Work.Abstractions.Plans.DataTransferObjects;
using Backlog.Modules.Work.Abstractions.Plans.Services;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects.TaskFeed;
using Backlog.Modules.Sync.Abstractions.Services;
using Backlog.SharedKernel;
using Backlog.SharedKernel.Replication;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Backlog.Modules.Sync.Adapters;

/// <summary>
/// What applying one page did: how many documents were written, and how many
/// this build could not read.
/// <para>
/// The two are counted apart because they mean opposite things about the health
/// of a sync. Nothing applied is the ordinary state of a device that is already
/// up to date; anything skipped is a document that will not land until this
/// build learns the token it carries, and a person looking at a sync that keeps
/// receiving and never applying deserves to be able to tell those apart.
/// </para>
/// </summary>
public readonly record struct TaskMergeOutcome(int Applied, int Skipped);

/// <summary>
/// The task feed's pull: one page reduced to a winner per document, and each winner routed
/// by its kind token to the context that owns it.
/// <para>
/// A task goes to Work, through <see cref="ITaskReplication"/>: Work's adapters read the
/// document and Work's rule (<c>TaskReplicaMerge</c> in <c>Backlog.Modules.Work</c>) decides
/// whether it replaces the local task — the one place remote data overwrites a task, and the
/// one that spawns the next occurrence a remote tick finished (local ADR 0074 §3). This class
/// routes and never looks inside a task.
/// </para>
/// <para>
/// <b>Two decisions, and they are not the same one.</b> Reducing a page to one
/// record per task is <see cref="Wins"/>, below. Deciding that record against
/// what this machine already holds is Work's, and it cannot use
/// <see cref="Wins"/> because nothing local records which device wrote a task or
/// where the replica had got to when it did — the local side has one of the
/// three fields. It answers on the one it has: is the inbound copy a later
/// version than the local one?
/// </para>
/// <para>
/// <b>Reducing a page.</b> Whole documents, last write wins, decided on three
/// fields in order — the inbound copy wins only if it is strictly greater on the
/// first field that differs:
/// </para>
/// <list type="number">
/// <item><see cref="TaskChangeRecord.ServerTimestamp"/> descending. The store's
/// own stamp, not a clock any device controls, so two machines with skewed
/// clocks still agree on the order the service saw.</item>
/// <item><see cref="TaskChange.UpdatedAt"/> descending. Cosmos writes
/// <c>_ts</c> at one-second granularity, so a tie on the first field is a
/// routine event rather than a theoretical one: two devices coming back online
/// together land in the same second regularly, and without this the winner
/// would be whichever the feed happened to list first.</item>
/// <item><see cref="TaskChangeRecord.DeviceId"/> descending, compared
/// <see cref="StringComparison.Ordinal"/>. Arbitrary, and that is the point —
/// it is a rule both devices apply to the same two values and therefore reach
/// the same answer from, which no comparison of timestamps can promise once
/// those are equal.</item>
/// </list>
/// <para>
/// Equal on all three is the same write arriving twice, and the later of two
/// identical records is neither.
/// </para>
/// <para>
/// <b>A document this build cannot read is skipped, never thrown.</b> The
/// vocabulary tokens on the wire are opaque to the service, so a newer build or
/// the phone can write one this build has no member for. Throwing would escape
/// the <c>Result</c> contract and, worse, would leave the pull cursor where it
/// was — the same page would be replayed and would throw again on every future
/// sync, so one unreadable document would stop this device receiving anything
/// ever again. The service side already takes this stance in
/// <c>TaskDocumentFactory.ToRecord</c>; this is the device half of it.
/// </para>
/// <para>
/// <b>A capture is not a task, and never reaches the task store.</b> A document
/// whose kind token is <c>capture</c> is handed to the Inbox's intake whole,
/// before the local task is read and before Work's rule is
/// consulted: the intake decides by id and status, and it never parses a
/// token, so a capture with a status this build cannot read still lands. A
/// head composed without an intake — the phone — holds captures on the replica
/// rather than writing them anywhere, which is what a head without an inbox
/// store should do with one.
/// </para>
/// <para>
/// <b>Nor is a roadmap document.</b> A document whose kind token is
/// <c>work-plan</c> (<c>roadmap-plan</c> before local ADR 0073 §10) or
/// <c>planning-pace</c> is handed to Work's plan replication port whole — its text and its stamp — before the local task is read, the way a
/// capture goes to the intake (local ADR 0018). The port decides by stamp; this
/// routes by kind and knows nothing else about either document. A head composed
/// without the port counts both Skipped and writes nothing, which is exactly what
/// an older build that has never heard of the tokens does.
/// </para>
/// <para>
/// <b>Nor are the GitHub settings.</b> A document whose kind token is
/// <c>repository-registry</c> or <c>github-accounts</c> is handed to the GitHub
/// settings port on the same terms (local ADR 0021): before the local task is read,
/// routed by kind alone, Skipped on a head composed without the port.
/// </para>
/// <para>
/// <b>Nor is a note.</b> A document whose kind token is <c>note</c> is an Inbox
/// item that syncs both ways (<c>.devbook/arc42/06-runtime-view.md#mobile-note-sync</c>),
/// and is handed to the Inbox's note port whole, before the local task is read.
/// The port decides by the note's own stamp. A head composed without it holds
/// notes on the replica, as it holds captures.
/// </para>
/// <para>
/// <b>Nor is a retired kind.</b> A <c>sprint-series</c> document, one of the sprint
/// series an older build pushed, is read and dropped (<see cref="RetiredReplicaDocuments"/>,
/// local ADR 0035): counted as nothing to do, never written and never taken as a task.
/// </para>
/// <para>
/// <b>Nor is a goal.</b> A <c>goal</c> document is one of Work's goals, whole
/// (local ADR 0035 §9), and goes to its replication port on the roadmap's terms. So does
/// an <c>impediment</c> document, to its own port.
/// </para>
/// <para>
/// <b>Nor are the My Day preferences.</b> A <c>my-day-preferences</c> document goes to
/// the preferences port on the same terms (local ADR 0032, §3): before the local task is
/// read, decided by its own stamp, and Skipped on a head without the port — which is
/// what an older desktop build does with it.
/// </para>
/// <para>
/// <b>Nor are the iteration settings.</b> An <c>iteration-settings</c> document goes to
/// Work's iteration settings port on the same terms (local ADR 0036, §4), and is
/// Skipped on a head without the port.
/// </para>
/// <para>
/// <b>Nor is an attachment request.</b> An <c>event-attachment-request</c> the phone wrote goes
/// to Events' attachment port (<c>.devbook/domain/events/domain.md#attachment-request</c>) and is
/// retired like an impediment edit once Events has answered it. A head without the port, or with
/// the <c>events</c> area off, holds it on the replica for a desktop that applies it.
/// </para>
/// </summary>
public sealed partial class TaskFeedMerge(
    ITaskReplication tasks,
    IInboxIntake? inbox = null,
    ILogger<TaskFeedMerge>? log = null,
    SyncActivityLog? activity = null,
    IRoadmapReplication? roadmap = null,
    IGitHubSettingsReplication? github = null,
    IInboxNoteReplication? notes = null,
    IMyDayPreferencesReplication? myDay = null,
    IGoalReplication? goals = null,
    IImpedimentReplication? impediments = null,
    IImpedimentEditIntake? impedimentEdits = null,
    PhoneRequestRetirements? retirements = null,
    TimeProvider? time = null,
    IIterationSettingsReplication? iteration = null,
    IEventAttachmentRequests? eventAttachments = null,
    IAppFeatureSettings? features = null)
{
    /// <summary>The kind token the service writes on a capture document. Three
    /// literals, not a reference: the service's <c>CaptureInboxItemCommandHandler</c>
    /// writes it, its two replicas filter on it, and this reads it — and the
    /// reason they are literals rather than one constant is the reason that
    /// handler gives: the Sync module may not reference the task domain, and this
    /// project seeing the service's implementation would be the reverse leak.</summary>
    private const string CaptureType = TaskFeedKinds.Capture;

    /// <summary>Where a task goes: Work's answer to the exchange.</summary>
    private readonly ITaskReplication _tasks = tasks ?? throw new ArgumentNullException(nameof(tasks));

    /// <summary>Optional by construction, not by omission: a head without an
    /// inbox store leaves it null and captures stay on the replica.</summary>
    private readonly IInboxIntake? _inbox = inbox;

    /// <summary>Where the plan and the pace go, or null on a head without a
    /// roadmap — the phone, or a desktop build from before the port.</summary>
    private readonly IRoadmapReplication? _roadmap = roadmap;

    /// <summary>Where the repository registry and the GitHub accounts go, or null on
    /// a head that keeps no GitHub settings — the phone, or a build from before the
    /// port.</summary>
    private readonly IGitHubSettingsReplication? _github = github;

    /// <summary>Where a note goes, or null on a head without an inbox store,
    /// which leaves notes on the replica.</summary>
    private readonly IInboxNoteReplication? _notes = notes;

    /// <summary>Where the My Day preferences go, or null on a head that keeps none — an
    /// older desktop build. The phone folds the document itself and composes no
    /// merge.</summary>
    private readonly IMyDayPreferencesReplication? _myDay = myDay;

    /// <summary>Where the iteration settings go, or null on a head that keeps none — an
    /// older desktop build, or the phone, which reads the iteration from the stand-up
    /// context instead.</summary>
    private readonly IIterationSettingsReplication? _iteration = iteration;

    /// <summary>Where a goal goes, or null on a head that keeps no goals — the phone, or a
    /// build from before the port.</summary>
    private readonly IGoalReplication? _goals = goals;

    /// <summary>Where an impediment goes, or null on a head that keeps no impediments.</summary>
    private readonly IImpedimentReplication? _impediments = impediments;

    /// <summary>Where an impediment edit the phone asked for is applied, or null on a head
    /// that applies none, which leaves the edit on the replica for one that does.</summary>
    private readonly IImpedimentEditIntake? _impedimentEdits = impedimentEdits;

    /// <summary>Where the tombstone of an edit Work answered waits for the push, or null
    /// on a head that sends none — the edit then stays on the replica, and the next desktop
    /// refuses it as stale.</summary>
    private readonly PhoneRequestRetirements? _retirements = retirements;

    /// <summary>Where an attachment request the phone wrote is applied, or null on a head
    /// without Events, which leaves the request on the replica for one that has it.</summary>
    private readonly IEventAttachmentRequests? _eventAttachments = eventAttachments;

    /// <summary>The switches the <c>events</c> area answers to. A head that keeps none applies
    /// no attachment request, since it cannot say the area is on.</summary>
    private readonly IAppFeatureSettings? _features = features;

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
    /// same task, by the three-field rule in the class remarks.
    /// <para>
    /// Static and pure so the rule can be asserted on its own. It is the one
    /// piece of this class both devices have to agree on exactly, and a rule that
    /// could only be exercised through a repository would be a rule nobody
    /// checked the ties of.
    /// </para>
    /// </summary>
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
    /// wrote and how many it could not read.
    /// <para>
    /// A page may carry more than one record for the same task — two devices
    /// wrote it, or one device pushed it twice — so the page is reduced to a
    /// single winner per task by <see cref="Wins"/> before anything is read. Two
    /// writes for one task in one page cost one round trip to the store rather
    /// than two, and the intermediate state never reaches disk.
    /// </para>
    /// <para>
    /// Nothing about this device's own progress is consulted. The push watermark
    /// used to be, to let an older inbound copy overwrite a local row that had
    /// already been sent; <c>ApplyOneAsync</c>'s remarks say why that is no
    /// longer a question a device answers.
    /// </para>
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
            foreach (var record in Winners(page).OrderBy(record => ImpedimentEditReplicaDocuments.Is(record.Change)))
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
        // capture written before the token existed — a `task` document with the
        // phone's name in sourceInboxId, which is what the mobile head wrote
        // until this change — is not recognised here and goes down the task
        // path below, landing as the draft task it claims to be with "mobile"
        // kept as its source. Accepted as a one-time behaviour rather than
        // special-cased: one user, both ends upgraded together, and the handful
        // of such documents are a draft each to tidy in the backlog, where a
        // rule to tell them apart would be carried by every merge for ever.
        if (IsCapture(record.Change))
        {
            // Held rather than Unreadable on a head without an intake: nothing
            // is wrong with the document, this head simply has nowhere to put it.
            if (_inbox is null) return ApplyOutcome.Held;

            InboxIntakeOutcome outcome;

            try
            {
                outcome = await _inbox.ReceiveAsync(ToCapture(record), cancellationToken).ConfigureAwait(false);
            }
            catch (Exception failure) when (failure is FormatException or ArgumentException)
            {
                // The intake decides by id and status and parses no token, but
                // the aggregate behind it still has invariants — a title, for
                // one — and the push endpoint validates nothing. Refused here
                // means skipped, for the reason the task path gives: a throw
                // would leave the cursor on this page and replay it for ever.
                LogCaptureSkipped(_log, failure, record.Change.Id);

                return ApplyOutcome.Unreadable;
            }

            // Received, Withdrawn and Updated wrote something; AlreadyKnown and Ignored
            // are the capture's echo or replay, and a replayed page writes
            // nothing — the same idempotency the task path keeps below.
            switch (outcome)
            {
                case InboxIntakeOutcome.Received:
                    Moved(
                        moved, SyncDirection.Received, SyncItemKind.Capture, record.Change.Id.ToString("D"), record.Change.Task.Title);
                    return ApplyOutcome.Written;

                case InboxIntakeOutcome.Withdrawn:
                    Moved(
                        moved, SyncDirection.Received, SyncItemKind.Capture, record.Change.Id.ToString("D"), record.Change.Task.Title, "withdrawn");
                    return ApplyOutcome.Written;

                // The phone reworded a capture still open here.
                case InboxIntakeOutcome.Updated:
                    Moved(
                        moved, SyncDirection.Received, SyncItemKind.Capture, record.Change.Id.ToString("D"), record.Change.Task.Title, "edited");
                    return ApplyOutcome.Written;

                default:
                    return ApplyOutcome.Held;
            }
        }

        if (NoteReplicaDocuments.IsNote(record.Change))
        {
            return await ApplyNoteAsync(record, moved, cancellationToken).ConfigureAwait(false);
        }

        if (RoadmapReplicaDocuments.KindOf(record.Change.Task.Type) is { } document)
        {
            return await ApplyRoadmapAsync(record, document, moved, cancellationToken).ConfigureAwait(false);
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

        if (MyDayReplicaDocuments.Is(record.Change))
        {
            return await ApplyMyDayPreferencesAsync(record, moved, cancellationToken).ConfigureAwait(false);
        }

        if (IterationReplicaDocuments.Is(record.Change))
        {
            return await ApplyIterationSettingsAsync(record, moved, cancellationToken).ConfigureAwait(false);
        }

        if (GoalReplicaDocuments.IsGoal(record.Change))
        {
            return await ApplyGoalAsync(record, moved, cancellationToken).ConfigureAwait(false);
        }

        if (ImpedimentReplicaDocuments.IsImpediment(record.Change))
        {
            return await ApplyImpedimentAsync(record, moved, cancellationToken).ConfigureAwait(false);
        }

        // Written for the phone, which reads it; a desktop takes nothing from it, and it is
        // never a task (local ADR 0035 §8).
        if (StandUpContextReplicaDocuments.Is(record.Change)) return ApplyOutcome.Held;

        if (ImpedimentEditReplicaDocuments.Is(record.Change))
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
    /// Hands a roadmap document to Work's plan port and counts what it answered.
    /// <para>
    /// Skipped, not held, on a head without the port: the document will not land
    /// until this build can take it, which is what Skipped says — and what an older
    /// build, meeting a token it cannot parse, reports for it anyway. Nothing is
    /// written either way, and the page moves on.
    /// </para>
    /// </summary>
    private async Task<ApplyOutcome> ApplyRoadmapAsync(
        TaskChangeRecord record,
        RoadmapReplicaDocument document,
        List<SyncActivityEntry> moved,
        CancellationToken cancellationToken)
    {
        if (_roadmap is null)
        {
            LogSkippedNoRoadmap(_log, record.Change.Task.Type, record.Change.Id);

            return ApplyOutcome.Unreadable;
        }

        var outcome = await _roadmap
            .ApplyAsync(
                document,
                new RoadmapReplicaCopyDto(record.Change.Task.ContentMd ?? string.Empty, record.Change.UpdatedAt),
                cancellationToken)
            .ConfigureAwait(false);

        return Counted(outcome, record, moved, SyncItemKind.Roadmap, "that document");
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

        InboxIntakeOutcome outcome;

        try
        {
            outcome = await _notes.ReceiveAsync(NoteReplicaDocuments.ToNote(record.Change), cancellationToken).ConfigureAwait(false);
        }
        catch (Exception failure) when (failure is FormatException or ArgumentException)
        {
            LogNoteSkipped(_log, failure, record.Change.Id);

            return ApplyOutcome.Unreadable;
        }

        var id = record.Change.Id.ToString("D");
        var title = record.Change.Task.Title;

        switch (outcome)
        {
            case InboxIntakeOutcome.Received:
                Moved(moved, SyncDirection.Received, SyncItemKind.Note, id, title);
                return ApplyOutcome.Written;

            case InboxIntakeOutcome.Updated:
                Moved(moved, SyncDirection.Received, SyncItemKind.Note, id, title, "edited");
                return ApplyOutcome.Written;

            case InboxIntakeOutcome.Withdrawn:
                Moved(moved, SyncDirection.Received, SyncItemKind.Note, id, title, "archived");
                return ApplyOutcome.Written;

            default:
                return ApplyOutcome.Held;
        }
    }

    /// <summary>
    /// Hands a goal document to Work's goal port and counts what it answered, exactly as
    /// <see cref="ApplyRoadmapAsync"/> does for the roadmap's (local ADR 0035 §9).
    /// </summary>
    private async Task<ApplyOutcome> ApplyGoalAsync(
        TaskChangeRecord record,
        List<SyncActivityEntry> moved,
        CancellationToken cancellationToken)
    {
        // Skipped, not held, on a head without the port: the goal will not land until
        // this build can take it, and it never becomes a task.
        if (_goals is null)
        {
            LogSkippedNoGoals(_log, record.Change.Task.Type, record.Change.Id);

            return ApplyOutcome.Unreadable;
        }

        var outcome = await _goals
            .ApplyAsync(GoalReplicaDocuments.ToCopy(record.Change), cancellationToken)
            .ConfigureAwait(false);

        return Counted(outcome, record, moved, SyncItemKind.Goal, "that goal");
    }

    /// <summary>
    /// Hands an impediment document to Work's impediment port and counts what it answered, exactly
    /// as <see cref="ApplyGoalAsync"/> does for a goal (local ADR 0035 §9).
    /// </summary>
    private async Task<ApplyOutcome> ApplyImpedimentAsync(
        TaskChangeRecord record,
        List<SyncActivityEntry> moved,
        CancellationToken cancellationToken)
    {
        if (_impediments is null)
        {
            LogSkippedNoImpediments(_log, record.Change.Task.Type, record.Change.Id);

            return ApplyOutcome.Unreadable;
        }

        var outcome = await _impediments
            .ApplyAsync(ImpedimentReplicaDocuments.ToCopy(record.Change), cancellationToken)
            .ConfigureAwait(false);

        return Counted(outcome, record, moved, SyncItemKind.Impediment, "that impediment");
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
        if (record.Change.DeletedAt is not null || _impedimentEdits is null) return ApplyOutcome.Held;

        if (ImpedimentEditReplicaDocuments.ToEdit(record.Change) is not { } edit)
        {
            LogImpedimentEditUnreadable(_log, record.Change.Task.Type, record.Change.Id);

            return ApplyOutcome.Unreadable;
        }

        var outcome = await _impedimentEdits.ApplyAsync(edit, cancellationToken).ConfigureAwait(false);

        // An impediment this desktop has not got yet may arrive later in the same pull: the
        // edit is kept and offered again once the pull is done (RetryDeferredRequestsAsync).
        if (outcome == ImpedimentEditOutcome.Unknown)
        {
            LogImpedimentEditDeferred(_log, record.Change.Id, edit.ImpedimentId);

            _retirements?.Defer(record.Change);
            return ApplyOutcome.Held;
        }

        _retirements?.Add(ImpedimentEditReplicaDocuments.Retire(record.Change, _time.GetUtcNow()));

        if (outcome != ImpedimentEditOutcome.Applied)
        {
            LogImpedimentEditNotApplied(_log, record.Change.Id, outcome);

            return ApplyOutcome.Held;
        }

        Moved(moved, SyncDirection.Received, SyncItemKind.Impediment, edit.ImpedimentId.ToString("D"), record.Change.Task.Title, "edited on the phone");
        return ApplyOutcome.Written;
    }

    /// <summary>
    /// Hands an attachment request the phone wrote to Events, which links the Talk note to the
    /// event, and queues the request's tombstone once Events has answered it — attached, already
    /// attached, incomplete or for an event removed here alike, since none of those answers
    /// changes on a second asking
    /// (<c>.devbook/domain/events/domain.md#attachment-request</c>). A retired request and one on
    /// a head without Events are left alone: another desktop may still apply them, and a retired
    /// one this desktop holds is let go. One met while the <c>events</c> area is off is deferred,
    /// since the task cursor moves past it and the area may be switched on again — after a
    /// restart too, because <see cref="PhoneRequestRetirements"/> keeps it durably.
    /// </summary>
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

        if (_eventAttachments is null) return ApplyOutcome.Held;

        if (_features?.IsEnabled(EventsFeatures.Events) != true)
        {
            _retirements?.Defer(record.Change);
            return ApplyOutcome.Held;
        }

        if (EventAttachmentReplicaDocuments.ToRequest(record.Change) is not { } request)
        {
            LogAttachmentRequestUnreadable(_log, record.Change.Task.Type, record.Change.Id);

            // Held while the area was off, it reads no better on the next retry: let it go, so
            // it is not offered on every cycle. The replica still has it for a newer build.
            _retirements?.Release(record.Change.Id);
            return ApplyOutcome.Unreadable;
        }

        var outcome = await _eventAttachments.ApplyAsync(request, cancellationToken).ConfigureAwait(false);

        // The event may reach this desktop on its own feed later: the request is kept and
        // offered again after each pull (RetryDeferredRequestsAsync).
        if (outcome == EventAttachmentOutcome.UnknownEvent)
        {
            LogAttachmentRequestDeferred(_log, record.Change.Id, request.EventId);

            _retirements?.Defer(record.Change);
            return ApplyOutcome.Held;
        }

        _retirements?.Add(EventAttachmentReplicaDocuments.Retire(record.Change, _time.GetUtcNow()));

        if (outcome != EventAttachmentOutcome.Attached)
        {
            LogAttachmentRequestAttachedNothing(_log, record.Change.Id, outcome);

            return ApplyOutcome.Held;
        }

        Moved(moved, SyncDirection.Received, SyncItemKind.Note, request.NoteId.ToString("D"), record.Change.Task.Title, "attached to an event");
        return ApplyOutcome.Written;
    }

    /// <summary>
    /// Hands the My Day preferences document to its port and counts what it answered,
    /// exactly as <see cref="ApplyRoadmapAsync"/> does for the roadmap's.
    /// </summary>
    private async Task<ApplyOutcome> ApplyMyDayPreferencesAsync(
        TaskChangeRecord record,
        List<SyncActivityEntry> moved,
        CancellationToken cancellationToken)
    {
        // Skipped, not held, on a head without the port, for the reason the roadmap's
        // documents give: the preferences will not land until this build can take them.
        if (_myDay is null)
        {
            LogSkippedNoMyDay(_log, record.Change.Task.Type, record.Change.Id);

            return ApplyOutcome.Unreadable;
        }

        var outcome = await _myDay
            .ApplyAsync(MyDayReplicaDocuments.ToCopy(record.Change), cancellationToken)
            .ConfigureAwait(false);

        return Counted(outcome, record, moved, SyncItemKind.MyDayPreferences, "the My Day preferences");
    }

    /// <summary>
    /// Hands the iteration settings document to its port and counts what it answered,
    /// exactly as <see cref="ApplyMyDayPreferencesAsync"/> does for the My Day
    /// preferences.
    /// </summary>
    private async Task<ApplyOutcome> ApplyIterationSettingsAsync(
        TaskChangeRecord record,
        List<SyncActivityEntry> moved,
        CancellationToken cancellationToken)
    {
        // Skipped, not held, on a head without the port: the settings will not land until
        // this build can take them, and the one-time feed replay brings them in then.
        if (_iteration is null)
        {
            LogSkippedNoIterationSettings(_log, record.Change.Task.Type, record.Change.Id);

            return ApplyOutcome.Unreadable;
        }

        var outcome = await _iteration
            .ApplyAsync(IterationReplicaDocuments.ToCopy(record.Change), cancellationToken)
            .ConfigureAwait(false);

        return Counted(outcome, record, moved, SyncItemKind.IterationSettings, "the iteration settings");
    }

    /// <summary>
    /// Hands a GitHub settings document to its port and counts what it answered,
    /// exactly as <see cref="ApplyRoadmapAsync"/> does for the roadmap's.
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
    /// Counts what a whole-document port answered, the one rule every such document keeps:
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

    private static bool IsCapture(TaskChange change) =>
        string.Equals(change.Task.Type, CaptureType, StringComparison.Ordinal);

    /// <summary>The capture as the Inbox wants it: the document's id, title,
    /// source, stamps, body, tags, person and the files it names, and nothing
    /// else of the task shape around them. The files travel as metadata; the
    /// intake fetches their bytes itself and records a fetch that fails on the
    /// item rather than throwing, so a file can never be why a page stalls. The tombstone stamp travels as <c>WithdrawnAt</c>; a source
    /// the service did not record is filed as unknown rather than dropped.
    /// <para>
    /// The service writes the capture's person among the document's tags as
    /// <c>@name</c> — the task shape has no field for one — and refuses any other
    /// tag carrying the sigil, so the first such tag is the person and the rest
    /// are tags. A second one cannot come from the service, and is dropped
    /// here rather than stored as a tag.
    /// </para></summary>
    private static InboxCaptureDto ToCapture(TaskChangeRecord record)
    {
        var tags = record.Change.Task.Tags ?? [];
        var person = tags.FirstOrDefault(tag => tag.StartsWith('@'));

        return new(
            record.Change.Id,
            record.Change.Task.Title,
            record.Change.Task.SourceInboxId ?? "unknown",
            record.Change.Task.CreatedAt,
            record.Change.UpdatedAt,
            record.Change.DeletedAt,
            BodyMd: string.IsNullOrWhiteSpace(record.Change.Task.ContentMd) ? null : record.Change.Task.ContentMd,
            Tags: [.. tags.Where(tag => !tag.StartsWith('@'))],
            Person: person,
            Attachments: record.Change.Task.Attachments is { Count: > 0 } attachments
                ? [.. attachments.Select(attachment => new InboxCaptureAttachmentDto(
                    attachment.Id, attachment.Name, attachment.ContentType, attachment.SizeBytes, attachment.Sha256))]
                : null);
    }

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
    private static partial void LogCaptureSkipped(ILogger logger, Exception exception, Guid captureId);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Dropping {Kind} document {DocumentId} from the replica: this build no longer keeps that kind.")]
    private static partial void LogRetiredDocumentDropped(ILogger logger, string kind, Guid documentId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Skipping {Kind} document {DocumentId} from the replica: this head keeps no roadmap.")]
    private static partial void LogSkippedNoRoadmap(ILogger logger, string kind, Guid documentId);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Skipping note {NoteId} from the replica: the inbox could not take the document. "
            + "It will be offered again the next time the replica hands it out.")]
    private static partial void LogNoteSkipped(ILogger logger, Exception exception, Guid noteId);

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
    private static partial void LogImpedimentEditNotApplied(ILogger logger, Guid documentId, ImpedimentEditOutcome outcome);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Skipping {Kind} document {DocumentId} from the replica: this build cannot read the request. "
            + "It is left on the replica.")]
    private static partial void LogAttachmentRequestUnreadable(ILogger logger, string kind, Guid documentId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Deferring attachment request {DocumentId}: this desktop holds no knowledge event {EventId} yet.")]
    private static partial void LogAttachmentRequestDeferred(ILogger logger, Guid documentId, Guid eventId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Attachment request {DocumentId} from the phone attached nothing ({Outcome}).")]
    private static partial void LogAttachmentRequestAttachedNothing(ILogger logger, Guid documentId, EventAttachmentOutcome outcome);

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
