using System.Text.Json;
using System.Text.Json.Nodes;

using Backlog.Modules.Events.Contracts;
using Backlog.Modules.Events.Contracts.Services;
using Backlog.Modules.Events.Sync;
using Backlog.Modules.Events.Extensions;
using Backlog.Modules.Events.UnitTests;
using Backlog.Modules.Sync.Contracts.DataTransferObjects;
using Backlog.Modules.Sync.Contracts.Services;
using Backlog.SharedKernel;
using Backlog.SharedKernel.Handlers;

using Microsoft.Extensions.DependencyInjection;

using Own = Backlog.Modules.Events.Contracts.DataTransferObjects;
using Wire = Backlog.Modules.Sync.Contracts.DataTransferObjects.KnowledgeEvents;

namespace Backlog.Modules.Events.UnitTests.Sync;

/// <summary>
/// Events' answer to the exchanges' port (local ADR 0085 §11): a knowledge event or series document
/// mapped to Events' own shapes and offered to its replication port, which decides; an attachment
/// request applied only while the <c>events</c> area is on; and what a head that composes less of
/// Events answers, so the exchange's counts and log lines stay as they were.
/// </summary>
public sealed class EventReplicationTests
{
    private static readonly DateTimeOffset Noon = new(2026, 12, 7, 12, 0, 0, TimeSpan.Zero);

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private static Own.KnowledgeEventReplicaDto Event(string title, DateTimeOffset at, Guid? id = null) =>
        new(id ?? Guid.NewGuid(), title, KnowledgeEventState.Going, null, null, null, null, false, null, [], null, null, [], null, null, null, [], null, at);

    private static TaskChange Request(Guid eventId, Guid noteId) =>
        Wire.EventAttachmentReplicaDocuments.ToChange(new Wire.EventAttachmentRequestDto(Guid.NewGuid(), eventId, noteId, "Keynote"), Noon);

    [Fact]
    public async Task Events_and_then_series_go_out_as_documents_of_their_kinds()
    {
        var events = new HeldEvents();
        var copy = events.Hold(Event("Techorama 2026", Noon));
        var series = events.Hold(new Own.EventSeriesReplicaDto(Guid.NewGuid(), "Techorama", null, null, Noon.AddMinutes(-1)));

        var changed = await new EventReplication(events).ListChangedSinceAsync(DateTimeOffset.MinValue, Cancellation);

        Assert.Equal([KnowledgeEventKinds.KnowledgeEvent, KnowledgeEventKinds.EventSeries], changed.Select(change => change.Kind));
        Assert.Equal([copy.Id, series.Id], changed.Select(change => change.Id));
        Assert.Equal("Techorama 2026", Wire.KnowledgeEventDocuments.ReadEvent(changed[0])!.Title);
    }

    [Fact]
    public async Task An_offered_copy_is_decided_by_events_rule()
    {
        var events = new HeldEvents();
        var held = events.Hold(Event("Held", Noon));
        var replication = new EventReplication(events);

        var later = await replication.OfferAsync(ToChange(Event("Later", Noon.AddMinutes(1), held.Id)), Cancellation);
        var earlier = await replication.OfferAsync(ToChange(Event("Earlier", Noon, held.Id)), Cancellation);

        Assert.Equal(EventReplicaOutcome.Taken, later);
        Assert.Equal(EventReplicaOutcome.NotLater, earlier);
        Assert.Equal("Later", events.Offered[0].Title);
    }

    [Fact]
    public async Task A_document_that_does_not_read_or_a_kind_events_does_not_keep_is_unreadable()
    {
        var events = new HeldEvents();
        var replication = new EventReplication(events);
        var area = Wire.KnowledgeEventDocuments.ToChange(new Wire.EventsAreaReplicaDto(Wire.EventsAreaReplicaDto.WellKnownId, true, Noon));
        var wrongId = ToChange(Event("Moved", Noon)) with { Id = Guid.NewGuid() };

        Assert.Equal(EventReplicaOutcome.Unreadable, await replication.OfferAsync(area, Cancellation));
        Assert.Equal(EventReplicaOutcome.Unreadable, await replication.OfferAsync(wrongId, Cancellation));
        Assert.Empty(events.Offered);
    }

