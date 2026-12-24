namespace Backlog.ArchitectureTests;

/// <summary>
/// A notification card on the phone is never wider than the screen, however long the
/// place its header names.
///
/// <para>An <c>auto</c> grid column grows to the header's one unbroken line of text and
/// takes the title, the body and the answers off the screen with it. bUnit has no layout
/// engine, so the stylesheet is asserted instead.</para>
/// </summary>
public class PhoneNotificationCardWidthTests
{
    [Theory]
    [InlineData(".phone-notification")]
    [InlineData(".phone-notification__answer")]
    [InlineData(".phone-notification__open")]
    [InlineData(".phone-notification__checks")]
    public void A_grid_of_the_card_keeps_its_column_within_the_card(string selector)
    {
        var rule = CssRules.Effective(Css, selector);

        Assert.Equal("grid", rule.GetValueOrDefault("display"));
        Assert.Equal("minmax(0, 1fr)", rule.GetValueOrDefault("grid-template-columns"));
    }

    /// <summary>The place gives way, not the glyphs: shrunk, they wrap onto two lines.</summary>
    [Fact]
    public void The_header_glyphs_keep_their_width_beside_a_long_place()
    {
        Assert.Equal("none", CssRules.Effective(Css, ".phone-notification__tags").GetValueOrDefault("flex"));
    }

    private static string Css => File.ReadAllText(
        Path.Combine(Repository.Root.FullName, "src", "App", "Backlog.Mobile.UI", "wwwroot", "app.css"));
}
