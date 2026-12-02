using Backlog.Modules.Inbox.Adapters;
using Backlog.Modules.Inbox.Adapters.FileSystem;
using Backlog.Modules.Work.Adapters;
using Backlog.Modules.Work.Adapters.FileSystem;
using Backlog.Infrastructure.GitHub;
using Backlog.Modules.Inbox.Adapters.Sqlite;
using Backlog.Modules.Work.Adapters.Sqlite;
using Backlog.Modules.Inbox.Abstractions;
using Backlog.Modules.Inbox.Abstractions.Services;
using Backlog.Modules.Inbox.DomainModels;
using Backlog.Modules.Inbox.Features.ReturnToInbox;
using Backlog.Modules.Work.Abstractions.Plans.DataTransferObjects;
using Backlog.Modules.Work.Abstractions.Plans.Services;
using Backlog.Modules.Work.Abstractions.Tasks;
using Backlog.Modules.Work.Abstractions.Tasks.Services;
using Backlog.Modules.Work.Extensions;
using Backlog.Modules.Work.Plans;
using Backlog.Modules.Work.Plans.Extensions;
using Backlog.SharedKernel.Results;
using Backlog.Tests;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// Taking a route back when the backlog refuses one of its entries' deletes as stale
/// (<c>tasks.stale_write</c>: somebody saved it since the undo's check): the undo answers
/// that refusal as it came and the item stays routed to its entries, so nothing reads as
/// taken back that was not. The Inbox command runs over the real backlog target and the
/// real inbox store, and for Create plan's undo over the real roadmap; only the Tasks port
/// is a double, the one that can be told to refuse.
/// </summary>
public sealed class ReturnToInboxStaleDeleteTests : IDisposable
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly TemporaryDirectory _temp = new("return-to-inbox-stale-delete");

    public void Dispose()
    {
        TestDatabases.Release(_temp.Path);
        _temp.Dispose();
    }

    [Fact]
    public async Task A_stale_task_delete_is_answered_as_it_came_and_the_item_stays_routed()
    {
        var tasks = new RecordingTaskItems { RefuseDeletesWith = StaleTaskWrites.StaleWrite };
        var entry = Guid.NewGuid();
        tasks.Held.Add((entry, "Routed entry"));
        var store = new SqliteInboxRepository(_temp.Path);
        var item = await RoutedAsync(store, "Routed thought", entry);

        using var services = Target(tasks);
        using var scope = services.CreateScope();
        var target = scope.ServiceProvider.GetRequiredService<IInboxBacklogTarget>();

        var result = await new ReturnToInboxCommandHandler(store, target, TimeProvider.System)
            .Handle(new ReturnToInboxCommand(item.Id, DeleteTasks: true), Ct);

        var refusal = Assert.IsType<Error>(result.Value);
        Assert.Equal(TaskEntryErrorCodes.StaleWrite, refusal.Code);
        Assert.Equal([entry], tasks.Deletes);
        await AssertStillRoutedAsync(store, item.Id, [entry]);
    }

    /// <summary>Create plan's undo, refused on its second entry: the first is gone, so the
    /// item stays routed to both for a retry to finish, and the Roadmap Item the plan laid
    /// out stays, because the plan is not taken back until every entry is.</summary>
    [Fact]
    public async Task A_stale_delete_midway_through_a_plans_undo_keeps_the_item_routed_and_the_roadmap_item()
    {
        const string Title = "Plan the journal";
        var tasks = new RecordingTaskItems { RefuseDeletesWith = StaleTaskWrites.StaleWrite, DeletesBeforeRefusing = 1 };
        Guid first = Guid.NewGuid(), second = Guid.NewGuid();
        tasks.Held.Add((first, "First step"));
        tasks.Held.Add((second, "Second step"));
        var store = new SqliteInboxRepository(_temp.Path);
        var item = await RoutedAsync(store, Title, first, second);

        using var services = Target(tasks, withRoadmap: true);
        using var scope = services.CreateScope();
        var roadmap = scope.ServiceProvider.GetRequiredService<IRoadmapPlanning>();
        var tag = InboxPlanTag.For(Title, item.Id);
        var laidOut = await roadmap.ImportPlanItemsAsync(
            [new PlanImportEntryDto(Title, tag, KnowledgeRefs: ["#brain:projects/plan-the-journal.md"])],
            [new PlanTagEffortDto(tag, 5, 0)],
            cancellationToken: Ct);
        var roadmapItem = Assert.Single(Assert.IsType<Ok<PlanImportResultDto>>(laidOut.Value).Value.Created);
        var target = scope.ServiceProvider.GetRequiredService<IInboxBacklogTarget>();

        var result = await new ReturnToInboxCommandHandler(store, target, TimeProvider.System)
            .Handle(new ReturnToInboxCommand(item.Id, DeleteTasks: true, TakeBackPlan: true), Ct);

        var refusal = Assert.IsType<Error>(result.Value);
        Assert.Equal(TaskEntryErrorCodes.StaleWrite, refusal.Code);
        Assert.Equal([first, second], tasks.Deletes);
        await AssertStillRoutedAsync(store, item.Id, [first, second]);
        Assert.Equal(roadmapItem.Id, Assert.Single((await roadmap.GetPlanAsync(Ct)).Items).Id);
    }

    /// <summary>An item routed to <paramref name="entries"/>, stored.</summary>
    private static async Task<InboxItem> RoutedAsync(SqliteInboxRepository store, string title, params Guid[] entries)
    {
        var item = InboxItem.Capture(
            title,
            new InboxSource(InboxEnumMap.ManualChannel, null),
            sourceUrl: null,
            ContentKind.Text,
            DateTimeOffset.UtcNow,
            DateTimeOffset.UtcNow,
            replicaBacked: false);
        item.RouteToBacklog(entries, [], DateTimeOffset.UtcNow);
        await store.SaveAsync(item, Ct);

        return item;
    }

    private static async Task AssertStillRoutedAsync(SqliteInboxRepository store, Guid id, IReadOnlyList<Guid> entries)
    {
        var stored = await store.GetAsync(id, Ct);
        Assert.NotNull(stored);
        Assert.True(stored.IsRouted);
        Assert.Equal(entries, stored.Routing!.TaskIds);
    }

    /// <summary>The backlog target as the hosts compose it, over the given Tasks port, and
    /// with <paramref name="withRoadmap"/> over the real roadmap in this test's folder.</summary>
    private ServiceProvider Target(ITaskItems tasks, bool withRoadmap = false)
    {
        var services = new ServiceCollection();
        services.AddSingleton(tasks);
        services.AddSingleton<IRepositoryDirectory>(new NoRepositories());
        if (withRoadmap)
        {
            var settings = new WorkspaceSettingsStore(_temp.Path, _temp.Combine("settings.json"));
            services.AddSingleton(settings);
            services.AddSingleton<IRoadmapPlanRepository>(_ => new RootedSqliteRoadmapPlanRepository(() => settings.RootDirectory));
            services.AddSingleton(new GitHubSettingsStore(_temp.Combine("github", "github.json")));
            services.AddSingleton(new PlanningVelocitySettingsStore(_temp.Combine("velocity", "planning-velocity.json")));
            services.AddRoadmapModule();
            services.AddWorkAdapters();
            services.AddWorkJoins();
        }

        services.AddInboxAdapters(ServiceLifetime.Scoped);
        // The Foundry adapters AddInboxAdapters brings need clients this test composes none of.
        services.RemoveAll<IInboxPlanDrafter>();
        services.RemoveAll<IInboxTriageAdvisor>();
        services.RemoveAll<IInboxRecordingTranscriber>();

        return services.BuildServiceProvider();
    }

    private sealed class NoRepositories : IRepositoryDirectory
    {
        public IReadOnlyList<TasksRepositoryRef> Repositories { get; } = [];

        public TasksRepositoryRef? Resolve(string name) => null;

        public Result<TasksRepositoryRef> Register(string name) => throw new NotSupportedException();
    }
}
