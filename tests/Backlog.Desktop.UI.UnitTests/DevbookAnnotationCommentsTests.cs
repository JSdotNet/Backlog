using System.Globalization;
using Backlog.Desktop.UI.Devbook;
using Backlog.Modules.Devbook.Abstractions;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// The seam between the annotation store and the read view: a stored body with
/// folded replies becomes the note's own text and a thread, each reply's author by
/// the same "You" rule as the note's and its time read for a person.
/// </summary>
public sealed class DevbookAnnotationCommentsTests
{
    private static readonly DateTimeOffset Created = new(2026, 12, 1, 8, 0, 0, TimeSpan.Zero);

    private static DevbookAnnotation Remark(string body, string author = "someone") =>
        new(Guid.NewGuid(), "JSdotNet/Backlog", ".devbook/arc42/01-introduction.md", 2, body, author, Created, Created);

    [Fact]
    public void A_folded_body_maps_to_the_note_and_its_replies_oldest_first()
    {
        var body = DevbookNoteReplies.Fold(
            DevbookNoteReplies.Fold("Is this the word?", "claude/handle-remarks", "2026-12-05T09:15:00Z", "Yes.\nSee `domain.md`."),
            "Reviewer", "2026-12-06", "Agreed.");

        var comment = Assert.Single(DevbookAnnotationComments.Comments([Remark(body)]));

        Assert.Equal("Is this the word?", comment.Body);
        Assert.NotNull(comment.Replies);
        Assert.Collection(
            comment.Replies,
            first =>
            {
                Assert.Equal("claude/handle-remarks", first.Author);
                Assert.Equal("Yes.\nSee `domain.md`.", first.Body);
                Assert.Equal("2026-12-05T09:15:00Z", first.DateTime);
            },
            second =>
            {
                Assert.Equal("Reviewer", second.Author);
                Assert.Equal("Agreed.", second.Body);
                Assert.Equal("2026-12-06", second.DateTime);
            });
    }

    [Fact]
    public void A_reply_written_on_this_machine_reads_as_you()
    {
        var body = DevbookNoteReplies.Fold("A note.", DevbookLocalAuthor.Name, "2026-12-06", "Mine.");

        var reply = Assert.Single(Assert.Single(DevbookAnnotationComments.Comments([Remark(body)])).Replies!);

        Assert.Equal("You", reply.Author);
    }

    [Fact]
    public void An_instant_reads_as_a_local_time_with_the_full_instant_on_its_title()
    {
        const string At = "2026-12-05T09:15:00Z";
        var body = DevbookNoteReplies.Fold("A note.", "Reviewer", At, "Said.");
        var local = DateTimeOffset.Parse(At, CultureInfo.InvariantCulture).ToLocalTime();

        var reply = Assert.Single(Assert.Single(DevbookAnnotationComments.Comments([Remark(body)])).Replies!);

        Assert.Equal(At, reply.DateTime);
        Assert.Equal(local.ToString("d MMM yyyy, HH:mm", CultureInfo.InvariantCulture), reply.When);
        Assert.Equal(local.ToString("d MMMM yyyy, HH:mm:ss 'UTC'zzz", CultureInfo.InvariantCulture), reply.Title);
        Assert.DoesNotContain("T09", reply.When, StringComparison.Ordinal);
    }

    [Fact]
    public void A_date_alone_reads_as_that_date_whatever_the_time_zone()
    {
        var body = DevbookNoteReplies.Fold("A note.", "Reviewer", "2026-12-06", "Said.");

        var reply = Assert.Single(Assert.Single(DevbookAnnotationComments.Comments([Remark(body)])).Replies!);

        Assert.Equal("2026-12-06", reply.DateTime);
        Assert.Equal("6 Dec 2026", reply.When);
        Assert.Equal("6 December 2026", reply.Title);
    }

    [Fact]
    public void A_body_without_replies_maps_whole_with_an_empty_thread()
    {
        var comment = Assert.Single(DevbookAnnotationComments.Comments([Remark("Just a note.\n\n— Kent Beck")]));

        Assert.Equal("Just a note.\n\n— Kent Beck", comment.Body);
        Assert.Empty(comment.Replies!);
    }

    [Fact]
    public void The_passage_a_remark_was_left_on_reaches_the_card()
    {
        var quoted = Remark("Which token?") with { Quote = "cannot hold a GitHub token safely" };

        var comments = DevbookAnnotationComments.Comments([quoted, Remark("Nothing selected.")]);

        Assert.Equal(["cannot hold a GitHub token safely", null], comments.Select(comment => comment.Quote));
    }
}
