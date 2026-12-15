using Backlog.Modules.Inbox.Abstractions;
using Backlog.Modules.Inbox.DomainModels;
using Backlog.Modules.Inbox.Features.ArchiveItem;
using Backlog.Modules.Inbox.Features.MergeIntoTask;
using Backlog.Modules.Inbox.Features.RestoreItem;
using Backlog.Modules.Inbox.Features.ReturnToInbox;

using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.Inbox.UnitTests;

/// <summary>
/// The module's two ways back for the session undo history: Restore takes an
/// archive back — plain, as a duplicate, or a merge into a task — and Return to
/// inbox takes a route or a link back, deleting the entries a route made unless
/// one of them has started. Either way the item ends unprocessed.
/// </summary>
public sealed class UndoDecisionTests
{
    private static readonly DateTimeOffset Undone = Items.Noon.AddHours(2);

    [Fact]
    public async Task Restoring_an_archived_item_makes_it_unprocessed_again()
    {
        var store = new InMemoryInboxStore();
        var item = Items.Manual();
        item.Archive(Items.Noon);
        store.Seed(item);

        var result = await Restore(store, item.Id);

        Assert.IsType<Ok>(result.Value);
        Assert.Equal(InboxStatus.Unprocessed, item.Status);
        Assert.True(item.IsOpen);
        Assert.Equal(Undone, item.UpdatedAt);
        Assert.Contains(item.Id, store.ItemWrites);
    }

    [Fact]
    public async Task Restoring_a_merged_capture_clears_DuplicateOf_and_leaves_the_comment_on_the_task()
    {
        var store = new InMemoryInboxStore();
        var target = new FakeBacklogTarget();
        var item = Items.Manual("Scroll jumps to top");
        store.Seed(item);
        var taskId = Guid.CreateVersion7();
        var clock = new FakeTimeProvider(Items.Noon);
        var merged = await new MergeIntoTaskCommandHandler(store, target, new ArchiveItemCommandHandler(store, clock))
            .Handle(new MergeIntoTaskCommand(item.Id, taskId), TestContext.Current.CancellationToken);
        Assert.IsType<Ok>(merged.Value);

        var result = await Restore(store, item.Id);

        Assert.IsType<Ok>(result.Value);
        Assert.Equal(InboxStatus.Unprocessed, item.Status);
        Assert.Null(item.DuplicateOf);
        Assert.False(item.DuplicateOfTask);
        // Nothing asked the backlog to take the comment back.
        Assert.Single(target.Comments);
        Assert.Empty(target.Deletions);
    }

    [Fact]
    public async Task Restoring_withdraws_an_acknowledgement_the_outbox_has_not_sent()
    {
        var store = new InMemoryInboxStore();
        var item = Items.FromPhone();
        item.Archive(Items.Noon);
        Assert.True(item.ReplicaAckPending);
        store.Seed(item);

        await Restore(store, item.Id);

        Assert.False(item.ReplicaAckPending);
    }

    /// <summary>An acknowledgement already sent cannot be withdrawn, so the item
    /// records when it was reopened, on the handler's clock: the intake reads the
    /// tombstone's echo against that instant.</summary>
    [Fact]
    public async Task Restoring_records_when_the_item_was_reopened()
    {
        var store = new InMemoryInboxStore();
        var item = Items.FromPhone();
        item.Archive(Items.Noon);
        item.MarkReplicaAcknowledged();
        store.Seed(item);

        await Restore(store, item.Id);

        Assert.Equal(Undone, item.RestoredAt);
    }

    [Fact]
    public async Task Returning_records_when_the_item_was_reopened()
    {
        var store = new InMemoryInboxStore();
        var item = Items.FromPhone();
        item.RouteToBacklog([Guid.CreateVersion7()], [], Items.Noon);
        item.MarkReplicaAcknowledged();
        store.Seed(item);

        await Return(store, new FakeBacklogTarget(), item.Id, deleteTasks: true);

        Assert.Equal(Undone, item.RestoredAt);
    }

