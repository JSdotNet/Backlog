using Backlog.Infrastructure.Sqlite.Changes;
using Backlog.Infrastructure.Sqlite.Events;
using Backlog.Infrastructure.Sqlite.Inbox;
using Backlog.Modules.Events;
using Backlog.Modules.Events.Abstractions;
using Backlog.Modules.Events.DomainModels;
using Backlog.Modules.Events.Extensions;
using Backlog.Modules.Inbox;
using Backlog.Modules.Inbox.Abstractions;
using Backlog.Modules.Inbox.Abstractions.DataTransferObjects;
using Backlog.Modules.Inbox.Abstractions.Services;
using Backlog.Modules.Inbox.DomainModels;
using Backlog.Modules.Inbox.Features.DeleteItem;
using Backlog.Modules.Inbox.Features.RouteToBacklog;
using Backlog.Modules.Work.Abstractions.Tasks;
using Backlog.Modules.Work.Tasks.DomainModels;
using Backlog.SharedKernel.Changes;
using Backlog.SharedKernel.Results;

using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Infrastructure.Sqlite.UnitTests;

/// <summary>
/// The inbox items and the knowledge events in the change journal (local ADR 0071 §2):
/// their triggers write the revisions, a triage decision is one change set over the item
/// and the task it makes, and a restore takes each back through its own repository.
/// </summary>
[Collection(SqlitePoolClearingCollection.Name)]
public sealed class SqliteChangeRestoreInboxAndEventsTests : IDisposable
{
    private static readonly IReadOnlySet<DocumentKey> NoOverrides = new HashSet<DocumentKey>();
    private static readonly DateTimeOffset Noon = new(2026, 11, 25, 12, 0, 0, TimeSpan.Zero);

    private readonly TemporaryDirectory _temp = new("backlog-change-restore-inbox");
    private readonly SqliteTaskRepository _tasks;
    private readonly SqliteInboxRepository _inbox;
    private readonly SqliteKnowledgeEventRepository _events;
    private readonly SqliteChangeRestore _restore;
    private readonly SqliteChangeJournal _journal;

