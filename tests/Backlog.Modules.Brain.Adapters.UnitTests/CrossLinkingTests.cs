namespace Backlog.Modules.Brain.Adapters.UnitTests;

/// <summary>
/// A note's links live in the note
/// (<c>.devbook/domain/brain/domain.invariants.md#invariant-links-change-through-the-note</c>):
/// the one link write the app makes, <see cref="BrainNoteLinks.Append"/>, takes the note's
/// text and answers the note's next text, and keeps nothing of its own.
/// </summary>
public sealed class CrossLinkingTests
{
    private const string Note = "# Idea\n\n```meta\ntype: note\ntasks: [a1]\n```\n\nBody\n";

    [Fact]
    public void A_link_is_written_into_the_note_and_kept_nowhere_else()
    {
        var first = BrainNoteLinks.Append(Note, BrainLinkField.Tasks, "c3");

        // The link is in the text the note will be saved as.
        Assert.Equal(BrainLinkOutcome.Appended, first.Outcome);
        Assert.Equal(Note.Replace("[a1]", "[a1, c3]", StringComparison.Ordinal), first.Text);

        // Appending the same link to the note as it was before answers the same
        // edit: nothing outside the note remembered the first write.
        var again = BrainNoteLinks.Append(Note, BrainLinkField.Tasks, "c3");
        Assert.Equal(BrainLinkOutcome.Appended, again.Outcome);
        Assert.Equal(first.Text, again.Text);

        // And only the note's text says a link is there: once written, it is present.
        Assert.Equal(BrainLinkOutcome.AlreadyPresent, BrainNoteLinks.Append(first.Text!, BrainLinkField.Tasks, "c3").Outcome);
    }
}