    [Fact]
    public async Task Restoring_an_item_that_is_not_archived_is_refused_and_writes_nothing()
    {
        var store = new InMemoryInboxStore();
        var item = Items.Manual();
        store.Seed(item);

        var result = await Restore(store, item.Id);

        var error = Assert.IsType<Failure>(result.Value).Error;
        Assert.Equal("inbox.item.invalid_transition", error.Code);
        Assert.Empty(store.ItemWrites);
    }

    [Fact]
    public async Task Returning_a_routed_item_deletes_the_tasks_the_route_made_and_makes_it_unprocessed()
    {
        var store = new InMemoryInboxStore();
        var target = new FakeBacklogTarget();
        var item = Items.Manual();
        Guid[] made = [Guid.CreateVersion7(), Guid.CreateVersion7()];
        item.RouteToBacklog(made, ["Backlog", "Site"], Items.Noon);
        store.Seed(item);

        var result = await Return(store, target, item.Id, deleteTasks: true);

        Assert.IsType<Ok>(result.Value);
        Assert.Equal(made, Assert.Single(target.Deletions));
        Assert.Equal(InboxStatus.Unprocessed, item.Status);
        Assert.False(item.IsRouted);
        Assert.Equal(Undone, item.UpdatedAt);
        Assert.Contains(item.Id, store.ItemWrites);
    }

    /// <summary>Undoing Create plan with a project note: the tasks and the Roadmap
    /// Item its <c>plan</c> entry laid out go back together, the item named by the
    /// plan tag Create plan minted (<c>.devbook/domain/inbox/features.md#undo-a-decision</c>).</summary>
    [Fact]
    public async Task Returning_a_created_plan_takes_back_the_roadmap_item_with_the_tasks()
    {
        var store = new InMemoryInboxStore();
        var target = new FakeBacklogTarget();
        var item = Items.Manual("Sync rework");
        Guid[] made = [Guid.CreateVersion7(), Guid.CreateVersion7()];
        item.RouteToBacklog(made, ["Backlog"], Items.Noon);
        store.Seed(item);

        var result = await new ReturnToInboxCommandHandler(store, target, new FakeTimeProvider(Undone))
            .Handle(new ReturnToInboxCommand(item.Id, DeleteTasks: true, TakeBackPlan: true), TestContext.Current.CancellationToken);

        Assert.IsType<Ok>(result.Value);
        var (taskIds, plan) = Assert.Single(target.PlanDeletions);
        Assert.Equal(made, taskIds);
        Assert.Equal(InboxPlanTag.For("Sync rework", item.Id), plan.PlanTag);
        Assert.Equal("Sync rework", plan.Title);
        Assert.Equal(["Backlog"], plan.RepoIds);
        Assert.Empty(target.Deletions);
        Assert.Equal(InboxStatus.Unprocessed, item.Status);
    }

    [Fact]
    public async Task An_edited_roadmap_item_refuses_the_plan_s_return_and_the_item_stays_routed()
    {
        var store = new InMemoryInboxStore();
        var target = new FakeBacklogTarget { FailDeleteWith = InboxErrors.UndoPlanEdited("Sync rework") };
        var item = Items.Manual("Sync rework");
        item.RouteToBacklog([Guid.CreateVersion7()], [], Items.Noon);
        store.Seed(item);

        var result = await new ReturnToInboxCommandHandler(store, target, new FakeTimeProvider(Undone))
            .Handle(new ReturnToInboxCommand(item.Id, DeleteTasks: true, TakeBackPlan: true), TestContext.Current.CancellationToken);

        Assert.Equal(InboxErrors.UndoPlanEditedCode, Assert.IsType<Failure>(result.Value).Error.Code);
        Assert.Equal("Can't undo — the roadmap item Sync rework has been changed", Assert.IsType<Failure>(result.Value).Error.Message);
        Assert.True(item.IsRouted);
        Assert.Empty(store.ItemWrites);
    }

    [Fact]
    public async Task Returning_withdraws_an_acknowledgement_the_outbox_has_not_sent()
    {
        var store = new InMemoryInboxStore();
        var item = Items.FromPhone();
        item.RouteToBacklog([Guid.CreateVersion7()], [], Items.Noon);
        Assert.True(item.ReplicaAckPending);
        store.Seed(item);

        await Return(store, new FakeBacklogTarget(), item.Id, deleteTasks: true);

        Assert.False(item.ReplicaAckPending);
    }

