using Backlog.Modules.Work.Abstractions.Goals.DataTransferObjects;
using Backlog.Modules.Work.Abstractions.Goals.Services;
using Backlog.Modules.Work.Goals;
using Backlog.Modules.Work.Goals.Domain;
using Backlog.Modules.Work.Goals.Extensions;
using Backlog.Modules.Work.Goals.Services;
using Backlog.SharedKernel.Handlers;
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
        var goal = MakeGoal.Named();
        Assert.Equal([new GoalChanged(goal.Id)], ((JSdotNet.Domain.Entities.IVersionedAggregateRoot)goal).DequeueEvents().Events);

        Assert.IsType<Ok>(goal.Rename("Paid in a day").Value);
        Assert.IsType<Ok>(goal.ChangeOutcome("Every invoice paid within a day").Value);
        Assert.IsType<Ok>(goal.ChangeDueDate(null).Value);
        Assert.Equal([new GoalChanged(goal.Id)], ((JSdotNet.Domain.Entities.IVersionedAggregateRoot)goal).DequeueEvents().Events);

        var restored = Goal.Restore(goal.Id, goal.Title, goal.Outcome, goal.DueDate, goal.Attachments);
        Assert.Empty(restored.DomainEvents);
    }

    [Fact]
    public void A_refused_change_raises_nothing()
    {
        var goal = MakeGoal.Named();
        _ = ((JSdotNet.Domain.Entities.IVersionedAggregateRoot)goal).DequeueEvents();

        Assert.IsType<Failure>(goal.Rename(" ").Value);

        Assert.Empty(goal.DomainEvents);
    }

    [Fact]
    public async Task A_goal_command_reaches_the_screens_and_the_sync_loop_only_after_its_unit_of_work_commits()
    {
        var factory = new HeldUnitOfWorkFactory();
        var services = new ServiceCollection();
        services.AddSingleton<IUnitOfWorkFactory>(factory);
        services.AddSingleton<IGoalRepository>(new InMemoryGoalRepository());
        services.AddSingleton<GoalTasks>(new FakeTaskSource());
        services.AddGoalsModule();
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();

        var heard = new List<string>();
        var goals = scope.ServiceProvider.GetRequiredService<IGoals>();
        goals.Changed += () => heard.Add($"screens after {factory.Commits} commits");
        provider.GetRequiredService<IGoalReplication>().Changed += () => heard.Add($"sync after {factory.Commits} commits");

        await goals.CreateAsync(new SetGoalRequest("Set here", null, MakeGoal.Due), Cancellation);

        Assert.Equal(["screens after 1 commits", "sync after 1 commits"], heard);
    }

    [Fact]
    public async Task A_command_that_changes_two_goals_tells_the_screens_and_the_sync_loop_once()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IUnitOfWorkFactory>(new HeldUnitOfWorkFactory());
        services.AddSingleton<IGoalRepository>(new InMemoryGoalRepository());
        services.AddSingleton<GoalTasks>(new FakeTaskSource());
        services.AddGoalsModule();
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var goals = scope.ServiceProvider.GetRequiredService<IGoals>();
        var from = Assert.IsType<Ok<GoalDto>>((await goals.CreateAsync(new SetGoalRequest("From", null, MakeGoal.Due), Cancellation)).Value).Value;
        var to = Assert.IsType<Ok<GoalDto>>((await goals.CreateAsync(new SetGoalRequest("To", null, MakeGoal.Due), Cancellation)).Value).Value;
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
