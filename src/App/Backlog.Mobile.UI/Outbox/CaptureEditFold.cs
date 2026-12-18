namespace Backlog.Mobile.UI.Outbox;

/// <summary>
/// A capture the service refused takes in the edits of it waiting behind it: the last edit's
/// title and body become the capture's, the edits leave unsent, and the capture stays set
/// aside with the service's reason until retried.
/// </summary>
/// <remarks>Sent alone, an edit of a capture the service never had would 404 as
/// <c>inbox.item_not_found</c> and wrongly tell the person the desktop dealt with it.</remarks>
public sealed class CaptureEditFold : IOutboxFold
{
    public OutboxFold? Fold(OutboxEntry setAside, IReadOnlyList<OutboxEntry> waiting)
    {
        ArgumentNullException.ThrowIfNull(setAside);
        ArgumentNullException.ThrowIfNull(waiting);

        if (!CaptureEdits.IsCapture(setAside)) return null;

        var edits = waiting
            .Where(entry => entry.Kind == CaptureEditOutboxKind.Token)
            .Select(entry => (entry.Id, Edit: CaptureEdits.ReadEdit(entry)))
            .Where(edit => edit.Edit?.CaptureId == setAside.Id)
            .ToList();

        if (edits.Count == 0) return null;

        var last = edits[^1].Edit!;
        return new OutboxFold(
            CaptureEdits.Reworded(setAside, last.Title, last.BodyMd),
            [.. edits.Select(edit => edit.Id)]);
    }
}
