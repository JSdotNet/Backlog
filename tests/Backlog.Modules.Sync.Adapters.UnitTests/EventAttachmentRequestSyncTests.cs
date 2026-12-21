using System.Text.Json;
using Backlog.Modules.Work.Sync;

using Backlog.Modules.Events.Contracts;
using Backlog.Modules.Events.Contracts.DataTransferObjects;
using Backlog.Modules.Events.Contracts.Services;
using Backlog.Modules.Events.Sync;
using Backlog.Modules.Sync.Adapters.KnowledgeEvents;
using Backlog.Modules.Sync.Contracts.DataTransferObjects;
using Backlog.Modules.Events;
using Backlog.SharedKernel.Handlers;

using Microsoft.Extensions.Time.Testing;

using WireRequest = Backlog.Modules.Sync.Contracts.DataTransferObjects.KnowledgeEvents.EventAttachmentRequestDto;
using EventAttachmentReplicaDocuments = Backlog.Modules.Sync.Contracts.DataTransferObjects.KnowledgeEvents.EventAttachmentReplicaDocuments;

namespace Backlog.Modules.Sync.Adapters.UnitTests;

/// <summary>Events' attachment use case, answering whatever the test said and keeping what it was
/// offered.</summary>
internal sealed class RecordingEventAttachments : ICommandHandler<ApplyAttachmentRequest.Command, ApplyAttachmentRequest.Response>
{
    public List<EventAttachmentRequestDto> Offered { get; } = [];

    public EventAttachmentOutcome Answer { get; set; } = EventAttachmentOutcome.Attached;

    public Task<ApplyAttachmentRequest.Response> Handle(ApplyAttachmentRequest.Command command, CancellationToken cancellationToken = default)
    {
        Offered.Add(command.Request);
        return Task.FromResult(new ApplyAttachmentRequest.Response(Answer));
    }
}

/// <summary>
/// The <c>event-attachment-request</c> the phone writes on the task feed to attach a Talk note
/// to a knowledge event (<c>.devbook/domain/events/domain.md#attachment-request</c>): handed to
/// Events, then retired with a tombstone once Events has answered — on the terms the
/// <c>impediment-edit</c> travels on (local ADR 0097 §7). Never a task; held on the replica by a
/// desktop without Events or with the <c>events</c> area off.
/// </summary>
public sealed class EventAttachmentRequestSyncTests
{
    private static readonly Guid Phone = Guid.Parse("44444444-4444-4444-4444-444444444444");
    private static readonly Guid EventId = Guid.Parse("0c3a5e7f-2222-4b2c-9d8e-000000000002");
    private static readonly Guid NoteId = Guid.Parse("0c3a5e7f-3333-4b2c-9d8e-000000000003");
    private static readonly DateTimeOffset Morning = new(2026, 10, 27, 9, 0, 0, TimeSpan.Zero);

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private static WireRequest Request(Guid? id = null) =>
        new(id ?? Guid.NewGuid(), EventId, NoteId, "Keynote: Aspire in production");

    private static TaskFeedMerge Merge(
        InMemoryTaskStore tasks,
        ICommandHandler<ApplyAttachmentRequest.Command, ApplyAttachmentRequest.Response>? attachments,
        PhoneRequestRetirements retirements,
        bool eventsOn = true,
        SyncActivityLog? activity = null,
        TimeProvider? time = null,
        KeyedFeatureSettings? features = null) =>
        new(new TaskReplication(tasks),
            activity: activity,
            retirements: retirements,
            time: time,
            events: EventPorts.Over(attachments: attachments, features: features ?? new KeyedFeatureSettings(syncOn: true, eventsOn: eventsOn)));

