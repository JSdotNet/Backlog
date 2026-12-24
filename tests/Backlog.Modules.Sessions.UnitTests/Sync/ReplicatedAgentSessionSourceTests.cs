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
using Backlog.Modules.Sync.Contracts;
using Backlog.Modules.Sync.Contracts.DataTransferObjects;

using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.Sessions.UnitTests.Sync;

/// <summary>
/// The read side: what another environment's record looks like once it is a row in
/// this device's list.
/// <para>
/// Every assertion here is about a claim the product would otherwise make on
/// somebody else's behalf — that a session is still running, that this device read
/// it for itself, that it has a title. None of those is true of a record that
/// arrived over a wire, and none of them fails visibly if it is got wrong.
/// </para>
/// </summary>
public sealed class ReplicatedAgentSessionSourceTests
{
    private static readonly DateTimeOffset Noon = new(2026, 9, 7, 12, 0, 0, TimeSpan.Zero);

    private static readonly Guid Laptop = Guid.Parse("33333333-3333-3333-3333-333333333333");

    /// <summary>
    /// A record this device was told about is stamped
    /// <see cref="AgentSessionOrigin.Replicated"/> on the way out of the source, not
    /// worked out later from whether the environment id matches this device. A
    /// comparison gets the wrong answer for a record this device pushed and received
    /// back, and it would put a second definition of the same word in every surface
    /// that asked.
    /// </summary>
    [Fact]
    public async Task Every_session_is_stamped_replicated()
    {
        var source = Source(SessionRecords.Entry(Laptop, lastActivityAt: Noon));

        var catalog = await source.GetSessionsAsync(TestContext.Current.CancellationToken);

        Assert.All(catalog.Sessions, session => Assert.Equal(AgentSessionOrigin.Replicated, session.Origin));
    }

    /// <summary>
    /// The environment is keyed on the id the service stamped and labelled with the
    /// name the record carried. <c>.devbook/domain/sessions/domain.md#environment</c> keys an
    /// environment on its id and not on the name it displays, because a name can be
    /// shared by two machines and changed on one.
    /// </summary>
    [Fact]
    public async Task The_environment_is_the_machine_id_with_its_name_beside_it()
    {
        var source = Source(SessionRecords.Entry(Laptop, machineName: "Kitchen laptop"));

        var session = Assert.Single((await source.GetSessionsAsync(TestContext.Current.CancellationToken)).Sessions);

        Assert.Equal(Laptop.ToString(), session.EnvironmentId);
        Assert.Equal("Kitchen laptop", session.Environment);
    }

    /// <summary>
    /// Titles do not sync and working folders never leave the machine, so there is
    /// no title to show and no folder to show. The row carries the session id
    /// instead of a sentence this device composed about work it never saw, and the
    /// folder is blank rather than a path that would describe a disk this machine
    /// cannot see.
    /// </summary>
    [Fact]
    public async Task A_replicated_session_has_no_title_of_its_own_and_no_working_folder()
    {
        var source = Source(SessionRecords.Entry(Laptop, sessionId: "abc-123"));

        var session = Assert.Single((await source.GetSessionsAsync(TestContext.Current.CancellationToken)).Sessions);

        Assert.Equal("abc-123", session.Title);
        Assert.Equal(string.Empty, session.WorkingFolder);
    }

    /// <summary>
    /// State is derived on read, from the one piece of evidence the record carries.
    /// A state on the wire would freeze the sending machine's reading of its own
    /// clock and go on asserting "Running" for a session that ended before the last
    /// sync — which is exactly the assertion
    /// <c>.devbook/domain/sessions/domain.md</c> forbids.
    /// </summary>
    [Fact]
    public async Task State_is_derived_from_the_timestamp_and_goes_stale_on_its_own()
    {
        var source = Source(
            SessionRecords.Entry(Laptop, sessionId: "fresh", lastActivityAt: Noon.AddMinutes(-1)),
            SessionRecords.Entry(
                Laptop,
                sessionId: "quiet",
                lastActivityAt: Noon - AgentSessionStates.StaleAfter.Add(TimeSpan.FromMinutes(1))));

        var sessions = (await source.GetSessionsAsync(TestContext.Current.CancellationToken)).Sessions;

        Assert.Equal(AgentSessionState.Running, sessions.Single(session => session.Id == "fresh").State);

        // Finished, not Stalled. Stalled claims something is still there and quiet,
        // and a record cannot tell that from a session that ended — the same reason
        // CopilotSessionReader, which also has no liveness marker, reads silence as
        // Finished.
        Assert.Equal(AgentSessionState.Finished, sessions.Single(session => session.Id == "quiet").State);
    }

