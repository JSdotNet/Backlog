using Backlog.Modules.Work.Contracts.Goals.DataTransferObjects;
using Backlog.Modules.Work.Contracts.Goals.Services;
using Backlog.Modules.Work.Goals;
using Backlog.Modules.Work.Goals.Extensions;
using Backlog.Modules.Work.Goals.Services;
using Backlog.SharedKernel;
using Backlog.SharedKernel.Replication;
using Backlog.Tests;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Work.UnitTests.Goals;

/// <summary>
/// Goals as documents that travel between desktops
/// (<c>.devbook/domain/work/features.goals.md#syncing-goals-and-impediments</c>): the newer
/// copy wins per goal, an echo and an older copy write nothing, a copy that does not read
/// leaves the local one alone, and only a person's change is announced to the sync loop.
/// </summary>
public sealed class GoalReplicationTests : IDisposable
{
    private static readonly DateTimeOffset Morning = new(2026, 10, 17, 9, 0, 0, TimeSpan.Zero);

    private readonly InMemoryGoalReplicaStore _store = new();
    private readonly InMemoryGoalRepository _repository = new();
    private readonly ServiceProvider _provider;

    public GoalReplicationTests()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IGoalReplicaStore>(_store);
        services.AddSingleton<IGoalRepository>(_repository);
        services.AddSingleton<IGoalReads>(sp => new AggregateGoalReads(sp.GetRequiredService<IGoalRepository>()));
        services.AddSingleton<GoalTasks>(new FakeTaskSource());
        services.AddGoalsModule();
        _provider = services.BuildServiceProvider();
    }

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private IGoalReplication Replication => _provider.GetRequiredService<IGoalReplication>();

    private static GoalReplicaCopyDto Copy(Guid id, string title, DateTimeOffset at) =>
        new(id, title, $$"""{"id":"{{id}}","title":"{{title}}"}""", at);

    [Fact]
    public async Task A_later_copy_is_taken_whole_and_an_echo_or_an_older_one_writes_nothing()
    {
        var id = Guid.NewGuid();
        var first = Copy(id, "Customers get paid faster", Morning);

        Assert.Equal(ReplicaOutcome.Taken, await Replication.ApplyAsync(first, Cancellation));
        Assert.Equal(ReplicaOutcome.Echo, await Replication.ApplyAsync(first, Cancellation));
        Assert.Equal(ReplicaOutcome.Refused, await Replication.ApplyAsync(Copy(id, "Older", Morning.AddMinutes(-1)), Cancellation));

        var later = Copy(id, "Paid in a day", Morning.AddMinutes(5));
        Assert.Equal(ReplicaOutcome.Taken, await Replication.ApplyAsync(later, Cancellation));

        Assert.Equal(later, Assert.Single(await Replication.ReadAllAsync(Cancellation)));
    }

    [Fact]
    public async Task A_copy_that_does_not_read_leaves_the_local_one_as_it_was()
    {
        var id = Guid.NewGuid();
        var held = Copy(id, "Customers get paid faster", Morning);
        await Replication.ApplyAsync(held, Cancellation);

        var outcome = await Replication.ApplyAsync(new GoalReplicaCopyDto(id, "x", "{not json", Morning.AddHours(1)), Cancellation);

        Assert.Equal(ReplicaOutcome.Unreadable, outcome);
        Assert.Equal(held, Assert.Single(_store.Rows));
    }

    /// <summary>A copy taken from the replica is not a change to tell the replica about,
    /// but a screen still hears it; a person's save is told to both.</summary>
    [Fact]
    public async Task Only_a_persons_change_reaches_the_sync_loop_and_every_change_reaches_the_screens()
    {
        var toSync = 0;
        var toScreens = 0;
        Replication.Changed += () => toSync++;
        using var scope = _provider.CreateScope();
        var goals = new GoalCalls(scope.ServiceProvider);
        goals.Changed += () => toScreens++;

        await Replication.ApplyAsync(Copy(Guid.NewGuid(), "Pulled", Morning), Cancellation);
        Assert.Equal((0, 1), (toSync, toScreens));

        await goals.CreateAsync(new GoalFields("Set here", null, MakeGoal.Due), Cancellation);
        Assert.Equal((1, 2), (toSync, toScreens));
    }

    [Fact]
    public async Task A_head_that_keeps_no_goals_sends_nothing_and_reads_every_copy_as_unreadable()
    {
        var services = new ServiceCollection();
        services.AddGoalsModule();
        using var provider = services.BuildServiceProvider();
        var replication = provider.GetRequiredService<IGoalReplication>();

        Assert.Empty(await replication.ReadAllAsync(Cancellation));
        Assert.Equal(ReplicaOutcome.Unreadable, await replication.ApplyAsync(Copy(Guid.NewGuid(), "G", Morning), Cancellation));
    }

    public void Dispose() => _provider.Dispose();
}
