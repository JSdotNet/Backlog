using Backlog.Modules.Inbox.Abstractions;
using Backlog.Modules.Inbox.Abstractions.Services;
using Backlog.Modules.Sync.Abstractions;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using Backlog.Modules.Sync.Abstractions.Services;
using Backlog.Modules.Work.Abstractions.Goals.Services;
using Backlog.Modules.Work.Abstractions.Plans.Services;
using Backlog.Modules.Work.Abstractions.Tasks.Services;
using Backlog.Modules.Work.Tasks;
using Backlog.Modules.Work.Tasks.DomainModels;
using Backlog.SharedKernel.Changes;
using Backlog.SharedKernel.Results;

namespace Backlog.Infrastructure.Sync;

/// <summary>What one exchange did, for a screen to show and a test to assert.
/// <paramref name="Pulled"/> counts what came back and <paramref name="Applied"/>
/// what was written, and the two differ on purpose: a device's own echo and a
/// replayed page both arrive and change nothing, so "pulled 40, applied 0" is a
/// healthy answer rather than a broken one.
/// <para>
/// <paramref name="Skipped"/> is the one number here that is never healthy:
/// documents this build could not read. They are left in the replica and the
/// exchange carries on, so the count is the only thing that says it happened.
/// </para></summary>
public sealed record TaskSyncSummary(int Pushed, int Pulled, int Applied, int Skipped, DateTimeOffset At)
{
    /// <summary>Tasks offered in a push the replica did not take, because it
    /// already held a later version. Never healthy either: the task stamps an
    /// edit past the copy it edits, so a refusal means two devices really did
    /// edit the same task, and this device's edit is the one that lost.</summary>
    public int Refused { get; init; }
}

/// <summary>
/// One exchange with the replica: push what changed here, pull what changed
/// elsewhere.
/// <para>
/// The two halves are separate methods as well as a combined one because they
/// fail separately and a person may want only one of them — pushing works while
/// a cursor is being reissued, and pulling works on a device that has nothing of
/// its own to send.
/// </para>
/// </summary>
public sealed class TaskSyncSession
{
    /// <summary>How many changes go in one push. Large enough that a device
    /// returning from a week away sends a handful of requests rather than
    /// hundreds, small enough that a failure loses one batch's worth of progress
    /// rather than the run's.</summary>
    private const int PushBatchSize = 200;

    /// <summary>The kind token a capture document carries. The same literal
    /// <see cref="TaskReplicaMerge"/> reads and the service writes, duplicated
    /// for the reason given there.</summary>
    private const string CaptureType = "capture";

    private readonly TaskSyncClient _client;
    private readonly TaskReplicaMerge _merge;
    private readonly ITaskRepository _tasks;
    private readonly ITaskSyncStateStore _state;
    private readonly IDeviceCredentialStore _credentials;
    private readonly TimeProvider _time;
    private readonly IInboxCaptureOutbox? _outbox;
    private readonly SyncActivityLog? _activity;
    private readonly IRoadmapReplication? _roadmap;
    private readonly IGitHubSettingsReplication? _github;
    private readonly IInboxNoteReplication? _notes;
    private readonly IMyDayPreferencesReplication? _myDay;
    private readonly IGoalReplication? _goals;
    private readonly IImpedimentReplication? _impediments;
    private readonly IStandUpContextSource? _standUpContext;
    private readonly PhoneRequestRetirements? _retirements;
    private readonly IIterationSettingsReplication? _iteration;

    /// <param name="credentials">Whose device this is. Read before every push
    /// and pull to check the progress in <paramref name="state"/> belongs to the
    /// same owner and device — see <see cref="ReconcileIdentity"/>.</param>
    /// <param name="outbox">The Inbox's acknowledgements waiting to leave this
    /// machine, or null on a head that has no inbox store. Optional by
    /// construction, so the mobile head composes exactly as it did.</param>
    /// <param name="activity">Where each document that leaves is written down
    /// by name, or null on a head with nothing to show one in. What arrives is
    /// recorded by the merge, which is the one that knows whether it was
    /// kept.</param>
    /// <param name="roadmap">Where the roadmap plan and the planning pace are read
    /// from for the push (local ADR 0018), or null on a head without a roadmap.
    /// Optional for the reason <paramref name="outbox"/> is.</param>
    /// <param name="github">Where the repository registry and the GitHub accounts are
    /// read from for the push (local ADR 0021), or null on a head that keeps no GitHub
    /// settings. Optional for the same reason.</param>
    /// <param name="myDay">Where the My Day preferences are read from for the push
    /// (local ADR 0032), or null on a head that keeps none. Optional for the same
    /// reason.</param>
    /// <param name="goals">Where every goal is read from for the push (local ADR 0035),
    /// or null on a head that keeps no goals. Optional for the same reason.</param>
    /// <param name="impediments">Where every impediment is read from for the push (local
    /// ADR 0035), or null on a head that keeps no impediments. Optional for the same reason.</param>
    /// <param name="standUpContext">Where the stand-up context the phone reads is read from
    /// for the push (local ADR 0035 §8), or null on a head that keeps no goals.</param>
    /// <param name="retirements">The tombstones of the impediment edits the merge dealt
    /// with, sent by the push, or null on a head that applies none.</param>
    /// <param name="iteration">Where the iteration settings are read from for the push
    /// (local ADR 0036), or null on a head that keeps none. Optional for the reason
    /// <paramref name="outbox"/> is.</param>
    public TaskSyncSession(
        TaskSyncClient client,
        TaskReplicaMerge merge,
        ITaskRepository tasks,
        ITaskSyncStateStore state,
        IDeviceCredentialStore credentials,
        TimeProvider time,
        IInboxCaptureOutbox? outbox = null,
        SyncActivityLog? activity = null,
        IRoadmapReplication? roadmap = null,
        IGitHubSettingsReplication? github = null,
        IInboxNoteReplication? notes = null,
        IMyDayPreferencesReplication? myDay = null,
        IGoalReplication? goals = null,
        IImpedimentReplication? impediments = null,
        IStandUpContextSource? standUpContext = null,
        PhoneRequestRetirements? retirements = null,
        IIterationSettingsReplication? iteration = null)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(merge);
        ArgumentNullException.ThrowIfNull(tasks);
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(credentials);
        ArgumentNullException.ThrowIfNull(time);

