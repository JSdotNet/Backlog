using Backlog.Modules.Work.Abstractions.Tasks;

namespace Backlog.Modules.Work.UnitTests.Tasks;

/// <summary>
/// Two edits to one entry, made from the same starting text, applied together.
/// Written as the edits that actually meet: a reader typing in the body while an
/// agent comments on the entry or moves its status.
/// </summary>
public sealed class EntryTextMergeTests
{
    private const string Base = "# Draft the rollout\n`task` `*medium` `!ready`\n\nFirst paragraph.\n\nSecond paragraph.\n";

    [Fact]
    public void Edits_to_different_lines_both_land()
    {
        var ours = Base.Replace("Second paragraph.", "Second paragraph, reworded.", StringComparison.Ordinal);
        var theirs = Base.Replace("`!ready`", "`!in-progress`", StringComparison.Ordinal);

        var merged = EntryTextMerge.Merge(Base, ours, theirs);

        Assert.False(merged.Overlapped);
        Assert.Equal(
            "# Draft the rollout\n`task` `*medium` `!in-progress`\n\nFirst paragraph.\n\nSecond paragraph, reworded.\n",
            merged.Text);
    }

    /// <summary>The reported case: the reader is still typing at the end of the
    /// last paragraph, and the comment is appended right after it.</summary>
    [Fact]
    public void A_comment_appended_after_the_line_being_typed_is_carried_onto_it()
    {
        var ours = Base.Replace("Second paragraph.", "Second paragraph, still being typed", StringComparison.Ordinal);
        var theirs = Base.TrimEnd('\n') + "\n\n2026-09-26: Picked up by an agent.\n";

        var merged = EntryTextMerge.Merge(Base, ours, theirs);

        Assert.False(merged.Overlapped);
        Assert.Equal(
            "# Draft the rollout\n`task` `*medium` `!ready`\n\nFirst paragraph.\n\nSecond paragraph, still being typed\n\n2026-09-26: Picked up by an agent.\n",
            merged.Text);
    }

    [Fact]
    public void The_same_edit_made_twice_lands_once()
    {
        var both = Base.Replace("First paragraph.", "First paragraph, fixed.", StringComparison.Ordinal);

        var merged = EntryTextMerge.Merge(Base, both, both);

        Assert.False(merged.Overlapped);
        Assert.Equal(both, merged.Text);
    }

    [Fact]
    public void Two_rewrites_of_the_same_body_line_keep_both_the_readers_first()
    {
        var ours = Base.Replace("First paragraph.", "Mine.", StringComparison.Ordinal);
        var theirs = Base.Replace("First paragraph.", "Theirs.", StringComparison.Ordinal);

        var merged = EntryTextMerge.Merge(Base, ours, theirs);

        Assert.True(merged.Overlapped);
        Assert.Contains("\nMine.\nTheirs.\n", merged.Text, StringComparison.Ordinal);
    }

    /// <summary>The metadata line is one line by grammar; a second one would be
    /// read as body text. The reader's stands, and the overlap is reported.</summary>
    [Fact]
    public void Two_rewrites_of_the_metadata_line_keep_the_readers()
    {
        var ours = Base.Replace("`!ready`", "`!blocked`", StringComparison.Ordinal);
        var theirs = Base.Replace("`!ready`", "`!done`", StringComparison.Ordinal);

        var merged = EntryTextMerge.Merge(Base, ours, theirs);

        Assert.True(merged.Overlapped);
        Assert.Equal(ours, merged.Text);
    }

    /// <summary>Two lines that touch are still two lines: a rename and a change to the metadata
    /// line are no overlap, whichever side made which.</summary>
    [Theory]
    [InlineData("# Draft the rollout plan\n`task` `*medium` `!ready`", "# Draft the rollout\n`task` `*medium` `!in-progress`")]
    [InlineData("# Draft the rollout\n`task` `*medium` `!in-progress`", "# Draft the rollout plan\n`task` `*medium` `!ready`")]
    public void A_rename_and_a_metadata_change_both_land(string ourHead, string theirHead)
    {
        const string body = "\n\nFirst paragraph.\n\nSecond paragraph.\n";

        var merged = EntryTextMerge.Merge(Base, ourHead + body, theirHead + body);

        Assert.False(merged.Overlapped);
        Assert.Equal("# Draft the rollout plan\n`task` `*medium` `!in-progress`" + body, merged.Text);
    }

