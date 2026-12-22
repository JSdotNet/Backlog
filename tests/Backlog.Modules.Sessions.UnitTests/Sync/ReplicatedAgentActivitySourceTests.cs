using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Sessions.DeliveryRuns;
using Backlog.Modules.Sessions.Extensions;
using Backlog.Modules.Sessions.FileSystem;
using Backlog.Modules.Sessions.GitHub;
using Backlog.Modules.Sessions.Mcp;
using Backlog.Modules.Sessions.Storage;
using Backlog.Modules.Sessions.Subjects;
using Backlog.Modules.Sessions.Sync;
using Backlog.Modules.Sessions.Transcripts;
using Backlog.Modules.Sessions.Contracts;
using Backlog.Modules.Sync.Contracts.DataTransferObjects;
using Backlog.SharedKernel;

namespace Backlog.Modules.Sessions.UnitTests.Sync;

/// <summary>
/// The read side of activity: what another environment's runs and waits look like
/// once they are an activity record on this device.
/// <para>
/// Every assertion here is about a figure the Dashboard would otherwise get wrong
/// on somebody else's behalf — a machine measured at zero because its record was
/// dropped, a stretch counted from before the window because it was not clipped,
/// a record this device pushed and received back going out again under its own
/// id. None of those fails visibly if it is got wrong.
/// </para>
/// </summary>
public sealed class ReplicatedAgentActivitySourceTests
{
    private static readonly DateTimeOffset Noon = new(2026, 9, 7, 12, 0, 0, TimeSpan.Zero);

    private static readonly Guid Laptop = Guid.Parse("33333333-3333-3333-3333-333333333333");

    /// <summary>
    /// A record with intervals becomes an activity record for the same session by
    /// identity: the agent's own id and kind, so the Dashboard's join against the
    /// session list finds it, with the intervals exactly as they travelled.
    /// </summary>
    [Fact]
    public async Task A_record_with_intervals_is_answered_as_activity_for_the_same_session()
    {
        var source = Source(SessionRecords.Entry(
            Laptop,
            sessionId: "abc-123",
            agentKind: "copilot",
            runs: [new(Noon.AddMinutes(-30), Noon.AddMinutes(-20)), new(Noon.AddMinutes(-10), Noon)],
            waits: []));

        var activity = Assert.Single((await source.GetActivityAsync(Noon.AddDays(-1), TestContext.Current.CancellationToken)).Sessions);

        Assert.Equal("abc-123", activity.Id);
        Assert.Equal(AgentSessionKind.Copilot, activity.Kind);
        Assert.Equal(
            [new AgentActivityRun(Noon.AddMinutes(-30), Noon.AddMinutes(-20)), new AgentActivityRun(Noon.AddMinutes(-10), Noon)],
            activity.Runs);
        Assert.Empty(activity.Waits);
    }

    /// <summary>
    /// The environment is keyed on the id the service stamped and labelled with the
    /// name the record carried, spelled the way the local source spells it — an
    /// activity record and a session row are meant to be the same machine by
    /// identity, and two spellings of one id is exactly how that stops being true.
    /// And it is stamped <see cref="AgentSessionOrigin.Replicated"/> on the way out,
    /// which is what stops the push sending it back under this machine's id.
    /// </summary>
    [Fact]
    public async Task Every_record_is_stamped_with_its_machine_and_as_replicated()
    {
        var source = Source(SessionRecords.Entry(
            Laptop,
            machineName: "Kitchen laptop",
            runs: [new(Noon.AddMinutes(-10), Noon)]));

        var activity = Assert.Single((await source.GetActivityAsync(Noon.AddDays(-1), TestContext.Current.CancellationToken)).Sessions);

        Assert.Equal(Laptop.ToString(), activity.EnvironmentId);
        Assert.Equal("Kitchen laptop", activity.Environment);
        Assert.Equal(AgentSessionOrigin.Replicated, activity.Origin);
    }

