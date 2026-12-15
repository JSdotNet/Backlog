using Backlog.Modules.Inbox.DomainModels;
using Backlog.Modules.Inbox.Features.DeleteList;
using Backlog.Modules.Inbox.Features.MoveToList;
using Backlog.Modules.Inbox.Features.UngroupLists;
using JSdotNet.Domain.Testing;

namespace Backlog.Modules.Inbox.UnitTests.Rules;

/// <summary>
/// The proving tests for the organiser's rules — <see cref="InboxList"/>'s and
/// <see cref="InboxGroup"/>'s, and the ones their handlers declare (local ADR 0079 §4), from the
/// Inbox List and Inbox Group chapters of <c>.devbook/domain/inbox/domain.invariants.md</c>.
/// </summary>
public sealed class OrganizerRuleProofs
{
    [ProofFact("inbox.list.named")]
    public void A_list_is_not_renamed_to_nothing()
    {
        var list = InboxList.Create("Reading", null, 0, Items.Noon);

        var result = list.Rename("   ");

        Assert.True(result is Failure { Error: { Code: "inbox.list.named" } });
        Assert.Equal("Reading", list.Name);
    }

    [ProofFact("inbox.group.named")]
    public void A_group_is_not_renamed_to_nothing()
    {
        var group = InboxGroup.Create("Projects", 0, Items.Noon);

        var result = group.Rename("   ");

        Assert.True(result is Failure { Error: { Code: "inbox.group.named" } });
        Assert.Equal("Projects", group.Name);
    }

    [ProofFact("inbox.list.deleting-unfiles-its-items")]
    public async Task Deleting_a_list_unfiles_what_it_held()
    {
        var store = new InMemoryInboxStore();
        var list = InboxList.Create("Reading", null, 0, Items.Noon);
        store.Seed(list);
        var item = Items.Manual();
        _ = item.MoveToList(list.Id);
        store.Seed(item);

        _ = await new DeleteListCommandHandler(store, store)
            .Handle(new DeleteListCommand(list.Id), TestContext.Current.CancellationToken);

        Assert.Null(item.ListId);
    }

    [ProofFact("inbox.list.items-filed-only-in-existing-lists")]
    public async Task An_item_is_not_filed_in_a_list_that_does_not_exist()
    {
        var store = new InMemoryInboxStore();
        var item = Items.Manual();
        store.Seed(item);

        var result = await new MoveToListCommandHandler(store, store)
            .Handle(new MoveToListCommand(item.Id, Guid.CreateVersion7()), TestContext.Current.CancellationToken);

        Assert.True(result.Value is Failure);
        Assert.Null(item.ListId);
    }

    [ProofFact("inbox.group.ungrouping-keeps-its-lists")]
    public async Task Ungrouping_moves_the_group_s_lists_to_the_top_level()
    {
        var store = new InMemoryInboxStore();
        var group = InboxGroup.Create("Projects", 0, Items.Noon);
        store.Seed(group);
        var list = InboxList.Create("Backlog", group.Id, 0, Items.Noon);
        store.Seed(list);

        _ = await new UngroupListsCommandHandler(store)
            .Handle(new UngroupListsCommand(group.Id), TestContext.Current.CancellationToken);

        Assert.Contains(list.Id, store.Lists.Keys);
        Assert.Null(list.GroupId);
    }
}
