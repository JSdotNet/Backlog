namespace Backlog.Modules.Devbook.UnitTests;

/// <summary>
/// The passage a remark keeps beside its body: the words the reader had selected in the
/// block, kept as one line of plain text no longer than the card can show
/// (<c>.devbook/domain/devbook/requirements.md</c>, "A remark keeps the passage the reader
/// selected"). Whatever the view sent, the record holds it in this one shape.
/// </summary>
public sealed class DevbookAnnotationQuoteTests
{
    [Fact]
    public void A_selection_is_kept_as_one_trimmed_line()
    {
        Assert.Equal(
            "The index says where to look, the hash says whether it is still there.",
            DevbookAnnotation.QuoteOf("  The index says where to look,\n\t the hash   says whether it is still there.\r\n "));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" \n\t ")]
    public void No_words_selected_is_no_quote(string? selected)
    {
        Assert.Null(DevbookAnnotation.QuoteOf(selected));
    }

    [Fact]
    public void A_selection_of_exactly_the_limit_is_kept_whole()
    {
        var selected = new string('a', 300);

        Assert.Equal(selected, DevbookAnnotation.QuoteOf(selected));
    }

    [Fact]
    public void A_longer_selection_is_cut_to_the_limit_and_says_so()
    {
        var quote = DevbookAnnotation.QuoteOf(new string('a', 301));

        Assert.Equal(new string('a', 299) + "…", quote);
    }

    /// <summary>A character outside the basic plane is two UTF-16 units; a cut between
    /// them would leave half a character the wire cannot carry.</summary>
    [Fact]
    public void A_cut_never_splits_a_character_in_two()
    {
        var quote = DevbookAnnotation.QuoteOf(new string('a', 298) + "😀" + "tail");

        Assert.Equal(new string('a', 298) + "…", quote);
    }
}
