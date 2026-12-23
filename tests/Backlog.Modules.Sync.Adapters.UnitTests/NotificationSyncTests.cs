using System.Net;
using System.Text.Json;

using Backlog.Modules.Notifications.Contracts;
using Backlog.Modules.Notifications.Sync;
using Backlog.Modules.Sync.Adapters.Notifications;
using Backlog.Modules.Sync.Contracts;
using Backlog.Modules.Sync.Contracts.DataTransferObjects;
using Backlog.Modules.Sync.Contracts.DataTransferObjects.Notifications;
using Backlog.SharedKernel;
using Backlog.SharedKernel.Changes;
using Backlog.SharedKernel.Mcp;

using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.Sync.Adapters.UnitTests;

/// <summary>
/// The owner desktop's notification loop and exchange against a scripted sync service: the
/// three gates and the two-minute schedule, staying idle when nothing is open, and the owner's
/// second account check (<c>reply.foreign_owner</c>). The race and the other rejections run end
/// to end against a real service in <c>NotificationExchangeTests</c>.
/// </summary>
public sealed class NotificationSyncTests
{
    private static readonly DateTimeOffset Noon = new(2026, 10, 22, 12, 0, 0, TimeSpan.Zero);

    private static readonly Guid Instance = Guid.Parse("7f3a0000-0000-0000-0000-0000000000aa");

    private static readonly DeviceCredential Paired = new(
        Guid.Parse("11111111-1111-1111-1111-111111111111"),
        Guid.Parse("22222222-2222-2222-2222-222222222222"),
        "Workshop PC",
        "a-registration-credential");

    private static readonly Guid Phone = Guid.Parse("33333333-3333-3333-3333-333333333333");

    private static readonly Guid Tablet = Guid.Parse("44444444-4444-4444-4444-444444444444");

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    // --- The loop --------------------------------------------------------------------

    [Fact]
    public void The_loop_polls_every_two_minutes()
    {
        Assert.Equal(TimeSpan.FromMinutes(2), NotificationSyncWorker.CyclePeriod);
        Assert.NotEqual(TaskSyncWorker.FirstCycleDelay, NotificationSyncWorker.FirstCycleDelay);
        Assert.NotEqual(Backlog.Modules.Sync.Adapters.Annotations.AnnotationSyncWorker.FirstCycleDelay, NotificationSyncWorker.FirstCycleDelay);
    }

    [Theory]
    [InlineData(false, true, true)]
    [InlineData(true, false, true)]
    [InlineData(true, true, false)]
    public void No_cycle_runs_while_a_gate_is_closed(bool syncOn, bool notificationsOn, bool paired)
    {
        using var fixture = Fixture.Create(syncOn, notificationsOn, paired);
        fixture.Replication.Open.Add(Question(Guid.CreateVersion7()));

        fixture.Clock.Advance(TimeSpan.FromMinutes(30));

        Assert.Equal(0, fixture.SessionsResolved);
        Assert.Empty(fixture.Handler.Requests);
    }

    /// <summary>A sync asked for inside a gesture is nobody's gesture: its cycle runs
    /// with no change set, so what it writes is not filed under the person's (local
    /// ADR 0086 §7).</summary>
    [Fact]
    public async Task A_request_made_inside_a_change_set_runs_its_cycle_with_none()
    {
        using var fixture = Fixture.Create(syncOn: true, notificationsOn: true, paired: true);

        Task dispatched;
        using (ChangeContext.Enter(ChangeSet.Start(ChangeActor.Person, "A gesture")))
        {
            dispatched = fixture.Worker.RequestSyncAsync();
        }

        await dispatched.WaitAsync(Fixture.Patience, Cancellation);

        Assert.Equal(1, fixture.SessionsResolved);
        Assert.Null(fixture.ChangeSetDuringCycle);
    }

    /// <summary>A pairing saved inside a gesture starts the loop's timer on that call;
    /// the timer must not take the gesture's execution context, or every cycle after
    /// would run in its change set for the app's life.</summary>
    [Fact]
    public void A_timer_started_inside_a_change_set_does_not_take_its_execution_context()
    {
        using var fixture = Fixture.Create(syncOn: true, notificationsOn: true, paired: false);
        var before = fixture.TimersCreated.Count;

        using (ChangeContext.Enter(ChangeSet.Start(ChangeActor.Person, "Pairing")))
        {
            fixture.Credentials.Save(Paired);
        }

        var created = fixture.TimersCreated.Skip(before).ToList();
        Assert.NotEmpty(created);
        Assert.All(created, suppressed => Assert.True(suppressed, "A timer created inside a change set took its execution context."));
    }

    [Fact]
    public async Task Switching_notifications_on_starts_the_loop_and_it_runs_again_two_minutes_later()
    {
        using var fixture = Fixture.Create(syncOn: true, notificationsOn: false, paired: true);

        var first = fixture.NextCycle();
        fixture.Features.Set(NotificationsFeatures.Notifications, true);
        fixture.Clock.Advance(NotificationSyncWorker.FirstCycleDelay);
        await first.WaitAsync(Fixture.Patience, Cancellation);

        Assert.Equal(1, fixture.SessionsResolved);
        Assert.Null(fixture.Worker.LastError);

        var second = fixture.NextCycle();
        fixture.Clock.Advance(NotificationSyncWorker.CyclePeriod);
        await second.WaitAsync(Fixture.Patience, Cancellation);

        Assert.Equal(2, fixture.SessionsResolved);
    }

    /// <summary>
    /// The realtime nudge's fallback (local ADR 0039 §4): opening the socket runs a full cycle
    /// at once; while it is open the two-minute tick leaves the replies to it and lists nothing;
    /// once it closes the tick polls the replies again.
    /// </summary>
    [Fact]
    public async Task While_the_nudge_socket_is_open_the_tick_leaves_the_replies_to_it_and_polls_again_once_it_closes()
    {
        using var fixture = Fixture.Create(syncOn: true, notificationsOn: true, paired: true);
        fixture.Replication.Open.Add(Question(Guid.CreateVersion7()));

        var opened = fixture.NextCycle();
        fixture.Worker.SetNudgeOpen(true);
        await opened.WaitAsync(Fixture.Patience, Cancellation);

        Assert.True(fixture.Worker.IsNudgeOpen);
        Assert.Equal(1, fixture.ReplyListings);

        var tick = fixture.NextCycle();
        fixture.Clock.Advance(NotificationSyncWorker.FirstCycleDelay);
        await tick.WaitAsync(Fixture.Patience, Cancellation);

        Assert.False(fixture.Worker.LastSummary!.PolledReplies);
        Assert.Equal(1, fixture.ReplyListings);

        fixture.Worker.SetNudgeOpen(false);
        var fallback = fixture.NextCycle();
        fixture.Clock.Advance(NotificationSyncWorker.CyclePeriod);
        await fallback.WaitAsync(Fixture.Patience, Cancellation);

        Assert.True(fixture.Worker.LastSummary!.PolledReplies);
        Assert.Equal(2, fixture.ReplyListings);
    }

