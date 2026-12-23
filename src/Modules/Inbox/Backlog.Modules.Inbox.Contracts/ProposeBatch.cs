using Backlog.Modules.Inbox.Contracts.Services;

namespace Backlog.Modules.Inbox.Contracts;

/// <summary>The <c>ProposeBatch</c> use case's request, published so the screens and the other modules send it to the
/// handler they inject; its handler is the module's <c>ProposeBatchHandler</c> (local ADR 0085 §6, §7).</summary>
public static class ProposeBatch
{
    /// <summary>What routing these items as one batch would do, asked before it is
    /// done — the "Before you route" panel's question. <paramref name="ListId"/>
    /// names the list the batch is, as it does on the route, and
    /// <paramref name="PlanTitle"/> the plan it makes, when the person named one —
    /// the tag's stem, ahead of the list's name.</summary>
    public sealed record Query(IReadOnlyList<Guid> Ids, Guid? ListId = null, string? PlanTitle = null);
}