    /// <summary>
    /// A record that travelled with null in both lists is a session the pushing
    /// machine had no activity record for, and it is absent here rather than
    /// present-and-empty — the same rule the local source reads its own folders
    /// under, and the difference is what the Dashboard counts as unrecorded.
    /// </summary>
    [Fact]
    public async Task A_record_without_intervals_is_absent_rather_than_empty()
    {
        var source = Source(SessionRecords.Entry(Laptop, runs: null, waits: null));

        var log = await source.GetActivityAsync(Noon.AddDays(-1), TestContext.Current.CancellationToken);

        Assert.Empty(log.Sessions);
    }

    /// <summary>
    /// Clipped to the horizon rather than dropped at it, the way
    /// <c>LocalAgentActivitySource</c> clips: a run that began before the window
    /// reports the part of itself inside it, a run that ended on or before the
    /// horizon has no part inside and goes, and a run wholly inside is untouched.
    /// </summary>
    [Fact]
    public async Task Intervals_are_clipped_to_the_horizon_and_not_dropped_at_it()
    {
        var since = Noon.AddHours(-1);

        var source = Source(SessionRecords.Entry(
            Laptop,
            runs:
            [
                new(Noon.AddHours(-3), Noon.AddHours(-2)),
                new(Noon.AddHours(-2), since),
                new(Noon.AddMinutes(-90), Noon.AddMinutes(-30)),
                new(Noon.AddMinutes(-10), Noon)
            ],
            waits: [new(Noon.AddMinutes(-70), Noon.AddMinutes(-50))]));

        var activity = Assert.Single((await source.GetActivityAsync(since, TestContext.Current.CancellationToken)).Sessions);

        Assert.Equal(
            [new AgentActivityRun(since, Noon.AddMinutes(-30)), new AgentActivityRun(Noon.AddMinutes(-10), Noon)],
            activity.Runs);
        Assert.Equal([new AgentActivityWait(since, Noon.AddMinutes(-50))], activity.Waits);
    }

    /// <summary>
    /// A record whose whole activity fell before the horizon has nothing to
    /// contribute to a duration, and is absent rather than present with two empty
    /// lists — an entry with no intervals would be a session claiming to have been
    /// measured inside a window it was never in.
    /// </summary>
    [Fact]
    public async Task A_record_with_nothing_inside_the_horizon_is_absent()
    {
        var source = Source(SessionRecords.Entry(
            Laptop,
            runs: [new(Noon.AddHours(-3), Noon.AddHours(-2))],
            waits: [new(Noon.AddHours(-2), Noon.AddHours(-1))]));

        var log = await source.GetActivityAsync(Noon, TestContext.Current.CancellationToken);

        Assert.Empty(log.Sessions);
    }

    /// <summary>
    /// Ascending on the way out whatever order they arrived in. The contract
    /// promises the consumer ordered, disjoint, ascending lists, and the wire is
    /// not somewhere that promise can be trusted to have been kept — a store that
    /// re-serialised a document, or a client that was not ours, may hand them back
    /// in any order at all.
    /// </summary>
    [Fact]
    public async Task Intervals_are_sorted_rather_than_trusted()
    {
        var source = Source(SessionRecords.Entry(
            Laptop,
            runs: [new(Noon.AddMinutes(-10), Noon), new(Noon.AddMinutes(-30), Noon.AddMinutes(-20))],
            waits: [new(Noon.AddMinutes(-20), Noon.AddMinutes(-10)), new(Noon.AddMinutes(-40), Noon.AddMinutes(-30))]));

        var activity = Assert.Single((await source.GetActivityAsync(Noon.AddDays(-1), TestContext.Current.CancellationToken)).Sessions);

        Assert.Equal(Noon.AddMinutes(-30), activity.Runs[0].StartedAt);
        Assert.Equal(Noon.AddMinutes(-10), activity.Runs[1].StartedAt);
        Assert.Equal(Noon.AddMinutes(-40), activity.Waits[0].StartedAt);
        Assert.Equal(Noon.AddMinutes(-20), activity.Waits[1].StartedAt);
    }