    [Fact]
    public async Task A_started_task_refuses_the_return_and_the_item_stays_routed()
    {
        var store = new InMemoryInboxStore();
        var target = new FakeBacklogTarget { FailDeleteWith = InboxErrors.UndoTaskStarted("Call the dentist") };
        var item = Items.Manual();
        item.RouteToBacklog([Guid.CreateVersion7()], [], Items.Noon);
        store.Seed(item);

        var result = await Return(store, target, item.Id, deleteTasks: true);

        var error = Assert.IsType<Failure>(result.Value).Error;
        Assert.Equal(InboxErrors.UndoTaskStartedCode, error.Code);
        Assert.Equal("Can't undo — Call the dentist has started", error.Message);
        Assert.True(item.IsRouted);
        Assert.Equal(InboxStatus.Triaged, item.Status);
        Assert.Empty(store.ItemWrites);
    }

    [Fact]
    public async Task Returning_a_linked_item_leaves_the_task_it_named_alone()
    {
        var store = new InMemoryInboxStore();
        var target = new FakeBacklogTarget();
        var item = Items.Manual();
        item.LinkToTask(Guid.CreateVersion7(), [], Items.Noon);
        store.Seed(item);

        var result = await Return(store, target, item.Id, deleteTasks: false);

        Assert.IsType<Ok>(result.Value);
        Assert.Empty(target.Deletions);
        Assert.False(item.IsRouted);
        Assert.Equal(InboxStatus.Unprocessed, item.Status);
    }

    [Fact]
    public async Task Returning_an_item_that_was_never_routed_is_refused_before_the_backlog_is_asked()
    {
        var store = new InMemoryInboxStore();
        var target = new FakeBacklogTarget();
        var item = Items.Manual();
        store.Seed(item);

        var result = await Return(store, target, item.Id, deleteTasks: true);

        var error = Assert.IsType<Failure>(result.Value).Error;
        Assert.Equal("inbox.item.invalid_transition", error.Code);
        Assert.Empty(target.Deletions);
    }

    [Fact]
    public async Task An_unknown_item_is_not_found_both_ways()
    {
        var store = new InMemoryInboxStore();

        Assert.Equal(InboxErrors.ItemNotFound, Assert.IsType<Failure>((await Restore(store, Guid.CreateVersion7())).Value).Error);
        Assert.Equal(InboxErrors.ItemNotFound, Assert.IsType<Failure>((await Return(store, new FakeBacklogTarget(), Guid.CreateVersion7(), true)).Value).Error);
    }

    /// <summary>Done now's undo deletes the one entry it made, telling the
    /// backlog that entry was born Done; a plain route's undo does not.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_undo_says_whether_the_route_made_its_entry_done(bool madeDone)
    {
        var store = new InMemoryInboxStore();
        var target = new FakeBacklogTarget();
        var item = Items.Manual();
        item.RouteToBacklog([Guid.CreateVersion7()], [], Items.Noon);
        store.Seed(item);

        var result = await new ReturnToInboxCommandHandler(store, target, new FakeTimeProvider(Undone))
            .Handle(new ReturnToInboxCommand(item.Id, DeleteTasks: true, MadeDone: madeDone), TestContext.Current.CancellationToken);

        Assert.IsType<Ok>(result.Value);
        Assert.Equal([madeDone], target.DeletionsMadeDone);
        Assert.Null(item.Routing);
    }

    private static Task<Result> Restore(InMemoryInboxStore store, Guid id) =>
        new RestoreItemCommandHandler(store, new FakeTimeProvider(Undone))
            .Handle(new RestoreItemCommand(id), TestContext.Current.CancellationToken);

    private static Task<Result> Return(InMemoryInboxStore store, FakeBacklogTarget target, Guid id, bool deleteTasks) =>
        new ReturnToInboxCommandHandler(store, target, new FakeTimeProvider(Undone))
            .Handle(new ReturnToInboxCommand(id, deleteTasks), TestContext.Current.CancellationToken);
}
