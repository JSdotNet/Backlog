using System.Net;
using System.Text.Json;
using Backlog.Modules.Work.Sync;

using Backlog.Modules.Sync.Contracts;
using Backlog.Modules.Sync.Contracts.DataTransferObjects;
using Backlog.Modules.Sync.Contracts.Services;
using Backlog.Modules.Work.Contracts.Goals.DataTransferObjects;
using Backlog.Modules.Work.Contracts.Plans.DataTransferObjects;
using Backlog.Modules.Work.Contracts.Plans.Services;
using Backlog.Modules.Work.Contracts.Tasks.DataTransferObjects;
using Backlog.Modules.Work.Tasks;
using Backlog.Modules.Work.Tasks.Domain;
using Backlog.Modules.Work.Tasks.Services;
using Backlog.SharedKernel.Changes;

using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.Sync.Adapters.UnitTests;

/// <summary>
/// The background loop: when it runs, when it refuses to, and what it does with
/// a cycle that fails.
///
/// <para>Every failure this covers is silent in the product. A loop that never
/// started, a loop that stopped after the first offline cycle, and two cycles
/// overlapping all look exactly like a device that simply has nothing to sync -
/// there is no screen and no log line that tells them apart, so this file is the
/// only place they are told apart at all.</para>
///
/// <para>The worker drives a real <see cref="TaskSyncSession"/> over a scripted
/// wire rather than a stand-in for one. The session is sealed, and its behaviour
/// is half of what these assert - that resetting the watermark really does
/// re-send a tombstone, that a null cursor really does read the feed from the
/// beginning - so a seam between the two would have tested neither.</para>
/// </summary>
public sealed class TaskSyncWorkerTests : CredentialGatedSyncWorkerTests
{
    private protected override IGateFixture CreateUnpaired() => Fixture.Create(featureOn: true, paired: false);

    private protected override IGateFixture CreatePaired() => Fixture.Create(featureOn: true, paired: true);

    private protected override TimeSpan FirstCycleDelay => TaskSyncWorker.FirstCycleDelay;

    private protected override DeviceCredential PairedCredential => Paired;

    private static readonly DateTimeOffset Noon = new(2026, 9, 7, 12, 0, 0, TimeSpan.Zero);

    private static readonly DeviceCredential Paired = new(
        Guid.Parse("11111111-1111-1111-1111-111111111111"),
        Guid.Parse("22222222-2222-2222-2222-222222222222"),
        "Workshop PC",
        "a-registration-credential");

    /// <summary>Progress recorded for <see cref="Paired"/>. A seeded state with no
    /// identity is started over on the first cycle by design, so a test seeding
    /// progress it wants kept has to say whose it is.</summary>
    private static TaskSyncState Mine(DateTimeOffset watermark, string? cursor) =>
        new(watermark, cursor, Paired.OwnerId, Paired.DeviceId);

    // --- The two gates --------------------------------------------------------

    /// <summary>A person who has switched sync off has asked for their tasks
    /// to stay on the machine, and a loop that went on exchanging would be the
    /// one thing the switch exists to stop.</summary>
    [Fact]
    public void No_cycle_runs_while_the_sync_feature_is_off()
    {
        using var fixture = Fixture.Create(featureOn: false, paired: true);

        fixture.Clock.Advance(Fixture.WellPastSeveralCycles);

        Assert.Equal(0, fixture.SessionsResolved);
        Assert.Empty(fixture.Handler.Requests);
    }

    /// <summary>Switching it on starts the loop where it stands, because the
    /// person who has just switched it on is looking at the screen to see whether
    /// it works. Switching it off stops it the same way, without a
    /// restart.</summary>
    [Fact]
    public async Task Switching_the_feature_on_starts_the_loop_and_switching_it_off_stops_it()
    {
        using var fixture = Fixture.Create(featureOn: false, paired: true);

        var first = fixture.NextCycle();
        _ = fixture.Features.SetEnabled(SyncFeatures.Sync, true);
        fixture.Clock.Advance(TaskSyncWorker.FirstCycleDelay);
        await first.WaitAsync(Fixture.Patience, TestContext.Current.CancellationToken);

        Assert.Equal(1, fixture.SessionsResolved);

        _ = fixture.Features.SetEnabled(SyncFeatures.Sync, false);
        fixture.Clock.Advance(Fixture.WellPastSeveralCycles);

        Assert.Equal(1, fixture.SessionsResolved);
    }

    // --- One cycle at a time --------------------------------------------------

    /// <summary>
    /// A cycle slow enough to still be running when the next tick arrives.
    /// <para>
    /// Two exchanges at once would each advance the push watermark from what they
    /// read before the other saved, and the lower of the two would write last -
    /// so the device would skip whatever fell between them, permanently and with
    /// nothing failing to say so.
    /// </para>
    /// </summary>
    [Fact]
    public async Task A_tick_arriving_during_a_cycle_starts_no_second_one()
    {
        using var fixture = Fixture.Create(featureOn: true, paired: true, gated: true);

        var cycle = fixture.NextCycle();
        fixture.Clock.Advance(TaskSyncWorker.FirstCycleDelay);
        await fixture.Gate.Entered.WaitAsync(Fixture.Patience, TestContext.Current.CancellationToken);

        // The second tick lands while the first cycle is still inside the
        // repository read it is being held at.
        fixture.Clock.Advance(TaskSyncWorker.CyclePeriod);

        fixture.Gate.Release();
        await cycle.WaitAsync(Fixture.Patience, TestContext.Current.CancellationToken);

        Assert.Equal(1, fixture.SessionsResolved);
    }

    /// <summary>The same guard from the other side: the button, pressed while the
    /// loop is already exchanging. Pressing it twice is one exchange.</summary>
    [Fact]
    public async Task A_requested_sync_during_a_cycle_starts_no_second_one()
    {
        using var fixture = Fixture.Create(featureOn: true, paired: true, gated: true);

        var cycle = fixture.NextCycle();
        fixture.Clock.Advance(TaskSyncWorker.FirstCycleDelay);
        await fixture.Gate.Entered.WaitAsync(Fixture.Patience, TestContext.Current.CancellationToken);

        // Awaited rather than fired and forgotten, because what is asserted is
        // that this request declined to start anything - and the moment it
        // declined is the moment its dispatch completes. A fire-and-forget press
        // would leave the assertion racing the thread pool.
        await fixture.Worker.RequestSyncAsync().WaitAsync(Fixture.Patience, TestContext.Current.CancellationToken);

        Assert.Equal(1, fixture.SessionsResolved);

        fixture.Gate.Release();
        await cycle.WaitAsync(Fixture.Patience, TestContext.Current.CancellationToken);

        Assert.Equal(1, fixture.SessionsResolved);
    }

    /// <summary>
    /// The button hands the exchange to the thread pool and comes straight back.
    /// <para>
    /// Asserted by pressing it while the cycle it starts is held open: a
    /// <c>RequestSync</c> that awaited the network could not return until the
    /// gate is released, and the gate is not released until after it has
    /// returned. The wait is a bound rather than a measurement - it turns what
    /// would otherwise be a hang into a failure.
    /// </para>
    /// </summary>
    [Fact]
    public async Task Requesting_a_sync_returns_without_waiting_for_the_network()
    {
        using var fixture = Fixture.Create(featureOn: true, paired: true, gated: true);

        var cycle = fixture.NextCycle();

        var pressed = Task.Run(fixture.Worker.RequestSync, TestContext.Current.CancellationToken);
        await pressed.WaitAsync(Fixture.Patience, TestContext.Current.CancellationToken);

        // And it really did start one: the cycle is sitting in the repository
        // read while the press it came from has already returned.
        await fixture.Gate.Entered.WaitAsync(Fixture.Patience, TestContext.Current.CancellationToken);
        Assert.True(fixture.Worker.IsSyncing);

        fixture.Gate.Release();
        await cycle.WaitAsync(Fixture.Patience, TestContext.Current.CancellationToken);

        Assert.False(fixture.Worker.IsSyncing);
    }

    /// <summary>
    /// The busy state is only readable if something re-renders while it is true,
    /// and the press that starts a cycle returns before the cycle has taken the
    /// guard - so the worker says so at both ends. Without the opening one, a
    /// button bound to <c>IsSyncing</c> would never once be drawn busy.
    /// </summary>
    [Fact]
    public async Task A_cycle_says_so_when_it_starts_as_well_as_when_it_ends()
    {
        using var fixture = Fixture.Create(featureOn: true, paired: true, gated: true);

        var wentBusy = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        fixture.Worker.Changed += () =>
        {
            if (fixture.Worker.IsSyncing) wentBusy.TrySetResult();
        };

        var cycle = fixture.NextCycle();
        fixture.Clock.Advance(TaskSyncWorker.FirstCycleDelay);

        await wentBusy.Task.WaitAsync(Fixture.Patience, TestContext.Current.CancellationToken);

        fixture.Gate.Release();
        await cycle.WaitAsync(Fixture.Patience, TestContext.Current.CancellationToken);

        Assert.False(fixture.Worker.IsSyncing);
    }

    // --- Failure is ordinary --------------------------------------------------

    /// <summary>
    /// The offline case, which is the common one: a laptop on a train fails every
    /// cycle for an hour and has to go on trying. A loop that switched itself off
    /// after a failure would be a device that never syncs again until the app is
    /// restarted, with nothing on screen to say why.
    /// </summary>
    [Fact]
    public async Task A_failed_exchange_leaves_the_loop_running()
    {
        using var fixture = Fixture.Create(
            featureOn: true,
            paired: true,
            respond: (_, _) => StubHttpMessageHandler.Problem(
                HttpStatusCode.ServiceUnavailable,
                SyncErrorCodes.ReplicaUnavailable,
                "The replica is not reachable yet."));

        var first = fixture.NextCycle();
        fixture.Clock.Advance(TaskSyncWorker.FirstCycleDelay);
        await first.WaitAsync(Fixture.Patience, TestContext.Current.CancellationToken);

        Assert.Null(fixture.Worker.LastSummary);
        Assert.Contains("not reachable", fixture.Worker.LastError, StringComparison.OrdinalIgnoreCase);

        var second = fixture.NextCycle();
        fixture.Clock.Advance(TaskSyncWorker.CyclePeriod);
        await second.WaitAsync(Fixture.Patience, TestContext.Current.CancellationToken);

        Assert.Equal(2, fixture.SessionsResolved);
    }

    // --- A service newer than the app -----------------------------------------

