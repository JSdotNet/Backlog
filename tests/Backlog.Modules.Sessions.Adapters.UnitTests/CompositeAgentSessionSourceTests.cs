using Backlog.Modules.Sync.Adapters;
using Backlog.Modules.Sync.Adapters.Extensions;
using Backlog.Modules.Sessions.Abstractions;
using Backlog.Modules.Sessions.Adapters.Sync;
using Backlog.SharedKernel;

using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Sessions.Adapters.UnitTests;

/// <summary>
/// The merge that puts this machine's sessions and the other environments' in one
/// list, and the composition that makes both consumers get it without asking.
/// <para>
/// The failure this file is about is a list that reads as complete and is not.
/// Every source here answers with a catalog that says how much it left out, and the
/// merge is the one place those numbers can be quietly rounded down — after which
/// the pane has nothing left to say "and 640 more" with.
/// </para>
/// </summary>
public sealed class CompositeAgentSessionSourceTests
{
    private static readonly DateTimeOffset Noon = new(2026, 9, 7, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Every_sources_sessions_are_in_the_list()
    {
        var composite = new CompositeAgentSessionSource(
        [
            new StubSource(new AgentSessionCatalog([Session("local")], [], 1)),
            new StubSource(new AgentSessionCatalog([Session("remote")], [], 1))
        ]);

        var catalog = await composite.GetSessionsAsync(TestContext.Current.CancellationToken);

        Assert.Equal(["local", "remote"], catalog.Sessions.Select(session => session.Id));
    }

    /// <summary>
    /// <c>Discovered</c> is the sum, so a capped source keeps the merged list
    /// visibly capped. Taking the maximum, or counting only what was returned, would
    /// each turn a truncated list into what reads as the whole history — which is
    /// the one thing <c>AgentSessionCatalog.Discovered</c> exists to prevent, and
    /// what the pane's "say how much was left out" rule stands on.
    /// </summary>
    [Fact]
    public async Task Discovered_is_the_sum_so_a_capped_list_stays_capped()
    {
        var composite = new CompositeAgentSessionSource(
        [
            new StubSource(new AgentSessionCatalog([Session("local")], [], 842)),
            new StubSource(new AgentSessionCatalog([Session("remote")], [], 3))
        ]);

        var catalog = await composite.GetSessionsAsync(TestContext.Current.CancellationToken);

        Assert.Equal(845, catalog.Discovered);
        Assert.True(catalog.Capped);
    }

    /// <summary>
    /// A session this machine can still read from its transcript is answered once,
    /// by that reading, and the record it pushed of the same session is dropped from
    /// the list and from the count. A record with no local reading beside it — its
    /// transcript cleaned away — is the answer, and stays.
    /// </summary>
    [Fact]
    public async Task A_local_reading_wins_over_the_record_of_the_same_session()
    {
        var composite = new CompositeAgentSessionSource(
        [
            new StubSource(new AgentSessionCatalog([Session("both")], [], 1)),
            new StubSource(new AgentSessionCatalog(
                [
                    Session("both") with { Origin = AgentSessionOrigin.Replicated, Title = "the record" },
                    Session("archived") with { Origin = AgentSessionOrigin.Replicated }
                ],
                [],
                2))
        ]);

        var catalog = await composite.GetSessionsAsync(TestContext.Current.CancellationToken);

        Assert.Equal(["both", "archived"], catalog.Sessions.Select(session => session.Id));
        Assert.Equal(AgentSessionOrigin.Local, catalog.Sessions[0].Origin);
        Assert.Equal(2, catalog.Discovered);
    }

    /// <summary>
    /// The same query reaches every source. A horizon reading answered by one source
    /// as a horizon and by the other as its capped inventory would be a fleet count
    /// right for this machine and a page size for every other.
    /// </summary>
    [Fact]
    public async Task The_query_is_handed_to_every_source_unchanged()
    {
        var local = new StubSource(AgentSessionCatalog.Empty);
        var remote = new StubSource(AgentSessionCatalog.Empty);
        var composite = new CompositeAgentSessionSource([local, remote]);
        var query = AgentSessionQuery.Since(Noon.AddDays(-84));

        _ = await composite.GetSessionsAsync(query, TestContext.Current.CancellationToken);

        Assert.Same(query, Assert.Single(local.Queries));
        Assert.Same(query, Assert.Single(remote.Queries));
    }

    /// <summary>
    /// <c>Unreadable</c> is the union, so a folder one source could not read is
    /// still named after the merge. Dropping it because the other source answered
    /// would present half a picture as the whole one.
    /// </summary>
    [Fact]
    public async Task Unreadable_is_the_union_and_names_each_source_once()
    {
        var composite = new CompositeAgentSessionSource(
        [
            new StubSource(new AgentSessionCatalog([], ["Claude", "Copilot"], 0)),
            new StubSource(new AgentSessionCatalog([], ["Copilot"], 0))
        ]);

        var catalog = await composite.GetSessionsAsync(TestContext.Current.CancellationToken);

        Assert.Equal(["Claude", "Copilot"], catalog.Unreadable);
    }

    /// <summary>A host that composed one source gets a composite of one, which
    /// behaves exactly as that source did. That is what lets the merged registration
    /// be unconditional rather than something a host has to opt into.</summary>
    [Fact]
    public async Task A_single_source_is_answered_unchanged()
    {
        var only = new AgentSessionCatalog([Session("local")], ["Copilot"], 12);

        var catalog = await new CompositeAgentSessionSource([new StubSource(only)])
            .GetSessionsAsync(TestContext.Current.CancellationToken);

        Assert.Equal(only.Sessions.Select(session => session.Id), catalog.Sessions.Select(session => session.Id));
        Assert.Equal(only.Unreadable, catalog.Unreadable);
        Assert.Equal(only.Discovered, catalog.Discovered);
    }

    /// <summary>
    /// The desktop app's facts are this machine's reading of its own disk, so only a
    /// Local answer carries them. A Recorded or Replicated answer never does, whatever
    /// a source handed in — and where the Local reading of a session is there, it is
    /// the answer, and its facts are kept.
    /// </summary>
    [Fact]
    public async Task Only_a_local_answer_carries_the_desktop_record()
    {
        var composite = new CompositeAgentSessionSource(
        [
            new StubSource(new AgentSessionCatalog(
                [Session("both") with { Archived = false, ScheduledTask = "nightly-sweep", DesktopTitle = "Sidebar name", DesktopSessionId = "local_1" }],
                [],
                1)),
            new StubSource(new AgentSessionCatalog(
                [
                    Session("both") with { Origin = AgentSessionOrigin.Recorded, Archived = true },
                    Session("recorded") with { Origin = AgentSessionOrigin.Recorded, Archived = false, ScheduledTask = "nightly-sweep", DesktopTitle = "Sidebar name", DesktopSessionId = "local_2" },
                    Session("replicated") with { Origin = AgentSessionOrigin.Replicated, Archived = false, ScheduledTask = "nightly-sweep", DesktopTitle = "Sidebar name", DesktopSessionId = "local_3" },
                    Session("parented") with { Origin = AgentSessionOrigin.Recorded, ParentDesktopTitle = "+tag:execute-plan" }
                ],
                [],
                4))
        ]);

        var catalog = await composite.GetSessionsAsync(TestContext.Current.CancellationToken);

        Assert.Equal(
            ["both False nightly-sweep Sidebar name local_1 ", "recorded     ", "replicated     ", "parented     "],
            catalog.Sessions.Select(session => $"{session.Id} {session.Archived} {session.ScheduledTask} {session.DesktopTitle} {session.DesktopSessionId} {session.ParentDesktopTitle}"));
    }

    /// <summary>The context reading is this machine's reading of its own transcript: a Local
    /// answer keeps it, a Recorded or Replicated one never carries it.</summary>
    [Fact]
    public async Task Only_a_local_answer_carries_the_context_reading()
    {
        var reading = new AgentSessionContext(1_000, 2_000) { Compactions = 1 };
        var composite = new CompositeAgentSessionSource(
        [
            new StubSource(new AgentSessionCatalog([Session("local") with { Context = reading }], [], 1)),
            new StubSource(new AgentSessionCatalog(
                [
                    Session("recorded") with { Origin = AgentSessionOrigin.Recorded, Context = reading },
                    Session("replicated") with { Origin = AgentSessionOrigin.Replicated, Context = reading }
                ],
                [],
                2))
        ]);

        var catalog = await composite.GetSessionsAsync(TestContext.Current.CancellationToken);

        Assert.Equal(reading, Assert.Single(catalog.Sessions, session => session.Id == "local").Context);
        Assert.Null(Assert.Single(catalog.Sessions, session => session.Id == "recorded").Context);
        Assert.Null(Assert.Single(catalog.Sessions, session => session.Id == "replicated").Context);
    }

    /// <summary>The local reading's count of open sessions listed past its cap reaches
    /// the merged catalog, so the surface can still say what the list holds.</summary>
    [Fact]
    public async Task The_open_sessions_past_the_cap_are_still_counted_after_the_merge()
    {
        var composite = new CompositeAgentSessionSource(
        [
            new StubSource(new AgentSessionCatalog(
                [Session("recent"), Session("open-old") with { Archived = false }],
                [],
                5) { OpenBeyondCap = 1 }),
            new StubSource(new AgentSessionCatalog(
                [Session("recent") with { Origin = AgentSessionOrigin.Recorded }],
                [],
                1))
        ]);

        var catalog = await composite.GetSessionsAsync(TestContext.Current.CancellationToken);

        Assert.Equal(1, catalog.OpenBeyondCap);
    }

    // --- Composition -----------------------------------------------------------

    /// <summary>
    /// The local readers alone. A host that never composed session replication asks
    /// for the port and gets a merged source of one, so nothing about the pane
    /// changed for it.
    /// </summary>
    [Fact]
    public void A_host_with_only_the_readers_still_resolves_the_port()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IDeviceIdentitySource>(new StubDeviceIdentity());
        services.AddAgentSessionSource();

        using var provider = services.BuildServiceProvider();

        Assert.NotNull(provider.GetRequiredService<IAgentSessionSource>());
        Assert.Equal(2, provider.GetKeyedServices<IAgentSessionSource>(KeyedService.AnyKey).Count());
        Assert.Contains(provider.GetKeyedServices<IAgentSessionSource>(KeyedService.AnyKey), source => source is RecordedAgentSessionSource);
    }