    /// <summary>An overlap on the title costs the other writer their title, not their status.</summary>
    [Fact]
    public void Two_renames_keep_the_readers_and_the_other_sides_metadata_change()
    {
        var ours = Base.Replace("# Draft the rollout", "# Mine", StringComparison.Ordinal);
        var theirs = Base.Replace("# Draft the rollout\n`task` `*medium` `!ready`", "# Theirs\n`task` `*medium` `!in-progress`", StringComparison.Ordinal);

        var merged = EntryTextMerge.Merge(Base, ours, theirs);

        Assert.True(merged.Overlapped);
        Assert.Equal(
            "# Mine\n`task` `*medium` `!in-progress`\n\nFirst paragraph.\n\nSecond paragraph.\n",
            merged.Text);
    }

    /// <summary>The line under the metadata line is body, kept like any other body line even
    /// when no blank line separates them.</summary>
    [Fact]
    public void A_body_line_right_under_a_rewritten_metadata_line_is_kept()
    {
        const string text = "# Title\n`task` `!ready`\nOld.\n";

        var merged = EntryTextMerge.Merge(
            text,
            "# Title\n`task` `!blocked`\nOld.\n",
            "# Title\n`task` `!ready`\nNew.\n");

        Assert.False(merged.Overlapped);
        Assert.Equal("# Title\n`task` `!blocked`\nNew.\n", merged.Text);
    }

    /// <summary>A blank line typed between the title and the metadata line takes nothing from
    /// the other side's change.</summary>
    [Fact]
    public void A_blank_line_added_above_the_metadata_line_keeps_the_other_sides_change()
    {
        var ours = Base.Replace("# Draft the rollout\n", "# Draft the rollout plan\n\n", StringComparison.Ordinal);
        var theirs = Base.Replace("`!ready`", "`!in-progress`", StringComparison.Ordinal);

        var merged = EntryTextMerge.Merge(Base, ours, theirs);

        Assert.False(merged.Overlapped);
        Assert.Equal(ours.Replace("`!ready`", "`!in-progress`", StringComparison.Ordinal), merged.Text);
    }

    /// <summary>A line added above the title or the metadata line moves that line without
    /// changing it, so the other side's change to it still lands.</summary>
    [Theory]
    [InlineData("# New first line\n# Draft the rollout\n`task` `!ready`\n", "# Theirs\n`task` `!ready`\n", "# New first line\n# Theirs\n`task` `!ready`\n")]
    [InlineData("# Draft the rollout\n`note`\n`task` `!ready`\n", "# Draft the rollout\n`task` `!in-progress`\n", "# Draft the rollout\n`note`\n`task` `!in-progress`\n")]
    public void A_line_added_above_a_head_line_keeps_the_other_sides_change(string ours, string theirs, string expected)
    {
        var merged = EntryTextMerge.Merge("# Draft the rollout\n`task` `!ready`\n", ours, theirs);

        Assert.False(merged.Overlapped);
        Assert.Equal(expected, merged.Text);
    }

    /// <summary>The grammar skips blank lines above the title, and so does the merge.</summary>
    [Fact]
    public void A_blank_line_above_the_title_does_not_cost_the_other_sides_change()
    {
        var renamed = Base.Replace("# Draft the rollout", "# Draft the rollout plan", StringComparison.Ordinal);
        var theirs = Base.Replace("`!ready`", "`!in-progress`", StringComparison.Ordinal);

        var merged = EntryTextMerge.Merge(Base, "\n" + renamed, theirs);

        Assert.False(merged.Overlapped);
        Assert.Equal(renamed.Replace("`!ready`", "`!in-progress`", StringComparison.Ordinal), merged.Text);
    }

    /// <summary>With the title and metadata lines deleted, the body line that moves up is still
    /// that body line, so the other side's change to it lands on it.</summary>
    [Fact]
    public void A_body_line_that_moved_up_over_a_deleted_head_takes_the_other_sides_change()
    {
        var merged = EntryTextMerge.Merge("# Title\n`task`\n\nBody.\n", "\nBody.\n", "# Title\n`task`\n\nBody, reworded.\n");

        Assert.False(merged.Overlapped);
        Assert.Equal("\nBody, reworded.\n", merged.Text);
    }

    [Fact]
    public void A_metadata_line_added_to_a_lone_title_lands_beside_a_rename()
    {
        var merged = EntryTextMerge.Merge("# Title", "# Mine", "# Title\n`task` `!ready`");

        Assert.False(merged.Overlapped);
        Assert.Equal("# Mine\n`task` `!ready`", merged.Text);
    }

    [Fact]
    public void A_side_that_did_not_change_takes_the_other()
    {
        var edited = Base.Replace("First", "Opening", StringComparison.Ordinal);

        Assert.Equal(edited, EntryTextMerge.Merge(Base, Base, edited).Text);
        Assert.Equal(edited, EntryTextMerge.Merge(Base, edited, Base).Text);
    }
}
