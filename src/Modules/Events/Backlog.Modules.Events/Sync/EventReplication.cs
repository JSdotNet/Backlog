using Backlog.Modules.Events.Contracts;
using Backlog.Modules.Events.Contracts.Services;
using Backlog.Modules.Sync.Contracts.DataTransferObjects;
using Backlog.Modules.Sync.Contracts.DataTransferObjects.KnowledgeEvents;
using Backlog.Modules.Sync.Contracts.Services;
using Backlog.SharedKernel;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Events.Sync;

/// <summary>
/// Events' answer to <see cref="IEventReplication"/> (local ADR 0085 §11): a knowledge event or
/// series document mapped to Events' own replica shapes and handed to
/// <see cref="IKnowledgeEventReplication"/>, whose rule decides whether a copy beats the local
/// one, and an attachment request sent as <see cref="ApplyAttachmentRequest"/> while the
/// <c>events</c> area is on.
/// Each dependency is optional: without replication every copy is <see cref="EventReplicaOutcome.Unreadable"/>;
/// without the attachment handler a request is <see cref="AttachmentRequestOutcome.NotKept"/>; without
/// feature settings it is <see cref="AttachmentRequestOutcome.AreaOff"/>.
/// </summary>
public sealed class EventReplication : IEventReplication
{
    private readonly IKnowledgeEventReplication? _events;
    private readonly ICommandHandler<ApplyAttachmentRequest.Command, ApplyAttachmentRequest.Response>? _attachments;
    private readonly IAppFeatureSettings? _features;

    public EventReplication(
        IKnowledgeEventReplication? events = null,
        ICommandHandler<ApplyAttachmentRequest.Command, ApplyAttachmentRequest.Response>? attachments = null,
        IAppFeatureSettings? features = null)
    {
        _events = events;
        _attachments = attachments;
        _features = features;
    }

    /// <summary>Events' own notice, passed through rather than re-raised, so this answer holds
    /// no subscription of its own and can be as short-lived as the exchange that asks for it.</summary>
    public event Action? Changed
    {
        add
        {
            if (_events is not null) _events.Changed += value;
        }
        remove
        {
            if (_events is not null) _events.Changed -= value;
        }
    }

    public async Task<IReadOnlyList<KnowledgeEventChange>> ListChangedSinceAsync(
        DateTimeOffset watermark,
        CancellationToken cancellationToken = default)
    {
        if (_events is null) return [];

        var events = await _events.ListEventsChangedSinceAsync(watermark, cancellationToken).ConfigureAwait(false);
        var series = await _events.ListSeriesChangedSinceAsync(watermark, cancellationToken).ConfigureAwait(false);

        return
        [
            .. events.Select(copy => KnowledgeEventDocuments.ToChange(KnowledgeEventWireMap.ToWire(copy))),
            .. series.Select(copy => KnowledgeEventDocuments.ToChange(KnowledgeEventWireMap.ToWire(copy))),
        ];
    }

    public async Task<EventReplicaOutcome> OfferAsync(KnowledgeEventChange change, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(change);

        if (_events is null) return EventReplicaOutcome.Unreadable;

        if (string.Equals(change.Kind, KnowledgeEventKinds.KnowledgeEvent, StringComparison.Ordinal))
        {
            return KnowledgeEventDocuments.ReadEvent(change) is { } copy
                ? Of(await _events.ApplyEventAsync(KnowledgeEventWireMap.ToEvents(copy), cancellationToken).ConfigureAwait(false))
                : EventReplicaOutcome.Unreadable;
        }

        if (string.Equals(change.Kind, KnowledgeEventKinds.EventSeries, StringComparison.Ordinal))
        {
            return KnowledgeEventDocuments.ReadSeries(change) is { } copy
                ? Of(await _events.ApplySeriesAsync(KnowledgeEventWireMap.ToEvents(copy), cancellationToken).ConfigureAwait(false))
                : EventReplicaOutcome.Unreadable;
        }

        return EventReplicaOutcome.Unreadable;
    }

    public async Task<AttachmentRequestResult> ApplyAttachmentRequestAsync(TaskChange change, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(change);

        if (_attachments is null) return AttachmentRequestResult.NotKept;

        // The area may be switched on later: the exchange holds the request for its retry.
        if (_features?.IsEnabled(EventsFeatures.Events) != true) return new(AttachmentRequestOutcome.AreaOff);

        if (EventAttachmentReplicaDocuments.ToRequest(change) is not { } request) return new(AttachmentRequestOutcome.Unreadable);

        var applied = await _attachments.Handle(new ApplyAttachmentRequest.Command(KnowledgeEventWireMap.ToEvents(request)), cancellationToken).ConfigureAwait(false);

        return new(Of(applied.Outcome), request);
    }

    private static EventReplicaOutcome Of(KnowledgeEventReplicaOutcome outcome) => outcome switch
    {
        KnowledgeEventReplicaOutcome.Taken => EventReplicaOutcome.Taken,
        KnowledgeEventReplicaOutcome.NotLater => EventReplicaOutcome.NotLater,
        KnowledgeEventReplicaOutcome.Unreadable => EventReplicaOutcome.Unreadable,
    };

    private static AttachmentRequestOutcome Of(EventAttachmentOutcome outcome) => outcome switch
    {
        EventAttachmentOutcome.Attached => AttachmentRequestOutcome.Attached,
        EventAttachmentOutcome.AlreadyAttached => AttachmentRequestOutcome.AlreadyAttached,
        EventAttachmentOutcome.Incomplete => AttachmentRequestOutcome.Incomplete,
        EventAttachmentOutcome.UnknownEvent => AttachmentRequestOutcome.UnknownEvent,
        EventAttachmentOutcome.RemovedEvent => AttachmentRequestOutcome.RemovedEvent,
    };
}
