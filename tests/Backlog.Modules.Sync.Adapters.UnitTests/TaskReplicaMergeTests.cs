using Backlog.Modules.Sync.Contracts.DataTransferObjects;
using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.Modules.Work.Sync;
using Backlog.Modules.Work.Tasks;
using Backlog.Modules.Work.Tasks.Domain;
using Backlog.Modules.Sync.Contracts.Services;
using Backlog.Modules.Work.Tasks.Extensions;
using Backlog.Modules.Work.Tasks.Services;
using Backlog.SharedKernel.Handlers;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Sync.Adapters.UnitTests;

/// <summary>
/// The one place remote data overwrites local canonical data. Two things are
/// worth asserting here and nothing else in the product asserts either: that two
/// devices reach the same answer about which copy is later, and that a task
/// deleted on this machine is not brought back by a copy the other machine has
/// been holding since before the deletion.
/// </summary>
public sealed class TaskReplicaMergeTests
{
    private static readonly Guid Earlier = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid Later = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly DateTimeOffset Noon = new(2026, 9, 7, 12, 0, 0, TimeSpan.Zero);

    // --- The tie-break ------------------------------------------------------

    [Fact]
    public void The_replicas_own_stamp_decides_first()
    {
        var id = Guid.NewGuid();

        // Everything else says the loser should win: a later local edit, and the
        // higher device id. The store's own order still comes first, because it
        // is the only one of the three that no device's clock can move.
        var inbound = TaskChanges.Record(TaskChanges.Change("Newer to the replica", Noon, id), Earlier, serverTimestamp: 200);
        var against = TaskChanges.Record(TaskChanges.Change("Older to the replica", Noon.AddHours(1), id), Later, serverTimestamp: 100);

        Assert.True(TaskFeedMerge.Wins(inbound, against));
        Assert.False(TaskFeedMerge.Wins(against, inbound));
    }

    /// <summary>
    /// Cosmos stamps <c>_ts</c> to the second, so a tie on the first field is
    /// routine rather than theoretical — two devices coming back online together
    /// land in the same second regularly. The device's own stamp breaks it.
    /// </summary>
    [Fact]
    public void Within_one_second_of_the_replica_the_later_edit_decides()
    {
        var id = Guid.NewGuid();

        var inbound = TaskChanges.Record(TaskChanges.Change("Edited later", Noon.AddMinutes(5), id), Earlier, serverTimestamp: 100);
        var against = TaskChanges.Record(TaskChanges.Change("Edited earlier", Noon, id), Later, serverTimestamp: 100);

        Assert.True(TaskFeedMerge.Wins(inbound, against));
        Assert.False(TaskFeedMerge.Wins(against, inbound));
    }

    /// <summary>
    /// Arbitrary, and that is what it is for: once the first two are equal there
    /// is nothing left that means anything, and what is needed is a rule both
    /// devices apply to the same two values and reach the same answer from.
    /// </summary>
    [Fact]
    public void Two_edits_in_the_same_instant_are_decided_by_the_device()
    {
        var id = Guid.NewGuid();

        var higher = TaskChanges.Record(TaskChanges.Change("From the later device", Noon, id), Later, serverTimestamp: 100);
        var lower = TaskChanges.Record(TaskChanges.Change("From the earlier device", Noon, id), Earlier, serverTimestamp: 100);

        Assert.True(TaskFeedMerge.Wins(higher, lower));
        Assert.False(TaskFeedMerge.Wins(lower, higher));
    }

    /// <summary>
    /// Equal on all three is the same write arriving twice, and nothing happens.
    /// This is what makes a replayed page idempotent — a pull interrupted after
    /// applying a page but before saving its cursor replays that page next run.
    /// </summary>
    [Fact]
    public void A_record_does_not_beat_itself()
    {
        var record = TaskChanges.Record(TaskChanges.Change("The same write", Noon), Earlier, serverTimestamp: 100);

        Assert.False(TaskFeedMerge.Wins(record, record));
    }

    // --- Applying -----------------------------------------------------------

    [Fact]
    public async Task A_task_this_machine_has_never_seen_is_written()
    {
        var store = new InMemoryTaskStore();
        var merge = new TaskFeedMerge(new TaskReplication(store));

        var record = TaskChanges.Record(TaskChanges.Change("From the other machine", Noon), Earlier, serverTimestamp: 100);

        var outcome = await merge.ApplyAsync([record], TestContext.Current.CancellationToken);

        Assert.Equal(1, outcome.Applied);
        Assert.Equal("From the other machine", store.Tasks[record.Change.Id].Title);
    }

    /// <summary>
    /// The failure class ADR 0087 exists to remove. <c>GetAsync</c> answers null
    /// for a task deleted here and for one never seen here alike, so a merge
    /// asking through it would read the deletion as an absence and take the stale
    /// live document the other machine was still holding.
    /// </summary>
    [Fact]
    public async Task A_task_deleted_here_is_not_resurrected_by_a_stale_live_copy()
    {
        var store = new InMemoryTaskStore();
        var merge = new TaskFeedMerge(new TaskReplication(store));

        var id = Guid.NewGuid();
        var tombstone = TaskChanges.Task("Deleted here", Noon, id);
        tombstone.LoadStamps(Noon.AddHours(2), Noon.AddHours(2));
        store.Seed(tombstone);

        // What the other machine still has: the task alive, last edited before
        // the deletion.
        var stale = TaskChanges.Record(TaskChanges.Change("Still alive over there", Noon, id), Later, serverTimestamp: 999);

        var outcome = await merge.ApplyAsync([stale], TestContext.Current.CancellationToken);

        Assert.Equal(0, outcome.Applied);
        Assert.Empty(store.Writes);
        Assert.NotNull(store.Tasks[id].DeletedAt);
    }

    /// <summary>A deletion that happened after this machine's last edit does
    /// travel, which is the other half of the same rule.</summary>
    [Fact]
    public async Task A_deletion_from_the_other_machine_is_applied()
    {
        var store = new InMemoryTaskStore();
        var merge = new TaskFeedMerge(new TaskReplication(store));

        var id = Guid.NewGuid();
        store.Seed(TaskChanges.Task("Alive here", Noon, id));

        var change = TaskChanges.Change("Deleted over there", Noon.AddHours(1), id);
        var deletion = TaskChanges.Record(
            change with { DeletedAt = Noon.AddHours(1) },
            Later,
            serverTimestamp: 100);

        var outcome = await merge.ApplyAsync([deletion], TestContext.Current.CancellationToken);

        Assert.Equal(1, outcome.Applied);
        Assert.Equal(Noon.AddHours(1), store.Tasks[id].DeletedAt);
    }

