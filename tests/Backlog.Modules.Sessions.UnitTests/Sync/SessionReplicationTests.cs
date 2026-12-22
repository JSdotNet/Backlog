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
using Backlog.Modules.Sync.Contracts.Services;

using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Sessions.UnitTests.Sync;

/// <summary>
/// The Sessions half of the session exchange (local ADR 0085 §11): which of this machine's
/// sessions the push may send and the record each goes as, where a pull's records are kept,
/// and the pane's republish over Sync's trigger. The exchange's own tests in Sync's suite drive
/// the same answer over a scripted wire.
/// </summary>
public sealed class SessionReplicationTests
{
    private static readonly DateTimeOffset Noon = new(2026, 9, 7, 12, 0, 0, TimeSpan.Zero);

    private static readonly Guid Laptop = Guid.Parse("33333333-3333-3333-3333-333333333333");

    /// <summary>
    /// A record from another environment is not this machine's to publish: only a session of
    /// local or recorded origin is listed (local ADR 0087 §6, the single-writer
    /// rule). The proof of <c>sessions.session-log.only-the-gathering-environment-writes-a-session-record</c>.
    /// </summary>
    [Fact]
    public async Task A_replicated_session_is_never_listed()
    {
        var replication = Replication(new StubSessionSource(
            AgentSessions.Local(id: "mine"),
            AgentSessions.Local(id: "recorded", origin: AgentSessionOrigin.Recorded),
            AgentSessions.Local(id: "theirs", origin: AgentSessionOrigin.Replicated)));

        var listed = await replication.ListChangedSinceAsync(DateTimeOffset.MinValue, TestContext.Current.CancellationToken);

        Assert.Equal(["mine", "recorded"], listed.Select(item => item.SessionId).Order());
    }

    /// <summary>Strictly after the watermark, oldest activity first, each carrying the local
    /// title and activity time the exchange logs and advances by beside the record it
    /// sends.</summary>
    [Fact]
    public async Task What_moved_after_the_watermark_is_listed_oldest_first_with_its_title_and_stamp()
    {
        var replication = Replication(new StubSessionSource(
            AgentSessions.Local(id: "later", title: "Later", lastActivityAt: Noon.AddMinutes(10)),
            AgentSessions.Local(id: "at-the-watermark", lastActivityAt: Noon),
            AgentSessions.Local(id: "sooner", title: "Sooner", lastActivityAt: Noon.AddMinutes(5))));

        var listed = await replication.ListChangedSinceAsync(Noon, TestContext.Current.CancellationToken);

        Assert.Equal(["sooner", "later"], listed.Select(item => item.SessionId));
        Assert.Equal(["Sooner", "Later"], listed.Select(item => item.Title));
        Assert.Equal([Noon.AddMinutes(5), Noon.AddMinutes(10)], listed.Select(item => item.LastActivityAt));
        Assert.All(listed, item => Assert.Equal(item.SessionId, item.Record.SessionId));
    }

    /// <summary>Nothing pending lists nothing and reads no activity, because the transcripts are
    /// the expensive read.</summary>
    [Fact]
    public async Task Nothing_pending_lists_nothing_and_reads_no_activity()
    {
        var activity = new StubAgentActivitySource();
        var replication = Replication(new StubSessionSource(), activity: activity);

        var listed = await replication.ListChangedSinceAsync(Noon, TestContext.Current.CancellationToken);

        Assert.Empty(listed);
        Assert.Empty(activity.Asked);
    }

    /// <summary>A pull's records go to the store in the one write they arrived in.</summary>
    [Fact]
    public void A_pulls_records_are_kept_in_one_write()
    {
        var replica = new InMemoryReplicatedSessionStore();
        var replication = Replication(new StubSessionSource(), replica);

        replication.Keep([SessionRecords.Entry(Laptop, sessionId: "one"), SessionRecords.Entry(Laptop, sessionId: "two")]);

        Assert.Equal(["one", "two"], Assert.Single(replica.Saved).Select(entry => entry.Record.SessionId));
    }

    /// <summary>The pane's update button reaches the loop through Sync's trigger, and answers
    /// what the trigger answered.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_publisher_asks_the_trigger_and_answers_what_it_said(bool syncOn)
    {
        var trigger = new RecordingTrigger(syncOn);

        Assert.Equal(syncOn, new SessionRecordPublisher(trigger).RepublishAll());
        Assert.Equal(1, trigger.Asked);
    }

    /// <summary>A head that composed no session exchange has no trigger: nothing travels, and the
    /// pane is told so.</summary>
    [Fact]
    public void Without_a_trigger_the_publisher_answers_that_sync_is_not_there() =>
        Assert.False(new SessionRecordPublisher(trigger: null).RepublishAll());

    /// <summary>
    /// <c>AddSessionsSync</c> registers the port, the store under the file name it has always
    /// had, the publisher, and both replicated sources keyed beside the composites — once each,
    /// keeping what a host registered first.
    /// </summary>
    [Fact]
    public void AddSessionsSync_registers_the_port_the_store_and_the_publisher_once()
    {
        var folder = Path.Combine(Path.GetTempPath(), $"backlog-sessions-sync-{Guid.NewGuid():N}");
        var services = new ServiceCollection();
        services.AddSingleton<IAgentSessionSource>(new StubSessionSource());
        services.AddSingleton<IAppFeatureSettings>(new StubFeatureSettings(enabled: true));

        services.AddSessionsSync(folder);
        services.AddSessionsSync(folder);

        try
        {
            using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true });

            Assert.IsType<SessionReplication>(provider.GetRequiredService<ISessionReplication>());
            Assert.Equal(
                Path.Combine(folder, "replicated-sessions.json"),
                provider.GetRequiredService<IReplicatedSessionStore>().StorePath);
            Assert.False(provider.GetRequiredService<ISessionRecordPublisher>().RepublishAll());
            Assert.Single(services, descriptor => descriptor.ServiceType == typeof(ISessionReplication));
            Assert.Single(provider.GetKeyedServices<IAgentSessionSource>(KeyedService.AnyKey).OfType<ReplicatedAgentSessionSource>());
            Assert.Single(provider.GetKeyedServices<IAgentActivitySource>(KeyedService.AnyKey).OfType<ReplicatedAgentActivitySource>());
        }
        finally
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        }
    }

    private static SessionReplication Replication(
        StubSessionSource sessions,
        InMemoryReplicatedSessionStore? replica = null,
        IAgentActivitySource? activity = null) =>
        new(sessions, new StubSessionRepositoryAliases(), replica ?? new InMemoryReplicatedSessionStore(), activity);

    private sealed class RecordingTrigger(bool answer) : ISessionSyncTrigger
    {
        public int Asked { get; private set; }

        public bool RepublishAll()
        {
            Asked++;
            return answer;
        }
    }
}
