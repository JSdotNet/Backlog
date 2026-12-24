using Backlog.Modules.Work.Contracts.Plans;
using Backlog.Modules.Work.Contracts.Plans.Services;
using Backlog.Modules.Work.Plans;
using Backlog.Modules.Work.Plans.Domain;
using Backlog.Modules.Work.Plans.Extensions;
using Backlog.SharedKernel.Handlers;

using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Work.UnitTests.Plans;

/// <summary>
/// A plan a behaviour changed raises <see cref="PlanChanged"/>, and the command that saved it
/// hands the event on after its commit: the screens hear <see cref="IPlanChangeNotice"/> and the
/// sync loop hears <see cref="IRoadmapReplication.Changed"/>, each once per command. A refused
/// change raises nothing and announces nothing (local ADR 0086 §6).
/// </summary>
public class PlanChangedTests
{
    private static DateOnly Day(int day) => new(2026, 3, day);

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public void A_change_raises_one_PlanChanged_however_many_behaviours_made_it()
    {
        var plan = RoadmapPlan.Empty();

        var added = Assert.IsType<Ok<RoadmapItem>>(plan.AddItem(new AddItem.Command("Sync", Day(2), Day(6))).Value).Value;
        plan.Prioritise(added.Id, PlanningPriority.High);

        Assert.IsType<PlanChanged>(Assert.Single(plan.DomainEvents));
    }

    [Fact]
    public void A_refused_change_raises_nothing()
    {
        var plan = RoadmapPlan.Empty();

        Assert.IsType<Failure>(plan.AddItem(new AddItem.Command("  ", Day(2), Day(6))).Value);
        Assert.IsType<Failure>(plan.CompleteItem(Guid.NewGuid(), Day(3)).Value);
        Assert.False(plan.MoveRepositoryAliases(new Dictionary<string, string> { ["nowhere"] = "elsewhere" }));

        Assert.Empty(plan.DomainEvents);
    }

    [Fact]
    public async Task A_saved_change_is_announced_and_forwarded_to_sync_once_after_the_command()
    {
        using var host = new Host();

        var added = await host.Send<AddItem.Command, Result<AddItem.Response>>(new AddItem.Command("Sync", Day(2), Day(6)));

        Assert.IsType<Ok<AddItem.Response>>(added.Value);
        Assert.Equal(1, host.Announced);
        Assert.Equal(1, host.Forwarded);
    }

    [Fact]
    public async Task A_refused_command_neither_announces_nor_forwards()
    {
        using var host = new Host();

        var refused = await host.Send<CompleteItem.Command, Result<CompleteItem.Response>>(new CompleteItem.Command(Guid.NewGuid(), Day(1)));

        Assert.IsType<Failure>(refused.Value);
        Assert.Equal(0, host.Announced);
        Assert.Equal(0, host.Forwarded);
    }

    /// <summary>A plan already on that day is not saved, so there is nothing to announce.</summary>
    [Fact]
    public async Task A_command_that_changed_nothing_announces_nothing()
    {
        using var host = new Host();
        await host.Send<PutPlanOnMyDay.Command, Result<PutPlanOnMyDay.Response>>(new PutPlanOnMyDay.Command("+sync", Day(3)));

        await host.Send<PutPlanOnMyDay.Command, Result<PutPlanOnMyDay.Response>>(new PutPlanOnMyDay.Command("+sync", Day(3)));

        Assert.Equal(1, host.Announced);
        Assert.Equal(1, host.Forwarded);
    }

    /// <summary>The module as a host composes it, over a plan kept in memory, counting what the
    /// screens and the sync loop hear.</summary>
    private sealed class Host : IDisposable
    {
        private readonly ServiceProvider _provider;

        public Host()
        {
            _provider = new ServiceCollection()
                .AddSingleton<IRoadmapPlanRepository>(new InMemoryPlans())
                .AddRoadmapModule()
                .BuildServiceProvider();
            _provider.GetRequiredService<IPlanChangeNotice>().Changed += () => Announced++;
            _provider.GetRequiredService<IRoadmapReplication>().Changed += () => Forwarded++;
        }

        public int Announced { get; private set; }

        public int Forwarded { get; private set; }

        public async Task<TResult> Send<TCommand, TResult>(TCommand command)
        {
            using var scope = _provider.CreateScope();
            return await scope.ServiceProvider.GetRequiredService<ICommandHandler<TCommand, TResult>>().Handle(command, Cancellation);
        }

        public void Dispose() => _provider.Dispose();
    }

    private sealed class InMemoryPlans : IRoadmapPlanRepository
    {
        private RoadmapPlan _plan = RoadmapPlan.Empty();

        public Task<RoadmapPlan> LoadAsync(CancellationToken cancellationToken = default) => Task.FromResult(_plan);

        public Task SaveAsync(RoadmapPlan plan, CancellationToken cancellationToken = default)
        {
            _plan = plan;
            return Task.CompletedTask;
        }
    }
}