    /// <summary>
    /// The service has moved past this app. The cycle sends nothing, the person
    /// reads why, and the watermarks stay where they were, so everything waiting
    /// here goes once the app is updated.
    /// </summary>
    [Fact]
    public async Task A_service_newer_than_the_app_is_sent_nothing_and_the_progress_stays()
    {
        using var fixture = Fixture.Create(
            featureOn: true,
            paired: true,
            seed: tasks => tasks.Seed(TaskChanges.Task("Waiting to go", Noon)),
            initialState: Mine(Noon.AddDays(-1), "cursor-0"),
            serviceVersion: "0.2.0");

        var first = fixture.NextCycle();
        fixture.Clock.Advance(TaskSyncWorker.FirstCycleDelay);
        await first.WaitAsync(Fixture.Patience, TestContext.Current.CancellationToken);

        Assert.Equal(SyncCompatibility.UpdateRequiredMessage, fixture.Worker.LastError);
        Assert.All(fixture.Handler.Requests, request => Assert.Equal("/", request.Path));
        Assert.Equal("cursor-0", fixture.State.Current.PullCursor);
        Assert.Equal(Noon.AddDays(-1), fixture.State.Current.PushWatermark);
    }

    // --- A token refused mid-cycle --------------------------------------------

    /// <summary>
    /// The first cycle after the service restarted. Development signs with a key
    /// generated at startup, so the token this device holds is refused although
    /// it has not expired. The handler drops it and the request ends in its 401;
    /// the cycle then runs once more, reaching the token endpoint for a fresh
    /// token, and the person never reads "Sync failed: Unauthorized" for a
    /// failure the device had already recovered from.
    /// </summary>
    [Fact]
    public async Task A_cycle_whose_token_was_refused_runs_once_more_at_once()
    {
        using var fixture = Fixture.Create(
            featureOn: true,
            paired: true,
            authenticated: true,
            respond: (_, index) => index == 0
                ? new HttpResponseMessage(HttpStatusCode.Unauthorized)
                : StubHttpMessageHandler.Json(HttpStatusCode.OK, """{"tasks":[],"since":"cursor-1","hasMore":false}"""));

        var first = fixture.NextCycle();
        fixture.Clock.Advance(TaskSyncWorker.FirstCycleDelay);
        await first.WaitAsync(Fixture.Patience, TestContext.Current.CancellationToken);

        Assert.Null(fixture.Worker.LastError);
        Assert.NotNull(fixture.Worker.LastSummary);
        Assert.Equal(2, fixture.Handler.Requests.Count);
        Assert.Equal(2, fixture.TokenRequests);
    }

    /// <summary>
    /// Inherited ADR 0013, from the worker's side: the one extra cycle is spent
    /// on a token that was dropped, not on a credential the service refuses. A
    /// second refusal is the answer, and it is shown rather than asked again.
    /// </summary>
    [Fact]
    public async Task A_cycle_refused_twice_shows_the_failure_and_runs_no_third_time()
    {
        using var fixture = Fixture.Create(
            featureOn: true,
            paired: true,
            authenticated: true,
            respond: (_, _) => new HttpResponseMessage(HttpStatusCode.Unauthorized));

        var first = fixture.NextCycle();
        fixture.Clock.Advance(TaskSyncWorker.FirstCycleDelay);
        await first.WaitAsync(Fixture.Patience, TestContext.Current.CancellationToken);

        Assert.NotNull(fixture.Worker.LastError);
        Assert.Equal(2, fixture.Handler.Requests.Count);
    }

    /// <summary>A failure no token had a part in - the service is down - is not
    /// run again early. That is what the schedule and the button are for.</summary>
    [Fact]
    public async Task A_failure_with_no_token_refused_is_not_run_again_at_once()
    {
        using var fixture = Fixture.Create(
            featureOn: true,
            paired: true,
            authenticated: true,
            respond: (_, _) => StubHttpMessageHandler.Problem(
                HttpStatusCode.ServiceUnavailable,
                SyncErrorCodes.ReplicaUnavailable,
                "The replica is not reachable yet."));

        var first = fixture.NextCycle();
        fixture.Clock.Advance(TaskSyncWorker.FirstCycleDelay);
        await first.WaitAsync(Fixture.Patience, TestContext.Current.CancellationToken);

        Assert.Contains("not reachable", fixture.Worker.LastError, StringComparison.OrdinalIgnoreCase);
        Assert.Single(fixture.Handler.Requests);
    }

    /// <summary>
    /// An exception is the one thing the session does not answer with a result,
    /// so it is the one thing that could escape a tick - and an exception
    /// escaping a thread pool callback ends the process. The next cycle still has
    /// to happen.
    /// </summary>
    [Fact]
    public async Task An_exception_out_of_the_session_neither_escapes_nor_stops_the_loop()
    {
        using var fixture = Fixture.Create(featureOn: true, paired: true, tasksThrow: true);

        var first = fixture.NextCycle();
        fixture.Clock.Advance(TaskSyncWorker.FirstCycleDelay);
        await first.WaitAsync(Fixture.Patience, TestContext.Current.CancellationToken);

        Assert.Equal(TaskSyncWorker.UnexpectedFailure, fixture.Worker.LastError);

        var second = fixture.NextCycle();
        fixture.Clock.Advance(TaskSyncWorker.CyclePeriod);
        await second.WaitAsync(Fixture.Patience, TestContext.Current.CancellationToken);

        Assert.Equal(2, fixture.SessionsResolved);
    }

    // --- Disposal -------------------------------------------------------------

    /// <summary>
    /// Three things at once, because they are one property: after the host lets
    /// go, nothing this worker owns can start work again. The timer is stopped,
    /// the exchange in flight is asked to stop, and both stores are let go of -
    /// the last being the one that would otherwise keep a disposed worker alive
    /// on a singleton's event and go on ticking through a dead provider.
    /// </summary>
    [Fact]
    public async Task Disposing_stops_the_timer_cancels_the_cycle_and_lets_go_of_both_stores()
    {
        using var fixture = Fixture.Create(featureOn: true, paired: true, gated: true);

        var cycle = fixture.NextCycle();
        fixture.Clock.Advance(TaskSyncWorker.FirstCycleDelay);
        await fixture.Gate.Entered.WaitAsync(Fixture.Patience, TestContext.Current.CancellationToken);

        fixture.Worker.Dispose();

        // The exchange was handed the worker's own lifetime token, so the cycle
        // that was in flight has been asked to stop.
        Assert.True(fixture.Gate.LastToken.IsCancellationRequested);

        fixture.Gate.Release();
        await cycle.WaitAsync(Fixture.Patience, TestContext.Current.CancellationToken);

        var resolvedBefore = fixture.SessionsResolved;

        // The timer is gone.
        fixture.Clock.Advance(Fixture.WellPastSeveralCycles);

        // And neither store can put it back: a disposed worker still subscribed
        // to either of these would build itself a new timer out of them.
        _ = fixture.Features.SetEnabled(SyncFeatures.Sync, false);
        _ = fixture.Features.SetEnabled(SyncFeatures.Sync, true);
        fixture.Credentials.Save(Paired);
        fixture.Clock.Advance(Fixture.WellPastSeveralCycles);

        Assert.Equal(resolvedBefore, fixture.SessionsResolved);
    }

    // --- Reset and rehydrate --------------------------------------------------

    /// <summary>
    /// The replica has to be disposable: deleted, recreated, and filled again
    /// from a device that still holds the data. Resetting the push watermark is
    /// what fills it, and the tombstone is the half that would quietly be missed
    /// - a deletion that never travels leaves the other device holding a task
    /// nobody can see here.
    /// <para>
    /// Safe to do at any time because the replica upserts whole documents under
    /// last-write-wins, so every document that goes a second time lands in the
    /// state it is already in.
    /// </para>
    /// </summary>
    [Fact]
    public async Task Resetting_the_push_watermark_republishes_every_task_including_tombstones()
    {
        var deleted = Guid.NewGuid();

        using var fixture = Fixture.Create(
            featureOn: true,
            paired: true,
            seed: tasks =>
            {
                tasks.Seed(TaskChanges.Task("Still here", Noon));
                tasks.Seed(TaskChanges.Task("Also still here", Noon.AddMinutes(1)));
                tasks.Seed(TaskChanges.Task("Deleted here", Noon.AddMinutes(2), id: deleted, deletedAt: Noon.AddMinutes(2)));
            },
            // Everything on this machine has already been accepted, so an
            // ordinary cycle has nothing at all to send.
            initialState: Mine(Noon.AddHours(1), "cursor-1"));

        var caughtUp = fixture.NextCycle();
        fixture.Clock.Advance(TaskSyncWorker.FirstCycleDelay);
        await caughtUp.WaitAsync(Fixture.Patience, TestContext.Current.CancellationToken);

        Assert.Equal(0, fixture.Worker.LastSummary?.Pushed);
        Assert.Empty(fixture.PushedBodies);

        var republished = fixture.NextCycle();
        fixture.Worker.RepublishEverything();
        await republished.WaitAsync(Fixture.Patience, TestContext.Current.CancellationToken);

        Assert.Equal(3, fixture.Worker.LastSummary?.Pushed);

        var sent = Pushed(Assert.Single(fixture.PushedBodies));

        Assert.Equal(3, sent.Count);
        Assert.Equal(Noon.AddMinutes(2), sent.Single(change => change.Id == deleted).DeletedAt);
    }

    // --- A write on this machine ------------------------------------------------

    /// <summary>
    /// A local write runs a cycle after the settle delay rather than on the next
    /// tick. Five minutes is the window in which two machines can edit one task
    /// without either knowing; a push a few seconds after the edit is what closes
    /// it. Asserted against the tick as well: the cycle must come from the write,
    /// not from a schedule that happened to be due.
    /// </summary>
    [Fact]
    public async Task A_local_write_runs_a_cycle_after_the_settle_delay_and_not_on_the_tick()
    {
        using var fixture = Fixture.Create(featureOn: true, paired: true);

        var first = fixture.NextCycle();
        fixture.Clock.Advance(TaskSyncWorker.FirstCycleDelay);
        await first.WaitAsync(Fixture.Patience, TestContext.Current.CancellationToken);
        Assert.Empty(fixture.PushedBodies);

        fixture.Tasks.Seed(TaskChanges.Task("Just typed", Noon.AddMinutes(1)));
        fixture.Changes.Forward();

        // Not yet: the delay has not elapsed, and the tick is minutes away.
        fixture.Clock.Advance(TaskSyncWorker.ChangeSettleDelay - TimeSpan.FromMilliseconds(1));
        Assert.Empty(fixture.PushedBodies);

        var settled = fixture.NextCycle();
        fixture.Clock.Advance(TimeSpan.FromMilliseconds(1));
        await settled.WaitAsync(Fixture.Patience, TestContext.Current.CancellationToken);

        Assert.Equal("Just typed", Assert.Single(Pushed(Assert.Single(fixture.PushedBodies))).Task.Title);
        Assert.True(fixture.Clock.GetUtcNow() < Noon + TaskSyncWorker.FirstCycleDelay + TaskSyncWorker.CyclePeriod);
    }

