using Backlog.Mobile.UI.TalkNotes;

namespace Backlog.Mobile.UI.Outbox;

/// <summary>
/// A capture the service refused leaves the outbox, unsent, with the withdrawal of
/// it waiting behind it: neither is sent, and a talk note's files go with them. It takes
/// in any waiting edit of the capture too, so it is asked before <see cref="CaptureEditFold"/>.
/// </summary>
/// <remarks>Sent alone, the withdrawal would 404 as <c>inbox.item_not_found</c>, count as
/// delivered and leave the deleted capture on the phone, set aside.</remarks>
public sealed class CaptureWithdrawFold(TalkNoteFiles files) : IOutboxFold
{
    public OutboxFold? Fold(OutboxEntry setAside, IReadOnlyList<OutboxEntry> waiting)
    {
        ArgumentNullException.ThrowIfNull(setAside);
        ArgumentNullException.ThrowIfNull(waiting);

        if (!CaptureEdits.IsCapture(setAside)) return null;

        var withdrawn = waiting.Any(entry =>
            entry.Kind == CaptureWithdrawOutboxKind.Token && CaptureEdits.ReadWithdrawal(entry)?.CaptureId == setAside.Id);

        if (!withdrawn) return null;

        var absorbed = waiting
            .Where(entry => entry.Kind switch
            {
                CaptureWithdrawOutboxKind.Token => CaptureEdits.ReadWithdrawal(entry)?.CaptureId == setAside.Id,
                CaptureEditOutboxKind.Token => CaptureEdits.ReadEdit(entry)?.CaptureId == setAside.Id,
                _ => false,
            })
            .Select(entry => entry.Id)
            .ToList();

        return new OutboxFold(PayloadJson: null, absorbed);
    }

    public void Removed(OutboxEntry setAside) => CaptureEdits.ReleaseFiles(setAside, files);
}
