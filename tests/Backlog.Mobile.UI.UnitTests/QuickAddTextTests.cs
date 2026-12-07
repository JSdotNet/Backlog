using Backlog.Mobile.UI.Tasks;

namespace Backlog.Mobile.UI.UnitTests;

/// <summary>
/// Today's quick add reads a start time out of what was typed, and nothing else: the
/// task is for today, a day word stays in the title, and text that names no clock
/// time is the title as typed.
/// </summary>
public sealed class QuickAddTextTests
{
    [Fact]
    public void A_twelve_hour_time_after_at_becomes_the_start_and_leaves_the_title()
    {
        var (title, start) = QuickAddText.Parse("Call Kim at 3pm");

        Assert.Equal("Call Kim", title);
        Assert.Equal(new TimeOnly(15, 0), start);
    }

    [Theory]
    [InlineData("Call Kim 3 pm", "Call Kim", 15, 0)]
    [InlineData("Gym 3:30pm", "Gym", 15, 30)]
    [InlineData("Standup 9:30am", "Standup", 9, 30)]
    [InlineData("Review 15:00", "Review", 15, 0)]
    [InlineData("Lunch at 15:00", "Lunch", 15, 0)]
    [InlineData("12pm lunch", "lunch", 12, 0)]
    [InlineData("Feed the cat 12am", "Feed the cat", 0, 0)]
    [InlineData("Send it by 5PM", "Send it", 17, 0)]
    [InlineData("Dentist on 9:05", "Dentist", 9, 5)]
    public void Each_accepted_time_form_gives_its_start(string text, string expectedTitle, int hour, int minute)
    {
        var (title, start) = QuickAddText.Parse(text);

        Assert.Equal(expectedTitle, title);
        Assert.Equal(new TimeOnly(hour, minute), start);
    }

    [Theory]
    [InlineData("Buy 3 apples")]
    [InlineData("Book room 25:00")]
    [InlineData("Party 13pm")]
    [InlineData("Read chapter 7:75")]
    public void Text_that_names_no_clock_time_is_the_title_untouched(string text)
    {
        var (title, start) = QuickAddText.Parse(text);

        Assert.Equal(text, title);
        Assert.Null(start);
    }

    /// <summary>Times only, for today (scope Q2-A): the day word is not read and stays
    /// in the title.</summary>
    [Fact]
    public void A_day_word_stays_in_the_title_and_the_time_is_for_today()
    {
        var (title, start) = QuickAddText.Parse("Submit report by Friday 3pm");

        Assert.Equal("Submit report by Friday", title);
        Assert.Equal(new TimeOnly(15, 0), start);
    }

    [Theory]
    [InlineData("3pm")]
    [InlineData("at 15:00")]
    [InlineData("12am")]
    public void A_time_with_nothing_else_is_kept_as_the_title_with_no_start(string text)
    {
        var (title, start) = QuickAddText.Parse(text);

        Assert.Equal(text, title);
        Assert.Null(start);
    }

    [Fact]
    public void Surrounding_and_inner_spaces_are_tidied()
    {
        var (title, start) = QuickAddText.Parse("  Call   Kim   at 3pm  ");

        Assert.Equal("Call Kim", title);
        Assert.Equal(new TimeOnly(15, 0), start);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Blank_text_gives_a_blank_title(string text)
    {
        var (title, start) = QuickAddText.Parse(text);

        Assert.Equal(string.Empty, title);
        Assert.Null(start);
    }
}
