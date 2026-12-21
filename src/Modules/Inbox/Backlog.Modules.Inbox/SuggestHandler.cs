using Backlog.Modules.Inbox.Contracts;
using Backlog.Modules.Inbox.Contracts.DataTransferObjects;
using Backlog.Modules.Inbox.Contracts.Services;
using Backlog.Modules.Inbox.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Inbox;

/// <summary>
/// Reads the item, the backlog's tags and the reader's routing rules, and hands them to
/// <see cref="InboxClassifier"/> (.devbook/domain/inbox/domain.md#classification); both ports are optional.
/// A To Brain suggestion is still offered while the Brain cannot take a note, carrying
/// <see cref="InboxSuggestionDto.UnavailableReason"/> in the route's own words
/// (.devbook/domain/inbox/requirements.md#requirement-a-suggestion-that-cannot-be-taken-says-why).
/// </summary>
public sealed class SuggestHandler(
    IInboxItemRepository items,
    IBacklogTagSource? backlogTags = null,
    IInboxRoutingRules? routingRules = null,
    IInboxBrainTarget? brainTarget = null)
    : IQueryHandler<Suggest.Query, Result<IReadOnlyList<InboxSuggestionDto>>>
{
    public async Task<Result<IReadOnlyList<InboxSuggestionDto>>> Handle(Suggest.Query query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        var item = await items.GetAsync(query.Id, cancellationToken).ConfigureAwait(false);
        if (item is null) return Result.Failure<IReadOnlyList<InboxSuggestionDto>>(InboxErrors.ItemNotFound);

        // A decided item is offered nothing, so there is nothing to read for it.
        if (!item.IsOpen || item.IsRouted) return Result.Success<IReadOnlyList<InboxSuggestionDto>>([]);

        var tags = backlogTags is null
            ? []
            : await backlogTags.TagsInUseAsync(cancellationToken).ConfigureAwait(false);
        var rules = routingRules?.Current ?? [];

        return Result.Success(WithBrainAvailability(InboxClassifier.Suggest(item, tags, rules), BrainUnavailableReason()));
    }

    /// <summary>Why the Brain cannot take a note now, or null when it can.</summary>
    private string? BrainUnavailableReason() => UnavailableReason(brainTarget);

    /// <summary>Why <paramref name="brainTarget"/> cannot take a note now, or null when it can.</summary>
    internal static string? UnavailableReason(IInboxBrainTarget? brainTarget) =>
        brainTarget is null ? InboxErrors.NoBrainHere : brainTarget.UnavailableReason;

    /// <summary><paramref name="suggestions"/>, the Brain's destination marked with
    /// <paramref name="unavailable"/> when the Brain cannot take a note.</summary>
    internal static IReadOnlyList<InboxSuggestionDto> WithBrainAvailability(
        IReadOnlyList<InboxSuggestionDto> suggestions,
        string? unavailable)
    {
        if (unavailable is null) return suggestions;

        var brain = InboxEnumMap.ToWire(RoutingDomain.Devbook);
        return
        [
            .. suggestions.Select(suggestion =>
                suggestion.Kind == InboxSuggestionKind.Destination && suggestion.Value == brain && suggestion.Available
                    ? suggestion with { UnavailableReason = unavailable }
                    : suggestion)
        ];
    }
}