    public SqliteChangeRestoreInboxAndEventsTests()
    {
        _tasks = new SqliteTaskRepository(_temp.Path);
        _inbox = new SqliteInboxRepository(_temp.Path);
        _events = new SqliteKnowledgeEventRepository(_temp.Path);
        _restore = new SqliteChangeRestore(_temp.Path, _tasks);
        _journal = new SqliteChangeJournal(_tasks.DatabasePath);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_triage_is_one_change_set_and_its_restore_reopens_the_item_and_tombstones_the_task()
    {
        var item = await CaptureAsync("Call the plumber");
        var router = new RouteToBacklogCommandHandler(_inbox, new TaskTarget(_tasks), TimeProvider.System);

        // No change set current: the person's gesture in the Inbox pane.
        var routed = await router.Handle(new RouteToBacklogCommand(item.Id), Token);
        var taskId = Assert.Single(Assert.IsType<Ok<InboxRoutedDto>>(routed.Value).Value.TaskIds);

        var triage = Assert.Single(await _journal.ListAsync(cancellationToken: Token), entry => entry.ChangeSet.Label == "Triage of Call the plumber");
        Assert.Equal(ChangeActor.Person, triage.ChangeSet.Actor);
        var documents = await _journal.ReadAsync(triage.ChangeSet.Id, Token);
        Assert.Equal(["inbox-item", "task"], documents.Select(document => document.Kind).Order());

        var plan = Assert.IsType<RestorePlan>(await _restore.PlanAsync(triage.ChangeSet.Id, Token));
        Assert.Equal(RestoreAction.Revert, Assert.Single(plan.Steps, step => step.Key.Kind == "inbox-item").Action);
        Assert.Equal(RestoreAction.Tombstone, Assert.Single(plan.Steps, step => step.Key.Kind == "task").Action);
        Assert.Equal(0, plan.ConflictCount);

        var outcome = await _restore.RestoreAsync(triage.ChangeSet.Id, NoOverrides, Token);

        Assert.Equal(2, outcome.Restored);
        var reopened = Assert.IsType<InboxItem>(await _inbox.GetAsync(item.Id, Token));
        Assert.Equal(InboxStatus.Unprocessed, reopened.Status);
        Assert.False(reopened.IsRouted);
        Assert.NotNull(reopened.RestoredAt);
        Assert.Null(await _tasks.GetAsync(taskId, Token));
        Assert.NotNull((await StoredTaskAsync(taskId)).DeletedAt);
    }

    [Fact]
    public async Task A_triage_inside_an_agents_change_set_joins_it()
    {
        var item = await CaptureAsync("Renew the passport");
        var router = new RouteToBacklogCommandHandler(_inbox, new TaskTarget(_tasks), TimeProvider.System);

        var agent = await AgentAsync("route_inbox_item on Renew the passport", async () =>
            await router.Handle(new RouteToBacklogCommand(item.Id), Token));

        var documents = await _journal.ReadAsync(agent.Id, Token);
        Assert.Equal(["inbox-item", "task"], documents.Select(document => document.Kind).Order());
        Assert.DoesNotContain(await _journal.ListAsync(cancellationToken: Token), entry => entry.ChangeSet.Label == "Triage of Renew the passport");
    }

    [Fact]
    public async Task An_archive_restored_puts_the_item_back_in_the_inbox()
    {
        var item = await CaptureAsync("Old newsletter");
        var agent = await AgentAsync("archive_inbox_item", async () =>
        {
            var held = (await _inbox.GetAsync(item.Id, Token))!;
            held.Archive(Noon.AddHours(1));
            await _inbox.SaveAsync(held, Token);
        });

        var outcome = await _restore.RestoreAsync(agent.Id, NoOverrides, Token);

        Assert.Equal(1, outcome.Restored);
        Assert.Equal(InboxStatus.Unprocessed, (await _inbox.GetAsync(item.Id, Token))!.Status);
    }

    [Fact]
    public async Task An_inbox_item_edited_since_is_a_conflict_kept_as_it_is()
    {
        var item = await CaptureAsync("Book the dentist");
        var agent = await AgentAsync("defer_inbox_item", async () =>
        {
            var held = (await _inbox.GetAsync(item.Id, Token))!;
            held.Defer(new DateOnly(2026, 12, 1), Noon.AddHours(1));
            await _inbox.SaveAsync(held, Token);
        });

        using (ChangeContext.Begin(ChangeActor.Person, "moving"))
        {
            var held = (await _inbox.GetAsync(item.Id, Token))!;
            held.Defer(new DateOnly(2026, 12, 9), DateTimeOffset.UtcNow);
            await _inbox.SaveAsync(held, Token);
        }

        Assert.True(Assert.Single((await _restore.PlanAsync(agent.Id, Token))!.Steps).Conflict);

        var outcome = await _restore.RestoreAsync(agent.Id, NoOverrides, Token);

        Assert.Equal(0, outcome.Restored);
        Assert.Equal(new DateOnly(2026, 12, 9), (await _inbox.GetAsync(item.Id, Token))!.DeferredUntil);
    }

    [Fact]
    public async Task An_inbox_save_no_entry_point_named_is_recorded_under_an_unknown_writer()
    {
        var item = InboxItem.Capture("From another process", new InboxSource("web", null), null, ContentKind.Text, Noon, Noon, replicaBacked: false);
        await _inbox.SaveAsync(item, Token);

        var unknown = Assert.Single(await _journal.ListAsync(cancellationToken: Token));
        Assert.Equal(ChangeActor.Unknown, unknown.ChangeSet.Actor);
        var document = Assert.Single(await _journal.ReadAsync(unknown.ChangeSet.Id, Token));
        Assert.Equal("inbox-item", document.Kind);
        Assert.Null(document.Before);
    }

    [Fact]
    public async Task A_delete_in_a_named_change_set_leaves_the_item_as_it_was_before()
    {
        var item = await CaptureAsync("Spam offer");

        var agent = await AgentAsync("delete_inbox_item on Spam offer", async () =>
            await new DeleteItemCommandHandler(_inbox, TimeProvider.System).Handle(new DeleteItemCommand(item.Id), Token));

        var document = Assert.Single(await _journal.ReadAsync(agent.Id, Token));
        Assert.Equal(new DocumentKey("inbox-item", item.Id.ToString()), new DocumentKey(document.Kind, document.Id));
        Assert.NotNull(document.Before);
        Assert.Equal("Spam offer", document.Title);
    }

    [Fact]
    public async Task A_delete_no_entry_point_named_is_recorded_under_an_unknown_writer()
    {
        var item = await CaptureAsync("Removed by another process");
        var held = (await _inbox.GetAsync(item.Id, Token))!;
        held.Delete(Noon.AddHours(1));

        await _inbox.DeleteAsync(held, Token);

        var unknown = Assert.Single(await _journal.ListAsync(cancellationToken: Token), entry => entry.ChangeSet.Actor == ChangeActor.Unknown);
        var document = Assert.Single(await _journal.ReadAsync(unknown.ChangeSet.Id, Token));
        Assert.Equal("inbox-item", document.Kind);
        Assert.NotNull(document.Before);
    }

    /// <summary>A hard delete is restorable (local ADR 0071 §4): the row comes back as
    /// it was, with the acknowledgement flag its before-image held, and the deleted-capture
    /// row the delete left goes, so the phone is not told again that a restored item was
    /// deleted. Its attachment files do not come back: the delete removed them.</summary>
    [Fact]
    public async Task Restoring_a_delete_brings_the_item_back_and_keeps_what_the_phone_is_owed()
    {
        var item = InboxItem.FromCapture(Guid.CreateVersion7(), "Call the dentist", new InboxSource("mobile", null), null, ContentKind.Text, Noon, Noon.AddMinutes(5));
        item.Defer(new DateOnly(2026, 12, 1), Noon.AddMinutes(10));
        using (ChangeContext.Begin(ChangeActor.Sync, "a capture arriving"))
        {
            await _inbox.SaveAsync(item, Token);
        }

        // No change set current: the person's Delete in the Inbox pane.
        var deleted = await new DeleteItemCommandHandler(_inbox, TimeProvider.System).Handle(new DeleteItemCommand(item.Id), Token);
        Assert.IsType<Ok>(deleted.Value);
        Assert.Null(await _inbox.GetAsync(item.Id, Token));
        var triage = Assert.Single(await _journal.ListAsync(cancellationToken: Token), entry => entry.ChangeSet.Label == "Triage of Call the dentist");
        Assert.Equal(ChangeActor.Person, triage.ChangeSet.Actor);

        var plan = Assert.IsType<RestorePlan>(await _restore.PlanAsync(triage.ChangeSet.Id, Token));
        Assert.Equal(RestoreAction.Revert, Assert.Single(plan.Steps).Action);
        Assert.Equal(0, plan.ConflictCount);

        var outcome = await _restore.RestoreAsync(triage.ChangeSet.Id, NoOverrides, Token);

        Assert.Equal(1, outcome.Restored);
        Assert.Equal(0, outcome.Kept);
        var back = Assert.IsType<InboxItem>(await _inbox.GetAsync(item.Id, Token));
        Assert.Equal("Call the dentist", back.Title);
        Assert.Equal(InboxStatus.Deferred, back.Status);
        Assert.Equal(new DateOnly(2026, 12, 1), back.DeferredUntil);
        Assert.Empty(back.Attachments);
        Assert.Contains(await _inbox.ListAsync(Token), listed => listed.Id == item.Id);

        // The item exists again, so its own acknowledgement flag is what the phone is
        // owed — the deferral owed none — and the deletion's tombstone is gone, so the
        // outbox stops sending it: a drain leaves nothing pending.
        Assert.False(back.ReplicaAckPending);
        Assert.Null(await _inbox.GetDeletedCaptureAsync(item.Id, Token));
        Assert.Empty(await PendingAcksAsync());
        await DrainOutboxAsync();
        await DrainOutboxAsync();
        Assert.Empty(await PendingAcksAsync());
    }

    /// <summary>A deleted note restored is pushed to the phone again: the deletion may
    /// already have reached it, and the note's id no longer counts as dismissed.</summary>
    [Fact]
    public async Task Restoring_a_deleted_note_pushes_it_to_the_phone_again()
    {
        var note = InboxItem.FromCapture(Guid.CreateVersion7(), "Standup notes", new InboxSource("mobile", null), null, ContentKind.Note, Noon, Noon.AddMinutes(5));
        using (ChangeContext.Begin(ChangeActor.Sync, "a note arriving"))
        {
            await _inbox.SaveAsync(note, Token);
        }

        Assert.False((await _inbox.GetAsync(note.Id, Token))!.NotePushPending);
        var deleted = await new DeleteItemCommandHandler(_inbox, TimeProvider.System).Handle(new DeleteItemCommand(note.Id), Token);
        Assert.IsType<Ok>(deleted.Value);
        Assert.True(await _inbox.WasDismissedAsync(note.Id, Token));
        var triage = Assert.Single(await _journal.ListAsync(cancellationToken: Token), entry => entry.ChangeSet.Label == "Triage of Standup notes");

        var outcome = await _restore.RestoreAsync(triage.ChangeSet.Id, NoOverrides, Token);

        Assert.Equal(1, outcome.Restored);
        var back = Assert.IsType<InboxItem>(await _inbox.GetAsync(note.Id, Token));
        Assert.True(back.NotePushPending);
        Assert.False(await _inbox.WasDismissedAsync(note.Id, Token));
        Assert.Null(await _inbox.GetDeletedCaptureAsync(note.Id, Token));
    }

    /// <summary>The ids the capture outbox would send: the items owing an
    /// acknowledgement and the deleted captures, as <c>InboxCaptureOutbox</c> lists them.</summary>
    private async Task<IReadOnlyList<Guid>> PendingAcksAsync() =>
    [
        .. (await _inbox.ListPendingReplicaAckAsync(Token)).Select(item => item.Id),
        .. (await _inbox.ListDeletedCapturesAsync(Token)).Select(capture => capture.Id),
    ];

    /// <summary>One drain of the capture outbox, as <c>InboxCaptureOutbox.MarkSentAsync</c>
    /// runs it: a live item is acknowledged, an id with no item is forgotten.</summary>
    private async Task DrainOutboxAsync()
    {
        foreach (var id in await PendingAcksAsync())
        {
            if (await _inbox.GetAsync(id, Token) is not { } item)
            {
                await _inbox.ForgetDeletedCaptureAsync(id, Token);
                continue;
            }

            if (!item.ReplicaAckPending) continue;
            item.MarkReplicaAcknowledged();
            await _inbox.SaveAsync(item, Token);
        }
    }

    [Fact]
    public async Task Restoring_an_add_knowledge_event_change_set_tombstones_the_event()
    {
        var added = Assert.IsType<Ok<KnowledgeEvent>>(KnowledgeEvent.Create(Guid.CreateVersion7(), "DotNext 2026").Value).Value;
        var agent = await AgentAsync("add_knowledge_event", async () => await _events.SaveAsync(added, Token));

        var step = Assert.Single((await _restore.PlanAsync(agent.Id, Token))!.Steps);
        Assert.Equal(new DocumentKey("knowledge-event", added.Id.ToString()), step.Key);
        Assert.Equal(RestoreAction.Tombstone, step.Action);
        Assert.Equal("DotNext 2026", step.Title);

        var outcome = await _restore.RestoreAsync(agent.Id, NoOverrides, Token);

        Assert.Equal(1, outcome.Restored);
        Assert.Null(await _events.GetAsync(added.Id, Token));
        Assert.True(await _events.IsRemovedAsync(added.Id, Token), "The removal is a tombstone, so it reaches the other devices.");
    }

    /// <summary>The look-up an agent's add queues saves under the agent's set, so the
    /// address it placed is the agent's write too: restoring the set finds the event as the
    /// set left it, and tombstones it with no conflict.</summary>
    [Fact]
    public async Task An_agents_add_whose_address_was_looked_up_restores_with_no_conflict()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IKnowledgeEventRepository>(_events);
        services.AddSingleton<IEventSeriesRepository>(new SqliteEventSeriesRepository(_temp.Path));
        services.AddScoped<IEventTaskTarget, NoEventTasks>();
        services.AddSingleton<IEventBrainNotes, NoBrainNotes>();
        services.AddSingleton<IAddressGeocoder, PlacingGeocoder>();
        services.AddEventsModule();
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var pane = scope.ServiceProvider.GetRequiredService<IEventsPane>();

        var address = new AddressDto("Groenendaallaan 394", "2030", "Antwerpen", "Belgium");
        Guid id = default;
        var agent = await AgentAsync("add_knowledge_event on Techorama", async () =>
            id = Assert.IsType<Ok<KnowledgeEventDto>>((await pane.AddAsync(
                new NewKnowledgeEventDto("Techorama", Place: new PlaceDto("Kinepolis", false, address)), Token)).Value).Value.Id);

        // Queued behind the add's own look-up, so it answers once that one is saved.
        Assert.IsType<Ok<AddressLookUpDto>>((await pane.LookUpAddressAsync(id, Token)).Value);
        Assert.Equal(AddressLookup.Placed, (await _events.GetAsync(id, Token))!.Place!.Lookup);

        var plan = Assert.IsType<RestorePlan>(await _restore.PlanAsync(agent.Id, Token));
        Assert.Equal(0, plan.ConflictCount);

        var outcome = await _restore.RestoreAsync(agent.Id, NoOverrides, Token);

        Assert.Equal((1, 0), (outcome.Restored, outcome.Kept));
        Assert.True(await _events.IsRemovedAsync(id, Token));
    }

