using Backlog.Modules.Inbox.Contracts.Services;

namespace Backlog.Modules.Inbox.Contracts;

/// <summary>The <c>Suggest</c> use case's request, published so the screens and the other modules send it to the
/// handler they inject; its handler is the module's <c>SuggestHandler</c> (local ADR 0085 §6, §7).</summary>
public static class Suggest
{
    /// <summary>What Classification proposes for one item — tags, repositories, a
    /// destination — less whatever the reader has already turned down for it.
    /// A read: nothing is applied until the reader accepts a suggestion through the
    /// act it names.</summary>
    public sealed record Query(Guid Id);
}
