using System.Data.Common;
using System.Text.RegularExpressions;
using Backlog.Modules.Inbox.Contracts.DataTransferObjects;
using Backlog.Modules.Inbox.Contracts.Services;

namespace Backlog.Modules.Inbox.Contracts;

/// <summary>The <c>RouteBatchToBacklog</c> use case's request, published so the screens and the other modules send it to the
/// handler they inject; its handler is the module's <c>RouteBatchToBacklogHandler</c> (local ADR 0085 §6, §7).</summary>
public static class RouteBatchToBacklog
{
    /// <summary>Routes several items to the backlog as one batch. <paramref name="ListId"/> is the list whose
    /// open items they are, or null for a selection; <paramref name="PlanTitle"/> is the plan the person named,
    /// or null; <paramref name="Choices"/> is what the person decided in the panel, or null to route with a new
    /// tag, each item's own repositories, and no merges or dependencies.</summary>
    /// <remarks>Rule: .devbook/domain/inbox/requirements.md#requirement-a-batch-is-one-plan</remarks>
    public sealed record Command(
        IReadOnlyList<Guid> Ids,
        Guid? ListId = null,
        InboxBatchRouteChoicesDto? Choices = null,
        string? PlanTitle = null);

    /// <summary>
    /// What routing a batch did: one import, so every routable item went or none did
    /// (.devbook/domain/inbox/requirements.md#requirement-a-refused-batch-routes-nothing). Items refused before
    /// the import — gone, already routed, archived — are named in <paramref name="Failed"/> either way.
    /// </summary>
    /// <param name="PlanTag">The tag the batch's entries share, sigil included.</param>
    /// <param name="Routed">The items routed, in the order asked, each with its own task ids.</param>
    /// <param name="Failed">The items not routed, in the order asked.</param>
    public sealed record Response(
        string PlanTag,
        IReadOnlyList<InboxRoutedDto> Routed,
        IReadOnlyList<InboxBatchFailureDto> Failed)
    {
        /// <summary>The items a merge archived as duplicates of one that was routed,
        /// in the order asked. Neither routed nor failed: they became nothing, on
        /// purpose. A member so a batch without merges need not name it.</summary>
        public IReadOnlyList<Guid> Archived { get; init; } = [];
    }
}
