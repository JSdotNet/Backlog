namespace Backlog.Modules.Inbox.Contracts;

/// <summary>The <c>GetInbox</c> use case's request, published so the screens and the other modules send it to the
/// handler they inject; its handler is the module's <c>GetInboxHandler</c> (local ADR 0085 §6, §7).</summary>
public static class GetInbox
{
    /// <summary>Everything the pane draws: every item but a journal, every list, every group.</summary>
    public sealed record Query;
}