    /// <summary>
    /// The same page twice writes once. Not an optimisation: the second apply
    /// would carry the same document, so what this protects is the store from a
    /// write per replay rather than the data from being wrong.
    /// </summary>
    [Fact]
    public async Task A_replayed_page_writes_nothing_the_second_time()
    {
        var store = new InMemoryTaskStore();
        var merge = new TaskFeedMerge(new TaskReplication(store));

        var page = new[] { TaskChanges.Record(TaskChanges.Change("Once", Noon), Earlier, serverTimestamp: 100) };

        Assert.Equal(1, (await merge.ApplyAsync(page, TestContext.Current.CancellationToken)).Applied);
        Assert.Equal(0, (await merge.ApplyAsync(page, TestContext.Current.CancellationToken)).Applied);
        Assert.Single(store.Writes);
    }

    /// <summary>Two records for one task in one page cost one write, and it is
    /// the winner's — the intermediate state never reaches disk.</summary>
    [Fact]
    public async Task One_page_holding_a_task_twice_writes_the_winner_once()
    {
        var store = new InMemoryTaskStore();
        var merge = new TaskFeedMerge(new TaskReplication(store));

        var id = Guid.NewGuid();
        var older = TaskChanges.Record(TaskChanges.Change("Older", Noon, id), Earlier, serverTimestamp: 100);
        var newer = TaskChanges.Record(TaskChanges.Change("Newer", Noon.AddMinutes(1), id), Later, serverTimestamp: 200);

        var outcome = await merge.ApplyAsync([older, newer], TestContext.Current.CancellationToken);

        Assert.Equal(1, outcome.Applied);
        Assert.Single(store.Writes);
        Assert.Equal("Newer", store.Tasks[id].Title);
    }

    // --- The apply-against-local decision -----------------------------------

    /// <summary>
    /// Two devices editing one task while one of them is offline, and the state
    /// they are in once both have synced. They agree because both ends apply one
    /// rule — a document never moves backwards. The replica refuses the older
    /// push (<c>TaskChangePrecedence</c>; the double below applies the same
    /// rule), so the laptop's nine o'clock copy never lands there, and the
    /// laptop takes the ten o'clock copy on its pull. The desktop's own pull is
    /// its echo and changes nothing.
    /// <para>
    /// This used to converge the other way — on whichever push reached the
    /// replica last, per the ADR's original "ordering authority is the server" —
    /// and the device took an older copy over a row it had already pushed to
    /// make that hold. Both orderings lose the laptop's edit or the desktop's;
    /// only the old one could also un-complete a task on the machine that had
    /// completed it, which is the case the reproduction above pins.
    /// </para>
    /// </summary>
    [Fact]
    public async Task Two_devices_converge_on_the_later_stamped_edit()
    {
        var id = Guid.NewGuid();
        var replica = new ReplicaDouble();

        // The laptop edited at nine and went offline without syncing.
        var laptop = new InMemoryTaskStore();
        laptop.Seed(TaskChanges.Task("Edited on the laptop at nine", Noon.AddHours(-3), id));

        // The desktop edited at ten and synced straight away.
        var desktop = new InMemoryTaskStore();
        desktop.Seed(TaskChanges.Task("Edited on the desktop at ten", Noon.AddHours(-2), id));
        Assert.True(replica.Push(desktop.Tasks[id], Later));

        // Evening: the laptop finally syncs. Its push is refused as stale, and
        // its pull hands it the desktop's copy.
        Assert.False(replica.Push(laptop.Tasks[id], Earlier));

        await new TaskFeedMerge(new TaskReplication(laptop))
            .ApplyAsync(replica.Feed(), TestContext.Current.CancellationToken);

        var echo = await new TaskFeedMerge(new TaskReplication(desktop))
            .ApplyAsync(replica.Feed(), TestContext.Current.CancellationToken);

        Assert.Equal("Edited on the desktop at ten", laptop.Tasks[id].Title);
        Assert.Equal("Edited on the desktop at ten", desktop.Tasks[id].Title);
        Assert.Equal(0, echo.Applied);
    }