    /// <summary>A nudge that lands while a cycle is in flight is not dropped: that cycle may have
    /// listed the replies before the reply arrived, so one more full cycle runs after it.</summary>
    [Fact]
    public async Task A_nudge_during_a_cycle_runs_one_more_full_cycle_after_it()
    {
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var fixture = Fixture.Create(syncOn: true, notificationsOn: true, paired: true, before: () =>
        {
            held.TrySetResult();
            return release.Task;
        });
        fixture.Replication.Open.Add(Question(Guid.CreateVersion7()));

        fixture.Clock.Advance(NotificationSyncWorker.FirstCycleDelay);
        await held.Task.WaitAsync(Fixture.Patience, Cancellation);

        fixture.Worker.RequestSync();
        await Task.Delay(TimeSpan.FromMilliseconds(50), Cancellation);
        Assert.Equal(1, fixture.SessionsResolved);

        release.SetResult();

        var deadline = DateTime.UtcNow + Fixture.Patience;
        while (fixture.SessionsResolved < 2 || fixture.Worker.IsSyncing)
        {
            Assert.True(DateTime.UtcNow < deadline, "The owed cycle never ran.");
            await Task.Delay(10, Cancellation);
        }

        Assert.Equal(2, fixture.SessionsResolved);
    }

    /// <summary>A nudge runs a full cycle — the replies listed — even while the socket is open.</summary>
    [Fact]
    public async Task A_nudge_runs_a_full_cycle_while_the_socket_is_open()
    {
        using var fixture = Fixture.Create(syncOn: true, notificationsOn: true, paired: true);
        fixture.Replication.Open.Add(Question(Guid.CreateVersion7()));

        var opened = fixture.NextCycle();
        fixture.Worker.SetNudgeOpen(true);
        await opened.WaitAsync(Fixture.Patience, Cancellation);

        var nudged = fixture.NextCycle();
        fixture.Worker.RequestSync();
        await nudged.WaitAsync(Fixture.Patience, Cancellation);

        Assert.True(fixture.Worker.LastSummary!.PolledReplies);
        Assert.Equal(2, fixture.ReplyListings);
    }

    /// <summary>Idle otherwise: no open question and nothing new means not one request.</summary>
    [Fact]
    public async Task A_cycle_with_nothing_open_sends_no_request()
    {
        using var fixture = Fixture.Create(syncOn: true, notificationsOn: true, paired: true);

        var first = fixture.NextCycle();
        fixture.Clock.Advance(NotificationSyncWorker.FirstCycleDelay);
        await first.WaitAsync(Fixture.Patience, Cancellation);

        Assert.NotNull(fixture.Worker.LastSummary);
        Assert.False(fixture.Worker.LastSummary.PolledReplies);
        Assert.Empty(fixture.Handler.Requests);
    }

    /// <summary>An open alert is pushed once, and while it is open the replies are listed, since
    /// a viewer's acknowledgement of it is a reply (local ADR 0039 §2).</summary>
    [Fact]
    public async Task An_open_alert_is_pushed_once_and_the_replies_are_listed_for_its_acknowledgement()
    {
        using var fixture = Fixture.Create(syncOn: true, notificationsOn: true, paired: true);
        fixture.Replication.Open.Add(Alert(Guid.CreateVersion7()));

        var first = await fixture.Session().SyncAsync(Cancellation);
        var second = await fixture.Session().SyncAsync(Cancellation);

        var summary = Assert.IsType<Ok<NotificationSyncSummary>>(first.Value).Value;
        Assert.Equal(1, summary.Pushed);
        Assert.True(summary.PolledReplies);
        Assert.Equal(0, Assert.IsType<Ok<NotificationSyncSummary>>(second.Value).Value.Pushed);
        Assert.Single(fixture.Handler.Requests, request => request.Method == HttpMethod.Post);
        Assert.Equal(2, fixture.ReplyListings);
    }

    /// <summary><c>requirements.md</c> — "A viewer acknowledges an alert through its owner",
    /// scenario "Dismissing an alert on the phone": with only an alert open, the owner lists the
    /// phone's acknowledgement, hands it to its gate and pushes the alert again.</summary>
    [Fact]
    public async Task An_acknowledgement_from_the_phone_is_taken_while_only_an_alert_is_open()
    {
        var alert = Alert(Guid.CreateVersion7());
        var acknowledgement = AcknowledgementFrom(Phone, alert, 1);

        using var fixture = Fixture.Create(syncOn: true, notificationsOn: true, paired: true, replies: [acknowledgement]);
        fixture.Replication.Open.Add(alert);

        var synced = await fixture.Session(devices: new StandingDevices { [Phone] = DeviceStanding.Paired }).SyncAsync(Cancellation);

        var summary = Assert.IsType<Ok<NotificationSyncSummary>>(synced.Value).Value;
        Assert.True(summary.PolledReplies);
        Assert.Equal(1, summary.Accepted);
        var taken = Assert.Single(fixture.Replies.Acknowledged);
        Assert.Equal((acknowledgement.Reply.Id, Phone), (taken.Id, taken.FromDeviceId));
        Assert.Empty(fixture.Replies.Accepted);
        Assert.Contains(fixture.Handler.Requests, request =>
            request.Method == HttpMethod.Delete && request.Path == SyncRoutes.NotificationReplyFor(acknowledgement.Reply.Id));
    }

    /// <summary>Scenario "The owner is offline": the acknowledgement waits at the sync service
    /// while the owner is not running, and the owner's first exchange on waking takes it.</summary>
    [Fact]
    public async Task The_owner_is_offline_and_takes_the_acknowledgement_when_it_wakes()
    {
        var alert = Alert(Guid.CreateVersion7());
        var acknowledgement = AcknowledgementFrom(Phone, alert, 1);

        // The loop stays off, so the clock moves no cycle of its own: the owner is asleep.
        using var fixture = Fixture.Create(syncOn: true, notificationsOn: false, paired: true, listings: [[], [acknowledgement]]);
        fixture.Replication.Open.Add(alert);
        await fixture.Session().SyncAsync(Cancellation);

        fixture.Clock.Advance(TimeSpan.FromHours(8));
        var woke = await fixture.Session(devices: new StandingDevices { [Phone] = DeviceStanding.Paired }).SyncAsync(Cancellation);

        Assert.Equal(1, Assert.IsType<Ok<NotificationSyncSummary>>(woke.Value).Value.Accepted);
        Assert.Equal(acknowledgement.Reply.Id, Assert.Single(fixture.Replies.Acknowledged).Id);
    }

