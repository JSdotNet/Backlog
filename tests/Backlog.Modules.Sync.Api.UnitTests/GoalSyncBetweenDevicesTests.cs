using System.Net.Http.Json;
using Backlog.Modules.Sync.Abstractions;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using Backlog.Modules.Work.Abstractions.Goals.DataTransferObjects;
using Backlog.Modules.Sync.Adapters;
using Backlog.Modules.Work.Adapters.Sync;

namespace Backlog.Modules.Sync.Api.UnitTests;

/// <summary>
/// Two paired desktops sharing their goals through this service, end to end — each the
/// real Work goals over real <c>work_goal</c> rows in its own <c>backlog.db</c>,
/// the real merge and session, and the real sync API between them
/// (<c>.devbook/domain/work/requirements.goals.md#syncing-goals-and-impediments</c>).
/// </summary>
public sealed class GoalSyncBetweenDevicesTests : IDisposable
{
    private static readonly DateOnly Due = new(2026, 10, 31);

    private readonly PairedDesktops _desktops = new();

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _desktops.Dispose();
        GC.SuppressFinalize(this);
    }

    /// <summary>Scenario "A goal reaches the other desktop": set on A with its work
    /// attached, it is on B after B's next pull, the same document at the same stamp, and
    /// B's screens hear it without a Refresh.</summary>
    [Fact]
    public async Task A_goal_set_on_one_desktop_appears_on_the_other()
    {
        var (a, b) = await _desktops.PairAsync();
        var task = Guid.NewGuid();
        var goal = await a.Goals(goals => goals.CreateAsync(new SetGoalRequest("Customers get paid faster", "Invoices settle in a day", Due), Cancellation));
        await a.Goals(goals => goals.AttachAsync(goal.Id, GoalItemDto.ForPlan("+bank-integration"), cancellationToken: Cancellation));
        await a.Goals(goals => goals.AttachAsync(goal.Id, GoalItemDto.ForTask(task), cancellationToken: Cancellation));
        await a.Goals(goals => goals.AttachAsync(goal.Id, GoalItemDto.ForPullRequest("JSdotNet/Backlog", 1352), cancellationToken: Cancellation));

        Assert.IsType<Ok<TaskSyncSummary>>((await a.SyncAsync()).Value);
        var heard = 0;
        b.GoalsChanged += () => heard++;

        var pulled = Assert.IsType<Ok<TaskSyncSummary>>((await b.SyncAsync()).Value).Value;

        Assert.Equal(1, pulled.Applied);
        var there = await b.Goals(goals => goals.GetAsync(goal.Id, Cancellation));
        Assert.Equal(goal.Title, there.Title);
        Assert.Equal(goal.Outcome, there.Outcome);
        Assert.Equal(
            [GoalItemDto.ForPlan("bank-integration"), GoalItemDto.ForTask(task), GoalItemDto.ForPullRequest("JSdotNet/Backlog", 1352)],
            there.Attachments.Select(attachment => attachment.Item));
        Assert.Equal(await a.GoalCopyAsync(goal.Id), await b.GoalCopyAsync(goal.Id));
        Assert.True(heard > 0);
    }

    /// <summary>ADR 0097 §12: a desktop still on a build from before goals moved into Work
    /// writes its goal in the shape that build knew — version 1, no <c>createdAt</c>, no
    /// <c>rank</c>, under the kind <c>goal</c>. A desktop on this build applies it through
    /// Work's replication port and reads it back unchanged: the same text at the same stamp,
    /// never a task, and its own sync sends no rewritten copy back to the feed.</summary>
    [Fact]
    public async Task A_goal_an_older_desktop_wrote_applies_and_reads_back_unchanged()
    {
        var (a, b) = await _desktops.PairAsync();
        var id = Guid.NewGuid();
        var task = Guid.NewGuid();
        var older = new GoalReplicaCopyDto(
            id,
            "Customers get paid faster",
            $$"""{"version":1,"id":"{{id}}","title":"Customers get paid faster","outcome":"Invoices settle in a day","dueDate":"2026-10-31","attachments":[{"kind":"Plan","plan":"bank-integration","attachedOn":"2026-10-12"},{"kind":"Task","taskId":"{{task}}","attachedOn":"2026-10-12"}]}""",
            PairedDesktops.Morning);
        var pushed = await a.Http.PostAsJsonAsync(
            SyncRoutes.Absolute(SyncRoutes.Tasks), new PushTasksRequest([GoalReplicaDocuments.ToChange(older)]), Cancellation);
        pushed.EnsureSuccessStatusCode();

        var pulled = Assert.IsType<Ok<TaskSyncSummary>>((await b.SyncAsync()).Value).Value;

        Assert.Equal(1, pulled.Applied);
        var there = await b.Goals(goals => goals.GetAsync(id, Cancellation));
        Assert.Equal("Customers get paid faster", there.Title);
        Assert.Equal("Invoices settle in a day", there.Outcome);
        Assert.Equal(Due, there.DueDate);
        Assert.Equal([GoalItemDto.ForPlan("bank-integration"), GoalItemDto.ForTask(task)], there.Attachments.Select(attachment => attachment.Item));
        Assert.Equal(older, await b.GoalCopyAsync(id));
        Assert.False(await b.HoldsTaskAsync(id));

        Assert.IsType<Ok<TaskSyncSummary>>((await b.SyncAsync()).Value);
        var onTheFeed = Assert.Single((await a.Http.PullTasks()).Tasks, record => record.Change.Id == id).Change;
        Assert.Equal("goal", onTheFeed.Task.Type);
        Assert.Equal(older.Content, onTheFeed.Task.ContentMd);
        Assert.Equal(older.UpdatedAt, onTheFeed.UpdatedAt);
    }

    /// <summary>Both edit one goal before either syncs; once both have synced both hold
    /// the later edit.</summary>
    [Fact]
    public async Task The_newer_change_wins_per_goal_on_both_desktops()
    {
        var (a, b) = await _desktops.PairAsync();
        var goal = await a.Goals(goals => goals.CreateAsync(new SetGoalRequest("Customers get paid faster", null, Due), Cancellation));
        Assert.IsType<Ok<TaskSyncSummary>>((await a.SyncAsync()).Value);
        Assert.IsType<Ok<TaskSyncSummary>>((await b.SyncAsync()).Value);

        await a.Goals(goals => goals.EditAsync(goal.Id, new SetGoalRequest("Written first, on A", null, Due), Cancellation));
        await b.Goals(goals => goals.EditAsync(goal.Id, new SetGoalRequest("Written later, on B", null, Due), Cancellation));
        var later = await b.GoalCopyAsync(goal.Id);

        for (var round = 0; round < 2; round++)
        {
            Assert.IsType<Ok<TaskSyncSummary>>((await b.SyncAsync()).Value);
            Assert.IsType<Ok<TaskSyncSummary>>((await a.SyncAsync()).Value);
        }

        Assert.Equal(later, await a.GoalCopyAsync(goal.Id));
        Assert.Equal("Written later, on B", (await a.Goals(goals => goals.GetAsync(goal.Id, Cancellation))).Title);
    }

    /// <summary>A deleted goal is deleted on every desktop, and the tombstone both keep is
    /// the same document at the same stamp.</summary>
    [Fact]
    public async Task A_goal_deleted_on_one_desktop_is_deleted_on_the_other()
    {
        var (a, b) = await _desktops.PairAsync();
        var goal = await a.Goals(goals => goals.CreateAsync(new SetGoalRequest("Customers get paid faster", null, Due), Cancellation));
        Assert.IsType<Ok<TaskSyncSummary>>((await a.SyncAsync()).Value);
        Assert.IsType<Ok<TaskSyncSummary>>((await b.SyncAsync()).Value);
        Assert.Single(await b.Goals(goals => goals.ListAsync(cancellationToken: Cancellation)));

        await a.DeleteGoalAsync(goal.Id);
        Assert.IsType<Ok<TaskSyncSummary>>((await a.SyncAsync()).Value);
        Assert.IsType<Ok<TaskSyncSummary>>((await b.SyncAsync()).Value);

        Assert.Empty(await b.Goals(goals => goals.ListAsync(cancellationToken: Cancellation)));
        Assert.Equal(await a.GoalCopyAsync(goal.Id), await b.GoalCopyAsync(goal.Id));
    }
}