    [Fact]
    public async Task An_edit_in_the_events_pane_restored_brings_the_prior_event_back_stamped_later()
    {
        var added = Assert.IsType<Ok<KnowledgeEvent>>(KnowledgeEvent.Create(Guid.CreateVersion7(), "Build 2026").Value).Value;
        using (ChangeContext.Begin(ChangeActor.Person, "adding"))
        {
            await _events.SaveAsync(added, Token);
        }

        var agent = await AgentAsync("update_knowledge_event", async () =>
        {
            var held = (await _events.GetAsync(added.Id, Token))!;
            held.Rename("Build 2026 (renamed)");
            await _events.SaveAsync(held, Token);
        });
        var renamedStamp = Assert.Single(await _events.ListChangedSinceAsync(DateTimeOffset.MinValue, Token)).UpdatedAt;

        var outcome = await _restore.RestoreAsync(agent.Id, NoOverrides, Token);

        Assert.Equal(1, outcome.Restored);
        Assert.Equal("Build 2026", (await _events.GetAsync(added.Id, Token))!.Title);
        Assert.True(Assert.Single(await _events.ListChangedSinceAsync(DateTimeOffset.MinValue, Token)).UpdatedAt > renamedStamp);
    }

    private async Task<InboxItem> CaptureAsync(string title)
    {
        var item = InboxItem.Capture(title, new InboxSource("web", null), null, ContentKind.Text, Noon, Noon, replicaBacked: false);
        using (ChangeContext.Begin(ChangeActor.Person, "capturing"))
        {
            await _inbox.SaveAsync(item, Token);
        }

        return item;
    }