    /// <summary>The cycle that pushes the last question as settled lists the replies once more,
    /// so one that reached the service before the question closed is rejected as closed rather
    /// than left waiting for the backstop expiry.</summary>
    [Fact]
    public async Task The_cycle_that_settles_the_last_question_lists_the_replies_once_more()
    {
        using var fixture = Fixture.Create(syncOn: true, notificationsOn: true, paired: true);
        var question = Question(Guid.CreateVersion7());
        fixture.Replication.Open.Add(question);
        await fixture.Session().SyncAsync(Cancellation);

        fixture.Replication.Open.Clear();
        fixture.Replication.Held[question.Id] = question with { State = NotificationState.Closed, SettledAt = Noon };
        var settling = await fixture.Session().SyncAsync(Cancellation);
        var quiet = await fixture.Session().SyncAsync(Cancellation);

        Assert.True(Assert.IsType<Ok<NotificationSyncSummary>>(settling.Value).Value.PolledReplies);
        Assert.Equal(1, Assert.IsType<Ok<NotificationSyncSummary>>(settling.Value).Value.Pushed);
        Assert.False(Assert.IsType<Ok<NotificationSyncSummary>>(quiet.Value).Value.PolledReplies);
        Assert.Equal(0, Assert.IsType<Ok<NotificationSyncSummary>>(quiet.Value).Value.Pushed);
        Assert.Contains("\"state\":\"closed\"", fixture.PushedBodies.Last(), StringComparison.Ordinal);
    }

    /// <summary>A stamp never goes back: the replica drops a change older than the one it
    /// holds, so a clock that stepped back would otherwise lose the settled state.</summary>
    [Fact]
    public async Task A_push_after_the_clock_stepped_back_is_still_stamped_later_than_the_last()
    {
        using var fixture = Fixture.Create(syncOn: true, notificationsOn: true, paired: true);
        var question = Question(Guid.CreateVersion7());
        fixture.Replication.Open.Add(question);
        await fixture.Session().SyncAsync(Cancellation);
        var first = fixture.State.Current.Tracked[question.Id].PushedAt;

        fixture.Replication.Open.Clear();
        fixture.Replication.Held[question.Id] = question with { State = NotificationState.Closed, SettledAt = Noon };
        await fixture.Session(new SteppedBackClock(Noon.AddHours(-1))).SyncAsync(Cancellation);

        Assert.True(fixture.State.Current.Tracked[question.Id].PushedAt > first);
    }

    /// <summary>The weekly refresh keeps the replica copy of an open notification the ten-minute
    /// presence refresh passes over — one the last push left out.</summary>
    [Fact]
    public async Task An_open_notification_is_pushed_again_a_week_later_to_keep_its_replica_copy()
    {
        // The loop stays off, so advancing the clock runs no cycle of its own beside these.
        using var fixture = Fixture.Create(syncOn: true, notificationsOn: false, paired: true);
        var alert = Alert(Guid.CreateVersion7());
        fixture.Replication.Open.Add(alert);
        fixture.State.Save(NotificationSyncState.Nowhere with
        {
            OwnerId = Paired.OwnerId,
            DeviceId = Paired.DeviceId,
            Tracked = new Dictionary<Guid, TrackedNotification>
            {
                [alert.Id] = new(NotificationStates.Open, Dirty: false, [], PushedAt: Noon, Withheld: true),
            },
        });

        await fixture.Session().SyncAsync(Cancellation);
        fixture.Clock.Advance(TimeSpan.FromDays(6));
        var withinTheWeek = await fixture.Session().SyncAsync(Cancellation);
        fixture.Clock.Advance(TimeSpan.FromDays(2));
        var pastIt = await fixture.Session().SyncAsync(Cancellation);

        Assert.Equal(0, Assert.IsType<Ok<NotificationSyncSummary>>(withinTheWeek.Value).Value.Pushed);
        Assert.Equal(1, Assert.IsType<Ok<NotificationSyncSummary>>(pastIt.Value).Value.Pushed);
    }

    /// <summary>An open notification — a question or an alert — is pushed again every ten
    /// minutes, so a phone reading its stamp can say whether this desktop is running ("delivers
    /// on wake") for an answer and an acknowledgement alike. Every push names the desktop by the
    /// name it paired under.</summary>
    [Fact]
    public async Task An_open_notification_is_pushed_again_ten_minutes_later_to_say_the_desktop_is_running()
    {
        using var fixture = Fixture.Create(syncOn: true, notificationsOn: false, paired: true);
        fixture.Replication.Open.Add(Question(Guid.CreateVersion7()));
        fixture.Replication.Open.Add(Alert(Guid.CreateVersion7()));

        await fixture.Session().SyncAsync(Cancellation);
        fixture.Clock.Advance(NotificationSyncSession.PresenceRefresh - TimeSpan.FromMinutes(1));
        var within = await fixture.Session().SyncAsync(Cancellation);
        fixture.Clock.Advance(TimeSpan.FromMinutes(2));
        var past = await fixture.Session().SyncAsync(Cancellation);

        Assert.Equal(0, Assert.IsType<Ok<NotificationSyncSummary>>(within.Value).Value.Pushed);
        Assert.Equal(2, Assert.IsType<Ok<NotificationSyncSummary>>(past.Value).Value.Pushed);
        Assert.True(NotificationSyncSession.PresenceWindow > NotificationSyncSession.PresenceRefresh + NotificationSyncWorker.CyclePeriod);
        Assert.Contains("\"ownerName\":\"Workshop PC\"", fixture.PushedBodies.Last(), StringComparison.Ordinal);
    }

    /// <summary>A notification that settled here while nothing tracked it — the sync state was
    /// lost, or started over under a new owner — is pushed settled once, so the replica stops
    /// holding it open; the next cycle leaves it alone.</summary>
    [Fact]
    public async Task A_notification_settled_while_untracked_is_pushed_settled_once()
    {
        using var fixture = Fixture.Create(syncOn: true, notificationsOn: true, paired: true);
        var question = Question(Guid.CreateVersion7());
        fixture.Replication.Settle(question with { State = NotificationState.Closed, SettledAt = Noon.AddDays(-1) }, Noon.AddDays(-1));

        var first = await fixture.Session().SyncAsync(Cancellation);
        var second = await fixture.Session().SyncAsync(Cancellation);

        Assert.Equal(1, Assert.IsType<Ok<NotificationSyncSummary>>(first.Value).Value.Pushed);
        Assert.Equal("closed", PushedStateOf(Assert.Single(fixture.PushedBodies), question.Id));
        Assert.Equal(0, Assert.IsType<Ok<NotificationSyncSummary>>(second.Value).Value.Pushed);
        Assert.Single(fixture.PushedBodies);
    }

