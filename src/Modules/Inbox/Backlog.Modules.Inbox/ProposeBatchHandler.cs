using Backlog.Modules.Inbox.Contracts;
using Backlog.Modules.Inbox.Contracts.DataTransferObjects;
using Backlog.Modules.Inbox.Contracts.Services;
using Backlog.Modules.Inbox.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Inbox;

/// <summary>
/// Sorts the ids the way the route will, reads the backlog's open tasks, and hands both to
/// <see cref="DependencyProposal"/> for the dependencies and ordering hints. A read: nothing is routed
/// (.devbook/domain/inbox/features.md#before-you-route). The plan tag is minted here so the panel shows
/// the tag the import will write; every proposal mints a new one. The task port is optional.
/// </summary>
public sealed class ProposeBatchHandler(
    IInboxItemRepository items,
    IInboxOrganizerRepository organizer,
    IInboxTaskReferences? taskReferences = null)
    : IQueryHandler<ProposeBatch.Query, Result<InboxBatchProposalDto>>
{
    public async Task<Result<InboxBatchProposalDto>> Handle(ProposeBatch.Query query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(query.Ids);

        var minted = await RouteBatchToBacklogHandler.MintPlanTagAsync(organizer, query.ListId, query.PlanTitle, cancellationToken).ConfigureAwait(false);
        return minted switch
        {
            Ok<string>(var planTag) => await ProposedAsync(planTag).ConfigureAwait(false),
            Failure failure => failure,
        };

        async Task<Result<InboxBatchProposalDto>> ProposedAsync(string planTag)
        {
            var (failed, routable) = await RouteBatchToBacklogHandler.SortAsync(items, query.Ids, cancellationToken).ConfigureAwait(false);
            var batch = routable.Select(entry => entry.Item).ToList();

            // With no item left to route there is nothing to read the backlog for.
            var tasks = batch.Count == 0 || taskReferences is null
                ? []
                : await taskReferences.OpenTasksAsync(cancellationToken).ConfigureAwait(false);

            // Deferred items stay behind when a list is routed — put aside is not
            // decided — and the panel says how many, as the list's confirm did.
            int? deferred = null;
            if (query.ListId is { } listId)
            {
                var all = await items.ListAsync(cancellationToken).ConfigureAwait(false);
                deferred = all.Count(item => item.ListId == listId && item.Status == InboxStatus.Deferred);
            }

            var dependencies = DependencyProposal.Propose(batch, tasks);

            // Hints need two items to say anything about an order, and the list
            // names only for the same-list hint.
            IReadOnlyList<OrderingHint> hints = [];
            if (batch.Count >= 2)
            {
                var lists = await organizer.ListListsAsync(cancellationToken).ConfigureAwait(false);
                hints = DependencyProposal.Hints(batch, dependencies, lists.ToDictionary(list => list.Id, list => list.Name));
            }

            return new InboxBatchProposalDto(
                planTag,
                [.. batch.Select(item => new InboxBatchProposalItemDto(item.Id, item.Title, [.. item.RepoIds]))],
                dependencies,
                [.. failed.OrderBy(entry => entry.Position).Select(entry => entry.Failure)],
                deferred)
            {
                Hints = hints,
            };
        }
    }
}
