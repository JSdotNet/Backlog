using Backlog.Modules.Inbox.Abstractions;
using Backlog.Modules.Inbox.DomainModels;
using Backlog.SharedKernel.Handlers;
using JSdotNet.Domain.Rules;

namespace Backlog.Modules.Inbox.Features.MoveToList;

/// <summary>Files an item in a list, or back in the unfiled inbox with null.</summary>
public sealed record MoveToListCommand(Guid Id, Guid? ListId);

public sealed class MoveToListCommandHandler(IInboxItemRepository items, IInboxOrganizerRepository organizer)
    : ICommandHandler<MoveToListCommand, Result>
{
    public async Task<Result> Handle(MoveToListCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var item = await items.GetAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (item is null) return Result.Failure(InboxErrors.ItemNotFound);

        // Checked here rather than trusted, because no foreign key does it: the
        // store keeps list_id as a bare column on purpose, so an id of a list
        // that has gone would otherwise file the item somewhere nothing draws.
        if (command.ListId is { } listId)
        {
            var lists = await organizer.ListListsAsync(cancellationToken).ConfigureAwait(false);
            if (!ItemsFiledOnlyInExistingLists.Check((lists, listId))) return Result.Failure(InboxErrors.ListNotFound);
        }

        var moved = item.MoveToList(command.ListId);

        if (moved is Ok) await items.SaveAsync(item, cancellationToken).ConfigureAwait(false);
        return moved;
    }

    /// <summary>
    /// An item is filed only in a list that exists (local ADR 0079), from the Inbox List chapter
    /// of <c>.devbook/domain/inbox/domain.invariants.md</c>: no foreign key holds it, so this does.
    /// </summary>
    public static readonly Guard<(IReadOnlyList<InboxList> Lists, Guid ListId)> ItemsFiledOnlyInExistingLists =
        Rule.Guard<(IReadOnlyList<InboxList> Lists, Guid ListId)>(
            "inbox.list.items-filed-only-in-existing-lists",
            filing => filing.Lists.Any(list => list.Id == filing.ListId),
            "That list no longer exists.");
}