    /// <summary>A document whose list holds a null element — <c>"keyDates":[null]</c> — reaches
    /// Events' own rule, which refuses it, rather than throwing in the mapping: the exchange then
    /// skips it and moves its cursor on, as before the mapping existed.</summary>
    [Theory]
    [InlineData("keyDates")]
    [InlineData("notes")]
    [InlineData("tasks")]
    public async Task A_document_with_a_null_list_element_is_refused_by_events_rule(string list)
    {
        var services = new ServiceCollection();
        services.AddSingleton<IKnowledgeEventReplicaStore>(new InMemoryKnowledgeEventReplicaStore());
        services.AddSingleton<IEventSeriesReplicaStore>(new InMemoryEventSeriesReplicaStore());
        using var provider = services.AddEventsModule().BuildServiceProvider();
        var replication = new EventReplication(provider.GetRequiredService<IKnowledgeEventReplication>());

        var outcome = await replication.OfferAsync(WithNullElement(ToChange(Event("Techorama 2026", Noon)), list), Cancellation);

        Assert.Equal(EventReplicaOutcome.Unreadable, outcome);
        Assert.Empty(await replication.ListChangedSinceAsync(DateTimeOffset.MinValue, Cancellation));
    }

    [Fact]
    public async Task A_head_without_events_replication_lists_nothing_and_takes_nothing()
    {
        var replication = new EventReplication();

        Assert.Empty(await replication.ListChangedSinceAsync(DateTimeOffset.MinValue, Cancellation));
        Assert.Equal(EventReplicaOutcome.Unreadable, await replication.OfferAsync(ToChange(Event("Lost", Noon)), Cancellation));
    }

    [Fact]
    public void Events_change_notice_reaches_the_exchange()
    {
        var events = new HeldEvents();
        var replication = new EventReplication(events);
        var raised = 0;
        Action listener = () => raised++;

        replication.Changed += listener;
        events.RaiseChanged();
        replication.Changed -= listener;
        events.RaiseChanged();

        Assert.Equal(1, raised);
    }

    [Fact]
    public async Task A_head_that_applies_no_attachment_request_keeps_none()
    {
        var result = await new EventReplication(new HeldEvents()).ApplyAttachmentRequestAsync(Request(Guid.NewGuid(), Guid.NewGuid()), Cancellation);

        Assert.Equal(AttachmentRequestOutcome.NotKept, result.Outcome);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(null)]
    public async Task A_request_met_while_the_area_is_off_is_not_applied(bool? on)
    {
        var attachments = new AnsweringAttachments(EventAttachmentOutcome.Attached);
        var features = on is { } value ? new Features(value) : null;

        var result = await new EventReplication(attachments: attachments, features: features)
            .ApplyAttachmentRequestAsync(Request(Guid.NewGuid(), Guid.NewGuid()), Cancellation);

        Assert.Equal(AttachmentRequestOutcome.AreaOff, result.Outcome);
        Assert.Empty(attachments.Offered);
    }

    [Fact]
    public async Task A_request_that_does_not_read_is_unreadable()
    {
        var attachments = new AnsweringAttachments(EventAttachmentOutcome.Attached);
        var change = Request(Guid.NewGuid(), Guid.NewGuid());

        var result = await new EventReplication(attachments: attachments, features: new Features(true))
            .ApplyAttachmentRequestAsync(change with { Id = Guid.NewGuid() }, Cancellation);

        Assert.Equal(AttachmentRequestOutcome.Unreadable, result.Outcome);
        Assert.Empty(attachments.Offered);
    }

    [Theory]
    [InlineData(EventAttachmentOutcome.Attached, AttachmentRequestOutcome.Attached)]
    [InlineData(EventAttachmentOutcome.AlreadyAttached, AttachmentRequestOutcome.AlreadyAttached)]
    [InlineData(EventAttachmentOutcome.Incomplete, AttachmentRequestOutcome.Incomplete)]
    [InlineData(EventAttachmentOutcome.UnknownEvent, AttachmentRequestOutcome.UnknownEvent)]
    [InlineData(EventAttachmentOutcome.RemovedEvent, AttachmentRequestOutcome.RemovedEvent)]
    public async Task A_request_is_applied_by_events_and_answered_with_what_it_named(EventAttachmentOutcome answer, AttachmentRequestOutcome expected)
    {
        var eventId = Guid.NewGuid();
        var noteId = Guid.NewGuid();
        var attachments = new AnsweringAttachments(answer);

        var result = await new EventReplication(attachments: attachments, features: new Features(true))
            .ApplyAttachmentRequestAsync(Request(eventId, noteId), Cancellation);

        Assert.Equal(expected, result.Outcome);
        Assert.Equal((eventId, noteId), (result.Request!.EventId, result.Request.NoteId));
        var offered = Assert.Single(attachments.Offered);
        Assert.Equal((eventId, noteId, "Keynote"), (offered.EventId, offered.NoteId, offered.NoteTitle));
    }