    [Fact]
    public async Task A_request_from_the_phone_goes_to_events_and_its_tombstone_waits_for_the_push()
    {
        var tasks = new InMemoryTaskStore();
        var attachments = new RecordingEventAttachments();
        var retirements = new PhoneRequestRetirements();
        var activity = new SyncActivityLog();
        var request = Request();
        var change = EventAttachmentReplicaDocuments.ToChange(request, Morning);

        var merged = await Merge(tasks, attachments, retirements, activity: activity, time: new FakeTimeProvider(Morning.AddMinutes(10)))
            .ApplyAsync([TaskChanges.Record(change, Phone, 100)], Cancellation);

        Assert.Equal(new TaskMergeOutcome(1, 0), merged);
        Assert.Empty(tasks.Writes);
        Assert.Equal(KnowledgeEventWireMap.ToEvents(request), Assert.Single(attachments.Offered));
        var tombstone = Assert.Single(retirements.Waiting());
        Assert.Equal(change.Id, tombstone.Id);
        Assert.Equal(Morning.AddMinutes(10), tombstone.DeletedAt);
        Assert.Equal(Morning.AddMinutes(10), tombstone.UpdatedAt);
        var entry = Assert.Single(activity.Snapshot());
        Assert.Equal(SyncItemKind.Note, entry.Kind);
        Assert.Equal("Keynote: Aspire in production", entry.Title);
    }

    [Theory]
    [InlineData(EventAttachmentOutcome.AlreadyAttached)]
    [InlineData(EventAttachmentOutcome.Incomplete)]
    public async Task A_request_events_answered_without_attaching_is_retired_all_the_same(EventAttachmentOutcome answer)
    {
        var retirements = new PhoneRequestRetirements();

        var merged = await Merge(new InMemoryTaskStore(), new RecordingEventAttachments { Answer = answer }, retirements)
            .ApplyAsync([TaskChanges.Record(EventAttachmentReplicaDocuments.ToChange(Request(), Morning), Phone, 100)], Cancellation);

        Assert.Equal(new TaskMergeOutcome(0, 0), merged);
        Assert.Single(retirements.Waiting());
    }

    /// <summary>A request for an event this desktop holds removed is never applied, so it is
    /// retired rather than deferred and offered again after every pull.</summary>
    [Fact]
    public async Task A_request_for_a_removed_event_is_retired_unapplied()
    {
        var retirements = new PhoneRequestRetirements();
        var attachments = new RecordingEventAttachments { Answer = EventAttachmentOutcome.RemovedEvent };
        var change = EventAttachmentReplicaDocuments.ToChange(Request(), Morning);

        var merge = Merge(new InMemoryTaskStore(), attachments, retirements, time: new FakeTimeProvider(Morning.AddMinutes(10)));

        var merged = await merge.ApplyAsync([TaskChanges.Record(change, Phone, 100)], Cancellation);

        Assert.Equal(new TaskMergeOutcome(0, 0), merged);
        var tombstone = Assert.Single(retirements.Waiting());
        Assert.Equal(change.Id, tombstone.Id);
        Assert.Equal(Morning.AddMinutes(10), tombstone.DeletedAt);
        Assert.Equal(0, await merge.RetryDeferredRequestsAsync(Cancellation));
        Assert.Single(attachments.Offered);
    }

    [Fact]
    public async Task A_desktop_without_events_or_with_the_events_area_off_holds_the_request_on_the_replica()
    {
        var tasks = new InMemoryTaskStore();
        var retirements = new PhoneRequestRetirements();
        var attachments = new RecordingEventAttachments();
        var page = new[] { TaskChanges.Record(EventAttachmentReplicaDocuments.ToChange(Request(), Morning), Phone, 100) };

        var withoutEvents = await Merge(tasks, attachments: null, retirements).ApplyAsync(page, Cancellation);
        var areaOff = await Merge(tasks, attachments, retirements, eventsOn: false).ApplyAsync(page, Cancellation);

        Assert.Equal(new TaskMergeOutcome(0, 0), withoutEvents);
        Assert.Equal(new TaskMergeOutcome(0, 0), areaOff);
        Assert.Empty(attachments.Offered);
        Assert.Empty(retirements.Waiting());
        Assert.Empty(tasks.Writes);
    }

