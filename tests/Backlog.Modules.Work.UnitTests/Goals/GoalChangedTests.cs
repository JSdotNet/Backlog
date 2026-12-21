using Backlog.Modules.Work.Contracts.Goals.DataTransferObjects;
using Backlog.Modules.Work.Contracts.Goals.Services;
using Backlog.Modules.Work.Goals;
using Backlog.Modules.Work.Goals.Domain;
using Backlog.Modules.Work.Goals.Extensions;
using Backlog.Modules.Work.Goals.Services;
using Backlog.SharedKernel.Handlers;
using Backlog.Tests;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Work.UnitTests.Goals;

/// <summary>
/// The goal pilot of domain events (<c>.devbook/domain/work/domain.md#goalchanged</c>, local ADR
/// 0086 §6): a goal raises one <see cref="GoalChanged"/> per save, a goal read back from storage
/// raises none, and the event reaches the screens' notice and the sync loop only once the command's
/// unit of work commits.
/// </summary>
public sealed class GoalChangedTests
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public void A_goal_raises_one_change_per_save_however_many_behaviours_ran_and_none_when_restored()
    {
        var (created, goal) = MakeGoal.Named().DequeueEvents();
        Assert.Equal([new GoalChanged(goal.Id.Value)], created);

        goal = Assert.IsType<Ok<Goal>>(goal.Rename("Paid in a day").Value).Value;
        goal = Assert.IsType<Ok<Goal>>(goal.ChangeOutcome("Every invoice paid within a day").Value).Value;
        goal = Assert.IsType<Ok<Goal>>(goal.ChangeDueDate(null).Value).Value;
        Assert.Equal([new GoalChanged(goal.Id.Value)], goal.DequeueEvents().Events);

        var restored = Goal.Restore(goal.Id, goal.Title, goal.Outcome, goal.DueDate, goal.Attachments);
        Assert.Empty(restored.PendingEvents);
    }

    [Fact]
    public void A_refused_change_raises_nothing_and_a_change_leaves_the_goal_it_was_made_on_as_it_was()
    {
        var (_, goal) = MakeGoal.Named().DequeueEvents();

        Assert.IsType<Failure>(goal.Rename(" ").Value);
        var renamed = Assert.IsType<Ok<Goal>>(goal.Rename("Paid in a day").Value).Value;

        Assert.Empty(goal.PendingEvents);
        Assert.Equal("Customers get paid faster", goal.Title);
        Assert.Equal("Paid in a day", renamed.Title);
        Assert.Equal(goal, renamed);
        Assert.Equal(goal.Version, renamed.Version);
    }

    [Fact]
    public async Task A_save_over_a_version_another_write_moved_on_is_refused_and_writes_nothing()
    {
        var repository = new InMemoryGoalRepository();
        var created = MakeGoal.Named();
        Assert.True(await repository.SaveAsync(created, expectedVersion: 0, Cancellation));
        var loaded = Assert.IsType<Goal>(await repository.GetAsync(created.Id, Cancellation));
        Assert.True(await repository.SaveAsync(Assert.IsType<Ok<Goal>>(loaded.Rename("Elsewhere").Value).Value, loaded.Version, Cancellation));

        var stale = Assert.IsType<Ok<Goal>>(loaded.Rename("Here").Value).Value;

        Assert.False(await repository.SaveAsync(stale, loaded.Version, Cancellation));
        Assert.Equal("Elsewhere", (await repository.GetAsync(created.Id, Cancellation))!.Title);
    }

    [Fact]
    public async Task A_goal_command_reaches_the_screens_and_the_sync_loop_only_after_its_unit_of_work_commits()
    {
        var factory = new HeldUnitOfWorkFactory();
        var services = new ServiceCollection();
        services.AddSingleton<IUnitOfWorkFactory>(factory);
        services.AddSingleton<IGoalRepository>(new InMemoryGoalRepository());
        services.AddSingleton<IGoalReads>(sp => new AggregateGoalReads(sp.GetRequiredService<IGoalRepository>()));
        services.AddSingleton<GoalTasks>(new FakeTaskSource());
        services.AddGoalsModule();
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();

        var heard = new List<string>();
        var goals = new GoalCalls(scope.ServiceProvider);
        goals.Changed += () => heard.Add($"screens after {factory.Commits} commits");
        provider.GetRequiredService<IGoalReplication>().Changed += () => heard.Add($"sync after {factory.Commits} commits");

        await goals.CreateAsync(new GoalFields("Set here", null, MakeGoal.Due), Cancellation);

        Assert.Equal(["screens after 1 commits", "sync after 1 commits"], heard);
    }

    /// <summary>An agent's <c>create_goal</c> runs outside a unit of work and sends the screens'
    /// <see cref="CreateGoal"/>, which commits in its own: the goal still reaches the screens and the
    /// sync loop, once, after that commit.</summary>
    [Fact]
    public async Task A_goal_an_agent_sets_reaches_the_screens_and_the_sync_loop_after_its_commit()
    {
        var factory = new HeldUnitOfWorkFactory();
        var services = new ServiceCollection();
        services.AddSingleton<IUnitOfWorkFactory>(factory);
        services.AddSingleton<IGoalRepository>(new InMemoryGoalRepository());
        services.AddSingleton<IGoalReads>(sp => new AggregateGoalReads(sp.GetRequiredService<IGoalRepository>()));
        services.AddSingleton<GoalTasks>(new FakeTaskSource());
        services.AddGoalsModule();
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();

        var heard = new List<string>();
        provider.GetRequiredService<IGoalChangeNotice>().Changed += () => heard.Add($"screens after {factory.Commits} commits");
        provider.GetRequiredService<IGoalReplication>().Changed += () => heard.Add($"sync after {factory.Commits} commits");

        await scope.ServiceProvider.GetRequiredService<ICommandHandler<CreateGoalForAgent.Command, Backlog.Modules.Work.Goals.Mcp.GoalPayload>>()
            .Handle(new CreateGoalForAgent.Command("Set by an agent", MakeGoal.Due), Cancellation);

        Assert.Equal(["screens after 1 commits", "sync after 1 commits"], heard);
    }

    [Fact]
    public async Task A_command_that_changes_two_goals_tells_the_screens_and_the_sync_loop_once()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IUnitOfWorkFactory>(new HeldUnitOfWorkFactory());
        services.AddSingleton<IGoalRepository>(new InMemoryGoalRepository());
        services.AddSingleton<IGoalReads>(sp => new AggregateGoalReads(sp.GetRequiredService<IGoalRepository>()));
        services.AddSingleton<GoalTasks>(new FakeTaskSource());
        services.AddGoalsModule();
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var goals = new GoalCalls(scope.ServiceProvider);
        var from = Assert.IsType<Ok<GoalDto>>((await goals.CreateAsync(new GoalFields("From", null, MakeGoal.Due), Cancellation)).Value).Value;
        var to = Assert.IsType<Ok<GoalDto>>((await goals.CreateAsync(new GoalFields("To", null, MakeGoal.Due), Cancellation)).Value).Value;
        await goals.AttachAsync(from.Id, GoalItemDto.ForPlan("bank"), cancellationToken: Cancellation);

        var (screens, sync) = (0, 0);
        goals.Changed += () => screens++;
        provider.GetRequiredService<IGoalReplication>().Changed += () => sync++;

        Assert.IsType<Ok<GoalDto>>((await goals.AttachAsync(to.Id, GoalItemDto.ForPlan("bank"), moveFromOtherGoal: true, Cancellation)).Value);

        Assert.Equal((1, 1), (screens, sync));
    }

    /// <summary>A unit of work that commits nothing, counting its commits.</summary>
    private sealed class HeldUnitOfWorkFactory : IUnitOfWorkFactory
    {
        public int Commits { get; private set; }

        public UnitOfWork Begin() => new Held(this);

        private sealed class Held(HeldUnitOfWorkFactory factory) : UnitOfWork
        {
            protected override Task CommitCoreAsync(CancellationToken cancellationToken)
            {
                factory.Commits++;
                return Task.CompletedTask;
            }

            protected override ValueTask RollbackCoreAsync() => ValueTask.CompletedTask;
        }
    }
}
