using Backlog.SharedKernel.Handlers;
using System.Reflection;

using Backlog.Modules.Insights.Abstractions;
using Backlog.Modules.Insights.Abstractions.Insights;
using Backlog.Modules.Insights.Abstractions.Services;
using Backlog.Modules.Insights.Adapters.FileSystem;
using Backlog.Modules.Insights.Extensions;
using Backlog.Modules.Work.Contracts.Plans;
using Backlog.Modules.Work.Contracts.Plans.DataTransferObjects;
using Backlog.Modules.Work.Contracts.Plans.Services;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.Insights.Adapters.UnitTests.FileSystem;

/// <summary>
/// Requirement "The dashboard reads a plan completed by hand as finished"
/// (<c>.devbook/domain/work/requirements.plan.md</c>): the dashboard's plan outlook as the
/// Insights module reads it — its own verdict, through <see cref="ITaskInsights"/> as the
/// host composes it, over the roadmap adapter — with Work's roadmap, gathering and pace
/// faked at the adapter's ports. "Write the launch post" is planned from Monday 5 to Friday
/// 9 October 2026, and the dashboard is read on Monday 12 October.
/// </summary>
public sealed class PlanOutlookCompletedByHandTests
{
    private static readonly DateTimeOffset Monday12October = new(2026, 10, 12, 9, 0, 0, TimeSpan.Zero);

    private static readonly DateOnly Thursday8October = new(2026, 10, 8);

    [Fact]
    public async Task The_outlook_after_completing()
    {
        // Given "Write the launch post" gathers no task and was completed on Thursday 8 October
        var post = LaunchPost() with { CompletedOn = Thursday8October };
        var dashboard = Dashboard(post, gathered: RoadmapItemRollupDto.Empty);

        // When the person reads the dashboard's plan outlook
        var outlook = await dashboard.GetPlanAsync(new InsightsScope(Period: InsightsPeriod.FourWeeks), TestContext.Current.CancellationToken);

        // Then the plan reads Finished and landed on Thursday 8 October
        Assert.True(outlook.HasValue, outlook.Availability.Reason);
        var item = Assert.Single(outlook.Value!.Items);
        Assert.Equal("Write the launch post", item.Item.Title);
        Assert.Equal(PlanOutlook.Finished, item.Outlook);
        Assert.Equal(Thursday8October, item.ProjectedEnd);
    }

    [Fact]
    public async Task A_task_filed_after_completing()
    {
        // Given "Write the launch post" was completed on Thursday 8 October and an open task
        // was filed under it afterwards
        var post = LaunchPost() with { CompletedOn = Thursday8October };
        var openTask = new RoadmapGatheredLink(
            "draft", "Draft the post", 3, RollupOrigin.Tag, RoadmapProgress.Ready, DependsOn: [], RepositoryIds: []);
        var dashboard = Dashboard(post, gathered: new RoadmapItemRollupDto([openTask], []));

        // When the person reads the dashboard's plan outlook
        var outlook = await dashboard.GetPlanAsync(new InsightsScope(Period: InsightsPeriod.FourWeeks), TestContext.Current.CancellationToken);

        // Then the plan is not read as Finished, because its task is open
        Assert.True(outlook.HasValue, outlook.Availability.Reason);
        var item = Assert.Single(outlook.Value!.Items);
        Assert.NotEqual(PlanOutlook.Finished, item.Outlook);
        Assert.False(item.Item.IsFinished);
    }

    private static RoadmapItemDto LaunchPost() =>
        new(
            Guid.NewGuid(),
            "Write the launch post",
            new DateOnly(2026, 10, 5),
            new DateOnly(2026, 10, 9),
            PlanningPriority.Medium,
            [],
            Lane: null,
            TaskId: null,
            DependsOn: []);

    /// <summary>The tasks section as a host composes it: the module's
    /// <see cref="ITaskInsights"/> over the roadmap adapter, the adapter's Work ports
    /// answering with <paramref name="item"/> and what it gathered.</summary>
    private static ITaskInsights Dashboard(RoadmapItemDto item, RoadmapItemRollupDto gathered)
    {
        var clock = new FakeTimeProvider(Monday12October);
        clock.SetLocalTimeZone(TimeZoneInfo.Utc);

        var planning = Port<IQueryHandler<GetPlan.Query, RoadmapPlanDto>>.Answering(
            nameof(IQueryHandler<GetPlan.Query, RoadmapPlanDto>.Handle), Task.FromResult(new RoadmapPlanDto([item], [], [])));
        var pace = Port<IPlanningPace>.Answering(
            nameof(IPlanningPace.ReadAsync), Task.FromResult(new PlanningPacesDto(7m, null, null, null, PaceSource.Manual)));
        var velocity = Port<IPlanningVelocity>.Answering(
            nameof(IPlanningVelocity.ReadPacesInUseAsync),
            Task.FromResult(new PacesInUseDto(7m, new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase))));

        var services = new ServiceCollection();
        services.AddSingleton<TimeProvider>(clock);
        services.AddInsightsModule();
        services.AddSingleton<ICompletedTaskSource>(new NothingCompleted());
        services.AddSingleton<IPlanProgressSource>(
            new RoadmapPlanProgressSource(planning, new Gathered(item.Id, gathered), pace, velocity, clock));

        return services.BuildServiceProvider().CreateScope().ServiceProvider.GetRequiredService<ITaskInsights>();
    }

    private sealed class Gathered(Guid id, RoadmapItemRollupDto rollup) : IRoadmapItemRollup
    {
        public Task<RoadmapItemRollupDto> GatherAsync(RoadmapItemDto item, CancellationToken cancellationToken = default) =>
            Task.FromResult(rollup);

        public Task<IReadOnlyDictionary<Guid, RoadmapItemRollupDto>> GatherPlanAsync(
            RoadmapPlanDto plan,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyDictionary<Guid, RoadmapItemRollupDto>>(
                plan.Items.Where(item => item.Id == id).ToDictionary(item => item.Id, _ => rollup));
    }

    private sealed class NothingCompleted : ICompletedTaskSource
    {
        public Task<IReadOnlyList<CompletedTask>> GetCompletedAsync(DateOnly since, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<CompletedTask>>([]);
    }

    /// <summary>A port that answers the one member the adapter asks it, and fails a test
    /// that reaches for any other.</summary>
    public class Port<T> : DispatchProxy where T : class
    {
        private string _member = "";
        private object? _answer;

        public static T Answering(string member, object answer)
        {
            var port = Create<T, Port<T>>();
            var proxy = (Port<T>)(object)port;
            proxy._member = member;
            proxy._answer = answer;
            return port;
        }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
            targetMethod?.Name == _member
                ? _answer
                : throw new InvalidOperationException($"{typeof(T).Name}.{targetMethod?.Name} is not faked.");
    }
}