    /// <summary>A burst of writes is one cycle, after the last of them. Somebody
    /// typing saves on a debounce of its own, and a cycle per save would be the
    /// radio on for the whole of the typing.</summary>
    [Fact]
    public async Task Writes_arriving_together_run_one_cycle_after_the_last()
    {
        using var fixture = Fixture.Create(featureOn: true, paired: true);

        var first = fixture.NextCycle();
        fixture.Clock.Advance(TaskSyncWorker.FirstCycleDelay);
        await first.WaitAsync(Fixture.Patience, TestContext.Current.CancellationToken);

        fixture.Tasks.Seed(TaskChanges.Task("First keystroke", Noon.AddMinutes(1)));
        fixture.Changes.Forward();
        fixture.Clock.Advance(TaskSyncWorker.ChangeSettleDelay / 2);

        fixture.Tasks.Seed(TaskChanges.Task("Second keystroke", Noon.AddMinutes(2)));
        fixture.Changes.Forward();
        fixture.Clock.Advance(TaskSyncWorker.ChangeSettleDelay / 2);

        // The first write's delay has elapsed, but the second pushed it back.
        Assert.Empty(fixture.PushedBodies);

        var settled = fixture.NextCycle();
        fixture.Clock.Advance(TaskSyncWorker.ChangeSettleDelay / 2);
        await settled.WaitAsync(Fixture.Patience, TestContext.Current.CancellationToken);

        Assert.Equal(2, Pushed(Assert.Single(fixture.PushedBodies)).Count);
    }

    /// <summary>A write on a device that is not replicating - feature off, or no
    /// credential - arms nothing. The cycle it would start declines to run, and
    /// a timer for that is noise.</summary>
    [Fact]
    public void A_local_write_on_an_unpaired_device_arms_nothing()
    {
        using var fixture = Fixture.Create(featureOn: true, paired: false);

        fixture.Tasks.Seed(TaskChanges.Task("Kept here", Noon));
        fixture.Changes.Forward();
        fixture.Clock.Advance(Fixture.WellPastSeveralCycles);

        Assert.Empty(fixture.Handler.Requests);
        Assert.Equal(0, fixture.SessionsResolved);
    }

    // --- The roadmap's documents (local ADR 0088 §4) -------------------------------

    /// <summary>A plan saved or a pace set here is pushed after the same settle
    /// delay a task write is, so the window in which two PCs overwrite each
    /// other's plan is seconds rather than the five-minute tick.</summary>
    [Fact]
    public async Task A_roadmap_change_runs_a_cycle_after_the_settle_delay()
    {
        using var fixture = Fixture.Create(featureOn: true, paired: true, roadmap: new RecordingRoadmapReplication());

        var first = fixture.NextCycle();
        fixture.Clock.Advance(TaskSyncWorker.FirstCycleDelay);
        await first.WaitAsync(Fixture.Patience, TestContext.Current.CancellationToken);
        Assert.Empty(fixture.PushedBodies);

        fixture.Roadmap!.Held[RoadmapReplicaDocument.Plan] =
            new RoadmapReplicaCopyDto("""{"version":1}""", Noon.AddMinutes(1));
        fixture.Roadmap.RaiseChanged();

        var settled = fixture.NextCycle();
        fixture.Clock.Advance(TaskSyncWorker.ChangeSettleDelay);
        await settled.WaitAsync(Fixture.Patience, TestContext.Current.CancellationToken);

        Assert.Equal("work-plan", Assert.Single(Pushed(Assert.Single(fixture.PushedBodies))).Task.Type);
    }

    /// <summary>ADR 0088 §2: a binding set or an account added here is
    /// pushed after the same settle delay a task write is.</summary>
    [Fact]
    public async Task A_github_settings_change_runs_a_cycle_after_the_settle_delay()
    {
        using var fixture = Fixture.Create(featureOn: true, paired: true, github: new RecordingGitHubSettingsReplication());

        var first = fixture.NextCycle();
        fixture.Clock.Advance(TaskSyncWorker.FirstCycleDelay);
        await first.WaitAsync(Fixture.Patience, TestContext.Current.CancellationToken);
        Assert.Empty(fixture.PushedBodies);

        fixture.GitHub!.Held[GitHubReplicaDocument.Registry] =
            new GitHubReplicaCopyDto("""{"repositories":[]}""", Noon.AddMinutes(1));
        fixture.GitHub.RaiseChanged();

        var settled = fixture.NextCycle();
        fixture.Clock.Advance(TaskSyncWorker.ChangeSettleDelay);
        await settled.WaitAsync(Fixture.Patience, TestContext.Current.CancellationToken);

        Assert.Equal("repository-registry", Assert.Single(Pushed(Assert.Single(fixture.PushedBodies))).Task.Type);
    }

    /// <summary>A goal changed here is pushed after the same settle delay a task write is.</summary>
    [Fact]
    public async Task A_goal_change_runs_a_cycle_after_the_settle_delay()
    {
        using var fixture = Fixture.Create(featureOn: true, paired: true, goals: new RecordingGoalReplication());

        var first = fixture.NextCycle();
        fixture.Clock.Advance(TaskSyncWorker.FirstCycleDelay);
        await first.WaitAsync(Fixture.Patience, TestContext.Current.CancellationToken);
        Assert.Empty(fixture.PushedBodies);

        fixture.Goals!.Hold(new GoalReplicaCopyDto(Guid.NewGuid(), "Customers get paid faster", "{}", Noon.AddMinutes(1)));
        fixture.Goals.RaiseChanged();

        var settled = fixture.NextCycle();
        fixture.Clock.Advance(TaskSyncWorker.ChangeSettleDelay);
        await settled.WaitAsync(Fixture.Patience, TestContext.Current.CancellationToken);

        Assert.Equal("goal", Assert.Single(Pushed(Assert.Single(fixture.PushedBodies))).Task.Type);
    }

    /// <summary>A disposed worker stops listening, so a settings change after the
    /// window closed arms nothing.</summary>
    [Fact]
    public void A_disposed_worker_no_longer_listens_to_github_settings_changes()
    {
        var github = new RecordingGitHubSettingsReplication();
        var fixture = Fixture.Create(featureOn: true, paired: true, github: github);

        fixture.Dispose();

        Assert.False(github.HasListeners);
    }

    // --- The My Day preferences (local ADR 0088 §9) -------------------------------

    /// <summary>The switch flipped here is pushed after the same settle delay a task
    /// write is.</summary>
    [Fact]
    public async Task A_my_day_preferences_change_runs_a_cycle_after_the_settle_delay()
    {
        using var fixture = Fixture.Create(
            featureOn: true,
            paired: true,
            initialState: Mine(Noon, "cursor-1").WithFeedReplay(MyDayReplicaDocuments.PreferencesType),
            myDay: new RecordingMyDayPreferencesReplication());

        var first = fixture.NextCycle();
        fixture.Clock.Advance(TaskSyncWorker.FirstCycleDelay);
        await first.WaitAsync(Fixture.Patience, TestContext.Current.CancellationToken);
        Assert.Empty(fixture.PushedBodies);

        fixture.MyDay!.Held = new MyDayPreferencesCopyDto("""{"clearsOvernight":false}""", Noon.AddMinutes(1));
        fixture.MyDay.RaiseChanged();

        var settled = fixture.NextCycle();
        fixture.Clock.Advance(TaskSyncWorker.ChangeSettleDelay);
        await settled.WaitAsync(Fixture.Patience, TestContext.Current.CancellationToken);

        Assert.Equal("my-day-preferences", Assert.Single(Pushed(Assert.Single(fixture.PushedBodies))).Task.Type);
    }

    [Fact]
    public void A_disposed_worker_no_longer_listens_to_my_day_preferences_changes()
    {
        var myDay = new RecordingMyDayPreferencesReplication();
        var fixture = Fixture.Create(featureOn: true, paired: true, myDay: myDay);
        Assert.True(myDay.HasListeners);

        fixture.Dispose();

        Assert.False(myDay.HasListeners);
    }

    /// <summary>
    /// ADR 0088 §3: a device upgraded to a build that knows the
    /// preferences reads the feed from the start once, so it takes a document its
    /// cursor had already passed while it skipped the kind. The replay is recorded, so
    /// it happens once.
    /// </summary>
    [Fact]
    public async Task An_upgraded_device_replays_the_feed_once_and_takes_preferences_its_cursor_had_passed()
    {
        var preferences = MyDayReplicaDocuments.ToChange(
            new MyDayPreferencesCopyDto("""{"clearsOvernight":false}""", Noon.AddHours(-1)));
        var page = JsonSerializer.Serialize(new
        {
            tasks = new[] { new { change = preferences, deviceId = Guid.NewGuid(), serverTimestamp = 100L } },
            since = "cursor-2",
            hasMore = false
        });
        var myDay = new RecordingMyDayPreferencesReplication();

        using var fixture = Fixture.Create(
            featureOn: true,
            paired: true,
            initialState: Mine(Noon, "cursor-1"),
            respond: ReplayingFeed(page),
            myDay: myDay);

        var first = fixture.NextCycle();
        fixture.Clock.Advance(TaskSyncWorker.FirstCycleDelay);
        await first.WaitAsync(Fixture.Patience, TestContext.Current.CancellationToken);

        Assert.Equal(Noon.AddHours(-1), Assert.Single(myDay.Offered).UpdatedAt);
        Assert.Equal("cursor-2", fixture.State.Current.PullCursor);
        Assert.True(fixture.State.Current.HasReplayedFeedFor(MyDayReplicaDocuments.PreferencesType));

        // The next cycle resumes from the cursor: nothing is replayed again.
        var second = fixture.NextCycle();
        fixture.Worker.RequestSync();
        await second.WaitAsync(Fixture.Patience, TestContext.Current.CancellationToken);

        Assert.Single(myDay.Offered);
    }