    [Fact]
    public async Task A_retired_request_is_never_offered_again()
    {
        var retirements = new PhoneRequestRetirements();
        var attachments = new RecordingEventAttachments();
        var change = EventAttachmentReplicaDocuments.Retire(EventAttachmentReplicaDocuments.ToChange(Request(), Morning), Morning.AddHours(1));

        var merged = await Merge(new InMemoryTaskStore(), attachments, retirements)
            .ApplyAsync([TaskChanges.Record(change, Phone, 101)], Cancellation);

        Assert.Equal(new TaskMergeOutcome(0, 0), merged);
        Assert.Empty(attachments.Offered);
        Assert.Empty(retirements.Waiting());
    }

    [Fact]
    public async Task A_request_met_before_its_event_is_offered_again_once_the_pull_is_done()
    {
        var retirements = new PhoneRequestRetirements();
        var attachments = new RecordingEventAttachments { Answer = EventAttachmentOutcome.UnknownEvent };
        var merge = Merge(new InMemoryTaskStore(), attachments, retirements);
        var change = EventAttachmentReplicaDocuments.ToChange(Request(), Morning);

        await merge.ApplyAsync([TaskChanges.Record(change, Phone, 100)], Cancellation);
        Assert.Empty(retirements.Waiting());
        Assert.Equal(0, await merge.RetryDeferredRequestsAsync(Cancellation));
        Assert.Empty(retirements.Waiting());

        attachments.Answer = EventAttachmentOutcome.Attached;
        Assert.Equal(1, await merge.RetryDeferredRequestsAsync(Cancellation));

        Assert.Equal(3, attachments.Offered.Count);
        Assert.Equal(change.Id, Assert.Single(retirements.Waiting()).Id);
        Assert.Equal(0, await merge.RetryDeferredRequestsAsync(Cancellation));
    }

    [Fact]
    public async Task A_request_met_while_the_events_area_is_off_is_applied_once_the_area_is_on_again()
    {
        var retirements = new PhoneRequestRetirements();
        var attachments = new RecordingEventAttachments();
        var features = new KeyedFeatureSettings(syncOn: true, eventsOn: false);
        var merge = Merge(new InMemoryTaskStore(), attachments, retirements, features: features);
        var change = EventAttachmentReplicaDocuments.ToChange(Request(), Morning);

        await merge.ApplyAsync([TaskChanges.Record(change, Phone, 100)], Cancellation);
        Assert.Equal(0, await merge.RetryDeferredRequestsAsync(Cancellation));
        Assert.Empty(attachments.Offered);
        Assert.Empty(retirements.Waiting());

        features.SetEnabled(EventsFeatures.Events, true);

        Assert.Equal(1, await merge.RetryDeferredRequestsAsync(Cancellation));
        Assert.Single(attachments.Offered);
        Assert.Equal(change.Id, Assert.Single(retirements.Waiting()).Id);
    }

    [Fact]
    public async Task A_request_deferred_for_an_unknown_event_stays_deferred_while_the_events_area_is_off()
    {
        var retirements = new PhoneRequestRetirements();
        var attachments = new RecordingEventAttachments { Answer = EventAttachmentOutcome.UnknownEvent };
        var features = new KeyedFeatureSettings(syncOn: true, eventsOn: true);
        var merge = Merge(new InMemoryTaskStore(), attachments, retirements, features: features);
        var change = EventAttachmentReplicaDocuments.ToChange(Request(), Morning);

        await merge.ApplyAsync([TaskChanges.Record(change, Phone, 100)], Cancellation);
        features.SetEnabled(EventsFeatures.Events, false);
        Assert.Equal(0, await merge.RetryDeferredRequestsAsync(Cancellation));

        features.SetEnabled(EventsFeatures.Events, true);
        attachments.Answer = EventAttachmentOutcome.Attached;

        Assert.Equal(1, await merge.RetryDeferredRequestsAsync(Cancellation));
        Assert.Equal(2, attachments.Offered.Count);
        Assert.Equal(change.Id, Assert.Single(retirements.Waiting()).Id);
    }