    /// <summary>
    /// The same record read an hour later has stopped claiming to be live, without
    /// anything having been re-pulled. That is the whole content of "a replicated
    /// record is stale rather than wrong": nothing new arrived, and the row stopped
    /// asserting liveness anyway.
    /// </summary>
    [Fact]
    public async Task The_same_record_stops_claiming_to_be_live_as_the_clock_moves()
    {
        var clock = new FakeTimeProvider(Noon);
        var source = new ReplicatedAgentSessionSource(
            new InMemoryReplicatedSessionStore(SessionRecords.Entry(Laptop, lastActivityAt: Noon)),
            new StubFeatureSettings(enabled: true),
            clock);

        Assert.Equal(
            AgentSessionState.Running,
            (await source.GetSessionsAsync(TestContext.Current.CancellationToken)).Sessions[0].State);

        clock.Advance(AgentSessionStates.StaleAfter.Add(TimeSpan.FromMinutes(1)));

        Assert.Equal(
            AgentSessionState.Finished,
            (await source.GetSessionsAsync(TestContext.Current.CancellationToken)).Sessions[0].State);
    }

    /// <summary>
    /// A turn count the sending agent never recorded arrives as null rather than as
    /// zero. Zero is a claim about what happened, and the Session Log never fills a
    /// gap the agent left.
    /// </summary>
    [Fact]
    public async Task An_unrecorded_turn_count_arrives_as_null()
    {
        var source = Source(SessionRecords.Entry(Laptop, turnCount: null));

        var session = Assert.Single((await source.GetSessionsAsync(TestContext.Current.CancellationToken)).Sessions);

        Assert.Null(session.TurnCount);
    }

    /// <summary>
    /// Switching the feature off has to take the other machines' rows off the
    /// screen, not merely stop new ones arriving — a switch that leaves what it
    /// gathered on display is a switch a person cannot see the effect of. The cache
    /// is left alone, so switching it back on shows what was already there rather
    /// than waiting five minutes for a cycle.
    /// </summary>
    [Fact]
    public async Task Nothing_is_answered_while_the_feature_is_off()
    {
        var store = new InMemoryReplicatedSessionStore(SessionRecords.Entry(Laptop));
        var features = new StubFeatureSettings(enabled: false);
        var source = new ReplicatedAgentSessionSource(store, features, new FakeTimeProvider(Noon));

        Assert.Empty((await source.GetSessionsAsync(TestContext.Current.CancellationToken)).Sessions);

        _ = features.SetEnabled(SyncFeatures.Sync, true);

        Assert.Single((await source.GetSessionsAsync(TestContext.Current.CancellationToken)).Sessions);
    }

    [Fact]
    public async Task Sync_is_turned_off()
    {
        var store = new InMemoryReplicatedSessionStore(SessionRecords.Entry(Laptop));
        var features = new StubFeatureSettings(enabled: true);
        var source = new ReplicatedAgentSessionSource(store, features, new FakeTimeProvider(Noon));

        Assert.Single((await source.GetSessionsAsync(TestContext.Current.CancellationToken)).Sessions);

        _ = features.SetEnabled(SyncFeatures.Sync, false);

        Assert.Empty((await source.GetSessionsAsync(TestContext.Current.CancellationToken)).Sessions);
    }

    /// <summary>
    /// What the cap discarded is counted back into <c>Discovered</c>, so a list the
    /// store had to truncate stays visibly truncated. A source that reported only
    /// what it still held would present a cut-back history as the whole of it, which
    /// is the one thing a capped list must not do.
    /// </summary>
    [Fact]
    public async Task What_the_cap_discarded_is_still_counted()
    {
        var source = new ReplicatedAgentSessionSource(
            new StubReplicatedStore(new ReplicatedSessions([SessionRecords.Entry(Laptop)], Dropped: 4)),
            new StubFeatureSettings(enabled: true),
            new FakeTimeProvider(Noon));

        var catalog = await source.GetSessionsAsync(TestContext.Current.CancellationToken);

        Assert.Equal(5, catalog.Discovered);
        Assert.True(catalog.Capped);
    }

