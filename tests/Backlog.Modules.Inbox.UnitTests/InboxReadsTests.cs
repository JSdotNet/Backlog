using Backlog.Modules.Inbox.Contracts;
using Backlog.Modules.Inbox.Contracts.DataTransferObjects;
using Backlog.Modules.Inbox.Domain;
using Backlog.Modules.Inbox.Services;

namespace Backlog.Modules.Inbox.UnitTests;

/// <summary>
/// The Inbox's read port answers what the queries answered when they loaded the aggregates
/// themselves: for the same store, <see cref="InboxReads"/> equals the items, lists and groups the
/// repositories load, mapped — a journal item left out of the queue, a pending note in the order
/// it was edited (local ADR 0085 §6).
/// </summary>
public sealed class InboxReadsTests
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_items_lists_and_groups_are_what_the_aggregates_hold()
    {
        var store = new InMemoryInboxStore();
        var group = InboxGroup.Create("Work", 0, Items.Noon);
        var list = InboxList.Create("Reading", group.Id, 0, Items.Noon);
        var first = Items.Manual("Call the dentist");
        var second = Items.FromPhone("Buy stamps");
        store.Seed(group);
        store.Seed(list);
        store.Seed(first);
        store.Seed(second);
        var reads = new InboxReads(store, store);

        Assert.Equal(
            Serialize((await store.ListAsync(Cancellation)).Select(item => item.ToDto())),
            Serialize(await reads.ListItemsAsync(Cancellation)));
        Assert.Equal([list.ToDto()], await reads.ListListsAsync(Cancellation));
        Assert.Equal([group.ToDto()], await reads.ListGroupsAsync(Cancellation));
    }

    [Fact]
    public async Task A_pending_note_is_read_as_it_crosses_the_replica_oldest_edit_first()
    {
        var store = new InMemoryInboxStore();
        var later = Note("Later");
        var earlier = Note("Earlier");
        later.EditNote(new EditNote.Command(later.Id, "Later", "b"), Items.Noon.AddMinutes(30));
        earlier.EditNote(new EditNote.Command(earlier.Id, "Earlier", "a"), Items.Noon.AddMinutes(20));
        store.Seed(later);
        store.Seed(earlier);
        store.Seed(Items.Manual("Not a note"));

        var pending = await new InboxReads(store, store).ListPendingNotesAsync(Cancellation);

        Assert.Equal([InboxReads.ToNote(earlier), InboxReads.ToNote(later)], pending, NoteComparer.Instance);
    }

    private static InboxItem Note(string title) =>
        InboxItem.FromCapture(Guid.CreateVersion7(), title, new InboxSource("mobile", null), null, ContentKind.Note, Items.Noon, Items.Noon);

    private static string Serialize<T>(IEnumerable<T> values) => System.Text.Json.JsonSerializer.Serialize(values.ToList());

    /// <summary>A note compared by what crosses the replica, its lists by their items.</summary>
    private sealed class NoteComparer : IEqualityComparer<InboxNoteDto>
    {
        public static readonly NoteComparer Instance = new();

        public bool Equals(InboxNoteDto? x, InboxNoteDto? y) =>
            System.Text.Json.JsonSerializer.Serialize(x) == System.Text.Json.JsonSerializer.Serialize(y);

        public int GetHashCode(InboxNoteDto obj) => obj.Id.GetHashCode();
    }
}
