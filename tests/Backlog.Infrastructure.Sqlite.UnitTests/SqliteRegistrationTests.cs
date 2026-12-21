using Backlog.Modules.Events.Adapters.Sqlite;
using Backlog.Modules.Inbox.Adapters.Sqlite;
using Backlog.Modules.Work.Goals.Storage;
using Backlog.Modules.Work.Plans.Storage;
using Backlog.Modules.Work.Storage;
using Backlog.Modules.Work.Tasks.Storage;
using Backlog.Modules.Events;
using Backlog.Modules.Inbox;
using Backlog.Modules.Work.Goals;
using Backlog.Modules.Work.Plans;
using Backlog.Modules.Work.Tasks;
using Backlog.Modules.Work.Tasks.Services;
using Microsoft.Extensions.DependencyInjection;
using Backlog.Modules.Notifications.Adapters.Sqlite;

namespace Backlog.Infrastructure.Sqlite.UnitTests;

/// <summary>
/// What a host gets for calling <c>AddSqlite()</c>: the three stores in
/// <c>backlog.db</c>, each a singleton rooted at the folder the host names, and
/// one instance behind every port a store answers so two ports can never follow
/// two different roots.
/// </summary>
public sealed class SqliteRegistrationTests
{
    [Fact]
    public void The_task_repository_is_a_singleton_rooted_where_the_host_says()
    {
        var root = Path.Combine(Path.GetTempPath(), "backlog-sqlite-registration", Guid.NewGuid().ToString("N"));
        var services = new ServiceCollection();
        services.AddBacklogSqlite(_ => root);

        var descriptor = Assert.Single(services, d => d.ServiceType == typeof(ITaskRepository));
        Assert.Equal(ServiceLifetime.Singleton, descriptor.Lifetime);

        using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });

        // The module's signalled repository over the SQLite store: the adapter stores, the module announces.
        var signalled = Assert.IsType<SignalledTaskRepository>(provider.GetRequiredService<ITaskRepository>());
        Assert.IsType<RootedSqliteTaskRepository>(signalled.Store);
    }

    [Fact]
    public void One_roadmap_store_answers_both_of_its_ports()
    {
        var services = new ServiceCollection();
        services.AddBacklogSqlite(_ => Path.GetTempPath());

        Assert.All(
            services.Where(d => d.ServiceType == typeof(IRoadmapPlanRepository)
                || d.ServiceType == typeof(IRoadmapReplicaStore)
                || d.ServiceType == typeof(RootedSqliteRoadmapPlanRepository)),
            d => Assert.Equal(ServiceLifetime.Singleton, d.Lifetime));

        using var provider = services.BuildServiceProvider();

        var store = provider.GetRequiredService<RootedSqliteRoadmapPlanRepository>();
        Assert.Same(store, provider.GetRequiredService<IRoadmapPlanRepository>());
        Assert.Same(store, provider.GetRequiredService<IRoadmapReplicaStore>());
    }

    [Fact]
    public void One_inbox_store_answers_both_of_its_ports()
    {
        var services = new ServiceCollection();
        services.AddBacklogSqlite(_ => Path.GetTempPath());

        Assert.All(
            services.Where(d => d.ServiceType == typeof(IInboxItemRepository)
                || d.ServiceType == typeof(IInboxOrganizerRepository)
                || d.ServiceType == typeof(RootedSqliteInboxRepository)),
            d => Assert.Equal(ServiceLifetime.Singleton, d.Lifetime));

        using var provider = services.BuildServiceProvider();

        var store = provider.GetRequiredService<RootedSqliteInboxRepository>();
        Assert.Same(store, provider.GetRequiredService<IInboxItemRepository>());
        Assert.Same(store, provider.GetRequiredService<IInboxOrganizerRepository>());
    }

    [Fact]
    public void One_goal_store_answers_both_of_its_ports()
    {
        var services = new ServiceCollection();
        services.AddBacklogSqlite(_ => Path.GetTempPath());

        Assert.All(
            services.Where(d => d.ServiceType == typeof(IGoalRepository)
                || d.ServiceType == typeof(IGoalReplicaStore)
                || d.ServiceType == typeof(RootedSqliteGoalRepository)),
            d => Assert.Equal(ServiceLifetime.Singleton, d.Lifetime));

        using var provider = services.BuildServiceProvider();

        var store = provider.GetRequiredService<RootedSqliteGoalRepository>();
        Assert.Same(store, provider.GetRequiredService<IGoalRepository>());
        Assert.Same(store, provider.GetRequiredService<IGoalReplicaStore>());
    }

    [Fact]
    public void One_impediment_store_answers_both_of_its_ports()
    {
        var services = new ServiceCollection();
        services.AddBacklogSqlite(_ => Path.GetTempPath());

        Assert.All(
            services.Where(d => d.ServiceType == typeof(IImpedimentRepository)
                || d.ServiceType == typeof(IImpedimentReplicaStore)
                || d.ServiceType == typeof(RootedSqliteImpedimentRepository)),
            d => Assert.Equal(ServiceLifetime.Singleton, d.Lifetime));

        using var provider = services.BuildServiceProvider();

        var store = provider.GetRequiredService<RootedSqliteImpedimentRepository>();
        Assert.Same(store, provider.GetRequiredService<IImpedimentRepository>());
        Assert.Same(store, provider.GetRequiredService<IImpedimentReplicaStore>());
    }

    [Fact]
    public void The_notification_store_is_one_rooted_singleton()
    {
        var services = new ServiceCollection();
        services.AddBacklogSqlite(_ => Path.GetTempPath());

        var descriptor = Assert.Single(services, d => d.ServiceType == typeof(Backlog.Modules.Notifications.INotificationRepository));
        Assert.Equal(ServiceLifetime.Singleton, descriptor.Lifetime);

        using var provider = services.BuildServiceProvider();

        var store = provider.GetRequiredService<Backlog.Modules.Notifications.INotificationRepository>();
        Assert.IsType<Backlog.Modules.Notifications.Adapters.Sqlite.RootedSqliteNotificationRepository>(store);
        Assert.Same(store, provider.GetRequiredService<Backlog.Modules.Notifications.INotificationRepository>());
    }

    /// <summary>Events' two owned documents (local ADR 0101 §2): each port one rooted
    /// singleton, the same instance on every resolve.</summary>
    [Fact]
    public void The_knowledge_event_and_event_series_stores_are_each_one_rooted_singleton()
    {
        var services = new ServiceCollection();
        services.AddBacklogSqlite(_ => Path.GetTempPath());

        Assert.Equal(ServiceLifetime.Singleton, Assert.Single(services, d => d.ServiceType == typeof(IKnowledgeEventRepository)).Lifetime);
        Assert.Equal(ServiceLifetime.Singleton, Assert.Single(services, d => d.ServiceType == typeof(IEventSeriesRepository)).Lifetime);

        using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });

        var events = provider.GetRequiredService<IKnowledgeEventRepository>();
        var series = provider.GetRequiredService<IEventSeriesRepository>();
        Assert.IsType<RootedSqliteKnowledgeEventRepository>(events);
        Assert.IsType<RootedSqliteEventSeriesRepository>(series);
        Assert.Same(events, provider.GetRequiredService<IKnowledgeEventRepository>());
        Assert.Same(series, provider.GetRequiredService<IEventSeriesRepository>());
    }
}
