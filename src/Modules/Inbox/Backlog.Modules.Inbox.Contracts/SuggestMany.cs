using Backlog.Modules.Inbox.Contracts.Services;

namespace Backlog.Modules.Inbox.Contracts;

/// <summary>The <c>SuggestMany</c> use case's request, published so the screens and the other modules send it to the
/// handler they inject; its handler is the module's <c>SuggestManyHandler</c> (local ADR 0085 §6, §7).</summary>
public static class SuggestMany
{
    /// <summary>The suggestions of several items at once — what the list's
    /// "suggested" markers read. One pass over the backlog's tags and the rules
    /// for the lot, rather than one per row.</summary>
    public sealed record Query(IReadOnlyList<Guid> Ids);
}