    /// <summary>
    /// The log says what it is: the horizon it was asked for, no unreadable
    /// sources, no subagents, and no opinion on the fold threshold. Sub-agent
    /// activity does not travel, so a concurrency figure stays a local one; the
    /// threshold is the pushing machine's and is assumed to be the same everywhere
    /// rather than becoming a thirteenth field, so this source has nothing of its
    /// own to say about it.
    /// </summary>
    [Fact]
    public async Task The_log_names_no_unreadable_source_no_subagents_and_no_threshold()
    {
        var since = Noon.AddDays(-7);
        var source = Source(SessionRecords.Entry(Laptop, runs: [new(Noon.AddMinutes(-10), Noon)]));

        var log = await source.GetActivityAsync(since, TestContext.Current.CancellationToken);

        Assert.Equal(since, log.Since);
        Assert.Empty(log.Unreadable);
        Assert.Empty(log.Subagents);
        Assert.Equal(TimeSpan.Zero, log.IdleAfter);
    }

    /// <summary>
    /// Switching the feature off has to take the other machines' figures off the
    /// Dashboard, not merely stop new ones arriving — a switch that leaves what it
    /// gathered on display is a switch a person cannot see the effect of. The cache
    /// is left alone, so switching it back on shows what was already there.
    /// </summary>
    [Fact]
    public async Task Nothing_is_answered_while_the_feature_is_off()
    {
        var store = new InMemoryReplicatedSessionStore(SessionRecords.Entry(Laptop, runs: [new(Noon.AddMinutes(-10), Noon)]));
        var features = new StubFeatureSettings(enabled: false);
        var source = new ReplicatedAgentActivitySource(store, features);

        Assert.Empty((await source.GetActivityAsync(Noon.AddDays(-1), TestContext.Current.CancellationToken)).Sessions);

        _ = features.SetEnabled("session-sync", true);

        Assert.Single((await source.GetActivityAsync(Noon.AddDays(-1), TestContext.Current.CancellationToken)).Sessions);
    }

    /// <summary>
    /// A record's limit hits come back as the Sessions context's own, every overage
    /// field included, clipped to the horizon on the local source's terms: on it is
    /// inside. A kind this build does not know is Other, with the raw type kept.
    /// </summary>
    [Fact]
    public async Task Limit_hits_come_back_with_their_overage_half_and_clipped_to_the_horizon()
    {
        var since = Noon.AddHours(-1);

        var source = Source(SessionRecords.Entry(
            Laptop,
            runs: [new(Noon.AddHours(-2), Noon)],
            waits: [],
            limitHits:
            [
                new(since.AddMinutes(-1), "FiveHour", "five_hour"),
                new(since, "FiveHour", "five_hour", Noon.AddHours(3), "rejected", Noon.AddDays(20), "org_spend_cap_reached", false),
                new(Noon, "Hourly", "one_hour")
            ]));

        var activity = Assert.Single((await source.GetActivityAsync(since, TestContext.Current.CancellationToken)).Sessions);

        Assert.Equal(2, activity.LimitHits.Count);

        var hit = activity.LimitHits[0];
        Assert.Equal(since, hit.At);
        Assert.Equal(AgentLimitKind.FiveHour, hit.Kind);
        Assert.Equal("five_hour", hit.RateLimitType);
        Assert.Equal(Noon.AddHours(3), hit.ResetsAt);
        Assert.Equal("rejected", hit.OverageStatus);
        Assert.Equal(Noon.AddDays(20), hit.OverageResetsAt);
        Assert.Equal("org_spend_cap_reached", hit.OverageDisabledReason);
        Assert.False(hit.IsUsingOverage);

        Assert.Equal(AgentLimitKind.Other, activity.LimitHits[1].Kind);
        Assert.Equal("one_hour", activity.LimitHits[1].RateLimitType);
    }

    /// <summary>
    /// A record's human turns come back as the instants they travelled as, sorted and
    /// clipped to the horizon on the limit hits' terms: on it is inside. They are what
    /// lets this device count the hours the person worked on the other one (ADR 0096 §11).
    /// </summary>
    [Fact]
    public async Task Human_turns_come_back_sorted_and_clipped_to_the_horizon()
    {
        var since = Noon.AddHours(-1);

        var source = Source(SessionRecords.Entry(
            Laptop,
            runs: [new(Noon.AddHours(-2), Noon)],
            waits: [],
            humanTurns: [Noon.AddMinutes(-20), since.AddMinutes(-1), since]));

        var activity = Assert.Single((await source.GetActivityAsync(since, TestContext.Current.CancellationToken)).Sessions);

        Assert.Equal([since, Noon.AddMinutes(-20)], activity.HumanTurns);
    }