    /// <summary>One last written longer ago than the replica keeps a settled notification is gone
    /// there already, so it is not pushed.</summary>
    [Fact]
    public async Task A_notification_last_written_before_the_retention_is_not_pushed()
    {
        using var fixture = Fixture.Create(syncOn: true, notificationsOn: true, paired: true);
        var question = Question(Guid.CreateVersion7());
        fixture.Replication.Settle(question with { State = NotificationState.Closed, SettledAt = Noon.AddDays(-31) }, Noon.AddDays(-31));

        var synced = await fixture.Session().SyncAsync(Cancellation);

        Assert.Equal(0, Assert.IsType<Ok<NotificationSyncSummary>>(synced.Value).Value.Pushed);
        Assert.Empty(fixture.Handler.Requests);
    }

    /// <summary>The settled notifications are looked for once per state, not on every tick.</summary>
    [Fact]
    public async Task The_settled_notifications_are_listed_once_per_state()
    {
        using var fixture = Fixture.Create(syncOn: true, notificationsOn: true, paired: true);
        fixture.Replication.Open.Add(Question(Guid.CreateVersion7()));

        await fixture.Session().SyncAsync(Cancellation);
        await fixture.Session().SyncAsync(Cancellation);

        Assert.Equal(1, fixture.Replication.SettledListings);
    }

    /// <summary>A sweep whose push fails is not lost: what it found stays dirty and goes on the
    /// next tick, which does not list again.</summary>
    [Fact]
    public async Task A_swept_notification_whose_push_failed_is_pushed_on_the_next_tick()
    {
        using var fixture = Fixture.Create(syncOn: true, notificationsOn: true, paired: true);
        var question = Question(Guid.CreateVersion7());
        fixture.Replication.Settle(question with { State = NotificationState.Closed, SettledAt = Noon.AddDays(-1) }, Noon.AddDays(-1));
        fixture.FailingPushes = 1;

        var failed = await fixture.Session().SyncAsync(Cancellation);
        Assert.IsType<Failure>(failed.Value, exactMatch: false);
        Assert.True(fixture.State.Current.Tracked[question.Id].Dirty);

        var retried = await fixture.Session().SyncAsync(Cancellation);

        Assert.Equal(1, Assert.IsType<Ok<NotificationSyncSummary>>(retried.Value).Value.Pushed);
        Assert.Equal("closed", PushedStateOf(Assert.Single(fixture.PushedBodies), question.Id));
        Assert.Equal(1, fixture.Replication.SettledListings);
    }

    /// <summary>A state with no owner — new, or unreadable — sweeps on its first pairing.</summary>
    [Fact]
    public async Task A_state_with_no_owner_sweeps_on_its_first_pairing()
    {
        using var fixture = Fixture.Create(syncOn: true, notificationsOn: true, paired: true);
        var question = Question(Guid.CreateVersion7());
        fixture.Replication.Settle(question with { State = NotificationState.Closed, SettledAt = Noon.AddDays(-1) }, Noon.AddDays(-1));
        Assert.Null(fixture.State.Current.OwnerId);

        await fixture.Session().SyncAsync(Cancellation);

        Assert.Equal(1, fixture.Replication.SettledListings);
        Assert.Equal(Paired.OwnerId, fixture.State.Current.OwnerId);
        Assert.True(fixture.State.Current.SettledSwept);
    }

    /// <summary>Paired again under the same owner, the instance keeps its sweep: what it tracks
    /// goes again, and nothing is listed anew.</summary>
    [Fact]
    public async Task Pairing_again_under_the_same_owner_does_not_list_the_settled_again()
    {
        using var fixture = Fixture.Create(syncOn: true, notificationsOn: true, paired: true);
        var question = Question(Guid.CreateVersion7());
        fixture.Replication.Settle(question with { State = NotificationState.Closed, SettledAt = Noon.AddDays(-1) }, Noon.AddDays(-1));
        fixture.State.Save(NotificationSyncState.Nowhere with { OwnerId = Paired.OwnerId, DeviceId = Guid.CreateVersion7(), SettledSwept = true });

        var synced = await fixture.Session().SyncAsync(Cancellation);

        Assert.Equal(0, Assert.IsType<Ok<NotificationSyncSummary>>(synced.Value).Value.Pushed);
        Assert.Equal(0, fixture.Replication.SettledListings);
        Assert.Equal(Paired.DeviceId, fixture.State.Current.DeviceId);
    }

    /// <summary>Paired under another owner, the instance starts over and leaves what settled
    /// before alone: that owner's replica never held it.</summary>
    [Fact]
    public async Task Pairing_under_another_owner_pushes_nothing_that_settled_before()
    {
        using var fixture = Fixture.Create(syncOn: true, notificationsOn: true, paired: true);
        var question = Question(Guid.CreateVersion7());
        fixture.Replication.Settle(question with { State = NotificationState.Closed, SettledAt = Noon.AddDays(-1) }, Noon.AddDays(-1));
        fixture.State.Save(NotificationSyncState.Nowhere with { OwnerId = Guid.CreateVersion7(), DeviceId = Guid.CreateVersion7() });

        var synced = await fixture.Session().SyncAsync(Cancellation);

        Assert.Equal(0, Assert.IsType<Ok<NotificationSyncSummary>>(synced.Value).Value.Pushed);
        Assert.Empty(fixture.Handler.Requests);
        Assert.Equal(Paired.OwnerId, fixture.State.Current.OwnerId);
    }

    /// <summary>Paired again under the same owner, the instance keeps the rejections it
    /// recorded and pushes everything again under its new device.</summary>
    [Fact]
    public async Task Pairing_again_under_the_same_owner_keeps_the_rejections_and_pushes_everything_again()
    {
        using var fixture = Fixture.Create(syncOn: true, notificationsOn: false, paired: true);
        var question = Question(Guid.CreateVersion7());
        fixture.Replication.Open.Add(question);
        var rejection = new NotificationReplyRejection(Guid.CreateVersion7(), Phone, NotificationReplyReasons.Invalid, "reply.invalid", "No.", Noon);
        fixture.State.Save(NotificationSyncState.Nowhere with
        {
            OwnerId = Paired.OwnerId,
            DeviceId = Paired.DeviceId,
            Tracked = new Dictionary<Guid, TrackedNotification>
            {
                [question.Id] = new(NotificationStates.Open, Dirty: false, [rejection], PushedAt: Noon),
            },
        });

        fixture.Credentials.Save(Paired with { DeviceId = Guid.CreateVersion7() });
        var synced = await fixture.Session().SyncAsync(Cancellation);

        Assert.Equal(1, Assert.IsType<Ok<NotificationSyncSummary>>(synced.Value).Value.Pushed);
        Assert.Equal(rejection, Assert.Single(fixture.State.Current.Tracked[question.Id].RejectedReplies));
        Assert.Contains(rejection.ReplyId.ToString(), fixture.PushedBodies.Last(), StringComparison.OrdinalIgnoreCase);
    }

    // --- The owner's second account check --------------------------------------------