    [Fact]
    public void A_head_that_adds_events_sync_resolves_the_port_from_events_adapters()
    {
        using var provider = new ServiceCollection().AddEventsSync().AddEventsSync().BuildServiceProvider();

        Assert.IsType<EventReplication>(provider.GetRequiredService<IEventReplication>());
    }

    /// <summary>The exchange reads the <c>events</c> switch by its key without referencing Events;
    /// the key it reads is Events' own.</summary>
    [Fact]
    public void The_switch_the_exchange_reads_is_the_events_feature_key() =>
        Assert.Equal(EventsFeatures.Events, Wire.EventsAreaReplicaDto.FeatureKey);

    private static KnowledgeEventChange ToChange(Own.KnowledgeEventReplicaDto copy) =>
        Wire.KnowledgeEventDocuments.ToChange(KnowledgeEventWireMap.ToWire(copy));

    /// <summary><paramref name="change"/> with its <paramref name="list"/> holding one null
    /// element, as a malformed document from another build would.</summary>
    internal static KnowledgeEventChange WithNullElement(KnowledgeEventChange change, string list)
    {
        var document = JsonNode.Parse(change.Document.GetRawText())!.AsObject();
        document[list] = new JsonArray((JsonNode?)null);
        return change with { Document = JsonSerializer.SerializeToElement(document) };
    }

    /// <summary>Events' replication port over two lists, with its later-stamp rule.</summary>
    private sealed class HeldEvents : IKnowledgeEventReplication
    {
        private readonly Dictionary<Guid, Own.KnowledgeEventReplicaDto> _events = [];
        private readonly Dictionary<Guid, Own.EventSeriesReplicaDto> _series = [];

        public List<Own.KnowledgeEventReplicaDto> Offered { get; } = [];

        public event Action? Changed;

        public void RaiseChanged() => Changed?.Invoke();

        public Own.KnowledgeEventReplicaDto Hold(Own.KnowledgeEventReplicaDto copy) => _events[copy.Id] = copy;

        public Own.EventSeriesReplicaDto Hold(Own.EventSeriesReplicaDto copy) => _series[copy.Id] = copy;

        public Task<IReadOnlyList<Own.KnowledgeEventReplicaDto>> ListEventsChangedSinceAsync(DateTimeOffset watermark, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<Own.KnowledgeEventReplicaDto>>([.. _events.Values.Where(copy => copy.UpdatedAt > watermark)]);

        public Task<IReadOnlyList<Own.EventSeriesReplicaDto>> ListSeriesChangedSinceAsync(DateTimeOffset watermark, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<Own.EventSeriesReplicaDto>>([.. _series.Values.Where(copy => copy.UpdatedAt > watermark)]);

        public Task<KnowledgeEventReplicaOutcome> ApplyEventAsync(Own.KnowledgeEventReplicaDto copy, CancellationToken cancellationToken = default)
        {
            Offered.Add(copy);
            if (_events.TryGetValue(copy.Id, out var held) && copy.UpdatedAt <= held.UpdatedAt)
                return Task.FromResult(KnowledgeEventReplicaOutcome.NotLater);

            _events[copy.Id] = copy;
            return Task.FromResult(KnowledgeEventReplicaOutcome.Taken);
        }

        public Task<KnowledgeEventReplicaOutcome> ApplySeriesAsync(Own.EventSeriesReplicaDto copy, CancellationToken cancellationToken = default)
        {
            _series[copy.Id] = copy;
            return Task.FromResult(KnowledgeEventReplicaOutcome.Taken);
        }
    }

    private sealed class AnsweringAttachments(EventAttachmentOutcome answer)
        : ICommandHandler<ApplyAttachmentRequest.Command, ApplyAttachmentRequest.Response>
    {
        public List<Own.EventAttachmentRequestDto> Offered { get; } = [];

        public Task<ApplyAttachmentRequest.Response> Handle(ApplyAttachmentRequest.Command command, CancellationToken cancellationToken = default)
        {
            Offered.Add(command.Request);
            return Task.FromResult(new ApplyAttachmentRequest.Response(answer));
        }
    }

    private sealed class Features(bool eventsOn) : IAppFeatureSettings
    {
        public event Action? Changed { add { } remove { } }

        public AppFeatureSettings Current { get; } = new();

        public string SettingsPath => "in memory";

        public bool IsEnabled(string key) => key == EventsFeatures.Events && eventsOn;

        public string? SetEnabled(string key, bool enabled) => null;
    }
}
