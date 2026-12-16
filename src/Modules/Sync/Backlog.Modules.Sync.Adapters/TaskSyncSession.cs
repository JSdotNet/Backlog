using Backlog.Modules.Sync.Abstractions;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects.TaskFeed;
using Backlog.Modules.Sync.Abstractions.Services;
using Backlog.SharedKernel.Changes;

namespace Backlog.Modules.Sync.Adapters;

/// <summary>What one exchange did, for a screen to show and a test to assert.
/// <paramref name="Pulled"/> counts what came back and <paramref name="Applied"/>
/// what was written, and the two differ on purpose: a device's own echo and a
/// replayed page both arrive and change nothing, so "pulled 40, applied 0" is a
/// healthy answer. <paramref name="Skipped"/> counts documents this build could not
/// read, left in the replica: never healthy.</summary>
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
/// elsewhere. The halves are public apart as well as together because they fail
/// apart, and a person may want only one of them.
/// </summary>
/// <remarks>Decision: local ADR 0005 §The sync model</remarks>
public sealed class TaskSyncSession
{
    /// <summary>How many changes go in one push. Large enough that a device
    /// returning from a week away sends a handful of requests rather than
    /// hundreds, small enough that a failure loses one batch's worth of progress
    /// rather than the run's.</summary>
    private const int PushBatchSize = 200;

    private readonly TaskSyncClient _client;
    private readonly TaskFeedMerge _merge;
    private readonly ITaskReplication _tasks;
    private readonly ITaskSyncStateStore _state;
    private readonly IDeviceCredentialStore _credentials;
    private readonly TimeProvider _time;
    private readonly SyncActivityLog? _activity;
    private readonly IGitHubSettingsReplication? _github;
    private readonly INoteReplication? _notes;
    private readonly PhoneRequestRetirements? _retirements;

