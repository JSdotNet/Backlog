namespace Backlog.ArchitectureTests;

/// <summary>
/// The phone's dialog buttons, the header's close included, are a thumb's 44 by 44 px, and the
/// Dismiss bar of a stale card past the pager's end never paints over the tab bar. bUnit has no
/// layout engine, so the phone's stylesheet is asserted instead.
/// </summary>
/// <remarks>Rule: .devbook/design/accessibility.md#target-sizes-and-text</remarks>
public class PhoneDialogTargetTests
{
    [Theory]
    [InlineData(".modal__header .btn")]
    [InlineData(".modal__footer .btn")]
    public void A_dialog_button_on_the_phone_is_a_thumbs_size(string selector)
    {
        var rule = CssRules.Effective(Css, selector);

        Assert.Equal("44px", rule.GetValueOrDefault("min-width"));
        Assert.Equal("44px", rule.GetValueOrDefault("min-height"));
    }

    /// <summary>The card is a grid, so its bar takes a z-index even when it is not positioned.</summary>
    [Fact]
    public void A_stale_cards_dismiss_bar_gives_up_the_pinned_bars_layer()
    {
        var rule = CssRules.Effective(Css, ".notifications-pager__stale .phone-notification__answer");

        Assert.Equal("static", rule.GetValueOrDefault("position"));
        Assert.Equal("auto", rule.GetValueOrDefault("z-index"));
    }

    private static string Css => File.ReadAllText(
        Path.Combine(Repository.Root.FullName, "src", "App", "Backlog.Mobile.UI", "wwwroot", "app.css"));
}
