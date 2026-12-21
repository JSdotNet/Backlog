using Backlog.Modules.Events.Contracts;
using Backlog.Modules.Inbox.Contracts;
using Backlog.Modules.Inbox.Contracts.DataTransferObjects;
using Backlog.Modules.Inbox.Contracts.Services;
using Backlog.SharedKernel;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Inbox.FileSystem;

/// <summary>
/// Answers the Inbox's <see cref="IInboxEventTarget"/> port over Events' published <see cref="SpotKnowledgeEvent"/>: an
/// item routed To Event becomes a Spotted knowledge event (<c>.devbook/domain/inbox/features.md#route-to-event</c>).
/// Offered while <see cref="EventsFeatures.Events"/> is on, a key the Inbox cannot name; with no Events or no feature
/// settings, not offered. The item's link is the event's link; which series it joins is Events' to decide.
/// </summary>
internal sealed class InboxEventTarget(
    ICommandHandler<SpotKnowledgeEvent.Command, Result<SpotKnowledgeEvent.Response>>? events = null,
    IAppFeatureSettings? features = null) : IInboxEventTarget
{
    public bool IsOffered => events is not null && features is not null && features.IsEnabled(EventsFeatures.Events);

    public async Task<Result<Guid>> SpotEventAsync(InboxEventRequestDto request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!IsOffered) return Result.Failure<Guid>(InboxErrors.EventsUnavailable);

        var facts = request.Facts;
        Result<SpotKnowledgeEvent.Response> spotted;
        try
        {
            spotted = await events!.Handle(
                new SpotKnowledgeEvent.Command(
                    request.Title,
                    request.SourceUrl,
                    DateOf(facts?.Start),
                    DateOf(facts?.End),
                    facts?.Place,
                    facts?.PageUrl,
                    facts?.PageTitle),
                cancellationToken).ConfigureAwait(false);
        }
        catch (Exception failure) when (failure is not OperationCanceledException)
        {
            // A store that cannot write throws rather than answering; the person is
            // told the event was not made, and the item stays open.
            return Result.Failure<Guid>(InboxErrors.EventNotMade(failure.Message));
        }

        return spotted switch
        {
            Ok<SpotKnowledgeEvent.Response>(var spot) => spot.EventId,
            Failure { Error: var error } => InboxErrors.EventNotMade(error.Message),
        };
    }

    private static EventDateDto? DateOf(InboxEventDateDto? date) =>
        date is null ? null : new EventDateDto(date.Date, date.Time, date.Offset);
}