    /// <summary>"Held while the area is off" across a restart: the task cursor has moved past
    /// the request, so only the held-request file brings it back.</summary>
    [Fact]
    public async Task A_request_held_while_the_events_area_is_off_survives_a_restart_and_is_applied_once_the_area_is_on()
    {
        using var folder = new TemporaryDirectory("backlog-held-requests");
        var attachments = new RecordingEventAttachments();
        var change = EventAttachmentReplicaDocuments.ToChange(Request(), Morning);

        var before = Merge(new InMemoryTaskStore(), attachments, new PhoneRequestRetirements(Store(folder)), eventsOn: false);
        await before.ApplyAsync([TaskChanges.Record(change, Phone, 100)], Cancellation);
        Assert.Equal(0, await before.RetryDeferredRequestsAsync(Cancellation));
        Assert.Empty(attachments.Offered);

        // The desktop is closed and opened again, with the area on.
        var retirements = new PhoneRequestRetirements(Store(folder));
        var after = Merge(new InMemoryTaskStore(), attachments, retirements, eventsOn: true);

        Assert.Equal(1, await after.RetryDeferredRequestsAsync(Cancellation));
        Assert.Equal(change.Id, Assert.Single(attachments.Offered).RequestId);
        Assert.Equal(change.Id, Assert.Single(retirements.Waiting()).Id);
        Assert.Empty(Store(folder).ReadAll());
        Assert.Equal(0, await after.RetryDeferredRequestsAsync(Cancellation));
    }

    [Fact]
    public async Task A_request_held_for_an_unknown_event_survives_a_restart()
    {
        using var folder = new TemporaryDirectory("backlog-held-requests");
        var attachments = new RecordingEventAttachments { Answer = EventAttachmentOutcome.UnknownEvent };
        var change = EventAttachmentReplicaDocuments.ToChange(Request(), Morning);

        await Merge(new InMemoryTaskStore(), attachments, new PhoneRequestRetirements(Store(folder)))
            .ApplyAsync([TaskChanges.Record(change, Phone, 100)], Cancellation);

        var held = Assert.Single(Store(folder).ReadAll());
        Assert.Equal(change, held with { Task = change.Task });
        Assert.Equal(change.Task.ContentMd, held.Task.ContentMd);
    }

    [Fact]
    public async Task A_held_request_another_desktop_retired_is_let_go()
    {
        using var folder = new TemporaryDirectory("backlog-held-requests");
        var attachments = new RecordingEventAttachments();
        var retirements = new PhoneRequestRetirements(Store(folder));
        var merge = Merge(new InMemoryTaskStore(), attachments, retirements, eventsOn: false);
        var change = EventAttachmentReplicaDocuments.ToChange(Request(), Morning);

        await merge.ApplyAsync([TaskChanges.Record(change, Phone, 100)], Cancellation);
        Assert.Single(Store(folder).ReadAll());

        await merge.ApplyAsync([TaskChanges.Record(EventAttachmentReplicaDocuments.Retire(change, Morning.AddHours(1)), Guid.NewGuid(), 101)], Cancellation);

        Assert.Empty(Store(folder).ReadAll());
        Assert.Equal(0, await merge.RetryDeferredRequestsAsync(Cancellation));
        Assert.Empty(attachments.Offered);
    }

    [Fact]
    public async Task A_held_request_that_does_not_read_is_let_go_once_the_area_is_on()
    {
        using var folder = new TemporaryDirectory("backlog-held-requests");
        var attachments = new RecordingEventAttachments();
        var features = new KeyedFeatureSettings(syncOn: true, eventsOn: false);
        var merge = Merge(new InMemoryTaskStore(), attachments, new PhoneRequestRetirements(Store(folder)), features: features);
        var change = EventAttachmentReplicaDocuments.ToChange(Request(), Morning);
        var garbled = change with { Task = change.Task with { ContentMd = "not json" } };

        await merge.ApplyAsync([TaskChanges.Record(garbled, Phone, 100)], Cancellation);
        Assert.Single(Store(folder).ReadAll());

        features.SetEnabled(EventsFeatures.Events, true);

        Assert.Equal(0, await merge.RetryDeferredRequestsAsync(Cancellation));
        Assert.Empty(Store(folder).ReadAll());
        Assert.Empty(attachments.Offered);
    }

    [Fact]
    public void A_held_request_file_that_cannot_be_read_holds_nothing()
    {
        using var folder = new TemporaryDirectory("backlog-held-requests");
        _ = Store(folder);
        File.WriteAllText(HeldPath(folder), "{ not a list");

        Assert.Empty(Store(folder).ReadAll());
    }