    private static async Task<ChangeSet> AgentAsync(string label, Func<Task> writes)
    {
        var agent = ChangeSet.Start(ChangeActor.Agent, label) with { Caller = "claude-code", SessionId = "session-1" };
        using (ChangeContext.Enter(agent))
        {
            await writes();
        }

        return agent;
    }

    private async Task<TaskItem> StoredTaskAsync(Guid id)
    {
        await using var connection = await SqliteTaskRepository.OpenForJournalAsync(_tasks.DatabasePath, Token);
        return await SqliteTaskRepository.ReadCurrentAsync(connection, id.ToString(), Token)
            ?? throw new InvalidOperationException($"Task {id} has no row.");
    }

    public void Dispose() => _temp.Dispose();

    /// <summary>The Events pane's task target, holding no tasks.</summary>
    private sealed class NoEventTasks : IEventTaskTarget
    {
        public event Action? Changed { add { } remove { } }

        public Task<Result<string>> FileAsync(string title, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<Result<bool>> FileOnceAsync(string taskId, string title, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<IReadOnlyDictionary<string, EventTaskFactsDto>> LookupAsync(IReadOnlyCollection<string> taskIds, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyDictionary<string, EventTaskFactsDto>>(new Dictionary<string, EventTaskFactsDto>());

        public Task<Result> CompleteAsync(string taskId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }

    /// <summary>The Events pane's Brain, holding no notes.</summary>
    private sealed class NoBrainNotes : IEventBrainNotes
    {
        public event Action? Changed { add { } remove { } }

        public string? UnavailableReason => null;

        public Task<IReadOnlyDictionary<string, EventBrainNoteDto>> ResolveAsync(IReadOnlyCollection<string> paths, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyDictionary<string, EventBrainNoteDto>>(new Dictionary<string, EventBrainNoteDto>());

        public Task<IReadOnlyList<EventBrainNoteDto>> CandidatesAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<EventBrainNoteDto>>([]);
    }

    /// <summary>A geocoder that places every address on one point.</summary>
    private sealed class PlacingGeocoder : IAddressGeocoder
    {
        public Task<GeocodeAnswer> GeocodeAsync(Address address, CancellationToken cancellationToken = default) =>
            Task.FromResult(GeocodeAnswer.Placed(Assert.IsType<Ok<MapPoint>>(MapPoint.Create(51.2299, 4.4214).Value).Value));
    }

    /// <summary>Tasks' side of a route, as far as these tests need it: one task per
    /// route, saved in the same file.</summary>
    private sealed class TaskTarget(SqliteTaskRepository tasks) : IInboxBacklogTarget
    {
        public async Task<Result<IReadOnlyList<Guid>>> CreateTasksAsync(InboxRouteRequestDto request, CancellationToken cancellationToken = default)
        {
            var task = new TaskItem(request.Title, request.BodyMd, EntryType.Task);
            await tasks.SaveAsync(task, cancellationToken);
            return Result.Success<IReadOnlyList<Guid>>([task.Id]);
        }

        public Task<InboxBatchTargetResultDto> CreateBatchTasksAsync(InboxBatchRouteRequestDto request, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<Result<IReadOnlyList<Guid>>> ImportPlanAsync(string planMarkdown, Guid sourceInboxId, IReadOnlyList<string> allowedRepoIds, string? attachmentPath = null, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Result<IReadOnlyList<InboxBatchEdge>> ReadDraftedOrder(string planMarkdown, IReadOnlyCollection<Guid> itemIds, IReadOnlyList<string> allowedRepoIds) =>
            throw new NotSupportedException();

        public Task<Result> CommentOnTaskAsync(InboxMergeRequestDto request, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<Result> DeleteRoutedTasksAsync(IReadOnlyList<Guid> taskIds, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }
}