    /// <summary>
    /// The same shape with a deletion. A tombstone stamped after the edit deletes
    /// the task on the other device; a tombstone stamped before it is the older
    /// version and is refused at the replica like any other — so a task edited
    /// after somebody else deleted it comes back on both machines rather than
    /// vanishing on one of them.
    /// </summary>
    [Fact]
    public async Task A_later_stamped_tombstone_deletes_the_task_on_the_other_device()
    {
        var id = Guid.NewGuid();
        var replica = new ReplicaDouble();

        var desktop = new InMemoryTaskStore();
        desktop.Seed(TaskChanges.Task("Edited on the desktop at ten", Noon.AddHours(-2), id));
        Assert.True(replica.Push(desktop.Tasks[id], Later));

        var laptop = new InMemoryTaskStore();
        laptop.Seed(TaskChanges.Task(
            "Deleted on the laptop at eleven", Noon.AddHours(-1), id, deletedAt: Noon.AddHours(-1)));
        Assert.True(replica.Push(laptop.Tasks[id], Earlier));

        await new TaskFeedMerge(new TaskReplication(desktop))
            .ApplyAsync(replica.Feed(), TestContext.Current.CancellationToken);

        Assert.NotNull(desktop.Tasks[id].DeletedAt);
        Assert.Null(await desktop.GetAsync(id, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task An_earlier_stamped_tombstone_is_refused_and_the_edit_stands_on_both_devices()
    {
        var id = Guid.NewGuid();
        var replica = new ReplicaDouble();

        var desktop = new InMemoryTaskStore();
        desktop.Seed(TaskChanges.Task("Edited on the desktop at ten", Noon.AddHours(-2), id));
        Assert.True(replica.Push(desktop.Tasks[id], Later));

        var laptop = new InMemoryTaskStore();
        laptop.Seed(TaskChanges.Task(
            "Deleted on the laptop at nine", Noon.AddHours(-3), id, deletedAt: Noon.AddHours(-3)));
        Assert.False(replica.Push(laptop.Tasks[id], Earlier));

        await new TaskFeedMerge(new TaskReplication(laptop))
            .ApplyAsync(replica.Feed(), TestContext.Current.CancellationToken);

        await new TaskFeedMerge(new TaskReplication(desktop))
            .ApplyAsync(replica.Feed(), TestContext.Current.CancellationToken);

        Assert.Null(laptop.Tasks[id].DeletedAt);
        Assert.Equal("Edited on the desktop at ten", laptop.Tasks[id].Title);
        Assert.Null(desktop.Tasks[id].DeletedAt);
    }

    /// <summary>
    /// A restore travels the way the deletion it undoes did. <c>TaskItem.Restore</c>
    /// stamps the live copy past the tombstone, so it is the later version at the
    /// replica and on the device still holding the tombstone, and the task comes
    /// back there too rather than staying deleted on one machine.
    /// </summary>
    [Fact]
    public async Task A_task_restored_on_one_device_comes_back_on_the_other()
    {
        var id = Guid.NewGuid();
        var replica = new ReplicaDouble();

        var desktop = new InMemoryTaskStore();
        desktop.Seed(TaskChanges.Task("Deleted with its source", Noon, id, deletedAt: Noon));
        Assert.True(replica.Push(desktop.Tasks[id], Later));

        var laptop = new InMemoryTaskStore();
        laptop.Seed(TaskChanges.Task("Deleted with its source", Noon, id, deletedAt: Noon));
        laptop.Tasks[id].Restore();
        Assert.True(replica.Push(laptop.Tasks[id], Earlier));

        await new TaskFeedMerge(new TaskReplication(desktop))
            .ApplyAsync(replica.Feed(), TestContext.Current.CancellationToken);

        Assert.Null(desktop.Tasks[id].DeletedAt);
        Assert.NotNull(await desktop.GetAsync(id, TestContext.Current.CancellationToken));
    }

    /// <summary>
    /// Work this machine has done and not yet sent is the older-inbound case
    /// everybody thinks of first: the edit will win on its own next push, and
    /// taking the older inbound copy now would lose it before it ever left. The
    /// rule needs no watermark to say so — older is older.
    /// </summary>
    [Fact]
    public async Task An_unpushed_local_edit_survives_an_older_inbound_document()
    {
        var store = new InMemoryTaskStore();
        var merge = new TaskFeedMerge(new TaskReplication(store));

        var id = Guid.NewGuid();
        store.Seed(TaskChanges.Task("Edited here and not sent yet", Noon.AddHours(2), id));

        var inbound = TaskChanges.Record(
            TaskChanges.Change("Older, from the replica", Noon.AddHours(1), id), Later, serverTimestamp: 900);

        var outcome = await merge.ApplyAsync([inbound], TestContext.Current.CancellationToken);

        Assert.Equal(0, outcome.Applied);
        Assert.Empty(store.Writes);
        Assert.Equal("Edited here and not sent yet", store.Tasks[id].Title);
    }

    /// <summary>
    /// The reproduction: a task completed at ten and pushed, then an older copy
    /// of it handed down by the replica. The old rule took the older copy because
    /// the local row sat at the watermark — "the replica is authoritative for
    /// anything already sent" — and un-completed the task on the machine that had
    /// completed it. The replica refuses a push that would move a document
    /// backwards; the device refuses a pull that would, for the same reason.
    /// </summary>
    [Fact]
    public async Task An_older_document_never_overwrites_a_newer_local_copy_even_one_already_pushed()
    {
        var store = new InMemoryTaskStore();
        var merge = new TaskFeedMerge(new TaskReplication(store));

        var id = Guid.NewGuid();
        store.Seed(TaskChanges.Task("Completed here at ten", Noon.AddHours(-2), id));

        var inbound = TaskChanges.Record(
            TaskChanges.Change("Older copy from the replica", Noon.AddHours(-3), id), Later, serverTimestamp: 900);

        // The local row has been pushed and accepted — nothing here is unsent.
        var outcome = await merge.ApplyAsync([inbound], TestContext.Current.CancellationToken);

        Assert.Equal(0, outcome.Applied);
        Assert.Empty(store.Writes);
        Assert.Equal("Completed here at ten", store.Tasks[id].Title);
    }

    /// <summary>
    /// A device that pulls twice without pushing in between — which is every
    /// page after the first of one pull — takes each later version as it comes.
    /// Pinned because a rule that consulted the push watermark could read a row
    /// this device received as an un-pushed local edit and refuse everything
    /// after the first version it was handed.
    /// </summary>
    [Fact]
    public async Task A_later_document_still_lands_on_a_device_that_has_never_pushed()
    {
        var store = new InMemoryTaskStore();
        var merge = new TaskFeedMerge(new TaskReplication(store));

        var id = Guid.NewGuid();
        var first = TaskChanges.Record(TaskChanges.Change("First version", Noon, id), Later, serverTimestamp: 100);
        var second = TaskChanges.Record(
            TaskChanges.Change("Second version", Noon.AddMinutes(5), id), Later, serverTimestamp: 200);

        Assert.Equal(1, (await merge.ApplyAsync([first], TestContext.Current.CancellationToken)).Applied);
        Assert.Equal(1, (await merge.ApplyAsync([second], TestContext.Current.CancellationToken)).Applied);

        Assert.Equal("Second version", store.Tasks[id].Title);
    }

    // --- Documents this build cannot read -----------------------------------

    /// <summary>
    /// A token this build has no member for. It is a real arrival rather than a
    /// hypothetical one — the wire carries the store's own opaque tokens and
    /// this repository has already retired one (<c>follow_up</c>), so a newer
    /// build or the phone can write a word this one has never seen.
    /// <para>
    /// Throwing would escape the <c>Result</c> contract and leave the pull cursor
    /// where it was, which means the same page replays and throws again on every
    /// future sync: one document stops the device receiving anything, ever. The
    /// rest of the page still lands and the run carries on.
    /// </para>
    /// </summary>
    [Fact]
    public async Task An_unreadable_document_is_skipped_and_the_rest_of_the_page_still_lands()
    {
        var store = new InMemoryTaskStore();
        var merge = new TaskFeedMerge(new TaskReplication(store));

        var unreadable = TaskChanges.Record(Retokenized(TaskChanges.Change("From a newer build", Noon)), Later, 100);
        var readable = TaskChanges.Record(TaskChanges.Change("From a build like this one", Noon), Earlier, 101);

        var outcome = await merge.ApplyAsync([unreadable, readable], TestContext.Current.CancellationToken);

        Assert.Equal(1, outcome.Applied);
        Assert.Equal(1, outcome.Skipped);
        Assert.Equal("From a build like this one", store.Tasks[readable.Change.Id].Title);
        Assert.DoesNotContain(unreadable.Change.Id, store.Tasks.Keys);
    }

    /// <summary>A status this build cannot parse. Any of the three enum-ish
    /// fields would do; the status is the one whose vocabulary has actually
    /// changed here before.</summary>
    private static TaskChange Retokenized(TaskChange change) =>
        change with { Task = change.Task with { Status = "awaiting_review" } };

    // --- Mapping ------------------------------------------------------------

    /// <summary>
    /// The stamp survives the mapping. It cannot unless
    /// <see cref="TaskItem.LoadStamps"/> is called after every setter: they are
    /// ordinary command-side mutators and each one restamps <c>UpdatedAt</c> to
    /// now, so a mapping that ended anywhere else would give every arriving task
    /// this machine's clock and destroy last-write-wins in both directions.
    /// </summary>
    [Fact]
    public void The_stamps_survive_because_they_are_loaded_last()
    {
        // Carries a sub-item and a projection on purpose: those are mapped by
        // LoadSubItem and AddProjectionRef, the last two things the mapping does
        // before it loads the stamps. Moving LoadStamps above either of them
        // leaves this task stamped with the clock of the machine that read it.
        var source = TaskChanges.Task("Stamped over there", Noon);
        source.AddSubItem("A step");
        source.AddProjectionRef(new ProjectionRef("JSdotNet/Backlog", "42", "issue"));
        source.LoadStamps(Noon, Noon.AddMinutes(30));

        var task = TaskReplicaDocuments.ToTaskItem(TaskReplicaDocuments.ToChange(source));

        Assert.Equal(Noon, task.UpdatedAt);
        Assert.Equal(Noon.AddMinutes(30), task.DeletedAt);
    }

    /// <summary>Every field a task carries goes out and comes back. A field
    /// added to one side of the mapping and forgotten on the other survives the
    /// push and vanishes on the pull, which looks like the other machine
    /// clearing it.</summary>
    [Fact]
    public void A_task_round_trips_through_the_wire_shape()
    {
        var original = TaskChanges.Task("Round trip", Noon);
        original.UpdateContent("The body.");
        original.ChangePriority(Priority.High);
        original.OverrideStatus(EntryStatus.InProgress, new DateOnly(2026, 1, 1));
        original.SetOrder(7);
        original.SetArea("repos");
        original.SetEffort(5);
        original.SetDueOn(new DateOnly(2026, 9, 30));
        original.SetReminder(new DateTime(2026, 9, 29, 9, 0, 0, DateTimeKind.Unspecified));
        original.SetInMyDayOn(new DateOnly(2026, 9, 7));
        original.SetCompletedOn(new DateOnly(2026, 9, 22));
        original.SetStartedOn(new DateOnly(2026, 9, 2));
        original.SetBlockedSince(new DateOnly(2026, 10, 5));
        original.SetView(EntryView.Steps);
        original.SetTags(["release"]);
        original.SetRepoIds(["JSdotNet/Backlog"]);
        original.SetDependsOn(["another-task"]);
        original.SetDevbookReferences([".devbook/domain/tasks/domain.md#task", ".devbook/arc42/adr/0007.md"]);
        original.SetImportPlanId("plan-1");
        original.SetImportItemId("item-1");
        original.SetAttachment(new Attachment(@"C:\notes"));
        original.AddSubItem("A step", "with a note");
        original.AddProjectionRef(new ProjectionRef("JSdotNet/Backlog", "42", "issue"));
        original.LoadStamps(Noon, null);

        var restored = TaskReplicaDocuments.ToTaskItem(TaskReplicaDocuments.ToChange(original));

        Assert.Equal(original.Id, restored.Id);
        Assert.Equal(original.Title, restored.Title);
        Assert.Equal(original.ContentMd, restored.ContentMd);
        Assert.Equal(original.Type, restored.Type);
        Assert.Equal(original.Status, restored.Status);
        Assert.Equal(original.Priority, restored.Priority);
        Assert.Equal(original.Order, restored.Order);
        Assert.Equal(original.Area, restored.Area);
        Assert.Equal(original.CreatedAt, restored.CreatedAt);
        Assert.Equal(original.Effort, restored.Effort);
        Assert.Equal(original.DueOn, restored.DueOn);
        Assert.Equal(original.RemindAt, restored.RemindAt);
        Assert.Equal(original.InMyDayOn, restored.InMyDayOn);
        Assert.Equal(original.CompletedOn, restored.CompletedOn);
        Assert.Equal(new DateOnly(2026, 9, 2), restored.StartedOn);
        Assert.Equal(new DateOnly(2026, 10, 5), restored.BlockedSince);
        Assert.Equal(original.View, restored.View);
        Assert.Equal(original.Tags, restored.Tags);
        Assert.Equal(original.RepoIds, restored.RepoIds);
        Assert.Equal(original.DependsOn, restored.DependsOn);
        Assert.Equal([".devbook/domain/tasks/domain.md#task", ".devbook/arc42/adr/0007.md"], restored.DevbookReferences);
        Assert.Equal(original.ImportPlanId, restored.ImportPlanId);
        Assert.Equal(original.ImportItemId, restored.ImportItemId);
        Assert.Equal(original.Attachment?.Path, restored.Attachment?.Path);
        Assert.Equal(original.UpdatedAt, restored.UpdatedAt);

        var subItem = Assert.Single(restored.SubItems);
        Assert.Equal(original.SubItems[0].Id, subItem.Id);
        Assert.Equal("A step", subItem.Title);
        Assert.Equal("with a note", subItem.Notes);

        var projection = Assert.Single(restored.ProjectionRefs);
        Assert.Equal("42", projection.ExternalId);
    }

    /// <summary>
    /// The hand-set block rides as a field of its own, because the metadata line
    /// its token lives on is not in <c>ContentMd</c> — re-parsing the body would
    /// find nothing. Last and defaulted like <c>StartedOn</c>: a task that is not
    /// marked writes null, and a document from a build that never heard of the
    /// mark reads as not marked — while the pulled task's stamp stays the one the
    /// exchange carried.
    /// </summary>
    [Fact]
    public void A_hand_set_block_crosses_the_wire_and_an_older_document_reads_as_unmarked()
    {
        var marked = TaskChanges.Task("Wait for the vendor", Noon);
        marked.SetBlockedSince(new DateOnly(2026, 10, 5));
        marked.LoadStamps(Noon, null);

        var payload = TaskReplicaDocuments.ToPayload(marked);
        Assert.Equal(new DateOnly(2026, 10, 5), payload.BlockedSince);

        var restored = TaskReplicaDocuments.ToTaskItem(TaskReplicaDocuments.ToChange(marked));
        Assert.Equal(new DateOnly(2026, 10, 5), restored.BlockedSince);
        Assert.Equal(Noon, restored.UpdatedAt);

        var older = TaskReplicaDocuments.ToTaskItem(new TaskChange(marked.Id, Noon, null, payload with { BlockedSince = null }));
        Assert.Null(older.BlockedSince);
    }

    /// <summary>
    /// The notification whose answer filed a follow-up rides as a member of its own,
    /// last and defaulted: a follow-up pulled on the other device still knows the
    /// answer it came from, so a redelivery there files nothing — and a document from
    /// a build that never heard of it reads as filed from no answer.
    /// </summary>
    [Fact]
    public void The_notification_a_follow_up_was_filed_from_crosses_the_wire_and_an_older_document_reads_as_none()
    {
        var notification = Guid.NewGuid();
        var followUp = new TaskItem(
            Guid.NewGuid(), "Follow-up: Show the empty state", "Words", EntryType.Prompt, EntryStatus.Ready, Priority.Medium,
            repoIds: null, tags: ["+notifications"], sourceInboxId: null, createdAt: Noon,
            sourceNotificationId: notification);
        followUp.LoadStamps(Noon, null);

        var payload = TaskReplicaDocuments.ToPayload(followUp);
        Assert.Equal(notification, payload.SourceNotificationId);

        var restored = TaskReplicaDocuments.ToTaskItem(TaskReplicaDocuments.ToChange(followUp));
        Assert.Equal(notification, restored.SourceNotificationId);
        Assert.Equal(Noon, restored.UpdatedAt);

        var older = TaskReplicaDocuments.ToTaskItem(new TaskChange(followUp.Id, Noon, null, payload with { SourceNotificationId = null }));
        Assert.Null(older.SourceNotificationId);
    }

    /// <summary>
    /// The agenda time rides as two plain values of its own, for the reason the
    /// block does: its tokens live on the metadata line, which is not in
    /// <c>ContentMd</c>. Through the JSON the service stores, back into a task on
    /// the other device, it lands as the same slot in the same My Day — and a
    /// document from a build that never heard of it reads as having none.
    /// </summary>
    [Fact]
    public void An_agenda_time_round_trips_through_the_wire_and_an_older_document_reads_as_none()
    {
        var placed = TaskChanges.Task("Standup", Noon);
        placed.SetInMyDayOn(new DateOnly(2026, 10, 7));
        placed.SetAgendaTime(new AgendaTime(new TimeOnly(10, 45), 45));
        placed.LoadStamps(Noon, null);

        var payload = TaskReplicaDocuments.ToPayload(placed);
        Assert.Equal("10:45", payload.AgendaAt);
        Assert.Equal(45, payload.AgendaMinutes);

        var json = System.Text.Json.JsonSerializer.Serialize(
            TaskReplicaDocuments.ToChange(placed),
            new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web));
        var pulled = System.Text.Json.JsonSerializer.Deserialize<TaskChange>(
            json,
            new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web))!;

        var restored = TaskReplicaDocuments.ToTaskItem(pulled);
        Assert.Equal(new DateOnly(2026, 10, 7), restored.InMyDayOn);
        Assert.Equal(new AgendaTime(new TimeOnly(10, 45), 45), restored.AgendaTime);
        Assert.Equal(Noon, restored.UpdatedAt);

        var older = TaskReplicaDocuments.ToTaskItem(
            new TaskChange(placed.Id, Noon, null, payload with { AgendaAt = null, AgendaMinutes = null }));
        Assert.Null(older.AgendaTime);
    }

    /// <summary>A task in My Day with no slot sends neither value, and one moved
    /// to another day sends neither either: the move dropped its slot.</summary>
    [Fact]
    public void A_task_with_no_agenda_time_sends_no_agenda_values()
    {
        var unplaced = TaskChanges.Task("Anytime today", Noon);
        unplaced.SetInMyDayOn(new DateOnly(2026, 10, 7));

        var moved = TaskChanges.Task("Moved to tomorrow", Noon);
        moved.SetInMyDayOn(new DateOnly(2026, 10, 7));
        moved.SetAgendaTime(new AgendaTime(new TimeOnly(10, 45), 45));
        moved.SetInMyDayOn(new DateOnly(2026, 10, 8));

        foreach (var payload in new[] { TaskReplicaDocuments.ToPayload(unplaced), TaskReplicaDocuments.ToPayload(moved) })
        {
            Assert.Null(payload.AgendaAt);
            Assert.Null(payload.AgendaMinutes);
        }
    }

    /// <summary>
    /// The Devbook references arrived after the contract did, so they ride last and
    /// defaulted: a task pointing at nothing writes no list at all — its document
    /// serialises exactly as it did before — and a document from a build that never
    /// heard of them reads as pointing at nothing, which is what it did.
    /// </summary>
    [Fact]
    public void Devbook_references_are_absent_from_the_wire_until_a_task_has_some()
    {
        var task = TaskChanges.Task("No chapters", Noon);
        task.LoadStamps(Noon, null);

        var payload = TaskReplicaDocuments.ToPayload(task);
        Assert.Null(payload.DevbookReferences);

        var restored = TaskReplicaDocuments.ToTaskItem(new TaskChange(task.Id, Noon, null, payload with { DevbookReferences = null }));
        Assert.Empty(restored.DevbookReferences);
    }

    /// <summary>
    /// The planned hours ride last and defaulted, as the Devbook references do: a task
    /// with none writes no list — its document serialises as it did before — a task with
    /// some carries them whole, and a document from a build that never heard of them
    /// reads as having none.
    /// </summary>
    [Fact]
    public void Planned_hours_cross_the_wire_and_an_older_document_reads_as_having_none()
    {
        var none = TaskChanges.Task("Nothing planned", Noon);
        none.LoadStamps(Noon, null);
        Assert.Null(TaskReplicaDocuments.ToPayload(none).PlannedHours);

        var planned = TaskChanges.Task("Refactor sync", Noon);
        planned.SetPlannedHours([PlannedHoursBlock.Create(new DateOnly(2026, 10, 12), 3m), PlannedHoursBlock.Create(new DateOnly(2026, 10, 13), 1.5m)]);
        planned.LoadStamps(Noon, null);

        var payload = TaskReplicaDocuments.ToPayload(planned);
        Assert.Equal(2, payload.PlannedHours!.Count);

        var restored = TaskReplicaDocuments.ToTaskItem(TaskReplicaDocuments.ToChange(planned));
        Assert.Equal(planned.PlannedHours, restored.PlannedHours);
        Assert.Equal(Noon, restored.UpdatedAt);

        var older = TaskReplicaDocuments.ToTaskItem(new TaskChange(planned.Id, Noon, null, payload with { PlannedHours = null }));
        Assert.Empty(older.PlannedHours);
    }

    /// <summary>A newer document carries them across, and the device that pulls
    /// it gets the list the other machine set, whole — the merge is whole-document
    /// last-write-wins, as it is for every other list on the task.</summary>
    [Fact]
    public void A_pulled_document_carries_its_devbook_references_whole()
    {
        var there = TaskChanges.Task("Linked elsewhere", Noon);
        there.SetDevbookReferences([".devbook/domain/tasks/domain.md#task"]);
        there.LoadStamps(Noon, null);

        var change = TaskReplicaDocuments.ToChange(there);
        Assert.Equal([".devbook/domain/tasks/domain.md#task"], change.Task.DevbookReferences);

        var here = TaskReplicaDocuments.ToTaskItem(change);
        Assert.Equal([".devbook/domain/tasks/domain.md#task"], here.DevbookReferences);
        Assert.Equal(Noon, here.UpdatedAt);
    }

    /// <summary>A linked task's source reference crosses the wire whole — flags
    /// included — and comes back equal, without the pull restamping the
    /// task.</summary>
    [Fact]
    public void A_source_reference_round_trips_through_the_wire_shape()
    {
        var source = new SourceRef(
            "github", "JSdotNet/Backlog", "I_kwDO42", "https://github.com/JSdotNet/Backlog/issues/42", "#42",
            "Job", "open", Noon.AddDays(-1), [LinkedTaskFlags.DoneLocally, LinkedTaskFlags.DeletedWithSource],
            Backlog.Modules.Work.Contracts.Tasks.Connectors.NormalisedSourceState.Open,
            "The title at the source");
        var task = TaskChanges.Task("Linked", Noon);
        task.SetSourceRef(source);
        task.LoadStamps(Noon, null);

        var change = TaskReplicaDocuments.ToChange(task);
        Assert.NotNull(change.Task.SourceRef);
        Assert.Equal("github", change.Task.SourceRef.ConnectorId);
        Assert.Equal([LinkedTaskFlags.DeletedWithSource, LinkedTaskFlags.DoneLocally], change.Task.SourceRef.Flags!);
        Assert.Equal("open", change.Task.SourceRef.NormalisedState);
        Assert.Equal("The title at the source", change.Task.SourceRef.SourceTitle);

        var restored = TaskReplicaDocuments.ToTaskItem(change);
        Assert.Equal(source, restored.SourceRef);
        Assert.Equal(Backlog.Modules.Work.Contracts.Tasks.Connectors.NormalisedSourceState.Open, restored.SourceRef!.NormalisedState);
        Assert.Equal("The title at the source", restored.SourceRef.SourceTitle);
        Assert.Equal(Noon, restored.UpdatedAt);
    }

    /// <summary>A reference that is not blocked sends neither blocked member, so its
    /// document serialises as it did before they existed — and a document from a
    /// build that never sent them reads as not blocked.</summary>
    [Fact]
    public void A_source_reference_that_is_not_blocked_sends_no_blocked_members()
    {
        var task = TaskChanges.Task("Linked", Noon);
        task.SetSourceRef(new SourceRef("github", "JSdotNet/Backlog", "I_1", "u", "#1", null, "open", Noon));
        task.LoadStamps(Noon, null);
        var options = new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web)
        {
            DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
        };

        var payload = TaskReplicaDocuments.ToPayload(task);
        Assert.Null(payload.SourceRef!.Blocked);
        Assert.Null(payload.SourceRef.BlockedReason);
        Assert.DoesNotContain("blocked", System.Text.Json.JsonSerializer.Serialize(payload.SourceRef, options), StringComparison.OrdinalIgnoreCase);

        const string older = """
            {"connectorId":"github","target":"JSdotNet/Backlog","externalId":"I_1","url":"u","displayKey":"#1",
             "sourceState":"open","sourceUpdatedAt":"2026-10-01T08:00:00+00:00","normalisedState":"open"}
            """;
        var olderPayload = System.Text.Json.JsonSerializer.Deserialize<SourceRefPayload>(older, options);
        var restored = TaskReplicaDocuments.ToTaskItem(new TaskChange(task.Id, Noon, null, payload with { SourceRef = olderPayload }));

        Assert.NotNull(restored.SourceRef);
        Assert.False(restored.SourceRef.Blocked);
        Assert.Null(restored.SourceRef.BlockedReason);
    }