    [Fact]
    public void An_impediment_edit_is_not_written_to_the_held_request_file()
    {
        using var folder = new TemporaryDirectory("backlog-held-requests");
        var retirements = new PhoneRequestRetirements(Store(folder));
        var attachment = EventAttachmentReplicaDocuments.ToChange(Request(), Morning);
        var edit = attachment with { Id = Guid.NewGuid(), Task = attachment.Task with { Type = "impediment-edit" } };

        retirements.Defer(edit);

        Assert.Empty(Store(folder).ReadAll());
        Assert.Equal(edit.Id, Assert.Single(retirements.TakeDeferred()).Id);
        Assert.Empty(retirements.TakeDeferred());
    }

    [Fact]
    public async Task A_document_whose_text_is_no_request_is_counted_unreadable_and_left_on_the_replica()
    {
        var retirements = new PhoneRequestRetirements();
        var attachments = new RecordingEventAttachments();
        var change = EventAttachmentReplicaDocuments.ToChange(Request(), Morning);
        var garbled = change with { Task = change.Task with { ContentMd = "not json" } };

        var merged = await Merge(new InMemoryTaskStore(), attachments, retirements)
            .ApplyAsync([TaskChanges.Record(garbled, Phone, 100)], Cancellation);

        Assert.Equal(new TaskMergeOutcome(0, 1), merged);
        Assert.Empty(attachments.Offered);
        Assert.Empty(retirements.Waiting());
    }

    [Fact]
    public void A_request_travels_under_its_own_id_stamped_when_it_was_asked_and_reads_back_whole()
    {
        var request = Request();

        var change = EventAttachmentReplicaDocuments.ToChange(request, Morning);

        Assert.Equal(request.RequestId, change.Id);
        Assert.Equal("event-attachment-request", change.Task.Type);
        Assert.Equal(Morning, change.UpdatedAt);
        Assert.Null(change.DeletedAt);
        Assert.Equal(request, EventAttachmentReplicaDocuments.ToRequest(change));

        using var text = JsonDocument.Parse(change.Task.ContentMd!);
        Assert.Equal(request.RequestId, text.RootElement.GetProperty("requestId").GetGuid());
        Assert.Equal(EventId, text.RootElement.GetProperty("eventId").GetGuid());
        Assert.Equal(NoteId, text.RootElement.GetProperty("noteId").GetGuid());
        Assert.Equal("Keynote: Aspire in production", text.RootElement.GetProperty("noteTitle").GetString());

        // A desktop clock behind the phone's still retires it as the later write.
        Assert.True(EventAttachmentReplicaDocuments.Retire(change, Morning.AddMinutes(-3)).UpdatedAt > change.UpdatedAt);
    }

    [Fact]
    public void A_document_naming_another_request_than_its_own_id_does_not_read()
    {
        var change = EventAttachmentReplicaDocuments.ToChange(Request(), Morning);

        Assert.Null(EventAttachmentReplicaDocuments.ToRequest(change with { Id = Guid.NewGuid() }));
    }

    [Fact]
    public void A_document_missing_the_event_or_the_note_reads_with_an_empty_id_for_events_to_refuse()
    {
        var change = EventAttachmentReplicaDocuments.ToChange(Request(), Morning);
        var text = $$"""{"requestId":"{{change.Id:D}}","noteId":"{{NoteId:D}}"}""";

        var read = EventAttachmentReplicaDocuments.ToRequest(change with { Task = change.Task with { ContentMd = text } });

        Assert.NotNull(read);
        Assert.Equal(Guid.Empty, read.EventId);
        Assert.Null(read.NoteTitle);
    }

    /// <summary>The held-request file in a test's own folder.</summary>
    private static string HeldPath(TemporaryDirectory folder) => folder.Combine("held-attachment-requests.json");

    /// <summary>A fresh read of the held-request file, as a restarted desktop's would be.</summary>
    private static FileHeldAttachmentRequestStore Store(TemporaryDirectory folder) => new(HeldPath(folder));
}