    /// <summary>
    /// A record pushed by a device that predates the field carries none, and reads as
    /// a session with no human turns rather than as one that cannot be read.
    /// </summary>
    [Fact]
    public async Task A_record_from_a_device_that_predates_human_turns_reads_none()
    {
        var source = Source(SessionRecords.Entry(Laptop, runs: [new(Noon.AddHours(-2), Noon)], waits: []));

        var activity = Assert.Single((await source.GetActivityAsync(Noon.AddDays(-1), TestContext.Current.CancellationToken)).Sessions);

        Assert.Empty(activity.HumanTurns);
        Assert.Single(activity.Runs);
    }

    /// <summary>
    /// This machine's own records are shown under the identity the local readers
    /// stamp, not the machine id the service issued — one environment, not two with
    /// the same name. Another machine's keep the id they arrived with.
    /// </summary>
    [Fact]
    public async Task Own_records_take_the_local_identity_and_others_keep_theirs()
    {
        var self = Guid.Parse("22222222-2222-2222-2222-222222222222");
        var local = Guid.Parse("99999999-9999-9999-9999-999999999999");

        var source = new ReplicatedAgentActivitySource(
            new InMemoryReplicatedSessionStore(
            [
                SessionRecords.Entry(self, sessionId: "mine", runs: [new(Noon.AddMinutes(-5), Noon)], waits: []),
                SessionRecords.Entry(Laptop, sessionId: "theirs", runs: [new(Noon.AddMinutes(-5), Noon)], waits: [])
            ]),
            new StubFeatureSettings(enabled: true),
            new StubThisDevice(self),
            new StubDeviceIdentity(new DeviceIdentity(local, "Workshop PC")));

        var sessions = (await source.GetActivityAsync(Noon.AddDays(-1), TestContext.Current.CancellationToken)).Sessions;

        Assert.Equal(local.ToString(), sessions.Single(session => session.Id == "mine").EnvironmentId);
        Assert.Equal(Laptop.ToString(), sessions.Single(session => session.Id == "theirs").EnvironmentId);
    }

    /// <summary>
    /// A record's activity time is not where its activity ends. For a live session it
    /// is the liveness file's write time, and the runs come off the transcript, which
    /// was measured written hours after it. A record whose activity time is before the
    /// horizon but whose run ends after it is answered — the record is skipped only
    /// when nothing on it ends inside the window.
    /// </summary>
    [Fact]
    public async Task A_record_active_before_the_horizon_with_a_run_ending_after_it_is_answered()
    {
        var since = Noon.AddHours(-1);

        var source = Source(SessionRecords.Entry(
            Laptop,
            sessionId: "late-transcript",
            lastActivityAt: Noon.AddHours(-3),
            runs: [new(Noon.AddHours(-2), Noon.AddMinutes(-30))],
            waits: []));

        var activity = Assert.Single((await source.GetActivityAsync(since, TestContext.Current.CancellationToken)).Sessions);

        Assert.Equal("late-transcript", activity.Id);
        Assert.Equal([new AgentActivityRun(since, Noon.AddMinutes(-30))], activity.Runs);
    }