    /// <summary>A device that has replayed already — this build, started again — keeps
    /// its cursor.</summary>
    [Fact]
    public async Task A_device_that_has_replayed_keeps_its_cursor_when_it_starts_again()
    {
        var myDay = new RecordingMyDayPreferencesReplication();
        var page = JsonSerializer.Serialize(new
        {
            tasks = new[]
            {
                new
                {
                    change = MyDayReplicaDocuments.ToChange(new MyDayPreferencesCopyDto("{}", Noon)),
                    deviceId = Guid.NewGuid(),
                    serverTimestamp = 100L
                }
            },
            since = "cursor-2",
            hasMore = false
        });

        using var fixture = Fixture.Create(
            featureOn: true,
            paired: true,
            initialState: Mine(Noon, "cursor-1").WithFeedReplay(MyDayReplicaDocuments.PreferencesType),
            respond: ReplayingFeed(page),
            myDay: myDay);

        var first = fixture.NextCycle();
        fixture.Clock.Advance(TaskSyncWorker.FirstCycleDelay);
        await first.WaitAsync(Fixture.Patience, TestContext.Current.CancellationToken);

        Assert.Empty(myDay.Offered);
        Assert.Equal("cursor-1", fixture.State.Current.PullCursor);
    }

    /// <summary>A head that keeps no preferences has nothing to catch up on, and keeps
    /// its cursor.</summary>
    [Fact]
    public async Task A_head_without_the_preferences_port_does_not_replay_the_feed()
    {
        using var fixture = Fixture.Create(
            featureOn: true,
            paired: true,
            initialState: Mine(Noon, "cursor-1"),
            respond: ReplayingFeed("""{"tasks":[],"since":"cursor-2","hasMore":false}"""));

        var first = fixture.NextCycle();
        fixture.Clock.Advance(TaskSyncWorker.FirstCycleDelay);
        await first.WaitAsync(Fixture.Patience, TestContext.Current.CancellationToken);

        Assert.Equal("cursor-1", fixture.State.Current.PullCursor);
        Assert.False(fixture.State.Current.HasReplayedFeedFor(MyDayReplicaDocuments.PreferencesType));
    }

    // --- Goals and impediments (local ADR 0097 §8) ----------------------------

    /// <summary>
    /// A build from before goals rode the feed skipped a <c>goal</c> document and saved
    /// its cursor past it. Upgraded — with its My Day replay already taken — the device
    /// reads the feed from the start once more, so the goal set on the other desktop
    /// reaches this one (<c>.devbook/domain/work/requirements.goals.md#syncing-goals-and-impediments</c>).
    /// </summary>
    [Fact]
    public async Task An_upgraded_device_replays_the_feed_once_and_takes_goals_its_cursor_had_passed()
    {
        var goal = new GoalReplicaCopyDto(Guid.NewGuid(), "Customers get paid faster", "{}", Noon.AddHours(-1));
        var goals = new RecordingGoalReplication();

        using var fixture = Fixture.Create(
            featureOn: true,
            paired: true,
            initialState: Mine(Noon, "cursor-1").WithFeedReplay(MyDayReplicaDocuments.PreferencesType),
            respond: ReplayingFeed(FeedPage(GoalReplicaDocuments.ToChange(goal))),
            goals: goals);

        var first = fixture.NextCycle();
        fixture.Clock.Advance(TaskSyncWorker.FirstCycleDelay);
        await first.WaitAsync(Fixture.Patience, TestContext.Current.CancellationToken);

        Assert.Equal(goal, Assert.Single(goals.Offered));
        Assert.Equal("cursor-2", fixture.State.Current.PullCursor);
        Assert.True(fixture.State.Current.HasReplayedFeedFor(GoalReplicaDocuments.GoalType));

        // The next cycle resumes from the cursor: nothing is replayed again.
        var second = fixture.NextCycle();
        fixture.Worker.RequestSync();
        await second.WaitAsync(Fixture.Patience, TestContext.Current.CancellationToken);

        Assert.Single(goals.Offered);
    }

    /// <summary>The same catch-up for an impediment, on the goals' terms.</summary>
    [Fact]
    public async Task An_upgraded_device_replays_the_feed_once_and_takes_impediments_its_cursor_had_passed()
    {
        var impediment = new ImpedimentReplicaCopyDto(Guid.NewGuid(), "Bank sample files missing", "{}", Noon.AddHours(-1));
        var impediments = new RecordingImpedimentReplication();

        using var fixture = Fixture.Create(
            featureOn: true,
            paired: true,
            initialState: Mine(Noon, "cursor-1").WithFeedReplay(MyDayReplicaDocuments.PreferencesType),
            respond: ReplayingFeed(FeedPage(ImpedimentReplicaDocuments.ToChange(impediment))),
            impediments: impediments);

        var first = fixture.NextCycle();
        fixture.Clock.Advance(TaskSyncWorker.FirstCycleDelay);
        await first.WaitAsync(Fixture.Patience, TestContext.Current.CancellationToken);

        Assert.Equal(impediment, Assert.Single(impediments.Offered));
        Assert.Equal("cursor-2", fixture.State.Current.PullCursor);
        Assert.True(fixture.State.Current.HasReplayedFeedFor(ImpedimentReplicaDocuments.ImpedimentType));

        var second = fixture.NextCycle();
        fixture.Worker.RequestSync();
        await second.WaitAsync(Fixture.Patience, TestContext.Current.CancellationToken);

        Assert.Single(impediments.Offered);
    }

    /// <summary>A device that learned several kinds at once forgets its cursor once, not
    /// once per kind: every missing replay is recorded in the same save.</summary>
    [Fact]
    public async Task A_device_missing_several_replays_reads_the_feed_again_once_for_all_of_them()
    {
        var goal = new GoalReplicaCopyDto(Guid.NewGuid(), "Customers get paid faster", "{}", Noon.AddHours(-1));
        var impediment = new ImpedimentReplicaCopyDto(Guid.NewGuid(), "Bank sample files missing", "{}", Noon.AddHours(-1));
        var preferences = new MyDayPreferencesCopyDto("""{"clearsOvernight":false}""", Noon.AddHours(-1));
        var myDay = new RecordingMyDayPreferencesReplication();
        var goals = new RecordingGoalReplication();
        var impediments = new RecordingImpedimentReplication();

        using var fixture = Fixture.Create(
            featureOn: true,
            paired: true,
            initialState: Mine(Noon, "cursor-1"),
            respond: ReplayingFeed(FeedPage(
                MyDayReplicaDocuments.ToChange(preferences),
                GoalReplicaDocuments.ToChange(goal),
                ImpedimentReplicaDocuments.ToChange(impediment))),
            myDay: myDay,
            goals: goals,
            impediments: impediments);

        var first = fixture.NextCycle();
        fixture.Clock.Advance(TaskSyncWorker.FirstCycleDelay);
        await first.WaitAsync(Fixture.Patience, TestContext.Current.CancellationToken);

        Assert.Single(fixture.State.Saved, saved => saved.PullCursor is null);
        Assert.Single(myDay.Offered);
        Assert.Single(goals.Offered);
        Assert.Single(impediments.Offered);
        Assert.True(fixture.State.Current.HasReplayedFeedFor(MyDayReplicaDocuments.PreferencesType));
        Assert.True(fixture.State.Current.HasReplayedFeedFor(GoalReplicaDocuments.GoalType));
        Assert.True(fixture.State.Current.HasReplayedFeedFor(ImpedimentReplicaDocuments.ImpedimentType));
        Assert.Equal("cursor-2", fixture.State.Current.PullCursor);

        var second = fixture.NextCycle();
        fixture.Worker.RequestSync();
        await second.WaitAsync(Fixture.Patience, TestContext.Current.CancellationToken);

        // Resumed from its cursor: no second reset, nothing offered again.
        Assert.Single(fixture.State.Saved, saved => saved.PullCursor is null);
        Assert.Single(myDay.Offered);
        Assert.Single(goals.Offered);
        Assert.Single(impediments.Offered);
    }

    /// <summary>A head that keeps no goals and no impediments — the phone, or one without
    /// Progress — has nothing to catch up on and keeps its cursor.</summary>
    [Fact]
    public async Task A_head_without_the_goal_and_impediment_ports_does_not_replay_the_feed_for_them()
    {
        using var fixture = Fixture.Create(
            featureOn: true,
            paired: true,
            initialState: Mine(Noon, "cursor-1").WithFeedReplay(MyDayReplicaDocuments.PreferencesType),
            respond: ReplayingFeed("""{"tasks":[],"since":"cursor-2","hasMore":false}"""),
            myDay: new RecordingMyDayPreferencesReplication());

        var first = fixture.NextCycle();
        fixture.Clock.Advance(TaskSyncWorker.FirstCycleDelay);
        await first.WaitAsync(Fixture.Patience, TestContext.Current.CancellationToken);

        Assert.Equal("cursor-1", fixture.State.Current.PullCursor);
        Assert.False(fixture.State.Current.HasReplayedFeedFor(GoalReplicaDocuments.GoalType));
        Assert.False(fixture.State.Current.HasReplayedFeedFor(ImpedimentReplicaDocuments.ImpedimentType));
    }

    /// <summary>One page of the feed holding <paramref name="changes"/>, from another
    /// device, ending at <c>cursor-2</c>.</summary>
    private static string FeedPage(params TaskChange[] changes) =>
        JsonSerializer.Serialize(new
        {
            tasks = changes.Select((change, index) => new { change, deviceId = Guid.NewGuid(), serverTimestamp = 100L + index }),
            since = "cursor-2",
            hasMore = false
        });

    // --- The iteration settings (local ADR 0088 §10) ---------------------------------

    /// <summary>A length chosen here is pushed after the same settle delay a task write
    /// is.</summary>
    [Fact]
    public async Task An_iteration_settings_change_runs_a_cycle_after_the_settle_delay()
    {
        using var fixture = Fixture.Create(
            featureOn: true,
            paired: true,
            initialState: Mine(Noon, "cursor-1").WithFeedReplay(IterationReplicaDocuments.SettingsType),
            iteration: new RecordingIterationSettingsReplication());

        var first = fixture.NextCycle();
        fixture.Clock.Advance(TaskSyncWorker.FirstCycleDelay);
        await first.WaitAsync(Fixture.Patience, TestContext.Current.CancellationToken);
        Assert.Empty(fixture.PushedBodies);

        fixture.Iteration!.Held = new IterationSettingsCopyDto("""{"length":"two-weeks","twoWeekStart":"2026-10-19"}""", Noon.AddMinutes(1));
        fixture.Iteration.RaiseChanged();

        var settled = fixture.NextCycle();
        fixture.Clock.Advance(TaskSyncWorker.ChangeSettleDelay);
        await settled.WaitAsync(Fixture.Patience, TestContext.Current.CancellationToken);

        Assert.Equal("iteration-settings", Assert.Single(Pushed(Assert.Single(fixture.PushedBodies))).Task.Type);
    }