    /// <param name="tasks">Work's answer to the exchange (local ADR 0074 §2): the tasks
    /// changed here and Work's whole documents, each listed empty on a head that keeps none.</param>
    /// <param name="credentials">Whose device this is; see <see cref="ReconcileIdentity"/>.</param>
    /// <param name="notes">The Inbox's answer to the exchange (local ADR 0078): the notes
    /// edited here and the acknowledgements waiting to leave. Null on a head that composes no Inbox half.</param>
    /// <param name="activity">Where each document that leaves is written down by name, or null.</param>
    /// <param name="github">Where the GitHub settings are read from (local ADR 0021), or null.</param>
    /// <param name="retirements">The tombstones of the impediment edits the merge dealt
    /// with, sent by the push, or null on a head that applies none.</param>
    public TaskSyncSession(
        TaskSyncClient client,
        TaskFeedMerge merge,
        ITaskReplication tasks,
        ITaskSyncStateStore state,
        IDeviceCredentialStore credentials,
        TimeProvider time,
        INoteReplication? notes = null,
        SyncActivityLog? activity = null,
        IGitHubSettingsReplication? github = null,
        PhoneRequestRetirements? retirements = null)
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
        _activity = activity;
        _github = github;
        _notes = notes;
        _retirements = retirements;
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
        // start anyway, so each is as done for it as for the previous owner.
        _state.Save(new TaskSyncState(DateTimeOffset.MinValue, null, me.OwnerId, me.DeviceId) { FeedReplays = state.FeedReplays });
    }

    /// <summary>
    /// Sends everything this machine has changed since the watermark, from
    /// <see cref="ITaskReplication.ListChangedSinceAsync"/> so tombstones go too; then the
    /// notes, the inbox's acknowledgements, Work's whole documents and the GitHub settings.
    /// The watermark advances per batch, to the highest <c>UpdatedAt</c> accepted.
    /// </summary>
    /// <remarks>Never to now, which would step over a task saved mid-batch, and never into a stamp
    /// several tasks share, since the selection is strictly greater than the watermark.
    /// Acknowledgements: local ADR 0009 §The acknowledgement</remarks>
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
            var response = await _client.PushAsync(batch, cancellationToken).ConfigureAwait(false);
            Error? failure = response switch
            {
                Ok<PushTasksResponse>(var answer) => Sent(answer),
                Failure { Error: var error } => error,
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
                // the replica answers with a count of zero; listing it would read as
                // this machine overwriting the other's work. A batch it took in part is logged with the
                // shortfall on every line, because the response cannot say which of
                // them stayed behind; the all-or-nothing echo is the case that
                // happens on every cycle, and it is listed nowhere.
                // One RecordRange per batch, so the footer redraws once per request.
                if (answer.Accepted > 0 && _activity is { } activity)
                {
                    activity.RecordRange(batch.Select(task => activity.Entry(
                        SyncDirection.Sent, SyncItemKind.Task, task.Id.ToString("D"), task.Task.Title,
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
                Failure { Error: var error } => error,
            };
            if (failure is { } failed) return failed;
        }

        if (_notes is not null)
        {
            var acknowledgements = (await _notes.ListPendingAcknowledgementsAsync(cancellationToken).ConfigureAwait(false)).ToList();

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
                    .Select(ack => new TaskChange(ack.Id, ack.AcknowledgedAt, ack.AcknowledgedAt, AcknowledgementPayload(ack)))
                    .ToList();

                var response = await _client.PushAsync(tombstones, cancellationToken).ConfigureAwait(false);
                Error? failure = response switch
                {
                    Ok<PushTasksResponse>(var answer) => await AcknowledgedAsync(answer).ConfigureAwait(false),
                    Failure { Error: var error } => error,
                };
                if (failure is { } failed) return failed;

                // Null once the batch is counted, logged and marked sent, so the loop goes on.
                async Task<Error?> AcknowledgedAsync(PushTasksResponse answer)
                {
                    pushed += answer.Accepted;

                    if (_activity is { } activity)
                    {
                        activity.RecordRange(batch.Select(ack => ack.IsNote
                            ? activity.Entry(SyncDirection.Sent, SyncItemKind.Note, ack.Id.ToString("D"), ack.Title, "archived")
                            : activity.Entry(SyncDirection.Sent, SyncItemKind.Capture, ack.Id.ToString("D"), ack.Title, "acknowledged")));
                    }

                    await _notes
                        .AcknowledgementsSentAsync([.. batch.Select(ack => ack.Id)], cancellationToken)
                        .ConfigureAwait(false);
                    return null;
                }
            }
        }

        // Work's documents, the roadmap's two first and the GitHub settings' two after them,
        // in the order the push has always sent them. A head that keeps none of a document
        // lists none, and sends nothing for it.
        foreach (var document in WorkFeedRoutes.Roadmap)
        {
            var documents = await PushWorkDocumentsAsync(document, cancellationToken).ConfigureAwait(false);
            Error? failure = documents switch
            {
                Ok<(int Pushed, int Refused)>(var counts) => Counted(counts),
                Failure { Error: var error } => error,
            };
            if (failure is { } failed) return failed;
        }

        if (_github is not null)
        {
            var documents = await PushGitHubSettingsAsync(_github, cancellationToken).ConfigureAwait(false);
            Error? failure = documents switch
            {
                Ok<(int Pushed, int Refused)>(var counts) => Counted(counts),
                Failure { Error: var error } => error,
            };
            if (failure is { } failed) return failed;
        }

        foreach (var document in WorkFeedRoutes.AfterGitHub)
        {
            var documents = await PushWorkDocumentsAsync(document, cancellationToken).ConfigureAwait(false);
            Error? failure = documents switch
            {
                Ok<(int Pushed, int Refused)>(var counts) => Counted(counts),
                Failure { Error: var error } => error,
            };
            if (failure is { } failed) return failed;
        }

        var retired = await PushRetirementsAsync(cancellationToken).ConfigureAwait(false);
        return retired switch
        {
            Ok<int>(var retiredCount) => Result.Success(new TaskSyncSummary(pushed + retiredCount, 0, 0, 0, _time.GetUtcNow()) { Refused = refused }),
            Failure failure => failure,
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
    /// Sends one of Work's documents — every copy Work lists of it — each when its stamp is
    /// later than its own mark in <see cref="TaskSyncState.DocumentWatermarks"/>
    /// (<see cref="WorkFeedRoutes.MarkOf"/>), one request each. The mark moves past the copy
    /// offered whether the replica took or refused it. A document Work lists nothing for is not sent.
    /// </summary>
    /// <remarks>Decision: local ADR 0018 §3</remarks>
    private async Task<Result<(int Pushed, int Refused)>> PushWorkDocumentsAsync(
        TaskFeedDocument document,
        CancellationToken cancellationToken)
    {
        var held = await _tasks.ListDocumentsAsync(document, cancellationToken).ConfigureAwait(false);

        return await PushWholeDocumentsAsync(
            held,
            change => Task.FromResult<TaskChange?>(change),
            WorkFeedRoutes.ItemKindOf(document),
            cancellationToken,
            change => WorkFeedRoutes.MarkOf(document, change)).ConfigureAwait(false);
    }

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
                Failure { Error: var error } => error,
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
    /// <see cref="PushWorkDocumentsAsync"/> gives for the roadmap's, mark and all. A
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
            Failure failure => failure,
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
    /// Reads the owner's change feed until the service says <c>HasMore</c> is false,
    /// applying each page and saving its cursor as it arrives; an empty or short page
    /// is not the end. A cursor the service retired is forgotten, on disk first, and
    /// the feed read again from the beginning — once, never in a loop.
    /// </summary>
    /// <remarks><see cref="SyncErrorCodes.SyncCursorNotYours"/> is deliberately not recovered from:
    /// .devbook/domain/sync/domain.invariants.md#invariant-a-cursor-carries-its-owner</remarks>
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
                Failure { Error: var error } => StartedOverOr(error),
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
    /// Push, then pull; a push that fails stops the exchange.
    /// </summary>
    /// <remarks>
    /// Pull last because it is what says this device is up to date. Safe because the
    /// replica refuses a stale push, and the pull brings the newer copy back.
    /// Rule: .devbook/domain/sync/domain.invariants.md#invariant-the-later-stamp-wins-and-a-tombstone-wins-a-tie
    /// </remarks>
    public async Task<Result<TaskSyncSummary>> SyncAsync(CancellationToken cancellationToken = default)
    {
        var push = await PushAsync(cancellationToken).ConfigureAwait(false);
        return push switch
        {
            Ok<TaskSyncSummary>(var pushSummary) => await PullAfterAsync(pushSummary).ConfigureAwait(false),
            Failure failure => failure,
        };

        async Task<Result<TaskSyncSummary>> PullAfterAsync(TaskSyncSummary pushSummary)
        {
            var pull = await PullAsync(cancellationToken).ConfigureAwait(false);
            return pull switch
            {
                Ok<TaskSyncSummary>(var pullSummary) => await AnsweredAsync(pushSummary, pullSummary).ConfigureAwait(false),
                Failure failure => failure,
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
                var documents = await PushWorkDocumentsAsync(TaskFeedDocument.Impediment, cancellationToken).ConfigureAwait(false);
                Error? failure = documents switch
                {
                    Ok<(int Pushed, int Refused)>(var counts) => Answered(counts.Pushed),
                    Failure { Error: var error } => error,
                };
                if (failure is { } failed) return failed;

                var retired = await PushRetirementsAsync(cancellationToken).ConfigureAwait(false);
                Error? retiredFailure = retired switch
                {
                    Ok<int>(var retiredCount) => Answered(retiredCount),
                    Failure { Error: var retiredError } => retiredError,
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
    /// Pushes every note this desktop changed and has not pushed yet, in batches, and
    /// answers how many the replica took. Each batch is marked pushed once the replica
    /// answered, whatever it took: a refused note is the phone's newer edit, which the next pull brings.
    /// </summary>
    /// <remarks>Decision: local ADR 0025 §4</remarks>
    private async Task<Result<int>> PushNotesAsync(INoteReplication notes, CancellationToken cancellationToken)
    {
        var pending = (await notes.ListPendingNotesAsync(cancellationToken).ConfigureAwait(false)).ToList();
        var pushed = 0;

        for (var start = 0; start < pending.Count; start += PushBatchSize)
        {
            var batch = pending.GetRange(start, Math.Min(PushBatchSize, pending.Count - start));

            var response = await _client
                .PushAsync(batch, cancellationToken)
                .ConfigureAwait(false);
            Error? failure = response switch
            {
                Ok<PushTasksResponse>(var answer) => await MarkedAsync(answer).ConfigureAwait(false),
                Failure { Error: var error } => error,
            };
            if (failure is { } failed) return failed;

            // Null once the batch is counted, logged and marked pushed, so the loop goes on.
            async Task<Error?> MarkedAsync(PushTasksResponse answer)
            {
                pushed += answer.Accepted;

                if (answer.Accepted > 0 && _activity is { } activity)
                {
                    activity.RecordRange(batch.Select(note => activity.Entry(
                        SyncDirection.Sent, SyncItemKind.Note, note.Id.ToString("D"), note.Task.Title)));
                }

                await notes.NotesPushedAsync(batch, cancellationToken).ConfigureAwait(false);
                return null;
            }
        }

        return Result.Success(pushed);
    }

    /// <summary>The tombstone's payload; a note's or a meeting's acknowledgement is written
    /// as a note document so the phone Inbox drops it, any other as a capture's.</summary>
    private static TaskPayload AcknowledgementPayload(NoteAcknowledgement ack) => new(
        ack.Title,
        ContentMd: string.Empty,
        ack.IsNote ? TaskFeedKinds.Note : TaskFeedKinds.Capture,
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
