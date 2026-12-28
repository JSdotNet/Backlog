using Backlog.Modules.Work.Contracts.Plans;
using Backlog.Modules.Work.Extensions;
using Backlog.Modules.Work.UI.Tasks;
using Backlog.Modules.Work.FileSystem;
using Backlog.Infrastructure.GitHub;
using Backlog.Infrastructure.Sqlite;
using Backlog.Modules.Work.Plans.Storage;
using Backlog.Modules.Work.Storage;
using Backlog.Modules.Work.Tasks.Storage;
using Backlog.Modules.Work.Tasks;
using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.Modules.Work.Tasks.Extensions;
using Backlog.Modules.Work.Plans;
using Backlog.Modules.Work.Contracts.Plans.DataTransferObjects;
using Backlog.Modules.Work.Contracts.Plans.Services;
using Backlog.Modules.Work.Plans.Extensions;
using Backlog.SharedKernel.Handlers;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Work.UnitTests.UI.Roadmap;

/// <summary>
/// Both hosts compose the roadmap/backlog use cases and the adapters that answer
/// what Roadmap asks of the world outside it. The two cross-context ones capture
/// services the modules register as
/// <c>Scoped</c> (the plan's and the Tasks handlers), so a
/// captive dependency — a singleton over a scoped service — makes the whole app
/// return HTTP 500 on the first render, even though every use-case unit test still
/// passes.
/// <para>
/// This builds the service provider the way a host does — with scope validation on —
/// exercising the real <see cref="WorkAdaptersRegistration.AddWorkAdapters"/>
/// and the real module registrations rather than a re-declared copy. If either
/// adapter is reintroduced as a singleton over a scoped dependency, either
/// <c>ValidateOnBuild</c> fails the build (type-based registration) or resolving the
/// adapter from a scope throws "Cannot resolve scoped service ... from root provider"
/// (factory registration) — the exact runtime fault QA hit.
/// </para>
/// </summary>
public sealed class RoadmapCrossContextAdapterScopeTests : IDisposable
{
    private readonly TemporaryDirectory _temp = new("backlog-scope-validation");

    private string _tempDir => _temp.Path;

    public void Dispose()
    {
        TestDatabases.Release(_tempDir);
        _temp.Dispose();
    }

