using Backlog.Infrastructure.FileSystem;
using Backlog.Modules.Devbook.Abstractions;
using Backlog.Modules.Devbook.Adapters.FileSystem;

using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.Devbook.Adapters.UnitTests.FileSystem;

/// <summary>
/// Replying to a remark — what a Devbook panel's Reply and <c>devbook_post_note</c>
/// with <c>replyTo</c> both write — over the real store: the reply folded into the
/// remark's body as its last reply, everything else about the remark as it was.
/// </summary>
public sealed class DevbookRemarkRepliesTests : IDisposable
{
    private const string Repository = "JSdotNet/Backlog";
    private const string Chapter = ".domain/devbook/features.md";

    private static readonly DateTimeOffset At = new(2026, 12, 20, 10, 30, 15, TimeSpan.FromHours(1));

    private readonly TemporaryDirectory _temp = new("devbook-remark-replies-tests");
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 8, 9, 0, 0, TimeSpan.Zero));

    private DevbookAnnotationStore Store() => new(_temp.Path, _time);

    private DevbookAnnotation Written(DevbookAnnotationStore store, string body, bool resolved = false)
    {
        _time.Advance(TimeSpan.FromMinutes(1));
        var remark = store.Add(
            Repository, Chapter, 2, "DEV-TOWER",
            blockHash: "hash-2", kind: DevbookAnnotationKind.Question, quote: "the passage");
        store.Edit(remark.Id, body);
        if (resolved) store.SetResolved(remark.Id, resolved: true);

        return store.Find(remark.Id)!;
    }

    [Fact]
    public void A_reply_is_the_last_of_the_remarks_replies_by_its_author_at_a_utc_instant()
    {
        var store = Store();
        var remark = Written(store, "Is this the word?");

        var replied = DevbookRemarkReplies.Append(store, remark.Id, "DEV-TOWER", At, "Yes, it is.");

        Assert.NotNull(replied);
        var (note, replies) = DevbookNoteReplies.Split(store.Find(remark.Id)!.Body);
        Assert.Equal("Is this the word?", note);
        var reply = Assert.Single(replies);
        Assert.Equal(new DevbookNoteReply("DEV-TOWER", "2026-12-20T09:30:15Z", "Yes, it is."), reply);
        Assert.True(DevbookNoteReplies.IsTimestamp(reply.At));
        Assert.Equal(store.Find(remark.Id), replied);
    }

    [Fact]
    public void A_reply_keeps_the_earlier_replies_in_order_and_the_remark_as_it_was()
    {
        var store = Store();
        var remark = Written(
            store,
            DevbookNoteReplies.Fold("Is this the word?", DevbookLocalAuthor.AgentViaMcp, "2026-12-05T09:15:00Z", "I think so."),
            resolved: true);

        DevbookRemarkReplies.Append(store, remark.Id, "DEV-TOWER", At, "Agreed.");

        var after = store.Find(remark.Id)!;
        Assert.Equal(
            [DevbookLocalAuthor.AgentViaMcp, "DEV-TOWER"],
            DevbookNoteReplies.Split(after.Body).Replies.Select(reply => reply.By));
        Assert.Equal("Is this the word?", DevbookNoteReplies.Split(after.Body).Body);
        Assert.True(after.Resolved);
        Assert.Equal(
            (remark.Kind, remark.Quote, remark.BlockIndex, remark.BlockHash, remark.Author, remark.CreatedAt),
            (after.Kind, after.Quote, after.BlockIndex, after.BlockHash, after.Author, after.CreatedAt));
    }

    [Fact]
    public void A_reply_of_several_lines_keeps_its_lines()
    {
        var store = Store();
        var remark = Written(store, "Is this the word?");

        DevbookRemarkReplies.Append(store, remark.Id, "DEV-TOWER", At, "First line.\r\nSecond line.");

        var stored = store.Find(remark.Id)!.Body;
        Assert.EndsWith(": First line.\n  Second line.", stored, StringComparison.Ordinal);
        Assert.Equal("First line.\nSecond line.", DevbookNoteReplies.Split(stored).Replies[0].Body);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\n\t")]
    public void A_reply_with_nothing_said_writes_nothing(string said)
    {
        var store = Store();
        var remark = Written(store, "Is this the word?");
        var changes = 0;
        store.Changed += () => changes++;

        var replied = DevbookRemarkReplies.Append(store, remark.Id, "DEV-TOWER", At, said);

        Assert.Null(replied);
        Assert.Equal(0, changes);
        Assert.Equal(remark, store.Find(remark.Id));
    }

    [Fact]
    public void A_reply_to_a_remark_the_store_does_not_hold_live_writes_nothing()
    {
        var store = Store();
        var draft = store.Add(Repository, Chapter, 1, "DEV-TOWER");
        var gone = Written(store, "Gone already.");
        store.Delete(gone.Id);
        var tombstone = store.Find(gone.Id)!;
        var changes = 0;
        store.Changed += () => changes++;

        Assert.Null(DevbookRemarkReplies.Append(store, Guid.NewGuid(), "DEV-TOWER", At, "Hello?"));
        Assert.Null(DevbookRemarkReplies.Append(store, draft.Id, "DEV-TOWER", At, "Hello?"));
        Assert.Null(DevbookRemarkReplies.Append(store, gone.Id, "DEV-TOWER", At, "Hello?"));

        Assert.Equal(0, changes);
        Assert.True(store.Find(draft.Id)!.IsDraft);
        Assert.Equal(tombstone, store.Find(gone.Id));
    }

    [Fact]
    public void A_utc_instant_is_spelled_with_a_z_and_no_empty_fraction()
    {
        Assert.Equal("2026-12-20T09:30:15Z", DevbookTimestamp.Utc(At));
        Assert.Equal("2026-12-20T09:30:15.25Z", DevbookTimestamp.Utc(At.AddMilliseconds(250)));
    }

    public void Dispose() => _temp.Dispose();
}