    /// <summary>The source's word that an item is blocked crosses the wire with its
    /// reason; a reference that is not blocked carries neither, so a document from an
    /// older build reads as not blocked.</summary>
    [Fact]
    public void A_blocked_source_reference_round_trips_through_the_wire_shape()
    {
        var task = TaskChanges.Task("Blocked", Noon);
        task.SetSourceRef(new SourceRef("github", "JSdotNet/Backlog", "I_9", "u", "#9", null, "open", Noon)
        {
            Blocked = true,
            BlockedReason = "Waiting on the design review",
        });
        task.LoadStamps(Noon, null);

        var change = TaskReplicaDocuments.ToChange(task);
        Assert.True(change.Task.SourceRef!.Blocked);
        Assert.Equal("Waiting on the design review", change.Task.SourceRef.BlockedReason);
        Assert.Equal(task.SourceRef, TaskReplicaDocuments.ToTaskItem(change).SourceRef);

        var older = change with { Task = change.Task with { SourceRef = change.Task.SourceRef with { Blocked = null, BlockedReason = null } } };
        var restored = TaskReplicaDocuments.ToTaskItem(older).SourceRef!;
        Assert.False(restored.Blocked);
        Assert.Null(restored.BlockedReason);
    }

    /// <summary>What the item waits on at the source crosses the wire; a reference
    /// that waits on nothing sends no member, and a document from an older build
    /// reads as waiting on nothing.</summary>
    [Fact]
    public void What_a_source_item_waits_on_round_trips_through_the_wire_shape()
    {
        var task = TaskChanges.Task("Waiting", Noon);
        task.SetSourceRef(new SourceRef("github", "JSdotNet/Backlog", "I_9", "u", "#9", null, "open", Noon)
        {
            WaitsOn = ["I_1", "I_2"],
        });
        task.LoadStamps(Noon, null);

        var change = TaskReplicaDocuments.ToChange(task);
        Assert.Equal(["I_1", "I_2"], change.Task.SourceRef!.WaitsOn);
        Assert.Equal(task.SourceRef, TaskReplicaDocuments.ToTaskItem(change).SourceRef);

        var older = change with { Task = change.Task with { SourceRef = change.Task.SourceRef with { WaitsOn = null } } };
        Assert.Empty(TaskReplicaDocuments.ToTaskItem(older).SourceRef!.WaitsOn);

        var free = TaskChanges.Task("Free", Noon);
        free.SetSourceRef(new SourceRef("github", "JSdotNet/Backlog", "I_8", "u", "#8", null, "open", Noon));
        Assert.Null(TaskReplicaDocuments.ToPayload(free).SourceRef!.WaitsOn);
    }