    /// <summary>
    /// ADR 0039 §2: the sync service stores a reply only in its poster's own partition, and the
    /// owner checks again. A reply the replica stamped with another account is rejected as
    /// invalid with <c>reply.foreign_owner</c>, never handed to the owner's gate, and deleted.
    /// </summary>
    [Fact]
    public async Task A_reply_stamped_with_another_owner_is_rejected_and_never_reaches_the_gate()
    {
        var question = Question(Guid.CreateVersion7());
        var reply = new NotificationReplyRecord(
            new NotificationReplyPost(Guid.CreateVersion7(), question.Id, Instance, ["yes"], null, Noon),
            OwnerId: Guid.Parse("99999999-9999-9999-9999-999999999999"),
            FromDeviceId: Phone,
            ServerTimestamp: 1);

        using var fixture = Fixture.Create(syncOn: true, notificationsOn: true, paired: true, replies: [reply]);
        fixture.Replication.Open.Add(question);

        var synced = await fixture.Session().SyncAsync(Cancellation);

        Assert.True(synced is Ok<NotificationSyncSummary>, synced is Failure failure ? failure.Error.Message : null);
        var summary = Assert.IsType<Ok<NotificationSyncSummary>>(synced.Value).Value;
        Assert.Equal(1, summary.Rejected);
        Assert.Empty(fixture.Replies.Accepted);

        var rejection = Assert.Single(fixture.State.Current.Tracked[question.Id].RejectedReplies);
        Assert.Equal(reply.Reply.Id, rejection.ReplyId);
        Assert.Equal(NotificationReplyReasons.Invalid, rejection.Reason);
        Assert.Equal("reply.foreign_owner", rejection.Code);

        Assert.Contains(fixture.Handler.Requests, request =>
            request.Method == HttpMethod.Delete && request.Path == SyncRoutes.NotificationReplyFor(reply.Reply.Id));

        // The rejection travels on the notification the next push carries.
        var pushed = fixture.PushedBodies.Last();
        Assert.Contains("reply.foreign_owner", pushed, StringComparison.Ordinal);
    }

    /// <summary>A reply whose delete did not land comes back next time; one that is already
    /// the answer is only deleted, never offered to the gate a second time.</summary>
    [Fact]
    public async Task A_reply_that_is_already_the_answer_is_only_deleted()
    {
        var replyId = Guid.CreateVersion7();
        var question = Question(Guid.CreateVersion7());
        var answered = question with
        {
            State = NotificationState.Answered,
            Answer = new NotificationAnswer(question.Id, question.Source, replyId, Phone, ["yes"], null, Noon),
        };
        var reply = new NotificationReplyRecord(
            new NotificationReplyPost(replyId, question.Id, Instance, ["yes"], null, Noon),
            Paired.OwnerId,
            Phone,
            ServerTimestamp: 1);

        using var fixture = Fixture.Create(syncOn: true, notificationsOn: true, paired: true, replies: [reply]);
        fixture.Replication.Open.Add(Question(Guid.CreateVersion7()));
        fixture.Replication.Held[question.Id] = answered;

        var synced = await fixture.Session().SyncAsync(Cancellation);

        var summary = Assert.IsType<Ok<NotificationSyncSummary>>(synced.Value).Value;
        Assert.Equal(0, summary.Accepted);
        Assert.Equal(0, summary.Rejected);
        Assert.Empty(fixture.Replies.Accepted);
        Assert.Contains(fixture.Handler.Requests, request => request.Method == HttpMethod.Delete);
    }

    [Fact]
    public async Task The_owners_own_reply_is_named_by_its_installation_so_an_owner_only_question_takes_it()
    {
        var question = Question(Guid.CreateVersion7());
        var reply = new NotificationReplyRecord(
            new NotificationReplyPost(Guid.CreateVersion7(), question.Id, Instance, ["yes"], null, Noon),
            Paired.OwnerId,
            FromDeviceId: Paired.DeviceId,
            ServerTimestamp: 1);

        using var fixture = Fixture.Create(syncOn: true, notificationsOn: true, paired: true, replies: [reply]);
        fixture.Replication.Open.Add(question);

        await fixture.Session().SyncAsync(Cancellation);

        Assert.Equal(Instance, Assert.Single(fixture.Replies.Accepted).FromDeviceId);
    }

    // --- Only a paired device answers (ADR 0093 §16) ----------------------------

    /// <summary>
    /// A reply from a device that is not paired now is rejected before the owner's gate takes
    /// it, for every source: the notification is never answered by it, so it stays open, the
    /// rejection travels on its next push, and a paired device's later reply is the answer.
    /// </summary>
    [Theory]
    [InlineData(DeviceStanding.Revoked)]
    [InlineData(DeviceStanding.Unknown)]
    public async Task A_reply_from_a_device_not_paired_now_is_rejected_and_the_question_can_be_answered_again(DeviceStanding standing)
    {
        var question = Question(Guid.CreateVersion7());
        var dropped = ReplyFrom(Phone, question, 1);
        var answer = ReplyFrom(Tablet, question, 2);
        var devices = new StandingDevices { [Phone] = standing, [Tablet] = DeviceStanding.Paired };

        using var fixture = Fixture.Create(syncOn: true, notificationsOn: true, paired: true, listings: [[dropped], [answer]]);
        fixture.Replication.Open.Add(question);

        var first = await fixture.Session(devices: devices).SyncAsync(Cancellation);

        var firstOk = Assert.IsType<Ok<NotificationSyncSummary>>(first.Value).Value;
        Assert.Equal(1, firstOk.Rejected);
        Assert.Empty(fixture.Replies.Accepted);

        var rejection = Assert.Single(fixture.State.Current.Tracked[question.Id].RejectedReplies);
        Assert.Equal(dropped.Reply.Id, rejection.ReplyId);
        Assert.Equal(Phone, rejection.FromDeviceId);
        Assert.Equal("reply.unpaired_device", rejection.Code);
        Assert.Equal(NotificationReplyReasons.Invalid, rejection.Reason);
        Assert.Equal(NotificationStates.Open, PushedStateOf(fixture.PushedBodies.Last(), question.Id));

        var second = await fixture.Session(devices: devices).SyncAsync(Cancellation);

        var secondOk = Assert.IsType<Ok<NotificationSyncSummary>>(second.Value).Value;
        Assert.Equal(1, secondOk.Accepted);
        Assert.Equal(answer.Reply.Id, Assert.Single(fixture.Replies.Accepted).Id);
    }