    /// <summary>
    /// <strong>Both consumers get the merge automatically.</strong> Adding session
    /// replication contributes a second keyed source and nothing else changes: the
    /// unkeyed port every screen injects is the composite, so <c>SessionsPane</c>
    /// and the Dashboard's <c>AgentSessionAssistantSessionSource</c> both see the
    /// other machines' sessions without a line of their own.
    /// <para>
    /// The two registration calls are made in the order a host makes them, and the
    /// order is deliberately the wrong way round here: session replication is added
    /// before the readers it merges with, because a composition that only worked one
    /// way round would be a line-ordering trap nothing else would catch.
    /// </para>
    /// </summary>
    [Fact]
    public void Adding_session_replication_contributes_a_second_source_in_either_order()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IDeviceIdentitySource>(new StubDeviceIdentity());
        services.AddSingleton<IAppFeatureSettings>(new StubFeatures());
        services.AddSingleton<IDeviceCredentialStore>(new InMemoryDeviceCredentialStore());
        services.AddSyncClient(new Uri("https://sync.example"));
        services.AddSessionSyncClient(new Uri("https://sync.example"));
        var folder = Path.Combine(Path.GetTempPath(), $"backlog-session-sync-{Guid.NewGuid():N}");
        services.AddSessionSyncStores(folder);
        services.AddSessionsSync(folder);
        services.AddAgentSessionSource();