    /// <summary>Why the source refused to finish the item crosses the wire, so the
    /// person's other machine shows it too; a document from an older build carries
    /// none and reads with none, and a reference with none sends no member.</summary>
    [Fact]
    public void A_write_back_refusal_round_trips_through_the_wire_shape()
    {
        var task = TaskChanges.Task("Refused", Noon);
        task.SetSourceRef(new SourceRef("github", "JSdotNet/Backlog", "I_10", "u", "#10", null, "open", Noon)
        {
            WriteBackRefusal = "GitHub refused (403): Resource not accessible by personal access token",
        });
        task.LoadStamps(Noon, null);

        var change = TaskReplicaDocuments.ToChange(task);
        Assert.Equal("GitHub refused (403): Resource not accessible by personal access token", change.Task.SourceRef!.WriteBackRefusal);
        Assert.Equal(task.SourceRef, TaskReplicaDocuments.ToTaskItem(change).SourceRef);

        var older = change with { Task = change.Task with { SourceRef = change.Task.SourceRef with { WriteBackRefusal = null } } };
        Assert.Null(TaskReplicaDocuments.ToTaskItem(older).SourceRef!.WriteBackRefusal);

        var options = new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web)
        {
            DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
        };
        Assert.DoesNotContain("writeBackRefusal", System.Text.Json.JsonSerializer.Serialize(older.Task.SourceRef, options), StringComparison.Ordinal);
    }

    /// <summary>A local task writes no source reference — its document serialises
    /// as it did before — and a document from a build that never heard of one reads
    /// as local work.</summary>
    [Fact]
    public void A_source_reference_is_absent_from_the_wire_on_local_work()
    {
        var task = TaskChanges.Task("Local", Noon);
        task.LoadStamps(Noon, null);

        var payload = TaskReplicaDocuments.ToPayload(task);
        Assert.Null(payload.SourceRef);

        var restored = TaskReplicaDocuments.ToTaskItem(new TaskChange(task.Id, Noon, null, payload with { SourceRef = null }));
        Assert.Null(restored.SourceRef);
    }

    /// <summary>A reference from a build that kept no normalised state reads back with
    /// none, and a state word this build does not know reads as none too rather than
    /// failing the document.</summary>
    [Theory]
    [InlineData(null)]
    [InlineData("reopened-later")]
    public void A_source_reference_with_no_readable_normalised_state_reads_as_none(string? state)
    {
        var task = TaskChanges.Task("Linked", Noon);
        task.LoadStamps(Noon, null);
        var payload = TaskReplicaDocuments.ToPayload(task) with
        {
            SourceRef = new SourceRefPayload("github", "JSdotNet/Backlog", "I_1", "u", "#1", null, "open", Noon, null, state),
        };

        var restored = TaskReplicaDocuments.ToTaskItem(new TaskChange(task.Id, Noon, null, payload));

        Assert.NotNull(restored.SourceRef);
        Assert.Null(restored.SourceRef.NormalisedState);
    }

    /// <summary>A document from a newer build whose source reference carries a
    /// property this build has no member for keeps it on the way back out, the way
    /// the payload itself does.</summary>
    [Fact]
    public void A_source_reference_keeps_what_this_build_cannot_read()
    {
        const string json = """
            {"connectorId":"github","target":"JSdotNet/Backlog","externalId":"I_1","url":"u","displayKey":"#1",
             "sourceState":"open","sourceUpdatedAt":"2026-10-01T08:00:00+00:00","priority":"p1"}
            """;
        var options = new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web);

        var payload = System.Text.Json.JsonSerializer.Deserialize<SourceRefPayload>(json, options);

        Assert.NotNull(payload);
        Assert.Contains("\"priority\":\"p1\"", System.Text.Json.JsonSerializer.Serialize(payload, options), StringComparison.Ordinal);
    }

    /// <summary>The opaque tokens the payload carries are the ones the local
    /// store already writes, so a status crosses the wire as the same word the
    /// database holds rather than as a number whose meaning moves.</summary>
    [Fact]
    public void The_wire_carries_the_stores_own_tokens()
    {
        var task = TaskChanges.Task("Tokenized", Noon);
        task.OverrideStatus(EntryStatus.InProgress, new DateOnly(2026, 1, 1));
        task.LoadStamps(Noon, null);

        TaskPayload payload = TaskReplicaDocuments.ToPayload(task);

        Assert.Equal("in_progress", payload.Status);
        Assert.Equal("task", payload.Type);
        Assert.Equal("medium", payload.Priority);
    }

    // --- What the log says arrived ----------------------------------------------

    /// <summary>A page is recorded as one change to the log, so the footer
    /// redraws once per page rather than once per document written.</summary>
    [Fact]
    public async Task A_page_is_recorded_with_one_change_to_the_log()
    {
        var activity = new SyncActivityLog();
        var raised = 0;
        activity.Changed += () => raised++;

        var page = new[] { "One", "Two", "Three" }
            .Select((title, i) => TaskChanges.Record(TaskChanges.Change(title, Noon.AddMinutes(i)), Earlier, serverTimestamp: 100 + i))
            .ToArray();

        var outcome = await new TaskFeedMerge(new TaskReplication(new InMemoryTaskStore()), activity: activity)
            .ApplyAsync(page, TestContext.Current.CancellationToken);

        Assert.Equal(3, outcome.Applied);
        Assert.Equal(1, raised);
        Assert.Equal(["One", "Three", "Two"], activity.Snapshot().Select(entry => entry.Title).Order().ToArray());
    }

    /// <summary>What a page wrote before a write failed did land, so the log
    /// still lists it: recorded once the page stops, however it stops.</summary>
    [Fact]
    public async Task What_a_page_wrote_before_a_write_failed_is_still_recorded()
    {
        var activity = new SyncActivityLog();
        var raised = 0;
        activity.Changed += () => raised++;

        var failing = TaskChanges.Change("Cannot be saved", Noon.AddMinutes(2));
        var page = new[]
        {
            TaskChanges.Record(TaskChanges.Change("Saved first", Noon), Earlier, serverTimestamp: 100),
            TaskChanges.Record(TaskChanges.Change("Saved second", Noon.AddMinutes(1)), Earlier, serverTimestamp: 101),
            TaskChanges.Record(failing, Earlier, serverTimestamp: 102),
        };

        var merge = new TaskFeedMerge(new TaskReplication(new SaveFailingTaskStore(new InMemoryTaskStore(), failing.Id)), activity: activity);

        await Assert.ThrowsAsync<IOException>(() => merge.ApplyAsync(page, TestContext.Current.CancellationToken));

        Assert.Equal(1, raised);
        Assert.Equal(["Saved first", "Saved second"], activity.Snapshot().Select(entry => entry.Title).Order().ToArray());
    }

    /// <summary>The store, failing the save of one task the way a full disk or a
    /// locked database file would.</summary>
    // Differs from InMemoryTaskRepository: wraps the store and fails one task's save.
    private sealed class SaveFailingTaskStore(InMemoryTaskStore inner, Guid failing) : ITaskRepository
    {
        public Task SaveAsync(TaskItem task, CancellationToken cancellationToken = default) =>
            task.Id == failing ? throw new IOException("The disk is full.") : inner.SaveAsync(task, cancellationToken);

        public Task<TaskItem?> GetAsync(Guid id, CancellationToken cancellationToken = default) => inner.GetAsync(id, cancellationToken);

        public Task<TaskItem?> GetIncludingDeletedAsync(Guid id, CancellationToken cancellationToken = default) => inner.GetIncludingDeletedAsync(id, cancellationToken);

        public Task<IReadOnlyList<TaskItem>> ListAsync(CancellationToken cancellationToken = default) => inner.ListAsync(cancellationToken);

        public Task<IReadOnlyList<TaskItem>> ListChangedSinceAsync(DateTimeOffset since, CancellationToken cancellationToken = default) => inner.ListChangedSinceAsync(since, cancellationToken);
    }

    // --- What a pulled write is not ---------------------------------------------

    /// <summary>
    /// A document applied from the replica is written through the same repository a person's edit
    /// goes through, whose saves hand their events on. Heard as a local change, every cycle that
    /// received anything would start another on its heels, so the pulled task carries no event.
    /// Asserted with the write inside a command's reach: the events step sees the pulled task and
    /// finds nothing to hand on.
    /// </summary>
    [Fact]
    public async Task Applying_a_pulled_document_does_not_announce_a_local_change()
    {
        var store = new InMemoryTaskStore();
        await using var provider = LocalChanges.Over(store);
        var heard = LocalChanges.Heard(provider);
        var merge = new TaskFeedMerge(provider.GetRequiredService<ITaskReplication>());

        var page = new[] { TaskChanges.Record(TaskChanges.Change("From the other machine", Noon), Guid.NewGuid(), serverTimestamp: 100) };

        var outcome = await WriteOutsideCommand.RunAsync(
            provider.GetRequiredService<IServiceScopeFactory>(),
            () => merge.ApplyAsync(page, TestContext.Current.CancellationToken));

        Assert.Equal(1, outcome.Applied);
        Assert.Empty(heard);

        // The same repository, written to by anybody else, is still heard.
        await WriteOutsideCommand.RunAsync(provider.GetRequiredService<IServiceScopeFactory>(), async () =>
        {
            await store.SaveAsync(new TaskItem("Typed here", string.Empty, EntryType.Task), TestContext.Current.CancellationToken);
            return true;
        });
        Assert.Equal(["screens", "sync"], heard);
    }

    /// <summary>The next occurrence a pulled tick spawns is this machine's own write: it is shown,
    /// and it reaches the loop that pushes it, although the merge runs in no command.</summary>
    [Fact]
    public async Task An_occurrence_a_pulled_tick_spawned_is_announced_as_a_local_change()
    {
        var store = new InMemoryTaskStore();
        var local = new TaskItem("Water the plants", string.Empty, EntryType.Task);
        local.SetDueOn(new DateOnly(2026, 9, 11));
        local.SetRecurrence(new Recurrence(1, RecurrenceUnit.Week));
        local.LoadStamps(Noon, null);
        store.Seed(local);
        await using var provider = LocalChanges.Over(store);
        var heard = LocalChanges.Heard(provider);

        var ticked = TaskReplicaDocuments.ToTaskItem(TaskReplicaDocuments.ToChange(local));
        ticked.OverrideStatus(EntryStatus.Done, new DateOnly(2026, 9, 7));
        ticked.SetCompletedOn(new DateOnly(2026, 9, 7));
        ticked.LoadStamps(Noon.AddMinutes(5), null);
        await new TaskFeedMerge(provider.GetRequiredService<ITaskReplication>()).ApplyAsync(
            [new TaskChangeRecord(TaskReplicaDocuments.ToChange(ticked), Guid.NewGuid(), 100)], TestContext.Current.CancellationToken);

        Assert.Equal(2, store.Tasks.Count);
        Assert.Equal(["screens", "sync"], heard);
    }

    /// <summary>Work's tasks and its half of the exchange, composed as a head composes them, and
    /// what the screens and the sync loop hear.</summary>
    private static class LocalChanges
    {
        public static ServiceProvider Over(ITaskRepository store) =>
            new ServiceCollection().AddSingleton(store).AddTasksModule().AddWorkSync().BuildServiceProvider();

        public static List<string> Heard(IServiceProvider provider)
        {
            var heard = new List<string>();
            provider.GetRequiredService<ITaskChangeNotice>().Changed += () => heard.Add("screens");
            provider.GetRequiredService<ITaskReplication>().Changed += () => heard.Add("sync");
            return heard;
        }
    }
}