    /// <summary>The rejection is recorded the way the question relay records a dropped answer:
    /// once, naming the device and its standing, and the notification it answered.</summary>
    [Fact]
    public async Task A_reply_from_a_revoked_device_is_audited_once_as_a_dropped_answer()
    {
        var question = Question(Guid.CreateVersion7());
        var dropped = ReplyFrom(Phone, question, 1);
        var audit = new RecordingAuditLog();

        using var fixture = Fixture.Create(syncOn: true, notificationsOn: true, paired: true, replies: [dropped]);
        fixture.Replication.Open.Add(question);

        await fixture.Session(devices: new StandingDevices { [Phone] = DeviceStanding.Revoked }, audit: audit).SyncAsync(Cancellation);

        var record = Assert.Single(audit.Records);
        Assert.Equal(McpAudit.DroppedAnswer, record.Tool);
        Assert.Equal($"revoked device {Phone:D}", record.Caller);
        Assert.Equal(question.Id.ToString("D"), record.TargetId);
        Assert.Equal(McpCallOutcome.Refused, record.Outcome);
    }

    [Fact]
    public async Task A_reply_from_a_paired_device_is_accepted()
    {
        var question = Question(Guid.CreateVersion7());
        var reply = ReplyFrom(Phone, question, 1);
        var audit = new RecordingAuditLog();

        using var fixture = Fixture.Create(syncOn: true, notificationsOn: true, paired: true, replies: [reply]);
        fixture.Replication.Open.Add(question);

        var synced = await fixture.Session(devices: new StandingDevices { [Phone] = DeviceStanding.Paired }, audit: audit).SyncAsync(Cancellation);

        Assert.Equal(1, Assert.IsType<Ok<NotificationSyncSummary>>(synced.Value).Value.Accepted);
        Assert.Equal(reply.Reply.Id, Assert.Single(fixture.Replies.Accepted).Id);
        Assert.Empty(audit.Records);
    }

    /// <summary>A device's standing is read once a cycle however many of its replies the
    /// cycle takes, so a burst from one phone is one read of the owner's devices.</summary>
    [Fact]
    public async Task Three_replies_from_one_device_read_its_standing_once_a_cycle()
    {
        NotificationSnapshot[] questions = [Question(Guid.CreateVersion7()), Question(Guid.CreateVersion7()), Question(Guid.CreateVersion7())];
        var replies = questions.Select((question, index) => ReplyFrom(Phone, question, index + 1)).ToList();
        var devices = new StandingDevices { [Phone] = DeviceStanding.Paired };

        using var fixture = Fixture.Create(syncOn: true, notificationsOn: true, paired: true, replies: replies);
        fixture.Replication.Open.AddRange(questions);

        var synced = await fixture.Session(devices: devices).SyncAsync(Cancellation);

        var syncedOk = Assert.IsType<Ok<NotificationSyncSummary>>(synced.Value).Value;
        Assert.Equal(3, syncedOk.Accepted);
        Assert.Equal(1, devices.Reads);
    }

    /// <summary>A device whose standing cannot be read is never taken as paired: its reply is
    /// neither accepted nor deleted, so the next cycle reads it again.</summary>
    [Fact]
    public async Task A_reply_whose_device_cannot_be_checked_is_left_for_the_next_cycle()
    {
        var question = Question(Guid.CreateVersion7());
        var reply = ReplyFrom(Phone, question, 1);

        using var fixture = Fixture.Create(syncOn: true, notificationsOn: true, paired: true, replies: [reply]);
        fixture.Replication.Open.Add(question);

        var synced = await fixture.Session(devices: new StandingDevices { Unreadable = true }).SyncAsync(Cancellation);

        Assert.IsType<Failure>(synced.Value);
        Assert.Empty(fixture.Replies.Accepted);
        Assert.Empty(fixture.State.Current.Tracked[question.Id].RejectedReplies);
        Assert.DoesNotContain(fixture.Handler.Requests, request => request.Method == HttpMethod.Delete);
    }

    /// <summary>This desktop is paired by definition: its own reply needs no read of the
    /// owner's devices, so it is answered even while they cannot be read.</summary>
    [Fact]
    public async Task The_owners_own_reply_is_accepted_without_reading_the_owners_devices()
    {
        var question = Question(Guid.CreateVersion7());
        var reply = ReplyFrom(Paired.DeviceId, question, 1);

        using var fixture = Fixture.Create(syncOn: true, notificationsOn: true, paired: true, replies: [reply]);
        fixture.Replication.Open.Add(question);

        var synced = await fixture.Session(devices: new StandingDevices { Unreadable = true }).SyncAsync(Cancellation);

        Assert.IsType<Ok<NotificationSyncSummary>>(synced.Value);
        Assert.Single(fixture.Replies.Accepted);
    }

    private static NotificationReplyRecord ReplyFrom(Guid device, NotificationSnapshot question, long serverTimestamp) =>
        new(
            new NotificationReplyPost(Guid.CreateVersion7(), question.Id, Instance, ["yes"], null, Noon),
            Paired.OwnerId,
            device,
            serverTimestamp);

    private static NotificationReplyRecord AcknowledgementFrom(Guid device, NotificationSnapshot alert, long serverTimestamp) =>
        new(
            new NotificationReplyPost(Guid.CreateVersion7(), alert.Id, Instance, [], null, Noon),
            Paired.OwnerId,
            device,
            serverTimestamp);

    private static string? PushedStateOf(string body, Guid id) =>
        JsonElement.Parse(body).GetProperty("notifications").EnumerateArray()
            .Where(change => change.GetProperty("id").GetGuid() == id)
            .Select(change => change.GetProperty("state").GetString())
            .LastOrDefault();

    // --- The repository a notification is about (local ADR 0039 §6) -----------------

    [Fact]
    public async Task A_push_carries_the_repository_the_owner_worked_out()
    {
        using var fixture = Fixture.Create(syncOn: true, notificationsOn: true, paired: true);
        var aboutBacklog = Question(Guid.CreateVersion7());
        var pairing = Question(Guid.CreateVersion7());
        fixture.Replication.Open.AddRange([aboutBacklog, pairing]);
        var repositories = new ScriptedRepositories(new Dictionary<Guid, string?> { [aboutBacklog.Id] = "Backlog", [pairing.Id] = null });

        var synced = await fixture.Session(repositories: repositories).SyncAsync(Cancellation);

        Assert.IsType<Ok<NotificationSyncSummary>>(synced.Value);
        var pushed = PushedPayloads(fixture.PushedBodies.Single());
        Assert.Equal("Backlog", pushed[aboutBacklog.Id]!.Alias);
        Assert.True(pushed[pairing.Id]!.IsBrain);
    }

    [Fact]
    public async Task A_notification_the_owner_could_not_work_out_is_pushed_with_no_repository()
    {
        using var fixture = Fixture.Create(syncOn: true, notificationsOn: true, paired: true);
        var question = Question(Guid.CreateVersion7());
        fixture.Replication.Open.Add(question);

        var synced = await fixture.Session(repositories: new ScriptedRepositories(new Dictionary<Guid, string?>())).SyncAsync(Cancellation);

        Assert.IsType<Ok<NotificationSyncSummary>>(synced.Value);
        Assert.Null(PushedPayloads(fixture.PushedBodies.Single())[question.Id]);
    }