    [Fact]
    public void A_disposed_worker_no_longer_listens_to_iteration_settings_changes()
    {
        var iteration = new RecordingIterationSettingsReplication();
        var fixture = Fixture.Create(featureOn: true, paired: true, iteration: iteration);
        Assert.True(iteration.HasListeners);

        fixture.Dispose();

        Assert.False(iteration.HasListeners);
    }

    /// <summary>
    /// ADR 0088 §3: a device upgraded to a build that knows the iteration
    /// settings reads the feed from the start once, so it takes a document its cursor had
    /// already passed while it skipped the kind. The replay is recorded, so it happens
    /// once.
    /// </summary>
    [Fact]
    public async Task An_upgraded_device_replays_the_feed_once_and_takes_iteration_settings_its_cursor_had_passed()
    {
        var settings = IterationReplicaDocuments.ToChange(
            new IterationSettingsCopyDto("""{"length":"two-weeks","twoWeekStart":"2026-10-19"}""", Noon.AddHours(-1)));
        var page = JsonSerializer.Serialize(new
        {
            tasks = new[] { new { change = settings, deviceId = Guid.NewGuid(), serverTimestamp = 100L } },
            since = "cursor-2",
            hasMore = false
        });
        var iteration = new RecordingIterationSettingsReplication();

        using var fixture = Fixture.Create(
            featureOn: true,
            paired: true,
            initialState: Mine(Noon, "cursor-1"),
            respond: ReplayingFeed(page),
            iteration: iteration);

        var first = fixture.NextCycle();
        fixture.Clock.Advance(TaskSyncWorker.FirstCycleDelay);
        await first.WaitAsync(Fixture.Patience, TestContext.Current.CancellationToken);

        Assert.Equal(Noon.AddHours(-1), Assert.Single(iteration.Offered).UpdatedAt);
        Assert.Equal("cursor-2", fixture.State.Current.PullCursor);
        Assert.True(fixture.State.Current.HasReplayedFeedFor(IterationReplicaDocuments.SettingsType));

        // The next cycle resumes from the cursor: nothing is replayed again.
        var second = fixture.NextCycle();
        fixture.Worker.RequestSync();
        await second.WaitAsync(Fixture.Patience, TestContext.Current.CancellationToken);

        Assert.Single(iteration.Offered);
    }

    /// <summary>ADR 0088 §3: a device that has replayed for the iteration
    /// settings already — this build, started again — keeps its cursor.</summary>
    [Fact]
    public async Task A_device_that_has_replayed_for_the_iteration_settings_keeps_its_cursor_when_it_starts_again()
    {
        var iteration = new RecordingIterationSettingsReplication();
        var page = JsonSerializer.Serialize(new
        {
            tasks = new[]
            {
                new
                {
                    change = IterationReplicaDocuments.ToChange(new IterationSettingsCopyDto("""{"length":"week"}""", Noon)),
                    deviceId = Guid.NewGuid(),
                    serverTimestamp = 100L
                }
            },
            since = "cursor-2",
            hasMore = false
        });

        using var fixture = Fixture.Create(
            featureOn: true,
            paired: true,
            initialState: Mine(Noon, "cursor-1").WithFeedReplay(IterationReplicaDocuments.SettingsType),
            respond: ReplayingFeed(page),
            iteration: iteration);

        var first = fixture.NextCycle();
        fixture.Clock.Advance(TaskSyncWorker.FirstCycleDelay);
        await first.WaitAsync(Fixture.Patience, TestContext.Current.CancellationToken);

        Assert.Empty(iteration.Offered);
        Assert.Equal("cursor-1", fixture.State.Current.PullCursor);
    }

    /// <summary>A device that replayed for the My Day preferences under an earlier build
    /// still owes the iteration settings their own replay, recorded beside the first.</summary>
    [Fact]
    public async Task A_device_that_replayed_for_my_day_only_replays_once_more_for_the_iteration_settings()
    {
        using var fixture = Fixture.Create(
            featureOn: true,
            paired: true,
            initialState: Mine(Noon, "cursor-1").WithFeedReplay(MyDayReplicaDocuments.PreferencesType),
            respond: ReplayingFeed("""{"tasks":[],"since":"cursor-2","hasMore":false}"""),
            myDay: new RecordingMyDayPreferencesReplication(),
            iteration: new RecordingIterationSettingsReplication());

        var first = fixture.NextCycle();
        fixture.Clock.Advance(TaskSyncWorker.FirstCycleDelay);
        await first.WaitAsync(Fixture.Patience, TestContext.Current.CancellationToken);

        Assert.Equal("cursor-2", fixture.State.Current.PullCursor);
        Assert.True(fixture.State.Current.HasReplayedFeedFor(MyDayReplicaDocuments.PreferencesType));
        Assert.True(fixture.State.Current.HasReplayedFeedFor(IterationReplicaDocuments.SettingsType));
    }

    /// <summary>A head without the iteration settings port has nothing to catch up on for
    /// them, and keeps its cursor.</summary>
    [Fact]
    public async Task A_head_without_the_iteration_settings_port_does_not_replay_for_them()
    {
        using var fixture = Fixture.Create(
            featureOn: true,
            paired: true,
            initialState: Mine(Noon, "cursor-1").WithFeedReplay(MyDayReplicaDocuments.PreferencesType),
            respond: ReplayingFeed("""{"tasks":[],"since":"cursor-2","hasMore":false}"""),
            myDay: new RecordingMyDayPreferencesReplication());

        var first = fixture.NextCycle();
        fixture.Clock.Advance(TaskSyncWorker.FirstCycleDelay);
        await first.WaitAsync(Fixture.Patience, TestContext.Current.CancellationToken);

        Assert.Equal("cursor-1", fixture.State.Current.PullCursor);
        Assert.False(fixture.State.Current.HasReplayedFeedFor(IterationReplicaDocuments.SettingsType));
    }

    /// <summary>A replica whose feed is caught up for a pull that carries a cursor and
    /// answers <paramref name="fromTheStart"/> to one that carries none — the shape the
    /// rehydrate test uses.</summary>
    private static Func<HttpRequestMessage, int, HttpResponseMessage> ReplayingFeed(string fromTheStart) =>
        (request, _) => request.Method == HttpMethod.Post
            ? StubHttpMessageHandler.Json(HttpStatusCode.OK, """{"accepted":0}""")
            : request.RequestUri!.Query.Contains("since=", StringComparison.Ordinal)
                ? StubHttpMessageHandler.Json(HttpStatusCode.OK, """{"tasks":[],"since":"cursor-1","hasMore":false}""")
                : StubHttpMessageHandler.Json(HttpStatusCode.OK, fromTheStart);

    /// <summary>"Republish everything" offers the roadmap's documents again too.</summary>
    [Fact]
    public async Task Republishing_offers_the_roadmap_documents_again()
    {
        var roadmap = new RecordingRoadmapReplication();
        roadmap.Held[RoadmapReplicaDocument.Plan] =
            new RoadmapReplicaCopyDto("""{"version":1}""", Noon);

        using var fixture = Fixture.Create(
            featureOn: true,
            paired: true,
            initialState: Mine(Noon.AddHours(1), "cursor-1").WithDocumentWatermark(RoadmapReplicaDocuments.WrittenPlanType, Noon),
            roadmap: roadmap);

        var caughtUp = fixture.NextCycle();
        fixture.Clock.Advance(TaskSyncWorker.FirstCycleDelay);
        await caughtUp.WaitAsync(Fixture.Patience, TestContext.Current.CancellationToken);
        Assert.Empty(fixture.PushedBodies);

        var republished = fixture.NextCycle();
        fixture.Worker.RepublishEverything();
        await republished.WaitAsync(Fixture.Patience, TestContext.Current.CancellationToken);

        Assert.Equal("work-plan", Assert.Single(Pushed(Assert.Single(fixture.PushedBodies))).Task.Type);
    }

    /// <summary>ADR 0088 §4: the roadmap's first read follows a pull. On a
    /// device that is not replicating there is no pull to wait for, so it returns at
    /// once and runs nothing.</summary>
    [Fact]
    public async Task Catching_up_on_an_unpaired_device_returns_at_once_and_runs_nothing()
    {
        using var fixture = Fixture.Create(featureOn: true, paired: false);

        await fixture.Worker.CatchUpAsync(TimeSpan.FromSeconds(3), TestContext.Current.CancellationToken)
            .WaitAsync(Fixture.Patience, TestContext.Current.CancellationToken);

        Assert.Equal(0, fixture.SessionsResolved);
    }

    /// <summary>A paired device runs its first cycle now rather than after the
    /// start-up delay, and the read waits for it; once it has run, catching up
    /// again costs nothing.</summary>
    [Fact]
    public async Task Catching_up_runs_the_first_cycle_now_and_waits_for_it()
    {
        using var fixture = Fixture.Create(featureOn: true, paired: true);

        await fixture.Worker.CatchUpAsync(TimeSpan.FromSeconds(3), TestContext.Current.CancellationToken)
            .WaitAsync(Fixture.Patience, TestContext.Current.CancellationToken);

        Assert.Equal(1, fixture.SessionsResolved);
        Assert.NotNull(fixture.Worker.LastSummary);

        await fixture.Worker.CatchUpAsync(TimeSpan.FromSeconds(3), TestContext.Current.CancellationToken)
            .WaitAsync(Fixture.Patience, TestContext.Current.CancellationToken);

        Assert.Equal(1, fixture.SessionsResolved);
    }