/// <summary>
/// The replica as these tests need it: whole documents, last write wins, and a
/// sequence number standing in for the Cosmos <c>_ts</c> that orders the feed.
/// Deliberately not a double for <c>ITaskReplica</c> — what the convergence
/// cases turn on is the order in which pushes reached the service, and recording
/// that is the whole of what they need.
/// </summary>
/// <summary>
/// The replica as the merge sees it: one document per task, handed out in the
/// order they were written. It refuses a push that is not a later version than
/// the one held — the rule the Sync module's <c>TaskChangePrecedence</c> states,
/// restated here because this project cannot reference that module — and says
/// whether it took the push, the way the service's <c>accepted</c> count does.
/// </summary>
internal sealed class ReplicaDouble
{
    private readonly Dictionary<Guid, TaskChangeRecord> _documents = [];
    private long _sequence;

    public bool Push(TaskItem task, Guid deviceId)
    {
        var change = TaskReplicaDocuments.ToChange(task);

        if (_documents.TryGetValue(change.Id, out var held) && !Supersedes(change, held.Change)) return false;

        _documents[change.Id] = new TaskChangeRecord(change, deviceId, ++_sequence);
        return true;
    }

    private static bool Supersedes(TaskChange inbound, TaskChange stored)
    {
        if (inbound.UpdatedAt != stored.UpdatedAt) return inbound.UpdatedAt > stored.UpdatedAt;

        return inbound.DeletedAt is not null && stored.DeletedAt is null;
    }

    public IReadOnlyList<TaskChangeRecord> Feed() =>
        [.. _documents.Values.OrderBy(document => document.ServerTimestamp)];
}