    [Fact]
    public async Task Without_a_repository_source_the_push_carries_no_repository()
    {
        using var fixture = Fixture.Create(syncOn: true, notificationsOn: true, paired: true);
        var question = Question(Guid.CreateVersion7());
        fixture.Replication.Open.Add(question);

        var synced = await fixture.Session().SyncAsync(Cancellation);

        Assert.IsType<Ok<NotificationSyncSummary>>(synced.Value);
        Assert.Null(PushedPayloads(fixture.PushedBodies.Single())[question.Id]);
    }

    [Fact]
    public async Task A_failing_repository_source_never_fails_the_push()
    {
        using var fixture = Fixture.Create(syncOn: true, notificationsOn: true, paired: true);
        var question = Question(Guid.CreateVersion7());
        fixture.Replication.Open.Add(question);

        var synced = await fixture.Session(repositories: new FailingRepositories()).SyncAsync(Cancellation);

        var summary = Assert.IsType<Ok<NotificationSyncSummary>>(synced.Value).Value;
        Assert.Equal(1, summary.Pushed);
        Assert.Null(PushedPayloads(fixture.PushedBodies.Single())[question.Id]);
    }

    /// <summary>The repository each notification of a push body carries, by id.</summary>
    private static Dictionary<Guid, PublishedRepository?> PushedPayloads(string body) =>
        JsonElement.Parse(body).GetProperty("notifications").EnumerateArray()
            .Select(change => change.GetProperty("notification").Deserialize<NotificationPayload<NotificationSnapshot>>(NotificationPayloads.Options)!)
            .ToDictionary(payload => payload.Notification.Id, payload => payload.Repository);

    private sealed class ScriptedRepositories(IReadOnlyDictionary<Guid, string?> answers) : INotificationRepositorySource
    {
        public Task<IReadOnlyDictionary<Guid, string?>> ResolveAsync(IReadOnlyList<NotificationSnapshot> notifications, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyDictionary<Guid, string?>>(
                notifications.Where(n => answers.ContainsKey(n.Id)).ToDictionary(n => n.Id, n => answers[n.Id]));
    }

    private sealed class FailingRepositories : INotificationRepositorySource
    {
        public Task<IReadOnlyDictionary<Guid, string?>> ResolveAsync(IReadOnlyList<NotificationSnapshot> notifications, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("The session catalog could not be read.");
    }

    // --- Doubles ---------------------------------------------------------------------

    private static NotificationSnapshot Question(Guid id) =>
        new(
            id,
            Instance,
            new NotificationSource("mcp", "ask-17"),
            new NotificationSubject("sessions", "session", "sess-91"),
            NotificationKind.Question,
            NotificationSeverity.Warning,
            "Run the migration against staging?",
            "0042_add_device_kind",
            "3 tables changed",
            new AnswerSpec([new AnswerChoice("yes", "Yes"), new AnswerChoice("no", "No")]),
            DeepLink: null,
            IsPrivate: false,
            CreatedAt: Noon,
            State: NotificationState.Open,
            SettledAt: null,
            CloseReason: null,
            Answer: null);

    private static NotificationSnapshot Alert(Guid id) =>
        Question(id) with { Kind = NotificationKind.Alert, AnswerSpec = null, Subject = null };

    private sealed class FakeReplication : SnapshotReadsDouble
    {
        public List<NotificationSnapshot> Open { get; } = [];

        public Dictionary<Guid, NotificationSnapshot> Held { get; } = [];

        public override Task<IReadOnlyList<NotificationSnapshot>> ListOpenAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<NotificationSnapshot>>([.. Open]);

        public override Task<NotificationSnapshot?> GetAsync(Guid notificationId, CancellationToken cancellationToken = default) =>
            Task.FromResult(Held.TryGetValue(notificationId, out var held) ? held : Open.FirstOrDefault(snapshot => snapshot.Id == notificationId));

        /// <summary>How many times the settled notifications were listed.</summary>
        public int SettledListings { get; private set; }

        /// <summary>When each held notification was last written, the stamp the settled
        /// listing reads, as the store's <c>updated_at</c> is.</summary>
        public Dictionary<Guid, DateTimeOffset> Written { get; } = [];

        /// <summary>Holds <paramref name="settled"/> as last written at <paramref name="writtenAt"/>.</summary>
        public void Settle(NotificationSnapshot settled, DateTimeOffset writtenAt)
        {
            Held[settled.Id] = settled;
            Written[settled.Id] = writtenAt;
        }

        public override Task<IReadOnlyList<Guid>> ListSettledIdsSinceAsync(DateTimeOffset settledSince, CancellationToken cancellationToken = default)
        {
            SettledListings++;
            return Task.FromResult<IReadOnlyList<Guid>>([.. Held.Values
                .Where(held => held.State != NotificationState.Open && Written.TryGetValue(held.Id, out var writtenAt) && writtenAt >= settledSince)
                .Select(held => held.Id)]);
        }
    }

    private sealed class FakeReplies : RepliesDouble
    {
        public List<NotificationReply> Accepted { get; } = [];

        public override Task<Result<NotificationAnswer>> AcceptReplyAsync(NotificationReply reply, CancellationToken cancellationToken = default)
        {
            Accepted.Add(reply);
            return Task.FromResult(Result.Success(new NotificationAnswer(
                reply.NotificationId, new NotificationSource("mcp", "ask-17"), reply.Id, reply.FromDeviceId, reply.ChoiceIds, reply.Text, Noon)));
        }

        public Task<Result> AcknowledgeAsync(Guid notificationId, CancellationToken cancellationToken = default) =>
            Task.FromResult(Result.Success());

        public List<NotificationReply> Acknowledged { get; } = [];

        public override Task<Result> AcknowledgeAsync(NotificationReply acknowledgement, CancellationToken cancellationToken = default)
        {
            Acknowledged.Add(acknowledgement);
            return Task.FromResult(Result.Success());
        }
    }

    private sealed class StandingDevices : IPairedDevices
    {
        private readonly Dictionary<Guid, DeviceStanding> _standing = [];

        /// <summary>Whether the owner's devices cannot be read, as a refused device list.</summary>
        public bool Unreadable { get; init; }

        public DeviceStanding this[Guid device]
        {
            get => _standing.TryGetValue(device, out var standing) ? standing : DeviceStanding.Unknown;
            set => _standing[device] = value;
        }

        /// <summary>How many times a device's standing was asked for.</summary>
        public int Reads { get; private set; }

        public Task<DeviceStanding> StandingOfAsync(Guid deviceId, CancellationToken cancellationToken = default)
        {
            Reads++;

            return Unreadable
                ? Task.FromException<DeviceStanding>(new InvalidOperationException("The owner's devices could not be read: sync.unavailable."))
                : Task.FromResult(this[deviceId]);
        }
    }

    private sealed class RecordingAuditLog : IMcpAuditLog
    {
        public event Action? Changed;

        public List<McpAuditRecord> Records { get; } = [];