    /// <summary>
    /// A held set as the store keeps it — most records long finished, a few inside the
    /// window — answers exactly the records with something ending inside it: by a run,
    /// by a wait alone, or by an interval that is not the last of an unsorted list. One
    /// ending on the horizon has no part inside, and one with no lists was never
    /// measured; neither is answered.
    /// </summary>
    [Fact]
    public async Task Only_the_records_with_an_interval_ending_inside_the_horizon_are_answered()
    {
        var since = Noon.AddHours(-1);

        var source = Source(
            SessionRecords.Entry(Laptop, sessionId: "running", runs: [new(Noon.AddMinutes(-10), Noon)], waits: []),
            SessionRecords.Entry(Laptop, sessionId: "waiting", runs: [new(Noon.AddHours(-3), Noon.AddHours(-2))], waits: [new(Noon.AddMinutes(-90), Noon.AddMinutes(-40))]),
            SessionRecords.Entry(Laptop, sessionId: "unsorted", runs: [new(Noon.AddMinutes(-20), Noon.AddMinutes(-5)), new(Noon.AddHours(-4), Noon.AddHours(-3))], waits: []),
            SessionRecords.Entry(Laptop, sessionId: "on-the-horizon", runs: [new(Noon.AddHours(-2), since)], waits: [new(Noon.AddHours(-3), Noon.AddHours(-2))]),
            SessionRecords.Entry(Laptop, sessionId: "finished", runs: [new(Noon.AddDays(-30), Noon.AddDays(-30).AddHours(1))], waits: []),
            SessionRecords.Entry(Laptop, sessionId: "unmeasured", runs: null, waits: null));

        var sessions = (await source.GetActivityAsync(since, TestContext.Current.CancellationToken)).Sessions;

        Assert.Equal(["running", "waiting", "unsorted"], sessions.Select(session => session.Id));
        Assert.Empty(sessions.Single(session => session.Id == "waiting").Runs);
        Assert.Equal([new AgentActivityWait(since, Noon.AddMinutes(-40))], sessions.Single(session => session.Id == "waiting").Waits);
        Assert.Equal([new AgentActivityRun(Noon.AddMinutes(-20), Noon.AddMinutes(-5))], sessions.Single(session => session.Id == "unsorted").Runs);
    }

    /// <summary>
    /// The prefilter and the mapping ask one question: a record has activity after the
    /// horizon exactly when the mapping answers it. Held over the same mixed set the
    /// test above reads, one record at a time, so a change to either side that made
    /// them disagree fails here by name.
    /// </summary>
    [Fact]
    public void A_record_has_activity_after_the_horizon_exactly_when_the_mapping_answers_it()
    {
        var since = Noon.AddHours(-1);

        SessionRecordEntry[] entries =
        [
            SessionRecords.Entry(Laptop, sessionId: "running", runs: [new(Noon.AddMinutes(-10), Noon)], waits: []),
            SessionRecords.Entry(Laptop, sessionId: "waiting", runs: [new(Noon.AddHours(-3), Noon.AddHours(-2))], waits: [new(Noon.AddMinutes(-90), Noon.AddMinutes(-40))]),
            SessionRecords.Entry(Laptop, sessionId: "unsorted", runs: [new(Noon.AddMinutes(-20), Noon.AddMinutes(-5)), new(Noon.AddHours(-4), Noon.AddHours(-3))], waits: []),
            SessionRecords.Entry(Laptop, sessionId: "on-the-horizon", runs: [new(Noon.AddHours(-2), since)], waits: [new(Noon.AddHours(-3), Noon.AddHours(-2))]),
            SessionRecords.Entry(Laptop, sessionId: "finished", runs: [new(Noon.AddDays(-30), Noon.AddDays(-30).AddHours(1))], waits: []),
            SessionRecords.Entry(Laptop, sessionId: "waits-only", runs: null, waits: [new(Noon.AddMinutes(-30), Noon.AddMinutes(-20))]),
            SessionRecords.Entry(Laptop, sessionId: "empty", runs: [], waits: []),
            SessionRecords.Entry(Laptop, sessionId: "unmeasured", runs: null, waits: null)
        ];

        Assert.All(entries, entry => Assert.Equal(
            SessionRecordMapping.ToActivity(entry, since) is not null,
            SessionRecordMapping.HasActivityAfter(entry.Record, since)));
        Assert.Equal(
            ["running", "waiting", "unsorted", "waits-only"],
            entries.Where(entry => SessionRecordMapping.HasActivityAfter(entry.Record, since)).Select(entry => entry.Record.SessionId));
    }

    /// <summary>A source over a fixed set of records with the feature on.</summary>
    private static ReplicatedAgentActivitySource Source(params SessionRecordEntry[] entries) =>
        new(new InMemoryReplicatedSessionStore(entries), new StubFeatureSettings(enabled: true));
}