        _client = client;
        _merge = merge;
        _tasks = tasks;
        _state = state;
        _credentials = credentials;
        _time = time;
        _outbox = outbox;
        _activity = activity;
        _roadmap = roadmap;
        _github = github;
        _notes = notes;
        _myDay = myDay;
        _goals = goals;
        _impediments = impediments;
        _standUpContext = standUpContext;
        _retirements = retirements;
        _iteration = iteration;
    }

    /// <summary>
    /// Starts the progress over when it was recorded for a different identity.
    /// <para>
    /// The watermark says what one owner's replica has accepted from this
    /// device, and the cursor is signed for one owner. Neither survives the
    /// device becoming somebody else — which is what forgetting the credential and
    /// registering or pairing again does — yet the file that holds them is not
    /// tied to the credential and used to sit untouched through it. The result
    /// was a device that joined a new owner, re-sent only what it had edited
    /// since, and left the new replica without everything it had pushed to the old
    /// one: a second machine pairing in saw a fraction of the first one's tasks
    /// and none of its sessions, with nothing anywhere to say why.
    /// </para>
    /// <para>
    /// The cursor half healed itself — the service refuses a cursor signed for
    /// another owner and the pull starts over — which is exactly why the push half
    /// went unnoticed. Both are reset here so the two cannot disagree again, and a
    /// state with no identity recorded at all is reset too: it predates this
    /// check, and a watermark of unknown provenance is the gap, not a saving.
    /// </para>
    /// <para>
    /// Called at the top of both halves rather than once in
    /// <see cref="SyncAsync"/>, because a caller may run either alone and the
    /// invariant is the state's, not the exchange's.
    /// </para>
    /// </summary>
    private void ReconcileIdentity()
    {
        if (_credentials.Current is not { } me) return;

        var state = _state.Current;
        if (state.OwnerId == me.OwnerId && state.DeviceId == me.DeviceId) return;

        // The feed replays are kept: starting over reads the new owner's feed from the
        // start anyway, so each is as done for it as it was for the old one.
        _state.Save(new TaskSyncState(DateTimeOffset.MinValue, null, me.OwnerId, me.DeviceId) { FeedReplays = state.FeedReplays });
    }

    /// <summary>
    /// Sends everything this machine has changed since the watermark.
    /// <para>
    /// The watermark advances to the highest <c>UpdatedAt</c> that was actually
    /// accepted, and never to <see cref="TimeProvider.GetUtcNow"/>. A task saved
    /// while a batch was in flight carries a stamp between the two, and a
    /// watermark set to now would step over it: the edit would never be selected
    /// again and would stay on this machine for good, with nothing failing to say
    /// so.
    /// </para>
    /// <para>
    /// It advances per batch rather than at the end, so a run that dies on the
    /// third batch of five keeps the first two — the next run resends one batch's
    /// worth at most, and resending is free under a whole-document upsert.
    /// </para>
    /// <para>
    /// <b>And never into the middle of a stamp.</b> <c>UpdatedAt</c> is not
    /// unique — <c>TaskItem</c>'s constructor stamps it from <c>createdAt</c>, so
    /// anything that builds several tasks from one clock reading gives them all
    /// the same one — and the selection is strictly greater than the watermark.
    /// A batch boundary that falls inside a shared stamp therefore has to stop
    /// short of it: advancing onto it would exclude every task still carrying it
    /// from every future run, permanently and with nothing failing to say so.
    /// </para>
    /// <para>
    /// The selection is <see cref="ITaskRepository.ListChangedSinceAsync"/> and
    /// not <see cref="ITaskRepository.ListAsync"/>, because a tombstone has to be
    /// in it: <c>ListAsync</c> hides a deleted task from every screen by design,
    /// and a push built on it would leave a deletion on this machine forever
    /// while the other device kept the task. That read already applies the
    /// watermark and the ordering this loop depends on, so there is nothing to
    /// filter or sort here.
    /// </para>
    /// <para>
    /// <b>After the tasks, the inbox's acknowledgements.</b> A capture this
    /// desktop routed or archived is told to the replica as a tombstone of the
    /// capture document, through this same push and counted in
    /// <see cref="TaskSyncSummary.Pushed"/>. Its own outbox rather than the task
    /// watermark, because a capture is not a row in the task store and never
    /// was; the flag on the inbox item is cleared only once the replica has
    /// accepted the batch it went in, so an acknowledgement decided offline
    /// waits for the first push that succeeds and a failed one leaves it — and
    /// every one after it — exactly where it was.
    /// </para>
    /// <para>
    /// <b>Last, the roadmap's two documents</b> (local ADR 0018): the plan and the
    /// pace, each sent whole when its stamp is later than the one this device last
    /// had accepted for it — see <see cref="PushRoadmapAsync"/>. A device that never
    /// saved either sends nothing. Then the GitHub settings' two on the same terms.
    /// </para>
    /// </summary>
    public async Task<Result<TaskSyncSummary>> PushAsync(CancellationToken cancellationToken = default)
    {
        ReconcileIdentity();

        var watermark = _state.Current.PushWatermark;

        var pending = (await _tasks.ListChangedSinceAsync(watermark, cancellationToken).ConfigureAwait(false))
            .ToList();

        var pushed = 0;
        var refused = 0;

        for (var start = 0; start < pending.Count; start += PushBatchSize)
        {
            var batch = pending.GetRange(start, Math.Min(PushBatchSize, pending.Count - start));
            var changes = batch.Select(TaskReplicaMerge.ToChange).ToList();

            var response = await _client.PushAsync(changes, cancellationToken).ConfigureAwait(false);
            Error? failure = response switch
            {
                Ok<PushTasksResponse>(var answer) => Sent(answer),
                Error error => error,
            };
            if (failure is { } failed) return failed;

            // Null once the batch is counted, logged and past the watermark, so the loop goes on.
            Error? Sent(PushTasksResponse answer)
            {
                // A 200 with fewer accepted than sent is the replica keeping a later
                // version of the rest. The response does not say which, and the
                // watermark still moves past them — offered again they would be
                // refused again — so the count is where the loss is said.
                var refusedInBatch = Math.Max(0, batch.Count - answer.Accepted);
                pushed += answer.Accepted;
                refused += refusedInBatch;

                // After the service answered and not before: the log says what left,
                // and a batch the replica rejected outright never did. Nor did a
                // batch it took nothing from — the echo of what this device pulled
                // last time, which sits above the watermark like an edit and which
                // the replica answers with a count of zero. A person completing a
                // task on the other machine saw it listed here as sent back to them
                // a moment after it arrived, and read that as this machine
                // overwriting their work. A batch it took in part is logged with the
                // shortfall on every line, because the response cannot say which of
                // them stayed behind; the all-or-nothing echo is the case that
                // happens on every cycle, and it is listed nowhere.
                // One RecordRange per batch, so the footer redraws once per request.
                if (answer.Accepted > 0 && _activity is { } activity)
                {
                    activity.RecordRange(batch.Select(task => activity.Entry(
                        SyncDirection.Sent, SyncItemKind.Task, task.Id.ToString("D"), task.Title,
                        SentNote(task.DeletedAt is null ? null : "deleted", refusedInBatch, batch.Count))));
                }

                if (ReplicaRoutes.WatermarkAfter(batch, final: start + batch.Count >= pending.Count, task => task.UpdatedAt) is { } advanced)
                {
                    _state.Save(_state.Current with { PushWatermark = advanced });
                }

                return null;
            }
        }

        if (_notes is not null)
        {
            var sent = await PushNotesAsync(_notes, cancellationToken).ConfigureAwait(false);
            Error? failure = sent switch
            {
                Ok<int>(var notesPushed) => Counted((notesPushed, 0)),
                Error error => error,
            };
            if (failure is { } failed) return failed;
        }

        if (_outbox is not null)
        {
            var acknowledgements = (await _outbox.ListPendingAsync(cancellationToken).ConfigureAwait(false)).ToList();

            // The same batches the tasks go in, for the same reason and one
            // more: the service refuses a push over its limit outright, so an
            // outbox that grew past it offline would otherwise send one
            // request that can never be accepted, on every tick, for ever.
            // Each batch is marked sent as it lands, so a failure part way
            // keeps what got through and leaves the rest exactly as it was.
            for (var start = 0; start < acknowledgements.Count; start += PushBatchSize)
            {
                var batch = acknowledgements.GetRange(start, Math.Min(PushBatchSize, acknowledgements.Count - start));
                var tombstones = batch
                    .Select(ack => new TaskChange(ack.CaptureId, ack.AcknowledgedAt, ack.AcknowledgedAt, AcknowledgementPayload(ack)))
                    .ToList();

                var response = await _client.PushAsync(tombstones, cancellationToken).ConfigureAwait(false);
                Error? failure = response switch
                {
                    Ok<PushTasksResponse>(var answer) => await AcknowledgedAsync(answer).ConfigureAwait(false),
                    Error error => error,
                };
                if (failure is { } failed) return failed;

                // Null once the batch is counted, logged and marked sent, so the loop goes on.
                async Task<Error?> AcknowledgedAsync(PushTasksResponse answer)
                {
                    pushed += answer.Accepted;

                    if (_activity is { } activity)
                    {
                        activity.RecordRange(batch.Select(ack => IsNoteAcknowledgement(ack)
                            ? activity.Entry(SyncDirection.Sent, SyncItemKind.Note, ack.CaptureId.ToString("D"), ack.Title, "archived")
                            : activity.Entry(SyncDirection.Sent, SyncItemKind.Capture, ack.CaptureId.ToString("D"), ack.Title, "acknowledged")));
                    }

                    await _outbox
                        .MarkSentAsync([.. batch.Select(ack => ack.CaptureId)], cancellationToken)
                        .ConfigureAwait(false);
                    return null;
                }
            }
        }

        if (_roadmap is not null)
        {
            var documents = await PushRoadmapAsync(_roadmap, cancellationToken).ConfigureAwait(false);
            Error? failure = documents switch
            {
                Ok<(int Pushed, int Refused)>(var counts) => Counted(counts),
                Error error => error,
            };
            if (failure is { } failed) return failed;
        }

        if (_github is not null)
        {
            var documents = await PushGitHubSettingsAsync(_github, cancellationToken).ConfigureAwait(false);
            Error? failure = documents switch
            {
                Ok<(int Pushed, int Refused)>(var counts) => Counted(counts),
                Error error => error,
            };
            if (failure is { } failed) return failed;
        }

        if (_myDay is not null)
        {
            var documents = await PushMyDayPreferencesAsync(_myDay, cancellationToken).ConfigureAwait(false);
            Error? failure = documents switch
            {
                Ok<(int Pushed, int Refused)>(var counts) => Counted(counts),
                Error error => error,
            };
            if (failure is { } failed) return failed;
        }

        if (_iteration is not null)
        {
            var documents = await PushIterationSettingsAsync(_iteration, cancellationToken).ConfigureAwait(false);
            Error? failure = documents switch
            {
                Ok<(int Pushed, int Refused)>(var counts) => Counted(counts),
                Error error => error,
            };
            if (failure is { } failed) return failed;
        }

        if (_goals is not null)
        {
            var documents = await PushGoalsAsync(_goals, cancellationToken).ConfigureAwait(false);
            Error? failure = documents switch
            {
                Ok<(int Pushed, int Refused)>(var counts) => Counted(counts),
                Error error => error,
            };
            if (failure is { } failed) return failed;
        }

        if (_impediments is not null)
        {
            var documents = await PushImpedimentsAsync(_impediments, cancellationToken).ConfigureAwait(false);
            Error? failure = documents switch
            {
                Ok<(int Pushed, int Refused)>(var counts) => Counted(counts),
                Error error => error,
            };
            if (failure is { } failed) return failed;
        }

        if (_standUpContext is not null)
        {
            var documents = await PushStandUpContextAsync(_standUpContext, cancellationToken).ConfigureAwait(false);
            Error? failure = documents switch
            {
                Ok<(int Pushed, int Refused)>(var counts) => Counted(counts),
                Error error => error,
            };
            if (failure is { } failed) return failed;
        }

        var retired = await PushRetirementsAsync(cancellationToken).ConfigureAwait(false);
        return retired switch
        {
            Ok<int>(var retiredCount) => Result.Success(new TaskSyncSummary(pushed + retiredCount, 0, 0, 0, _time.GetUtcNow()) { Refused = refused }),
            Error retiredError => retiredError,
        };

        // Null once the counts are added, so the push goes on to the next kind.
        Error? Counted((int Pushed, int Refused) counts)
        {
            pushed += counts.Pushed;
            refused += counts.Refused;
            return null;
        }
    }

    /// <summary>
    /// Sends the My Day preferences as one whole document when their stamp is later
    /// than the one this device last had accepted (local ADR 0032, §3) — on the terms
    /// <see cref="PushRoadmapAsync"/> gives for the roadmap's, the kind token as the
    /// mark. A device that never set the switch has no document and sends nothing, so a
    /// newly paired desktop takes the other's choice rather than the default.
    /// </summary>
    private Task<Result<(int Pushed, int Refused)>> PushMyDayPreferencesAsync(
        IMyDayPreferencesReplication myDay,
        CancellationToken cancellationToken) =>
        PushWholeDocumentsAsync(
            new[] { MyDayReplicaDocuments.PreferencesType },
            async _ => await myDay.ReadAsync(cancellationToken).ConfigureAwait(false) is { } copy
                ? MyDayReplicaDocuments.ToChange(copy)
                : null,
            SyncItemKind.MyDayPreferences,
            cancellationToken);

    /// <summary>
    /// Sends the iteration settings as one whole document when their stamp is later than
    /// the one this device last had accepted (local ADR 0036, §4) — on the terms
    /// <see cref="PushMyDayPreferencesAsync"/> gives, the kind token as the mark. A device
    /// that never chose an iteration has no document and sends nothing, so a newly paired
    /// desktop takes the other's choice rather than Week. A legacy value seeded at the
    /// floor stamp is sent like any other the first time, since no mark is held yet.
    /// </summary>
    private Task<Result<(int Pushed, int Refused)>> PushIterationSettingsAsync(
        IIterationSettingsReplication iteration,
        CancellationToken cancellationToken) =>
        PushWholeDocumentsAsync(
            new[] { IterationReplicaDocuments.SettingsType },
            async _ => await iteration.ReadAsync(cancellationToken).ConfigureAwait(false) is { } copy
                ? IterationReplicaDocuments.ToChange(copy)
                : null,
            SyncItemKind.IterationSettings,
            cancellationToken);

    /// <summary>
    /// Sends the roadmap plan and the planning pace, each as one whole document, when
    /// its stamp is later than the one this device last had accepted for it.
    /// <para>
    /// One request per document rather than one for both, so a refusal says which
    /// was refused. Neither is selected by the task watermark — each has its own mark
    /// in <see cref="TaskSyncState.DocumentWatermarks"/>, moved past the copy that was
    /// offered whether the replica took it or refused it: a refused copy is one the
    /// replica already holds a later version of, which the pull that follows brings
    /// back, and offering it again would be refused again. That includes the echo of a
    /// copy this device pulled, which sits above its mark once, the way a pulled task
    /// sits above the task watermark.
    /// </para>
    /// <para>
    /// A document the port answers nothing for was never saved here and is not sent:
    /// a newly paired machine takes the other machine's plan and pace rather than
    /// replacing them with an empty plan or the default of seven.
    /// </para>
    /// </summary>
    private Task<Result<(int Pushed, int Refused)>> PushRoadmapAsync(
        IRoadmapReplication roadmap,
        CancellationToken cancellationToken) =>
        PushWholeDocumentsAsync(
            RoadmapReplicaDocuments.All,
            async document => await roadmap.ReadAsync(document, cancellationToken).ConfigureAwait(false) is { } copy
                ? RoadmapReplicaDocuments.ToChange(document, copy.Content, copy.UpdatedAt)
                : null,
            SyncItemKind.Roadmap,
            cancellationToken);

    /// <summary>
    /// The loop every kind of whole document shares — the roadmap's, the GitHub
    /// settings', the goals and the impediments: one request per document whose copy is later
    /// than its mark, the mark moved past whatever was offered, and the accepted and
    /// refused counts kept apart. <paramref name="read"/> answers the document as a
    /// change, or null for one this device never saved. <paramref name="markOf"/> names
    /// the mark where a kind has many documents; without it the kind token is the mark.
    /// </summary>
    private async Task<Result<(int Pushed, int Refused)>> PushWholeDocumentsAsync<TDocument>(
        IEnumerable<TDocument> documents,
        Func<TDocument, Task<TaskChange?>> read,
        SyncItemKind itemKind,
        CancellationToken cancellationToken,
        Func<TaskChange, string>? markOf = null)
    {
        var pushed = 0;
        var refused = 0;

        foreach (var document in documents)
        {
            if (await read(document).ConfigureAwait(false) is not { } change) continue;

            // Keyed by the kind token where a kind has one document, and by whatever
            // the caller names where it has many.
            var kind = markOf?.Invoke(change) ?? change.Task.Type;
            if (_state.Current.DocumentWatermark(kind) is { } sent && change.UpdatedAt <= sent) continue;

            var response = await _client.PushAsync([change], cancellationToken).ConfigureAwait(false);
            Error? failure = response switch
            {
                Ok<PushTasksResponse>(var answer) => Sent(answer),
                Error error => error,
            };
            if (failure is { } failed) return failed;

            // Null once the document is counted and its mark moved, so the loop goes on.
            Error? Sent(PushTasksResponse answer)
            {
                if (answer.Accepted > 0)
                {
                    pushed += 1;
                    _activity?.Record(SyncDirection.Sent, itemKind, change.Id.ToString("D"), change.Task.Title);
                }
                else
                {
                    refused += 1;
                }

                _state.Save(_state.Current.WithDocumentWatermark(kind, change.UpdatedAt));
                return null;
            }
        }

        return Result.Success((pushed, refused));
    }

    /// <summary>
    /// Sends the repository registry and the GitHub accounts, each as one whole
    /// document, when its stamp is later than the one this device last had accepted
    /// for it (local ADR 0021, Decision §4) — on the terms
    /// <see cref="PushRoadmapAsync"/> gives for the roadmap's, mark and all. A
    /// document the port answers nothing for was never saved here and is not sent, so
    /// a newly paired machine takes the other machine's registry and accounts rather
    /// than replacing them with empty lists.
    /// </summary>
    private Task<Result<(int Pushed, int Refused)>> PushGitHubSettingsAsync(
        IGitHubSettingsReplication github,
        CancellationToken cancellationToken) =>
        PushWholeDocumentsAsync(
            GitHubReplicaDocuments.All,
            async document => await github.ReadAsync(document, cancellationToken).ConfigureAwait(false) is { } copy
                ? GitHubReplicaDocuments.ToChange(document, copy.Content, copy.UpdatedAt)
                : null,
            SyncItemKind.GitHubSettings,
            cancellationToken);

    /// <summary>
    /// Sends every goal, each as one whole document, when its stamp is later than the one
    /// this device last had accepted for that goal — on the terms
    /// <see cref="PushRoadmapAsync"/> gives the roadmap's, with a mark per goal. A device
    /// that never set a goal sends nothing.
    /// </summary>
    private async Task<Result<(int Pushed, int Refused)>> PushGoalsAsync(
        IGoalReplication goals,
        CancellationToken cancellationToken)
    {
        var held = await goals.ReadAllAsync(cancellationToken).ConfigureAwait(false);

        return await PushWholeDocumentsAsync(
            held,
            copy => Task.FromResult<TaskChange?>(GoalReplicaDocuments.ToChange(copy)),
            SyncItemKind.Goal,
            cancellationToken,
            change => GoalReplicaDocuments.MarkOf(change.Id)).ConfigureAwait(false);
    }

    /// <summary>Sends every impediment, each as one whole document, on the terms
    /// <see cref="PushGoalsAsync"/> gives a goal, with a mark per impediment.</summary>
    private async Task<Result<(int Pushed, int Refused)>> PushImpedimentsAsync(
        IImpedimentReplication impediments,
        CancellationToken cancellationToken)
    {
        var held = await impediments.ReadAllAsync(cancellationToken).ConfigureAwait(false);

        return await PushWholeDocumentsAsync(
            held,
            copy => Task.FromResult<TaskChange?>(ImpedimentReplicaDocuments.ToChange(copy)),
            SyncItemKind.Impediment,
            cancellationToken,
            change => ImpedimentReplicaDocuments.MarkOf(change.Id)).ConfigureAwait(false);
    }

    /// <summary>
    /// Sends the stand-up context the phone reads (local ADR 0035 §8) as one whole document
    /// when its stamp is later than the one this device last had accepted — on the terms
    /// <see cref="PushMyDayPreferencesAsync"/> gives, the kind token as the mark. The source
    /// stamps it afresh only when what it says changed, so an unchanged reading is not sent.
    /// </summary>
    private Task<Result<(int Pushed, int Refused)>> PushStandUpContextAsync(
        IStandUpContextSource standUpContext,
        CancellationToken cancellationToken) =>
        PushWholeDocumentsAsync(
            new[] { StandUpContextReplicaDocuments.ContextType },
            async _ => await standUpContext.ReadAsync(cancellationToken).ConfigureAwait(false) is { } copy
                ? StandUpContextReplicaDocuments.ToChange(copy)
                : null,
            SyncItemKind.Goal,
            cancellationToken);

    /// <summary>
    /// Sends the tombstone of every impediment edit the merge has dealt with since the last
    /// push, so the replica holds each edit as retired and no device applies it again
    /// (local ADR 0035 §8), and forgets the ones it took.
    /// </summary>
    private async Task<Result<int>> PushRetirementsAsync(CancellationToken cancellationToken)
    {
        if (_retirements?.Waiting() is not { Count: > 0 } waiting) return Result.Success(0);

        var response = await _client.PushAsync(waiting, cancellationToken).ConfigureAwait(false);
        return response switch
        {
            Ok<PushTasksResponse>(var answer) => Sent(answer),
            Error error => error,
        };

        Result<int> Sent(PushTasksResponse answer)
        {
            // Taken or refused alike: a refusal means the replica holds a later copy, which is
            // a tombstone another desktop sent for the same edit.
            _retirements.Sent(waiting);
            return Result.Success(answer.Accepted);
        }
    }

    /// <summary>The note a sent task's log line carries: what was already known
    /// about it, and — when the replica took the batch only in part — how much
    /// of the batch it did not take, since the response cannot say which.</summary>
    private static string? SentNote(string? note, int refusedInBatch, int batchCount)
    {
        if (refusedInBatch == 0) return note;

        var shortfall = $"{refusedInBatch} of {batchCount} in this batch refused as stale";
        return note is null ? shortfall : $"{note}; {shortfall}";
    }

    /// <summary>
    /// Reads the owner's change feed to its end, applying each page as it
    /// arrives.
    /// <para>
    /// The cursor is saved after every successful page, so a pull interrupted
    /// half way resumes rather than restarts. The cost of saving too eagerly is a
    /// page replayed when a run dies between applying and saving, and a replayed
    /// page writes nothing — see <see cref="TaskReplicaMerge"/>. The cost of
    /// saving once at the end would be a device that never finishes catching up
    /// because it starts from the beginning every time.
    /// </para>
    /// <para>
    /// It loops until the service says <c>HasMore</c> is false rather than until
    /// a page comes back empty: the feed's position advances whether or not a
    /// page had anything in it, and an empty page still hands back a cursor worth
    /// keeping. <c>HasMore</c> is the store's own "you are caught up" signal and
    /// not a guess from the page size, so a short page is not the end of the feed
    /// and this loop must not read one as such.
    /// </para>
    /// <para>
    /// <b>A cursor the service will not resume from is recovered from once.</b>
    /// A container recreated by a redeploy, or the local emulator restarting on a
    /// fresh volume, retires every continuation ever minted against it; a device
    /// that kept sending its stored one would get a 400 on every pull it ever
    /// made again, and the only way out would be deleting the state file by hand.
    /// So the cursor is forgotten — on disk before the retry, so a run that dies
    /// in between does not send it again either — and the feed is read from the
    /// beginning, which is what a freshly paired device does anyway.
    /// </para>
    /// <para>
    /// Once, and not in a loop: a service answering "expired" to a pull that
    /// carried no cursor is saying something starting over cannot fix.
    /// <see cref="SyncErrorCodes.SyncCursorNotYours"/> is deliberately not on the
    /// list — a correctly-signed cursor for another owner's feed is the one event
    /// .devbook/arc42/adr/0005 section Consequences asks to be loud about, and quietly
    /// starting over is exactly the quiet.
    /// </para>
    /// </summary>
    public async Task<Result<TaskSyncSummary>> PullAsync(CancellationToken cancellationToken = default)
    {
        ReconcileIdentity();

        var cursor = _state.Current.PullCursor;
        var pulled = 0;
        var applied = 0;
        var skipped = 0;
        var startedOver = false;
        var more = true;

        while (more)
        {
            var page = await _client
                .PullAsync(cursor, TaskSyncClient.DefaultMaxItems, cancellationToken)
                .ConfigureAwait(false);

            Error? failure = page switch
            {
                Ok<PullTasksResponse>(var feed) => await AppliedAsync(feed).ConfigureAwait(false),
                Error error => StartedOverOr(error),
            };
            if (failure is { } failed) return failed;
        }

        return Result.Success(new TaskSyncSummary(0, pulled, applied, skipped, _time.GetUtcNow()));

        // The error when starting over cannot help; null once the cursor and counts are reset.
        Error? StartedOverOr(Error error)
        {
            if (startedOver || cursor is null || !ReplicaRoutes.Retired(error.Code))
            {
                return error;
            }

            startedOver = true;
            cursor = null;
            _state.Save(_state.Current with { PullCursor = null });

            // The counts go with the cursor. What was applied before the
            // restart is about to arrive again, and a summary that added the
            // two would tell the person their backlog moved twice.
            pulled = 0;
            applied = 0;
            skipped = 0;

            return null;
        }

        // Null once the page is applied and its cursor saved; the last page ends the loop.
        async Task<Error?> AppliedAsync(PullTasksResponse feed)
        {
            pulled += feed.Tasks.Count;

            // One applied page is one sync change set (local ADR 0071 §2): every task,
            // plan, goal and impediment the page carries, and any occurrence it spawns
            // under its own system change set.
            TaskMergeOutcome merged;
            using (ChangeContext.Begin(ChangeActor.Sync, "applying a task sync page"))
            {
                merged = await _merge
                    .ApplyAsync(feed.Tasks, cancellationToken)
                    .ConfigureAwait(false);
            }

            applied += merged.Applied;
            skipped += merged.Skipped;

            cursor = feed.Since;
            _state.Save(_state.Current with { PullCursor = cursor });

            more = feed.HasMore;
            return null;
        }
    }

    /// <summary>
    /// Push, then pull.
    /// <para>
    /// In that order because the pull is what tells this device it is up to date,
    /// and a pull that ran first would say so while local work was still
    /// unsent. A push that fails stops the exchange rather than being followed by
    /// a pull: the failure is almost always the service being unreachable, and a
    /// second call to say the same thing is a second thing for a person to read.
    /// </para>
    /// <para>
    /// The order is safe because the replica refuses a stale push
    /// (<c>TaskChangePrecedence</c>): a device holding an older copy of a task
    /// the other machine has since edited sends it, is refused, and takes the
    /// newer document on the pull that follows. Before the replica compared
    /// stamps this order let the stale copy land on top of the newer one, which
    /// is what pulling first would have prevented; the refusal makes the order a
    /// matter of what the summary reads rather than of what survives.
    /// </para>
    /// </summary>
    public async Task<Result<TaskSyncSummary>> SyncAsync(CancellationToken cancellationToken = default)
    {
        var push = await PushAsync(cancellationToken).ConfigureAwait(false);
        return push switch
        {
            Ok<TaskSyncSummary>(var pushSummary) => await PullAfterAsync(pushSummary).ConfigureAwait(false),
            Error error => error,
        };

        async Task<Result<TaskSyncSummary>> PullAfterAsync(TaskSyncSummary pushSummary)
        {
            var pull = await PullAsync(cancellationToken).ConfigureAwait(false);
            return pull switch
            {
                Ok<TaskSyncSummary>(var pullSummary) => await AnsweredAsync(pushSummary, pullSummary).ConfigureAwait(false),
                Error error => error,
            };
        }

        async Task<Result<TaskSyncSummary>> AnsweredAsync(TaskSyncSummary pushSummary, TaskSyncSummary pullSummary)
        {
            // A phone request the pull met before its impediment or event — or while the events
            // area was off — is offered again now the pull is done.
            await _merge.RetryDeferredRequestsAsync(cancellationToken).ConfigureAwait(false);

            // An edit from the phone this pull applied goes back at once: the impediment it
            // changed, and the edit's tombstone, so the phone reads the change on its next pull.
            var answered = 0;
            if (_retirements?.Waiting() is { Count: > 0 })
            {
                if (_impediments is not null)
                {
                    var documents = await PushImpedimentsAsync(_impediments, cancellationToken).ConfigureAwait(false);
                    Error? failure = documents switch
                    {
                        Ok<(int Pushed, int Refused)>(var counts) => Answered(counts.Pushed),
                        Error error => error,
                    };
                    if (failure is { } failed) return failed;
                }

                var retired = await PushRetirementsAsync(cancellationToken).ConfigureAwait(false);
                Error? retiredFailure = retired switch
                {
                    Ok<int>(var retiredCount) => Answered(retiredCount),
                    Error retiredError => retiredError,
                };
                if (retiredFailure is { } retiredFailed) return retiredFailed;
            }

            return Result.Success(new TaskSyncSummary(
                pushSummary.Pushed + answered,
                pullSummary.Pulled,
                pullSummary.Applied,
                pullSummary.Skipped,
                _time.GetUtcNow()));

            // Null once the count is added, so the answer goes on.
            Error? Answered(int count)
            {
                answered += count;
                return null;
            }
        }
    }

    /// <summary>
    /// The tombstone's payload: the capture as the service wrote it, as far as
    /// this desktop can reconstruct one. The replica is whole-document
    /// last-write-wins, so the tombstone has to carry a whole document, and the
    /// three literals are the service's own — <c>capture</c>, <c>draft</c>,
    /// <c>medium</c>. <c>SourceInboxId</c> says which end acknowledged, which
    /// nothing reads yet and a person looking at the document may.
    /// </summary>
    /// <summary>
    /// Pushes every note this desktop changed and has not pushed yet
    /// (<c>.devbook/arc42/06-runtime-view.md#mobile-note-sync</c>), in batches, and
    /// answers how many the replica took. Each batch is marked pushed once the
    /// replica answered, whatever it took: a note it kept a later copy of is the
    /// phone's newer edit, which the next pull brings here. A flag on the note
    /// rather than a watermark, because a note's stamp may come from the phone's
    /// clock, and a watermark moved by it would skip this desktop's own edits.
    /// </summary>
    private async Task<Result<int>> PushNotesAsync(IInboxNoteReplication notes, CancellationToken cancellationToken)
    {
        var pending = (await notes.ListPendingAsync(cancellationToken).ConfigureAwait(false)).ToList();
        var pushed = 0;

        for (var start = 0; start < pending.Count; start += PushBatchSize)
        {
            var batch = pending.GetRange(start, Math.Min(PushBatchSize, pending.Count - start));

            var response = await _client
                .PushAsync([.. batch.Select(NoteReplicaDocuments.ToChange)], cancellationToken)
                .ConfigureAwait(false);
            Error? failure = response switch
            {
                Ok<PushTasksResponse>(var answer) => await MarkedAsync(answer).ConfigureAwait(false),
                Error error => error,
            };
            if (failure is { } failed) return failed;

            // Null once the batch is counted, logged and marked pushed, so the loop goes on.
            async Task<Error?> MarkedAsync(PushTasksResponse answer)
            {
                pushed += answer.Accepted;

                if (answer.Accepted > 0 && _activity is { } activity)
                {
                    activity.RecordRange(batch.Select(note => activity.Entry(
                        SyncDirection.Sent, SyncItemKind.Note, note.Id.ToString("D"), note.Title)));
                }

                await notes.MarkPushedAsync(batch, cancellationToken).ConfigureAwait(false);
                return null;
            }
        }

        return Result.Success(pushed);
    }

    /// <summary>Whether an acknowledgement is a note's or a meeting's, whose
    /// tombstone is written as a note document so the phone Inbox drops it.</summary>
    private static bool IsNoteAcknowledgement(InboxCaptureAckDto ack) =>
        InboxEnumMap.IsNoteKind(ack.Kind);

    private static TaskPayload AcknowledgementPayload(InboxCaptureAckDto ack) => new(
        ack.Title,
        ContentMd: string.Empty,
        IsNoteAcknowledgement(ack) ? NoteReplicaDocuments.NoteType : CaptureType,
        Status: "draft",
        Priority: "medium",
        Order: 0,
        Area: null,
        ack.CapturedAt,
        SourceInboxId: "desktop",
        RecurrenceSourceId: null,
        DueOn: null,
        RemindAt: null,
        Recurrence: null,
        InMyDayOn: null,
        View: null,
        Effort: null,
        ImportPlanId: null,
        ImportItemId: null,
        AttachmentPath: null,
        Tags: [],
        RepoIds: [],
        DependsOn: [],
        SubItems: [],
        UsageEvents: [],
        ProjectionRefs: []);
}
