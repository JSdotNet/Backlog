using Backlog.Modules.Events.Abstractions;
using Backlog.Modules.Events.Abstractions.Services;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects.KnowledgeEvents;
using Backlog.Modules.Sync.Abstractions.Services;
using Backlog.SharedKernel;

namespace Backlog.Modules.Events.Adapters.Sync;

/// <summary>
/// Events' answer to <see cref="IEventReplication"/> (local ADR 0078): a knowledge event or
/// series document mapped to Events' own replica shapes and handed to
/// <see cref="IKnowledgeEventReplication"/>, whose rule decides whether a copy beats the local
/// one, and an attachment request handed to <see cref="IEventAttachmentRequests"/> while the
/// <c>events</c> area is on.
/// <para>
/// Each of the three is optional. A head without Events' replication lists nothing and finds
/// every copy <see cref="EventReplicaOutcome.Unreadable"/>, as Events does when it keeps no
/// events; a head without the attachment port answers
/// <see cref="AttachmentRequestOutcome.NotKept"/>, so the request stays on the replica; one
/// without feature settings cannot say the area is on, and answers
/// <see cref="AttachmentRequestOutcome.AreaOff"/>.
/// </para>
/// </summary>
public sealed class EventReplication : IEventReplication
{
    private readonly IKnowledgeEventReplication? _events;
    private readonly IEventAttachmentRequests? _attachments;
    private readonly IAppFeatureSettings? _features;

    public EventReplication(
        IKnowledgeEventReplication? events = null,
        IEventAttachmentRequests? attachments = null,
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

        var outcome = await _attachments.ApplyAsync(KnowledgeEventWireMap.ToEvents(request), cancellationToken).ConfigureAwait(false);

        return new(Of(outcome), request);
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
