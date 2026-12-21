using Backlog.Modules.Inbox.Contracts;
using Backlog.Modules.Inbox.Contracts.DataTransferObjects;
using Backlog.Modules.Inbox.Contracts.Services;
using Backlog.Modules.Inbox.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Inbox;

/// <summary>Each id that names an item, with what it would be offered —
/// nothing for a decided one. An id with no item is left out rather than
/// failing the rest: a row can vanish between the list's read and this one.
/// The items are loaded in one read, and the tags and the rules are read —
/// and the tags prepared for matching — once for the whole batch.</summary>
public sealed class SuggestManyHandler(
    IInboxItemRepository items,
    IBacklogTagSource? backlogTags = null,
    IInboxRoutingRules? routingRules = null,
    IInboxBrainTarget? brainTarget = null)
    : IQueryHandler<SuggestMany.Query, Result<IReadOnlyDictionary<Guid, IReadOnlyList<InboxSuggestionDto>>>>
{
    public async Task<Result<IReadOnlyDictionary<Guid, IReadOnlyList<InboxSuggestionDto>>>> Handle(SuggestMany.Query query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        var ids = query.Ids.Distinct().ToList();
        var loaded = await items.GetManyAsync(ids, cancellationToken).ConfigureAwait(false);
        var byId = loaded.ToDictionary(item => item.Id);

        var answers = new Dictionary<Guid, IReadOnlyList<InboxSuggestionDto>>();
        InboxTagVocabulary? vocabulary = null;
        var rules = routingRules?.Current ?? [];
        string? brainUnavailable = null;
        var brainAsked = false;

        // In the order asked, so the answers keep the order they always had.
        foreach (var id in ids)
        {
            if (!byId.TryGetValue(id, out var item)) continue;

            if (!item.IsOpen || item.IsRouted)
            {
                answers[id] = [];
                continue;
            }

            // Only once an open item needs them: a batch of decided items reads
            // no tags at all.
            vocabulary ??= InboxTagVocabulary.From(backlogTags is null
                ? []
                : await backlogTags.TagsInUseAsync(cancellationToken).ConfigureAwait(false));

            // Asked once for the batch, as the tags are: it looks at the disk.
            if (!brainAsked)
            {
                brainUnavailable = SuggestHandler.UnavailableReason(brainTarget);
                brainAsked = true;
            }

            answers[id] = SuggestHandler.WithBrainAvailability(InboxClassifier.Suggest(item, vocabulary, rules), brainUnavailable);
        }

        return Result.Success<IReadOnlyDictionary<Guid, IReadOnlyList<InboxSuggestionDto>>>(answers);
    }
}
