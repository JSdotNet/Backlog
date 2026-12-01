using Backlog.Modules.Inbox.Abstractions;
using Backlog.Modules.Inbox.DomainModels;
using Backlog.Modules.Inbox.Features.DeferItem;
using Backlog.Modules.Inbox.Features.DeleteItem;
using Backlog.Modules.Inbox.Features.EditNote;
using Backlog.Modules.Inbox.Features.ReturnToInbox;
using Backlog.Modules.Inbox.Features.SetTags;
using Backlog.SharedKernel.Changes;
using Backlog.SharedKernel.Results;

using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.Inbox.UnitTests;

/// <summary>
/// Every decision the Inbox pane makes on one item names its writer (local ADR 0071
/// §2): with no change set current it is the person's gesture, under a set labelled by
/// the item, and inside a wider one, an agent's MCP call, it joins that set. Read at
/// the store, where the journal reads <see cref="ChangeContext.Current"/>.
/// <para>
/// Defer, Delete and Return to Inbox are triage decisions, "Triage of &lt;title&gt;";
/// editing a note and setting its tags are edits, "Editing &lt;title&gt;".
/// </para>
/// </summary>
public sealed class InboxDecisionChangeSetTests
{
    private static readonly DateTimeOffset Now = Items.Noon.AddHours(1);

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public static TheoryData<string> Decisions => ["defer", "delete", "return", "edit-note", "set-tags"];

    [Theory]
    [MemberData(nameof(Decisions))]
    public async Task A_decision_made_with_no_change_set_writes_under_a_person_set_labelled_by_the_item(string decision)
    {
        var (store, target, item) = Seeded(decision);

        Assert.IsType<Ok>((await Decide(decision, store, target, item.Id)).Value);

        var set = Assert.Single(store.WriteChangeSets.Distinct());
        Assert.NotNull(set);
        Assert.Equal(ChangeActor.Person, set.Actor);
        Assert.Equal(LabelFor(decision), set.Label);
        Assert.All(target.DeletionChangeSets, deletion => Assert.Same(set, deletion));
        Assert.Null(ChangeContext.Current);
    }

    [Theory]
    [MemberData(nameof(Decisions))]
    public async Task A_decision_made_inside_a_change_set_joins_it(string decision)
    {
        var (store, target, item) = Seeded(decision);
        var agent = ChangeSet.Start(ChangeActor.Agent, "set_tags on an item") with { SessionId = "s1" };

        using (ChangeContext.Enter(agent))
        {
            Assert.IsType<Ok>((await Decide(decision, store, target, item.Id)).Value);
        }

        Assert.Equal(agent, Assert.Single(store.WriteChangeSets.Distinct()));
        Assert.All(target.DeletionChangeSets, deletion => Assert.Equal(agent, deletion));
    }

    private static string LabelFor(string decision) => decision switch
    {
        "edit-note" or "set-tags" => "Editing Standup",
        _ => "Triage of Standup",
    };

    private static (InMemoryInboxStore Store, FakeBacklogTarget Target, InboxItem Item) Seeded(string decision)
    {
        var store = new InMemoryInboxStore();
        var item = decision is "edit-note" or "set-tags" ? PhoneNote("Standup") : Items.Manual("Standup");
        if (decision is "return") item.RouteToBacklog([Guid.CreateVersion7()], [], Items.Noon);
        store.Seed(item);
        return (store, new FakeBacklogTarget(), item);
    }

    private static Task<Result> Decide(string decision, InMemoryInboxStore store, FakeBacklogTarget target, Guid id)
    {
        var clock = new FakeTimeProvider(Now);
        return decision switch
        {
            "defer" => new DeferItemCommandHandler(store, clock).Handle(new DeferItemCommand(id, DateOnly.FromDateTime(Now.AddDays(3).Date)), Cancellation),
            "delete" => new DeleteItemCommandHandler(store, clock).Handle(new DeleteItemCommand(id), Cancellation),
            "return" => new ReturnToInboxCommandHandler(store, target, clock).Handle(new ReturnToInboxCommand(id, DeleteTasks: true), Cancellation),
            "edit-note" => new EditNoteCommandHandler(store, clock).Handle(new EditNoteCommand(id, "Standup, edited", "the body"), Cancellation),
            "set-tags" => new SetTagsCommandHandler(store).Handle(new SetTagsCommand(id, ["meeting"]), Cancellation),
            _ => throw new ArgumentOutOfRangeException(nameof(decision), decision, null),
        };
    }

    private static InboxItem PhoneNote(string title)
    {
        var item = InboxItem.FromCapture(
            Guid.CreateVersion7(),
            title,
            new InboxSource("mobile", null),
            sourceUrl: null,
            ContentKind.Note,
            capturedAt: Items.Noon,
            receivedAt: Items.Noon.AddMinutes(5));
        item.StampEdited(Items.Noon);
        return item;
    }
}