        using var provider = services.BuildServiceProvider();

        var contributors = provider.GetKeyedServices<IAgentSessionSource>(KeyedService.AnyKey).ToList();

        Assert.Equal(3, contributors.Count);
        Assert.Contains(contributors, source => source is ReplicatedAgentSessionSource);
        // The composite, behind the watcher that notices a session end on every reading,
        // and the question relay read in last.
        Assert.IsType<WaitingSessionSource>(provider.GetRequiredService<IAgentSessionSource>());
    }

    private static AgentSession Session(string id) =>
        new(
            id,
            AgentSessionKind.Claude,
            "11111111-1111-1111-1111-111111111111",
            "Workshop PC",
            "A session",
            string.Empty,
            null,
            null,
            null,
            Noon,
            AgentSessionState.Running,
            null,
            AgentSessionOrigin.Local);

    // Differs from StubSessionSource: answers a whole catalog as given, capped or not.
    private sealed class StubSource(AgentSessionCatalog catalog) : IAgentSessionSource
    {
        public List<AgentSessionQuery> Queries { get; } = [];

        public Task<AgentSessionCatalog> GetSessionsAsync(AgentSessionQuery query, CancellationToken cancellationToken = default)
        {
            Queries.Add(query);

            return Task.FromResult(catalog);
        }

        public Task<AgentSessionCatalog> GetSessionsAsync(CancellationToken cancellationToken = default) =>
            GetSessionsAsync(AgentSessionQuery.Newest, cancellationToken);
    }

    private sealed class StubFeatures : IAppFeatureSettings
    {
        public event Action? Changed;

        public AppFeatureSettings Current { get; } = new();

        public string SettingsPath => "in memory";

        public bool IsEnabled(string key) => true;

        public string? SetEnabled(string key, bool enabled)
        {
            Changed?.Invoke();
            return null;
        }
    }
}