    /// <summary>A slow cycle does not keep the roadmap blank: the read gives up after
    /// the timeout and draws what the device holds.</summary>
    [Fact]
    public async Task Catching_up_gives_up_after_the_timeout()
    {
        using var fixture = Fixture.Create(featureOn: true, paired: true, gated: true);

        var catchUp = fixture.Worker.CatchUpAsync(TimeSpan.FromSeconds(3), TestContext.Current.CancellationToken);
        await fixture.Gate.Entered.WaitAsync(Fixture.Patience, TestContext.Current.CancellationToken);
        Assert.False(catchUp.IsCompleted);

        var cycle = fixture.NextCycle();
        fixture.Clock.Advance(TimeSpan.FromSeconds(3));
        await catchUp.WaitAsync(Fixture.Patience, TestContext.Current.CancellationToken);

        fixture.Gate.Release();
        await cycle.WaitAsync(Fixture.Patience, TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// The other direction, and the one a restored or emptied machine needs: the
    /// cursor and the replica agree perfectly while this device holds nothing at
    /// all, so nothing short of reading the feed from its beginning brings the
    /// tasks back.
    /// </summary>
    [Fact]
    public async Task Clearing_the_pull_cursor_rehydrates_an_empty_machine_from_the_feed()
    {
        var change = TaskChanges.Change("From the other machine", Noon);

        var page = JsonSerializer.Serialize(new
        {
            tasks = new[] { new { change, deviceId = Guid.NewGuid(), serverTimestamp = 100L } },
            since = "cursor-2",
            hasMore = false
        });

        using var fixture = Fixture.Create(
            featureOn: true,
            paired: true,
            initialState: Mine(Noon.AddHours(1), "cursor-1"),
            // A pull carrying the stored cursor is caught up and gets nothing,
            // which is exactly the hole a rehydrate has to dig this machine out
            // of. Only a pull with no cursor on it replays the feed.
            respond: (request, _) => request.Method == HttpMethod.Post
                ? StubHttpMessageHandler.Json(HttpStatusCode.OK, """{"accepted":0}""")
                : request.RequestUri!.Query.Contains("since=", StringComparison.Ordinal)
                    ? StubHttpMessageHandler.Json(HttpStatusCode.OK, """{"tasks":[],"since":"cursor-1","hasMore":false}""")
                    : StubHttpMessageHandler.Json(HttpStatusCode.OK, page));

        var caughtUp = fixture.NextCycle();
        fixture.Clock.Advance(TaskSyncWorker.FirstCycleDelay);
        await caughtUp.WaitAsync(Fixture.Patience, TestContext.Current.CancellationToken);

        Assert.Empty(fixture.Tasks.Tasks);

        var rehydrated = fixture.NextCycle();
        fixture.Worker.RehydrateFromScratch();
        await rehydrated.WaitAsync(Fixture.Patience, TestContext.Current.CancellationToken);

        Assert.Equal(1, fixture.Worker.LastSummary?.Applied);
        Assert.Equal("From the other machine", fixture.Tasks.Tasks[change.Id].Title);
        Assert.Equal("cursor-2", fixture.State.Current.PullCursor);
    }

    /// <summary>
    /// The same reset, pressed while a cycle is already running - the case that
    /// used to lose it outright.
    /// <para>
    /// A cycle in flight read its watermark before the press and saves an
    /// advanced one when its batch is accepted, so a reset written straight to
    /// the store is overwritten by a cycle that started before it; and the
    /// request that came with the reset is turned away by the overlap guard, so
    /// nothing runs again until the next tick five minutes later. The person
    /// pressed the button, nothing republished, and nothing said so - which is
    /// the shape of failure this whole file exists to catch.
    /// </para>
    /// </summary>
    [Fact]
    public async Task A_republish_asked_for_during_a_cycle_is_still_carried_out()
    {
        using var fixture = Fixture.Create(
            featureOn: true,
            paired: true,
            gated: true,
            seed: tasks =>
            {
                // Already accepted, so an ordinary cycle leaves it alone and only
                // a reset watermark can put it back on the wire.
                tasks.Seed(TaskChanges.Task("Pushed long ago", Noon));
                tasks.Seed(TaskChanges.Task("Changed since", Noon.AddMinutes(1)));
            },
            initialState: Mine(Noon, null));

        // Two, because the reset is carried out by the cycle after the one it
        // interrupts.
        var cycles = fixture.NextCycles(2);

        fixture.Clock.Advance(TaskSyncWorker.FirstCycleDelay);
        await fixture.Gate.Entered.WaitAsync(Fixture.Patience, TestContext.Current.CancellationToken);

        // Pressed while the first cycle is held inside its selection read.
        fixture.Worker.RepublishEverything();

        fixture.Gate.Release();
        await cycles.WaitAsync(Fixture.Patience, TestContext.Current.CancellationToken);

        Assert.Equal(2, fixture.PushedBodies.Count);

        // The interrupted cycle sent only what had changed since its watermark.
        Assert.Equal("Changed since", Assert.Single(Pushed(fixture.PushedBodies[0])).Task.Title);

        // The one the reset caused sent the whole machine, the long-accepted task
        // included.
        Assert.Equal(
            new[] { "Changed since", "Pushed long ago" },
            Pushed(fixture.PushedBodies[1]).Select(change => change.Task.Title).Order().ToArray());
    }

    /// <summary>
    /// The other reset, interrupted the same way. The cleared cursor would in
    /// fact survive - a pull re-reads the state when it saves it - but the cycle
    /// that acts on it would not run until the next tick, so a person would watch
    /// the button do nothing for five minutes.
    /// </summary>
    [Fact]
    public async Task A_rehydrate_asked_for_during_a_cycle_is_still_carried_out()
    {
        var cursors = new List<string?>();

        using var fixture = Fixture.Create(
            featureOn: true,
            paired: true,
            gated: true,
            initialState: Mine(Noon.AddHours(1), "cursor-0"),
            respond: (request, _) =>
            {
                if (request.Method == HttpMethod.Post)
                {
                    return StubHttpMessageHandler.Json(HttpStatusCode.OK, """{"accepted":0}""");
                }

                var query = request.RequestUri!.Query;
                cursors.Add(query.Contains("since=", StringComparison.Ordinal) ? query : null);

                return StubHttpMessageHandler.Json(
                    HttpStatusCode.OK,
                    """{"tasks":[],"since":"cursor-1","hasMore":false}""");
            });

        var cycles = fixture.NextCycles(2);

        fixture.Clock.Advance(TaskSyncWorker.FirstCycleDelay);
        await fixture.Gate.Entered.WaitAsync(Fixture.Patience, TestContext.Current.CancellationToken);

        fixture.Worker.RehydrateFromScratch();

        fixture.Gate.Release();
        await cycles.WaitAsync(Fixture.Patience, TestContext.Current.CancellationToken);

        // Two pulls: the interrupted one carrying the stored cursor, and the one
        // the reset caused carrying none at all.
        Assert.Equal(2, cursors.Count);
        Assert.NotNull(cursors[0]);
        Assert.Null(cursors[1]);
    }

    /// <summary>
    /// The race behind that test's nightly failure (run 49672076138, three pulls for two):
    /// the reset's own dispatch, held up on a busy pool, reaches the guard only after the
    /// cycle that carried the reset out has finished. The cycle it asked for has run by
    /// then, so it starts none of its own.
    /// </summary>
    [Fact]
    public async Task A_request_reaching_the_guard_after_a_later_cycle_answered_it_starts_none()
    {
        var pulls = 0;

        using var fixture = Fixture.Create(
            featureOn: true,
            paired: true,
            gated: true,
            initialState: Mine(Noon.AddHours(1), "cursor-0"),
            respond: (request, _) =>
            {
                if (request.Method == HttpMethod.Post)
                {
                    return StubHttpMessageHandler.Json(HttpStatusCode.OK, """{"accepted":0}""");
                }

                Interlocked.Increment(ref pulls);
                return StubHttpMessageHandler.Json(
                    HttpStatusCode.OK,
                    """{"tasks":[],"since":"cursor-1","hasMore":false}""");
            });

        var cycles = fixture.NextCycles(2);

        fixture.Clock.Advance(TaskSyncWorker.FirstCycleDelay);
        await fixture.Gate.Entered.WaitAsync(Fixture.Patience, TestContext.Current.CancellationToken);

        // The reset's dispatch is held back, as a starved pool holds it.
        Func<Task>? heldBack = null;
        fixture.Worker.Dispatch = work =>
        {
            heldBack = work;
            return Task.CompletedTask;
        };
        fixture.Worker.RehydrateFromScratch();
        fixture.Worker.Dispatch = work => Task.Run(work, TestContext.Current.CancellationToken);

        fixture.Gate.Release();
        await cycles.WaitAsync(Fixture.Patience, TestContext.Current.CancellationToken);
        Assert.Equal(2, Volatile.Read(ref pulls));

        await heldBack!().WaitAsync(Fixture.Patience, TestContext.Current.CancellationToken);

        Assert.Equal(2, Volatile.Read(ref pulls));
    }

    /// <summary>
    /// The reset's own dispatch takes the guard between the interrupted cycle letting go of
    /// it and that cycle's closing raise, so the raise finds the worker busy with the next
    /// cycle. Both cycles still count as finished.
    /// </summary>
    [Fact]
    public async Task A_cycle_that_closes_while_the_next_one_is_running_still_counts_as_finished()
    {
        var pulls = 0;
        using var secondOpened = new ManualResetEventSlim();
        using var firstClosed = new ManualResetEventSlim();

        using var fixture = Fixture.Create(
            featureOn: true,
            paired: true,
            gated: true,
            initialState: Mine(Noon.AddHours(1), "cursor-0"),
            respond: (request, _) =>
            {
                if (request.Method == HttpMethod.Post)
                {
                    return StubHttpMessageHandler.Json(HttpStatusCode.OK, """{"accepted":0}""");
                }

                Interlocked.Increment(ref pulls);
                return StubHttpMessageHandler.Json(
                    HttpStatusCode.OK,
                    """{"tasks":[],"since":"cursor-1","hasMore":false}""");
            });

        Func<Task>? heldBack = null;
        var secondCycle = Task.CompletedTask;
        var raises = 0;
        var raisesPassedOn = 0;
        var busyAtFirstClosing = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        // Handlers run in subscription order, so these two bracket the one NextCycles adds.
        fixture.Worker.Changed += BeforeTheCount;
        var cycles = fixture.NextCycles(2);
        fixture.Worker.Changed += AfterTheCount;

        fixture.Clock.Advance(TaskSyncWorker.FirstCycleDelay);
        await fixture.Gate.Entered.WaitAsync(Fixture.Patience, TestContext.Current.CancellationToken);

        fixture.Worker.Dispatch = work =>
        {
            heldBack = work;
            return Task.CompletedTask;
        };
        fixture.Worker.RehydrateFromScratch();

        // Dropped, so the first cycle's own follow-up request cannot add a third cycle.
        fixture.Worker.Dispatch = _ => Task.CompletedTask;

        fixture.Gate.Release();

        // The race itself, asserted so this cannot pass without it.
        Assert.True(await busyAtFirstClosing.Task.WaitAsync(Fixture.Patience, TestContext.Current.CancellationToken));

        await cycles.WaitAsync(Fixture.Patience, TestContext.Current.CancellationToken);
        await secondCycle.WaitAsync(Fixture.Patience, TestContext.Current.CancellationToken);

        Assert.Equal(2, Volatile.Read(ref pulls));

        void BeforeTheCount()
        {
            switch (Interlocked.Increment(ref raises))
            {
                // The first cycle closing. On the pool, because the stubs complete
                // synchronously and inline the second cycle would be over within this raise.
                case 2:
                    secondCycle = Task.Run(heldBack!, TestContext.Current.CancellationToken);
                    secondOpened.Wait(Fixture.Patience, TestContext.Current.CancellationToken);
                    break;

                // The second cycle opening, held in flight until the count has seen the
                // first one close.
                case 3:
                    secondOpened.Set();
                    firstClosed.Wait(Fixture.Patience, TestContext.Current.CancellationToken);
                    break;
            }
        }

        void AfterTheCount()
        {
            if (Interlocked.Increment(ref raisesPassedOn) != 2) return;

            busyAtFirstClosing.TrySetResult(fixture.Worker.IsSyncing);
            firstClosed.Set();
        }
    }

    /// <summary>
    /// A reset's own dispatch starts the next cycle before the interrupted one has looked for
    /// unmet resets, so both ask for the same reset. It costs one exchange, not two.
    /// </summary>
    [Fact]
    public async Task A_reset_asked_for_twice_by_a_closing_cycle_runs_one_more_exchange()
    {
        var cursors = new List<string?>();
        var heldBack = new List<Func<Task>>();
        using var fixture = CreateWithEmptyFeed(cursors);

        await OvertakeAClosingCycleAsync(fixture, heldBack);

        await heldBack[1]().WaitAsync(Fixture.Patience, TestContext.Current.CancellationToken);

        Assert.Equal(2, cursors.Count);
    }

    /// <summary>
    /// The interrupted cycle's follow-up is stale once the next cycle has run, but a reset asked
    /// for since then is not: it still runs, with the stale follow-up released first.
    /// </summary>
    [Fact]
    public async Task A_reset_asked_for_after_the_next_cycle_runs_despite_a_stale_follow_up()
    {
        var cursors = new List<string?>();
        var heldBack = new List<Func<Task>>();
        using var fixture = CreateWithEmptyFeed(cursors);

        await OvertakeAClosingCycleAsync(fixture, heldBack);

        fixture.Worker.RehydrateFromScratch();
        await heldBack[1]().WaitAsync(Fixture.Patience, TestContext.Current.CancellationToken);
        await heldBack[2]().WaitAsync(Fixture.Patience, TestContext.Current.CancellationToken);

        Assert.Equal(3, cursors.Count);
        Assert.Null(cursors[2]);
    }

    /// <summary>A gated worker over an empty feed. <paramref name="cursors"/> gets one entry per
    /// pull: its query, or null where it carried no cursor.</summary>
    private static Fixture CreateWithEmptyFeed(List<string?> cursors) => Fixture.Create(
        featureOn: true,
        paired: true,
        gated: true,
        initialState: Mine(Noon.AddHours(1), "cursor-0"),
        respond: (request, _) =>
        {
            if (request.Method == HttpMethod.Post)
            {
                return StubHttpMessageHandler.Json(HttpStatusCode.OK, """{"accepted":0}""");
            }

            var query = request.RequestUri!.Query;
            cursors.Add(query.Contains("since=", StringComparison.Ordinal) ? query : null);

            return StubHttpMessageHandler.Json(
                HttpStatusCode.OK,
                """{"tasks":[],"since":"cursor-1","hasMore":false}""");
        });

    /// <summary>
    /// Runs two cycles, the second taking the guard before the first has looked for unmet resets
    /// and carrying the reset out only afterwards. Every dispatch goes to
    /// <paramref name="heldBack"/>: the reset's own, already run, then the first cycle's
    /// follow-up, not yet run.
    /// </summary>
    private static async Task OvertakeAClosingCycleAsync(Fixture fixture, List<Func<Task>> heldBack)
    {
        using var secondOpened = new ManualResetEventSlim();
        using var followUpAsked = new ManualResetEventSlim();
        var overtaking = new TaskCompletionSource<Task>(TaskCreationOptions.RunContinuationsAsynchronously);
        var raises = 0;

        fixture.Worker.Dispatch = work =>
        {
            heldBack.Add(work);
            if (heldBack.Count == 2) followUpAsked.Set();
            return Task.CompletedTask;
        };
        fixture.Worker.Changed += OnChanged;

        fixture.Clock.Advance(TaskSyncWorker.FirstCycleDelay);
        await fixture.Gate.Entered.WaitAsync(Fixture.Patience, TestContext.Current.CancellationToken);

        fixture.Worker.RehydrateFromScratch();
        fixture.Gate.Release();

        var secondCycle = await overtaking.Task.WaitAsync(Fixture.Patience, TestContext.Current.CancellationToken);
        await secondCycle.WaitAsync(Fixture.Patience, TestContext.Current.CancellationToken);
        fixture.Worker.Changed -= OnChanged;

        // The race itself, asserted so a caller cannot pass without it.
        Assert.True(secondOpened.IsSet);
        Assert.Equal(2, heldBack.Count);

        void OnChanged()
        {
            switch (Interlocked.Increment(ref raises))
            {
                // The first cycle closing. On the pool, because the stubs complete
                // synchronously and inline the second cycle would be over within this raise.
                case 2:
                    overtaking.SetResult(Task.Run(heldBack[0], TestContext.Current.CancellationToken));
                    secondOpened.Wait(Fixture.Patience, TestContext.Current.CancellationToken);
                    break;

                // The second cycle opening, held before it consumes the reset.
                case 3:
                    secondOpened.Set();
                    followUpAsked.Wait(Fixture.Patience, TestContext.Current.CancellationToken);
                    break;
            }
        }
    }

    /// <summary>The changes a push actually put on the wire, read back through
    /// the contract rather than matched inside the JSON - a substring check
    /// cannot tell a tombstone from a live task, because the field that carries
    /// one is null on most changes.</summary>
    private static IReadOnlyList<TaskChange> Pushed(string body) =>
        JsonSerializer.Deserialize<PushTasksRequest>(
            body,
            new JsonSerializerOptions(JsonSerializerDefaults.Web))!.Tasks;

    /// <summary>
    /// A worker with a real session behind it, a fake clock in front of it and a
    /// scripted service at the end of it.
    /// <para>
    /// The service provider is hand-rolled rather than a real container because
    /// what the worker does with it is itself under test: it must ask for a
    /// session once per cycle and never hold one, and counting the asks is how
    /// "one cycle ran, not two" is written at all.
    /// </para>
    /// </summary>
    private sealed class Fixture : IGateFixture
    {
        /// <summary>How long a test waits for work it has already caused before
        /// calling it a hang. Generous, because it is a bound and not a
        /// measurement: nothing here passes or fails by being quick.</summary>
        public static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

        /// <summary>Far enough past the schedule that a running loop would
        /// certainly have ticked. Only ever used where the assertion is that
        /// nothing happened.</summary>
        public static readonly TimeSpan WellPastSeveralCycles = TimeSpan.FromMinutes(30);

        private readonly HttpClient _http;
        private readonly ITaskRepository _repository;
        private readonly TokenPipeline? _tokens;
        private readonly FlowRecordingClock _clock;
        private int _sessionsResolved;
        private ChangeSet? _changeSetDuringCycle;

        private Fixture(
            HttpClient http,
            StubHttpMessageHandler handler,
            ITaskRepository repository,
            InMemoryTaskStore tasks,
            InMemoryTaskSyncStateStore state,
            StubFeatureSettings features,
            InMemoryDeviceCredentialStore credentials,
            FlowRecordingClock clock,
            RepositoryGate gate,
            List<string> pushedBodies,
            RecordingRoadmapReplication? roadmap,
            RecordingGitHubSettingsReplication? github,
            TokenPipeline? tokens,
            RecordingMyDayPreferencesReplication? myDay,
            RecordingGoalReplication? goals,
            RecordingImpedimentReplication? impediments,
            RecordingIterationSettingsReplication? iteration)
        {
            _http = http;
            _repository = repository;
            _tokens = tokens;
            _clock = clock;
            Roadmap = roadmap;
            GitHub = github;
            MyDay = myDay;
            Goals = goals;
            Impediments = impediments;
            Iteration = iteration;

            Handler = handler;
            Tasks = tasks;
            State = state;
            Features = features;
            Credentials = credentials;
            Clock = clock;
            Gate = gate;
            PushedBodies = pushedBodies;

            Worker = new TaskSyncWorker(
                new SessionProvider(BuildSession, tokens?.Provider),
                features,
                credentials,
                state,
                clock,
                tasks: new TaskReplication(
                    repository, changes: Changes, roadmap: roadmap, goals: goals, impediments: impediments, myDay: myDay, iteration: iteration),
                github: github);
        }

        public TaskSyncWorker Worker { get; }

        /// <summary>The iteration settings port, where a test composed one, handed to the
        /// merge, the session and the worker alike.</summary>
        public RecordingIterationSettingsReplication? Iteration { get; }

        /// <summary>Work's goal replication port, where a test composed one, handed to
        /// the merge, the session and the worker alike.</summary>
        public RecordingGoalReplication? Goals { get; }

        /// <summary>Work's impediment replication port, where a test composed one, on
        /// the goals' terms.</summary>
        public RecordingImpedimentReplication? Impediments { get; }

        /// <summary>The My Day preferences port, where a test composed one, handed to the
        /// merge, the session and the worker alike.</summary>
        public RecordingMyDayPreferencesReplication? MyDay { get; }

        /// <summary>The GitHub settings replication port, where a test composed one,
        /// handed to the merge, the session and the worker alike.</summary>
        public RecordingGitHubSettingsReplication? GitHub { get; }

        /// <summary>Roadmap's replication port, where a test composed one — the
        /// merge, the session and the worker are handed the same one, as the
        /// container hands them its singleton.</summary>
        public RecordingRoadmapReplication? Roadmap { get; }

        /// <summary>What a local write forwards to. The
        /// in-memory store here raises nothing of its own, so a test that wants a
        /// write heard forwards it by hand - which is also what keeps the
        /// tests above, none of which are about hearing one, exactly as they were.</summary>
        public LocalTaskChanges Changes { get; } = new();

        public StubHttpMessageHandler Handler { get; }

        /// <summary>The machine's own tasks, whether or not the session reaches
        /// them through a gate.</summary>
        public InMemoryTaskStore Tasks { get; }

        public InMemoryTaskSyncStateStore State { get; }

        public StubFeatureSettings Features { get; }

        public InMemoryDeviceCredentialStore Credentials { get; }

        public FakeTimeProvider Clock { get; }

        public RepositoryGate Gate { get; }

        /// <summary>Every push body, in order. A push with nothing to send makes
        /// no request at all, so this is also the count of cycles that had
        /// something to say.</summary>
        public List<string> PushedBodies { get; }

        public int SessionsResolved => Volatile.Read(ref _sessionsResolved);

        /// <summary>The change set current when the last cycle resolved its session.</summary>
        public ChangeSet? ChangeSetDuringCycle => Volatile.Read(ref _changeSetDuringCycle);

        /// <summary>Per timer the worker created, whether the flow was suppressed.</summary>
        public IReadOnlyList<bool> TimersCreated => _clock.Created;

        /// <summary>How many tokens were minted, where the fixture was composed
        /// <c>authenticated</c>.</summary>
        public int TokenRequests => _tokens?.Endpoint.Requests.Count ?? 0;

        public static Fixture Create(
            bool featureOn,
            bool paired,
            bool gated = false,
            bool tasksThrow = false,
            Action<InMemoryTaskStore>? seed = null,
            TaskSyncState? initialState = null,
            Func<HttpRequestMessage, int, HttpResponseMessage>? respond = null,
            RecordingRoadmapReplication? roadmap = null,
            bool authenticated = false,
            RecordingGitHubSettingsReplication? github = null,
            RecordingMyDayPreferencesReplication? myDay = null,
            RecordingGoalReplication? goals = null,
            RecordingImpedimentReplication? impediments = null,
            RecordingIterationSettingsReplication? iteration = null,
            string? serviceVersion = null)
        {
            var tasks = new InMemoryTaskStore();
            seed?.Invoke(tasks);

            var pushedBodies = new List<string>();
            var gate = new RepositoryGate();

            var handler = new StubHttpMessageHandler((request, index) =>
            {
                // The service root the compatibility check asks, when one is in
                // front of the wire.
                if (serviceVersion is not null && request.RequestUri?.AbsolutePath == "/")
                {
                    return StubHttpMessageHandler.Json(HttpStatusCode.OK, $$"""{"version":"{{serviceVersion}}"}""");
                }

                var body = request.Method == HttpMethod.Post && request.Content is not null
                    ? request.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).GetAwaiter().GetResult()
                    : null;

                if (body is not null) pushedBodies.Add(body);

                if (respond is not null) return respond(request, index);

                // A replica that accepts everything it is sent and hands back an
                // empty feed. Accepting the whole batch rather than a fixed number
                // is what lets a test assert the reported count against what it
                // seeded instead of against the script.
                return body is not null
                    ? StubHttpMessageHandler.Json(
                        HttpStatusCode.OK,
                        $$"""{"accepted":{{Pushed(body).Count}}}""")
                    : StubHttpMessageHandler.Json(
                        HttpStatusCode.OK,
                        """{"tasks":[],"since":"cursor-1","hasMore":false}""");
            });

            var credentials = paired ? new InMemoryDeviceCredentialStore(Paired) : new InMemoryDeviceCredentialStore();
            var clock = new FlowRecordingClock(Noon);

            // Authenticated, the wire is the one a host composes: the real
            // handler in front of the scripted service, and the real provider
            // minting a token per request to the scripted token endpoint.
            var tokens = authenticated ? TokenPipeline.Create(credentials, clock) : null;

            // With a service version, the check a host composes sits after the
            // token, as AddSyncPipeline puts it, against an app at 0.1.122.
            HttpMessageHandler service = serviceVersion is null
                ? handler
                : new SyncCompatibilityHandler(new SyncCompatibility(new SyncAppVersion("0.1.122"), clock)) { InnerHandler = handler };
            var http = new HttpClient(tokens?.InFrontOf(service) ?? service)
            {
                BaseAddress = new Uri("https://sync.test")
            };

            // The repository the session reads through: the plain store, one that
            // can be held open so a cycle stays in flight, or one that throws the
            // way a local database this build cannot read would.
            var repository = tasksThrow
                ? new ThrowingTaskStore()
                : gated
                    ? gate.Around(tasks)
                    : (ITaskRepository)tasks;

            return new Fixture(
                http,
                handler,
                repository,
                tasks,
                new InMemoryTaskSyncStateStore(initialState),
                new StubFeatureSettings(featureOn),
                credentials,
                clock,
                gate,
                pushedBodies,
                roadmap,
                github,
                tokens,
                myDay,
                goals,
                impediments,
                iteration);
        }

        /// <summary>
        /// A signal that completes when the worker next finishes a cycle. Taken
        /// before the tick that causes it, because the cycle can be over before
        /// the line after the tick runs.
        /// <para>
        /// Taken while a cycle is in flight, it completes when that cycle finishes;
        /// the test has to be holding that cycle open. A cycle that declines to
        /// start raises nothing and is not counted.
        /// </para>
        /// </summary>
        public Task NextCycle() => NextCycles(1);

        public Task RequestSyncAsync() => Worker.RequestSyncAsync();

        /// <summary>
        /// The same signal, for <paramref name="count"/> cycles rather than one.
        /// <para>
        /// The reset tests need it: a reset asked for while a cycle is in flight
        /// is carried out by the cycle after it, so the one being asserted is the
        /// second. Registering a second <see cref="NextCycle"/> would not do -
        /// both handlers are subscribed by then, so the closing raise of the
        /// cycle already running completes them both.
        /// </para>
        /// <para>
        /// It counts raises, two to a cycle, and never asks whether the worker is
        /// idle during one: the guard is free before the closing raise, so the next
        /// cycle can already be running when that raise arrives.
        /// </para>
        /// </summary>
        public Task NextCycles(int count)
        {
            var finished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

            // A cycle already in flight has made its opening raise.
            var remaining = (2 * count) - (Worker.IsSyncing ? 1 : 0);

            void OnChanged()
            {
                if (Interlocked.Decrement(ref remaining) > 0) return;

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
            _tokens?.Dispose();
        }

        private TaskSyncSession BuildSession()
        {
            Volatile.Write(ref _changeSetDuringCycle, ChangeContext.Current);
            Interlocked.Increment(ref _sessionsResolved);

            return new TaskSyncSession(
                new TaskSyncClient(_http),
                new TaskFeedMerge(new TaskReplication(_repository, changes: Changes, roadmap: Roadmap, myDay: MyDay, goals: Goals, impediments: Impediments, iteration: Iteration), github: GitHub),
                new TaskReplication(_repository, roadmap: Roadmap, myDay: MyDay, goals: Goals, impediments: Impediments, iteration: Iteration),
                State,
                Credentials,
                Clock,
                github: GitHub);
        }
    }

    /// <summary>The one service the worker is allowed to ask for, and a count of
    /// how often it asked. Anything else answers null, which is what a container
    /// does for a service nobody registered.</summary>
    private sealed class SessionProvider(Func<TaskSyncSession> session, SyncTokenProvider? tokens) : IServiceProvider
    {
        public object? GetService(Type serviceType) =>
            serviceType == typeof(TaskSyncSession) ? session()
            : serviceType == typeof(SyncTokenProvider) ? tokens
            : null;
    }

    /// <summary>
    /// A repository read that can be held open, so a test can have a cycle in
    /// flight at a moment of its choosing.
    /// <para>
    /// The gate is on the repository rather than on the wire because the token
    /// the worker hands the exchange arrives here first: the push's selection is
    /// the first thing a cycle does with it, so this is where "the cycle was
    /// asked to stop" can be read off.
    /// </para>
    /// <para>
    /// It holds the first read only. Every test using it wants one cycle stuck
    /// and the ones after it ordinary.
    /// </para>
    /// </summary>
    private sealed class RepositoryGate
    {
        private readonly TaskCompletionSource _entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _held;

        public Task Entered => _entered.Task;

        /// <summary>The token the exchange was given, captured on the way past.</summary>
        public CancellationToken LastToken { get; private set; }

        public void Release() => _release.TrySetResult();

        public ITaskRepository Around(InMemoryTaskStore inner) => new GatedTaskStore(this, inner);

        private async Task HoldAsync(CancellationToken cancellationToken)
        {
            LastToken = cancellationToken;

            if (Interlocked.CompareExchange(ref _held, 1, 0) != 0) return;

            _entered.TrySetResult();

            // Awaited rather than blocked on: a gate that blocked its calling
            // thread would never let the tick that opened it return, and the
            // whole point is that the tick has already gone.
            await _release.Task.ConfigureAwait(false);
        }

        // Differs from InMemoryTaskRepository: wraps the store behind a gate the test controls.
        private sealed class GatedTaskStore(RepositoryGate gate, InMemoryTaskStore inner) : ITaskRepository
        {
            public Task SaveAsync(TaskItem task, CancellationToken cancellationToken = default) =>
                inner.SaveAsync(task, cancellationToken);

            public Task<TaskItem?> GetAsync(Guid id, CancellationToken cancellationToken = default) =>
                inner.GetAsync(id, cancellationToken);

            public Task<TaskItem?> GetIncludingDeletedAsync(Guid id, CancellationToken cancellationToken = default) =>
                inner.GetIncludingDeletedAsync(id, cancellationToken);

            public Task<IReadOnlyList<TaskItem>> ListAsync(CancellationToken cancellationToken = default) =>
                inner.ListAsync(cancellationToken);

            public async Task<IReadOnlyList<TaskItem>> ListChangedSinceAsync(
                DateTimeOffset since,
                CancellationToken cancellationToken = default)
            {
                await gate.HoldAsync(cancellationToken).ConfigureAwait(false);

                return await inner.ListChangedSinceAsync(since, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    /// <summary>A local task database this build cannot read. The session answers
    /// everything it planned for with a result, so a throw is the one shape that
    /// could escape a tick.</summary>
    // Differs from InMemoryTaskRepository: every call throws, as an unreadable database does.
    private sealed class ThrowingTaskStore : ITaskRepository
    {
        private const string Unreadable = "The task database could not be read.";

        public Task SaveAsync(TaskItem task, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException(Unreadable);

        public Task<TaskItem?> GetAsync(Guid id, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException(Unreadable);

        public Task<TaskItem?> GetIncludingDeletedAsync(Guid id, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException(Unreadable);

        public Task<IReadOnlyList<TaskItem>> ListAsync(CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException(Unreadable);

        public Task<IReadOnlyList<TaskItem>> ListChangedSinceAsync(
            DateTimeOffset since,
            CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException(Unreadable);
    }

}