    /// <summary>
    /// Composes the same graph both hosts do for the roadmap/backlog feature: the
    /// workspace root, the two rooted repositories the modules read through, both
    /// modules, and — the thing under guard — the shared cross-context adapter
    /// registration. Everything the hosts feed the adapters is real, so the test
    /// cannot pass against a registration the host would fail on.
    /// </summary>
    private ServiceProvider BuildHostLikeProvider()
    {
        var store = new WorkspaceSettingsStore(_tempDir, Path.Combine(_tempDir, "settings.json"));

        var services = new ServiceCollection();
        services.AddSingleton(store);
        services.AddSingleton<ITaskRepository>(_ => new RootedSqliteTaskRepository(() => store.RootDirectory));
        services.AddSingleton<ITaskReads>(_ => new SqliteTaskReads(() => store.RootDirectory));
        services.AddSingleton<IRoadmapPlanRepository>(_ => new RootedSqliteRoadmapPlanRepository(() => store.RootDirectory));
        services.AddSingleton<IPlanReads>(_ => new SqlitePlanReads(() => store.RootDirectory));
        // Both hosts register the GitHub settings store and then the Backlog
        // adapter over it, so Import can resolve a plan's `repo:` names. It is
        // here for the same reason everything else is: a graph missing it is not
        // the graph a host builds, and ValidateOnBuild would say so.
        services.AddSingleton(new GitHubSettingsStore(Path.Combine(_tempDir, "github", "github.json")));
        // The reader's pace, which IPlanningVelocity is answered over. Here for the
        // same reason the GitHub store is: a graph missing it is not the graph a
        // host builds, and ValidateOnBuild would say so.
        services.AddSingleton(new PlanningVelocitySettingsStore(Path.Combine(_tempDir, "velocity", "planning-velocity.json")));
        services.AddTasksAdapters();
        services.AddTasksModule();
        services.AddRoadmapModule();
        services.AddWorkJoins();
        services.AddWorkAdapters();

        // ValidateOnBuild turns a captive dependency into a build-time throw for the
        // type-based adapter; ValidateScopes turns it into a resolve-time throw for
        // the factory-based one. A host builds its provider the same way.
        return services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateScopes = true,
            ValidateOnBuild = true
        });
    }

    [Fact]
    public void The_host_provider_builds_with_scope_validation()
    {
        using var provider = BuildHostLikeProvider();

        Assert.NotNull(provider);
    }

    [Fact]
    public void The_cross_context_adapters_resolve_from_a_request_scope()
    {
        using var provider = BuildHostLikeProvider();

        using var scope = provider.CreateScope();

        var tagSource = scope.ServiceProvider.GetRequiredService<IRoadmapTagSource>();
        var rollup = scope.ServiceProvider.GetRequiredService<IRoadmapItemRollup>();
        var velocity = scope.ServiceProvider.GetRequiredService<IPlanningVelocitySettings>();
        var finished = scope.ServiceProvider.GetRequiredService<IRoadmapCompletedWork>();
        var importedPlans = scope.ServiceProvider.GetRequiredService<IImportedPlanSource>();
        var intake = scope.ServiceProvider.GetRequiredService<IRoadmapPlanIntake>();

        Assert.IsType<RoadmapPlanTagSource>(tagSource);
        Assert.IsType<RoadmapPlanIntake>(intake);
        Assert.IsType<RoadmapItemRollupService>(rollup);
        Assert.IsType<PlanningVelocitySource>(velocity);
        Assert.IsType<RoadmapCompletedWork>(finished);
        Assert.IsType<ImportedPlanSource>(importedPlans);
    }

    [Fact]
    public async Task A_roadmap_item_planned_in_one_scope_is_announced_by_the_tag_source_of_another()
    {
        // Roadmap Planning saves from its band's scope; the task list holds the tag
        // source from its own. The change has to cross, or the Goals view's attach
        // search offers the new item only after a reload.
        using var provider = BuildHostLikeProvider();
        using var listScope = provider.CreateScope();
        using var bandScope = provider.CreateScope();

        var tagSource = listScope.ServiceProvider.GetRequiredService<IRoadmapTagSource>();
        var announced = 0;
        tagSource.Changed += () => Interlocked.Increment(ref announced);

        var added = await new PlanCalls(bandScope.ServiceProvider).AddItemAsync(
            "QA472 stale",
            new DateOnly(2026, 10, 19),
            new DateOnly(2026, 10, 23),
            tag: "qa472-stale",
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.IsNotType<Failure>(added.Value);
        Assert.True(announced > 0);
        Assert.Contains("+qa472-stale", await tagSource.TagsInUseAsync(TestContext.Current.CancellationToken));
    }

    /// <summary>The plan filter chip's queue icon port reads where each plan is filed
    /// from the roadmap, in the item's own order and under its bare tag; this graph
    /// composes no plan queue, so it answers that the icon is not offered.</summary>
    [Fact]
    public async Task The_plan_filter_s_queue_port_reads_a_plan_s_repositories_from_the_roadmap()
    {
        using var provider = BuildHostLikeProvider();
        using var scope = provider.CreateScope();

        var added = Assert.IsType<Ok<RoadmapItemDto>>((await new PlanCalls(scope.ServiceProvider).AddItemAsync(
            "Plan session",
            new DateOnly(2026, 10, 19),
            new DateOnly(2026, 10, 23),
            repositoryAliases: ["tools", "backlog"],
            tag: "plan-session",
            cancellationToken: TestContext.Current.CancellationToken)).Value).Value;

        var port = scope.ServiceProvider.GetRequiredService<IPlanTagSessionRequests>();
        var repositories = await port.RepositoriesAsync(TestContext.Current.CancellationToken);

        Assert.IsType<RoadmapPlanTagSessionRequests>(port);
        Assert.False(port.IsOffered);
        // In the order the stored item names them, which is the order the roadmap's own
        // plan icon starts its session from.
        Assert.Equal(added.RepositoryAliases, repositories["plan-session"]);
        Assert.Equal(["backlog", "tools"], repositories["PLAN-SESSION"].Order(StringComparer.Ordinal));
        Assert.Empty(await port.OpenAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_host_without_agent_activity_still_resolves_the_actual_hours_and_states_none()
    {
        // This graph composes no Sessions activity, as a host without Sessions would
        // not; the axis still resolves the port, and it answers that the hours cannot
        // be stated rather than that nobody worked.
        using var provider = BuildHostLikeProvider();
        using var scope = provider.CreateScope();

        var hours = scope.ServiceProvider.GetRequiredService<IRoadmapActualHours>();

        Assert.IsType<RoadmapActualHours>(hours);
        Assert.Null(await hours.ReadAsync(
            new DateOnly(2026, 9, 28),
            new DateOnly(2026, 10, 4),
            TestContext.Current.CancellationToken));
    }

    [Fact]
    public void Roadmaps_own_import_command_resolves_in_the_host_graph()
    {
        // It asks for the reader's pace, which the module works out from what only
        // the cross-context adapters answer: the typed pace and the finished work.
        using var provider = BuildHostLikeProvider();
        using var scope = provider.CreateScope();

        object import = scope.ServiceProvider.GetRequiredService<
            ICommandHandler<ImportPlanItems.Command, Result<ImportPlanItems.Response>>>();
        while (import is IHandlerDecorator step) import = step.Inner; // the handler pipeline, local ADR 0085 §12

        Assert.IsType<ImportPlanItemsHandler>(import);
    }

    /// <summary>A plan import that outlives its window still asks the finished work, so what
    /// the window's scope handed out answers after that scope has ended.</summary>
    [Fact]
    public async Task The_finished_work_still_answers_after_its_scope_has_ended()
    {
        using var provider = BuildHostLikeProvider();
        await SeedAsync(provider, "# Count the ledger\n`task` `effort:3` `!done` `completed:2026-09-14`\n");

        IRoadmapCompletedWork finished;
        using (var window = provider.CreateScope()) finished = window.ServiceProvider.GetRequiredService<IRoadmapCompletedWork>();

        var completed = await finished.CompletedSinceAsync(new DateOnly(2026, 9, 1), TestContext.Current.CancellationToken);

        Assert.Equal([(new DateOnly(2026, 9, 14), 3)], completed.Select(entry => (entry.CompletedOn, entry.Effort)));
        Assert.Empty(finished.Repositories);
    }

    /// <summary>The same import gathers the plan's work through the rollup.</summary>
    [Fact]
    public async Task The_rollup_still_gathers_after_its_scope_has_ended()
    {
        using var provider = BuildHostLikeProvider();
        await SeedAsync(provider, "# Count the ledger\n`task` `+ledger`\n");
        var item = new RoadmapItemDto(Guid.NewGuid(), "Ledger", new DateOnly(2026, 9, 1), new DateOnly(2026, 9, 30),
            PlanningPriority.Medium, [], Lane: null, TaskId: null, DependsOn: [], Tag: "ledger");

        IRoadmapItemRollup rollup;
        using (var window = provider.CreateScope()) rollup = window.ServiceProvider.GetRequiredService<IRoadmapItemRollup>();

        var one = await rollup.GatherAsync(item, TestContext.Current.CancellationToken);
        var plan = await rollup.GatherPlanAsync(new RoadmapPlanDto([item], [], []), TestContext.Current.CancellationToken);

        Assert.Equal("Count the ledger", Assert.Single(one.BacklogEntries).Title);
        Assert.Equal("Count the ledger", Assert.Single(plan[item.Id].BacklogEntries).Title);
    }

    /// <summary>Puts a plan document's entries in the workspace the provider reads.</summary>
    private static async Task SeedAsync(ServiceProvider provider, string document)
    {
        var entries = TasksTestHost.EntriesFor(provider.GetRequiredService<WorkspaceSettingsStore>());
        var written = await entries.ImportPlanAsync(document, cancellationToken: TestContext.Current.CancellationToken);
        Assert.IsNotType<JSdotNet.Results.Error>(written.Value);
    }

    /// <summary>
    /// The backlog's plan import reaches the roadmap importer, which asks the pace,
    /// which counts finished work from the backlog, and gathers the plan's work through
    /// the rollup, which reads the backlog too. A backlog that came to need the importer
    /// would close that into a loop the container cannot see through its factories, and
    /// a scope resolving any of them would hang — so both ends are resolved here, in both
    /// orders, and the pace is read, under a deadline that turns a hang into a failure.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_roadmaps_pace_and_the_backlog_resolve_together_in_the_host_graph(bool backlogFirst)
    {
        using var provider = BuildHostLikeProvider();

        var resolved = Task.Run(async () =>
        {
            using var scope = provider.CreateScope();

            if (backlogFirst) Assert.NotNull(scope.ServiceProvider.GetRequiredService<IQueryHandler<ListTasks.Query, IReadOnlyList<TaskView>>>());

            var pace = scope.ServiceProvider.GetRequiredService<IPlanningPace>();
            Assert.NotNull(scope.ServiceProvider.GetRequiredService<IPlanningVelocity>());
            Assert.NotNull(scope.ServiceProvider.GetRequiredService<IQueryHandler<ListTasks.Query, IReadOnlyList<TaskView>>>());

            // The importer gathers the plan's work through the rollup, which reads the
            // backlog too.
            var rollup = scope.ServiceProvider.GetRequiredService<IRoadmapItemRollup>();
            Assert.Empty(await rollup.GatherPlanAsync(RoadmapPlanDto.Empty));

            return await pace.ReadAsync();
        });

        var paces = await resolved.WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);

        Assert.Equal(7m, paces.InUse);
    }

    /// <summary>
    /// A plan on My Day through the real join (local ADR 0097 §15): Tasks' port puts a plan
    /// tag no Roadmap Item carries on My Day, Roadmap Planning creates its item with the
    /// date, and the port reads the date back by the bare tag — then takes it off again.
    /// </summary>
    [Fact]
    public async Task Putting_a_new_plan_tag_on_My_Day_creates_its_roadmap_item_and_reads_the_date_back()
    {
        using var provider = BuildHostLikeProvider();
        using var scope = provider.CreateScope();
        var tags = scope.ServiceProvider.GetRequiredService<IRoadmapTagSource>();
        var planning = new PlanCalls(scope.ServiceProvider);
        var cancellation = TestContext.Current.CancellationToken;
        var day = new DateOnly(2026, 11, 25);

        Assert.True(await tags.SetPlanMyDayAsync("+lets-bbq-setup", day, cancellation));

        var item = Assert.Single((await planning.GetPlanAsync(cancellation)).Items);
        Assert.Equal("lets-bbq-setup", item.Tag);
        Assert.Equal(day, item.MyDayOn);
        Assert.Equal(["+lets-bbq-setup"], await tags.TagsInUseAsync(cancellation));
        Assert.Equal(day, (await tags.PlansOnMyDayAsync(cancellation))["LETS-BBQ-SETUP"]);

        Assert.True(await tags.SetPlanMyDayAsync("lets-bbq-setup", null, cancellation));

        Assert.Empty(await tags.PlansOnMyDayAsync(cancellation));
        Assert.Null(Assert.Single((await planning.GetPlanAsync(cancellation)).Items).MyDayOn);
    }
}
