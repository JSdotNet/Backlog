namespace Backlog.Modules.Inbox.Contracts;

/// <summary>The <c>CaptureItem</c> use case's request, published so the screens and the other modules send it to the
/// handler they inject; its handler is the module's <c>CaptureItemHandler</c> (local ADR 0085 §6, §7).</summary>
public static class CaptureItem
{
    /// <summary>
    /// A thought typed straight into the desktop — the manual capture path
    /// (.devbook/domain/inbox/domain.md#capture-manual), which needs no paired device.
    /// </summary>
    /// <param name="Notes">What was written beneath the title, kept as the item's body; null or blank means a bare one-line capture.</param>
    /// <param name="Channel">The capture source to file it under, <c>manual</c> unless a desktop-side channel says otherwise; such an item has no replica behind it.</param>
    /// <param name="SourceUrl">The link the capture is about, when the caller names one beside the title. Only an
    /// absolute http or https address; null or blank reads the link off the title.</param>
    public sealed record Command(
        string Title,
        string? Notes = null,
        string Channel = InboxEnumMap.ManualChannel,
        string? SourceUrl = null);
}