    /// <summary>
    /// The store retains more than the inventory shows — everything inside the
    /// history as well as the newest hundred — and the inventory's shape is cut back
    /// to the cap here, per environment per agent, so the pane sees no more than the
    /// cap. The cut is counted into Discovered on the same principle as the
    /// store's own drops.
    /// </summary>
    [Fact]
    public async Task The_newest_reading_is_cut_back_to_the_cap_per_environment_per_agent()
    {
        var entries = Enumerable
            .Range(0, ReplicatedSessionLimits.PerEnvironmentPerAgent + 30)
            .Select(index => SessionRecords.Entry(Laptop, sessionId: $"laptop-{index}", lastActivityAt: Noon.AddHours(-index)))
            .ToArray();

        var catalog = await Source(entries).GetSessionsAsync(AgentSessionQuery.Newest, TestContext.Current.CancellationToken);

        Assert.Equal(ReplicatedSessionLimits.PerEnvironmentPerAgent, catalog.Sessions.Count);
        Assert.Equal(entries.Length, catalog.Discovered);
        Assert.True(catalog.Capped);
        Assert.Contains(catalog.Sessions, session => session.Id == "laptop-0");
        Assert.DoesNotContain(catalog.Sessions, session => session.Id == $"laptop-{entries.Length - 1}");
    }

    /// <summary>
    /// A reading since a horizon is everything held at or after it, however many
    /// that is per machine. This is the Dashboard's read, and the reason the store
    /// retains by history: the machine in the screenshot that started this had run
    /// well over a hundred sessions per agent in twelve weeks and read "200".
    /// </summary>
    [Fact]
    public async Task A_reading_since_a_horizon_is_everything_inside_it_and_is_not_capped()
    {
        const int inside = ReplicatedSessionLimits.PerEnvironmentPerAgent + 30;

        var entries = Enumerable
            .Range(0, inside)
            .Select(index => SessionRecords.Entry(Laptop, sessionId: $"laptop-{index}", lastActivityAt: Noon.AddHours(-index)))
            .Append(SessionRecords.Entry(Laptop, sessionId: "older", lastActivityAt: Noon.AddDays(-30)))
            .ToArray();

        var catalog = await Source(entries).GetSessionsAsync(
            AgentSessionQuery.Since(Noon.AddDays(-7)),
            TestContext.Current.CancellationToken);

        Assert.Equal(inside, catalog.Sessions.Count);
        Assert.Equal(inside, catalog.Discovered);
        Assert.False(catalog.Capped);
        Assert.DoesNotContain(catalog.Sessions, session => session.Id == "older");
    }

    /// <summary>
    /// What earlier merges discarded lies beyond the history, so a horizon inside the
    /// history was kept whole and is not capped by it; a horizon reaching past the
    /// history is, because the store cannot say what it discarded back there.
    /// </summary>
    [Fact]
    public async Task Discards_beyond_the_history_only_cap_a_reading_that_reaches_past_it()
    {
        var source = new ReplicatedAgentSessionSource(
            new StubReplicatedStore(new ReplicatedSessions([SessionRecords.Entry(Laptop, lastActivityAt: Noon.AddDays(-1))], Dropped: 4)),
            new StubFeatureSettings(enabled: true),
            new FakeTimeProvider(Noon));

        var inside = await source.GetSessionsAsync(
            AgentSessionQuery.Since(Noon - ReplicatedSessionLimits.History),
            TestContext.Current.CancellationToken);

        var beyond = await source.GetSessionsAsync(
            AgentSessionQuery.Since(Noon - ReplicatedSessionLimits.History - TimeSpan.FromDays(1)),
            TestContext.Current.CancellationToken);

        Assert.False(inside.Capped);
        Assert.Equal(1, inside.Discovered);

        Assert.True(beyond.Capped);
        Assert.Equal(5, beyond.Discovered);
    }

    /// <summary>A source over a fixed set of records, read at
    /// <see cref="Noon"/> with the feature on.</summary>
    private static ReplicatedAgentSessionSource Source(params SessionRecordEntry[] entries) =>
        new(
            new InMemoryReplicatedSessionStore(entries),
            new StubFeatureSettings(enabled: true),
            new FakeTimeProvider(Noon));

    /// <summary>A store that answers with a fixed <see cref="ReplicatedSessions"/>,
    /// including a dropped count the in-memory one has no way to produce.</summary>
    private sealed class StubReplicatedStore(ReplicatedSessions current) : IReplicatedSessionStore
    {
        public event Action? Changed;

        public ReplicatedSessions Current { get; } = current;

        public string StorePath => "in memory";

        public void Save(IReadOnlyList<SessionRecordEntry> entries) => Changed?.Invoke();
    }
}