        public Task AppendAsync(McpAuditRecord record, CancellationToken cancellationToken = default)
        {
            Records.Add(record);
            Changed?.Invoke();
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<McpAuditRecord>> LatestAsync(int count, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<McpAuditRecord>>([.. Records.Take(count)]);
    }

    private sealed class InMemoryNotificationSyncStateStore : INotificationSyncStateStore
    {
        public NotificationSyncState Current { get; private set; } = NotificationSyncState.Nowhere;

        public string StorePath => "in memory";

        public void Save(NotificationSyncState state) => Current = state;
    }

    private sealed class KeyedFeatures(bool syncOn, bool notificationsOn) : IAppFeatureSettings
    {
        private readonly Dictionary<string, bool> _on = new(StringComparer.Ordinal)
        {
            [SyncFeatures.Sync] = syncOn,
            [NotificationsFeatures.Notifications] = notificationsOn,
        };

        public event Action? Changed;

        public AppFeatureSettings Current { get; } = new();

        public string SettingsPath => "in memory";

        public bool IsEnabled(string key) => _on.TryGetValue(key, out var on) && on;

        public string? SetEnabled(string key, bool enabled)
        {
            Set(key, enabled);
            return null;
        }

        public void Set(string key, bool enabled)
        {
            _on[key] = enabled;
            Changed?.Invoke();
        }
    }

    private sealed class Fixture : IDisposable
    {
        public static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

        private readonly HttpClient _http;
        private readonly FlowRecordingClock _clock;
        private int _sessionsResolved;
        private ChangeSet? _changeSetDuringCycle;

        private Fixture(HttpClient http, StubHttpMessageHandler handler, KeyedFeatures features, InMemoryDeviceCredentialStore credentials, FlowRecordingClock clock)
        {
            _http = http;
            _clock = clock;
            Handler = handler;
            Features = features;
            Credentials = credentials;
            Clock = clock;
            Worker = new NotificationSyncWorker(new SessionProvider(() =>
            {
                Volatile.Write(ref _changeSetDuringCycle, ChangeContext.Current);
                Interlocked.Increment(ref _sessionsResolved);
                return Session();
            }), features, credentials, clock);
        }

        public NotificationSyncWorker Worker { get; }

        public StubHttpMessageHandler Handler { get; }

        public KeyedFeatures Features { get; }

        public InMemoryDeviceCredentialStore Credentials { get; }

        public FakeTimeProvider Clock { get; }

        public FakeReplication Replication { get; } = new();

        public FakeReplies Replies { get; } = new();

        public InMemoryNotificationSyncStateStore State { get; } = new();

        public List<string> PushedBodies { get; } = [];

        /// <summary>How many pushes from now the service answers unavailable.</summary>
        public int FailingPushes { get; set; }

        public int SessionsResolved => Volatile.Read(ref _sessionsResolved);

        /// <summary>The change set current when the last cycle resolved its session.</summary>
        public ChangeSet? ChangeSetDuringCycle => Volatile.Read(ref _changeSetDuringCycle);

        /// <summary>Per timer the worker created, whether the flow was suppressed.</summary>
        public IReadOnlyList<bool> TimersCreated => _clock.Created;

        /// <summary>How many times the replies addressed to this instance were listed.</summary>
        public int ReplyListings => Handler.Requests.Count(request => request.Method == HttpMethod.Get);

        public static Fixture Create(bool syncOn, bool notificationsOn, bool paired, IReadOnlyList<NotificationReplyRecord>? replies = null, Func<Task>? before = null) =>
            Create(syncOn, notificationsOn, paired, replies is null ? [] : [replies], before);

        /// <summary>A service that hands out <paramref name="listings"/> in turn, one per listing
        /// of the replies, and nothing once they run out.</summary>
        public static Fixture Create(bool syncOn, bool notificationsOn, bool paired, IReadOnlyList<IReadOnlyList<NotificationReplyRecord>> listings, Func<Task>? before = null)
        {
            Fixture? fixture = null;
            var listing = 0;

            var handler = new StubHttpMessageHandler((request, _) =>
            {
                if (request.Method == HttpMethod.Post && fixture!.FailingPushes > 0)
                {
                    fixture.FailingPushes--;
                    return StubHttpMessageHandler.Problem(HttpStatusCode.ServiceUnavailable, SyncErrorCodes.ReplicaUnavailable, "Not yet.");
                }

                if (request.Method == HttpMethod.Post)
                {
                    fixture!.PushedBodies.Add(request.Content!.ReadAsStringAsync().GetAwaiter().GetResult());
                    var count = JsonElement.Parse(fixture.PushedBodies[^1]).GetProperty("notifications").GetArrayLength();
                    return StubHttpMessageHandler.Json(HttpStatusCode.OK, $$"""{"accepted":{{count}}}""");
                }

                if (request.Method == HttpMethod.Delete) return new HttpResponseMessage(HttpStatusCode.NoContent);

                // Each listing is handed out once; after that its replies have been deleted.
                var waiting = listing < listings.Count ? listings[listing] : [];
                listing++;
                return StubHttpMessageHandler.Json(
                    HttpStatusCode.OK,
                    JsonSerializer.Serialize(new PullNotificationRepliesResponse(waiting), JsonSerializerOptions.Web));
            }, before);

            var http = new HttpClient(handler) { BaseAddress = new Uri("https://sync.test") };
            var credentials = paired ? new InMemoryDeviceCredentialStore(Paired) : new InMemoryDeviceCredentialStore();

            fixture = new Fixture(http, handler, new KeyedFeatures(syncOn, notificationsOn), credentials, new FlowRecordingClock(Noon));
            return fixture;
        }

        public NotificationSyncSession Session(
            TimeProvider? clock = null,
            INotificationRepositorySource? repositories = null,
            IPairedDevices? devices = null,
            IMcpAuditLog? audit = null) =>
            new(
                new NotificationSyncClient(_http),
                ExchangeDoubles.Replication(Replication, Replies, repositories: repositories),
                State,
                Credentials,
                new StubDeviceIdentity(new(Instance, "WORKSHOP-PC")),
                clock ?? Clock,
                devices: devices,
                audit: audit);

        public Task NextCycle()
        {
            var finished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

            void OnChanged()
            {
                if (Worker.IsSyncing) return;

                Worker.Changed -= OnChanged;
                finished.TrySetResult();
            }

            Worker.Changed += OnChanged;

            return finished.Task;
        }

        public void Dispose()
        {
            Worker.Dispose();
            _http.Dispose();
        }
    }

    /// <summary>A clock that reads earlier than the one the last push was stamped by.</summary>
    private sealed class SteppedBackClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class SessionProvider(Func<NotificationSyncSession?> session) : IServiceProvider
    {
        public object? GetService(Type serviceType) =>
            serviceType == typeof(NotificationSyncSession) ? session() : null;
    }
}
