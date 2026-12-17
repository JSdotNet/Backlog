using Backlog.Modules.Capture.Abstractions;
using Backlog.Modules.Capture.Ports;
using Backlog.Modules.Inbox.Abstractions.DataTransferObjects;
using Backlog.Modules.Inbox.Abstractions.Services;

namespace Backlog.Modules.Capture.Adapters.Inbox;

/// <summary>
/// Answers Capture's <see cref="ICaptureDelivery"/> port over the Inbox's
/// published <see cref="IInboxIntake"/>: the one place a capture becomes an
/// inbox capture.
/// The kind becomes the channel slug, the id travels as is so the intake deduplicates, and a named
/// list is filed by id when it exists, else unfiled. <c>Withdrawn</c> reads as already known; the
/// capture is not replica-backed, so nothing is acknowledged to the replica. No
/// <c>#capture/&lt;source&gt;</c> tag: the source rides on the channel alone while Tag is a draft.
/// </summary>
/// <remarks>Rule: .devbook/domain/inbox/requirements.md#imported-items</remarks>
internal sealed class InboxCaptureDelivery(IInboxIntake intake, IInboxListLookup? lists = null) : ICaptureDelivery
{
    private IReadOnlyList<InboxListDto>? _lists;

    public async Task<CaptureDeliveryOutcome> DeliverAsync(CaptureItem item, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(item);

        var facts = item.Facts;
        var listId = facts?.List is { Length: > 0 } name ? await ListIdAsync(name, cancellationToken).ConfigureAwait(false) : null;
        var unfiled = facts?.List is { Length: > 0 } && listId is null;

        var capture = new InboxCaptureDto(
            item.Id,
            item.Title,
            CaptureSourceKinds.Slug(item.Kind),
            item.CapturedAt,
            UpdatedAt: item.CapturedAt,
            WithdrawnAt: null,
            item.SourceUrl,
            item.BodyMd,
            ReplicaBacked: false,
            facts?.Tags,
            facts?.Person,
            facts?.ContentKind,
            listId,
            Event: EventOf(facts?.Event));

        var outcome = await intake.ReceiveAsync(capture, cancellationToken).ConfigureAwait(false);

        return outcome switch
        {
            InboxIntakeOutcome.Received => unfiled ? CaptureDeliveryOutcome.DeliveredUnfiled : CaptureDeliveryOutcome.Delivered,
            InboxIntakeOutcome.AlreadyKnown or InboxIntakeOutcome.Withdrawn => CaptureDeliveryOutcome.AlreadyKnown,
            _ => CaptureDeliveryOutcome.Ignored
        };
    }

    /// <summary>An event page capture's facts in the Inbox's words, part for part
    /// (<c>.devbook/domain/inbox/domain.md#event-facts</c>): the Inbox keeps them and
    /// hands them to Events when the item is routed To Event.</summary>
    internal static InboxEventFactsDto? EventOf(CaptureEventFacts? facts) => facts is null
        ? null
        : new InboxEventFactsDto(DateOf(facts.Start), DateOf(facts.End), facts.Place, facts.PageUrl, facts.PageTitle);

    private static InboxEventDateDto? DateOf(CaptureEventDate? date) =>
        date is null ? null : new InboxEventDateDto(date.Date, date.Time, date.Offset);

    /// <summary>The id of the list called <paramref name="name"/>, matched the
    /// way a reader would — trimmed, and without regard to case — or null when
    /// there is none.</summary>
    private async Task<Guid?> ListIdAsync(string name, CancellationToken cancellationToken)
    {
        if (lists is null) return null;

        _lists ??= await lists.ListsAsync(cancellationToken).ConfigureAwait(false);

        return _lists.FirstOrDefault(list => string.Equals(list.Name.Trim(), name.Trim(), StringComparison.OrdinalIgnoreCase))?.Id;
    }
}
